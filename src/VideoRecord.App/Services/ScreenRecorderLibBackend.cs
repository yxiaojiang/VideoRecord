using System.IO;
using ScreenRecorderLib;
using VideoRecord.App.Models;

namespace VideoRecord.App.Services;

/// <summary>
/// 基于 ScreenRecorderLib 7.0.1 的真实录制后端工厂。
/// 职责：每次启动时重新解析主显示器与系统默认回环播放端点，并按 RecordingConfig 快照创建独立的原生 Recorder 包装实例。
/// 依赖：依赖 ScreenRecorderLib 7.0.1 与 RecordingConfig。
/// 生命周期边界：无状态工厂，可被 ScreenRecordingService 长期复用；每次创建的实例独立释放。
/// </summary>
public sealed class ScreenRecorderLibBackendFactory : IRecorderBackendFactory
{
    /// <inheritdoc />
    public ResolvedCaptureDevices ValidateAndResolveDevices(RecordingConfig config)
    {
        if (config is null)
        {
            throw new ArgumentNullException(nameof(config));
        }

        var mainMonitor = DisplayRecordingSource.MainMonitor
            ?? throw new InvalidOperationException("未检测到主显示器（DisplayRecordingSource.MainMonitor 为空），已中止启动。");

        LoopbackAudioSource? defaultLoopback = null;
        if (config.IsAudioEnabled)
        {
            defaultLoopback = LoopbackAudioSource.Default
                ?? throw new InvalidOperationException("未检测到可用的系统默认播放端点（LoopbackAudioSource.Default 为空），已中止启动且不创建录制文件。");
        }

        return new ResolvedCaptureDevices(
            mainMonitor.DeviceName ?? "<unknown-display>",
            defaultLoopback?.DeviceName,
            defaultLoopback?.ID);
    }

    /// <inheritdoc />
    public IRecorderInstance CreateRecorder(RecordingConfig config, string? nativeLogPath = null)
    {
        if (config is null)
        {
            throw new ArgumentNullException(nameof(config));
        }

        // 每次创建 Recorder 时重新解析主屏与默认播放端点，录制过程中不跟随系统默认设备切换。
        var mainMonitor = DisplayRecordingSource.MainMonitor
            ?? throw new InvalidOperationException("未检测到主显示器（DisplayRecordingSource.MainMonitor 为空），已中止启动。");
        mainMonitor.RecorderApi = config.CaptureApi;

        LoopbackAudioSource? defaultLoopback = null;
        if (config.IsAudioEnabled)
        {
            defaultLoopback = LoopbackAudioSource.Default
                ?? throw new InvalidOperationException("未检测到可用的系统默认播放端点（LoopbackAudioSource.Default 为空），已中止启动且不创建录制文件。");
        }

        var options = new RecorderOptions
        {
            SourceOptions = new SourceOptions
            {
                RecordingSources = new List<RecordingSourceBase> { mainMonitor }
            },
            OutputOptions = new OutputOptions
            {
                RecorderMode = RecorderMode.Video
            },
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Framerate = config.Framerate,
                IsFixedFramerate = config.IsFixedFramerate,
                IsFragmentedMp4Enabled = config.IsFragmentedMp4Enabled,
                IsHardwareEncodingEnabled = config.IsHardwareEncodingEnabled,
                Bitrate = config.BitrateBps,
                Quality = config.Quality,
                Encoder = new H264VideoEncoder
                {
                    BitrateMode = config.BitrateMode,
                    EncoderProfile = H264Profile.Main
                }
            },
            AudioOptions = new AudioOptions
            {
                IsAudioEnabled = config.IsAudioEnabled,
                AudioSources = defaultLoopback is not null
                    ? new List<AudioSourceBase> { defaultLoopback }
                    : new List<AudioSourceBase>()
            }
        };

        if (!string.IsNullOrWhiteSpace(nativeLogPath))
        {
            options.LogOptions = new LogOptions
            {
                IsLogEnabled = true,
                LogFilePath = nativeLogPath,
                LogSeverityLevel = LogLevel.Debug
            };
        }

        var recorder = Recorder.CreateRecorder(options);
        return new ScreenRecorderLibInstance(recorder);
    }

    /// <summary>
    /// 单个 ScreenRecorderLib.Recorder 的薄包装。
    /// 职责：转发底层事件并明确区分已确认释放与未确认释放；仅当原生 Dispose() 正常返回时才标记已确认释放，避免首次异常后的重入被误判为释放成功。
    /// 依赖：依赖 ScreenRecorderLib.Recorder。
    /// 生命周期边界：由单次录制会话独占持有，在后台清理阶段单次 Dispose。
    /// </summary>
    internal sealed class ScreenRecorderLibInstance : IRecorderInstance
    {
        private const int DisposeStateActive = 0;
        private const int DisposeStateInProgress = 1;
        private const int DisposeStateConfirmed = 2;
        private const int DisposeStateUnconfirmedFailure = 3;

        private readonly Recorder _recorder;
        private int _disposeState;
        private string? _disposeFailureMessage;

        public ScreenRecorderLibInstance(Recorder recorder)
        {
            _recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
            _recorder.OnStatusChanged += HandleStatusChanged;
            _recorder.OnRecordingComplete += HandleRecordingComplete;
            _recorder.OnRecordingFailed += HandleRecordingFailed;
        }

        public event EventHandler<BackendRecorderStatus>? StatusChanged;
        public event EventHandler<string>? RecordingCompleted;
        public event EventHandler<string>? RecordingFailed;

        public bool IsDisposeConfirmed => Volatile.Read(ref _disposeState) == DisposeStateConfirmed;

        public void Record(Stream outputStream, string outputPath)
        {
            // 本机实测 ScreenRecorderLib 7.0.1 的路径重载对 FileMode.CreateNew 预创建的 0 字节文件返回 E_FAIL，
            // 而流重载 Record(Stream) 可直接写入 CreateNew 独占流，并在 Recorder.Dispose() 返回后由服务统一关闭流。
            _recorder.Record(outputStream);
        }

        public void Stop()
        {
            _recorder.Stop();
        }

        public void Dispose()
        {
            int state = Volatile.Read(ref _disposeState);
            if (state == DisposeStateConfirmed)
            {
                return;
            }

            if (state == DisposeStateUnconfirmedFailure)
            {
                throw new InvalidOperationException(
                    $"原生 ScreenRecorderLib.Recorder 首次释放已异常且未能确认资源安全释放，当前版本无法安全重试：{_disposeFailureMessage ?? "未知释放异常"}");
            }

            if (Interlocked.CompareExchange(ref _disposeState, DisposeStateInProgress, DisposeStateActive) != DisposeStateActive)
            {
                int current = Volatile.Read(ref _disposeState);
                if (current == DisposeStateConfirmed)
                {
                    return;
                }

                if (current == DisposeStateUnconfirmedFailure)
                {
                    throw new InvalidOperationException(
                        $"原生 ScreenRecorderLib.Recorder 首次释放已异常且未能确认资源安全释放，当前版本无法安全重试：{_disposeFailureMessage ?? "未知释放异常"}");
                }

                throw new InvalidOperationException("原生 ScreenRecorderLib.Recorder 正在释放中，尚未确认完成。");
            }

            try
            {
                if (_recorder is null)
                {
                    throw new InvalidOperationException("原生 ScreenRecorderLib.Recorder 实例为空，无法确认释放。");
                }

                _recorder.OnStatusChanged -= HandleStatusChanged;
                _recorder.OnRecordingComplete -= HandleRecordingComplete;
                _recorder.OnRecordingFailed -= HandleRecordingFailed;
                _recorder.Dispose();

                // 仅在退订与原生 Dispose() 全部正常返回后，才标记为已确认释放（S2-02）。
                Volatile.Write(ref _disposeState, DisposeStateConfirmed);
            }
            catch (Exception ex)
            {
                _disposeFailureMessage = ex.Message;
                Volatile.Write(ref _disposeState, DisposeStateUnconfirmedFailure);
                throw;
            }
        }

        private void HandleStatusChanged(object? sender, RecordingStatusEventArgs e)
        {
            var mapped = e.Status switch
            {
                RecorderStatus.Idle => BackendRecorderStatus.Idle,
                RecorderStatus.Recording => BackendRecorderStatus.Recording,
                RecorderStatus.Finishing => BackendRecorderStatus.Finishing,
                _ => BackendRecorderStatus.Other
            };
            StatusChanged?.Invoke(this, mapped);
        }

        private void HandleRecordingComplete(object? sender, RecordingCompleteEventArgs e)
        {
            RecordingCompleted?.Invoke(this, e.FilePath ?? string.Empty);
        }

        private void HandleRecordingFailed(object? sender, RecordingFailedEventArgs e)
        {
            RecordingFailed?.Invoke(this, e.Error ?? "未知录制错误");
        }
    }
}
