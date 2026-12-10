using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;

namespace VideoRecord.App;

/// <summary>
/// 职责：为轻量化单文件应用准备录制库，并启动 WPF。
/// 依赖：嵌入资源、SHA-256、Windows 文件替换 API 和 WPF。
/// 生命周期边界：在进程入口注册绑定回调，已加载的程序集由当前进程复用。
/// </summary>
internal static class Program
{
    private const string RecorderAssemblyName = "ScreenRecorderLib";
    private const string RecorderFileName = RecorderAssemblyName + ".dll";
    private const string RecorderResourceName = "VideoRecord." + RecorderFileName;
    private const uint MoveFileReplaceExisting = 1;
    private static readonly object LoadLock = new();
    private static Assembly? _recorderAssembly;

    [STAThread]
    private static int Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += ResolveRecorder;
        try
        {
            return RunApplication();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"VideoRecord 启动失败。\n\n{ex.GetBaseException().Message}", "VideoRecord",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
        finally
        {
            AppDomain.CurrentDomain.AssemblyResolve -= ResolveRecorder;
        }
    }

    // 先注册解析回调，再进入含产品 WPF 类型的代码，防止 JIT 提前绑定录制库。
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunApplication()
    {
        App.Main();
        return Environment.ExitCode;
    }

    private static Assembly? ResolveRecorder(object? sender, ResolveEventArgs args)
    {
        // CLR 静态绑定允许请求方为空。只按目标程序集简名判断，不读取请求方。
        if (!string.Equals(new AssemblyName(args.Name).Name, RecorderAssemblyName, StringComparison.Ordinal))
        {
            return null;
        }

        lock (LoadLock)
        {
            if (_recorderAssembly is null)
            {
                string localRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string path;
                if (string.IsNullOrEmpty(localRoot))
                {
                    path = PrepareRecorderFile(Path.GetTempPath());
                }
                else
                {
                    try
                    {
                        path = PrepareRecorderFile(localRoot);
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException)
                    {
                        path = PrepareRecorderFile(Path.GetTempPath());
                    }
                }

                _recorderAssembly = Assembly.LoadFrom(path);
            }
            return _recorderAssembly;
        }
    }

    private static string PrepareRecorderFile(string root)
    {
        string directory = Path.Combine(root, "VideoRecord", "runtime", "x64", RecorderPayloadHash.Sha256);
        Directory.CreateDirectory(directory);
        string targetPath = Path.Combine(directory, RecorderFileName);
        if (File.Exists(targetPath) && HasExpectedHash(targetPath))
        {
            return targetPath;
        }

        string tempPath = Path.Combine(directory, $"ScreenRecorderLib.{App.CurrentProcessId}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (Stream payload = typeof(Program).Assembly.GetManifestResourceStream(RecorderResourceName)
                ?? throw new InvalidDataException("嵌入的录制库资源不存在。"))
            using (var output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                payload.CopyTo(output);
            }

            // 已关闭缓存校验和临时写入句柄。仅在原子替换成功且新目标完整校验通过后允许加载。
            if (!MoveFileExW(tempPath, targetPath, MoveFileReplaceExisting))
            {
                int error = Marshal.GetLastWin32Error();
                throw new Win32Exception(error, $"无法更新录制库缓存（Win32 错误 {error}）。");
            }
            if (!HasExpectedHash(targetPath))
            {
                throw new InvalidDataException("录制库缓存的 SHA-256 校验失败。");
            }

            return targetPath;
        }
        finally
        {
            // 仅尝试清理本次的临时文件，保留原始失败原因。
            try
            {
                File.Delete(tempPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static bool HasExpectedHash(string path)
    {
        using var stream = File.OpenRead(path);
        using var algorithm = SHA256.Create();
        string hash = BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", string.Empty);
        return string.Equals(hash, RecorderPayloadHash.Sha256, StringComparison.Ordinal);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileExW(string existingFileName, string newFileName, uint flags);
}
