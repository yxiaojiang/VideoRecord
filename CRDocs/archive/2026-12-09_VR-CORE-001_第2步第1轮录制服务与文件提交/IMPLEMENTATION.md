# 实施与自测记录归档 — VR-CORE-001 第 2 步第 1 轮

## 第 1 轮（VR-CORE-001 第 2 步：录制服务与文件提交）— 2026-12-09

### 1. 本轮实际改动清单

| 文件 | 变更 | 职责说明 |
| --- | --- | --- |
| `src/VideoRecord.App/Models/RecordingState.cs` | 新增 | 定义有限状态机 `RecordingState`（`Idle`/`Starting`/`Recording`/`Stopping`/`CleaningUp`/`Error`）及不可变快照/结果模型 `RecordingSessionSnapshot`、`RecordingStartResult`、`RecordingStopResult`。 |
| `src/VideoRecord.App/Services/IRecorderBackend.cs` | 新增 | 定义极简底层抽象 `IRecorderBackendFactory`、`IRecorderInstance`、`BackendRecorderStatus` 与 `ResolvedCaptureDevices`，将真实 `ScreenRecorderLib 7.0.1` 与受控桩测试边界分离。 |
| `src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs` | 新增 | 真实 `ScreenRecorderLib 7.0.1` 后端实现：每次启动重新解析 `DisplayRecordingSource.MainMonitor` 与 `LoopbackAudioSource.Default`；基于实测改用流重载 `Recorder.Record(Stream)` 写入 `FileMode.CreateNew` 独占流，并在 `Dispose()` 中防重入单次退订与释放。 |
| `src/VideoRecord.App/Services/RecordingFileCommitter.cs` | 新增 | 负责默认目录解析（`MyVideos\VideoRecord`）、同目录 `FileMode.CreateNew` 独占流占位（`.Record_yyyyMMdd_HHmmss_<pid>_<随机串>.tmp.mp4`）、释放后无覆盖提交（`File.Move(..., overwrite: false)` 至 `Record_yyyyMMdd_HHmmss[_N].mp4`）、失败/终态未知时保留非空 `Record_yyyyMMdd_HHmmss_incomplete[_N].mp4` 或删除零字节临时文件；严格仅在 Win32 `ERROR_FILE_EXISTS(80)`/`ERROR_ALREADY_EXISTS(183)` 时递增后缀，非冲突 I/O 失败立即终止并保留原临时文件。 |
| `src/VideoRecord.App/Services/IScreenRecordingService.cs` | 新增 | 定义服务契约 `IScreenRecordingService` 与运行参数 `ScreenRecordingServiceOptions`（默认 10 秒启动超时、15 秒停录提示阈值、30 秒终态等待上限、可选 `EventDispatcher` 与时钟注入）。 |
| `src/VideoRecord.App/Services/RecordingSession.cs` | 新增 | 按 SRP 拆分的单次会话状态与资源归属容器，持有会话 ID、配置快照、临时路径、独占流、`Recorder`、事件委托与收尾任务。 |
| `src/VideoRecord.App/Services/ScreenRecordingService.cs` | 新增 | 核心录制服务：单同步边界内状态转换与所有权认领（锁内零 I/O、零库调用、零事件触发）；幂等 `StopAsync()`（含 `Starting` 期挂起停录与录制中突发失败自动收尾共享同一任务）；15 秒延迟提示与终态超时主动释放；严格先后台单次 `Dispose()` 再关闭独占流与提交/保留文件；已关闭或进入主动释放会话的迟到回调一律过滤并记诊断日志；`CleaningUp` 期间拒绝重入，彻底收口后允许重试。 |
| `src/VideoRecord.App/MainWindow.xaml.cs` | 修改 | 移除主窗口内联 `Recorder` 管理，统一委托给 `IScreenRecordingService`（WPF `Dispatcher.BeginInvoke` 异步派发状态与日志）；手动启停、关窗拦截与 `--probe` 探针均走同一服务闭环，行数由 829 行精简至 595 行。 |
| `tests/VideoRecord.Tests/*` 与 `VideoRecord.sln` | 新增/修改 | 新增零外部依赖 x64 测试工程 `VideoRecord.Tests`（仅保留 `Debug|x64`、`Release|x64`），覆盖 15 项受控桩/真实文件系统测试及 1 项真实 `ScreenRecorderLib 7.0.1` 连续启停集成回归。 |

### 2. 关键实测发现：为何选用流重载 `Recorder.Record(Stream)`

- **实测对照**：本机验证 `ScreenRecorderLib 7.0.1` 对同目录 `FileMode.CreateNew` 占位文件的写入行为时，实测结果如下：
  - 路径重载 `Recorder.Record(tempPath)` 传入已由 `FileMode.CreateNew` 预先创建的 0 字节文件 → 底层返回 `OnRecordingFailed: 未指定的错误`（`E_FAIL`，原生日志 `RecordingManager.cpp:373 Exception in RecordTask`，文件保持 0 字节）。
  - 流重载 `Recorder.Record(FileStream)` 直接传入 `new FileStream(candidatePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None)` → 正常进入 `Recording` 并完整写入 MP4 数据。
- **处理方式**（符合 `docs/Design.md` §输出与文件所有权第 2 条）：采用 `FileMode.CreateNew` 独占流 + `Recorder.Record(Stream)`；在 `CleaningUp` 阶段严格先完成后台 `recorder.Dispose()`，确认原生释放返回后再 `Flush()` + `Dispose()` 独占流，随后执行同目录 `File.Move(tempPath, finalPath, overwrite: false)`。若 `recorder.Dispose()` 抛异常，则不删除临时文件并保守保留路径供诊断。

### 3. 自动化验证结果（明确区分受控桩测试与真实录制）

执行命令：
```powershell
dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real
```
汇总：**16 / 16 全部通过，0 失败**。

#### 3.1 受控桩测试（纯逻辑 + 真实本地文件系统，不替代实机硬件验收）

| 用例 | 验证范围与断言结果 |
| --- | --- |
| `T01_NormalStartStopAndCommit` | 完整状态机 `Starting → Recording → Stopping → CleaningUp → Idle`，单次 `Dispose`，`CreateNew` 占位并无覆盖提交为 `Record_20261209_100000.mp4`，原 `.tmp.mp4` 清除。 |
| `T02_PreStartFailure_NoDisplayOrNoAudio_NoTempFileCreated` | 模拟无默认播放端点启动失败 → `Error`，输出目录 0 文件创建；修复后可直接重试启动会话 #2 成功。 |
| `T03_StartFailure_RecordThrowsAndFailedEvent_CleanupAndRetry` | `Record()` 抛异常时单次 `Dispose` 并删除 0 字节占位；启动期 `OnRecordingFailed` 且有非空数据时单次 `Dispose` 并保留 `_incomplete.mp4`；随后重试成功。 |
| `T04_IdempotentConcurrentStop_SharesSingleTaskAndSingleDispose` | 5 路并发 `StopAsync()` 共享同一 `Task` 实例，底层 `Stop()`=1、`Dispose()`=1、单次提交成功。 |
| `T05_StopDuringStarting_StopsImmediatelyAfterStartConfirmed` | `Starting` 阶段调用 `StopAsync()` 后，底层确认 `Recording` 即自动衔接停录并完成释放与提交。 |
| `T06_RecordingMidwayFailure_PreservesIncompleteAndAllowsRetry` | 录制中底层突发 `OnRecordingFailed` 自动后台释放、保留 `_incomplete.mp4`、后续 `StopAsync()` 复用结果，清理完毕后允许重试。 |
| `T07_StopCallThrowsException_EntersActiveReleaseWithoutHanging` | `Stop()` 抛异常不傻等终态超时（< 2 s 返回），直接进入主动释放、单次 `Dispose`、标记结果未知并保留非空 `_incomplete.mp4`。 |
| `T08_TerminalTimeout_TriggersHintAndActiveRelease` | 短阈值（80 ms 提示 / 240 ms 上限）仅发 `Idle` 不发终态 → 触发 `IsStopWaitDelayed=true` 提示，超时后主动释放并保留 `_incomplete.mp4`。 |
| `T09_LateCallbacksFromOldSession_DoNotCorruptNewSession` | 会话 #1 超时收口并启动会话 #2 后，对会话 #1 补发迟到的 `Idle`/`OnRecordingComplete`/`OnRecordingFailed` → 会话 #2 保持 `Recording`，旧文件未被改动，诊断日志记录忽略迟到回调。 |
| `T10_ReentrancyBlockedDuringCleaningUp_AllowedAfterDisposeCompletes` | 阻塞会话 #1 后台 `Dispose()` 停在 `CleaningUp` → `StartAsync()` 立即被拒绝（`RejectedByReentrancy=true` 且不建临时文件）；放行收口后允许启动会话 #2。 |
| `T11_ReserveTempFile_RetriesOnlyOnNameCollision` | 预设临时名冲突 → `CreateNew` 仅因冲突重试命中新名，不覆盖已有冲突文件。 |
| `T12_CommitCompletedFile_ExistingTarget_IncrementsSuffixWithoutOverwrite` | 已存在原名与 `_1` → 无覆盖提交为 `_2`，原有两文件内容字节 100% 不变。 |
| `T13_ConcurrentTwoInstancesSameTimestamp_NoOverwriteBothPreserved` | 双独立服务实例同秒并发启动与提交 → 分别落盘原名与 `_1`，内容互不覆盖。 |
| `T14_NonConflictIoFailure_PreservesTempAndDoesNotIncrement` | 目录被同名文件占用拒绝占位；外部独占锁触发非冲突 `ERROR_SHARING_VIOLATION` 及目录/文件消失时均立即终止提交、不递增后缀，且外部锁场景原临时文件完好保留。 |
| `T15_IncompleteCollisionZeroByteAndLegacyTempUntouched` | `_incomplete` 目标冲突递增为 `_incomplete_1`；0 字节失败临时文件删除；历史遗留 `.Record_..._legacy01.tmp.mp4` 不被认领或误删。 |

#### 3.2 真实 `ScreenRecorderLib 7.0.1` 集成与回归证据

- **真实 WPF 进程主屏 + 系统回环实录（最新构建 `VideoRecord_RunCopy` 复测）**：
  - 命令：`VideoRecord_RunCopy\VideoRecord.App.exe --probe --output samples\step2\runcopy_probe\placeholder.mp4 --log samples\step2\runcopy_probe\runcopy_probe.log --static-sec 2 --motion-sec 4 --tone true`（退出码 `0`）
  - 产物：`samples/step2/runcopy_probe/Record_20261209_094559.mp4`（`2,536,647 bytes`、`6.016 s`）
  - 校验（工程内 `ffprobe`/`ffmpeg 9.1-essentials_build-www.gyan.dev`）：视频 `H.264 1920x1080 30/1 FPS`（`3.292 Mbps`）、音频 `AAC`（`74.4 kbps`）、`ffmpeg -v error -xerror -i <mp4> -map 0:v:0 -map 0:a:0 -f null NUL` 退出码 `0`。
  - 同流程构建目录实录：`samples/step2/real_probe/Record_20261209_094132.mp4`（`2,735,267 bytes`、`6.016 s`、`1920x1080 30/1 FPS`、严格解码退出码 `0`、`-ss 3.0` 定位抽帧退出码 `0`、重命名与恢复验证通过；日志 `samples/step2/real_probe/probe_real_service.log` 记录 `Stop到终态=93 ms`、`Dispose=253 ms (Count=1)`）。
- **真实连续两次启停 + 同秒同名冲突递增（`T16`）**：
  - 产物：`samples/step2/automated_tests/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/Record_20261209_105500.mp4`（`497,622 bytes`，`1.500 s`）与 `Record_20261209_105500_1.mp4`（`495,520 bytes`，`1.500 s`），两份均为 H.264 `30/1 FPS` + AAC，严格解码退出码均为 `0`，无残留 `.tmp.mp4`。
  - 边界说明：`T16` 运行于无 WPF 窗口的控制台测试进程，受系统 125% DPI 虚拟化影响分辨率为 `1536x864`；物理像素分辨率以真实 WPF 进程 `VideoRecord.App.exe` 产物（`1920x1080`）为准。
- **第 1 步成功录制回归证据保留**：
  - `samples/step1-r2/` 下第 1 步全部 9 份已审核样本（含 `r2_02_frag_cfr_hw_vbr8m.mp4`、`r2_07_runcopy_default.mp4` 及 `manual-close/ManualRecord_20261209_092813.mp4` 与日志）完好保留未改动。

### 4. 构建、副本哈希、精确行数与空白检查

- **两项 x64 构建（0 警告 0 错误）**：
  - `dotnet build VideoRecord.sln -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **当前构建与 `VideoRecord_RunCopy/` 哈希一致（SHA-256）**：
  - `VideoRecord.App.dll`：`0FA821F7AF694991007D951C3EA42F9132FAA15F1199374CB485831F558B5345`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **18 个手写工程文件精确行数（全部 < 1000 行预警线，逐文件空白检查 0 问题，`git diff --check` 退出码 `0`）**：
  - `VideoRecord.sln`：36、`src/VideoRecord.App/VideoRecord.App.csproj`：20、`App.xaml`：7、`App.xaml.cs`：100、`AssemblyInfo.cs`：7、`MainWindow.xaml`：90、`MainWindow.xaml.cs`：595、`Models/RecordingConfig.cs`：78、`Models/RecordingState.cs`：198、`Services/IRecorderBackend.cs`：105、`Services/ScreenRecorderLibBackend.cs`：170、`Services/RecordingFileCommitter.cs`：395、`Services/IScreenRecordingService.cs`：85、`Services/RecordingSession.cs`：111、`Services/ScreenRecordingService.cs`：983、`tests/VideoRecord.Tests/VideoRecord.Tests.csproj`：20、`FakeRecorderBackend.cs`：116、`Program.cs`：843。

### 5. 未验证边界与后续步骤

- 完整 WPF 界面（目录选择/打开目录、录制计时器、15 秒提示文案、释放中再次关窗继续等待或确认强制退出）属于第 3 步范围，暂未实施。
- 无系统播放端点真实硬件实测（`DEF-001`，本轮仅以受控桩 `T02` 验证服务逻辑）、独立麦克风/静音/设备切换/音画同步（`DEF-002`）与 Windows 11 x64 实机验收（`DEF-003`）仍维持在 [`../../DEFERRED.md`](../../DEFERRED.md)。
