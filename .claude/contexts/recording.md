# 录制模块当前态

- 2026-12-10，`VR-PKG-001` 在 `lightweight-version` 通过 L1 独立审核，`VR-PKG-001-R3-01` 已关闭。录制技术迁至 `net48` x64，仍固定 ScreenRecorderLib 7.0.1。独立构建后的目录版默认回归 `41/41`、含实录 `42/42`。单 EXE 硬编与软编均实测为 1920×1080 H.264/AAC、30 FPS，15 秒及 5 分钟首尾音画偏差均在 `±100 ms` 内。 [独立审核](../../CRDocs/REVIEW.md) · [实施证据](../../CRDocs/IMPLEMENTATION.md)
- 核心入口为 `src/VideoRecord.App/Services/IScreenRecordingService.cs` 和 `ScreenRecordingService.cs`。`RecordingSession.cs` 管理会话资源和收尾任务。状态通知在发布时固定订阅者集合，按订阅者过滤版本并在服务锁外调用。窗口经 `MainWindow.xaml.cs`、`ViewModels/MainViewModel.cs` 和 `ViewModels/WindowInteractionHost.cs` 接入状态、目录选择与 Dispatcher。
- `ScreenRecorderLibBackend.cs` 仅接入默认系统播放端点的回环源。使用 `FileMode.CreateNew` 占位的同目录独占流录制，确认原生释放后关闭流再提交。释放异常保留会话与流并阻止新录制，二参数 `File.Move` 保留无覆盖语义。
- 轻量入口 `src/VideoRecord.App/Program.cs` 负责从内嵌资源定位和校验缓存。空请求方允许绑定，有效缓存热复用，损坏缓存关闭校验句柄后以 `MoveFileExW` 原子替换，二次摘要一致后加载。目录版沿用常规 WPF 入口。 [实施记录](../../CRDocs/IMPLEMENTATION.md) · [延期项](../../CRDocs/DEFERRED.md)
