using System.IO;

namespace VideoRecord.App.Services;

/// <summary>
/// 文件占位、无覆盖提交或失败保留的结果对象。
/// 职责：统一表达临时占位、正常提交、不完整保留及零字节清理的成功状态、最终路径与可读错误信息。
/// 依赖：无外部依赖。
/// 生命周期边界：由 RecordingFileCommitter 返回后即不可变。
/// </summary>
public sealed record FileOperationResult
{
    /// <summary>
    /// 操作是否按预期完成。
    /// </summary>
    public bool Succeeded { get; init; }

    /// <summary>
    /// 最终可访问的文件路径（正常提交路径、_incomplete 保留路径，或移动失败时保留的原临时路径）；文件已清理或不存在时为空。
    /// </summary>
    public string? AccessiblePath { get; init; }

    /// <summary>
    /// 是否确认删除了属于本次会话的零字节临时文件。
    /// </summary>
    public bool DeletedZeroByteTempFile { get; init; }

    /// <summary>
    /// 是否因为目标文件名冲突而启用了递增编号（_1、_2...）。
    /// </summary>
    public bool UsedConflictSuffix { get; init; }

    /// <summary>
    /// 若操作打开了独占临时文件流，则由该字段移交调用方持有；须在 Recorder.Dispose() 返回后关闭。
    /// </summary>
    public Stream? OpenedStream { get; init; }

    /// <summary>
    /// 失败时的可读原因；成功时为空。
    /// </summary>
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// 录制输出目录、同目录临时占位、无覆盖提交与失败产物保留管理器。
/// 职责：严格执行“CreateNew 临时占位 → 释放后同目录无覆盖移动 → 仅目标同名冲突递增后缀 → 失败/未知保留 _incomplete 或清理零字节”的文件所有权契约。
/// 依赖：依赖 System.IO 与 Windows Win32 冲突错误码约定。
/// 生命周期边界：无状态服务组件，每次调用仅操作当次会话传入的路径，绝不认领历史遗留临时文件。
/// </summary>
public sealed class RecordingFileCommitter
{
    // Windows 下 FileMode.CreateNew 或 File.Move 遇到同名目标时的 Win32 错误码。
    private const int Win32ErrorFileExists = 80;
    private const int Win32ErrorAlreadyExists = 183;

    private readonly Func<string> _randomTokenProvider;
    private readonly Func<FileStream, Stream>? _streamDecorator;
    private readonly int _maxTempReserveAttempts;
    private readonly int _maxCommitSuffixAttempts;

    /// <summary>
    /// 初始化文件提交管理器。
    /// </summary>
    /// <param name="randomTokenProvider">可选的临时文件名随机段生成器；默认生成 8 位十六进制随机串，测试可注入以确定性验证冲突重试。</param>
    /// <param name="maxTempReserveAttempts">临时文件 CreateNew 冲突最大重试次数，默认 32 次。</param>
    /// <param name="maxCommitSuffixAttempts">目标文件同名冲突最大递增后缀次数，默认 1000 次。</param>
    /// <param name="streamDecorator">可选的独占流装饰器（生产默认不包装，受控测试可用于注入 Flush 异常并验证 Dispose 必调）。</param>
    public RecordingFileCommitter(
        Func<string>? randomTokenProvider = null,
        int maxTempReserveAttempts = 32,
        int maxCommitSuffixAttempts = 1000,
        Func<FileStream, Stream>? streamDecorator = null)
    {
        _randomTokenProvider = randomTokenProvider ?? (() => Guid.NewGuid().ToString("N").Substring(0, 8));
        _streamDecorator = streamDecorator;
        _maxTempReserveAttempts = Math.Max(1, maxTempReserveAttempts);
        _maxCommitSuffixAttempts = Math.Max(1, maxCommitSuffixAttempts);
    }

    /// <summary>
    /// 解析并规范化输出目录；当配置为空时使用“系统视频目录\VideoRecord”。
    /// </summary>
    /// <param name="configuredDirectory">用户或配置指定的输出目录。</param>
    /// <returns>规范化后的目录绝对路径。</returns>
    /// <exception cref="InvalidOperationException">当无法解析默认目录或路径非法时抛出。</exception>
    public static string ResolveOutputDirectory(string? configuredDirectory)
    {
        string rawPath;
        if (configuredDirectory is null || string.IsNullOrWhiteSpace(configuredDirectory))
        {
            string myVideos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrWhiteSpace(myVideos))
            {
                throw new InvalidOperationException("无法解析系统“视频”目录（SpecialFolder.MyVideos 为空），请手动指定有效的保存目录。");
            }
            rawPath = Path.Combine(myVideos, "VideoRecord");
        }
        else
        {
            rawPath = configuredDirectory.Trim();
        }

        try
        {
            return Path.GetFullPath(rawPath);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"输出目录路径无效（{rawPath}）：{ex.Message}", ex);
        }
    }

    /// <summary>
    /// 在目标输出目录中通过 FileMode.CreateNew 实际占用同目录临时文件，并保持独占流打开供流重载录制写入。
    /// 仅当确认临时文件名冲突时生成新名重试；目录无效、无权限或其他 I/O 失败立即返回错误。
    /// </summary>
    /// <param name="outputDirectory">规范化后的输出目录路径。</param>
    /// <param name="sessionStartedLocal">会话开始本地时间，用于生成时间戳。</param>
    /// <param name="processId">当前进程 ID，用于区分多实例。</param>
    /// <returns>包含占位临时文件路径与独占打开的 FileStream，或可读失败原因的结果。</returns>
    public FileOperationResult ReserveTempFileStream(string outputDirectory, DateTime sessionStartedLocal, int processId)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            return new FileOperationResult
            {
                Succeeded = false,
                ErrorMessage = "输出目录不能为空。"
            };
        }

        // 若同名普通文件占住了目录路径，直接报错，避免 Directory.CreateDirectory 产生晦涩异常。
        if (File.Exists(outputDirectory))
        {
            return new FileOperationResult
            {
                Succeeded = false,
                ErrorMessage = $"输出目录路径被同名文件占用：{outputDirectory}"
            };
        }

        try
        {
            Directory.CreateDirectory(outputDirectory);
        }
        catch (Exception ex)
        {
            return new FileOperationResult
            {
                Succeeded = false,
                ErrorMessage = $"无法创建或访问输出目录（{outputDirectory}）：{ex.Message}"
            };
        }

        string stamp = sessionStartedLocal.ToString("yyyyMMdd_HHmmss");
        bool retriedByConflict = false;

        for (int attempt = 0; attempt < _maxTempReserveAttempts; attempt++)
        {
            string token = _randomTokenProvider();
            string fileName = $".Record_{stamp}_{processId}_{token}.tmp.mp4";
            string candidatePath = Path.Combine(outputDirectory, fileName);

            try
            {
                // 使用 CreateNew + ReadWrite + FileShare.None 原子占位并保持流打开，
                // 既避免 ScreenRecorderLib 7.0.1 路径重载拒写已存在 0 字节文件，又彻底消除并发抢占窗口。
                var rawStream = new FileStream(candidatePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                Stream stream = _streamDecorator is not null ? _streamDecorator(rawStream) : rawStream;
                return new FileOperationResult
                {
                    Succeeded = true,
                    AccessiblePath = candidatePath,
                    OpenedStream = stream,
                    UsedConflictSuffix = retriedByConflict
                };
            }
            catch (IOException ex) when (IsFileAlreadyExistsException(ex))
            {
                retriedByConflict = true;
            }
            catch (Exception ex)
            {
                return new FileOperationResult
                {
                    Succeeded = false,
                    ErrorMessage = $"无法在输出目录创建临时录制文件（{outputDirectory}）：{ex.Message}"
                };
            }
        }

        return new FileOperationResult
        {
            Succeeded = false,
            ErrorMessage = $"在输出目录（{outputDirectory}）连续 {_maxTempReserveAttempts} 次生成临时文件名均冲突，已中止启动。"
        };
    }

    /// <summary>
    /// 正常录制完成且释放结束后，将非空临时文件同目录无覆盖提交为 Record_yyyyMMdd_HHmmss[_N].mp4。
    /// 仅确认目标文件名冲突时递增 _1、_2...；目录消失、无权限或其他 I/O 失败立即终止移动并保留临时文件。
    /// </summary>
    /// <param name="tempFilePath">当次会话的同目录临时文件路径。</param>
    /// <param name="sessionStartedLocal">会话开始本地时间。</param>
    /// <returns>提交结果（成功返回最终路径；失败时返回原因与仍可访问的原临时路径）。</returns>
    public FileOperationResult CommitCompletedFile(string tempFilePath, DateTime sessionStartedLocal)
    {
        if (string.IsNullOrWhiteSpace(tempFilePath) || !File.Exists(tempFilePath))
        {
            return new FileOperationResult
            {
                Succeeded = false,
                ErrorMessage = $"录制完成但临时文件不存在，无法提交：{tempFilePath}"
            };
        }

        long length;
        try
        {
            length = new FileInfo(tempFilePath).Length;
        }
        catch (Exception ex)
        {
            return new FileOperationResult
            {
                Succeeded = false,
                AccessiblePath = tempFilePath,
                ErrorMessage = $"无法读取临时文件大小，已保留原临时文件（{tempFilePath}）：{ex.Message}"
            };
        }

        if (length <= 0)
        {
            bool deleted = TryDeleteTempFile(tempFilePath);
            return new FileOperationResult
            {
                Succeeded = false,
                AccessiblePath = deleted ? null : tempFilePath,
                DeletedZeroByteTempFile = deleted,
                ErrorMessage = deleted
                    ? "录制回调报告完成，但生成的临时文件为空（0 字节），已清理该空文件。"
                    : $"录制回调报告完成，但生成的临时文件为空（0 字节），且清理失败：{tempFilePath}"
            };
        }

        string? directory = Path.GetDirectoryName(tempFilePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return new FileOperationResult
            {
                Succeeded = false,
                AccessiblePath = tempFilePath,
                ErrorMessage = $"无法确定临时文件所在目录，已保留原临时文件：{tempFilePath}"
            };
        }

        string baseName = $"Record_{sessionStartedLocal:yyyyMMdd_HHmmss}";
        return MoveWithoutOverwrite(tempFilePath, directory, baseName, "提交最终录像文件");
    }

    /// <summary>
    /// 录制失败或终态未知且释放完成后：若临时文件非空，尽量无覆盖保留为 Record_yyyyMMdd_HHmmss_incomplete[_N].mp4；
    /// 若临时文件为零字节，则删除该属于本次会话的零字节临时文件。
    /// </summary>
    /// <param name="tempFilePath">当次会话的同目录临时文件路径。</param>
    /// <param name="sessionStartedLocal">会话开始本地时间。</param>
    /// <returns>保留或清理结果。</returns>
    public FileOperationResult PreserveIncompleteFileOrCleanupZeroByte(string tempFilePath, DateTime sessionStartedLocal)
    {
        if (string.IsNullOrWhiteSpace(tempFilePath) || !File.Exists(tempFilePath))
        {
            return new FileOperationResult
            {
                Succeeded = true,
                AccessiblePath = null
            };
        }

        long length;
        try
        {
            length = new FileInfo(tempFilePath).Length;
        }
        catch (Exception ex)
        {
            return new FileOperationResult
            {
                Succeeded = false,
                AccessiblePath = tempFilePath,
                ErrorMessage = $"检查失败产物大小出错，已保留原临时文件（{tempFilePath}）：{ex.Message}"
            };
        }

        if (length <= 0)
        {
            bool deleted = TryDeleteTempFile(tempFilePath);
            return new FileOperationResult
            {
                Succeeded = deleted,
                AccessiblePath = deleted ? null : tempFilePath,
                DeletedZeroByteTempFile = deleted,
                ErrorMessage = deleted ? null : $"零字节临时文件删除失败，仍位于：{tempFilePath}"
            };
        }

        string? directory = Path.GetDirectoryName(tempFilePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return new FileOperationResult
            {
                Succeeded = false,
                AccessiblePath = tempFilePath,
                ErrorMessage = $"无法确定临时文件所在目录，不完整产物保留在原位置：{tempFilePath}"
            };
        }

        string baseName = $"Record_{sessionStartedLocal:yyyyMMdd_HHmmss}_incomplete";
        return MoveWithoutOverwrite(tempFilePath, directory, baseName, "保留不完整录像文件");
    }

    /// <summary>
    /// 在同目录执行无覆盖移动；仅当确认目标文件名冲突时递增 _1、_2...，其他 I/O 异常立即停止并保留原临时文件。
    /// </summary>
    private FileOperationResult MoveWithoutOverwrite(
        string tempFilePath,
        string directory,
        string baseName,
        string actionDescription)
    {
        for (int suffix = 0; suffix <= _maxCommitSuffixAttempts; suffix++)
        {
            string candidateName = suffix == 0
                ? $"{baseName}.mp4"
                : $"{baseName}_{suffix}.mp4";
            string destinationPath = Path.Combine(directory, candidateName);

            try
            {
                // 同目录原子重命名，严格禁止覆盖任何已有文件。
                File.Move(tempFilePath, destinationPath);
                return new FileOperationResult
                {
                    Succeeded = true,
                    AccessiblePath = destinationPath,
                    UsedConflictSuffix = suffix > 0
                };
            }
            catch (IOException ex) when (IsFileAlreadyExistsException(ex))
            {
                // 仅在确认目标文件已存在时继续尝试下一个后缀编号。
                continue;
            }
            catch (Exception ex)
            {
                string? preservedPath = File.Exists(tempFilePath) ? tempFilePath : null;
                return new FileOperationResult
                {
                    Succeeded = false,
                    AccessiblePath = preservedPath,
                    ErrorMessage = $"{actionDescription}失败（{ex.Message}），{(preservedPath is not null ? $"临时文件已保留于：{preservedPath}" : "临时文件已不可访问")}。"
                };
            }
        }

        string? fallbackPath = File.Exists(tempFilePath) ? tempFilePath : null;
        return new FileOperationResult
        {
            Succeeded = false,
            AccessiblePath = fallbackPath,
            ErrorMessage = $"{actionDescription}失败：同名文件冲突超过 {_maxCommitSuffixAttempts} 次，临时文件保留于：{fallbackPath ?? tempFilePath}"
        };
    }

    /// <summary>
    /// 判断异常是否明确对应“目标文件已存在”冲突，排除目录不存在、源文件不存在、权限拒绝、文件被占用等非冲突 I/O 错误。
    /// </summary>
    internal static bool IsFileAlreadyExistsException(IOException ex)
    {
        if (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }

        int win32Code = ex.HResult & 0xFFFF;
        return win32Code == Win32ErrorFileExists || win32Code == Win32ErrorAlreadyExists;
    }

    private static bool TryDeleteTempFile(string tempFilePath)
    {
        try
        {
            File.Delete(tempFilePath);
            return !File.Exists(tempFilePath);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 在原生释放与流关闭结束后，根据终态是否有效统一执行无覆盖提交或失败/不完整产物保留。
    /// </summary>
    /// <param name="tempFilePath">本次会话的临时文件路径。</param>
    /// <param name="sessionStartedLocal">会话开始本地时间。</param>
    /// <param name="hasValidSuccessTerminal">是否已收到有效成功终态且无覆盖性异常。</param>
    /// <param name="streamDisposeError">关流阶段异常（非空时保守保留原临时文件）。</param>
    /// <param name="failureMessage">既有失败或异常原因。</param>
    /// <param name="logDiagnostic">诊断日志回调。</param>
    /// <returns>包含最终成功标记、状态、可访问路径与可读错误说明的元组。</returns>
    public async Task<(bool Succeeded, Models.RecordingState FinalState, string? OutputPath, string? ErrorMessage)> FinalizeAfterReleaseAsync(
        long sessionId,
        string? tempFilePath,
        DateTime sessionStartedLocal,
        bool hasValidSuccessTerminal,
        string? streamDisposeError,
        string? failureMessage,
        Action<string> logDiagnostic)
    {
        if (streamDisposeError is not null)
        {
            string? preserved = !string.IsNullOrWhiteSpace(tempFilePath) && File.Exists(tempFilePath) ? tempFilePath : null;
            return (false, Models.RecordingState.Error, preserved, $"{failureMessage}（已保守保留原临时文件）");
        }

        if (hasValidSuccessTerminal && tempFilePath is not null && !string.IsNullOrWhiteSpace(tempFilePath))
        {
            FileOperationResult commitResult = await Task.Run(() => CommitCompletedFile(tempFilePath, sessionStartedLocal));
            if (commitResult.Succeeded)
            {
                logDiagnostic(
                    $"[会话 #{sessionId}] 文件无覆盖提交成功：{commitResult.AccessiblePath}" +
                    (commitResult.UsedConflictSuffix ? "（目标同名冲突，已自动递增后缀）" : string.Empty));
                return (true, Models.RecordingState.Idle, commitResult.AccessiblePath, null);
            }

            string err = commitResult.ErrorMessage ?? "提交最终录像文件失败。";
            logDiagnostic($"[会话 #{sessionId}] 文件提交失败：{err}");
            return (false, Models.RecordingState.Error, commitResult.AccessiblePath, err);
        }

        string baseReason = failureMessage is null || string.IsNullOrWhiteSpace(failureMessage)
            ? "录制未正常完成。"
            : failureMessage;
        if (tempFilePath is null || string.IsNullOrWhiteSpace(tempFilePath))
        {
            return (false, Models.RecordingState.Error, null, baseReason);
        }

        FileOperationResult preserveResult = await Task.Run(
            () => PreserveIncompleteFileOrCleanupZeroByte(tempFilePath, sessionStartedLocal));

        if (preserveResult.DeletedZeroByteTempFile)
        {
            logDiagnostic($"[会话 #{sessionId}] 失败收尾：已删除零字节临时文件。");
            return (false, Models.RecordingState.Error, null, $"{baseReason}（已清理零字节临时文件）");
        }

        if (!string.IsNullOrWhiteSpace(preserveResult.AccessiblePath))
        {
            string msg = preserveResult.Succeeded
                ? $"{baseReason}（不完整录像已保留至：{preserveResult.AccessiblePath}）"
                : $"{baseReason}；{preserveResult.ErrorMessage}";
            logDiagnostic($"[会话 #{sessionId}] 失败收尾：保留可访问产物 {preserveResult.AccessiblePath}");
            return (false, Models.RecordingState.Error, preserveResult.AccessiblePath, msg);
        }

        string finalErr = preserveResult.ErrorMessage is null || string.IsNullOrWhiteSpace(preserveResult.ErrorMessage)
            ? baseReason
            : $"{baseReason}；{preserveResult.ErrorMessage}";
        return (false, Models.RecordingState.Error, null, finalErr);
    }
}
