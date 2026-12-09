namespace VideoRecord.App.Models;

/// <summary>
/// 录制服务的可观察生命周期状态。
/// 职责：统一表达录制会话从空闲、启动、录制、停录、清理到错误的有限状态机。
/// 依赖：无外部依赖。
/// 生命周期边界：值类型枚举，随状态快照和事件传递。
/// </summary>
public enum RecordingState
{
    /// <summary>
    /// 空闲态，允许发起新的录制会话。
    /// </summary>
    Idle = 0,

    /// <summary>
    /// 启动中，正在预检设备/目录、占位临时文件并等待录制库确认进入录制态。
    /// </summary>
    Starting = 1,

    /// <summary>
    /// 录制中，允许停止，禁止重复开始或切换输出目录。
    /// </summary>
    Recording = 2,

    /// <summary>
    /// 停止中，已向录制库发出停止请求，正在等待终态回调（OnRecordingComplete 或 OnRecordingFailed）。
    /// </summary>
    Stopping = 3,

    /// <summary>
    /// 清理中，正在后台释放原生 Recorder 并提交/保留输出文件；此时严禁启动新录制。
    /// </summary>
    CleaningUp = 4,

    /// <summary>
    /// 错误态，保存可读失败原因及仍可访问的输出或临时文件路径；旧会话清理完成后允许重试。
    /// </summary>
    Error = 5
}

/// <summary>
/// 录制服务对外发布的状态快照（不可变）。
/// 职责：在状态变更时一次性提供会话编号、状态、提示文案、文件路径及停录超时提示标记，避免调用方读取撕裂状态。
/// 依赖：依赖 RecordingState。
/// 生命周期边界：每次状态转换时创建新实例，供 UI 或调用方只读消费。
/// </summary>
public sealed record RecordingSessionSnapshot
{
    /// <summary>
    /// 服务内严格单调递增的状态快照版本号；用于过滤异步派发中迟到的过期快照（同会话与跨会话均生效）。
    /// </summary>
    public long Version { get; init; }

    /// <summary>
    /// 当前或最近一次录制会话的唯一递增编号；0 表示尚未创建过会话。
    /// </summary>
    public long SessionId { get; init; }

    /// <summary>
    /// 当前录制状态。
    /// </summary>
    public RecordingState State { get; init; } = RecordingState.Idle;

    /// <summary>
    /// 面向界面或日志的可读状态说明。
    /// </summary>
    public string StatusMessage { get; init; } = "空闲";

    /// <summary>
    /// 最终成功提交的录像路径，或在失败/异常时保留下来的不完整/临时文件路径（若仍可访问）。
    /// </summary>
    public string? AccessibleFilePath { get; init; }

    /// <summary>
    /// 当次会话占位使用的同目录临时文件路径。
    /// </summary>
    public string? TempFilePath { get; init; }

    /// <summary>
    /// 当处于错误态时的可读错误原因；非错误态为空。
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// 指示停录等待终态是否已超过 15 秒提示阈值，供界面提示“仍在收尾”。
    /// </summary>
    public bool IsStopWaitDelayed { get; init; }

    /// <summary>
    /// 指示旧会话是否存在尚未确认释放的原生资源（例如原生 Dispose 抛异常后保留会话归属权）；
    /// 为 true 时界面必须继续禁止开始新录制与切换目录，并在关窗时提示确认。
    /// </summary>
    public bool HasUnreleasedResources { get; init; }

    /// <summary>
    /// 会话进入录制态的 UTC 时间；尚未进入录制态时为空。
    /// </summary>
    public DateTimeOffset? RecordingStartedAtUtc { get; init; }

    /// <summary>
    /// 创建初始空闲快照。
    /// </summary>
    /// <returns>初始空闲状态快照。</returns>
    public static RecordingSessionSnapshot CreateIdle() => new()
    {
        SessionId = 0,
        State = RecordingState.Idle,
        StatusMessage = "空闲"
    };
}

/// <summary>
/// 启动录制调用的返回结果。
/// 职责：明确告知调用方本次启动是否成功进入录制态、分配的会话编号以及失败时的可读原因。
/// 依赖：依赖 RecordingState。
/// 生命周期边界：由 StartAsync 返回后即不可变。
/// </summary>
public sealed record RecordingStartResult
{
    /// <summary>
    /// 是否成功启动并进入录制态。
    /// </summary>
    public bool Succeeded { get; init; }

    /// <summary>
    /// 分配的会话编号；被状态机拒绝启动时可能为 0。
    /// </summary>
    public long SessionId { get; init; }

    /// <summary>
    /// 启动结束后服务所处的状态。
    /// </summary>
    public RecordingState FinalState { get; init; }

    /// <summary>
    /// 成功时的临时占位路径。
    /// </summary>
    public string? TempFilePath { get; init; }

    /// <summary>
    /// 失败时的可读原因；成功时为空。
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// 失败且存在可访问产物时的路径（例如启动阶段异常但已有非空输出）。
    /// </summary>
    public string? AccessibleFilePath { get; init; }

    /// <summary>
    /// 指示本次启动是否因旧会话仍在活动或释放中而被重入保护拒绝。
    /// </summary>
    public bool RejectedByReentrancy { get; init; }
}

/// <summary>
/// 停止与收尾调用的返回结果。
/// 职责：汇总停录终态、是否成功提交最终 MP4、失败/不完整保留路径及耗时诊断信息。
/// 依赖：依赖 RecordingState。
/// 生命周期边界：由 StopAsync 及其幂等复用者共享同一结果实例。
/// </summary>
public sealed record RecordingStopResult
{
    /// <summary>
    /// 本次收尾对应的会话编号；空闲时调用为 0。
    /// </summary>
    public long SessionId { get; init; }

    /// <summary>
    /// 是否收到有效成功终态、完成释放并成功无覆盖提交最终录像文件。
    /// </summary>
    public bool Succeeded { get; init; }

    /// <summary>
    /// 终态是否未知（例如停录超时或主动释放抑制了原生终态回调）。
    /// </summary>
    public bool IsOutcomeUnknown { get; init; }

    /// <summary>
    /// 收尾完成后的最终状态（成功为 Idle，失败或文件提交异常为 Error）。
    /// </summary>
    public RecordingState FinalState { get; init; }

    /// <summary>
    /// 成功提交后的最终文件路径，或失败/提交异常时保留的可访问文件路径（可能为 _incomplete 或原临时文件）。
    /// </summary>
    public string? OutputFilePath { get; init; }

    /// <summary>
    /// 失败、超时或提交异常时的可读原因；正常成功时为空。
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// Stop() 调用到收到终态回调的耗时（毫秒）；未收到回调或未调用 Stop() 时为 -1。
    /// </summary>
    public long StopToTerminalMs { get; init; } = -1;

    /// <summary>
    /// 后台 Dispose() 释放耗时（毫秒）；未创建 Recorder 时为 -1。
    /// </summary>
    public long DisposeMs { get; init; } = -1;

    /// <summary>
    /// 本次会话实际执行 Dispose() 的次数（正常应严格为 0 或 1）。
    /// </summary>
    public int DisposeCount { get; init; }
}
