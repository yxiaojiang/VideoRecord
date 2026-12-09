# 实施与自测记录（IMPLEMENTATION）

> 本文件仅保留当前任务（`VR-CORE-001` 第 3 步：WPF 界面与关窗）最近 3 轮执行记录、验证证据和未验证边界。超过 3 轮前须先归档最旧轮次至 [`archive/INDEX.md`](../INDEX.md)。
> 上一阶段历史归档：[`VR-CORE-001` 第 2 步第 3~5 轮（终审 `APPROVED`）](../2026-12-09_VR-CORE-001_第2步第3至5轮复审与终审/INDEX.md) · [第 2 步第 2 轮](../2026-12-09_VR-CORE-001_第2步第2轮复审与整改/INDEX.md) · [第 2 步第 1 轮](../2026-12-09_VR-CORE-001_第2步第1轮录制服务与文件提交/INDEX.md) · [第 1 步（终审 `APPROVED`）](../2026-12-09_VR-CORE-001_第1步最小实录与x64基线/INDEX.md)。

## 第 3 轮（VR-CORE-001 第 3 步复审整改：关闭 S3-02、S3-04、S3-06）— 2026-12-09

### 1. 本轮问题逐项整改对照

| 问题 ID | 级别 | 整改内容与闭环证据 |
| --- | --- | --- |
| `VR-CORE-001-S3-02` | P1 | ① 修改 `MainViewModel`（`src/VideoRecord.App/ViewModels/MainViewModel.cs`）：引入 `_approvedCloseSessionId` 并在 `CanStart`/`CanStop` 中增加 `!_allowCloseAfterCleanup && !_forceExitRequested` 门禁，`CompleteDeferredWindowClose(long sessionId)` 与 `PromptForceExitIfAllowed()` 先设置 `_allowCloseAfterCleanup = true` 与 `_approvedCloseSessionId` 再清除 `IsClosingPending` 并刷新命令状态，确保从批准延迟关窗到实际 `Closed` 期间开始/停止/选目录按钮全程保持禁用且直接调用 `StartRecordingAsync()` 被拒；② 修改 `HandleWindowClosing()`，不再凭 `_allowCloseAfterCleanup` 跳过当前会话检查，执行延迟关闭时必须再次核对服务实时快照的会话编号、活动状态与 `HasUnreleasedResources`——若外部绕过界面启动了新会话，立即撤销旧放行标记并按新会话走拦截收尾。新增真实 WPF 回归 `T40_S3_02_RealWpfQueuedClose_BlocksNewStartAndReverifiesSessionBeforeClosing`（含真实 `MainWindow` + 生产 `WpfWindowInteractionHost` 排队点击/调用开始，以及外部绕过界面开启新会话的纵深核验）通过；同步复跑审核方复现工程 `samples/step3/codex_r2_review_cases/ReviewCases.csproj`，结果收敛为 `QUEUED_CLOSE previous=1 atClose=1 state=Idle startButtonEnabled=False closed=True vmDisposed=True firstDisposes=1`。 |
| `VR-CORE-001-S3-04` | P2 | 修改 `MainViewModel.StartRecordingAsync` 与 `ExecuteSharedStopAsync`：当返回结果与当前服务实时快照属于同一会话（`SessionId > 0 && latestSnapshot.SessionId == result.SessionId`）时，严格尊重已由 `ApplySnapshot` 同步的最新权威快照，不再用迟到的旧 `startResult.AccessibleFilePath` / `stopResult.OutputFilePath` 或旧 `ErrorMessage` 覆盖释放重试后已清空的路径与最新错误；同时忽略 `RejectedByReentrancy` 的启动失败对当前会话路径/错误的改写。新增回归 `T41_S3_04_LateSameSessionStartAndStopResults_AfterRetryRelease_KeepClearedPathAndCurrentError`（覆盖同会话迟到启动结果与迟到停录结果晚于释放重试两条路径）通过；审核方复现工程输出收敛为 `LATE_START_SAME_SESSION session=1 sameSession=True retainedFileExists=False snapshotPath=<null> resurrectedPath=False locateEnabled=False`。 |
| `VR-CORE-001-S3-06` | P2 | 在 `MainViewModel` 新增 `CanApplyShellFeedback(long initiatedSessionId, bool allowDuringRecording)` 并在 `OpenOutputDirectoryAsync` 与 `OpenAccessibleFileAsync` 发起前捕获 `initiatedSessionId`、返回后核对当前会话编号、路径目标与阶段（若已切换会话、路径变更、处于关窗挂起/已批准关窗/超 15 秒停录等待/启动/停录/清理释放阶段，则仅记录日志而不覆盖 `DetailNotice` 或 `ErrorMessage`），同时完整保留无竞争时的正常定位、目录回退与可读错误。新增真实 WPF Dispatcher 回归 `T42_S3_06_LateFileLocationFallback_DoesNotOverwriteActiveClosing15sNotice` 通过；审核方复现工程输出收敛为 `LATE_FILE_NOTICE state=Stopping pending=True over15s=True before=... after=...`（前后关窗 15 秒提示完全一致）。 |

### 2. 测试结构与行数门禁

- 第 3 轮专项回归独立归集至 `tests/VideoRecord.Tests/Step3ReviewRegressionTests.cs`（494 行）并接入 `tests/VideoRecord.Tests/Program.cs`；同时精简 `MainViewModel.cs` 局部单行守卫排版，使全工程 23 个手写文件均低于 1000 行预警线（最长 `MainViewModel.cs` 996 行、`ScreenRecordingService.cs` 966 行）。

### 3. 验证命令、独立证据路径与实测结果

- **两项 x64 Release 干净构建（0 警告 0 错误）**：
  - `dotnet build 'd:\TEmp\VideoRecord\VideoRecord.sln' -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **当前最终构建与 `VideoRecord_RunCopy/` 哈希一致（SHA-256）**：
  - `VideoRecord.App.dll`：`089A477CA014B1D211D3B4FA1C37F63B440A313BB65AE41441F4BE8EFB8F3157`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **自动化回归（保留 `T01`~`T39`，新增 `S3-02`/`S3-04`/`S3-06` 专项 `T40`~`T42`）**：
  - 默认模式（41/41 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build`
    - 独立输出目录：`samples/step2/test-runs/run_20261209_164849_7a87ceeb_default`
  - 含真实集成模式（42/42 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real --out-dir samples/step3/r3_real_evidence`
    - 独立输出目录：`samples/step3/r3_real_evidence/run_20261209_164923_0c018550_real`
    - T16 真实连续两次启停撞名产物（位于 `samples/step3/r3_real_evidence/run_20261209_164923_0c018550_real/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/`）：`Record_20261209_105500.mp4`（`362,217 bytes`）与 `Record_20261209_105500_1.mp4`（`362,217 bytes`），均为 `1.500 s`、`1920x1080` H.264 `30/1 FPS` + AAC，`ffmpeg -v error -xerror -map 0:v:0 -map 0:a:0 -f null -` 严格解码退出码均为 `0`。
  - 复跑第 2 轮独立复审复现工程：`dotnet run --project samples/step3/codex_r2_review_cases/ReviewCases.csproj -c Release`（退出码 `0`，三项复现全部收敛通过）。
- **真实 WPF 独立运行副本交互窗口正常退出验证（本机 Windows 10 22H2 x64）**：
  - 启动 `VideoRecord_RunCopy/VideoRecord.App.exe --manual-output-dir samples/step3/r3_manual_exit --manual-log samples/step3/r3_manual_exit/manual_exit.log`（`PID=8060`，`MainWindowHandle=527812`，启动前 `VideoRecord.App` 进程数 `0`），窗口就绪后发送 `CloseMainWindow()=True`，进程以退出码 `0` 正常退出，退出后残留 `VideoRecord.App` 进程数 `0`。
- **23 个手写工程文件精确编辑器行数（全部 < 1000 行预警线，`WS_ISSUES=0`，`git diff --check` 与 `git diff --cached --check` 退出码均为 `0`）**：
  - `VideoRecord.sln`：36、`src/VideoRecord.App/VideoRecord.App.csproj`：21、`App.xaml`：7、`App.xaml.cs`：100、`AssemblyInfo.cs`：7、`MainWindow.xaml`：292、`MainWindow.xaml.cs`：540、`Models/RecordingConfig.cs`：78、`Models/RecordingState.cs`：209、`Services/IRecorderBackend.cs`：110、`Services/ScreenRecorderLibBackend.cs`：219、`Services/RecordingFileCommitter.cs`：471、`Services/IScreenRecordingService.cs`：85、`Services/RecordingSession.cs`：509、`Services/ScreenRecordingService.cs`：966、`ViewModels/WindowInteractionHost.cs`：244、`ViewModels/MainViewModel.cs`：996、`tests/VideoRecord.Tests/VideoRecord.Tests.csproj`：20、`FakeRecorderBackend.cs`：119、`Step2RegressionTests.cs`：928、`Step3UiAndCloseTests.cs`：929、`Step3ReviewRegressionTests.cs`：494、`Program.cs`：896。

### 4. 本轮未验证边界

- **受控测试边界**：`T40`~`T42` 均在真实 `MainWindow`/`Dispatcher`/`ScreenRecordingService` 上使用受控后端、延迟服务包装器或慢 I/O 闸门固定复现并验证，未在真实断连 SMB 网络卷、真实硬件/驱动原生 `Recorder.Dispose()` 故障或人工点选原生 `MessageBox` 强杀进程下实机触发。
- **未重跑项**：本轮仅改动 `MainViewModel.cs` 与测试工程，未改动录制引擎与探针管线；已执行 `T16` 双撞名真实录屏与 `VideoRecord_RunCopy` 交互窗口正常退出，未重新录制独立 `--probe` 样本。
- **后续阶段与延期项**：真实原生 C++/CLI `Recorder.Dispose()` 故障、无默认播放端点实机（`DEF-001`）、独立麦克风/静音/设备切换/15 秒与 5 分钟音画同步（`DEF-002`）及 Windows 11 x64 实机兼容性验收（`DEF-003`）继续保留在 [`DEFERRED.md`](../../DEFERRED.md)。

---

## 第 2 轮（VR-CORE-001 第 3 步复审整改：关闭 S3-01 至 S3-05）— 2026-12-09

### 1. 本轮问题逐项整改对照

| 问题 ID | 级别 | 整改内容与闭环证据 |
| --- | --- | --- |
| `VR-CORE-001-S3-01` | P1 | ① 修改 `MainViewModel.PromptForceExitIfAllowed`（`src/VideoRecord.App/ViewModels/MainViewModel.cs`）：当确认框期间后台收尾已完成且用户选择“继续等待”时，不再在外层 `Closing` 回调栈内调用 `_host.RequestWindowClose()`，而是清除挂起标记并直接返回 `true` 放行本次外层 `Closing` 事件；② 修改 `WpfWindowInteractionHost.RequestWindowClose`（拆入 `src/VideoRecord.App/ViewModels/WindowInteractionHost.cs`），统一通过 `Dispatcher.BeginInvoke` 异步派发 `Window.Close()`，彻底杜绝同步重入 `Window.VerifyNotClosing()`。更新 `T33` 子场景 B，并新增真实 WPF 窗口 + 真实 `WpfWindowInteractionHost` + 嵌套 `DispatcherFrame` 模态消息循环回归 `T35_S3_01_RealWpfClosingModalDialog_CleanupCompletesDuringWait_SingleClosedNoReentrancy`（断言零异常、仅触发 1 次 `Closed`、退出后完全释放且底层释放 1 次）通过。 |
| `VR-CORE-001-S3-02` | P1 | 在 `MainViewModel` 中为共享停录任务与待关闭请求引入按会话归属隔离（`_inFlightStopSessionId` 与 `_closingPendingSessionId`）：① `ExecuteSharedStopAsync` 仅当 `targetSessionId > 0 && _inFlightStopSessionId == targetSessionId` 时复用正在运行的停录任务，绝不让新会话复用旧会话尚未返回延续的任务；② `ExecuteSharedStopAsync` 与 `StartRecordingAsync` 返回后均与服务实时快照 `SessionId` 核对，发现属于旧会话的迟到结果直接忽略，不覆盖新会话路径/错误且不放行新会话关窗；③ 放行挂起关窗前再次校验当前服务已收敛至非活动态且无未释放资源。新增精确交错回归 `T36_S3_02_CrossSessionStopTaskAndLateResult_DoesNotBypassNewSessionClose`（使用真实 `ScreenRecordingService` + 延迟旧会话返回包装器，断言新会话 B 收到自己的原生 `Stop()`、旧会话 A 迟到结果不放行 B 关窗、B 自身单次释放收口后才自动关窗）通过。 |
| `VR-CORE-001-S3-03` | P2 | ① 修改 `ScreenRecordingService.UpdateSessionSnapshot`（`src/VideoRecord.App/Services/ScreenRecordingService.cs`），进入 `CleaningUp` 等活动阶段时显式将快照 `HasUnreleasedResources` 置为 `false`（仅当后台释放再次失败落入 `Error` 终态时由释放失败分支重新置为 `true`）；② 修改 `MainViewModel.CanStop`、`StopButtonText` 与 `HandleWindowClosing()`，重试释放进入 `CleaningUp` 后禁用“重试释放”按钮，并优先走活动/清理阶段分支（首次关窗挂起自动关闭、重复关窗弹窗展示实际“清理释放中”阶段，释放完成自动关窗；若再次失败则取消自动关窗并继续保护会话和临时文件）。新增回归 `T37_S3_03_RetryRelease_ClosePendingDuplicatePromptAndReFailureProtection` 通过。 |
| `VR-CORE-001-S3-04` | P2 | 修改 `MainViewModel.ApplySnapshot` 与 `ExecuteSharedStopAsync`：在 `Starting`/`Idle`/`Error` 边界态严格按快照的 `AccessibleFilePath` 同步（空值立即置 `null`），不再保留上一次的旧路径。新增回归 `T38_S3_04_ZeroByteTempDeletedAfterRetry_ClearsAccessibleFilePathAndKeepsError`（覆盖首次释放失败带临时路径 → 重试释放成功删除 0 字节临时文件 → 快照与结果路径均为空 → 界面清空路径、显示“暂无输出文件”、禁用“定位文件”同时保留可读错误）通过。 |
| `VR-CORE-001-S3-05` | P2 | ① 将 `MainViewModel.OpenOutputDirectory`、`OpenAccessibleFile`、`SelectOutputDirectory` 改造为异步 `OpenOutputDirectoryAsync`、`OpenAccessibleFileAsync`、`SelectOutputDirectoryAsync`，将 `Directory.Exists`/`Directory.CreateDirectory`/`File.Exists` 与 `explorer.exe` 启动全部移至后台 `Task.Run` 执行（目录选择预探测增加 200 ms 超时保护）；② 移除 `WpfWindowInteractionHost.PickFolder` 在 UI 线程上的同步 `Directory.Exists` 调用；③ `MainWindow.xaml.cs` 对应按钮点击处理改为异步调用。新增真实 WPF Dispatcher 回归 `T39_S3_05_SlowFilesystemOpenDirectoryAndFile_DoesNotBlockDispatcherStopOrClose`（慢目录打开在后台阻塞期间，Dispatcher 上的停录与关窗立即完成不卡顿）通过。 |

### 2. 架构精简（遵守 1000 行预警门禁）

- 将 `IUiTimer`、`IWindowInteractionHost` 及 WPF 平台实现 `WpfUiTimer`、`WpfWindowInteractionHost` 按单一职责抽离至 `src/VideoRecord.App/ViewModels/WindowInteractionHost.cs`（244 行），使 `MainViewModel.cs` 保持 951 行、`MainWindow.xaml.cs` 降至 540 行，全工程 22 个手写文件均低于 1000 行预警线。

### 3. 验证命令、独立证据路径与实测结果

- **两项 x64 Release 干净构建（0 警告 0 错误）**：
  - `dotnet build 'd:\TEmp\VideoRecord\VideoRecord.sln' -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **当前最终构建与 `VideoRecord_RunCopy/` 哈希一致（SHA-256）**：
  - `VideoRecord.App.dll`：`F62866D5472D91E8C98F44D5A584E834B9CB9A0D0836F163E188922A8A50AC05`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **自动化回归（保留 `T01`~`T34`，新增 `S3-01`~`S3-05` 专项 `T35`~`T39`）**：
  - 最终默认模式（38/38 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build`
    - 独立输出目录：`samples/step2/test-runs/run_20261209_163444_29dedc1b_default`
  - 含真实集成模式（39/39 通过，代码等价的纯排版收紧前运行，随后针对最终二进制复跑了 38/38 默认回归与独立窗口退出）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real --out-dir samples/step3/r2_real_evidence`
    - T16 真实连续两次启停撞名产物（位于 `samples/step3/r2_real_evidence/run_20261209_163224_3ebec2bb_real/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/`）：`Record_20261209_105500.mp4`（`628,873 bytes`）与 `Record_20261209_105500_1.mp4`（`625,854 bytes`），均为 `1.500 s`、`1920x1080` H.264 `30/1 FPS` + AAC，`ffmpeg -v error -xerror` 严格解码退出码均为 `0`。
- **真实 WPF 独立运行副本实录探针 & 正常退出无残留进程验证（本机 Windows 10 22H2 x64）**：
  - 探针产物目录：`samples/step3/r2_runcopy_probe/`
  - 产物：`Record_20261209_163255.mp4`（`2,496,493 bytes`、`6.016 s`，`1920x1080` H.264 `30/1 FPS` `3.239 Mbps` + AAC `74.0 kbps`，`ffmpeg -v error -xerror` 严格解码退出码 `0`），日志记录 `StopToTerminal=122 ms`、`后台 Dispose() 已确认完成（累计释放次数=1），耗时 256 ms`，退出码 `0`、残留 `VideoRecord.App` 进程数 `0`。
  - 最终二进制交互窗口正常退出验证：启动 `VideoRecord_RunCopy/VideoRecord.App.exe --manual-output-dir samples/step3/r2_manual_exit_final --manual-log samples/step3/r2_manual_exit_final/manual_exit.log`（`PID=24000`，`MainWindowHandle=854886`），等待窗口就绪后发送 `CloseMainWindow()=True`，进程以退出码 `0` 正常结束，残留 `VideoRecord.App` 进程数 `0`。
- **22 个手写工程文件精确行数（全部 < 1000 行预警线，`WS_ISSUES=0`，`git diff --check` 与 `git diff --cached --check` 退出码均为 `0`）**：
  - `VideoRecord.sln`：36、`src/VideoRecord.App/VideoRecord.App.csproj`：21、`App.xaml`：7、`App.xaml.cs`：100、`AssemblyInfo.cs`：7、`MainWindow.xaml`：292、`MainWindow.xaml.cs`：540、`Models/RecordingConfig.cs`：78、`Models/RecordingState.cs`：209、`Services/IRecorderBackend.cs`：110、`Services/ScreenRecorderLibBackend.cs`：219、`Services/RecordingFileCommitter.cs`：471、`Services/IScreenRecordingService.cs`：85、`Services/RecordingSession.cs`：509、`Services/ScreenRecordingService.cs`：966、`ViewModels/WindowInteractionHost.cs`：244、`ViewModels/MainViewModel.cs`：951、`tests/VideoRecord.Tests/VideoRecord.Tests.csproj`：20、`FakeRecorderBackend.cs`：119、`Step2RegressionTests.cs`：928、`Step3UiAndCloseTests.cs`：929、`Program.cs`：891。

### 4. 本轮未验证边界

- **受控测试边界**：`T35` 使用真实 `MainWindow` 与 `WpfWindowInteractionHost` 验证了 `Closing` 嵌套消息循环完成收尾后无重入异常且仅一次 `Closed`，其中模态框本身以受控 `DispatcherFrame` 替代人工点选原生 `MessageBox`；`T36`~`T39` 分别在真实 `ScreenRecordingService` / WPF `Dispatcher` 上使用受控后端或慢 I/O 门验证，未在真实断连 SMB 网络卷或真实硬件故障下人工点选原生弹窗强杀进程。
- **后续阶段与延期项**：真实原生 C++/CLI `Recorder.Dispose()` 故障、无默认播放端点实机（`DEF-001`）、独立麦克风/静音/设备切换/15 秒与 5 分钟音画同步（`DEF-002`）及 Windows 11 x64 实机兼容性验收（`DEF-003`）继续保留在 [`DEFERRED.md`](../../DEFERRED.md)。

---

## 第 1 轮（VR-CORE-001 第 3 步：WPF 界面与关窗）— 2026-12-09

### 1. 阶段切换前置归档

- 在进入第 3 步前，已将第 2 步活动区剩余的第 3 至第 5 轮完整归档至 [`archive/2026-12-09_VR-CORE-001_第2步第3至5轮复审与终审/INDEX.md`](../2026-12-09_VR-CORE-001_第2步第3至5轮复审与终审/INDEX.md)（包含 `INDEX.md`、`STATUS.md`、`REVIEW.md`、`IMPLEMENTATION.md`，仅重定位相对链接、未改写原文与结论），并同步更新 [`archive/INDEX.md`](../INDEX.md)。

### 2. 本轮实现改动清单

| 文件 | 改动说明 |
| --- | --- |
| `src/VideoRecord.App/Models/RecordingState.cs` | 在不可变状态快照 `RecordingSessionSnapshot` 新增 `HasUnreleasedResources` 布尔字段（默认 `false`），向界面层显式暴露“旧会话原生释放异常、资源仍未确认释放”的状态。 |
| `src/VideoRecord.App/Services/ScreenRecordingService.cs` | 当后台原生释放失败并保留会话归属权时，在 `unreleasedSnapshot` 中写入 `HasUnreleasedResources = true`，确保界面层在 `Error` 态也能准确区分“可重试”与“必须禁止新录/关窗确认”。 |
| `src/VideoRecord.App/ViewModels/MainViewModel.cs` | 新增主视图模型与关窗协调器（含 `IUiTimer` 与 `IWindowInteractionHost` 平台隔离抽象）：① 绑定开始、停止、录制时长（`HH:mm:ss`）、阶段徽章、可读状态说明、保存目录选择/打开、最近保存或失败保留的可用文件路径与资源管理器定位；② 空闲或已清理错误态允许开始与选目录，任一活动/清理状态或存在未释放资源时禁止开始与切目录；③ 按钮停录与窗口关闭通过 `ExecuteSharedStopAsync` 共享同一次 `StopAsync()` 收尾任务；④ `HandleWindowClosing()` 完整覆盖空闲/正常错误态直接关闭、启动中/录制中/停录中/清理中首次关窗拦截并记为待关闭、重复关窗按实时阶段（启动迟迟无结果 / 停录等待超 15 秒 / 终态已到但后台释放延迟 / 未确认释放资源）弹出“继续等待 / 确认强制退出”确认框、弹窗期间收尾完成选继续等待自动顺滑关闭、确认强退前先释放计时器与订阅再强制退出；⑤ `Dispose()` 停止并释放计时器、退订服务 `StateChanged` 与 `DiagnosticLogged`。 |
| `src/VideoRecord.App/MainWindow.xaml`、`MainWindow.xaml.cs` | 接入 `MainViewModel` 数据绑定，新增保存目录、选择目录（WPF 内置 `Microsoft.Win32.OpenFolderDialog`，零第三方依赖）、打开目录、可用文件路径与定位文件、实时计时牌、阶段徽章与 15 秒/错误高亮提示横幅；实现 `WpfUiTimer` 与 `WpfWindowInteractionHost`；正常交互模式隐藏探针画布以呈现简洁桌面录屏界面，同时完整保留 `--probe` 自动化实录探针与 `--manual-log`/`--manual-output-dir` 兼容；`Closing` 委托给 `ViewModel.HandleWindowClosing()`，`Closed` 释放计时器、测试音频与 `ViewModel`。 |
| `tests/VideoRecord.Tests/Step3UiAndCloseTests.cs`、`Program.cs` | 新增 6 组第 3 步专项自动化回归用例（`T29`~`T34`），覆盖开始与停录、目录选择、计时与保存路径、错误原因与 `_incomplete` 可用路径展示、未释放资源阻断开始与关窗确认、按钮停录与关窗共享单次收尾、启动中关窗、启动迟迟无结果重复关窗（继续等待 vs 确认强退）、15 秒提示、终态已到但后台释放延迟（继续等待、弹窗期间收尾完成、确认强退），以及真实 WPF `MainWindow`（STA + Dispatcher）绑定与退出清理。 |

### 3. 验证命令、独立证据路径与实测结果

- **两项 x64 Release 干净构建（0 警告 0 错误）**：
  - `dotnet build 'd:\TEmp\VideoRecord\VideoRecord.sln' -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **当前构建与 `VideoRecord_RunCopy/` 哈希一致（SHA-256）**：
  - `VideoRecord.App.dll`：`797A6F4FCFCA521BD2FD3EABC5926CB561A8500A9A0F8567DB72906789A939DF`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **自动化回归（保留第 2 步 `T01`~`T28`，新增第 3 步 `T29`~`T34`）**：
  - 默认模式（33/33 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build`
    - 独立输出目录：`samples/step2/test-runs/run_20261209_111608_0a0945b1_default`
  - 含真实集成模式（34/34 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real --out-dir samples/step3/r1_real_evidence`
    - T16 真实连续两次启停撞名产物（位于 `samples/step3/r1_real_evidence/run_20261209_111611_35c543fb_real/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/`）：`Record_20261209_105500.mp4`（`601,262 bytes`）与 `Record_20261209_105500_1.mp4`（`600,982 bytes`），均为 `1.500 s`、`1920x1080` H.264 `30/1 FPS` + AAC，`ffmpeg -v error -xerror` 严格音视频解码退出码均为 `0`。
- **真实 WPF 独立运行副本实录探针 & 正常退出无残留进程验证（本机 Windows 10 22H2 x64）**：
  - 探针产物目录：`samples/step3/r1_runcopy_probe/`
  - 产物：`Record_20261209_111628.mp4`（`2,301,391 bytes`、`6.016 s`，`1920x1080` H.264 `30/1 FPS` `2.978 Mbps` + AAC `74.0 kbps`，`ffmpeg -v error -xerror` 严格音视频解码退出码 `0`）。
  - 探针日志：`samples/step3/r1_runcopy_probe/r1_runcopy_probe.log`（记录 `StopToTerminal=136 ms`、`后台 Dispose() 已确认完成（累计释放次数=1），耗时 267 ms`，探针进程退出码 `0`，退出后 `Get-Process VideoRecord.App` 残留数 `0`）。
  - 独立交互窗口正常退出验证：启动 `VideoRecord_RunCopy/VideoRecord.App.exe --manual-output-dir samples/step3/r1_manual_exit --manual-log samples/step3/r1_manual_exit/manual_exit.log`（`PID=15844`，`MainWindowHandle=4001612`），发送窗口关闭消息 `CloseMainWindow()=True`，进程在 5 秒内以退出码 `0` 正常结束，结束后 `Get-Process VideoRecord.App` 残留数 `0`。
- **21 个手写工程文件精确行数（全部 < 1000 行预警线，逐文件空白检查 `WS_ISSUES=0`，`git diff --check` 与 `git diff --cached --check` 退出码均为 `0`）**：
  - `VideoRecord.sln`：36、`src/VideoRecord.App/VideoRecord.App.csproj`：21、`App.xaml`：7、`App.xaml.cs`：100、`AssemblyInfo.cs`：7、`MainWindow.xaml`：292、`MainWindow.xaml.cs`：681、`Models/RecordingConfig.cs`：78、`Models/RecordingState.cs`：209、`Services/IRecorderBackend.cs`：110、`Services/ScreenRecorderLibBackend.cs`：219、`Services/RecordingFileCommitter.cs`：471、`Services/IScreenRecordingService.cs`：85、`Services/RecordingSession.cs`：509、`Services/ScreenRecordingService.cs`：964、`ViewModels/MainViewModel.cs`：970、`tests/VideoRecord.Tests/VideoRecord.Tests.csproj`：20、`FakeRecorderBackend.cs`：119、`Step2RegressionTests.cs`：928、`Step3UiAndCloseTests.cs`：556、`Program.cs`：891。

### 4. 本轮未验证边界

- **受控测试边界（非人工点选实机弹窗）**：目录选择对话框（`OpenFolderDialog`）、资源管理器启动（`explorer.exe`）、15 秒停录等待提示（测试以 80 ms 缩短阈值验证）、启动迟迟无结果、终态已到但后台释放延迟、重复关窗弹窗的“继续等待”与“确认强制退出”（`Environment.Exit(2)`）均通过 `MainViewModel` / `MainWindow` + 可控桩（`FakeUiTimer` / `FakeWindowInteractionHost` / `FakeRecorderBackendFactory`）完成自动化验证，未在真实桌面环境下由人工交互点击原生 `OpenFolderDialog` 或原生 `MessageBox` 后强杀进程实测。
- **真实原生释放故障**：真实 C++/CLI `Recorder.Dispose()` 在实际硬件/驱动异常下抛错的场景未实机复现，当前由受控故障注入验证。
- **后续阶段与延期项**：无默认播放端点实机（`DEF-001`）、独立麦克风防串音/静音录轨/录制中切换设备/15 秒与 5 分钟音画同步（`DEF-002`）以及 Windows 11 x64 实机兼容性验收（`DEF-003`）属第 4 步验收范围，继续保留于 [`DEFERRED.md`](../../DEFERRED.md)。
