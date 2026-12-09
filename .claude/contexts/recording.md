# 录制模块当前态

- 2026-12-09，`VR-CORE-001` 第 3 步“WPF 界面与关窗”第 3 轮独立复审为 `APPROVED`。关窗与停录按会话共享收尾任务，排队关闭期间禁用新录制，实际关闭前复核会话及资源。迟到的启停结果尊重当前快照，异步目录和文件定位反馈保留当前关窗与停录提示。 [第 3 步终审](../../CRDocs/REVIEW.md#第-3-轮独立复审)
- 核心入口为 `src/VideoRecord.App/Services/IScreenRecordingService.cs` 与 `ScreenRecordingService.cs`。单次录制会话的资源、收尾任务与状态广播由 `RecordingSession.cs` 管理。广播在发布时固定订阅者集合，按订阅者过滤版本并在服务锁外调用。窗口通过 `MainWindow.xaml.cs`、`ViewModels/MainViewModel.cs` 和 `ViewModels/WindowInteractionHost.cs` 接入状态与 Dispatcher。
- `ScreenRecorderLibBackend.cs` 使用流重载写入同目录 `FileMode.CreateNew` 独占流。确认原生释放后才关闭流并由 `RecordingFileCommitter.cs` 处理结果。释放异常保留会话和流并阻止新录制，重试若仍无法确认释放则继续持有资源。 [第 2 步终审归档](../../CRDocs/archive/2026-12-09_VR-CORE-001_第2步第3至5轮复审与终审/INDEX.md)
- 本轮默认回归 `41/41`，上一轮三个交错复现均通过。独立复核两条 T16 送审实录的严格解码，运行副本空闲窗口正常退出且无残留进程。真实原生释放故障、断连网络卷、人工点选强退、设备和音画同步、Windows 11 待验。P2 `DEF-004` 记录终态录制错误横幅可能被同会话迟到的目录操作错误覆盖。 [延期清单](../../CRDocs/DEFERRED.md)
- 进入第 4 步前先归档第 3 步全部三轮活动记录并更新索引。 [当前计划](../Plan.md) · [归档索引](../../CRDocs/archive/INDEX.md)
