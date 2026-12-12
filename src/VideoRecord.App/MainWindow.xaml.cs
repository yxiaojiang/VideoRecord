using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ScreenRecorderLib;
using VideoRecord.App.Models;
using VideoRecord.App.Services;
using VideoRecord.App.ViewModels;

namespace VideoRecord.App;

/// <summary>
/// 自动化实录探针参数。
/// 职责：承载命令行自动实录探针的测试变量，用于验证真实录制服务闭环、文件提交与回归证据。
/// 依赖：依赖 RecordingConfig。
/// 生命周期边界：应用启动解析命令行时创建，探针流程结束后丢弃。
/// </summary>
public sealed class ProbeRunOptions
{
    /// <summary>
    /// 期望输出目录或探针目标路径（服务将在其所在目录通过 CreateNew 占位并无覆盖提交为 Record_*.mp4）。
    /// </summary>
    public required string OutputPath { get; init; }

    /// <summary>
    /// 诊断日志输出路径。
    /// </summary>
    public required string LogPath { get; init; }

    /// <summary>
    /// 录制配置快照。
    /// </summary>
    public required RecordingConfig Config { get; init; }

    /// <summary>
    /// 静止阶段时长（秒），默认 5 秒。
    /// </summary>
    public double StaticSeconds { get; init; } = 5.0;

    /// <summary>
    /// 连续运动阶段时长（秒），默认 10 秒。
    /// </summary>
    public double MotionSeconds { get; init; } = 10.0;

    /// <summary>
    /// 是否在录制过程中播放系统测试音频。
    /// </summary>
    public bool PlayTestAudio { get; init; } = true;

    /// <summary>
    /// 若大于 0，则在录制开始后到达该秒数时主动调用 Environment.Exit(99) 模拟异常退出，用于验证分段 MP4 异常恢复。
    /// </summary>
    public double KillAfterSeconds { get; init; } = 0;
}

/// <summary>
/// 主窗口。
/// 职责：承载第 3 步交互布局、绑定 MainViewModel、协调窗口关闭与退出清理，并保留自动化实录探针模式。
/// 依赖：依赖 MainViewModel、IScreenRecordingService、WindowInteractionHost 与 WPF 控件/MediaPlayer。
/// 生命周期边界：随 WPF 主窗口创建与关闭；关闭后释放 ViewModel、计时器、事件订阅与测试音频资源。
/// </summary>
public partial class MainWindow : Window
{
    private readonly ProbeRunOptions? _probeOptions;
    private readonly string? _manualLogPath;
    private readonly IScreenRecordingService _recordingService;
    private readonly StringBuilder _logBuffer = new();
    private readonly DispatcherTimer _motionTimer;
    private readonly Stopwatch _runClock = new();
    private DesktopIntegration? _desktopIntegration;
    private bool _trayExitRequested;

    private MediaPlayer? _testAudioPlayer;
    private string? _tempWavPath;
    private double _motionTime;
    private double _lastTickSeconds;
    private bool _isMotionPhase;

    /// <summary>
    /// 供界面绑定与受控测试访问的主视图模型。
    /// </summary>
    internal MainViewModel ViewModel { get; }

    /// <summary>
    /// 初始化主窗口。
    /// </summary>
    /// <param name="probeOptions">可选的自动实录探针参数；为空时以普通交互窗口启动。</param>
    /// <param name="manualLogPath">可选的交互模式日志输出路径，便于复核手动启停事件次序。</param>
    /// <param name="manualOutputDir">可选的交互模式输出目录覆盖，为空时使用默认视频目录。</param>
    /// <param name="recordingService">可选的录制服务注入；为空时创建默认 ScreenRecordingService。</param>
    /// <param name="interactionHost">可选的窗口交互宿主注入（用于自动化测试替代原生弹窗与强退）。</param>
    /// <param name="durationTimer">可选的界面计时器注入。</param>
    /// <param name="confirmForceExitOverride">可选的强退确认弹窗委托，允许保留真实 WpfWindowInteractionHost 进行模态关窗回归。</param>
    public MainWindow(
        ProbeRunOptions? probeOptions = null,
        string? manualLogPath = null,
        string? manualOutputDir = null,
        IScreenRecordingService? recordingService = null,
        IWindowInteractionHost? interactionHost = null,
        IUiTimer? durationTimer = null,
        Func<string, string, bool>? confirmForceExitOverride = null)
    {
        InitializeComponent();
        _probeOptions = probeOptions;
        _manualLogPath = manualLogPath;

        _recordingService = recordingService ?? new ScreenRecordingService(
            options: new ScreenRecordingServiceOptions
            {
                EventDispatcher = action => Dispatcher.BeginInvoke(action)
            });

        IWindowInteractionHost host = interactionHost ?? new WpfWindowInteractionHost(
            this,
            PrepareForForcedExit,
            confirmForceExitOverride);
        IUiTimer uiTimer = durationTimer ?? new WpfUiTimer(Dispatcher, TimeSpan.FromMilliseconds(200));
        string? initialDir = _probeOptions?.Config.OutputDirectory ?? manualOutputDir;

        ViewModel = new MainViewModel(
            _recordingService,
            uiTimer,
            host,
            initialOutputDirectory: initialDir,
            logSink: AppendLog);
        DataContext = ViewModel;

        _motionTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _motionTimer.Tick += MotionTimer_Tick;

        if (_probeOptions is not null)
        {
            Title = "VideoRecord - 自动化实录探针";
            MotionCanvasBorder.Visibility = Visibility.Visible;
            MainContentRow.Height = GridLength.Auto;
            CanvasRow.Height = new GridLength(1, GridUnitType.Star);
            Topmost = true;
            WindowState = WindowState.Maximized;
        }

        Loaded += MainWindow_Loaded;
        StateChanged += MainWindow_StateChanged;
        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
    }

    private const int SwShowMaximized = 3;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndTopMost = new(-1);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_probeOptions is not null)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, SwShowMaximized);
                SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpShowWindow);
            }
        }

        Activate();
        LogEnvironmentSnapshot();

        if (_probeOptions is not null)
        {
            StartButton.IsEnabled = false;
            StopButton.IsEnabled = false;
            SelectDirectoryButton.IsEnabled = false;
            await RunProbeAsync(_probeOptions);
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_probeOptions is not null)
        {
            return;
        }

        if (_desktopIntegration is not null && !_trayExitRequested && !ViewModel.IsDeferredCloseApproved)
        {
            e.Cancel = true;
            // WPF 正在派发 Closing 时禁止切换可见性。退出请求在派发前到达时由关闭路径优先处理。
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_desktopIntegration is not null && !ViewModel.IsClosingPending)
                {
                    Hide();
                }
            }));
            return;
        }

        bool allowClose = ViewModel.HandleWindowClosing();
        if (!allowClose)
        {
            e.Cancel = true;
        }
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        ReleaseDesktopIntegration();
        _motionTimer.Stop();
        _motionTimer.Tick -= MotionTimer_Tick;
        CleanupTestAudio();
        ViewModel.Dispose();
        FlushManualLogIfConfigured();
    }

    private void LogEnvironmentSnapshot()
    {
        var displays = Recorder.GetDisplays();
        var mainMonitor = DisplayRecordingSource.MainMonitor;
        var defaultLoopback = LoopbackAudioSource.Default;

        string summary =
            $"架构={RuntimeInformation.ProcessArchitecture} · OS={RuntimeInformation.OSDescription} · " +
            $".NET={RuntimeInformation.FrameworkDescription}";
        EnvInfoText.Text = summary;
        AppendLog($"{summary} · BaseDir={AppContext.BaseDirectory}");
        AppendLog(
            $"主屏源={mainMonitor?.DeviceName ?? "<null>"}, 检测到显示器数={displays.Count}, " +
            $"默认回环端点={defaultLoopback?.DeviceName ?? "<null>"} (ID={defaultLoopback?.ID ?? "<null>"})");
    }

    /// <summary>
    /// 主窗口可用后创建托盘和全局快捷键。探针与直接构造窗口的受控测试沿用原关窗入口。
    /// </summary>
    internal void EnableDesktopIntegration()
    {
        try
        {
            _desktopIntegration = new DesktopIntegration(this, ToggleRecordingFromShortcut, CloseFromTray);
            if (!_desktopIntegration.ShortcutAvailable)
            {
                AppendLog("[界面] 无法注册 Ctrl+R+C，全局快捷键不可用。");
            }
        }
        catch (Win32Exception ex)
        {
            AppendLog($"[界面] 托盘初始化失败，保留普通关窗操作。{ex.Message}");
        }
    }

    private void CloseFromTray()
    {
        if (_desktopIntegration is null)
        {
            return;
        }

        _trayExitRequested = true;
        try
        {
            Close();
        }
        finally
        {
            _trayExitRequested = false;
        }
    }

    private void ReleaseDesktopIntegration()
    {
        _desktopIntegration?.Dispose();
        _desktopIntegration = null;
    }

    private void PrepareForForcedExit()
    {
        ReleaseDesktopIntegration();
        FlushManualLogIfConfigured();
    }

    private async void ToggleRecordingFromShortcut()
    {
        if (_desktopIntegration is null || _trayExitRequested)
        {
            return;
        }

        if (ViewModel.CanStop)
        {
            await StopRecordingFromUiAsync();
        }
        else if (ViewModel.CanStart)
        {
            await StartRecordingFromUiAsync();
        }
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e) => await StartRecordingFromUiAsync();

    private async Task StartRecordingFromUiAsync()
    {
        string? nativeLogPath = string.IsNullOrWhiteSpace(_manualLogPath)
            ? null
            : _manualLogPath + ".srl.log";
        await ViewModel.StartRecordingAsync(nativeLogPath);
        FlushManualLogIfConfigured();
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e) => await StopRecordingFromUiAsync();

    private async Task StopRecordingFromUiAsync()
    {
        await ViewModel.StopRecordingAsync();
        FlushManualLogIfConfigured();
    }

    private async void SelectDirectoryButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.SelectOutputDirectoryAsync();
    }

    private async void OpenDirectoryButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.OpenOutputDirectoryAsync();
    }

    private async void OpenFileLocationButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.OpenAccessibleFileAsync();
    }

    private void LicenseButton_Click(object sender, RoutedEventArgs e)
    {
        using Stream license = typeof(MainWindow).Assembly.GetManifestResourceStream("VideoRecord.ScreenRecorderLib.LICENSE")
            ?? throw new InvalidDataException("缺少 ScreenRecorderLib 许可资源。");
        using var reader = new StreamReader(license);
        MessageBox.Show(this, reader.ReadToEnd(), "ScreenRecorderLib MIT 许可", MessageBoxButton.OK);
    }

    private const double LogDrawerHeightDelta = 195.0;
    private const double CollapsedMinWindowHeight = 350.0;
    private const double ExpandedMinWindowHeight = 480.0;
    // 记录当前普通窗口高度（含最大化/最小化时的还原高度）中，已叠加的日志抽屉展开高度增量。
    private double _appliedLogExpandDelta;

    /// <summary>
    /// 窗口状态切换回普通窗口时，补做跨最大化/最小化期间延迟的日志抽屉窗高同步。
    /// </summary>
    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (_probeOptions is not null || !IsLoaded || WindowState != WindowState.Normal)
        {
            return;
        }

        // StateChanged 同步触发时 WPF 布局可能尚未把 ActualHeight 从最大化尺寸刷新回还原尺寸，
        // 在 Loaded 优先级（低于 Render）回调中读取已还原的普通窗尺寸，避免误读最大化高度。
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (_probeOptions is null && IsLoaded && WindowState == WindowState.Normal)
            {
                SyncNormalWindowHeightForLogDrawer();
            }
        }));
    }

    /// <summary>
    /// 展开运行日志抽屉时分配剩余网格高度，并在普通交互窗口下同步增高与最小高度约束。
    /// </summary>
    private void LogToggleButton_Checked(object sender, RoutedEventArgs e)
    {
        MainContentRow.Height = GridLength.Auto;
        MainScrollViewer.MaxHeight = 310.0;
        LogRow.Height = new GridLength(1, GridUnitType.Star);

        if (_probeOptions is not null || !IsLoaded)
        {
            return;
        }

        // 非普通窗口（如最大化）下不提前抬高 MinHeight 或修改 Height，并保留 _appliedLogExpandDelta 原值；
        // 待窗口还原回 Normal 时由 StateChanged 统一补做展开增高，避免还原前篡改基准高度。
        if (WindowState == WindowState.Normal)
        {
            SyncNormalWindowHeightForLogDrawer();
        }
    }

    /// <summary>
    /// 收起运行日志抽屉时恢复网格与最小高度约束；普通窗口立即撤销已应用的展开增量，
    /// 非普通窗口保留待撤销增量直至还原回普通窗口时再扣除。
    /// </summary>
    private void LogToggleButton_Unchecked(object sender, RoutedEventArgs e)
    {
        MainScrollViewer.MaxHeight = double.PositiveInfinity;
        LogRow.Height = GridLength.Auto;
        if (_probeOptions is null)
        {
            MainContentRow.Height = new GridLength(1, GridUnitType.Star);
        }

        if (_probeOptions is not null)
        {
            return;
        }

        // 放宽最小高度限制不会拉大窗口，可在任意窗口状态下立即恢复折叠最小高度。
        MinHeight = CollapsedMinWindowHeight;
        if (!IsLoaded)
        {
            return;
        }

        if (WindowState == WindowState.Normal)
        {
            SyncNormalWindowHeightForLogDrawer();
        }
    }

    /// <summary>
    /// 按当前日志抽屉开关状态与已记录的展开增量，对齐普通交互窗口的高度与最小高度约束。
    /// </summary>
    private void SyncNormalWindowHeightForLogDrawer()
    {
        bool isExpanded = LogToggleButton.IsChecked == true;
        double currentHeight = ActualHeight > 0 ? ActualHeight : Height;

        if (isExpanded)
        {
            if (_appliedLogExpandDelta <= 0)
            {
                double maxHeight = Math.Max(currentHeight, Math.Max(ExpandedMinWindowHeight, SystemParameters.WorkArea.Height - 40));
                double targetHeight = Math.Min(maxHeight, currentHeight + LogDrawerHeightDelta);
                double finalHeight = Math.Max(ExpandedMinWindowHeight, targetHeight);

                MinHeight = ExpandedMinWindowHeight;
                Height = finalHeight;
                _appliedLogExpandDelta = Math.Max(0, finalHeight - currentHeight);
            }
            else
            {
                MinHeight = ExpandedMinWindowHeight;
                if (currentHeight < ExpandedMinWindowHeight)
                {
                    Height = ExpandedMinWindowHeight;
                }
            }
        }
        else
        {
            MinHeight = CollapsedMinWindowHeight;
            if (_appliedLogExpandDelta > 0)
            {
                double deltaToRevert = _appliedLogExpandDelta;
                _appliedLogExpandDelta = 0;
                Height = Math.Max(CollapsedMinWindowHeight, currentHeight - deltaToRevert);
            }
        }
    }

    // -------------------------------------------------------------------------
    // 自动化实录探针流程（保留第 1/2 步回归兼容）
    // -------------------------------------------------------------------------

    private async Task RunProbeAsync(ProbeRunOptions probe)
    {
        int exitCode = 0;

        try
        {
            string? logDir = Path.GetDirectoryName(probe.LogPath);
            if (!string.IsNullOrEmpty(logDir))
            {
                Directory.CreateDirectory(logDir);
            }

            AppendLog("=== 开始探针录制（通过 ScreenRecordingService） ===");
            AppendLog(
                $"配置: Dir={probe.Config.OutputDirectory}, API={probe.Config.CaptureApi}, FPS={probe.Config.Framerate}, " +
                $"CFR={probe.Config.IsFixedFramerate}, FragmentedMp4={probe.Config.IsFragmentedMp4Enabled}, " +
                $"HW={probe.Config.IsHardwareEncodingEnabled}, BitrateMode={probe.Config.BitrateMode}, " +
                $"Bitrate={probe.Config.BitrateBps}, Quality={probe.Config.Quality}, Audio={probe.Config.IsAudioEnabled}, " +
                $"StaticSec={probe.StaticSeconds}, MotionSec={probe.MotionSeconds}, KillAfterSec={probe.KillAfterSeconds}");

            if (probe.PlayTestAudio)
            {
                PrepareTestAudioWav();
            }

            ResetMotionVisuals();
            CanvasPhaseText.Text = $"PHASE 1: STATIC ({probe.StaticSeconds:F0}s) | {probe.Config.BitrateMode}";
            CanvasClockText.Text = "00:00.000 (STATIC)";

            string nativeLogPath = probe.LogPath + ".srl.log";
            RecordingStartResult startResult = await _recordingService.StartAsync(probe.Config, nativeLogPath);
            if (!startResult.Succeeded)
            {
                throw new InvalidOperationException($"探针启动失败：{startResult.ErrorMessage}");
            }

            AppendLog($"[探针] 会话 #{startResult.SessionId} 已开始，临时占位路径={startResult.TempFilePath}");

            _isMotionPhase = false;
            _motionTime = 0;
            _runClock.Restart();
            _lastTickSeconds = 0;

            if (probe.PlayTestAudio)
            {
                PlayTestAudioOnce();
            }

            if (probe.KillAfterSeconds > 0)
            {
                _isMotionPhase = true;
                CanvasPhaseText.Text = "CRASH RECOVERY TEST - CONTINUOUS MOTION";
                _motionTimer.Start();
                await Task.Delay(TimeSpan.FromSeconds(probe.KillAfterSeconds));
                AppendLog($"[强杀] 已录制约 {probe.KillAfterSeconds:F1} 秒，正在调用 Environment.Exit(99) 模拟异常退出。");
                FlushLogToFile(probe.LogPath);
                Environment.Exit(99);
            }

            if (probe.StaticSeconds > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(probe.StaticSeconds));
            }

            if (probe.MotionSeconds > 0)
            {
                CanvasPhaseText.Text = $"PHASE 2: CONTINUOUS MOTION ({probe.MotionSeconds:F0}s) | {probe.Config.BitrateMode}";
                _isMotionPhase = true;
                _lastTickSeconds = _runClock.Elapsed.TotalSeconds;
                _motionTimer.Start();
                await Task.Delay(TimeSpan.FromSeconds(probe.MotionSeconds));
                _motionTimer.Stop();
            }

            CleanupTestAudio();
            RecordingStopResult stopResult = await _recordingService.StopAsync();
            AppendLog(
                $"[探针] 停录结果: Succeeded={stopResult.Succeeded}, FinalState={stopResult.FinalState}, " +
                $"OutputFilePath={stopResult.OutputFilePath ?? "<none>"}, Error={stopResult.ErrorMessage ?? "<none>"}, " +
                $"StopToTerminal={stopResult.StopToTerminalMs} ms, Dispose={stopResult.DisposeMs} ms (Count={stopResult.DisposeCount})");

            if (!stopResult.Succeeded || string.IsNullOrWhiteSpace(stopResult.OutputFilePath) || !File.Exists(stopResult.OutputFilePath))
            {
                exitCode = 2;
            }
            else
            {
                var fi = new FileInfo(stopResult.OutputFilePath);
                AppendLog($"[探针] 最终提交文件存在: Path={stopResult.OutputFilePath}, Size={fi.Length} bytes");
            }
        }
        catch (Exception ex)
        {
            AppendLog($"[异常] {ex.GetType().Name}: {ex.Message}");
            exitCode = 1;
        }
        finally
        {
            _motionTimer.Stop();
            CleanupTestAudio();
            FlushLogToFile(probe.LogPath);
            Application.Current.Shutdown(exitCode);
        }
    }

    private void ResetMotionVisuals()
    {
        Canvas.SetLeft(MotionBar1, 20);
        Canvas.SetLeft(MotionBar2, 280);
        Canvas.SetLeft(MotionBar3, 580);
        Canvas.SetLeft(MotionBar4, 120);
        Canvas.SetLeft(MotionBar5, 480);
        Canvas.SetLeft(SweepBar, 0);
    }

    private void MotionTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isMotionPhase)
        {
            return;
        }

        double now = _runClock.Elapsed.TotalSeconds;
        double dt = Math.Max(0.001, now - _lastTickSeconds);
        _lastTickSeconds = now;
        _motionTime += dt;

        double canvasW = Math.Max(800, MotionCanvas.ActualWidth);
        double canvasH = Math.Max(400, MotionCanvas.ActualHeight);

        Canvas.SetLeft(MotionBar1, PingPong(_motionTime * 520.0, canvasW - MotionBar1.Width));
        Canvas.SetLeft(MotionBar2, PingPong(_motionTime * 680.0 + 300.0, canvasW - MotionBar2.Width));
        Canvas.SetLeft(MotionBar3, PingPong(_motionTime * 460.0 + 600.0, canvasW - MotionBar3.Width));
        Canvas.SetLeft(MotionBar4, PingPong(_motionTime * 740.0 + 150.0, canvasW - MotionBar4.Width));
        Canvas.SetLeft(MotionBar5, PingPong(_motionTime * 600.0 + 450.0, canvasW - MotionBar5.Width));
        Canvas.SetLeft(SweepBar, (_motionTime * 900.0) % canvasW);
        SweepBar.Height = canvasH;

        CanvasClockText.Text = $"{_runClock.Elapsed:mm\\:ss\\.fff} (MOTION)";
    }

    private static double PingPong(double value, double max)
    {
        if (max <= 0)
        {
            return 0;
        }
        double period = max * 2.0;
        double m = value % period;
        return m <= max ? m : period - m;
    }

    private void PrepareTestAudioWav()
    {
        _tempWavPath = Path.Combine(Path.GetTempPath(), $"videorecord_test_tone_{App.CurrentProcessId}.wav");
        const int sampleRate = 48000;
        const int seconds = 16;
        const int totalSamples = sampleRate * seconds;
        const short bitsPerSample = 16;
        const short channels = 2;
        int dataSize = totalSamples * channels * (bitsPerSample / 8);

        using var fs = new FileStream(_tempWavPath, FileMode.Create, FileAccess.Write, FileShare.Read);
        using var bw = new BinaryWriter(fs);

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataSize);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write(channels);
        bw.Write(sampleRate);
        bw.Write(sampleRate * channels * (bitsPerSample / 8));
        bw.Write((short)(channels * (bitsPerSample / 8)));
        bw.Write(bitsPerSample);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataSize);

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double cycle = t % 2.0;
            short sample = 0;
            if (cycle < 0.6)
            {
                double freq = ((int)(t / 2.0) % 2 == 0) ? 440.0 : 880.0;
                sample = (short)(Math.Sin(2.0 * Math.PI * freq * t) * 7000.0);
            }
            bw.Write(sample);
            bw.Write(sample);
        }

        _testAudioPlayer = new MediaPlayer();
        _testAudioPlayer.Volume = 0.35;
        _testAudioPlayer.Open(new Uri(_tempWavPath));
    }

    private void PlayTestAudioOnce()
    {
        if (_testAudioPlayer is not null)
        {
            _testAudioPlayer.Position = TimeSpan.Zero;
            _testAudioPlayer.Play();
            AppendLog("已开始通过系统默认播放端点播放测试提示音。");
        }
    }

    private void CleanupTestAudio()
    {
        if (_testAudioPlayer is not null)
        {
            try
            {
                _testAudioPlayer.Stop();
                _testAudioPlayer.Close();
            }
            catch
            {
                // 清理测试播放器时忽略非关键异常。
            }
            _testAudioPlayer = null;
        }

        if (!string.IsNullOrEmpty(_tempWavPath) && File.Exists(_tempWavPath))
        {
            try
            {
                File.Delete(_tempWavPath);
            }
            catch
            {
                // 临时测试音删除失败不影响录制结果。
            }
        }
    }

    private void AppendLog(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
            {
                Dispatcher.BeginInvoke(new Action(() => AppendLog(message)));
            }
            return;
        }

        string line = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";
        _logBuffer.AppendLine(line);
        LogBox.AppendText(line + Environment.NewLine);
        LogBox.ScrollToEnd();
    }

    private void FlushManualLogIfConfigured()
    {
        if (_manualLogPath is not null && !string.IsNullOrWhiteSpace(_manualLogPath))
        {
            FlushLogToFile(_manualLogPath);
        }
    }

    private void FlushLogToFile(string path)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(path, _logBuffer.ToString(), Encoding.UTF8);
        }
        catch
        {
            // 日志落盘失败不阻断退出。
        }
    }
}
