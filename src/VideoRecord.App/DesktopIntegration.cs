using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace VideoRecord.App;

/// <summary>
/// 职责：管理 Windows 托盘图标、状态提示及恢复和退出入口。
/// 依赖：WPF 主窗口、系统通知区域及内嵌 ICO。
/// 生命周期边界：只为普通交互窗口创建，随窗口真实关闭释放通知图标和快捷键。
/// </summary>
internal sealed class DesktopIntegration : IDisposable
{
    private readonly MainWindow _window;
    private readonly Icon _icon;
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.NotifyIcon _tray = new();
    private readonly RecordingShortcut? _shortcut;
    private bool _disposed;

    /// <summary>是否已注册后台录制快捷键。</summary>
    internal bool ShortcutAvailable => _shortcut is not null;

    /// <summary>在主窗口线程初始化桌面入口。托盘创建失败时释放已创建资源并传递系统异常。</summary>
    /// <param name="window">已显示并持有原生句柄的主窗口。</param>
    /// <param name="toggleRecording">识别到快捷键后执行的录制切换。</param>
    /// <param name="exit">经现有关窗流程退出程序的入口。</param>
    internal DesktopIntegration(MainWindow window, Action toggleRecording, Action exit)
    {
        _window = window;
        var uri = new Uri("pack://application:,,,/Assets/VideoRecord.ico");
        using Stream resource = Application.GetResourceStream(uri).Stream;
        _icon = new Icon(resource, Forms.SystemInformation.SmallIconSize);

        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (HwndSource.FromHwnd(handle) is { } source)
            {
                _shortcut = RecordingShortcut.TryRegister(source, toggleRecording);
            }

            _menu.Items.Add("打开 VideoRecord", null, (_, _) => window.Dispatcher.BeginInvoke(new Action(RestoreWindow)));
            _menu.Items.Add("退出 VideoRecord", null, (_, _) => window.Dispatcher.BeginInvoke(exit));
            _tray.Icon = _icon;
            _tray.ContextMenuStrip = _menu;
            _tray.MouseDoubleClick += TrayMouseDoubleClick;
            UpdateTrayText();
            _tray.Visible = true;
            _window.ViewModel.PropertyChanged += OnViewModelChanged;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>移除通知图标并释放菜单、图标和快捷键的窗口消息订阅。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.ViewModel.PropertyChanged -= OnViewModelChanged;
        _shortcut?.Dispose();
        _tray.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }

    private void TrayMouseDoubleClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button == Forms.MouseButtons.Left)
        {
            _window.Dispatcher.BeginInvoke(new Action(RestoreWindow));
        }
    }

    private void RestoreWindow()
    {
        if (!_disposed && !_window.Dispatcher.HasShutdownStarted)
        {
            _window.Show();
            if (_window.WindowState == WindowState.Minimized)
            {
                _window.WindowState = WindowState.Normal;
            }
            _window.Activate();
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_window.ViewModel.PhaseLabel))
        {
            UpdateTrayText();
        }
    }

    private void UpdateTrayText()
    {
        string shortcut = ShortcutAvailable ? "Ctrl+R+C" : "快捷键不可用";
        _tray.Text = $"VideoRecord · {_window.ViewModel.PhaseLabel} · {shortcut}";
    }
}
