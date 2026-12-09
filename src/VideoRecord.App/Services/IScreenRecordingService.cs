using VideoRecord.App.Models;

namespace VideoRecord.App.Services;

/// <summary>
/// 录制服务运行参数（超时阈值、时钟与 UI 事件派发器）。
/// 职责：允许生产环境使用设计文档规定的默认阈值（15 秒提示 / 30 秒终态上限 / WPF Dispatcher），同时支持自动化测试注入短超时与确定性时钟。
/// 依赖：无外部依赖。
/// 生命周期边界：在构造 ScreenRecordingService 时注入并固定。
/// </summary>
public sealed record ScreenRecordingServiceOptions
{
    /// <summary>
    /// 等待录制库进入 Recording 状态的启动超时，默认 10 秒。
    /// </summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 停录后等待终态超过该阈值时发布“仍在收尾”提示，按设计文档默认为 15 秒。
    /// </summary>
    public TimeSpan StopWaitHintThreshold { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// 停录后等待终态回调的最长上限；超时后进入主动释放分支并按结果未知处理，默认 30 秒。
    /// </summary>
    public TimeSpan TerminalWaitTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 可选的事件异步派发器（WPF 场景下注入 Dispatcher.BeginInvoke，避免阻塞原生回调或同步占用 UI 线程）。
    /// </summary>
    public Action<Action>? EventDispatcher { get; init; }

    /// <summary>
    /// 本地当前时间提供器（用于生成临时与最终文件名时间戳），默认 DateTime.Now。
    /// </summary>
    public Func<DateTime>? LocalNowProvider { get; init; }
}

/// <summary>
/// 录制服务对外契约。
/// 职责：为界面层与测试层提供统一的开始录制、幂等停止录制以及可观察状态快照接口。
/// 依赖：依赖 RecordingConfig、RecordingState、RecordingSessionSnapshot、RecordingStartResult 与 RecordingStopResult。
/// 生命周期边界：由应用主窗口或调用方创建并持有，退出前应等待正在进行的停录与释放完成。
/// </summary>
public interface IScreenRecordingService
{
    /// <summary>
    /// 当前录制状态。
    /// </summary>
    RecordingState CurrentState { get; }

    /// <summary>
    /// 当前或最近一次会话的不可变状态快照。
    /// </summary>
    RecordingSessionSnapshot CurrentSnapshot { get; }

    /// <summary>
    /// 状态或关键收尾提示发生变化时触发（在 WPF 环境下通过 Dispatcher 异步派发，避免阻塞底层回调或 UI 线程）。
    /// </summary>
    event EventHandler<RecordingSessionSnapshot>? StateChanged;

    /// <summary>
    /// 诊断日志事件，便于界面日志面板或测试捕获会话级关键时序（含迟到回调忽略记录）。
    /// </summary>
    event EventHandler<string>? DiagnosticLogged;

    /// <summary>
    /// 以给定的录制配置启动一次新会话；当旧会话仍在活动或后台释放中时直接拒绝启动。
    /// </summary>
    /// <param name="config">本次录制的配置快照。</param>
    /// <param name="nativeLogPath">可选的 ScreenRecorderLib 原生诊断日志路径。</param>
    /// <param name="cancellationToken">可选的启动取消令牌。</param>
    /// <returns>包含会话编号、最终状态及失败原因的启动结果。</returns>
    Task<RecordingStartResult> StartAsync(
        RecordingConfig config,
        string? nativeLogPath = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 幂等停止当前活动会话并等待终态回调、后台单次释放与文件提交/保留完成。
    /// 多次并发调用（如停止按钮与关窗）共享同一个收尾任务与结果。
    /// </summary>
    /// <returns>本次会话的收尾结果。</returns>
    Task<RecordingStopResult> StopAsync();
}
