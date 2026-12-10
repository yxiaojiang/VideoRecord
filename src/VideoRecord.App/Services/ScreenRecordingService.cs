using System.Diagnostics;
using System.IO;
using VideoRecord.App.Models;

namespace VideoRecord.App.Services;

/// <summary>
/// 核心屏幕录制服务。
/// 职责：管理每次录制的独立会话归属、有限状态机、幂等停录、终态回调与迟到回调过滤、后台单次释放以及同目录临时独占流占位与无覆盖文件提交。
/// 依赖：依赖 IRecorderBackendFactory、RecordingFileCommitter、RecordingSession 与 RecordingState 模型。
/// 生命周期边界：由应用层创建并持有；每次 StartAsync 创建独立会话与 Recorder，旧会话未确认释放前禁止启动新录制。
/// </summary>
public sealed class ScreenRecordingService : IScreenRecordingService
{
    private readonly IRecorderBackendFactory _backendFactory;
    private readonly RecordingFileCommitter _fileCommitter;
    private readonly ScreenRecordingServiceOptions _options;
    private readonly Func<DateTime> _localNowProvider;
    private readonly object _syncRoot = new();
    private readonly StateChangeBroadcaster _stateBroadcaster = new();

    private long _nextSessionId;
    private long _stateVersion;
    private RecordingSession? _activeSession;
    private RecordingSessionSnapshot _currentSnapshot = RecordingSessionSnapshot.CreateIdle();

    /// <summary>
    /// 初始化屏幕录制服务。
    /// </summary>
    /// <param name="backendFactory">底层录制器工厂；为空时默认使用 ScreenRecorderLibBackendFactory。</param>
    /// <param name="fileCommitter">文件占位与无覆盖提交管理器；为空时使用默认实例。</param>
    /// <param name="options">可选的超时阈值与事件派发配置。</param>
    public ScreenRecordingService(
        IRecorderBackendFactory? backendFactory = null,
        RecordingFileCommitter? fileCommitter = null,
        ScreenRecordingServiceOptions? options = null)
    {
        _backendFactory = backendFactory ?? new ScreenRecorderLibBackendFactory();
        _fileCommitter = fileCommitter ?? new RecordingFileCommitter();
        _options = options ?? new ScreenRecordingServiceOptions();
        _localNowProvider = _options.LocalNowProvider ?? (() => DateTime.Now);
    }

    /// <inheritdoc />
    public RecordingState CurrentState { get { lock (_syncRoot) { return _currentSnapshot.State; } } }

    /// <inheritdoc />
    public RecordingSessionSnapshot CurrentSnapshot { get { lock (_syncRoot) { return _currentSnapshot; } } }

    /// <inheritdoc />
    public event EventHandler<RecordingSessionSnapshot>? StateChanged
    {
        add => _stateBroadcaster.Subscribe(value, Volatile.Read(ref _stateVersion));
        remove => _stateBroadcaster.Unsubscribe(value);
    }

    /// <inheritdoc />
    public event EventHandler<string>? DiagnosticLogged;

    /// <inheritdoc />
    public async Task<RecordingStartResult> StartAsync(
        RecordingConfig config,
        string? nativeLogPath = null,
        CancellationToken cancellationToken = default)
    {
        if (config is null)
        {
            throw new ArgumentNullException(nameof(config));
        }

        RecordingSession? session = null;
        RecordingSessionSnapshot? startingSnapshot = null;
        RecordingStartResult? rejectedResult = null;
        string? rejectDiagnostic = null;

        // 仅在同步锁内检查状态并认领活跃会话槽位；不在锁内执行任何设备枚举、文件 I/O、底层库调用或诊断派发。
        lock (_syncRoot)
        {
            if (_activeSession is not null ||
                _currentSnapshot.State is RecordingState.Starting
                    or RecordingState.Recording
                    or RecordingState.Stopping
                    or RecordingState.CleaningUp)
            {
                string rejectReason = _activeSession is { HasUnreleasedResources: true }
                    ? $"会话 #{_activeSession.SessionId} 的原生录制资源尚未确认释放，禁止启动新录制；请先重试停止释放。"
                    : _currentSnapshot.State == RecordingState.CleaningUp
                        ? "上一录制会话正在后台释放资源，请等待清理完成后再开始新录制。"
                        : $"当前状态为 {_currentSnapshot.State}，禁止重复开始录制。";

                rejectDiagnostic = $"[重入保护] 拒绝启动新录制：{rejectReason}";
                rejectedResult = new RecordingStartResult
                {
                    Succeeded = false,
                    SessionId = 0,
                    FinalState = _currentSnapshot.State,
                    ErrorMessage = rejectReason,
                    AccessibleFilePath = _activeSession?.TempFilePath,
                    RejectedByReentrancy = true
                };
            }
            else
            {
                long sessionId = ++_nextSessionId;
                session = new RecordingSession(sessionId, config with { });
                _activeSession = session;

                startingSnapshot = CommitSnapshotLocked(session, new RecordingSessionSnapshot
                {
                    SessionId = sessionId,
                    State = RecordingState.Starting,
                    StatusMessage = "正在预检设备并启动录制..."
                });
            }
        }

        if (rejectedResult is not null)
        {
            if (rejectDiagnostic is not null)
            {
                LogDiagnostic(rejectDiagnostic);
            }
            return rejectedResult;
        }

        PublishState(startingSnapshot!);
        LogDiagnostic($"[会话 #{session!.SessionId}] 开始启动录制。");

        // 将可能阻塞的设备枚举、目录创建、CreateNew 独占流占位、CreateRecorder 与 Record() 全部移至后台线程，
        // 避免同步阻塞 WPF Dispatcher，确保慢预检期间界面与停止/关窗请求仍可立即响应（S2-03）。
        var prep = await Task.Run(() => PrepareAndStartOnBackground(session, nativeLogPath, cancellationToken), CancellationToken.None);

        if (prep.PreStartError is not null)
        {
            return CompletePreStartFailure(session, prep.PreStartError);
        }

        if (prep.CleanupError is not null)
        {
            RecordingStopResult cleanupResult = await RunFailedStartCleanupAsync(session, prep.CleanupError, prep.IsOutcomeUnknown);
            return BuildFailedStartResult(session, cleanupResult, tempFilePath: null, fallbackError: null);
        }

        // 等待底层确认进入 Recording 状态，或捕获启动期失败/超时/取消。
        StartSignal startSignal = await session.WaitForStartSignalAsync(_options.StartTimeout, cancellationToken);
        if (!startSignal.Succeeded)
        {
            RecordingStopResult cleanupResult = await RunFailedStartCleanupAsync(
                session,
                startSignal.ErrorMessage ?? "启动录制失败或超时。",
                startSignal.IsTimeoutOrCancelled);
            return BuildFailedStartResult(session, cleanupResult, tempFilePath: null, fallbackError: null);
        }

        // 在同一同步边界内原子检查启动确认与已到达的终态回调，彻底消除 Starting→Recording 交界空窗（S2-01）。
        RecordingSessionSnapshot? recordingSnapshot = null;
        Task<RecordingStopResult>? earlyTerminalTask = null;
        TaskCompletionSource<RecordingStopResult>? earlyTerminalOwnerTcs = null;
        bool stopWasRequestedDuringStart = false;
        string? tempFilePath;

        lock (_syncRoot)
        {
            tempFilePath = session.TempFilePath;
            if (session.TerminalTcs.Task.IsCompleted)
            {
                // 终态回调已在状态切到 Recording 前到达：绝不发布 Recording，直接进入唯一一次收尾管线。
                // 注意：即使 Starting 期间已有 StopAsync() 登记了 deferredTcs（此时 CleanupStarted 仍为 false），
                // 仍由此处唯一执行一次清理并通过 FailedStartResultTcs 回传给挂起的 StopAsync()，避免互相等待。
                if (!session.CleanupStarted)
                {
                    session.CleanupStarted = true;
                    earlyTerminalOwnerTcs = new TaskCompletionSource<RecordingStopResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                    if (session.CleanupTask is null)
                    {
                        session.CleanupTask = earlyTerminalOwnerTcs.Task;
                    }
                    earlyTerminalTask = earlyTerminalOwnerTcs.Task;
                }
                else
                {
                    earlyTerminalTask = session.CleanupTask;
                }
            }
            else if (session.StopRequestedDuringStart)
            {
                stopWasRequestedDuringStart = true;
            }
            else if (ReferenceEquals(_activeSession, session) && !session.IsClosed)
            {
                recordingSnapshot = CommitSnapshotLocked(session, new RecordingSessionSnapshot
                {
                    SessionId = session.SessionId,
                    State = RecordingState.Recording,
                    StatusMessage = "录制中",
                    TempFilePath = tempFilePath,
                    RecordingStartedAtUtc = DateTimeOffset.UtcNow
                });
            }
        }

        if (earlyTerminalTask is not null)
        {
            LogDiagnostic($"[会话 #{session.SessionId}] 启动确认时检测到终态回调已提前到达，直接执行唯一收尾而不进入录制态。");
            if (earlyTerminalOwnerTcs is not null)
            {
                await RunOwnedCleanupAsync(
                    session,
                    earlyTerminalOwnerTcs,
                    invokeBackendStop: false,
                    presetFailureMessage: null,
                    presetOutcomeUnknown: false);
            }

            RecordingStopResult stopResult = await earlyTerminalTask;
            session.FailedStartResultTcs.TrySetResult(stopResult);
            session.StartFlowSettledTcs.TrySetResult(false);
            return BuildFailedStartResult(session, stopResult, tempFilePath: null, "录制在启动确认时已提前结束并完成收尾。");
        }

        session.StartFlowSettledTcs.TrySetResult(true);

        if (recordingSnapshot is not null)
        {
            PublishState(recordingSnapshot);
            LogDiagnostic($"[会话 #{session.SessionId}] 已进入录制态。");
        }
        else if (stopWasRequestedDuringStart)
        {
            LogDiagnostic($"[会话 #{session.SessionId}] 启动确认时检测到挂起的停止请求，直接交由停录流程收尾。");
        }

        // 严格读取本会话自身状态，绝不读取全局 CurrentState（避免被并发收尾或后续新会话污染，S2-01）。
        Task<RecordingStopResult>? racedCleanupTask = null;
        RecordingStopResult? sessionFinalResult = null;
        RecordingState sessionState;
        lock (_syncRoot)
        {
            sessionFinalResult = session.FinalStopResult;
            sessionState = session.LastSnapshot?.State ?? RecordingState.Recording;
            if (!stopWasRequestedDuringStart && sessionFinalResult is null && session.TerminalTcs.Task.IsCompleted)
            {
                racedCleanupTask = session.CleanupTask;
            }
        }

        if (!stopWasRequestedDuringStart && sessionFinalResult is null && racedCleanupTask is not null)
        {
            sessionFinalResult = await racedCleanupTask;
        }

        if (!stopWasRequestedDuringStart && sessionFinalResult is not null)
        {
            return BuildFailedStartResult(session, sessionFinalResult, tempFilePath, "录制在启动返回前已提前结束并完成收尾。");
        }

        return new RecordingStartResult
        {
            Succeeded = true,
            SessionId = session.SessionId,
            FinalState = sessionState,
            TempFilePath = tempFilePath
        };
    }

    /// <summary>
    /// 在后台线程执行设备预检、目录与 CreateNew 独占流占位、Recorder 创建及 Record() 启动，
    /// 每一步均检查启动期停止/取消请求，避免慢预检阻塞 UI 或在已请求停止后继续启动底层录制。
    /// </summary>
    private BackgroundStartPrep PrepareAndStartOnBackground(
        RecordingSession session,
        string? nativeLogPath,
        CancellationToken cancellationToken)
    {
        // 阶段 1：预检输出目录路径与采集设备（先检设备，避免无主屏/无默认播放端点时创建任何录制文件）。
        string resolvedOutputDir;
        try
        {
            resolvedOutputDir = RecordingFileCommitter.ResolveOutputDirectory(session.Config.OutputDirectory);
            ResolvedCaptureDevices devices = _backendFactory.ValidateAndResolveDevices(session.Config);
            LogDiagnostic(
                $"[会话 #{session.SessionId}] 设备预检通过：主屏={devices.DisplayDeviceName}, " +
                $"默认回环={devices.LoopbackDeviceName ?? "<disabled>"}");
        }
        catch (Exception ex)
        {
            return BackgroundStartPrep.PreStartFailed(ex.Message);
        }

        if (IsStartAbortedByStopOrCancel(session, cancellationToken, out string? abortMsg))
        {
            return BackgroundStartPrep.PreStartFailed(abortMsg!);
        }

        // 阶段 2：在锁外调用外部时钟委托并执行同目录 FileMode.CreateNew 原子占位（S2-05）。
        try
        {
            session.StartedAtLocal = _localNowProvider();
        }
        catch (Exception ex)
        {
            return BackgroundStartPrep.PreStartFailed($"获取本地录制时间戳失败：{ex.Message}");
        }

        FileOperationResult reserveResult = _fileCommitter.ReserveTempFileStream(
            resolvedOutputDir,
            session.StartedAtLocal,
            App.CurrentProcessId);

        string? tempFilePath = reserveResult.AccessiblePath;
        if (!reserveResult.Succeeded ||
            tempFilePath is null ||
            string.IsNullOrWhiteSpace(tempFilePath) ||
            reserveResult.OpenedStream is null)
        {
            reserveResult.OpenedStream?.Dispose();
            return BackgroundStartPrep.PreStartFailed(reserveResult.ErrorMessage ?? "无法创建同目录临时录制文件。");
        }

        Stream tempStream = reserveResult.OpenedStream;
        lock (_syncRoot)
        {
            session.TempFilePath = tempFilePath;
            session.TempFileStream = tempStream;
        }

        LogDiagnostic(
            $"[会话 #{session.SessionId}] 临时独占流占位成功：{tempFilePath}" +
            (reserveResult.UsedConflictSuffix ? "（期间发生临时名冲突并已自动重试）" : string.Empty));

        if (IsStartAbortedByStopOrCancel(session, cancellationToken, out abortMsg))
        {
            return BackgroundStartPrep.CleanupRequired(abortMsg!, isOutcomeUnknown: false);
        }

        // 阶段 3：创建独立 Recorder 并绑定会话事件。
        IRecorderInstance recorder;
        try
        {
            var effectiveConfig = session.Config with { OutputDirectory = resolvedOutputDir };
            recorder = _backendFactory.CreateRecorder(effectiveConfig, nativeLogPath);
            session.BindEvents(
                recorder,
                HandleBackendStatusChanged,
                HandleBackendRecordingCompleted,
                HandleBackendRecordingFailed);

            lock (_syncRoot)
            {
                session.Recorder = recorder;
            }
        }
        catch (Exception ex)
        {
            return BackgroundStartPrep.CleanupRequired($"创建录制器失败：{ex.Message}", isOutcomeUnknown: false);
        }

        if (IsStartAbortedByStopOrCancel(session, cancellationToken, out abortMsg))
        {
            return BackgroundStartPrep.CleanupRequired(abortMsg!, isOutcomeUnknown: false);
        }

        // 阶段 4：调用底层 Record(Stream)。
        try
        {
            recorder.Record(tempStream, tempFilePath);
            return BackgroundStartPrep.Ok();
        }
        catch (Exception ex)
        {
            return BackgroundStartPrep.CleanupRequired($"调用 Record() 启动录制异常：{ex.Message}", isOutcomeUnknown: false);
        }
    }

    private bool IsStartAbortedByStopOrCancel(RecordingSession session, CancellationToken cancellationToken, out string? reason)
    {
        bool stopRequested;
        lock (_syncRoot)
        {
            stopRequested = session.StopRequestedDuringStart;
        }

        if (stopRequested)
        {
            reason = "启动预检期间收到停止请求，已中止启动。";
            return true;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            reason = "启动录制已被取消。";
            return true;
        }

        reason = null;
        return false;
    }

    /// <inheritdoc />
    public Task<RecordingStopResult> StopAsync()
    {
        RecordingSession? sessionToRun = null;
        TaskCompletionSource<RecordingStopResult>? ownerTcs = null;
        RecordingSession? deferredSession = null;
        TaskCompletionSource<RecordingStopResult>? deferredTcsToLaunch = null;
        Task<RecordingStopResult>? existingTask = null;
        bool invokeBackendStop = true;
        bool presetOutcomeUnknown = false;
        string? presetFailureMessage = null;
        string? diagnosticToLog = null;

        // 严格遵守 S2-05：锁内只做状态认领与任务占位，绝不调用 LogDiagnostic 或任何外部委托。
        lock (_syncRoot)
        {
            var session = _activeSession;
            if (session is null)
            {
                return Task.FromResult(new RecordingStopResult
                {
                    SessionId = _currentSnapshot.SessionId,
                    Succeeded = _currentSnapshot.State == RecordingState.Idle,
                    FinalState = _currentSnapshot.State,
                    OutputFilePath = _currentSnapshot.AccessibleFilePath,
                    ErrorMessage = _currentSnapshot.ErrorMessage
                });
            }

            if (session.CleanupTask is not null)
            {
                diagnosticToLog = $"[会话 #{session.SessionId}] 检测到重复 StopAsync()，复用现有收尾任务。";
                existingTask = session.CleanupTask;
            }
            else if (session.HasUnreleasedResources)
            {
                // 旧会话上次 Dispose() 抛异常而保留了资源所有权：允许再次 StopAsync() 重试后台释放恢复（S2-02）。
                session.CleanupStarted = true;
                ownerTcs = new TaskCompletionSource<RecordingStopResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                session.CleanupTask = ownerTcs.Task;
                sessionToRun = session;
                invokeBackendStop = false;
                presetOutcomeUnknown = true;
                presetFailureMessage = "上次后台释放未成功，本次重试释放按结果未知处理。";
                diagnosticToLog = $"[会话 #{session.SessionId}] 收到释放重试请求，重新尝试后台释放未确认资源。";
            }
            else if (_currentSnapshot.State == RecordingState.Starting)
            {
                session.StopRequestedDuringStart = true;
                var deferredTcs = new TaskCompletionSource<RecordingStopResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                session.CleanupTask = deferredTcs.Task;
                existingTask = deferredTcs.Task;
                deferredSession = session;
                deferredTcsToLaunch = deferredTcs;
                diagnosticToLog = $"[会话 #{session.SessionId}] 在 Starting 阶段收到 StopAsync()，已登记待启动收敛后立即停录。";
            }
            else
            {
                session.CleanupStarted = true;
                ownerTcs = new TaskCompletionSource<RecordingStopResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                session.CleanupTask = ownerTcs.Task;
                sessionToRun = session;
            }
        }

        if (diagnosticToLog is not null)
        {
            LogDiagnostic(diagnosticToLog);
        }

        if (deferredTcsToLaunch is not null) _ = StopAfterStartSettlesAsync(deferredSession!, deferredTcsToLaunch);
        if (existingTask is not null) return existingTask;

        _ = RunOwnedCleanupAsync(sessionToRun!, ownerTcs!, invokeBackendStop, presetFailureMessage, presetOutcomeUnknown);
        return ownerTcs!.Task;
    }

    private async Task RunOwnedCleanupAsync(
        RecordingSession session,
        TaskCompletionSource<RecordingStopResult> ownerTcs,
        bool invokeBackendStop,
        string? presetFailureMessage,
        bool presetOutcomeUnknown)
    {
        try
        {
            RecordingStopResult result = await ExecuteStopAndCleanupCoreAsync(session, invokeBackendStop, presetFailureMessage, presetOutcomeUnknown);
            ownerTcs.TrySetResult(result);
        }
        catch (Exception ex)
        {
            ownerTcs.TrySetResult(new RecordingStopResult
            {
                SessionId = session.SessionId,
                Succeeded = false,
                IsOutcomeUnknown = true,
                FinalState = RecordingState.Error,
                ErrorMessage = $"收尾管线发生未预期异常：{ex.Message}"
            });
        }
    }

    private async Task StopAfterStartSettlesAsync(
        RecordingSession session,
        TaskCompletionSource<RecordingStopResult> deferredTcs)
    {
        try
        {
            bool startSucceeded = await session.StartFlowSettledTcs.Task;
            if (!startSucceeded)
            {
                RecordingStopResult failedResult = await session.FailedStartResultTcs.Task;
                deferredTcs.TrySetResult(failedResult);
                return;
            }

            lock (_syncRoot)
            {
                session.CleanupStarted = true;
            }

            RecordingStopResult result = await ExecuteStopAndCleanupCoreAsync(session, invokeBackendStop: true, null, false);
            deferredTcs.TrySetResult(result);
        }
        catch (Exception ex)
        {
            deferredTcs.TrySetResult(new RecordingStopResult
            {
                SessionId = session.SessionId,
                Succeeded = false,
                IsOutcomeUnknown = true,
                FinalState = RecordingState.Error,
                ErrorMessage = $"启动期衔接停录发生异常：{ex.Message}"
            });
        }
    }

    private RecordingStartResult CompletePreStartFailure(RecordingSession session, string errorMessage)
    {
        RecordingSessionSnapshot errorSnapshot;
        lock (_syncRoot)
        {
            session.IsClosed = true;
            errorSnapshot = CommitSnapshotLocked(session, new RecordingSessionSnapshot
            {
                SessionId = session.SessionId,
                State = RecordingState.Error,
                StatusMessage = $"启动失败：{errorMessage}",
                ErrorMessage = errorMessage
            });
            if (ReferenceEquals(_activeSession, session))
            {
                _activeSession = null;
            }
        }

        session.FailedStartResultTcs.TrySetResult(new RecordingStopResult
        {
            SessionId = session.SessionId,
            Succeeded = false,
            FinalState = RecordingState.Error,
            ErrorMessage = errorMessage
        });
        session.StartFlowSettledTcs.TrySetResult(false);

        PublishState(errorSnapshot);
        LogDiagnostic($"[会话 #{session.SessionId}] 启动预检失败：{errorMessage}");

        return new RecordingStartResult
        {
            Succeeded = false,
            SessionId = session.SessionId,
            FinalState = RecordingState.Error,
            ErrorMessage = errorMessage
        };
    }

    private async Task<RecordingStopResult> RunFailedStartCleanupAsync(
        RecordingSession session,
        string errorMessage,
        bool isOutcomeUnknown)
    {
        var ownerTcs = new TaskCompletionSource<RecordingStopResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_syncRoot)
        {
            session.CleanupStarted = true;
            session.IsActiveReleaseEntered = true;
            if (session.CleanupTask is null)
            {
                session.CleanupTask = ownerTcs.Task;
            }
        }

        await RunOwnedCleanupAsync(
            session,
            ownerTcs,
            invokeBackendStop: false,
            presetFailureMessage: errorMessage,
            presetOutcomeUnknown: isOutcomeUnknown);

        RecordingStopResult result = await ownerTcs.Task;
        session.FailedStartResultTcs.TrySetResult(result);
        session.StartFlowSettledTcs.TrySetResult(false);
        return result;
    }

    private void HandleBackendStatusChanged(RecordingSession session, BackendRecorderStatus status)
    {
        bool ignored;
        lock (_syncRoot)
        {
            ignored = session.IsClosed || session.IsActiveReleaseEntered || !ReferenceEquals(_activeSession, session);
        }

        if (ignored)
        {
            LogDiagnostic($"[会话 #{session.SessionId}] 忽略迟到状态回调：Status={status}");
            return;
        }

        // 库的 Idle 回调仅用于诊断观察，不作为录制终态依据。
        LogDiagnostic($"[会话 #{session.SessionId}] 底层状态回调：Status={status}");
        if (status == BackendRecorderStatus.Recording)
        {
            session.StartTcs.TrySetResult(new StartSignal(true, null, false));
        }
    }

    private void HandleBackendRecordingCompleted(RecordingSession session, string reportedFilePath)
    {
        TaskCompletionSource<RecordingStopResult>? unexpectedCleanupTcs = null;
        long elapsedMs = session.StopClock.IsRunning ? session.StopClock.ElapsedMilliseconds : -1;
        string? ignoredLog = null;

        lock (_syncRoot)
        {
            if (session.IsClosed || session.IsActiveReleaseEntered || !ReferenceEquals(_activeSession, session))
            {
                ignoredLog =
                    $"[会话 #{session.SessionId}] 忽略迟到的 OnRecordingComplete 回调（FilePath={reportedFilePath}），不改写当前会话或已提交结果。";
            }
            else if (!session.TerminalTcs.TrySetResult(new TerminalSignal(true, reportedFilePath, null, elapsedMs)))
            {
                ignoredLog = $"[会话 #{session.SessionId}] 忽略重复的 OnRecordingComplete 回调。";
            }
            else if (_currentSnapshot.State == RecordingState.Recording && !session.CleanupStarted)
            {
                session.CleanupStarted = true;
                unexpectedCleanupTcs = new TaskCompletionSource<RecordingStopResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                session.CleanupTask = unexpectedCleanupTcs.Task;
            }
        }

        if (ignoredLog is not null)
        {
            LogDiagnostic(ignoredLog);
            return;
        }

        LogDiagnostic(
            $"[会话 #{session.SessionId}] 收到 OnRecordingComplete：FilePath={reportedFilePath}, Stop到终态={elapsedMs} ms" +
            (unexpectedCleanupTcs is not null ? "（录制中提前结束，已自动转入收尾）" : string.Empty));

        if (unexpectedCleanupTcs is not null)
        {
            _ = RunOwnedCleanupAsync(session, unexpectedCleanupTcs, invokeBackendStop: false, null, false);
        }
    }

    private void HandleBackendRecordingFailed(RecordingSession session, string error)
    {
        string normalizedError = string.IsNullOrWhiteSpace(error) ? "录制库报告未知错误" : error;
        TaskCompletionSource<RecordingStopResult>? unexpectedCleanupTcs = null;
        long elapsedMs = session.StopClock.IsRunning ? session.StopClock.ElapsedMilliseconds : -1;
        string? ignoredLog = null;

        lock (_syncRoot)
        {
            if (session.IsClosed || session.IsActiveReleaseEntered || !ReferenceEquals(_activeSession, session))
            {
                ignoredLog =
                    $"[会话 #{session.SessionId}] 忽略迟到的 OnRecordingFailed 回调（Error={normalizedError}），不改写当前会话或触发二次清理。";
            }
            else
            {
                session.StartTcs.TrySetResult(new StartSignal(false, normalizedError, false));
                if (!session.TerminalTcs.TrySetResult(new TerminalSignal(false, null, normalizedError, elapsedMs)))
                {
                    ignoredLog = $"[会话 #{session.SessionId}] 忽略重复的 OnRecordingFailed 回调。";
                }
                else if (_currentSnapshot.State == RecordingState.Recording && !session.CleanupStarted)
                {
                    session.CleanupStarted = true;
                    unexpectedCleanupTcs = new TaskCompletionSource<RecordingStopResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                    session.CleanupTask = unexpectedCleanupTcs.Task;
                }
            }
        }

        if (ignoredLog is not null)
        {
            LogDiagnostic(ignoredLog);
            return;
        }

        LogDiagnostic(
            $"[会话 #{session.SessionId}] 收到 OnRecordingFailed：Error={normalizedError}, Stop到终态={elapsedMs} ms" +
            (unexpectedCleanupTcs is not null ? "（录制中异常，已自动转入后台清理）" : string.Empty));

        if (unexpectedCleanupTcs is not null)
        {
            _ = RunOwnedCleanupAsync(session, unexpectedCleanupTcs, invokeBackendStop: false, null, false);
        }
    }

    /// <summary>
    /// 唯一的停录、终态等待、后台单次释放、独占流刷盘关闭与文件提交/保留核心管线。
    /// </summary>
    private async Task<RecordingStopResult> ExecuteStopAndCleanupCoreAsync(
        RecordingSession session,
        bool invokeBackendStop,
        string? presetFailureMessage,
        bool presetOutcomeUnknown)
    {
        TerminalSignal? terminalSignal = null;
        string? failureMessage = presetFailureMessage;
        bool isOutcomeUnknown = presetOutcomeUnknown || session.OutcomeMarkedUnknown;
        long stopToTerminalMs = -1;

        if (invokeBackendStop && !session.TerminalTcs.Task.IsCompleted)
        {
            UpdateSessionSnapshot(session, RecordingState.Stopping, "正在停止录制，等待终态回调...", isStopWaitDelayed: false);
            LogDiagnostic($"[会话 #{session.SessionId}] 调用 Stop()，等待终态回调...");

            IRecorderInstance? recorderToStop;
            lock (_syncRoot)
            {
                recorderToStop = session.Recorder;
            }

            if (recorderToStop is not null)
            {
                StopWaitOutcome waitOutcome = await session.StopAndWaitTerminalAsync(
                    recorderToStop,
                    _options.StopWaitHintThreshold,
                    _options.TerminalWaitTimeout,
                    () =>
                    {
                        UpdateSessionSnapshot(
                            session,
                            RecordingState.Stopping,
                            $"停录已超过 {_options.StopWaitHintThreshold.TotalSeconds:0.#} 秒，仍在等待录制收尾...",
                            isStopWaitDelayed: true);
                        LogDiagnostic($"[会话 #{session.SessionId}] 停录等待已超过 {_options.StopWaitHintThreshold.TotalSeconds:0.#} 秒提示阈值，仍在等待终态回调...");
                    },
                    LogDiagnostic);

                terminalSignal = waitOutcome.TerminalSignal;
                stopToTerminalMs = waitOutcome.StopToTerminalMs;
                if (waitOutcome.IsOutcomeUnknown) isOutcomeUnknown = true;
                if (!string.IsNullOrWhiteSpace(waitOutcome.FailureMessage)) failureMessage = waitOutcome.FailureMessage;
            }
        }
        else if (session.TerminalTcs.Task.IsCompleted)
        {
            terminalSignal = await session.TerminalTcs.Task;
            stopToTerminalMs = terminalSignal.StopToTerminalMs;
            if (!terminalSignal.Succeeded && string.IsNullOrWhiteSpace(failureMessage))
            {
                failureMessage = terminalSignal.ErrorMessage ?? "录制失败。";
            }
        }

        IRecorderInstance? recorderToDispose;
        Stream? streamToClose;
        string? tempFilePath;
        lock (_syncRoot)
        {
            session.IsActiveReleaseEntered = true;
            recorderToDispose = session.Recorder;
            session.Recorder = null;
            streamToClose = session.TempFileStream;
            session.TempFileStream = null;
            tempFilePath = session.TempFilePath;
        }

        UpdateSessionSnapshot(session, RecordingState.CleaningUp, "正在后台释放录制资源并处理输出文件...", isStopWaitDelayed: false);
        SessionResourceReleaseResult release = await session.ReleaseResourcesAsync(recorderToDispose, streamToClose, LogDiagnostic);

        // 严格遵守 S2-02：原生释放失败时，无法确认底层已停止写流——
        // 必须保留未释放的 Recorder 与独占流归属权、不关流、不移动临时文件、不清空 _activeSession，禁止启动新录制，允许重试 StopAsync() 恢复。
        if (!release.RecorderDisposeSucceeded)
        {
            string retainError = string.IsNullOrWhiteSpace(failureMessage)
                ? $"{release.RecorderDisposeError}；原生资源尚未确认释放，已保留独占流与临时文件并禁止启动新录制，可重试停止释放。"
                : $"{failureMessage}；且 {release.RecorderDisposeError}；原生资源尚未确认释放，已保留独占流与临时文件并禁止启动新录制。";
            string? retainedTemp = !string.IsNullOrWhiteSpace(tempFilePath) && File.Exists(tempFilePath)
                ? tempFilePath
                : null;

            RecordingSessionSnapshot unreleasedSnapshot;
            var unreleasedResult = new RecordingStopResult
            {
                SessionId = session.SessionId,
                Succeeded = false,
                IsOutcomeUnknown = true,
                FinalState = RecordingState.Error,
                OutputFilePath = retainedTemp,
                ErrorMessage = retainError,
                StopToTerminalMs = stopToTerminalMs,
                DisposeMs = release.DisposeMs,
                DisposeCount = release.DisposeCount
            };
            lock (_syncRoot)
            {
                session.Recorder = recorderToDispose;
                session.TempFileStream = streamToClose;
                session.HasUnreleasedResources = true;
                session.OutcomeMarkedUnknown = true;
                session.CleanupStarted = false;
                session.CleanupTask = null;
                session.FinalStopResult = unreleasedResult;
                Interlocked.Exchange(ref session.DisposedFlag, 0);

                unreleasedSnapshot = CommitSnapshotLocked(session, new RecordingSessionSnapshot
                {
                    SessionId = session.SessionId,
                    State = RecordingState.Error,
                    StatusMessage = $"错误：{retainError}",
                    AccessibleFilePath = retainedTemp,
                    TempFilePath = tempFilePath,
                    ErrorMessage = retainError,
                    IsStopWaitDelayed = false,
                    HasUnreleasedResources = true
                });
            }

            PublishState(unreleasedSnapshot);
            return unreleasedResult;
        }

        // Flush 或关流异常时绝不能误提交为正式 MP4。
        if (release.FlushError is not null || release.StreamDisposeError is not null)
        {
            string streamErr = string.Join("；", new[] { release.FlushError, release.StreamDisposeError }.Where(s => !string.IsNullOrWhiteSpace(s)));
            failureMessage = string.IsNullOrWhiteSpace(failureMessage) ? streamErr : $"{failureMessage}；{streamErr}";
        }

        bool hasValidSuccessTerminal = terminalSignal is { Succeeded: true }
            && string.IsNullOrWhiteSpace(failureMessage)
            && !isOutcomeUnknown;

        var (finalSucceeded, finalState, finalOutputPath, finalErrorMessage) =
            await _fileCommitter.FinalizeAfterReleaseAsync(
                session.SessionId,
                tempFilePath,
                session.StartedAtLocal,
                hasValidSuccessTerminal,
                release.StreamDisposeError,
                failureMessage,
                LogDiagnostic);

        // 原生释放已确认、流已关闭：正式关闭会话并清空活跃槽位，此后允许新录制重试。
        RecordingSessionSnapshot finalSnapshot;
        var finalResult = new RecordingStopResult
        {
            SessionId = session.SessionId,
            Succeeded = finalSucceeded,
            IsOutcomeUnknown = isOutcomeUnknown,
            FinalState = finalState,
            OutputFilePath = finalOutputPath,
            ErrorMessage = finalErrorMessage,
            StopToTerminalMs = stopToTerminalMs,
            DisposeMs = release.DisposeMs,
            DisposeCount = release.DisposeCount
        };
        lock (_syncRoot)
        {
            session.HasUnreleasedResources = false;
            session.IsClosed = true;
            session.FinalStopResult = finalResult;
            finalSnapshot = CommitSnapshotLocked(session, new RecordingSessionSnapshot
            {
                SessionId = session.SessionId,
                State = finalState,
                StatusMessage = finalSucceeded
                    ? $"录制完成（{Path.GetFileName(finalOutputPath)}）"
                    : $"错误：{finalErrorMessage}",
                AccessibleFilePath = finalOutputPath,
                TempFilePath = tempFilePath,
                ErrorMessage = finalErrorMessage,
                IsStopWaitDelayed = false
            });
            if (ReferenceEquals(_activeSession, session))
            {
                _activeSession = null;
            }
        }

        PublishState(finalSnapshot);
        LogDiagnostic($"[会话 #{session.SessionId}] 会话已收口关闭，最终状态={finalState}，允许后续新录制。");

        return finalResult;
    }

    private void UpdateSessionSnapshot(
        RecordingSession session,
        RecordingState state,
        string statusMessage,
        bool isStopWaitDelayed)
    {
        RecordingSessionSnapshot? snapshotToPublish = null;
        lock (_syncRoot)
        {
            if (session.IsClosed || !ReferenceEquals(_activeSession, session))
            {
                return;
            }

            snapshotToPublish = CommitSnapshotLocked(session, _currentSnapshot with
            {
                SessionId = session.SessionId,
                State = state,
                StatusMessage = statusMessage,
                TempFilePath = session.TempFilePath,
                IsStopWaitDelayed = isStopWaitDelayed,
                // 仅在释放再次失败的终态快照里置为 true；进入 CleaningUp 重试释放等活动阶段时清除旧故障标记（S3-03）。
                HasUnreleasedResources = false
            });
        }

        if (snapshotToPublish is not null)
        {
            PublishState(snapshotToPublish);
        }
    }

    private static RecordingStartResult BuildFailedStartResult(
        RecordingSession session,
        RecordingStopResult stopResult,
        string? tempFilePath,
        string? fallbackError) => new()
    {
        Succeeded = false,
        SessionId = session.SessionId,
        FinalState = stopResult.FinalState,
        TempFilePath = tempFilePath,
        AccessibleFilePath = stopResult.OutputFilePath,
        ErrorMessage = stopResult.ErrorMessage ?? fallbackError
    };

    private RecordingSessionSnapshot CommitSnapshotLocked(RecordingSession session, RecordingSessionSnapshot snapshot)
    {
        long nextVersion = _stateVersion + 1;
        Volatile.Write(ref _stateVersion, nextVersion);
        var versioned = snapshot with { Version = nextVersion };
        _currentSnapshot = versioned;
        session.LastSnapshot = versioned;
        return versioned;
    }

    private void PublishState(RecordingSessionSnapshot snapshot) =>
        _stateBroadcaster.Publish(this, snapshot, _options.EventDispatcher);

    private void LogDiagnostic(string message)
    {
        var handler = DiagnosticLogged;
        if (handler is null) return;
        if (_options.EventDispatcher is not null) _options.EventDispatcher(() => handler(this, message));
        else handler(this, message);
    }
}
