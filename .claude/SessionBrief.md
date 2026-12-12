# SessionBrief — VideoRecord

- **更新日期**　2026-12-12
- **当前状态**　`IDLE`（`lightweight-version`）。`VR-UI-001`（含并审 `VR-DESKTOP-001`）已通过第 3 轮 L1 独立复审（`APPROVED`），代码与交接已提交（`f17030f`），三轮审核记录已完整归档，保留 `DEF-001`–`DEF-005` 延期清单。 [计划](Plan.md) · [最新归档](../CRDocs/archive/2026-12-12_VR-UI-001_微光磨砂主界面与日志抽屉/INDEX.md) · [延期清单](../CRDocs/DEFERRED.md)

## 产品基线

`main` 和 `v1.0.0` 保留 .NET 10 MVP。轻量分支 `lightweight-version` 固定 SDK `10.0.404`、`net48` x64 WPF、C# `12.0`、Framework 参考包 `1.0.3` 和 ScreenRecorderLib `7.0.1`。录制默认使用主屏及默认系统播放端点回环，目标为 H.264/AAC、30 FPS。临时文件同目录独占，收尾释放后无覆盖提交。轻量单 EXE 启动时解析内嵌录制库，按完整 SHA-256 定位缓存，坏缓存原子替换后重新核验。 [录制模块](contexts/recording.md) · [轻量基线](../CRDocs/archive/2026-12-10_VR-PKG-001_轻量单文件交付/INDEX.md)

## 桌面与界面契约

窗口左上角、应用状态区、任务栏、托盘及 EXE 共用 A「极简取景」九尺寸 ICO；普通关窗隐藏到托盘并保持录制，托盘双击或右键打开恢复，右键退出走按会话清理与无覆盖提交；后台 Raw Input 识别 `Ctrl+R+C` 切换录制。界面采用纯原生 XAML 资源字典 `Themes/FluentGlassTheme.xaml` 实现「微光磨砂」风格：保留标题栏、全部 14 个基线 `AutomationId`、`MotionCanvasBorder` 探针画布及 `MainViewModel` 契约（`1009` 行，维持千行维护预警）。主控卡、路径卡与 `NoticeBanner` 置于第 0 行 `MainScrollViewer` 中，`LogToggleButton`、`EnvInfoText` 与 `LicenseButton` 固定在第 1 行底栏且不被长错误横幅挤出窗口。日志抽屉默认折叠，通过 `_appliedLogExpandDelta` 与 `StateChanged` 延迟对齐方法 `SyncNormalWindowHeightForLogDrawer()` 保证普通窗、近上限与双向最大化/最小化切换均对称还原，且最小窗高还原展开后保有可读日志区。 [界面主题](../src/VideoRecord.App/Themes/FluentGlassTheme.xaml) · [主窗口代码](../src/VideoRecord.App/MainWindow.xaml.cs)

## 交付件与未闭环边界

本机 Windows 10 22H2 x64（125% DPI）、Framework 4.8.1。Release x64 构建零警告、零错误，含实录 `--real` 回归 `43/43` 通过（含 `T43` 与 `T16`）。唯一发布件 `publish/VideoRecord-Lightweight/VideoRecord.App.exe` 长 `2,051,072` 字节，SHA-256 `2BF6B9214468547521FB34C0F45A3118C0BA664D84ADC684754B60CFFB6C9DCC`，空目录界面、桌面路径、探针及录制样本双轨严格解码均通过。延期边界保持 `DEF-001`–`DEF-005`（其中 `DEF-005` 为限高处零增量展开后手动缩窗再最大化还原触发重增高的 P2 项，以及 Windows 11、原始 Framework 4.8 与双播放端点等既有硬件边界）。 [延期清单](../CRDocs/DEFERRED.md)
