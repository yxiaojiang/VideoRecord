using System.Diagnostics;
using System.IO;
using VideoRecord.App.Models;

namespace VideoRecord.App.Services;

/// <summary>
/// 启动等待阶段的内部信号。
/// </summary>
internal sealed record StartSignal(bool Succeeded, string? ErrorMessage, bool IsTimeoutOrCancelled);

/// <summary>
/// 停录或录制中终态回调的内部信号。
/// </summary>
internal sealed record TerminalSignal(bool Succeeded, string? ReportedFilePath, string? ErrorMessage, long StopToTerminalMs);

/// <summary>
/// 后台启动准备阶段的内部执行结果。
/// </summary>
internal readonly record struct BackgroundStartPrep(string? PreStartError, string? CleanupError, bool IsOutcomeUnknown)
{
    public static BackgroundStartPrep Ok() => new(null, null, false);
    public static BackgroundStartPrep PreStartFailed(string err) => new(err, null, false);
    public static BackgroundStartPrep CleanupRequired(string err, bool isOutcomeUnknown) => new(null, err, isOutcomeUnknown);
}

/// <summary>
/// 停录与等待终态阶段的内部执行结果。
/// </summary>
internal sealed record StopWaitOutcome(
    TerminalSignal? TerminalSignal,
    string? FailureMessage,
    bool IsOutcomeUnknown,
    long StopToTerminalMs);

/// <summary>
/// 单次会话后台释放原生 Recorder 与关闭独占输出流的结果。
/// </summary>
internal sealed record SessionResourceReleaseResult(
    bool RecorderDisposeSucceeded,
    string? RecorderDisposeError,
    string? FlushError,
    string? StreamDisposeError,
    long DisposeMs,
    int DisposeCount);

/// <summary>
/// 单次录制会话的状态与资源归属容器。
/// 职责：将单次录制的会话 ID、配置快照、临时路径、独占输出流、Recorder 实例、事件委托与收尾任务绑定在同一对象生命周期内。
/// 依赖：依赖 RecordingConfig、RecordingStopResult 与 IRecorderInstance。
/// 生命周期边界：由 ScreenRecordingService.StartAsync 创建，收尾关闭后即不可再接收回调并随引用清空回收。
/// </summary>
internal sealed class RecordingSession
{
    public RecordingSession(long sessionId, RecordingConfig config)
    {
        SessionId = sessionId;
        Config = config;
    }

    public long SessionId { get; }
    public RecordingConfig Config { get; }
    public DateTime StartedAtLocal { get; set; }
    public RecordingSessionSnapshot? LastSnapshot { get; set; }
    public RecordingStopResult? FinalStopResult { get; set; }

    public string? TempFilePath { get; set; }
    public Stream? TempFileStream { get; set; }
    public IRecorderInstance? Recorder { get; set; }
    public Stopwatch StopClock { get; } = new();

    public TaskCompletionSource<StartSignal> StartTcs { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource<TerminalSignal> TerminalTcs { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource<bool> StartFlowSettledTcs { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource<RecordingStopResult> FailedStartResultTcs { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<RecordingStopResult>? CleanupTask { get; set; }
    public bool StopRequestedDuringStart { get; set; }
    public bool CleanupStarted { get; set; }
    public bool IsActiveReleaseEntered { get; set; }
    public bool HasUnreleasedResources { get; set; }
    public bool OutcomeMarkedUnknown { get; set; }
    public bool IsClosed { get; set; }
    public int DisposedFlag;
    public int DisposeCount;

    private EventHandler<BackendRecorderStatus>? _onStatusChanged;
    private EventHandler<string>? _onRecordingCompleted;
    private EventHandler<string>? _onRecordingFailed;

    /// <summary>
    /// 将带有当前会话归属的回调绑定到指定的底层录制器实例。
    /// </summary>
    public void BindEvents(
        IRecorderInstance recorder,
        Action<RecordingSession, BackendRecorderStatus> onStatus,
        Action<RecordingSession, string> onCompleted,
        Action<RecordingSession, string> onFailed)
    {
        _onStatusChanged = (_, status) => onStatus(this, status);
        _onRecordingCompleted = (_, path) => onCompleted(this, path);
        _onRecordingFailed = (_, err) => onFailed(this, err);

        recorder.StatusChanged += _onStatusChanged;
        recorder.RecordingCompleted += _onRecordingCompleted;
        recorder.RecordingFailed += _onRecordingFailed;
    }

    /// <summary>
    /// 从底层录制器退订本会话的所有事件，防止退订后的非必要派发。
    /// </summary>
    public void UnbindEvents(IRecorderInstance? recorder)
    {
        if (recorder is null)
        {
            return;
        }

        if (_onStatusChanged is not null)
        {
            recorder.StatusChanged -= _onStatusChanged;
            _onStatusChanged = null;
        }

        if (_onRecordingCompleted is not null)
        {
            recorder.RecordingCompleted -= _onRecordingCompleted;
            _onRecordingCompleted = null;
        }

        if (_onRecordingFailed is not null)
        {
            recorder.RecordingFailed -= _onRecordingFailed;
            _onRecordingFailed = null;
        }
    }

    /// <summary>
    /// 在后台线程释放本次会话独占持有的原生 Recorder 与文件流。
    /// 原生 Dispose() 失败时绝不关闭独占流（交由调用方挂回会话保持所有权）；
    /// 原生 Dispose() 确认成功后，用 try/finally 确保即使 Flush() 抛异常也一定会关闭流句柄。
    /// </summary>
    public async Task<SessionResourceReleaseResult> ReleaseResourcesAsync(
        IRecorderInstance? recorderToDispose,
        Stream? streamToClose,
        Action<string> logDiagnostic)
    {
        UnbindEvents(recorderToDispose);

        long disposeMs = -1;
        bool recorderDisposeSucceeded = true;
        string? recorderDisposeError = null;

        if (recorderToDispose is not null && Interlocked.Exchange(ref DisposedFlag, 1) == 0)
        {
            var disposeSw = Stopwatch.StartNew();
            try
            {
                await Task.Run(() => recorderToDispose.Dispose());
                disposeSw.Stop();
                disposeMs = disposeSw.ElapsedMilliseconds;
                if (!recorderToDispose.IsDisposeConfirmed)
                {
                    recorderDisposeSucceeded = false;
                    recorderDisposeError = "后台释放 Recorder 返回但底层未确认释放完成。";
                    logDiagnostic($"[会话 #{SessionId}] {recorderDisposeError}");
                }
                else
                {
                    Interlocked.Increment(ref DisposeCount);
                    logDiagnostic(
                        $"[会话 #{SessionId}] 后台 Dispose() 已确认完成（累计释放次数={DisposeCount}），耗时 {disposeMs} ms。");
                }
            }
            catch (Exception ex)
            {
                disposeSw.Stop();
                disposeMs = disposeSw.ElapsedMilliseconds;
                recorderDisposeSucceeded = false;
                recorderDisposeError = $"后台释放 Recorder 异常：{ex.Message}";
                logDiagnostic($"[会话 #{SessionId}] {recorderDisposeError}");
            }
        }

        if (!recorderDisposeSucceeded)
        {
            return new SessionResourceReleaseResult(false, recorderDisposeError, null, null, disposeMs, DisposeCount);
        }

        string? flushError = null;
        string? streamDisposeError = null;
        if (streamToClose is not null)
        {
            await Task.Run(() =>
            {
                try
                {
                    streamToClose.Flush();
                }
                catch (Exception ex)
                {
                    flushError = $"刷新临时输出流异常：{ex.Message}";
                }
                finally
                {
                    try
                    {
                        streamToClose.Dispose();
                    }
                    catch (Exception ex)
                    {
                        streamDisposeError = $"关闭临时输出流异常：{ex.Message}";
                    }
                }
            });

            if (flushError is not null)
            {
                logDiagnostic($"[会话 #{SessionId}] {flushError}");
            }
            if (streamDisposeError is not null)
            {
                logDiagnostic($"[会话 #{SessionId}] {streamDisposeError}");
            }
        }

        return new SessionResourceReleaseResult(true, null, flushError, streamDisposeError, disposeMs, DisposeCount);
    }

    /// <summary>
    /// 等待底层确认进入 Recording 状态，或捕获启动期失败/超时/取消。
    /// </summary>
    public async Task<StartSignal> WaitForStartSignalAsync(TimeSpan startTimeout, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task delayTask = Task.Delay(startTimeout, timeoutCts.Token);
        Task completed = await Task.WhenAny(StartTcs.Task, delayTask);

        if (completed == StartTcs.Task)
        {
            timeoutCts.Cancel();
            return await StartTcs.Task;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new StartSignal(false, "启动录制已被取消。", true);
        }

        return new StartSignal(false, $"等待录制库进入录制状态超过 {startTimeout.TotalSeconds:0.#} 秒，启动超时。", true);
    }

    /// <summary>
    /// 等待停录终态回调；若超过提示阈值（默认 15 秒）仍未收到终态，则触发提示回调后继续等待至总上限。
    /// </summary>
    public async Task<TerminalSignal?> WaitForTerminalWithHintAsync(
        TimeSpan hintThreshold,
        TimeSpan totalTimeout,
        Action onDelayHintTriggered)
    {
        if (hintThreshold > TimeSpan.Zero && hintThreshold < totalTimeout)
        {
            Task firstWait = await Task.WhenAny(TerminalTcs.Task, Task.Delay(hintThreshold));
            if (firstWait == TerminalTcs.Task)
            {
                return await TerminalTcs.Task;
            }

            onDelayHintTriggered();

            TimeSpan remaining = totalTimeout - hintThreshold;
            Task secondWait = await Task.WhenAny(TerminalTcs.Task, Task.Delay(remaining));
            return secondWait == TerminalTcs.Task ? await TerminalTcs.Task : null;
        }

        Task completed = await Task.WhenAny(TerminalTcs.Task, Task.Delay(totalTimeout));
        return completed == TerminalTcs.Task ? await TerminalTcs.Task : null;
    }

    /// <summary>
    /// 向底层录制器发出 Stop() 并按提示阈值/总上限等待终态回调；若 Stop() 抛异常或超时则立即返回结果未知以转入主动释放。
    /// </summary>
    public async Task<StopWaitOutcome> StopAndWaitTerminalAsync(
        IRecorderInstance recorderToStop,
        TimeSpan hintThreshold,
        TimeSpan totalTimeout,
        Action onDelayHintTriggered,
        Action<string> logDiagnostic)
    {
        StopClock.Restart();
        try
        {
            await Task.Run(() => recorderToStop.Stop());
        }
        catch (Exception ex)
        {
            string msg = $"调用 Stop() 发生异常：{ex.Message}";
            logDiagnostic($"[会话 #{SessionId}] {msg}，直接进入主动释放分支。");
            return new StopWaitOutcome(null, msg, IsOutcomeUnknown: true, StopToTerminalMs: -1);
        }

        TerminalSignal? signal = await WaitForTerminalWithHintAsync(hintThreshold, totalTimeout, onDelayHintTriggered);
        if (signal is null)
        {
            string msg = $"停录超过 {totalTimeout.TotalSeconds:0.#} 秒仍未收到终态回调（结果未知），已进入后台释放。";
            logDiagnostic($"[会话 #{SessionId}] {msg}");
            return new StopWaitOutcome(null, msg, IsOutcomeUnknown: true, StopToTerminalMs: -1);
        }

        string? err = signal.Succeeded ? null : (signal.ErrorMessage ?? "录制失败。");
        return new StopWaitOutcome(signal, err, IsOutcomeUnknown: false, StopToTerminalMs: signal.StopToTerminalMs);
    }
}

/// <summary>
/// 按订阅者隔离的状态快照广播器。
/// 职责：在锁外向各订阅者派发状态快照，并为每个订阅者独立维护单调递增版本号与非阻塞合并队列，
///       确保即使在无 EventDispatcher 的多线程直接派发下，任意订阅者暂停都不会导致其他订阅者（或自身）观察到版本回退。
/// 依赖：依赖 RecordingSessionSnapshot。
/// 生命周期边界：由 ScreenRecordingService 持有并随服务实例销毁。
/// </summary>
internal sealed class StateChangeBroadcaster
{
    private readonly object _listGate = new();
    private SubscriberSlot[] _slots = Array.Empty<SubscriberSlot>();

    /// <summary>
    /// 注册一个状态变更订阅者（若传入多播委托则拆分为独立槽位），并记录订阅时刻的服务快照版本基线。
    /// </summary>
    public void Subscribe(EventHandler<RecordingSessionSnapshot>? handler, long baselineVersion)
    {
        if (handler is null) return;
        var delegates = handler.GetInvocationList();
        lock (_listGate)
        {
            var next = new SubscriberSlot[_slots.Length + delegates.Length];
            Array.Copy(_slots, next, _slots.Length);
            for (int i = 0; i < delegates.Length; i++)
            {
                next[_slots.Length + i] = new SubscriberSlot((EventHandler<RecordingSessionSnapshot>)delegates[i], baselineVersion);
            }
            Volatile.Write(ref _slots, next);
        }
    }

    /// <summary>
    /// 退订状态变更订阅者（严格遵循标准 .NET MulticastDelegate 语义：仅移除最后一段完整连续匹配的子序列）。
    /// </summary>
    public void Unsubscribe(EventHandler<RecordingSessionSnapshot>? handler)
    {
        if (handler is null) return;
        var delegates = handler.GetInvocationList();
        int removeLen = delegates.Length;
        if (removeLen == 0) return;

        lock (_listGate)
        {
            if (removeLen > _slots.Length) return;

            for (int start = _slots.Length - removeLen; start >= 0; start--)
            {
                bool matched = true;
                for (int j = 0; j < removeLen; j++)
                {
                    if (_slots[start + j].Handler != (EventHandler<RecordingSessionSnapshot>)delegates[j])
                    {
                        matched = false;
                        break;
                    }
                }

                if (!matched) continue;

                for (int j = 0; j < removeLen; j++)
                {
                    _slots[start + j].MarkRemoved();
                }

                var next = new SubscriberSlot[_slots.Length - removeLen];
                if (start > 0) Array.Copy(_slots, 0, next, 0, start);
                int tailCount = _slots.Length - (start + removeLen);
                if (tailCount > 0) Array.Copy(_slots, start + removeLen, next, start, tailCount);
                Volatile.Write(ref _slots, next);
                return;
            }
        }
    }

    /// <summary>
    /// 在锁外向发布时刻已注册的订阅者集合发布状态快照；可选通过 EventDispatcher 异步派发。
    /// 发布时固定订阅者集合，确保队列积压期间新注册或重订的订阅者绝不收到订阅前已排队的旧通知（S2-01）。
    /// </summary>
    public void Publish(object sender, RecordingSessionSnapshot snapshot, Action<Action>? dispatcher)
    {
        var capturedSlots = Volatile.Read(ref _slots);
        if (capturedSlots.Length == 0) return;

        void DeliverAll()
        {
            for (int i = 0; i < capturedSlots.Length; i++)
            {
                capturedSlots[i].Deliver(sender, snapshot);
            }
        }

        if (dispatcher is not null) dispatcher(DeliverAll);
        else DeliverAll();
    }

    private sealed class SubscriberSlot
    {
        private readonly object _slotGate = new();
        private long _lastDeliveredVersion;
        private bool _isDelivering;
        private bool _isRemoved;
        private RecordingSessionSnapshot? _pendingSnapshot;

        public SubscriberSlot(EventHandler<RecordingSessionSnapshot> handler, long baselineVersion)
        {
            Handler = handler;
            _lastDeliveredVersion = baselineVersion;
        }

        public EventHandler<RecordingSessionSnapshot> Handler { get; }

        public void MarkRemoved()
        {
            lock (_slotGate)
            {
                _isRemoved = true;
                _pendingSnapshot = null;
            }
        }

        public void Deliver(object sender, RecordingSessionSnapshot snapshot)
        {
            RecordingSessionSnapshot? toInvoke;
            lock (_slotGate)
            {
                if (_isRemoved || snapshot.Version <= _lastDeliveredVersion)
                {
                    return;
                }

                if (_pendingSnapshot is not null && snapshot.Version <= _pendingSnapshot.Version)
                {
                    return;
                }

                if (_isDelivering)
                {
                    // 该订阅者正在另一线程执行回调：不阻塞当前发布线程（防止回调内等待 StopAsync 导致互等），
                    // 仅登记最新待投递快照，待当前回调退出后由同一投递循环按严格递增版本送达。
                    _pendingSnapshot = snapshot;
                    return;
                }

                _isDelivering = true;
                _lastDeliveredVersion = snapshot.Version;
                toInvoke = snapshot;
            }

            while (toInvoke is not null)
            {
                bool threw = false;
                try
                {
                    Handler(sender, toInvoke);
                }
                catch
                {
                    threw = true;
                    throw;
                }
                finally
                {
                    lock (_slotGate)
                    {
                        if (threw || _isRemoved)
                        {
                            _pendingSnapshot = null;
                            _isDelivering = false;
                            toInvoke = null;
                        }
                        else if (_pendingSnapshot is not null && _pendingSnapshot.Version > _lastDeliveredVersion)
                        {
                            toInvoke = _pendingSnapshot;
                            _pendingSnapshot = null;
                            _lastDeliveredVersion = toInvoke.Version;
                        }
                        else
                        {
                            _pendingSnapshot = null;
                            _isDelivering = false;
                            toInvoke = null;
                        }
                    }
                }
            }
        }
    }
}
