using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VideoRecord.App.Models;
using VideoRecord.App.Services;

namespace VideoRecord.App.ViewModels;

/// <summary>
/// 主窗口视图模型与关窗协调器。
/// 职责：统一管理录制状态快照、计时显示、按钮可用性、输出目录与可用文件路径、错误提示，以及按会话归属的
///       按钮停录与关窗共享收尾、重复关窗、继续等待、确认强退和非阻塞文件系统访问。
/// 依赖：依赖 IScreenRecordingService、IUiTimer、IWindowInteractionHost 与 RecordingConfig/RecordingState 模型。
/// 生命周期边界：随主窗口创建；窗口关闭或强退前通过 Dispose() 停止计时并退订全部事件。
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private const int ForceExitCode = 2;
    private static readonly TimeSpan FolderProbeTimeout = TimeSpan.FromMilliseconds(200);

    private readonly IScreenRecordingService _recordingService;
    private readonly IUiTimer _durationTimer;
    private readonly IWindowInteractionHost _host;
    private readonly Func<DateTimeOffset> _utcNowProvider;
    private readonly Action<string>? _logSink;

    private long _lastAppliedSnapshotVersion;
    private DateTimeOffset? _recordingStartedAtUtc;
    private long _inFlightStopSessionId;
    private Task<RecordingStopResult>? _inFlightStopTask;
    private long _closingPendingSessionId;
    private long _approvedCloseSessionId;

    private RecordingState _currentState = RecordingState.Idle;
    private string _phaseLabel = "空闲";
    private string _statusMessage = "空闲，点击“开始录制”录制主屏与系统音频";
    private string _detailNotice = string.Empty;
    private string _outputDirectory;
    private string _elapsedDisplay = "00:00:00";
    private string? _accessibleFilePath;
    private string? _errorMessage;
    private bool _isStopWaitDelayed;
    private bool _hasUnreleasedResources;
    private bool _isPickingDirectory;
    private bool _isClosingPending;
    private bool _isForceExitDialogOpen;
    private bool _cleanupCompletedWhileDialogOpen;
    private bool _allowCloseAfterCleanup;

    /// <summary>当前窗口是否已获准执行停录后排队的真实关闭。</summary>
    internal bool IsDeferredCloseApproved => _allowCloseAfterCleanup;
    private bool _forceExitRequested;
    private bool _disposed;

    /// <summary>
    /// 初始化主窗口视图模型并订阅录制服务状态与计时器。
    /// </summary>
    /// <param name="recordingService">底层录制服务实例。</param>
    /// <param name="durationTimer">用于刷新录制时长的界面计时器。</param>
    /// <param name="host">窗口交互宿主（目录选择、资源管理器、弹窗与关窗）。</param>
    /// <param name="initialOutputDirectory">可选初始输出目录覆盖；为空时使用系统“视频\VideoRecord”。</param>
    /// <param name="utcNowProvider">可选 UTC 时间提供器（便于测试确定性验证计时）。</param>
    /// <param name="logSink">可选界面日志输出回调。</param>
    public MainViewModel(
        IScreenRecordingService recordingService,
        IUiTimer durationTimer,
        IWindowInteractionHost host,
        string? initialOutputDirectory = null,
        Func<DateTimeOffset>? utcNowProvider = null,
        Action<string>? logSink = null)
    {
        _recordingService = recordingService ?? throw new ArgumentNullException(nameof(recordingService));
        _durationTimer = durationTimer ?? throw new ArgumentNullException(nameof(durationTimer));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _utcNowProvider = utcNowProvider ?? (() => DateTimeOffset.UtcNow);
        _logSink = logSink;

        _outputDirectory = initialOutputDirectory is null || string.IsNullOrWhiteSpace(initialOutputDirectory)
            ? RecordingConfig.CreateDefault().OutputDirectory
            : initialOutputDirectory.Trim();

        _durationTimer.Tick += DurationTimer_Tick;
        _recordingService.StateChanged += RecordingService_StateChanged;
        _recordingService.DiagnosticLogged += RecordingService_DiagnosticLogged;

        ApplySnapshot(_recordingService.CurrentSnapshot);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>当前录制生命周期状态。</summary>
    public RecordingState CurrentState { get => _currentState; private set => SetField(ref _currentState, value); }

    /// <summary>当前阶段徽章文字。</summary>
    public string PhaseLabel { get => _phaseLabel; private set => SetField(ref _phaseLabel, value); }

    /// <summary>当前可读状态说明。</summary>
    public string StatusMessage { get => _statusMessage; private set => SetField(ref _statusMessage, value); }

    /// <summary>关键阶段提示文案（如 15 秒停录等待提示、关窗等待提示或错误原因摘要）。</summary>
    public string DetailNotice
    {
        get => _detailNotice;
        private set { if (SetField(ref _detailNotice, value)) OnPropertyChanged(nameof(HasDetailNotice)); }
    }

    /// <summary>是否有需要高亮展示的阶段或错误提示。</summary>
    public bool HasDetailNotice => !string.IsNullOrWhiteSpace(_detailNotice);

    /// <summary>当前选择的输出保存目录。</summary>
    public string OutputDirectory
    {
        get => _outputDirectory;
        private set { if (SetField(ref _outputDirectory, value)) OnPropertyChanged(nameof(CanOpenDirectory)); }
    }

    /// <summary>录制时长显示文本（格式 HH:mm:ss）。</summary>
    public string ElapsedDisplay { get => _elapsedDisplay; private set => SetField(ref _elapsedDisplay, value); }

    /// <summary>最近成功保存的 MP4 路径，或在失败/异常时仍可访问的不完整/临时文件路径。</summary>
    public string? AccessibleFilePath
    {
        get => _accessibleFilePath;
        private set
        {
            if (SetField(ref _accessibleFilePath, value))
            {
                OnPropertyChanged(nameof(HasAccessibleFilePath));
                OnPropertyChanged(nameof(CanOpenFileLocation));
                OnPropertyChanged(nameof(AccessibleFileDisplay));
            }
        }
    }

    /// <summary>界面展示用的可用文件路径文本。</summary>
    public string AccessibleFileDisplay => _accessibleFilePath is null || string.IsNullOrWhiteSpace(_accessibleFilePath)
        ? "暂无输出文件"
        : _accessibleFilePath;

    /// <summary>当前是否存在可访问的输出或保留文件路径。</summary>
    public bool HasAccessibleFilePath => !string.IsNullOrWhiteSpace(_accessibleFilePath);

    /// <summary>当前错误原因；非错误态为空。</summary>
    public string? ErrorMessage
    {
        get => _errorMessage;
        private set { if (SetField(ref _errorMessage, value)) OnPropertyChanged(nameof(HasError)); }
    }

    /// <summary>当前是否处于错误或存在失败提示状态。</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(_errorMessage);

    /// <summary>停录等待是否已超过 15 秒提示阈值。</summary>
    public bool IsStopWaitDelayed { get => _isStopWaitDelayed; private set => SetField(ref _isStopWaitDelayed, value); }

    /// <summary>是否存在尚未确认释放的旧会话原生资源。</summary>
    public bool HasUnreleasedResources { get => _hasUnreleasedResources; private set => SetField(ref _hasUnreleasedResources, value); }

    /// <summary>是否已收到关窗请求并正在等待当前收尾完成后自动关闭。</summary>
    public bool IsClosingPending
    {
        get => _isClosingPending;
        private set
        {
            if (SetField(ref _isClosingPending, value))
            {
                RefreshCommandStates();
                RefreshDetailNotice();
            }
        }
    }

    /// <summary>
    /// 是否允许开始新录制：仅在空闲或已完成清理的错误态、且未挂起或批准关窗时允许（S3-02）。
    /// </summary>
    public bool CanStart =>
        !_disposed
        && !_isClosingPending
        && !_allowCloseAfterCleanup
        && !_forceExitRequested
        && !_hasUnreleasedResources
        && _currentState is RecordingState.Idle or RecordingState.Error;

    /// <summary>
    /// 是否允许点击停止录制：录制中允许停止；仅当处于 Error 态且存在未确认释放资源时允许重试释放（CleaningUp 与已批准关窗期间禁用，S3-02/S3-03）。
    /// </summary>
    public bool CanStop =>
        !_disposed
        && !_isClosingPending
        && !_allowCloseAfterCleanup
        && !_forceExitRequested
        && (_currentState == RecordingState.Recording
            || (_currentState == RecordingState.Error && _hasUnreleasedResources));

    /// <summary>
    /// 停止按钮文案（正常为“停止录制”，Error 且存在未释放旧会话时提示“重试释放”）。
    /// </summary>
    public string StopButtonText =>
        _currentState == RecordingState.Error && _hasUnreleasedResources ? "重试释放" : "停止录制";

    /// <summary>
    /// 是否允许选择输出目录：仅在空闲或已完成清理的错误态、且未挂起关窗及未处于目录探测中时允许。
    /// </summary>
    public bool CanSelectDirectory => CanStart && !_isPickingDirectory;

    /// <summary>
    /// 是否允许打开当前输出目录。
    /// </summary>
    public bool CanOpenDirectory => !_disposed && !string.IsNullOrWhiteSpace(_outputDirectory);

    /// <summary>
    /// 是否允许在资源管理器中定位最近保存或保留的可用文件。
    /// </summary>
    public bool CanOpenFileLocation => !_disposed && !string.IsNullOrWhiteSpace(_accessibleFilePath);

    /// <summary>
    /// 当前是否已释放事件订阅与计时器（用于退出行为核验）。
    /// </summary>
    public bool IsDisposed => _disposed;

    /// <summary>
    /// 发起一次新的主屏与系统音频录制。
    /// </summary>
    /// <param name="nativeLogPath">可选的 ScreenRecorderLib 原生诊断日志路径。</param>
    /// <returns>录制启动结果。</returns>
    public async Task<RecordingStartResult> StartRecordingAsync(string? nativeLogPath = null)
    {
        if (!CanStart)
        {
            string reason = _allowCloseAfterCleanup || _isClosingPending || _forceExitRequested
                ? "窗口正在关闭，禁止开启新录制。"
                : _hasUnreleasedResources
                    ? "旧会话原生资源尚未确认释放，禁止开启新录制。"
                    : $"当前处于 {PhaseLabel}，暂不允许开始新录制。";
            AppendLog($"[界面] 忽略开始请求：{reason}");
            return new RecordingStartResult
            {
                Succeeded = false,
                FinalState = CurrentState,
                ErrorMessage = reason,
                RejectedByReentrancy = true
            };
        }

        _recordingStartedAtUtc = null;
        ElapsedDisplay = "00:00:00";
        ErrorMessage = null;
        AccessibleFilePath = null;

        var config = RecordingConfig.CreateDefault() with
        {
            OutputDirectory = OutputDirectory
        };

        AppendLog(
            $"[界面] 启动配置: Dir={config.OutputDirectory}, API={config.CaptureApi}, FPS={config.Framerate}, " +
            $"CFR={config.IsFixedFramerate}, FragmentedMp4={config.IsFragmentedMp4Enabled}, " +
            $"HW={config.IsHardwareEncodingEnabled}, BitrateMode={config.BitrateMode}, Bitrate={config.BitrateBps}, Audio={config.IsAudioEnabled}");

        RecordingStartResult startResult = await _recordingService.StartAsync(config, nativeLogPath);
        if (_disposed)
        {
            return startResult;
        }

        RecordingSessionSnapshot latestSnapshot = _recordingService.CurrentSnapshot;
        ApplySnapshot(latestSnapshot);

        // 按会话归属校验迟到的启动结果，禁止旧会话结果覆盖新会话界面状态（S3-02）。
        bool isStaleStartResult = startResult.SessionId > 0
            && latestSnapshot.SessionId > 0
            && latestSnapshot.SessionId != startResult.SessionId;
        if (isStaleStartResult)
        {
            AppendLog($"[界面] 忽略迟到的旧会话 #{startResult.SessionId} 启动结果（当前会话 #{latestSnapshot.SessionId}）。");
            return startResult;
        }

        if (startResult.Succeeded)
        {
            if (CurrentState == RecordingState.Recording)
            {
                AppendLog($"[界面] 会话 #{startResult.SessionId} 录制已开始，临时文件={startResult.TempFilePath}");
            }
            else
            {
                AppendLog($"[界面] 会话 #{startResult.SessionId} 启动已确认，但当前已切入状态 {CurrentState}。");
            }
        }
        else if (!startResult.RejectedByReentrancy)
        {
            // 同会话迟到的启动失败结果必须尊重服务更新后的最新快照（如释放重试已删除零字节文件并清空路径，S3-04），
            // 仅在无会话编号的预检失败或当前错误文案为空时才使用结果字段兜底。
            bool sameSessionAuthoritative = startResult.SessionId > 0
                && latestSnapshot.SessionId == startResult.SessionId;
            if (!sameSessionAuthoritative)
            {
                if (!string.IsNullOrWhiteSpace(startResult.ErrorMessage))
                {
                    ErrorMessage = startResult.ErrorMessage;
                }
                AccessibleFilePath = string.IsNullOrWhiteSpace(startResult.AccessibleFilePath)
                    ? null
                    : startResult.AccessibleFilePath;
            }
            else if (latestSnapshot.State == RecordingState.Error
                && string.IsNullOrWhiteSpace(ErrorMessage)
                && !string.IsNullOrWhiteSpace(startResult.ErrorMessage))
            {
                ErrorMessage = startResult.ErrorMessage;
            }

            RefreshDetailNotice();
            AppendLog($"[界面] 启动未成功：{startResult.ErrorMessage}");
        }

        return startResult;
    }

    /// <summary>
    /// 通过界面按钮触发停止录制（或重试释放），与关窗共享同一按会话归属的幂等收尾任务。
    /// </summary>
    /// <returns>收尾结果。</returns>
    public Task<RecordingStopResult> StopRecordingAsync()
    {
        return ExecuteSharedStopAsync("停止按钮");
    }

    /// <summary>
    /// 异步探测当前目录可用性并在空闲/可重试错误态下弹出目录选择框；避免在 UI 线程同步探测慢卷（S3-05）。
    /// </summary>
    /// <returns>是否成功更新了输出目录。</returns>
    public async Task<bool> SelectOutputDirectoryAsync()
    {
        if (!CanSelectDirectory)
        {
            AppendLog($"[界面] 当前状态（{PhaseLabel}）禁止切换保存目录。");
            return false;
        }

        _isPickingDirectory = true;
        RefreshCommandStates();
        string initialDirForDialog = string.Empty;
        try
        {
            string candidate = OutputDirectory;
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                // 将 Directory.Exists 移出 Dispatcher 并设短超时，避免断连网络盘阻塞目录弹窗打开（S3-05）。
                Task<bool> probeTask = Task.Run(() =>
                {
                    try
                    {
                        return Directory.Exists(candidate);
                    }
                    catch
                    {
                        return false;
                    }
                });

                Task completed = await Task.WhenAny(probeTask, Task.Delay(FolderProbeTimeout));
                if (ReferenceEquals(completed, probeTask) && await probeTask)
                {
                    initialDirForDialog = candidate;
                }
            }

            if (_disposed)
            {
                return false;
            }

            ApplySnapshot(_recordingService.CurrentSnapshot);
            if (!CanStart)
            {
                AppendLog($"[界面] 目录探测期间已进入 {PhaseLabel}，已取消目录选择。");
                return false;
            }

            string? selected = _host.PickFolder(initialDirForDialog);
            if (_disposed || selected is null || string.IsNullOrWhiteSpace(selected))
            {
                return false;
            }

            ApplySnapshot(_recordingService.CurrentSnapshot);
            if (!CanStart)
            {
                AppendLog($"[界面] 选择目录返回时已进入 {PhaseLabel}，已忽略本次目录变更。");
                return false;
            }

            OutputDirectory = selected.Trim();
            AppendLog($"[界面] 已更新保存目录：{OutputDirectory}");
            return true;
        }
        catch (COMException ex)
        {
            ErrorMessage = $"无法选择保存目录：{ex.Message}";
            RefreshDetailNotice();
            AppendLog($"[界面] {ErrorMessage}（HRESULT 0x{ex.HResult:X8}）");
            return false;
        }
        finally
        {
            _isPickingDirectory = false;
            RefreshCommandStates();
        }
    }

    /// <summary>
    /// 在后台线程验证/创建目录并在系统资源管理器中打开，避免慢卷或失联路径阻塞 WPF Dispatcher（S3-05）。
    /// </summary>
    /// <returns>是否成功发起打开操作。</returns>
    public async Task<bool> OpenOutputDirectoryAsync()
    {
        if (!CanOpenDirectory)
        {
            return false;
        }

        long initiatedSessionId = _recordingService.CurrentSnapshot.SessionId;
        string targetDirectory = OutputDirectory;
        try
        {
            await Task.Run(() =>
            {
                if (!Directory.Exists(targetDirectory))
                {
                    Directory.CreateDirectory(targetDirectory);
                }

                _host.OpenDirectory(targetDirectory);
            });
            return true;
        }
        catch (Exception ex)
        {
            string errorText = $"无法打开保存目录（{targetDirectory}）：{ex.Message}";
            if (CanApplyShellFeedback(initiatedSessionId, allowDuringRecording: true)
                && string.Equals(OutputDirectory, targetDirectory, StringComparison.OrdinalIgnoreCase))
            {
                ErrorMessage = errorText;
                RefreshDetailNotice();
            }
            AppendLog($"[界面] {errorText}");
            return false;
        }
    }

    /// <summary>
    /// 在后台线程校验路径并在系统资源管理器中定位可用文件，避免慢卷阻塞 WPF Dispatcher（S3-05），
    /// 且迟到的回退或错误反馈遵守当前会话与关窗/收尾阶段，不覆盖更高优先级提示（S3-06）。
    /// </summary>
    /// <returns>是否成功发起定位操作。</returns>
    public async Task<bool> OpenAccessibleFileAsync()
    {
        string? targetFile = AccessibleFilePath;
        if (!CanOpenFileLocation || targetFile is null || string.IsNullOrWhiteSpace(targetFile))
        {
            return false;
        }

        long initiatedSessionId = _recordingService.CurrentSnapshot.SessionId;
        try
        {
            (bool opened, string? fallbackNotice, string? error) = await Task.Run(() =>
            {
                if (File.Exists(targetFile))
                {
                    _host.OpenFileLocation(targetFile);
                    return (true, (string?)null, (string?)null);
                }

                string? parentDir = Path.GetDirectoryName(targetFile);
                if (!string.IsNullOrWhiteSpace(parentDir) && Directory.Exists(parentDir))
                {
                    _host.OpenDirectory(parentDir);
                    return (true, $"原文件已不存在，已为您打开所在目录：{parentDir}", (string?)null);
                }

                return (false, (string?)null, $"文件或所在目录已不存在：{targetFile}");
            });

            if (_disposed)
            {
                return opened;
            }

            // 遵守 S3-06：若后台定位完成时已切换会话、路径已变更或正在收尾/关窗等待，绝不覆盖当前提示。
            bool canApply = CanApplyShellFeedback(initiatedSessionId, allowDuringRecording: false)
                && string.Equals(AccessibleFilePath, targetFile, StringComparison.OrdinalIgnoreCase);
            if (!canApply)
            {
                string? lateText = fallbackNotice ?? error;
                if (!string.IsNullOrWhiteSpace(lateText))
                {
                    AppendLog($"[界面] 忽略已过期的文件定位反馈（原会话 #{initiatedSessionId}，当前阶段={PhaseLabel}）：{lateText}");
                }
                return opened;
            }

            if (fallbackNotice is not null)
            {
                DetailNotice = fallbackNotice;
            }
            if (error is not null)
            {
                ErrorMessage = error;
                RefreshDetailNotice();
                AppendLog($"[界面] {error}");
            }

            return opened;
        }
        catch (Exception ex)
        {
            string errorText = $"无法定位文件（{targetFile}）：{ex.Message}";
            if (CanApplyShellFeedback(initiatedSessionId, allowDuringRecording: false)
                && string.Equals(AccessibleFilePath, targetFile, StringComparison.OrdinalIgnoreCase))
            {
                ErrorMessage = errorText;
                RefreshDetailNotice();
            }
            AppendLog($"[界面] {errorText}");
            return false;
        }
    }

    /// <summary>
    /// 处理主窗口 Closing 事件，协调正常关闭、按会话归属的共享收尾、重复关窗、继续等待与确认强退。
    /// </summary>
    /// <returns>返回 true 允许窗口立即关闭；返回 false 表示已拦截关闭（e.Cancel = true）。</returns>
    public bool HandleWindowClosing()
    {
        if (_disposed || _forceExitRequested)
        {
            return true;
        }

        RecordingSessionSnapshot liveSnapshot = _recordingService.CurrentSnapshot;
        ApplySnapshot(liveSnapshot);

        bool isActiveOrCleanup = liveSnapshot.State is RecordingState.Starting
            or RecordingState.Recording
            or RecordingState.Stopping
            or RecordingState.CleaningUp;

        // 执行延迟关闭时必须再次核对当前会话与收尾状态，绝不凭旧放行标记绕过新会话收尾（S3-02）。
        if (_allowCloseAfterCleanup)
        {
            bool matchesApprovedSession = _approvedCloseSessionId == 0
                || liveSnapshot.SessionId == 0
                || liveSnapshot.SessionId == _approvedCloseSessionId;
            if (!isActiveOrCleanup && !liveSnapshot.HasUnreleasedResources && matchesApprovedSession)
            {
                return true;
            }

            _allowCloseAfterCleanup = false;
            _approvedCloseSessionId = 0;
            RefreshCommandStates();
            AppendLog($"[界面][关窗] 延迟关闭核验发现新会话 #{liveSnapshot.SessionId}（状态={liveSnapshot.State}），已撤销旧放行并拦截关窗。");
        }

        if (!isActiveOrCleanup && !liveSnapshot.HasUnreleasedResources)
        {
            return true;
        }

        // 优先处理活动/清理阶段（含重试释放进入 CleaningUp），避免旧故障标记抢走首次关窗挂起路径（S3-03）。
        if (isActiveOrCleanup)
        {
            if (!IsClosingPending || (_closingPendingSessionId > 0 && _closingPendingSessionId != liveSnapshot.SessionId))
            {
                _closingPendingSessionId = liveSnapshot.SessionId;
                IsClosingPending = true;
                AppendLog($"[界面][关窗] 会话 #{liveSnapshot.SessionId} 当前状态={liveSnapshot.State}，已拦截关窗并共享同一停录收尾流程...");
                _ = ExecuteSharedStopAsync("关闭窗口", liveSnapshot.SessionId);
                return false;
            }

            (string phaseTitle, string detail) = BuildForceExitPromptText(liveSnapshot);
            return PromptForceExitIfAllowed(phaseTitle, detail);
        }

        // 仅当处于非活动态（Error）且存在未确认释放资源时，直接提示确认强退。
        return PromptForceExitIfAllowed(
            "存在未确认释放的原生资源",
            "上一次录制的原生资源释放失败，当前仍保留临时文件与独占句柄。\n" +
            "选择“是”将强制退出（可能导致临时文件损坏或残留）；选择“否”将留在界面以便重试释放。");
    }

    /// <summary>
    /// 停止计时器并退订全部事件，确保窗口关闭后无残留计时器与引用。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _durationTimer.Stop();
        _durationTimer.Tick -= DurationTimer_Tick;
        _durationTimer.Dispose();

        _recordingService.StateChanged -= RecordingService_StateChanged;
        _recordingService.DiagnosticLogged -= RecordingService_DiagnosticLogged;
    }

    // -------------------------------------------------------------------------
    // 按会话归属的共享停录与关窗收尾协调（S3-01 / S3-02 / S3-03）
    // -------------------------------------------------------------------------

    private async Task<RecordingStopResult> ExecuteSharedStopAsync(string triggerSource, long? requestedSessionId = null)
    {
        RecordingSessionSnapshot liveSnapshot = _recordingService.CurrentSnapshot;
        long targetSessionId = requestedSessionId ?? liveSnapshot.SessionId;

        Task<RecordingStopResult> stopTask;
        // 严格按会话编号复用共享任务，防止新会话误复用旧会话尚未返回延续的停录任务（S3-02）。
        if (_inFlightStopTask is { IsCompleted: false } existingTask
            && targetSessionId > 0
            && _inFlightStopSessionId == targetSessionId)
        {
            AppendLog($"[界面][{triggerSource}] 会话 #{targetSessionId} 复用正在进行的共享收尾任务。");
            stopTask = existingTask;
        }
        else
        {
            stopTask = _recordingService.StopAsync();
            _inFlightStopSessionId = targetSessionId;
            _inFlightStopTask = stopTask;
        }

        RecordingStopResult stopResult;
        try
        {
            stopResult = await stopTask;
        }
        finally
        {
            if (ReferenceEquals(_inFlightStopTask, stopTask))
            {
                _inFlightStopTask = null;
                _inFlightStopSessionId = 0;
            }
        }

        if (_disposed || _forceExitRequested)
        {
            return stopResult;
        }

        RecordingSessionSnapshot postSnapshot = _recordingService.CurrentSnapshot;
        ApplySnapshot(postSnapshot);

        // 若旧会话停录结果在新会话开始后才返回，绝不覆盖新会话界面路径/错误或放行新会话关窗（S3-02）。
        bool isStaleSessionResult = stopResult.SessionId > 0
            && postSnapshot.SessionId > 0
            && postSnapshot.SessionId != stopResult.SessionId;
        if (isStaleSessionResult)
        {
            AppendLog(
                $"[界面][{triggerSource}] 忽略迟到的旧会话 #{stopResult.SessionId} 收尾结果（当前活动会话 #{postSnapshot.SessionId}，状态={postSnapshot.State}）。");
            return stopResult;
        }

        // 同会话迟到的停录结果必须尊重服务更新后的最新快照（例如释放重试已删除零字节文件，S3-04），
        // 仅在无会话编号的最小桩或当前错误文案为空时才使用结果字段兜底。
        bool sameSessionAuthoritative = stopResult.SessionId > 0
            && postSnapshot.SessionId == stopResult.SessionId;
        if (!sameSessionAuthoritative && postSnapshot.State is RecordingState.Idle or RecordingState.Error)
        {
            AccessibleFilePath = string.IsNullOrWhiteSpace(stopResult.OutputFilePath)
                ? null
                : stopResult.OutputFilePath;
            if (!stopResult.Succeeded && !string.IsNullOrWhiteSpace(stopResult.ErrorMessage))
            {
                ErrorMessage = stopResult.ErrorMessage;
            }
        }
        else if (sameSessionAuthoritative
            && postSnapshot.State == RecordingState.Error
            && string.IsNullOrWhiteSpace(ErrorMessage)
            && !stopResult.Succeeded
            && !string.IsNullOrWhiteSpace(stopResult.ErrorMessage))
        {
            ErrorMessage = stopResult.ErrorMessage;
        }
        RefreshDetailNotice();

        AppendLog(
            $"[界面][{triggerSource}] 会话 #{stopResult.SessionId} 收尾完成: Succeeded={stopResult.Succeeded}, " +
            $"FinalState={stopResult.FinalState}, Output={stopResult.OutputFilePath ?? "<none>"}, " +
            $"StopToTerminal={stopResult.StopToTerminalMs} ms, Dispose={stopResult.DisposeMs} ms (Count={stopResult.DisposeCount})");

        bool matchesPendingClose = IsClosingPending
            && (_closingPendingSessionId == 0
                || stopResult.SessionId == 0
                || _closingPendingSessionId == stopResult.SessionId);
        if (matchesPendingClose)
        {
            bool postIsActive = postSnapshot.State is RecordingState.Starting
                or RecordingState.Recording
                or RecordingState.Stopping
                or RecordingState.CleaningUp;
            if (postIsActive)
            {
                return stopResult;
            }

            if (postSnapshot.HasUnreleasedResources)
            {
                _closingPendingSessionId = 0;
                IsClosingPending = false;
                AppendLog("[界面][关窗] 原生资源释放失败，已取消自动关窗；请重试释放或再次关窗确认强制退出。");
                return stopResult;
            }

            if (_isForceExitDialogOpen)
            {
                _cleanupCompletedWhileDialogOpen = true;
                AppendLog("[界面][关窗] 收尾已在确认框显示期间完成，等待用户关闭确认框后直接放行关窗。");
                return stopResult;
            }

            CompleteDeferredWindowClose(postSnapshot.SessionId);
        }

        return stopResult;
    }

    private bool PromptForceExitIfAllowed(string phaseTitle, string detailMessage)
    {
        if (_isForceExitDialogOpen || _forceExitRequested || _disposed)
        {
            return false;
        }

        _isForceExitDialogOpen = true;
        _cleanupCompletedWhileDialogOpen = false;
        bool confirmedForceExit;
        try
        {
            confirmedForceExit = _host.ConfirmForceExit(phaseTitle, detailMessage);
        }
        finally
        {
            _isForceExitDialogOpen = false;
        }

        if (confirmedForceExit)
        {
            _forceExitRequested = true;
            AppendLog($"[界面][关窗] 用户在“{phaseTitle}”阶段确认强制退出，即将终止进程（退出码={ForceExitCode}）。");
            Dispose();
            _host.ForceExitProcess(ForceExitCode);
            return false;
        }

        AppendLog($"[界面][关窗] 用户在“{phaseTitle}”阶段选择继续等待收尾完成。");

        RecordingSessionSnapshot afterDialogSnapshot = _recordingService.CurrentSnapshot;
        ApplySnapshot(afterDialogSnapshot);
        bool matchesSession = _closingPendingSessionId == 0
            || afterDialogSnapshot.SessionId == 0
            || afterDialogSnapshot.SessionId == _closingPendingSessionId;
        bool canCloseNow = matchesSession
            && (_cleanupCompletedWhileDialogOpen
                || (afterDialogSnapshot.State is RecordingState.Idle or RecordingState.Error
                    && !afterDialogSnapshot.HasUnreleasedResources));
        if (IsClosingPending && canCloseNow)
        {
            // 严格遵守 S3-01：此时仍处于外层 WPF Window.Closing 调用栈内，绝不同步调用 Window.Close()，
            // 直接返回 true 放行本次外层关窗事件，避免 VerifyNotClosing 重入异常并确保仅触发一次 Closed。
            _allowCloseAfterCleanup = true;
            _approvedCloseSessionId = afterDialogSnapshot.SessionId;
            _closingPendingSessionId = 0;
            IsClosingPending = false;
            RefreshCommandStates();
            AppendLog("[界面][关窗] 收尾已在确认框期间完成，直接放行本次关窗事件。");
            return true;
        }

        return false;
    }

    private void CompleteDeferredWindowClose(long sessionId)
    {
        if (_allowCloseAfterCleanup || _forceExitRequested || _disposed) return;

        // 先设已批准关闭标记再清除挂起状态，确保从批准关闭到实际 Closed 期间开始/停止按钮持续保持禁用（S3-02）。
        _allowCloseAfterCleanup = true;
        _approvedCloseSessionId = sessionId;
        _closingPendingSessionId = 0;
        IsClosingPending = false;
        RefreshCommandStates();
        AppendLog($"[界面][关窗] 会话 #{sessionId} 收尾已完成，执行挂起的窗口正常关闭。");
        _host.RequestWindowClose();
    }

    private bool CanApplyShellFeedback(long initiatedSessionId, bool allowDuringRecording)
    {
        if (_disposed || _forceExitRequested || _allowCloseAfterCleanup || IsClosingPending) return false;

        RecordingSessionSnapshot liveSnapshot = _recordingService.CurrentSnapshot;
        ApplySnapshot(liveSnapshot);
        if (IsClosingPending || _allowCloseAfterCleanup || IsStopWaitDelayed) return false;

        bool blockedState = liveSnapshot.State is RecordingState.Starting
            or RecordingState.Stopping
            or RecordingState.CleaningUp
            || (!allowDuringRecording && liveSnapshot.State == RecordingState.Recording);
        return !blockedState && liveSnapshot.SessionId == initiatedSessionId;
    }

    private static (string PhaseTitle, string DetailMessage) BuildForceExitPromptText(RecordingSessionSnapshot snapshot)
    {
        string phaseTitle = snapshot.State switch
        {
            RecordingState.Starting => "启动中（等待录制库响应）",
            RecordingState.Recording => "正在停止录制",
            RecordingState.Stopping when snapshot.IsStopWaitDelayed => "停止中（等待终态已超过 15 秒）",
            RecordingState.Stopping => "停止中（等待录制终态回调）",
            RecordingState.CleaningUp => "后台清理释放中（终态已到达，释放仍在进行）",
            _ => "正在收尾"
        };

        string detail =
            $"当前阶段：{phaseTitle}\n" +
            $"状态说明：{snapshot.StatusMessage}\n\n" +
            "强制退出可能导致本次录制文件损坏、无法播放或在输出目录残留临时文件。\n" +
            "是否确认强制退出？选择“否”将继续等待当前收尾完成并自动关闭窗口。";

        return (phaseTitle, detail);
    }

    // -------------------------------------------------------------------------
    // 服务状态快照同步与录制计时
    // -------------------------------------------------------------------------

    private void RecordingService_StateChanged(object? sender, RecordingSessionSnapshot snapshot)
    {
        if (!_disposed) ApplySnapshot(snapshot);
    }

    private void RecordingService_DiagnosticLogged(object? sender, string message)
    {
        if (!_disposed) AppendLog(message);
    }

    private void ApplySnapshot(RecordingSessionSnapshot snapshot)
    {
        if (snapshot.Version > 0 && snapshot.Version <= _lastAppliedSnapshotVersion) return;
        if (snapshot.Version > 0) _lastAppliedSnapshotVersion = snapshot.Version;

        CurrentState = snapshot.State;
        IsStopWaitDelayed = snapshot.IsStopWaitDelayed;
        HasUnreleasedResources = snapshot.HasUnreleasedResources;
        StatusMessage = snapshot.StatusMessage;
        PhaseLabel = FormatPhaseLabel(snapshot);

        // 在 Starting/Idle/Error 等边界态严格以快照为准同步路径（空路径立即清除，S3-04），
        // 避免零字节临时文件删除后仍残留旧路径并误启用“定位文件”。
        if (snapshot.State is RecordingState.Starting or RecordingState.Idle or RecordingState.Error)
        {
            AccessibleFilePath = string.IsNullOrWhiteSpace(snapshot.AccessibleFilePath) ? null : snapshot.AccessibleFilePath;
        }
        else if (!string.IsNullOrWhiteSpace(snapshot.AccessibleFilePath))
        {
            AccessibleFilePath = snapshot.AccessibleFilePath;
        }

        if (snapshot.State == RecordingState.Error)
        {
            ErrorMessage = string.IsNullOrWhiteSpace(snapshot.ErrorMessage) ? snapshot.StatusMessage : snapshot.ErrorMessage;
        }
        else if (snapshot.State is RecordingState.Starting or RecordingState.Recording)
        {
            ErrorMessage = null;
        }

        UpdateTimerForState(snapshot);
        RefreshCommandStates();
        RefreshDetailNotice();
    }

    private void UpdateTimerForState(RecordingSessionSnapshot snapshot)
    {
        if (snapshot.State == RecordingState.Recording)
        {
            _recordingStartedAtUtc ??= snapshot.RecordingStartedAtUtc ?? _utcNowProvider();
            UpdateElapsedDisplay();
            if (!_durationTimer.IsRunning) _durationTimer.Start();
            return;
        }

        if (_durationTimer.IsRunning) _durationTimer.Stop();
        if (snapshot.State == RecordingState.Starting)
        {
            _recordingStartedAtUtc = null;
            ElapsedDisplay = "00:00:00";
        }
    }

    private void DurationTimer_Tick(object? sender, EventArgs e)
    {
        if (_disposed || CurrentState != RecordingState.Recording || !_recordingStartedAtUtc.HasValue)
        {
            _durationTimer.Stop();
            return;
        }
        UpdateElapsedDisplay();
    }

    private void UpdateElapsedDisplay()
    {
        if (!_recordingStartedAtUtc.HasValue)
        {
            ElapsedDisplay = "00:00:00";
            return;
        }

        TimeSpan elapsed = _utcNowProvider() - _recordingStartedAtUtc.Value;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        ElapsedDisplay = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
    }

    private static string FormatPhaseLabel(RecordingSessionSnapshot snapshot) => snapshot.State switch
    {
        RecordingState.Idle => "空闲",
        RecordingState.Starting => "启动中",
        RecordingState.Recording => "录制中",
        RecordingState.Stopping when snapshot.IsStopWaitDelayed => "停止中（超过 15 秒）",
        RecordingState.Stopping => "停止中",
        RecordingState.CleaningUp => "清理释放中",
        RecordingState.Error when snapshot.HasUnreleasedResources => "错误（资源未释放）",
        RecordingState.Error => "错误",
        _ => snapshot.State.ToString()
    };

    private void RefreshCommandStates()
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(StopButtonText));
        OnPropertyChanged(nameof(CanSelectDirectory));
        OnPropertyChanged(nameof(CanOpenDirectory));
        OnPropertyChanged(nameof(CanOpenFileLocation));
    }

    private void RefreshDetailNotice()
    {
        if (IsClosingPending)
        {
            string stageText = CurrentState switch
            {
                RecordingState.Starting => "启动中收到关窗请求，正在等待启动收敛并停录",
                RecordingState.Stopping when IsStopWaitDelayed => "停录等待终态已超过 15 秒，仍在收尾中",
                RecordingState.Stopping => "正在等待录制库终态回调",
                RecordingState.CleaningUp => "终态已到达，正在后台释放录制资源并处理输出文件",
                _ => "正在完成停录与释放"
            };
            DetailNotice = $"{stageText}，完成后将自动关闭窗口（再次点击关闭可选择继续等待或强制退出）。";
            return;
        }

        if (CurrentState == RecordingState.Stopping && IsStopWaitDelayed)
        {
            DetailNotice = "停录等待终态已超过 15 秒，仍在收尾中，界面保持响应；请继续等待或点击关闭窗口选择强退。";
            return;
        }

        if (CurrentState == RecordingState.CleaningUp)
        {
            DetailNotice = "终态已到达，正在后台释放原生录制资源并提交文件，请稍候（释放完成前禁止开始新录制）。";
            return;
        }

        if (!string.IsNullOrWhiteSpace(ErrorMessage))
        {
            DetailNotice = string.IsNullOrWhiteSpace(AccessibleFilePath)
                ? $"错误：{ErrorMessage}"
                : $"错误：{ErrorMessage}｜可用路径：{AccessibleFilePath}";
            return;
        }

        DetailNotice = string.Empty;
    }

    private void AppendLog(string message) => _logSink?.Invoke(message);

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
