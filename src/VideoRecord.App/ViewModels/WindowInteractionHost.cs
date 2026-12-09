using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VideoRecord.App.ViewModels;

/// <summary>
/// 界面计时器抽象。
/// 职责：为录制时长刷新提供可替换的定时触发能力，生产环境绑定 WPF DispatcherTimer，测试环境可注入可控假计时器。
/// 依赖：无外部依赖。
/// 生命周期边界：由 MainViewModel 持有并在窗口退出时停止、退订与释放。
/// </summary>
public interface IUiTimer : IDisposable
{
    /// <summary>
    /// 计时器当前是否正在运行。
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// 定时触发事件。
    /// </summary>
    event EventHandler? Tick;

    /// <summary>
    /// 启动计时器。
    /// </summary>
    void Start();

    /// <summary>
    /// 停止计时器。
    /// </summary>
    void Stop();
}

/// <summary>
/// 窗口交互宿主抽象。
/// 职责：隔离目录选择对话框、资源管理器打开、强退确认弹窗、窗口关闭与强制退出的平台实现，使界面与关窗状态机可完整自动化验证。
/// 依赖：无外部依赖。
/// 生命周期边界：由 MainWindow 或测试桩提供，随 MainViewModel 生命周期存在。
/// </summary>
public interface IWindowInteractionHost
{
    /// <summary>
    /// 弹出目录选择对话框并返回用户选择的目录路径；取消时返回 null。
    /// </summary>
    /// <param name="initialDirectory">已预先验证可访问的初始展开目录；为空时不强制指定。</param>
    /// <returns>选中的目录绝对路径，或取消时为 null。</returns>
    string? PickFolder(string initialDirectory);

    /// <summary>
    /// 在系统文件资源管理器中打开指定目录（由 ViewModel 在后台线程调用，避免慢卷阻塞 Dispatcher）。
    /// </summary>
    /// <param name="directoryPath">要打开的目录路径。</param>
    void OpenDirectory(string directoryPath);

    /// <summary>
    /// 在系统文件资源管理器中定位并选中指定文件（由 ViewModel 在后台线程调用，避免慢卷阻塞 Dispatcher）。
    /// </summary>
    /// <param name="filePath">要定位的文件路径。</param>
    void OpenFileLocation(string filePath);

    /// <summary>
    /// 弹出强退确认对话框，让用户在“继续等待”与“确认强制退出”之间选择。
    /// </summary>
    /// <param name="phaseTitle">当前真实阶段标题。</param>
    /// <param name="detailMessage">详细风险提示（包含输出可能损坏或残留临时文件的警告）。</param>
    /// <returns>用户确认强制退出返回 true；选择继续等待返回 false。</returns>
    bool ConfirmForceExit(string phaseTitle, string detailMessage);

    /// <summary>
    /// 请求宿主窗口执行正常关闭（必须通过异步派发避免在 Closing 回调栈内重入 Window.Close）。
    /// </summary>
    void RequestWindowClose();

    /// <summary>
    /// 在用户明确确认后强制终止当前进程。
    /// </summary>
    /// <param name="exitCode">进程退出码。</param>
    void ForceExitProcess(int exitCode);
}

/// <summary>
/// 基于 WPF DispatcherTimer 的界面计时器实现。
/// 职责：在 UI 线程定时触发 Tick 事件，供 MainViewModel 刷新录制时长显示。
/// 依赖：依赖 WPF DispatcherTimer。
/// 生命周期边界：随 MainViewModel 创建并在 Dispose 时停止与退订。
/// </summary>
internal sealed class WpfUiTimer : IUiTimer
{
    private readonly DispatcherTimer _timer;

    /// <summary>
    /// 创建 WPF 界面计时器。
    /// </summary>
    /// <param name="dispatcher">绑定的 WPF Dispatcher。</param>
    /// <param name="interval">触发周期。</param>
    public WpfUiTimer(Dispatcher dispatcher, TimeSpan interval)
    {
        _timer = new DispatcherTimer(interval, DispatcherPriority.Normal, OnTick, dispatcher)
        {
            IsEnabled = false
        };
    }

    /// <inheritdoc />
    public bool IsRunning => _timer.IsEnabled;

    /// <inheritdoc />
    public event EventHandler? Tick;

    /// <inheritdoc />
    public void Start() => _timer.Start();

    /// <inheritdoc />
    public void Stop() => _timer.Stop();

    /// <inheritdoc />
    public void Dispose()
    {
        _timer.Stop();
        Tick = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        Tick?.Invoke(this, e);
    }
}

/// <summary>
/// 基于 WPF 主窗口的平台交互宿主实现。
/// 职责：实现目录选择对话框、资源管理器打开、强退确认弹窗、非重入正常关窗与确认后强退。
/// 依赖：依赖 WPF Window、OpenFolderDialog、MessageBox 与 Process。
/// 生命周期边界：随 MainWindow 创建与销毁。
/// </summary>
internal sealed class WpfWindowInteractionHost : IWindowInteractionHost
{
    private readonly Window _owner;
    private readonly Action _beforeForceExit;
    private readonly Func<string, string, bool>? _confirmForceExitOverride;

    /// <summary>
    /// 创建 WPF 窗口交互宿主。
    /// </summary>
    /// <param name="owner">宿主主窗口。</param>
    /// <param name="beforeForceExit">强制退出前的日志刷盘等收尾回调。</param>
    /// <param name="confirmForceExitOverride">可选的强退确认弹窗替换委托（用于真实 WPF 窗口受控测试）。</param>
    public WpfWindowInteractionHost(
        Window owner,
        Action beforeForceExit,
        Func<string, string, bool>? confirmForceExitOverride = null)
    {
        _owner = owner;
        _beforeForceExit = beforeForceExit;
        _confirmForceExitOverride = confirmForceExitOverride;
    }

    /// <inheritdoc />
    public string? PickFolder(string initialDirectory)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择录像保存目录",
            Multiselect = false
        };

        // 严格遵守 S3-05：此处不在 UI 线程同步调用 Directory.Exists，由调用方在后台探测有效后再传入。
        if (!string.IsNullOrWhiteSpace(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog(_owner) == true ? dialog.FolderName : null;
    }

    /// <inheritdoc />
    public void OpenDirectory(string directoryPath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{directoryPath}\"",
            UseShellExecute = true
        });
    }

    /// <inheritdoc />
    public void OpenFileLocation(string filePath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{filePath}\"",
            UseShellExecute = true
        });
    }

    /// <inheritdoc />
    public bool ConfirmForceExit(string phaseTitle, string detailMessage)
    {
        if (_confirmForceExitOverride is not null)
        {
            return _confirmForceExitOverride(phaseTitle, detailMessage);
        }

        MessageBoxResult result = MessageBox.Show(
            _owner,
            detailMessage,
            $"确认强制退出 — {phaseTitle}",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        return result == MessageBoxResult.Yes;
    }

    /// <inheritdoc />
    public void RequestWindowClose()
    {
        // 严格遵守 S3-01：无论当前是否已在 UI 线程，一律通过 Dispatcher.BeginInvoke 排到下一帧执行，
        // 防止在 Window.Closing 调用栈尚未退出的状态下同步重入 Window.Close() 触发 VerifyNotClosing 异常。
        if (_owner.Dispatcher.HasShutdownStarted || _owner.Dispatcher.HasShutdownFinished)
        {
            return;
        }

        _owner.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
        {
            if (_owner.IsLoaded)
            {
                _owner.Close();
            }
        }));
    }

    /// <inheritdoc />
    public void ForceExitProcess(int exitCode)
    {
        _beforeForceExit();
        Environment.Exit(exitCode);
    }
}
