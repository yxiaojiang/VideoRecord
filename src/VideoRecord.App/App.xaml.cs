using System.Globalization;
using System.Diagnostics;
using System.Windows;
using ScreenRecorderLib;
using VideoRecord.App.Models;

namespace VideoRecord.App;

/// <summary>
/// WPF 应用入口。
/// 职责：解析可选的命令行探针或交互日志参数并启动主窗口。
/// 依赖：依赖 MainWindow、ProbeRunOptions 与 RecordingConfig。
/// 生命周期边界：随进程启动创建，所有窗口关闭后退出。
/// </summary>
public partial class App : Application
{
    internal static int CurrentProcessId { get; } = GetCurrentProcessId();

    private static int GetCurrentProcessId()
    {
        using var process = Process.GetCurrentProcess();
        return process.Id;
    }

    /// <summary>
    /// 应用启动时创建主窗口；如传入 --probe 参数则进入第 1 步自动化实录模式。
    /// </summary>
    /// <param name="e">包含命令行参数的启动事件参数。</param>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ProbeRunOptions? probe = ParseProbeArgs(e.Args);
        string? manualLogPath = GetArgValue(e.Args, "--manual-log");
        string? manualOutputDir = GetArgValue(e.Args, "--manual-output-dir");

        var window = new MainWindow(probe, manualLogPath, manualOutputDir);
        MainWindow = window;
        window.Show();
        if (probe is null)
        {
            window.EnableDesktopIntegration();
        }
    }

    private static string? GetArgValue(string[] args, string key)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    private static ProbeRunOptions? ParseProbeArgs(string[] args)
    {
        if (args.Length == 0 || !args.Contains("--probe", StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        // 所有缺省参数均直接沿用产品默认配置，避免探针默认与产品默认偏离。
        var defaults = RecordingConfig.CreateDefault();

        string outputPath = GetArgValue(args, "--output") ?? string.Empty;
        string logPath = GetArgValue(args, "--log") ?? (outputPath + ".log");
        bool isCfr = bool.Parse(GetArgValue(args, "--cfr") ?? defaults.IsFixedFramerate.ToString());
        bool isFragmented = bool.Parse(GetArgValue(args, "--fragmented") ?? defaults.IsFragmentedMp4Enabled.ToString());
        bool isHw = bool.Parse(GetArgValue(args, "--hw") ?? defaults.IsHardwareEncodingEnabled.ToString());
        bool audio = bool.Parse(GetArgValue(args, "--audio") ?? defaults.IsAudioEnabled.ToString());
        bool playTone = bool.Parse(GetArgValue(args, "--tone") ?? "true");
        int fps = int.Parse(GetArgValue(args, "--fps") ?? defaults.Framerate.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        int bitrate = int.Parse(GetArgValue(args, "--bitrate") ?? defaults.BitrateBps.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        int quality = int.Parse(GetArgValue(args, "--quality") ?? defaults.Quality.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        double staticSec = double.Parse(GetArgValue(args, "--static-sec") ?? "5", CultureInfo.InvariantCulture);
        double motionSec = double.Parse(GetArgValue(args, "--motion-sec") ?? "10", CultureInfo.InvariantCulture);
        double killAfterSec = double.Parse(GetArgValue(args, "--kill-after-sec") ?? "0", CultureInfo.InvariantCulture);
        var bitrateMode = (H264BitrateControlMode)Enum.Parse(typeof(H264BitrateControlMode),
            GetArgValue(args, "--bitrate-mode") ?? defaults.BitrateMode.ToString(),
            ignoreCase: true);
        var captureApi = (RecorderApi)Enum.Parse(typeof(RecorderApi),
            GetArgValue(args, "--api") ?? defaults.CaptureApi.ToString(),
            ignoreCase: true);

        var config = defaults with
        {
            OutputDirectory = System.IO.Path.GetDirectoryName(outputPath) ?? defaults.OutputDirectory,
            Framerate = fps,
            IsFixedFramerate = isCfr,
            IsFragmentedMp4Enabled = isFragmented,
            IsHardwareEncodingEnabled = isHw,
            BitrateMode = bitrateMode,
            BitrateBps = bitrate,
            Quality = quality,
            CaptureApi = captureApi,
            IsAudioEnabled = audio
        };

        return new ProbeRunOptions
        {
            OutputPath = outputPath,
            LogPath = logPath,
            Config = config,
            StaticSeconds = staticSec,
            MotionSeconds = motionSec,
            PlayTestAudio = playTone,
            KillAfterSeconds = killAfterSec
        };
    }
}
