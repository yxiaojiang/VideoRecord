# 实施与自测记录归档 — VR-CORE-001 第 2 步第 2 轮

## 第 2 轮（VR-CORE-001 第 2 步整改：关闭 S2-01 至 S2-05）— 2026-12-09

### 1. 本轮问题逐项整改对照

| 问题 ID | 级别 | 整改内容与闭环证据 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 | 在 `ScreenRecordingService.StartAsync` 收到 `StartSignal.Succeeded` 后，在同一把 `_syncRoot` 锁内原子检查 `session.TerminalTcs.Task.IsCompleted`。若终态（失败或提前完成）已在状态切换为 `Recording` 前到达，绝不发布 `Recording` 状态，而是当场认领唯一一次清理任务（并兼容 `Starting` 期已有 `StopAsync()` 挂起的场景，通过 `FailedStartResultTcs` 共享同一收尾结果，避免互等或双释放），返回与实际终态一致的 `RecordingStartResult`。新增回归测试 `T17_S2_01_StartConfirmedImmediatelyFollowedByTerminal`（覆盖紧跟失败与紧跟提前完成两种子场景）通过。 |
| `VR-CORE-001-S2-02` | P1 | 将资源释放逻辑收口至 `RecordingSession.ReleaseResourcesAsync`：① 当 `Recorder.Dispose()` 抛异常（原生释放未确认）时，不关闭独占流、不移动临时文件、不清空 `_activeSession`，将未释放的 `Recorder` 与 `Stream` 挂回当前会话并置 `HasUnreleasedResources = true`、`OutcomeMarkedUnknown = true`、`IsOutcomeUnknown = true`；期间 `StartAsync()` 被重入保护拒绝（`RejectedByReentrancy = true`），再次调用 `StopAsync()` 可重试后台释放，成功后关流并按结果未知保留 `_incomplete`（绝不误提交为正式 MP4），此后允许新录制恢复。② 当原生释放已确认但 `Stream.Flush()` 抛异常时，通过 `try/finally` 确保 `Stream.Dispose()` 必然执行（防止句柄泄漏），绝不误提交为正式 MP4，保留 `_incomplete` 并清空槽位允许重试。新增 `T18`、`T19` 均通过。 |
| `VR-CORE-001-S2-03` | P1 | 将 `StartAsync` 中的目录解析、设备预检、`CreateNew` 独占流占位、`CreateRecorder`、事件绑定及 `Record()` 全部移至后台线程 `Task.Run(() => PrepareAndStartOnBackground(...))`，使调用线程（WPF `Dispatcher`）在锁内认领 `Starting` 后立即返回未完成 `Task`；且后台每阶段均检查 `StopRequestedDuringStart` / `CancellationToken`，慢预检期间收到停止请求可立即中止且不残留临时文件。新增 `T20_S2_03_SlowPreStartDoesNotBlockCaller_StopDuringPreStartAbortsCleanly`（实测同步返回 < 100 ms，慢预检期间 `StopAsync()` 干净中止且 0 残留文件）通过。 |
| `VR-CORE-001-S2-04` | P2 | 修改 `tests/VideoRecord.Tests/Program.cs`：每次运行默认在 `samples/step2/test-runs/run_yyyyMMdd_HHmmss_<4位随机>_<default|real>/` 下创建独立输出目录，并支持 `--out-dir <path>` 显式指定目录，彻底移除启动前递归删除历史目录的逻辑。实测先后运行默认模式、`--real --out-dir` 模式和再次默认模式，三次输出目录彼此独立、互不覆盖或删除。 |
| `VR-CORE-001-S2-05` | P2 | 排查并清理 `ScreenRecordingService.cs` 全部 `_syncRoot` 锁块，确保锁内仅做状态认领与任务占位，所有 `LogDiagnostic` 与 `PublishState` 均移至锁外派发。新增 `T21_S2_05_DiagnosticLoggedOutsideLock_NoDeadlockOnCrossThreadRead`（订阅者在 `DiagnosticLogged` 回调内跨线程同步读取 `CurrentState`/`CurrentSnapshot` 并设 2 秒超时）覆盖重入拒绝与重复停止路径，全部零死锁通过。 |

### 2. 验证命令、独立证据路径与实测结果

- **两项 x64 构建（0 警告 0 错误）**：
  - `dotnet build VideoRecord.sln -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **当前构建与 `VideoRecord_RunCopy/` 最终哈希一致（SHA-256）**：
  - `VideoRecord.App.dll`：`39F19358FB0D07F4EC8AC2E225E4003E4E497B90448A65F11E916B52AA86E8F3`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **受控测试与目录隔离验证（纯逻辑 + 真实文件系统，不替代实机硬件验收）**：
  - 默认模式（20/20 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build`
    - 独立输出目录：`samples/step2/test-runs/run_20261209_101548_fca5_default`（及前次隔离运行目录 `run_20261209_101313_340a_default`、`run_20261209_101322_b2a3_default`、`run_20261209_101510_f44c_default` 均完好留存）
  - 含真实集成模式（21/21 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real --out-dir samples/step2/r2_final_real_evidence`
    - T16 真实连续两次启停撞名产物（位于 `samples/step2/r2_final_real_evidence/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/`）：`Record_20261209_105500.mp4`（`396,884 bytes`）与 `Record_20261209_105500_1.mp4`（`395,830 bytes`），`ffmpeg -v error -xerror` 严格解码退出码均为 `0`（注：在随后的末次 45 行等价排版精简后执行了默认 20/20 受控回归，未改动任何录制路径或后端逻辑）。
- **真实 WPF 进程主屏 + 系统回环实录回归**：
  - 产物目录：`samples/step2/r2_final_runcopy_probe/`（`Record_20261209_101517.mp4`，`2,508,570 bytes`、`6.016 s`，`1920x1080` H.264 `30/1 FPS` `3.254 Mbps` + AAC `74.2 kbps`，严格解码退出码 `0`；日志 `samples/step2/r2_final_runcopy_probe/r2_final_runcopy_probe.log`）。
  - 第 1 步 9 份回归样本（`samples/step1-r2/`）及第 2 步第 1 轮留存样本（`samples/step2/real_probe/`、`samples/step2/runcopy_probe/`）均原样保留未改动。
- **19 个手写工程文件精确行数（全部 < 1000 行预警线，逐文件空白检查 0 问题，`git diff --check` 退出码 `0`）**：
  - `VideoRecord.sln`：36、`src/VideoRecord.App/VideoRecord.App.csproj`：20、`App.xaml`：7、`App.xaml.cs`：100、`AssemblyInfo.cs`：7、`MainWindow.xaml`：90、`MainWindow.xaml.cs`：595、`Models/RecordingConfig.cs`：78、`Models/RecordingState.cs`：198、`Services/IRecorderBackend.cs`：105、`Services/ScreenRecorderLibBackend.cs`：170、`Services/RecordingFileCommitter.cs`：471、`Services/IScreenRecordingService.cs`：85、`Services/RecordingSession.cs`：267、`Services/ScreenRecordingService.cs`：973、`tests/VideoRecord.Tests/VideoRecord.Tests.csproj`：20、`FakeRecorderBackend.cs`：116、`Step2RegressionTests.cs`：415、`Program.cs`：864。
