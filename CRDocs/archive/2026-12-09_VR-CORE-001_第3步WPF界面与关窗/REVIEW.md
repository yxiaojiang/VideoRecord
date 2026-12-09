# 独立审核记录（REVIEW）

> 本文件仅保留当前任务（`VR-CORE-001` 第 3 步：WPF 界面与关窗）最近 3 轮独立审核/整改交接，最新在前。超过 3 轮前须先归档最旧轮次至 [`archive/INDEX.md`](../INDEX.md)。
> 上一阶段历史归档：[`VR-CORE-001` 第 2 步第 3~5 轮（终审 `APPROVED`）](../2026-12-09_VR-CORE-001_第2步第3至5轮复审与终审/INDEX.md) · [第 2 步第 2 轮](../2026-12-09_VR-CORE-001_第2步第2轮复审与整改/INDEX.md) · [第 2 步第 1 轮](../2026-12-09_VR-CORE-001_第2步第1轮录制服务与文件提交/INDEX.md) · [第 1 步（终审 `APPROVED`）](../2026-12-09_VR-CORE-001_第1步最小实录与x64基线/INDEX.md)。

## 第 3 轮独立复审

- **日期与结论**　2026-12-09，`VR-CORE-001` 第 3 步 `APPROVED`。关闭 `S3-02`、`S3-04`、`S3-06`，先前关闭的 `S3-01`、`S3-03`、`S3-05` 通过回归。送审源码仍在未跟踪工作树中，直接检查实际 WPF 入口、ViewModel、录制服务和文件提交链。 [第 3 轮实施](IMPLEMENTATION.md#第-3-轮vr-core-001-第-3-步复审整改关闭-s3-02s3-04s3-06-2026-12-09)

### 问题复核

| 问题 | 结论 | 独立证据 |
| --- | --- | --- |
| `VR-CORE-001-S3-02` | `RESOLVED` | 挂起或批准关闭期间，开始、停止和选目录持续禁用。实际 `Closing` 读取服务实时快照，按会话和活动状态复核放行条件。T40 验证真实 WPF 窗口的排队开始请求被拒，以及在批准关闭后由外部启动的会话必须先完成自己的停录与释放。T31、T32、T36 验证关窗与按钮继续共享同会话收尾。 [开始门禁](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L172) · [关窗复核](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L524) |
| `VR-CORE-001-S3-04` | `RESOLVED` | 同会话启动或停录结果返回时先应用服务快照，结果路径不会覆盖更新后的空路径。T38、T41 通过，释放重试删除零字节文件后，迟到的两个结果均不会在界面恢复旧路径或改变当前错误。 [启动结果](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L262) · [停录结果](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L647) |
| `VR-CORE-001-S3-06` | `RESOLVED` | 目录和定位反馈应用前核对会话、目标和当前阶段。T42 验证正常定位、无竞争时回退及跨会话迟到回退。追加受控检查验证同会话慢目录打开报错在停录等待期间返回时，15 秒与挂起关窗提示仍完整。 [反馈门禁](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L795) · [追加检查](../../../samples/step3/codex_r3_shell_check/result.log) |

新增 P2 `VR-CORE-001-S3-07` 为 `DEFERRED`，登记为 `DEF-004`。同会话已完成失败收尾并处于 `Error` 时，更早发起的打开目录操作若此时失败，会改写详情横幅中的录制错误。受控检查中，录制原因继续显示于状态和日志，服务快照、文件路径及关窗安全保持正确。该项留待统一界面错误提示的优先级时处理。 [追加检查](../../../samples/step3/codex_r3_shell_check/result.log) · [延期清单](../../DEFERRED.md)

### x64 Release 构建

- 在 Windows 10 22H2 x64、SDK `10.0.404` 上独立运行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64 --no-incremental` 及 `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`，均为 0 警告、0 错误。

### 默认回归与第 2 步契约

- `dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --out-dir samples/step3/codex_r3_default` 通过 `41/41`，含 T40–T42。T33、T35 的模态关窗，T37 的重试释放及再次失败保护，T39 的慢 I/O 与 Dispatcher 响应均通过。 [默认回归日志](../../../samples/step3/codex_r3_default.log)
- 检查录制服务的会话归属、`CreateNew` 独占临时流、单次释放和提交顺序。原生释放失败保留资源并禁止重入，确认释放后才执行无覆盖提交或按失败保留文件。T01–T15、T17–T28 的相应用例均通过。本轮使用 FFmpeg 9.1 逐条复核送审的 T16 双撞名实录。两条 H.264 1920×1080 30 FPS 和 AAC 样本均为 1.500 秒，严格解码退出码均为 0。含真实集成的 `42/42` 为执行者自测，本轮独立核验已有实录样本。 [释放契约](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L781) · [文件提交](../../../src/VideoRecord.App/Services/RecordingFileCommitter.cs#L411) · [样本记录](IMPLEMENTATION.md#第-3-轮vr-core-001-第-3-步复审整改关闭-s3-02s3-04s3-06-2026-12-09)

### 第 2 轮复现工程

- `dotnet run --project samples/step3/codex_r2_review_cases/ReviewCases.csproj -c Release` 退出码 0。排队关窗的开始按钮保持禁用，`Closed` 时仍为会话 1 的 `Idle`。旧定位反馈返回前后的 15 秒关窗提示一致；迟到启动结果返回后路径为空且定位保持禁用。核对了三条观测值。 [复跑日志](../../../samples/step3/codex_r3_r2_replay.log)

### 运行副本哈希与空闲窗口退出

- `VideoRecord_RunCopy` 的 `VideoRecord.App.dll`、`ScreenRecorderLib.dll` 和 `VideoRecord.App.exe` 与本轮构建的 SHA-256 逐项一致。应用 DLL 为 `089A477CA014B1D211D3B4FA1C37F63B440A313BB65AE41441F4BE8EFB8F3157`，录制库 DLL 为 `6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`。
- 独立启动运行副本，等待空闲窗口句柄就绪后发送 `CloseMainWindow()`，返回 `True`，进程退出码 0。操作前后 `VideoRecord.App` 进程数均为 0。

### 行数、差异与实测边界

- 23 个手写工程文件均低于 1000 行，最长为 `MainViewModel.cs` 的 996 行。逐文件检查行尾空白为 0，工作树和暂存区的 `git diff --check` 退出码均为 0。
- T40–T42 和追加检查使用真实 WPF Dispatcher 或录制服务，配合受控后端与延迟。真实原生释放故障、断连 SMB、人工点选原生弹窗强退、无默认播放端点、设备与音画同步及 Windows 11 的实机验收仍待验证。活动区保留第 1 至第 3 轮，更换阶段时先归档已完成阶段。 [延期清单](../../DEFERRED.md) · [归档索引](../INDEX.md)

---

## 第 2 轮独立复审

- **日期与范围**　2026-12-09，`VR-CORE-001` 第 3 步。对照 [设计契约](../../../docs/Design.md#会话与状态) 复核第 1 轮问题、真实 WPF 入口、界面与录制服务的异步结果顺序；应用和测试源码仍在未跟踪工作树中。 [本轮实施](IMPLEMENTATION.md#第-2-轮vr-core-001-第-3-步复审整改关闭-s3-01-至-s3-05-2026-12-09)
- **结论**　`REJECTED`。3 项已关闭，仍有 1 项 P1、2 项 P2。原跨会话停录复用已修复，关窗放行仍可跨越会话边界。

### P1 阻断项

- **`VR-CORE-001-S3-02` `OPEN` — 旧会话排队关窗后，仍能开始新会话并跳过其收尾。** T36 通过，旧停录任务不会再被新会话复用。另一条路径仍然存在：A 收尾后，`CompleteDeferredWindowClose()` 先设全局放行标记、清除关窗挂起状态并重新启用开始，再排队执行 WPF `Close()`。`HandleWindowClosing()` 看到放行标记即返回，跳过对当前会话的检查。独立用真实 `MainWindow`、生产关窗宿主、真实录制服务和受控后端，在开始命令恢复时向同一 Dispatcher 队列放入一次开始按钮操作。观察到开始按钮已启用，`Closed` 发生时服务当前为会话 B，状态为 `Starting`。需要覆盖从批准关闭到实际 `Closed` 的间隙，期间保持开始禁用，并在执行延迟关闭时核对会话和收尾状态。新增真实 WPF 回归，断言已挂起的正常关闭期间无法受理新录制。 [待关闭标记](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L706) · [关闭放行检查](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L483) · [Dispatcher 排队](../../../src/VideoRecord.App/ViewModels/WindowInteractionHost.cs#L220) · [复现日志](../../../samples/step3/codex_r2_review_cases/review.log)

### P2 当前范围内问题

- **`VR-CORE-001-S3-04` `OPEN` — 同一会话迟到的启动结果能恢复已删除的临时路径。** T38 通过，正常释放重试会清空路径。追加受控测试把启动失败结果暂扣，让同一会话先完成释放重试并删除零字节文件。此时服务快照路径和界面路径均为空。旧启动结果返回后，因 `SessionId` 相同而仍被接受，旧路径和“定位文件”按钮恢复。启动和停录结果回写均需尊重同会话更新后的快照，验收覆盖迟到结果返回后空路径、当前错误和定位按钮保持正确。 [启动结果写入](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L255) · [停录结果写入](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L589) · [复现日志](../../../samples/step3/codex_r2_review_cases/review.log)
- **`VR-CORE-001-S3-06` `OPEN` — 迟到的定位文件反馈会覆盖当前关窗提示。** A 的输出被移除后点“定位文件”，后台回退到打开所在目录。等待期间启动 B，并请求关闭，B 进入超过 15 秒的停录等待。此时 A 的后台操作完成，直接赋值 `DetailNotice`，覆盖了继续等待、自动关闭与再次关闭可确认强退的提示。受控实验用 70 ms 阈值触发相同逻辑，`IsClosingPending` 与延迟标记仍为真。验收需让迟到的目录或文件操作反馈遵守当前会话与阶段，保留无竞争时的正常定位、回退及可读错误，并补该交错的 Dispatcher 回归。 [异步文件反馈](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L428) · [关窗提示](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L896) · [复现日志](../../../samples/step3/codex_r2_review_cases/review.log)

### 本轮已关闭

| 问题 | 结论 | 独立复核 |
| --- | --- | --- |
| `VR-CORE-001-S3-01` | `RESOLVED` | 确认框打开期间完成收尾时，选择继续等待直接放行当前 `Closing`。T33、T35 通过。T35 使用真实 WPF 窗口和受控嵌套 Dispatcher 消息循环，仅触发一次 `Closed`。 |
| `VR-CORE-001-S3-03` | `RESOLVED` | 释放重试进入 `CleaningUp` 后禁止重复停录，首次关窗挂起，重复关窗提示真实阶段。T37 的成功与再次失败分支均通过，后者仍保留资源归属并阻止自动关闭。 |
| `VR-CORE-001-S3-05` | `RESOLVED` | 路径检查、建目录和 Explorer 启动已移出 Dispatcher。目录选择的初始路径探测有 200 ms 等待上限。T39 验证目录打开后台受阻时，停录与关窗仍有响应。迟到提示覆盖另见 `S3-06`。 |

### 第 2 轮独立验证与边界

- 实际工作树上执行 x64 Release 解决方案全量构建与应用项目构建，均为 0 警告、0 错误。应用与录制库 DLL 的 SHA-256 均与运行副本一致。默认回归 `38/38`，包含 T35–T39。 [回归日志](../../../samples/step3/codex_r2_default.log)
- Windows 10 22H2 x64 的运行副本空闲窗口经 `CloseMainWindow()` 正常退出，退出码 0，前后同名应用进程数均为 0。使用 FFmpeg 9.1 对本轮送审的两条 T16 撞名样本与一条探针录像执行显式音视频流映射和 `-v error -xerror` 解码，三条均通过，轨道均为 H.264 1920×1080 30 FPS 与 AAC。本轮实录证据来自对送审样本的复核，`39/39` 为执行者实录结果。真实原生释放故障、人工点选原生弹窗强退、断连网络卷与第 4 步设备和系统验收仍未实测。 [实施记录](IMPLEMENTATION.md#第-2-轮vr-core-001-第-3-步复审整改关闭-s3-01-至-s3-05-2026-12-09) · [延期清单](../../DEFERRED.md)
- 三条追加复现在实际生产代码上使用可控调度与后端，运行命令为 `dotnet run --project samples/step3/codex_r2_review_cases/ReviewCases.csproj -c Release`，已重复复现。工作树与暂存区的 `git diff --check` 均通过。另检查 22 个未跟踪手写工程文件，行尾空白为 0，最长文件 966 行。当前活动区共 2 轮。 [复现源码](../../../samples/step3/codex_r2_review_cases/Program.cs) · [复现日志](../../../samples/step3/codex_r2_review_cases/review.log) · [归档索引](../INDEX.md)

### 第 3 轮执行者提示词

```text
读取 CRDocs，仅整改 VR-CORE-001 第 3 步第 2 轮仍为 OPEN 的 S3-02、S3-04、S3-06。优先修复排队关闭期间重新启用开始和放行旧会话关窗的问题。补真实 WPF 回归，覆盖收尾完成到 Closed 之间有开始操作排队。补同一会话的旧启动或停录结果晚于释放重试，以及旧文件定位反馈晚于新会话 15 秒关窗提示的回归。保留第 2 步录制、释放与文件提交契约。执行 x64 Release 构建、默认回归、必要实测、行数及 diff 检查，记录证据和未验证边界至 IMPLEMENTATION.md，把 STATUS.md 更新为 READY_FOR_REVIEW，再交第 3 轮独立复审。活动区即将超过 3 轮时先归档最旧轮次。
```

---

## 第 1 轮独立审核

- **日期与范围**　2026-12-09，`VR-CORE-001` 第 3 步。对照 [开发计划](../../../docs/DevelopmentPlan.md#第-3-步wpf-界面与关窗) 与 [设计契约](../../../docs/Design.md#会话与状态)，检查 WPF 绑定、Dispatcher、共享停录、关窗与错误恢复的真实调用链。工作树从基线 `7fc4a22c5f6cb8521611025ee98f05afa57b1675` 开始，应用与测试源码仍未跟踪，已直接读取和检查这 21 个送审工程文件。
- **结论**　`REJECTED`。本轮发现 2 项 P1、3 项 P2，均为 `OPEN`。

### P1 阻断项

1. **`VR-CORE-001-S3-01` `OPEN` — 确认框期间完成收尾后，选择继续等待会在 WPF `Closing` 内重入关窗。** 首次关闭挂起收尾，重复关闭打开确认框。若收尾在框内完成，选“否”返回后会在外层 `Closing` 返回前调用 `RequestWindowClose()`，其 Dispatcher 同线程分支同步执行 `Window.Close()`。独立复现使用真实 `MainWindow`、真实 WPF 关窗宿主和受控模态消息循环。WPF 在 `Window.VerifyNotClosing()` 抛出未处理的 `InvalidOperationException`，子进程异常结束。现有 T33 只检查假宿主的关窗次数，T34 未覆盖弹窗内完成。验收时让外层关窗事件安全退出或直接放行该次事件，并验证重复关窗与弹窗期间完成后仅发生一次正常 `Closed`，进程退出码为 0。 [生产调用](../../../src/VideoRecord.App/MainWindow.xaml.cs#L187) · [弹窗返回路径](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L712) · [复现日志](../../../samples/step3/codex_r1_review_cases/modal.log)
2. **`VR-CORE-001-S3-02` `OPEN` — 跨会话复用旧停录任务，能在新会话未停录时放行关窗。** 旧会话 A 的后台清理先发布最终快照，界面据此允许开始 B，A 的停录结果仍可未返回。界面的 `_inFlightStopTask` 未按会话区分，B 的关窗复用了 A 的任务。随后 A 的结果又直接覆盖界面的路径与错误，挂起的关闭被错误放行。独立使用真实录制服务、WPF Dispatcher 和受控后端固定交错，观测到 B 为 `Recording`、原生 `Stop()` 调用数为 0、收到 1 次关窗请求且下一次关窗已被放行。验收需使共享任务、异步结果更新及待关闭请求按会话归属，核对启动和停止的迟到结果，并证明 B 只在自己的停录与释放收口后关闭。 [共享任务](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L609) · [旧结果回写](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L641) · [服务发布与返回顺序](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L894) · [复现日志](../../../samples/step3/codex_r1_review_cases/state.log)

### P2 当前范围内问题

1. **`VR-CORE-001-S3-03` `OPEN` — 重试释放期间首次关窗走错阶段，完成后不会自动关闭。** 释放失败后点“重试释放”，服务已转为 `CleaningUp`，快照仍保留 `HasUnreleasedResources=true`。界面优先进入旧故障的强退确认分支，继续显示可重试按钮，也没有登记待关闭。受控复现中首次关窗即弹出“存在未确认释放的原生资源”，选择等待后释放成功，关窗请求数为 0。验收需覆盖重试中首次关窗挂起、重复关窗显示实际释放阶段、重试期间停止按钮禁用、释放完成才自动关闭。再次释放失败时继续保护会话和临时文件。 [服务快照更新](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L914) · [关窗分支](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L549) · [复现日志](../../../samples/step3/codex_r1_review_cases/state.log)
2. **`VR-CORE-001-S3-04` `OPEN` — 清理删除零字节临时文件后，界面仍把旧路径当作可用文件。** 首次原生释放异常时，快照报告暂存路径。重试释放成功并删除零字节临时文件后，快照与停录结果均明确返回空路径，界面在错误态只处理非空值，仍显示已删除的旧路径并启用“定位文件”。独立受控复现已核对快照、结果和磁盘三者。验收需覆盖同一会话从有路径到空路径的快照转换，清除文件显示及定位入口，同时保留可读的错误。 [快照绑定](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L800) · [定位按钮条件](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L349) · [复现日志](../../../samples/step3/codex_r1_review_cases/state.log)
3. **`VR-CORE-001-S3-05` `OPEN` — 打开目录和定位文件会在 WPF 线程同步等待文件系统。** 按钮同步执行 `Directory.Exists`、`Directory.CreateDirectory`、`File.Exists`，打开目录在录制或收尾期间仍可使用。慢卷或失联目录的文件系统调用会占住 Dispatcher，这段时间停止、状态更新和关窗确认都无法处理。目录选择弹窗之前还同步探测初始目录。此项由调用链确认，未实测网络卷阻塞时长。验收需保留打开和定位行为与可读错误，将可能阻塞的路径访问移出 Dispatcher，并用受控慢操作验证停录和关窗仍响应。 [按钮入口](../../../src/VideoRecord.App/MainWindow.xaml.cs#L384) · [目录与文件访问](../../../src/VideoRecord.App/ViewModels/MainViewModel.cs#L471) · [目录选择预探测](../../../src/VideoRecord.App/MainWindow.xaml.cs#L134)

### 独立验证与边界

- Windows 10 专业版 22H2 x64，SDK `10.0.404`。执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64 --no-incremental` 和 `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`，均为 0 警告、0 错误。运行副本与构建目录的 `VideoRecord.App.dll`、`ScreenRecorderLib.dll` SHA-256 分别一致。
- 独立默认回归 `33/33`，包含 T29–T34。T34 使用真实 WPF 窗口、受控录制后端。运行副本独立启动后用 `CloseMainWindow()` 关闭空闲窗口，退出码 0，`VideoRecord.App` 进程数从 0 回到 0。 [默认回归输出目录](../../../samples/step3/codex_r1_default/run_20261209_112147_0148a250_default/)
- 使用 FFmpeg 9.1 对送审的 T16 双撞名录像及运行副本探针录像做独立轨道检查及 `-v error -xerror` 严格音视频解码，三条均为 `1920×1080`、H.264 30 FPS/AAC，解码退出码均为 0。T16 两条均为 `1.500 s`，探针为 `6.016 s`。本轮核验送审录像，未重新采集屏幕，含实录的 `34/34` 归属执行者。 [送审样本与命令](IMPLEMENTATION.md)
- 独立复现工程位于 Git 忽略的 `samples/step3/codex_r1_review_cases/`。运行 `dotnet run --project samples/step3/codex_r1_review_cases/ReviewCases.csproj -c Release` 可查看跨会话与释放重试证据，附加 `-- modal` 单独复现 WPF 关窗异常。真实原生释放异常、原生确认框实际点选强退、无播放端点、设备与音画同步及 Windows 11 实机仍未由本轮验证。 [延期清单](../../DEFERRED.md)
- `git diff --check` 与 `git diff --cached --check` 均通过，另对未跟踪的 21 个手写工程文件逐一检查行尾空白与行数。最高为 `MainViewModel.cs` 970 行，其次是 `ScreenRecordingService.cs` 964 行，均低于 1000 行预警线。活动区为新阶段第 1 轮，上一阶段第 3 至第 5 轮已在归档索引登记。 [归档总索引](../INDEX.md)

### 下一份执行者提示词

```text
读取 CRDocs，仅整改 VR-CORE-001 第 3 步第 1 轮 REVIEW.md 中仍为 OPEN 的 VR-CORE-001-S3-01 至 VR-CORE-001-S3-05。先修复 WPF Closing 重入与跨会话共享停录，保留第 2 步原生释放、临时流归属和提交契约。补回归覆盖真实 WPF Closing 中确认框期间完成后正常退出、旧任务未返回时新会话关窗、释放重试中继续等待、清理后空路径标记，以及慢文件系统时 Dispatcher 仍响应。按项目规则运行 x64 Release 构建、默认回归、必要实测、行数检查与 git diff --check。将命令、证据和未验证边界写入 IMPLEMENTATION.md，更新 STATUS.md 为 READY_FOR_REVIEW，再交独立复审。活动区即将超过 3 轮时先归档最旧轮次。
```
