using System.Runtime.InteropServices;

namespace VideoRecord.App.ViewModels;

/// <summary>
/// 职责：在主窗口上打开原生目录选择框并返回文件系统路径。
/// 依赖：Windows Shell 的 IFileOpenDialog 与 IShellItem。
/// 生命周期边界：每次调用独立创建并释放原生对象。
/// </summary>
internal static class WindowsFolderDialog
{
    private const uint PickFolders = 0x20;
    private const uint ForceFileSystem = 0x40;
    private const uint FileSystemPath = 0x80058000;
    private const int Cancelled = unchecked((int)0x800704C7);

    /// <summary>在 UI STA 线程显示模态目录选择框。</summary>
    /// <param name="owner">已创建的主窗口句柄。</param>
    /// <param name="initialDirectory">在后台确认存在的初始目录，允许为空。</param>
    /// <returns>所选文件系统路径，取消时返回空。</returns>
    /// <exception cref="COMException">Shell 无法完成操作。</exception>
    internal static string? Show(IntPtr owner, string initialDirectory)
    {
        var dialog = (IFileOpenDialog)new FileOpenDialog();
        IShellItem? selection = null;
        IntPtr path = IntPtr.Zero;
        try
        {
            dialog.GetOptions(out uint options);
            dialog.SetOptions(options | PickFolders | ForceFileSystem);
            dialog.SetTitle("选择录像保存目录");
            if (!string.IsNullOrWhiteSpace(initialDirectory))
            {
                SetInitialFolder(dialog, initialDirectory);
            }

            int result = dialog.Show(owner);
            if (result == Cancelled)
            {
                return null;
            }
            if (result != 0)
            {
                throw new COMException("无法完成目录选择。", result);
            }

            dialog.GetResult(out selection);
            selection.GetDisplayName(FileSystemPath, out path);
            return Marshal.PtrToStringUni(path);
        }
        finally
        {
            Marshal.FreeCoTaskMem(path);
            if (selection is not null)
            {
                Marshal.ReleaseComObject(selection);
            }
            Marshal.ReleaseComObject(dialog);
        }
    }

    private static void SetInitialFolder(IFileOpenDialog dialog, string directory)
    {
        // 调用方已在后台探测目录。仅在此期间目录失效时交由 Shell 决定默认位置。
        Guid shellItemId = typeof(IShellItem).GUID;
        int result = SHCreateItemFromParsingName(directory, IntPtr.Zero, ref shellItemId, out IShellItem? folder);
        try
        {
            if (result == 0)
            {
                result = dialog.SetFolder(folder!);
            }

            switch (unchecked((uint)result))
            {
                case 0:
                case 0x80070002: // 文件不存在。
                case 0x80070003: // 路径不存在。
                case 0x8007010B: // 目录名无效。
                    return;
                default:
                    throw new COMException("无法设置初始保存目录。", result);
            }
        }
        finally
        {
            if (folder is not null)
            {
                Marshal.ReleaseComObject(folder);
            }
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHCreateItemFromParsingName(
        string path, IntPtr bindingContext, ref Guid interfaceId, out IShellItem? item);

    // 职责：激活 Shell 对话框。依赖：Windows Shell。生命周期：一次模态选择。
    [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
    private class FileOpenDialog
    {
    }

    // 职责：访问继承自 IModalWindow 与 IFileDialog 的方法。依赖：Shell ABI。生命周期：随目录对话框释放。
    // 按原生虚表顺序声明至 GetResult，保留中间未调用的槽位。
    [ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog
    {
        [PreserveSig] int Show(IntPtr owner);
        void SetFileTypes(uint count, IntPtr filters);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem folder);
        [PreserveSig] int SetFolder(IShellItem folder);
        void GetFolder(out IShellItem folder);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName(out IntPtr name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out IShellItem item);
    }

    // 职责：读取 Shell 项的实际路径。依赖：Shell ABI。生命周期：单次目录设定或结果查询。
    // 按原生虚表顺序声明至 GetDisplayName。
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr bindingContext, ref Guid handler, ref Guid interfaceId, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint nameType, out IntPtr name);
    }
}
