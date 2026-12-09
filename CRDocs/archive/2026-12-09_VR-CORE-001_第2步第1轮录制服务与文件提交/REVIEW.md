# 独立审核记录归档 — VR-CORE-001 第 2 步第 1 轮

## 第 1 轮 · VR-CORE-001 第 2 步 · 2026-12-09

**结论**　`REJECTED`。标准构建、现有 16 项测试及本机成功录制均通过。独立补测复现启动交界处漏收终态、释放失败后仍可开始，以及启动调用在返回任务前同步阻塞调用线程。三项 P1 均属第 2 步服务契约，需整改后再进入第 3 步。

### 分级问题

| ID | 级别 / 状态 | 发现与复核条件 |
| --- | --- | --- |
| `VR-CORE-001-S2-01` | P1 / `OPEN` | **启动确认与终态回调之间有空窗，已失败的会话会被当作录制中。** 受控后端在 `Record()` 返回前依次发出 `Recording` 和 `OnRecordingFailed`。服务首个启动信号已成功，失败回调只写入终态任务；此时对外状态仍为 `Starting`，触发自动清理的条件未满足。随后 `StartAsync` 发布 `Recording` 并返回成功。独立复现 `StartSucceeded=True / State=Recording / DisposeCalls=0`，测试退出前需手动调用停止清理。请在同一同步边界处理已到达的终态与启动确认，补测启动确认紧跟失败或提前完成，确保只收尾一次且对外状态与结果一致。 [启动确认](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L221) · [完成回调](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L505) · [失败回调](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L552) |
| `VR-CORE-001-S2-02` | P1 / `OPEN` | **释放异常后丢失资源所有权，仍允许再次开始。** 清理入口先取走 Recorder 和独占流；一旦 Recorder 的 `Dispose()` 抛异常，服务保留路径并跳过关流，随后仍关闭会话和清空活跃槽位。受控复现得到 `StateAfterStop=Error / Unknown=False / OldStreamStillOpen=True / NextStartSucceeded=True`。原生释放尚未确认时，无法保证旧实例不再写流；同一问题域内，`Flush()` 抛异常也会跳过后续的流 `Dispose()`。请保留失败资源的明确所有者，按释放是否确认决定关流、报告路径及能否重试，避免误提交。补测 Recorder 释放抛出、刷盘失败，以及两者之后的重入与恢复。 [释放与关流](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L698) · [活跃槽位释放](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L843) |
| `VR-CORE-001-S2-03` | P1 / `OPEN` | **启动前半段仍在 WPF Dispatcher 同步执行库调用与文件 I/O。** 窗口从 UI 线程调用 `StartAsync`，服务在第一个 `await` 前解析设备、创建目录、打开独占流、创建 Recorder 并绑定事件。受控后端仅将设备预检延迟 250 ms，方法返回 Task 前实测阻塞约 262 ms；慢磁盘、驱动枚举或库初始化期间，窗口无法处理关窗。设计明确要求这些操作不阻塞 Dispatcher。请将可能阻塞的工作移到后台，保持启动身份和并发停止语义，补测预检或占位被阻塞时调用线程仍可处理停止/关窗。 [窗口调用](../../../src/VideoRecord.App/MainWindow.xaml.cs#L272) · [启动预检与占位](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L123) · [首次后台等待](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L202) |
| `VR-CORE-001-S2-04` | P2 / `OPEN` | **自动化测试删除送审证据。** 测试入口固定使用 `samples/step2/automated_tests/`，每次执行前递归清空整个目录。独立复审首次跑 15 项受控测试时，原 T16 录像和日志随该目录被删除；第二次跑 `--real` 以相同文件名生成了新录像和日志，两份录像均已严格解码。原始 T16 二进制未恢复。请为每次运行使用独立输出目录，支持指定输出位置，保留之前的留证目录；验证默认模式与 `--real` 可先后运行且证据均可复查。 [测试入口](../../../tests/VideoRecord.Tests/Program.cs#L18) |
| `VR-CORE-001-S2-05` | P2 / `OPEN` | **诊断派发仍在会话锁内调用外部委托。** 启动重入拒绝、重复停止和启动中停止分支在持有 `_syncRoot` 时调用 `LogDiagnostic`。未注入 Dispatcher 时会同步进入任意诊断订阅者，即使注入也会在锁内调用外部派发器。若订阅者等待另一线程读取服务状态，会阻塞会话锁。请在锁内仅认领状态与任务，将诊断派发移到锁外，并用可重入或阻塞的订阅者验证状态读取和收尾不受影响。 [启动拒绝](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L84) · [停止认领](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L287) · [诊断派发](../../../src/VideoRecord.App/Services/ScreenRecordingService.cs#L966) |

### 构建、源码和样本

- 分支 `main`，`HEAD` 为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案、应用和测试源码尚未跟踪。工作区、暂存区、基线范围的 `git diff --check` 和 18 个手写工程文件的逐文件空白检查通过。最长 `ScreenRecordingService.cs` 983 行，低于 1000 行预警和 1500 行上限。
- 独立完成 `dotnet build VideoRecord.sln -c Release -p:Platform=x64 --no-incremental` 和 `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`，均为 0 警告、0 错误。默认路径重建得到应用 DLL 哈希前缀 `52512482`；两份 PDB 的 18 个文档按不区分路径大小写比较，源文档校验值一致。使用送审的 `d:\TEmp\VideoRecord\VideoRecord.sln` 路径非增量重建后，DLL 与工程内副本的 SHA-256 均为 `0FA821F7AF694991007D951C3EA42F9132FAA15F1199374CB485831F558B5345`。
- `dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --real` 通过 16/16（15 项受控桩与文件系统验证、1 项真实录制）。本轮重新生成的 T16 两份文件分别为 445,604 和 437,938 字节，均为 1.500 秒、1536×864、H.264 30 FPS/AAC，严格解码退出码 0，无残留临时文件。命名为原名和 `_1`，原生两份日志均含正常收尾和关闭。重新生成的录像和日志已保存在独立的 [复审证据目录](../../../artifacts/step2-review-r1-fdb17e29/t16-review-evidence/)。
- 工程内 FFmpeg/ffprobe 9.1 对留存的构建目录、工程内运行副本两条 6.016 秒 WPF 样本及第 1 步 6.528 秒手动关窗样本复测，均为 1920×1080、H.264 30 FPS/AAC，严格音视频解码退出码 0。第 2 步两条 WPF 日志均记录独占流写入、成功终态、单次后台释放和最终文件路径。
- 三项 P1 来自独立受控测试，复现脚本在工程忽略目录 [artifacts/step2-review-r1-fdb17e29](../../../artifacts/step2-review-r1-fdb17e29/)。完整 WPF 关窗交互仍属第 3 步；无播放端点实机、麦克风排除、音画同步和 Windows 11 验收按 [延期清单](../../DEFERRED.md)。
