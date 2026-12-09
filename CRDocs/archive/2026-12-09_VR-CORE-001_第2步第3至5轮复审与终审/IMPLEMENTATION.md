# 实施与自测记录归档 — VR-CORE-001 第 2 步第 3 至 5 轮

> 同阶段历史归档：[第 2 轮](../2026-12-09_VR-CORE-001_第2步第2轮复审与整改/INDEX.md) · [第 1 轮](../2026-12-09_VR-CORE-001_第2步第1轮录制服务与文件提交/INDEX.md)；上一阶段（`VR-CORE-001` 第 1 步第 1~3 轮，`APPROVED`）已归档至 [`../2026-12-09_VR-CORE-001_第1步最小实录与x64基线/INDEX.md`](../2026-12-09_VR-CORE-001_第1步最小实录与x64基线/INDEX.md)。

## 第 5 轮（VR-CORE-001 第 2 步复审整改：关闭 S2-01 订阅边界与 S2-06 组合委托退订）— 2026-12-09

### 1. 本轮问题整改对照

| 问题 ID | 级别 | 整改内容与闭环证据 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 | ① 修改 `StateChangeBroadcaster.Publish`（`src/VideoRecord.App/Services/RecordingSession.cs`），在发布时刻（调用 `EventDispatcher` 之前）即捕获当前订阅者快照数组 `capturedSlots = Volatile.Read(ref _slots)`，不再于派发动作执行时才延迟读取订阅者列表；② `StateChangeBroadcaster.Subscribe` 接收当前服务快照版本基线 `Volatile.Read(ref _stateVersion)`（`CommitSnapshotLocked` 同步使用 `Volatile.Write` 写入递增版本），为新注册/重订的 `SubscriberSlot` 初始化 `_lastDeliveredVersion = baselineVersion`；③ 退订槽位继续标记 `_isRemoved = true`，因此无论在队列积压期间替换为新处理程序，还是退订后重订同一处理程序，订阅前已排队的旧动作均绝不会被新订阅消费，且保留全锁外派发与单订阅者非阻塞有序投递。保留 `T22`、`T26`，新增专项回归 `T27_S2_01_ResubscribeAndReplaceSubscriber_IsolatesPreSubscriptionQueuedActions`（覆盖替换不同处理程序与退订后重订同一处理程序两种场景）通过。 |
| `VR-CORE-001-S2-06` | P2 | 修改 `StateChangeBroadcaster.Unsubscribe`（`src/VideoRecord.App/Services/RecordingSession.cs`），恢复标准 .NET `MulticastDelegate` 的退订语义：从后向前搜索与待退订调用列表完全一致的**最后一段连续子序列**并移除；无连续匹配（如 `[A, C, B] -= (A + B)`）时不误删任何处理程序；存在多段连续匹配（如 `[A, B, C, A, B] -= (A + B)`）时仅移除最后一段连续匹配。新增专项回归 `T28_S2_06_MulticastUnsubscribe_MatchesStandardContiguousLastOccurrence`（逐项与标准 `MulticastDelegate` 对比断言）通过。 |

### 2. 验证命令、独立证据路径与实测结果

- **两项 x64 干净构建（0 警告 0 错误）**：
  - `dotnet build 'd:\TEmp\VideoRecord\VideoRecord.sln' -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **当前最终构建与 `VideoRecord_RunCopy/` 哈希一致（SHA-256）**：
  - `VideoRecord.App.dll`：`77CB915362219E5EF168B1D5888CD1C20726E3180C98AC190C7E884E238DCAE4`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **自动化回归（含保留的 `T22`/`T26` 与新增的 `T27`/`T28`）**：
  - 默认模式（27/27 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build`
    - 独立输出目录：`samples/step2/test-runs/run_20261209_105353_0400e51d_default`
  - 含真实集成模式（28/28 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real --out-dir samples/step2/r5_real_evidence`
    - T16 真实连续两次启停撞名产物（位于 `samples/step2/r5_real_evidence/run_20261209_105355_db9a8053_real/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/`）：`Record_20261209_105500.mp4`（`431,699 bytes`）与 `Record_20261209_105500_1.mp4`（`431,699 bytes`），均为 `1.500 s`、`1536x864` H.264 `30/1 FPS` + AAC，`ffmpeg -v error -xerror` 严格音视频解码退出码均为 `0`。
- **真实 WPF 进程主屏 + 系统回环实录回归（本机 Windows 10 22H2 x64）**：
  - 产物目录：`samples/step2/r5_final_runcopy_probe/`
  - 产物：`Record_20261209_105419.mp4`（`2,349,762 bytes`、`6.016 s`，`1920x1080` H.264 `30/1 FPS` `3.043 Mbps` + AAC `74.2 kbps`，`ffmpeg -v error -xerror` 严格音视频解码退出码 `0`）。
  - 日志：`samples/step2/r5_final_runcopy_probe/r5_final_runcopy_probe.log`（记录 `StopToTerminal=65 ms`、`后台 Dispose() 已确认完成（累计释放次数=1），耗时 254 ms`，无残留临时文件）。
- **19 个手写工程文件精确行数（全部 < 1000 行预警线，逐文件空白检查 0 问题，`git diff --check` 退出码 `0`）**：
  - `VideoRecord.sln`：36、`src/VideoRecord.App/VideoRecord.App.csproj`：21、`App.xaml`：7、`App.xaml.cs`：100、`AssemblyInfo.cs`：7、`MainWindow.xaml`：90、`MainWindow.xaml.cs`：613、`Models/RecordingConfig.cs`：78、`Models/RecordingState.cs`：203、`Services/IRecorderBackend.cs`：110、`Services/ScreenRecorderLibBackend.cs`：219、`Services/RecordingFileCommitter.cs`：471、`Services/IScreenRecordingService.cs`：85、`Services/RecordingSession.cs`：509、`Services/ScreenRecordingService.cs`：963、`tests/VideoRecord.Tests/VideoRecord.Tests.csproj`：20、`FakeRecorderBackend.cs`：119、`Step2RegressionTests.cs`：928、`Program.cs`：886。

### 3. 本轮未验证边界

- 队列回放与退订/重订边界（`T22`/`T27`）、多订阅者并发屏障（`T26`）、组合委托退订（`T28`）、真实适配器未确认释放异常（`T23`）及阻塞时钟委托（`T25`）均为受控验证；真实原生 C++/CLI `Recorder.Dispose()` 在实机硬件/驱动故障下抛异常的场景未复现。
- `T16` 运行于无 WPF 窗口的控制台测试进程，受系统 125% DPI 虚拟化影响为 `1536x864`；物理像素 `1920x1080` 以 WPF 进程探针产物为准。
- 完整 WPF 关窗与交互界面（目录选择、计时器、15 秒提示文案、释放中再次关窗确认）仍属第 3 步范围；无默认播放端点实机（`DEF-001`）、麦克风/静音/设备切换/音画同步（`DEF-002`）与 Windows 11 x64 实机验收（`DEF-003`）继续维持在 [`../../DEFERRED.md`](../../DEFERRED.md)。

---

## 第 4 轮（VR-CORE-001 第 2 步复审整改：关闭 S2-01 多订阅者直接派发顺序）— 2026-12-09

### 1. 本轮问题整改对照

| 问题 ID | 级别 | 整改内容与闭环证据 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 | 在 `src/VideoRecord.App/Services/RecordingSession.cs` 新增按订阅者隔离的 `StateChangeBroadcaster`（每个订阅者独立 `SubscriberSlot`，各自维护 `_lastDeliveredVersion`、`_isDelivering` 与非阻塞最新快照合并槽 `_pendingSnapshot`），并在 `ScreenRecordingService.cs` 将 `StateChanged` 事件的 `add`/`remove` 与 `PublishState` 委托给 `_stateBroadcaster`。全过程严格位于 `_syncRoot` 锁外，且单个订阅者回调暂停时绝不阻塞其他发布线程或引发重入死锁：并发到达的较新快照对忙碌槽位仅登记最新待投递版本（待其当前回调退出后按严格递增顺序送达），对空闲槽位立即按单调版本送达；待暂停的旧线程放行后继续派发同一旧快照给后续订阅者时，后续订阅者因本地 `_lastDeliveredVersion` 已推进至更新版本而直接丢弃旧快照。同时支持直接派发（无 `EventDispatcher`）与队列派发（WPF `Dispatcher.BeginInvoke` / `T22`），且订阅者回调内可自由读取 `CurrentState`/`CurrentSnapshot`。保留 `T22`，新增双订阅者并发屏障专项回归 `T26_S2_01_DirectDispatchTwoSubscribers_MonotonicOrderSameAndCrossSession`（覆盖同会话 `Error` 后不回退旧 `Recording` 及跨会话 `Session #2 Recording` 后不回退 `Session #1 Recording`，同时断言两订阅者版本均严格单调递增、启动结果与会话 #1 一致、单次释放）通过。 |

### 2. 验证命令、独立证据路径与实测结果

- **两项 x64 干净构建（0 警告 0 错误）**：
  - `dotnet build 'd:\TEmp\VideoRecord\VideoRecord.sln' -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **当前最终构建与 `VideoRecord_RunCopy/` 哈希一致（SHA-256）**：
  - `VideoRecord.App.dll`：`C6A653D1F05ADC2384C00272EC49A382711792B51E8AE045E3F21C2A95FB4E11`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **自动化回归（含保留的 `T22` 与新增的 `T26`）**：
  - 默认模式（25/25 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build`
    - 独立输出目录：`samples/step2/test-runs/run_20261209_104330_7b7052ed_default`
  - 含真实集成模式（26/26 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real --out-dir samples/step2/r4_real_evidence`
    - T16 真实连续两次启停撞名产物（位于 `samples/step2/r4_real_evidence/run_20261209_104332_8caa7560_real/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/`）：`Record_20261209_105500.mp4`（`408,632 bytes`）与 `Record_20261209_105500_1.mp4`（`407,803 bytes`），均为 `1.500 s`、`1536x864` H.264 `30/1 FPS` + AAC，`ffmpeg -v error -xerror` 严格音视频解码退出码均为 `0`。
- **真实 WPF 进程主屏 + 系统回环实录回归（本机 Windows 10 22H2 x64）**：
  - 产物目录：`samples/step2/r4_final_runcopy_probe/`
  - 产物：`Record_20261209_104350.mp4`（`2,608,904 bytes`、`6.016 s`，`1920x1080` H.264 `30/1 FPS` `3.388 Mbps` + AAC `74.0 kbps`，`ffmpeg -v error -xerror` 严格音视频解码退出码 `0`）。
  - 日志：`samples/step2/r4_final_runcopy_probe/r4_final_runcopy_probe.log`（记录 `StopToTerminal=75 ms`、`后台 Dispose() 已确认完成（累计释放次数=1），耗时 257 ms`，无残留临时文件）。
- **19 个手写工程文件精确行数（全部 < 1000 行预警线，逐文件空白检查 0 问题，`git diff --check` 退出码 `0`）**：
  - `VideoRecord.sln`：36、`src/VideoRecord.App/VideoRecord.App.csproj`：21、`App.xaml`：7、`App.xaml.cs`：100、`AssemblyInfo.cs`：7、`MainWindow.xaml`：90、`MainWindow.xaml.cs`：613、`Models/RecordingConfig.cs`：78、`Models/RecordingState.cs`：203、`Services/IRecorderBackend.cs`：110、`Services/ScreenRecorderLibBackend.cs`：219、`Services/RecordingFileCommitter.cs`：471、`Services/IScreenRecordingService.cs`：85、`Services/RecordingSession.cs`：491、`Services/ScreenRecordingService.cs`：961、`tests/VideoRecord.Tests/VideoRecord.Tests.csproj`：20、`FakeRecorderBackend.cs`：119、`Step2RegressionTests.cs`：793、`Program.cs`：886。

### 3. 本轮未验证边界

- 多订阅者并发屏障与队列延迟竞态（`T22`/`T26`）、真实适配器未确认释放异常（`T23`）及阻塞时钟委托（`T25`）均为受控注入验证；真实原生 C++/CLI `Recorder.Dispose()` 在实机硬件/驱动故障下抛异常的场景未复现。
- `T16` 运行于无 WPF 窗口的控制台测试进程，受系统 125% DPI 虚拟化影响为 `1536x864`；物理像素 `1920x1080` 以 WPF 进程探针产物为准。
- 完整 WPF 关窗与交互界面（目录选择、计时器、15 秒提示文案、释放中再次关窗确认）仍属第 3 步范围；无默认播放端点实机（`DEF-001`）、麦克风/静音/设备切换/音画同步（`DEF-002`）与 Windows 11 x64 实机验收（`DEF-003`）继续维持在 [`../../DEFERRED.md`](../../DEFERRED.md)。

---

## 第 3 轮（VR-CORE-001 第 2 步复审整改：关闭 S2-01、S2-02、S2-04、S2-05）— 2026-12-09

### 1. 本轮问题逐项整改对照

| 问题 ID | 级别 | 整改内容与闭环证据 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 | ① 在 `RecordingSessionSnapshot` 新增服务内严格单调递增的 `Version`（通过 `CommitSnapshotLocked` 在 `_syncRoot` 内随每次状态更新递增）；② `ScreenRecordingService.PublishState` 保持完全锁外派发，并在派发执行体中以无锁 `Interlocked` 版本推进（`TryAdvanceVersion`）过滤任何迟到的旧快照（同时覆盖同一会话的 `Error → 旧 Recording` 乱序与跨会话旧快照）；③ 消费端 `MainWindow.RecordingService_StateChanged` 同步引入 `_lastAppliedSnapshotVersion` 过期快照过滤，且 `StartButton_Click` 校验当前快照仍属本会话的 `Recording` 态再启动画布计时器；④ `StartAsync` 不再读取全局 `CurrentState`，改为严格读取本会话的 `session.FinalStopResult` / `session.LastSnapshot`（若 `PublishState` 期间本会话已收到终态并触发清理则直接等待该清理结果并返回与本会话一致的 `Succeeded=false` 与实际 `FinalState`）。新增专项回归 `T22_S2_01_DelayedRecordingPublish_DoesNotOverwriteTerminalAndMatchesSession`（覆盖同会话发布延迟撞上失败终态 + 跨会话滞留快照回放）通过。 |
| `VR-CORE-001-S2-02` | P1 | ① 在 `IRecorderInstance` 新增显式契约 `bool IsDisposeConfirmed { get; }`；② 将真实适配器 `ScreenRecorderLibBackendFactory.ScreenRecorderLibInstance` 的 `Dispose()` 改造为明确的四态机（`Active / InProgress / Confirmed / UnconfirmedFailure`）：仅当事件退订与原生 `_recorder.Dispose()` 全部正常返回后才置为 `Confirmed`（`IsDisposeConfirmed=true`）；若首次释放抛异常则置为 `UnconfirmedFailure`，后续任何重入调用均直接抛出明确异常而绝不把无操作重试误判为释放成功；③ `RecordingSession.ReleaseResourcesAsync` 同时校验 `Dispose()` 未抛异常且 `IsDisposeConfirmed == true` 才允许关流、移动临时文件与解除重入保护。保留 `T18`/`T19` 回归，并新增真实适配器专项回归 `T23_S2_02_RealAdapterDisposeFailure_BlocksNoOpRetryAndRetainsOwnership`（首轮与二次停止重试均保持 `DisposeCount=0`、独占流仍打开、未移为 `_incomplete`、持续拒绝新会话启动）通过。 |
| `VR-CORE-001-S2-04` | P2 | 重构 `tests/VideoRecord.Tests/Program.cs` 的输出目录解析为 `ResolveRunOutputDirectory(string? customOutDir, bool runReal)`：无论默认模式还是显式传入 `--out-dir <path>`，每次运行均在目标根目录下分配唯一 `run_yyyyMMdd_HHmmss_<8位随机>_<default|real>` 子目录，绝不复用已有用例目录或覆盖历史证据。新增回归 `T24_S2_04_RepeatedCustomOutDir_AllocatesUniqueRunSubdirAndPreservesHashes` 通过，并实测对同一 `--out-dir` 连续执行两次测试命令（两次均 24/24 通过），预设标记文件与首次运行产物 SHA-256 均 100% 不变。 |
| `VR-CORE-001-S2-05` | P2 | 将 `ScreenRecordingService.StartAsync` 锁内的 `_localNowProvider()` 移至后台锁外执行（`PrepareAndStartOnBackground` 阶段 2，异常时按预检失败干净回滚），并将 `StopAsync` 中 `StopAfterStartSettlesAsync` 的启动也移出 `_syncRoot`，确保全部 `_syncRoot` 锁块内零外部委托调用、零 I/O，同时完整保留会话认领与重入保护语义。新增专项回归 `T25_S2_05_ClockProviderOutsideLock_NoDeadlockOnCrossThreadRead`（在 `LocalNowProvider` 中跨线程读取 `CurrentState`/`CurrentSnapshot` 并设 1 秒超时）通过。 |

### 2. 验证命令、独立证据路径与实测结果

- **两项 x64 干净构建（0 警告 0 错误）**：
  - `dotnet build 'd:\TEmp\VideoRecord\VideoRecord.sln' -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **当前最终构建与 `VideoRecord_RunCopy/` 哈希一致（SHA-256）**：
  - `VideoRecord.App.dll`：`516D71FD9739FBEF950BBF52784EE5E486A50B01EFE8326B5FC4790488504985`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **自动化回归与重复 `--out-dir` 隔离验证（纯逻辑 + 真实本地文件系统，不替代实机硬件验收）**：
  - 最终默认模式（24/24 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build`
    - 独立输出目录：`samples/step2/test-runs/run_20261209_103234_a82cd2a0_default`（及前次运行 `run_20261209_103043_a6c6b532_default` 完好留存）
  - 同一 `--out-dir` 连续两次实测（两次均 24/24 通过）：`--out-dir d:\TEmp\VideoRecord\samples\step2\r3_repeat_outdir_check`
    - 两次分别落盘至 `run_20261209_103052_2a3eed90_default` 与 `run_20261209_103053_cfc4c4e6_default`；预设标记文件 `Record_20261209_100100.mp4` 两次执行前后 SHA-256 均为 `3E4708A201EBDA6A6D1C89FCFF9686FEBE8D901DDE3B654A8F4EA40E0A4E11CA`，首次运行 T12 产物全部完好保留。
  - 含真实集成模式（25/25 通过）：`dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real --out-dir samples/step2/r3_real_evidence`
    - T16 真实连续两次启停撞名产物（位于 `samples/step2/r3_real_evidence/run_20261209_103055_dfc39065_real/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/`）：`Record_20261209_105500.mp4`（`454,737 bytes`）与 `Record_20261209_105500_1.mp4`（`454,737 bytes`），均为 `1.500 s`、`1536x864` H.264 `30/1 FPS` + AAC，`ffmpeg -v error -xerror` 严格音视频解码退出码均为 `0`。
- **真实 WPF 进程主屏 + 系统回环实录回归（本机 Windows 10 22H2 x64）**：
  - 产物目录：`samples/step2/r3_final_runcopy_probe/`
  - 产物：`Record_20261209_103127.mp4`（`2,520,418 bytes`、`6.016 s`，`1920x1080` H.264 `30/1 FPS` `3.271 Mbps` + AAC `74.0 kbps`，`ffmpeg -v error -xerror` 严格音视频解码退出码 `0`）。
  - 日志：`samples/step2/r3_final_runcopy_probe/r3_final_runcopy_probe.log`（记录 `StopToTerminal=72 ms`、`后台 Dispose() 已确认完成（累计释放次数=1），耗时 259 ms`，无残留临时文件）。
  - 注：在 T16 与 WPF 探针通过后，仅对 `ScreenRecordingService.cs` 做了 3 处纯排版折行收紧（使行数由 1001 降至 980，零语义变更），随后重新执行了双构建、同步 `VideoRecord_RunCopy` 哈希及默认 24/24 全量回归。
- **19 个手写工程文件精确行数（全部 < 1000 行预警线，逐文件空白检查 0 问题，`git diff --check` 退出码 `0`）**：
  - `VideoRecord.sln`：36、`src/VideoRecord.App/VideoRecord.App.csproj`：21、`App.xaml`：7、`App.xaml.cs`：100、`AssemblyInfo.cs`：7、`MainWindow.xaml`：90、`MainWindow.xaml.cs`：613、`Models/RecordingConfig.cs`：78、`Models/RecordingState.cs`：203、`Services/IRecorderBackend.cs`：110、`Services/ScreenRecorderLibBackend.cs`：219、`Services/RecordingFileCommitter.cs`：471、`Services/IScreenRecordingService.cs`：85、`Services/RecordingSession.cs`：320、`Services/ScreenRecordingService.cs`：980、`tests/VideoRecord.Tests/VideoRecord.Tests.csproj`：20、`FakeRecorderBackend.cs`：119、`Step2RegressionTests.cs`：677、`Program.cs`：886。

### 3. 本轮未验证边界

- `S2-01` 的发布延迟竞态、`S2-02` 的真实适配器未确认释放异常路径及 `S2-05` 的阻塞型外部时钟委托均通过受控注入测试验证；真实原生 C++/CLI `Recorder.Dispose()` 在实际硬件/驱动故障下抛异常的实机场景未复现。
- `T16` 运行于无 WPF 窗口的控制台测试进程，受系统 125% DPI 虚拟化影响为 `1536x864`；物理像素 `1920x1080` 以 WPF 进程探针产物为准。
- 完整 WPF 关窗与交互界面（目录选择、计时器、15 秒提示文案、释放中再次关窗确认）仍属第 3 步范围；无默认播放端点实机（`DEF-001`）、麦克风/静音/设备切换/音画同步（`DEF-002`）与 Windows 11 x64 实机验收（`DEF-003`）继续维持在 [`../../DEFERRED.md`](../../DEFERRED.md)。

---

> 第 2 步历史实施与验证记录已归档：[第 2 轮](../2026-12-09_VR-CORE-001_第2步第2轮复审与整改/IMPLEMENTATION.md) · [第 1 轮](../2026-12-09_VR-CORE-001_第2步第1轮录制服务与文件提交/IMPLEMENTATION.md)。
