# 录制模块当前态

- 2026-12-12，`VR-UI-001` 通过第 3 轮 L1 独立复审。`MainWindow.xaml` 直接合并 `Themes/FluentGlassTheme.xaml`，主控、路径与错误横幅处于可滚动主区，底栏独立。`MainWindow.xaml.cs` 记录展开日志实际应用的窗高增量，通过 `StateChanged` 在还原普通窗后补做同步。两项原 P1 已关闭，零增量展开后缩小再最大化还原的窗高变化登记为 `DEF-005`。 [复审记录](../../CRDocs/REVIEW.md#vr-ui-001-r3)
- 2026-12-12，`VR-DESKTOP-001` 随 `VR-UI-001` 同工作树通过独立复审。普通关闭隐藏主窗，托盘恢复或发起真实退出。后台 `Ctrl+R+C` 复用录制按钮的启停流程，托盘退出复用既有关窗与同会话收尾。 [独立复审](../../CRDocs/REVIEW.md#vr-ui-001-r3) · [桌面集成待审快照](../../CRDocs/archive/2026-12-12_VR-DESKTOP-001_图标托盘与全局快捷键/INDEX.md)
- `VR-PKG-001` 在 `lightweight-version` 通过 L1 独立审核，`VR-PKG-001-R3-01` 已关闭。录制技术迁至 `net48` x64，仍固定 ScreenRecorderLib 7.0.1。单 EXE 硬编与软编实测为 1920×1080 H.264/AAC、30 FPS，15 秒及 5 分钟首尾音画偏差均在 `±100 ms` 内。 [轻量基线归档](../../CRDocs/archive/2026-12-10_VR-PKG-001_轻量单文件交付/INDEX.md)
- 核心入口为 `src/VideoRecord.App/Services/IScreenRecordingService.cs` 和 `ScreenRecordingService.cs`。`RecordingSession.cs` 管理会话资源和收尾任务。状态通知在发布时固定订阅者集合，按订阅者过滤版本并在服务锁外调用。窗口经 `MainWindow.xaml.cs`、`ViewModels/MainViewModel.cs` 和 `ViewModels/WindowInteractionHost.cs` 接入状态、目录选择与 Dispatcher。
- `ScreenRecorderLibBackend.cs` 仅接入默认系统播放端点的回环源。使用 `FileMode.CreateNew` 占位的同目录独占流录制，确认原生释放后关闭流再提交。释放异常保留会话与流并阻止新录制，二参数 `File.Move` 保留无覆盖语义。
- 轻量入口 `src/VideoRecord.App/Program.cs` 负责从内嵌资源定位和校验缓存。空请求方允许绑定，有效缓存热复用，损坏缓存关闭校验句柄后以 `MoveFileExW` 原子替换，二次摘要一致后加载。目录版沿用常规 WPF 入口。 [实施记录](../../CRDocs/IMPLEMENTATION.md) · [延期项](../../CRDocs/DEFERRED.md)
