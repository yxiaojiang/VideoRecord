# 独立审核记录归档 — VR-CORE-001 第 2 步第 3 至 5 轮

> [第 2 步第 2 轮完整归档](../2026-12-09_VR-CORE-001_第2步第2轮复审与整改/INDEX.md) · [第 2 步第 1 轮完整归档](../2026-12-09_VR-CORE-001_第2步第1轮录制服务与文件提交/INDEX.md) · [上一阶段第 1 步完整归档](../2026-12-09_VR-CORE-001_第1步最小实录与x64基线/INDEX.md)

## 第 5 轮 · VR-CORE-001 第 2 步终审 · 2026-12-09

**结论**　`APPROVED`。第 4 轮遗留的 `S2-01`、`S2-06` 关闭，之前关闭的四项保持原结论。第 2 步录制服务与文件提交范围通过，下一步为第 3 步 WPF 界面与关窗。

### 问题复核

| ID | 级别 / 状态 | 独立复核 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 / `RESOLVED` | 发布动作在入队前固定订阅者集合，退订槽位丢弃待交付通知，新槽位从订阅时的快照版本开始过滤。重跑第 4 轮独立复现时，服务处于会话 2 的 `Recording v7`，回放会话 1 的排队动作未向新订阅者交付。独立重跑 `T22`、`T26`、`T27` 通过，覆盖同会话及跨会话顺序、同一处理程序重订和替换处理程序。 [广播实现](../../../src/VideoRecord.App/Services/RecordingSession.cs#L396) · [订阅版本](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L51) · [补测输出](../../../artifacts/step2-review-r5/subscriptions.log) |
| `VR-CORE-001-S2-06` | P2 / `RESOLVED` | 退订从尾部寻找最后一段完整连续匹配。独立复现的 `[A,C,B] -= (A+B)` 保留 `A,C,B`，与普通多播委托一致。独立重跑 `T28` 通过，也覆盖多段连续匹配时只移除最后一段。 [退订实现](../../../src/VideoRecord.App/Services/RecordingSession.cs#L356) · [回归日志](../../../artifacts/step2-review-r5/default.log) |

### 独立验证与边界

- `main` 基线为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案、应用和测试的 19 个手写工程文件仍未跟踪，已逐文件检查，最长 963 行。工作区、暂存区及基线范围的 `git diff --check` 均通过。
- x64 Release 的解决方案非增量构建和单项目构建各为 0 警告、0 错误。构建目录和运行副本的应用与录制库 DLL SHA-256 分别一致。标准回归 27/27，含本机实录的回归 28/28。 [解决方案构建](../../../artifacts/step2-review-r5/build.log) · [单项目构建](../../../artifacts/step2-review-r5/build-app.log) · [哈希](../../../artifacts/step2-review-r5/hashes.log) · [默认回归](../../../artifacts/step2-review-r5/default.log) · [含实录回归](../../../artifacts/step2-review-r5/real.log)
- Windows 10 22H2 x64 独立运行副本探针成功。两条 WPF 样本均为 6.016 秒、1920×1080，T16 原名与 `_1` 两条样本均为 1.500 秒、1536×864，四条均为 H.264 30 FPS/AAC，严格音视频解码退出码均为 0。独立探针记录停录至终态 113 ms，释放 271 ms、1 次。 [独立探针](../../../artifacts/step2-review-r5/probe/probe.log) · [解码记录](../../../artifacts/step2-review-r5/decode.log)
- 订阅切换、并发派发、组合委托退订及异常释放为受控验证。真实原生释放故障、完整 WPF 关窗交互、设备与 Windows 11 实机验收仍待验证。第 2 轮归档正文与活动区原文一致，差异仅为相对链接重定位。 [延期清单](../../DEFERRED.md) · [第 2 轮归档](../2026-12-09_VR-CORE-001_第2步第2轮复审与整改/INDEX.md)

---

## 第 4 轮 · VR-CORE-001 第 2 步复审 · 2026-12-09

**结论**　`REJECTED`。第 3 轮的固定双订阅者顺序问题已修复，订阅者变更仍可复现旧会话通知泄漏，`S2-01` 保持 `OPEN`。另发现组合委托退订回归 `S2-06`。已关闭的其余四项保持原结论。

### 分级问题

| ID | 级别 / 状态 | 发现与复核条件 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 / `OPEN` | **新订阅者会收到订阅前已排队的旧会话通知。** `Publish` 在派发动作执行时才读取订阅者列表。此前动作在发布时已捕获委托。受控补测保留会话 1 的排队动作，停录后退订原订阅者，注册新订阅者并启动会话 2。在新通知出队前回放旧动作，服务当前为 `2:Recording:v7`，新订阅者却收到 `1:Recording:v2`。新槽位初始版本无法挡住这种回放。请固定每次发布的订阅者集合或实现等效的订阅边界，在队列积压期间换订阅者也应隔离旧通知。补测退订后重订同一处理程序与替换为不同处理程序，断言订阅前的动作不会被新订阅消费，并保留 `T22`、`T26` 的同会话及跨会话顺序断言。 [派发时读取订阅者](../../../src/VideoRecord.App/Services/RecordingSession.cs#L383) · [订阅槽位版本](../../../src/VideoRecord.App/Services/RecordingSession.cs#L400) · [复现源码](../../../artifacts/step2-review-r4/Program.cs) · [复现输出](../../../artifacts/step2-review-r4/subscriptions.log) |
| `VR-CORE-001-S2-06` | P2 / `OPEN` | **组合委托退订移除了从未组合注册的处理程序。** 当前实现逐项反向删除，不要求处理程序连续匹配。受控补测将 `A,C,B` 依次加入事件，再执行 `-= (A + B)`。标准多播委托保留 `A,C,B`，服务只调用 `C`。请恢复多播委托移除最后一段连续匹配的语义，补测无匹配以及存在多个连续匹配时的退订。 [退订实现](../../../src/VideoRecord.App/Services/RecordingSession.cs#L356) · [复现输出](../../../artifacts/step2-review-r4/subscriptions.log) |

### 独立验证与边界

- `main` 的 `HEAD` 为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案、应用和测试的 19 个手写工程文件尚未跟踪，已逐文件核对空白，最长 961 行。工作区、暂存区和基线范围检查通过。
- 两个 x64 Release 构建入口均为 0 警告、0 错误。构建和运行副本的应用 DLL 与录制库 DLL 哈希分别一致。默认模式 25/25，含本机实录的模式 26/26。`T22`、`T26` 独立重跑通过，覆盖 WPF 式排队以及固定双订阅者直接派发。 [解决方案构建](../../../artifacts/step2-review-r4/build.log) · [单项目构建](../../../artifacts/step2-review-r4/build-app.log) · [哈希](../../../artifacts/step2-review-r4/hashes.log) · [默认回归](../../../artifacts/step2-review-r4/default.log) · [含实录回归](../../../artifacts/step2-review-r4/real.log)
- Windows 10 22H2 x64 本机 T16 两条样本使用原名及 `_1`，均为 1.500 秒、1536×864 H.264 30 FPS/AAC。独立及送审运行副本的 WPF 样本均为 6.016 秒、1920×1080 H.264 30 FPS/AAC。四条样本严格音视频解码退出码均为 0。独立探针记录停录至终态 95 ms，原生释放 260 ms、1 次。 [独立探针](../../../artifacts/step2-review-r4/probe/probe.log) · [解码记录](../../../artifacts/step2-review-r4/decode.log)
- 通知队列、组合委托退订及异常释放使用受控测试。完整 WPF 关窗交互、真实原生释放故障、设备与 Windows 11 实机验收仍待验证。第 1 轮归档正文经相对链接重定位后与活动区原文一致。 [延期清单](../../DEFERRED.md) · [第 1 轮归档](../2026-12-09_VR-CORE-001_第2步第1轮录制服务与文件提交/INDEX.md)

---

## 第 3 轮 · VR-CORE-001 第 2 步复审 · 2026-12-09

**结论**　`REJECTED`。`S2-01` 仍有 1 项 P1。上轮的 WPF 式排队复现通过，服务默认直接派发仍可让订阅者最后收到旧快照。`S2-02`、`S2-04`、`S2-05` 已关闭，`S2-03` 保持关闭。

### 分级问题

| ID | 级别 / 状态 | 发现与复核条件 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 / `OPEN` | **快照通过版本检查后，多订阅者仍可收到倒序的状态。** `PublishState` 先推进共享版本，再调用整个多播委托。未配置派发器时，录制线程与终态清理线程可以同时进入委托。补测让第一个订阅者暂停在会话 1 的 `Recording v2` 回调中，第二个订阅者只记录收到的事件。同会话观察到 `Starting v1 → CleaningUp v3 → Error v4 → Recording v2`。跨会话观察到会话 2 的 `Recording v6` 后又收到会话 1 的 `Recording v2`。两次启动结果均正确返回会话 1 的 `False/Error`，旧会话均只释放一次。请让服务的直接派发也能保证订阅者观察到的版本不回退，保留锁外调用与订阅者读取服务状态的能力。用两个订阅者及同步屏障回归同会话和跨会话场景，同时保留 `T22`。 [服务派发](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L947) · [可选派发器](../../../src/VideoRecord.App/Services/IScreenRecordingService.cs#L27) · [WPF 快照过滤](../../../src/VideoRecord.App/MainWindow.xaml.cs#L215) · [复现源码](../../../artifacts/step2-review-r3/Program.cs) · [复现输出](../../../artifacts/step2-review-r3/concurrent.log) |
| `VR-CORE-001-S2-02` | P1 / `RESOLVED` | 实际适配器仅在退订和原生释放正常返回后确认释放。异常后再次停止仍报告未确认，服务保留独占流及临时路径，禁止新会话。独立重跑 `T18`、`T19`、`T23` 通过，分别覆盖可重试桩、刷盘失败和实际适配器受控故障。正常实录也确认了成功释放。 [适配器状态](../../../src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs#L143) · [确认后才关流](../../../src/VideoRecord.App/Services/RecordingSession.cs#L151) |
| `VR-CORE-001-S2-04` | P2 / `RESOLVED` | 同一 `--out-dir` 两次独立运行均为 24/24，生成两个不同子目录。首轮 43 个文件的路径与 SHA-256 全部一致。 [运行目录分配](../../../tests/VideoRecord.Tests/Program.cs#L84) · [首轮日志](../../../artifacts/step2-review-r3/repeat1.log) · [次轮日志](../../../artifacts/step2-review-r3/repeat2.log) · [哈希核对](../../../artifacts/step2-review-r3/repeat-hashes.log) |
| `VR-CORE-001-S2-05` | P2 / `RESOLVED` | 外部时钟在后台预检且位于锁外，停止衔接也在退出锁后启动。`T20`、`T21`、`T25` 均通过，覆盖慢预检停止、诊断订阅者与时钟委托的跨线程读状态。 [后台时钟](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L263) · [回归日志](../../../artifacts/step2-review-r3/real.log) |

### 独立验证与边界

- `main` 的 `HEAD` 为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案、应用和测试共 19 个手写工程文件尚未跟踪，已逐文件检查，最长 980 行。工作区、暂存区和基线范围的 `git diff --check` 通过。
- x64 Release 解决方案非增量构建与单项目构建均为 0 警告、0 错误。复核构建目录与运行副本的应用及录制库 DLL，SHA-256 分别以 `516D71FD`、`6DFA7841` 开头，两份 PDB 的 18 个源文档校验值相同。 [解决方案构建](../../../artifacts/step2-review-r3/build.log) · [单项目构建](../../../artifacts/step2-review-r3/build-app.log) · [哈希](../../../artifacts/step2-review-r3/hashes.log)
- 含实录模式 25/25 通过。Windows 10 22H2 x64 本机 T16 以原名和 `_1` 提交，两条均为 1.500 秒、1536×864 H.264 30 FPS/AAC。独立 WPF 探针和送审运行副本样本均为 6.016 秒、1920×1080 H.264 30 FPS/AAC，四条样本严格音视频解码退出码均为 0。独立探针记录停录到终态 74 ms，释放 255 ms、1 次。 [含实录回归](../../../artifacts/step2-review-r3/real.log) · [独立 WPF 探针](../../../artifacts/step2-review-r3/probe/probe.log) · [解码记录](../../../artifacts/step2-review-r3/decode.log)
- 状态通知竞态、异常释放和外部时钟使用受控测试。真实原生释放异常、完整 WPF 关窗交互、设备与 Windows 11 实机仍待验证。 [延期清单](../../DEFERRED.md)
