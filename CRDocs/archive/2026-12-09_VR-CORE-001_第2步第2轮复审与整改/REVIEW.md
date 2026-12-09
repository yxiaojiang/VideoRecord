# 独立审核记录归档 — VR-CORE-001 第 2 步第 2 轮

## 第 2 轮 · VR-CORE-001 第 2 步复审 · 2026-12-09

**结论**　`REJECTED`。两项构建、标准回归和本机正常实录通过。独立补测仍有 2 项 P1、2 项 P2，`S2-03` 已关闭。第 2 步须整改后复审。

### 分级问题

| ID | 级别 / 状态 | 发现与复核条件 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 / `OPEN` | **启动交界处的终态可能先入队，旧的录制中状态随后覆盖界面。** `T17` 覆盖的终态先于状态写入已修复，但写入 `Recording` 后到派发前仍可并发收尾。独立补测在录制态通知入队前让失败回调完成清理，按 Dispatcher 入队顺序观察到 `Starting → CleaningUp → Error → Recording`，此时服务为 `Error`，启动结果为 `Succeeded=True / FinalState=Error`，释放 1 次。窗口直接用收到的快照更新按钮和状态。请保持锁外派发，确保发布顺序或消费端的过期快照过滤对同一会话及跨会话均生效，并确保启动结果属于本会话。补测录制态发布延迟时收到失败终态，断言旧状态无法覆盖终态、收尾一次、启动结果与本会话一致。 [录制态写入与派发](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L174) · [启动返回值](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L254) · [窗口消费](../../../src/VideoRecord.App/MainWindow.xaml.cs#L214) |
| `VR-CORE-001-S2-02` | P1 / `OPEN` | **真实适配器在首次释放异常后把无操作重试当成释放成功。** 服务首次异常后正确保留独占流和会话，但 `ScreenRecorderLibInstance.Dispose()` 在退订与原生释放前即设置 `_disposed`。后续调用直接返回，服务随即关流、移动临时文件并允许新会话。独立补测使用实际适配器并让首次调用在原生 `Dispose()` 前抛异常，复现首轮拦截、再次停止报告累计成功释放 1 次、流被关闭、产物移为 `_incomplete`、下一次启动成功。该故障为受控注入。请让实际适配器明确区分已确认释放与未确认释放。只有确认释放后才允许关流、移动及解除重入保护。若该版本无法安全重试，保留会话和流并明确报告。保留 `T19` 刷盘异常回归，并补测真实适配器的首轮异常与后续行为。 [真实适配器守卫](../../../src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs#L135) · [服务重试](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L418) · [释放结果判定](../../../src/VideoRecord.App/Services/RecordingSession.cs#L151) |
| `VR-CORE-001-S2-03` | P1 / `RESOLVED` | **慢预检已移出调用线程。** 逐项核对设备预检、占位、创建 Recorder、绑定和 `Record()` 都经过后台入口。独立重跑 `T20` 通过，受控慢预检期间启动调用先返回 Task，停止请求可登记，预检放行后无临时文件残留。 [后台入口](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L119) · [受控测试](../../../tests/VideoRecord.Tests/Step2RegressionTests.cs#L251) |
| `VR-CORE-001-S2-04` | P2 / `OPEN` | **重复指定已有的 `--out-dir` 会复用子目录并覆盖固定名称的证据。** 默认目录与首次指定的独立目录均通过，原送审 T16 样本仍在。在独立审查目录以同一 `--out-dir` 连跑两次，结果为 20/20、11/20。给 T12 的原名文件写入审查标记后重跑，标记被 `EXISTING-0` 覆盖。请为指定目录下每次执行分配唯一子目录，或者在任何写入前拒绝复用含已有证据的目标。补测同路径连续运行，验证旧文件哈希不变。 [输出目录解析](../../../tests/VideoRecord.Tests/Program.cs#L20) · [用例目录](../../../tests/VideoRecord.Tests/Program.cs#L98) · [T12 固定文件](../../../tests/VideoRecord.Tests/Program.cs#L634) |
| `VR-CORE-001-S2-05` | P2 / `OPEN` | **诊断派发已移出会话锁，启动仍在锁内调用外部时钟委托。** `T21` 重跑通过。独立补测给 `LocalNowProvider` 注入等待另一线程读取 `CurrentSnapshot` 的委托，跨线程读取直到 1 秒等待超时仍被锁阻挡。去掉超时会形成互等。请将时钟委托移至锁外，保留会话认领和重入语义，并补测注入时钟的跨线程读取。 [锁内时钟调用](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L68) · [公开配置](../../../src/VideoRecord.App/Services/IScreenRecordingService.cs#L36) |

### 独立验证与边界

- 分支 `main`，`HEAD` 为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案、应用和测试的 19 个手写工程文件尚未跟踪，已逐文件核对。最长 `ScreenRecordingService.cs` 为 973 行，低于 1000 行预警线。工作区、暂存区、基线范围及未跟踪工程文件的空白检查通过。
- `dotnet build 'd:\TEmp\VideoRecord\VideoRecord.sln' -c Release -p:Platform=x64 --no-incremental` 与 `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore` 各通过一次独立干净验证，均为 0 警告、0 错误。用送审解决方案路径重建后，应用 DLL 和录制库 DLL 与 `VideoRecord_RunCopy` 的 SHA-256 一致（分别以 `39F19358` 和 `6DFA7841` 开头）。 [解决方案重建日志](../../../artifacts/step2-review-r2-aa8c1538/build-solution.log)
- 独立运行默认模式 20/20、`--real --out-dir` 指定全新目录 21/21。T16 的两条本机样本以原名及 `_1` 提交，均为 1.500 秒、1536×864、H.264 30 FPS/AAC，严格音视频解码退出码 0。 [默认运行留证](../../../samples/step2/test-runs/run_20261209_102027_5e1d_default/) · [含实录测试日志](../../../artifacts/step2-review-r2-aa8c1538/real-tests.log) · [T16 样本](../../../artifacts/step2-review-r2-aa8c1538/t16/T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision/)
- 本机 Windows 10 22H2 x64 独立运行构建目录的 WPF 探针成功。新样本及送审副本留存样本均为 6.016 秒、1920×1080、H.264 30 FPS/AAC，严格解码退出码 0。独立探针日志记录停录至终态 62 ms，后台释放 260 ms、1 次。 [独立探针日志](../../../artifacts/step2-review-r2-aa8c1538/probe/probe.log) · [四条样本的严格解码记录](../../../artifacts/step2-review-r2-aa8c1538/decode.log)
- 事件并发、实际适配器故障注入和外部时钟是受控验证。输出目录复用通过实际文件系统验证。真实设备上的异常释放未实测，完整 WPF 关窗交互留待第 3 步，设备和系统验收继续按延期清单执行。 [补测源码](../../../artifacts/step2-review-r2-aa8c1538/Program.cs) · [补测输出](../../../artifacts/step2-review-r2-aa8c1538/audit.log) · [重复目录测试](../../../artifacts/step2-review-r2-aa8c1538/repeat-second.log) · [旧文件覆盖证据](../../../artifacts/step2-review-r2-aa8c1538/repeat-overwrite.log) · [延期清单](../../DEFERRED.md)
