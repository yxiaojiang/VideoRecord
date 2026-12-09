using System.IO;
using VideoRecord.App.Models;

namespace VideoRecord.App.Services;

/// <summary>
/// 底层录制器运行状态（与具体原生库解耦的精简状态映射）。
/// 职责：将 ScreenRecorderLib 的 RecorderStatus 映射为服务层可独立测试的状态值。
/// 依赖：无外部依赖。
/// 生命周期边界：随底层状态回调传递。
/// </summary>
public enum BackendRecorderStatus
{
    /// <summary>
    /// 底层空闲态（仅用于观察，不作为终态依据）。
    /// </summary>
    Idle = 0,

    /// <summary>
    /// 底层已进入录制态。
    /// </summary>
    Recording = 1,

    /// <summary>
    /// 底层正在收尾封装文件。
    /// </summary>
    Finishing = 2,

    /// <summary>
    /// 其他状态（如暂停等）。
    /// </summary>
    Other = 3
}

/// <summary>
/// 单个底层录制器实例抽象。
/// 职责：隔离原生 Recorder 的启动、停止、事件回调与释放，使服务层既能驱动真实 ScreenRecorderLib，又能进行确定性的异常/重入/迟到回调验证。
/// 依赖：依赖 BackendRecorderStatus。
/// 生命周期边界：由 IRecorderBackendFactory 为每次会话创建，由 ScreenRecordingService 在后台单次 Dispose 释放。
/// </summary>
public interface IRecorderInstance : IDisposable
{
    /// <summary>
    /// 底层录制器状态变化通知。
    /// </summary>
    event EventHandler<BackendRecorderStatus>? StatusChanged;

    /// <summary>
    /// 底层录制正常完成终态通知，参数为录制库报告的输出路径。
    /// </summary>
    event EventHandler<string>? RecordingCompleted;

    /// <summary>
    /// 底层录制失败终态通知，参数为录制库报告的错误信息。
    /// </summary>
    event EventHandler<string>? RecordingFailed;

    /// <summary>
    /// 向已通过 FileMode.CreateNew 独占占用的输出流开始录制。
    /// </summary>
    /// <param name="outputStream">已打开的同目录临时文件流（需在 Recorder.Dispose() 完成后由服务关闭）。</param>
    /// <param name="outputPath">与该流对应的同目录临时文件完整路径（用于诊断与测试）。</param>
    void Record(Stream outputStream, string outputPath);

    /// <summary>
    /// 指示底层原生录制器是否已确认完成释放；仅在 Dispose() 完整执行且未抛异常后为 true。
    /// </summary>
    bool IsDisposeConfirmed { get; }

    /// <summary>
    /// 向录制库发出异步停止请求（真正结束以 RecordingCompleted 或 RecordingFailed 为准）。
    /// </summary>
    void Stop();
}

/// <summary>
/// 单次会话的设备解析结果快照。
/// 职责：记录本次启动时重新解析得到的主屏与系统默认回环音频端点标识。
/// 依赖：无外部依赖。
/// 生命周期边界：每次 StartAsync 重新解析，仅归属当次会话。
/// </summary>
public sealed record ResolvedCaptureDevices(
    string DisplayDeviceName,
    string? LoopbackDeviceName,
    string? LoopbackDeviceId);

/// <summary>
/// 底层录制器工厂与设备预检抽象。
/// 职责：负责每次启动时重新解析主屏与默认播放端点，并根据会话配置快照创建独立的 IRecorderInstance。
/// 依赖：依赖 RecordingConfig 与 IRecorderInstance。
/// 生命周期边界：由 ScreenRecordingService 持有，无跨会话可变原生状态。
/// </summary>
public interface IRecorderBackendFactory
{
    /// <summary>
    /// 每次启动录制前重新解析主显示器与默认系统播放端点；若缺失则抛出可读的 InvalidOperationException。
    /// </summary>
    /// <param name="config">本次录制的不可变配置快照。</param>
    /// <returns>本次会话固定下来的设备标识快照。</returns>
    /// <exception cref="InvalidOperationException">主屏为空或启用音频但系统默认播放端点为空时抛出。</exception>
    ResolvedCaptureDevices ValidateAndResolveDevices(RecordingConfig config);

    /// <summary>
    /// 按配置快照和可选原生日志路径创建新的录制器实例。
    /// </summary>
    /// <param name="config">本次录制的不可变配置快照。</param>
    /// <param name="nativeLogPath">可选的底层库诊断日志路径。</param>
    /// <returns>新创建的录制器实例。</returns>
    IRecorderInstance CreateRecorder(RecordingConfig config, string? nativeLogPath = null);
}
