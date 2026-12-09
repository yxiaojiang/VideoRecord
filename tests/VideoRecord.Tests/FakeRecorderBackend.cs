using System.IO;
using VideoRecord.App.Models;
using VideoRecord.App.Services;

namespace VideoRecord.Tests;

/// <summary>
/// 受控的测试录制器桩实例。
/// 职责：在纯逻辑自动化测试中精确控制启动确认、录制写字节、停录回调、异常抛出、释放阻塞与迟到回调注入。
/// 依赖：依赖 IRecorderInstance 与 BackendRecorderStatus。
/// 生命周期边界：由 FakeRecorderBackendFactory 为每次会话创建，供测试代码断言调用次数并主动触发迟到回调。
/// </summary>
internal sealed class FakeRecorderInstance : IRecorderInstance
{
    private readonly Action<FakeRecorderInstance, Stream, string>? _onRecord;
    private readonly Action<FakeRecorderInstance>? _onStop;
    private readonly Action<FakeRecorderInstance>? _onDispose;

    public FakeRecorderInstance(
        Action<FakeRecorderInstance, Stream, string>? onRecord = null,
        Action<FakeRecorderInstance>? onStop = null,
        Action<FakeRecorderInstance>? onDispose = null)
    {
        _onRecord = onRecord;
        _onStop = onStop;
        _onDispose = onDispose;
    }

    public event EventHandler<BackendRecorderStatus>? StatusChanged;
    public event EventHandler<string>? RecordingCompleted;
    public event EventHandler<string>? RecordingFailed;

    private int _disposeConfirmed;
    public int RecordCallCount;
    public int StopCallCount;
    public int DisposeCallCount;
    public bool IsDisposeConfirmed => Volatile.Read(ref _disposeConfirmed) == 1;
    public string? LastOutputPath { get; private set; }
    public Stream? LastOutputStream { get; private set; }

    public void Record(Stream outputStream, string outputPath)
    {
        Interlocked.Increment(ref RecordCallCount);
        LastOutputStream = outputStream;
        LastOutputPath = outputPath;
        _onRecord?.Invoke(this, outputStream, outputPath);
    }

    public void Stop()
    {
        Interlocked.Increment(ref StopCallCount);
        _onStop?.Invoke(this);
    }

    public void Dispose()
    {
        Interlocked.Increment(ref DisposeCallCount);
        _onDispose?.Invoke(this);
        Volatile.Write(ref _disposeConfirmed, 1);
    }

    public void EmitStatus(BackendRecorderStatus status) => StatusChanged?.Invoke(this, status);
    public void EmitCompleted(string filePath = "") => RecordingCompleted?.Invoke(this, filePath);
    public void EmitFailed(string error) => RecordingFailed?.Invoke(this, error);

    /// <summary>
    /// 即使服务已退订事件，仍可通过保留的外部回调引用或直接模拟原生回调测试迟到回调；
    /// 同时提供直接保存原始委托的能力以测试“释放后仍在原生线程上触发的迟到回调”。
    /// </summary>
    public void WritePayloadBytes(byte[] payload)
    {
        if (LastOutputStream is null)
        {
            throw new InvalidOperationException("尚未调用 Record，无法写入测试载荷。");
        }
        LastOutputStream.Write(payload, 0, payload.Length);
        LastOutputStream.Flush();
    }
}

/// <summary>
/// 受控的测试录制后端工厂。
/// 职责：按测试脚本预设设备预检行为与每次会话返回的 FakeRecorderInstance。
/// 依赖：依赖 IRecorderBackendFactory、RecordingConfig 与 FakeRecorderInstance。
/// 生命周期边界：单条测试用例内创建与销毁。
/// </summary>
internal sealed class FakeRecorderBackendFactory : IRecorderBackendFactory
{
    public Func<RecordingConfig, ResolvedCaptureDevices>? ValidateDevicesHandler { get; set; }
    public Func<RecordingConfig, string?, IRecorderInstance>? CreateRecorderHandler { get; set; }
    public List<FakeRecorderInstance> CreatedInstances { get; } = new();

    public ResolvedCaptureDevices ValidateAndResolveDevices(RecordingConfig config)
    {
        if (ValidateDevicesHandler is not null)
        {
            return ValidateDevicesHandler(config);
        }

        return new ResolvedCaptureDevices(@"\\.\DISPLAY1", "Default Loopback", "loopback-001");
    }

    public IRecorderInstance CreateRecorder(RecordingConfig config, string? nativeLogPath = null)
    {
        if (CreateRecorderHandler is not null)
        {
            var inst = CreateRecorderHandler(config, nativeLogPath);
            if (inst is FakeRecorderInstance fake)
            {
                CreatedInstances.Add(fake);
            }
            return inst;
        }

        var defaultFake = new FakeRecorderInstance();
        CreatedInstances.Add(defaultFake);
        return defaultFake;
    }
}
