using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace VideoRecord.App;

/// <summary>
/// 职责：在前台或隐藏窗口中识别 Ctrl、R、C 同时按下的一次边沿，原按键照常交给前台程序。
/// 依赖：Windows 原始键盘输入与 WPF 消息源；仅维护组合键的按下状态，不保存输入内容。
/// 生命周期边界：只为产品主窗口注册，退出时注销并移除窗口消息回调。
/// </summary>
internal sealed class RecordingShortcut : IDisposable
{
    private const int WmInput = 0x00FF;
    private const uint RidInput = 0x10000003;
    private const uint InputSink = 0x00000100;
    private const uint Remove = 0x00000001;
    private const uint KeyboardInput = 1;
    private const ushort KeyReleased = 0x0001;
    private const ushort ExtendedKey = 0x0002;
    private static readonly uint DeviceSize = (uint)Marshal.SizeOf<RawInputDevice>();
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<RawInputHeader>();
    private static readonly uint InputSize = (uint)Marshal.SizeOf<RawKeyboardInput>();

    private readonly HwndSource _source;
    private readonly Action _toggle;
    private KeyBits _keys;

    [Flags]
    private enum KeyBits
    {
        None = 0,
        LeftCtrl = 1,
        RightCtrl = 2,
        Ctrl = LeftCtrl | RightCtrl,
        R = 4,
        C = 8,
        Letters = R | C
    }

    private RecordingShortcut(HwndSource source, Action toggle)
    {
        _source = source;
        _toggle = toggle;
        source.AddHook(ProcessWindowMessage);
    }

    /// <summary>注册接收后台键盘消息。系统拒绝注册时返回空，产品仍可通过按钮启停。</summary>
    /// <param name="source">主窗口的原生消息源。</param>
    /// <param name="toggle">切换当前录制状态的界面回调。</param>
    internal static RecordingShortcut? TryRegister(HwndSource source, Action toggle)
    {
        var device = GetKeyboardDevice(InputSink, source.Handle);
        return RegisterRawInputDevices(ref device, 1, DeviceSize) ? new RecordingShortcut(source, toggle) : null;
    }

    /// <summary>注销当前进程的键盘输入注册，并从仍存活的窗口移除回调。</summary>
    public void Dispose()
    {
        var device = GetKeyboardDevice(Remove, IntPtr.Zero);
        RegisterRawInputDevices(ref device, 1, DeviceSize);
        if (!_source.IsDisposed)
        {
            _source.RemoveHook(ProcessWindowMessage);
        }
    }

    private IntPtr ProcessWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmInput)
        {
            return IntPtr.Zero;
        }

        uint size = InputSize;
        if (GetRawInputData(lParam, RidInput, out var input, ref size, HeaderSize) == InputSize
            && input.Header.Type == KeyboardInput && UpdateChord(input.VirtualKey, input.Flags))
        {
            // 切换录制排到消息派发之后，保证原始输入处理只读取当前按键状态。
            _source.Dispatcher.BeginInvoke(_toggle);
        }
        // 让 WPF 的默认窗口过程继续处理消息并完成系统清理。
        return IntPtr.Zero;
    }

    private bool UpdateChord(ushort virtualKey, ushort flags)
    {
        KeyBits key = virtualKey switch
        {
            0x11 => (flags & ExtendedKey) == 0 ? KeyBits.LeftCtrl : KeyBits.RightCtrl,
            0xA2 => KeyBits.LeftCtrl,
            0xA3 => KeyBits.RightCtrl,
            0x52 => KeyBits.R,
            0x43 => KeyBits.C,
            _ => KeyBits.None
        };
        bool wasPressed = IsChordPressed;
        _keys = (flags & KeyReleased) == 0 ? _keys | key : _keys & ~key;
        return !wasPressed && IsChordPressed;
    }

    private bool IsChordPressed => (_keys & KeyBits.Ctrl) != 0 && (_keys & KeyBits.Letters) == KeyBits.Letters;

    private static RawInputDevice GetKeyboardDevice(uint flags, IntPtr target) => new()
    {
        UsagePage = 0x01,
        Usage = 0x06,
        Flags = flags,
        Target = target
    };

    // 此处结构与 Windows 原始输入 API 的本机布局一致。
    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboardInput
    {
        public RawInputHeader Header;
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VirtualKey;
        public uint Message;
        public uint ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(ref RawInputDevice device, uint count, uint deviceSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr input, uint command, out RawKeyboardInput data, ref uint size, uint headerSize);
}
