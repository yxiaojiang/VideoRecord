# VR-UI-001 第 1 轮方案

- **Review Tier**　`L1（轻量级）`
- **执行依据**　2026-12-12 用户在 6 套方案中选定「微光磨砂（Fluent Glass）」风格，并要求按 `Rules.md` 进入正式方案与代码实施；实施自测完成后走 `CRDocs` 送审。

## 要决定的问题

当前 `MainWindow.xaml` 使用默认 Aero2 控件外观、主次按钮缺少层级、未提示全局快捷键 `Ctrl+R+C` 且运行日志长期占据下半屏。需要在不引入第三方 UI 依赖、不突破单文件体积红线且保持既有自动化与录屏契约的前提下，将主界面重构为「微光磨砂（Fluent Glass）」风格。

## 建议决定

- **纯原生 XAML 资源字典实现微光磨砂**：新建 `src/VideoRecord.App/Themes/FluentGlassTheme.xaml` 集中定义颜色画刷、圆角玻璃卡片样式、聚焦环、渐变按钮、深色时间码胶囊与只读路径框模板，并由 `MainWindow.xaml` 直接合并引用，确保不依赖 `App.xaml` 启动路径，直接构造 `MainWindow` 的受控单测可零异常加载。
- **主控层级与状态语义强化**：保留传统原生窗口标题栏以兼顾 `VR-DESKTOP-001` 左上角/任务栏图标与 PerMonitorV2 缩放；客户区采用冰蓝与珊瑚光晕背景衬托半透明磨砂卡片，突出珊瑚红「开始录制」主按钮与深色液晶感计时胶囊，补充 `Ctrl+R+C` 快捷键提示徽章，阶段徽章随 `CurrentState`/`HasError` 自动切换语义配色。
- **运行日志默认折叠并维持原有契约**：将「运行日志」改为默认折叠的抽屉区（普通模式点击展开/收起同步调整窗高，探针全屏与最大化模式保持自适应）；全量保留既有 `x:Name`、`AutomationProperties.AutomationId`、`Assets/VideoRecord.ico` 状态区图标、探针画布 `MotionCanvasBorder` 及 `MainViewModel`（不向已达千行预警的 `MainViewModel.cs` 追加业务逻辑）。

## 证据

- `MainWindow.xaml` 当前仅使用默认控件样式，主控/目录按钮视觉权重相近，且 `LogBox` 固定占用 `Height="*"` 区域。
- `tests/VideoRecord.Tests/Step3UiAndCloseTests.cs` 的 `T34`/`T35` 在控制台 STA 线程中直接 `new MainWindow(...)`，不经过 `App.xaml` 启动。
- `ProjectMemory.md` 与 `Rules.md` 规定轻量版为 `net48` x64 WPF、零冗余第三方依赖且单 EXE 须严格小于 `10,000,000` 字节。

## 未核实

新版界面在高 DPI 缩放下的实际视觉效果、空目录单 EXE 实机展示与交互启停录制需在实施后于本机 Windows 实测截图核验。

## 建议顺序

1. 留档 `VR-UI-001` 提案与决定，并将 `CRDocs` 中上一轮未审结的 `VR-DESKTOP-001` 快照按规则归档后建立本轮活动记录。
2. 新建 `Themes/FluentGlassTheme.xaml` 并重构 `MainWindow.xaml` 与 `MainWindow.xaml.cs`（仅增补日志抽屉展开/收起窗高协调）。
3. 运行 Release x64 构建、默认 `41/41` 回归、`PublishLightweight` 单文件发布及空目录实机 UI/录制验证，核验单 EXE 体积、所有交互控件与 `git diff --check`，回写 `CRDocs` 送审。

## 明确不做

不引入任何第三方 WPF 皮肤包；不改动录屏服务、状态机、托盘、快捷键与 `MainViewModel` 业务契约；不替换系统 `WindowChrome` 自绘标题栏。

## 对上一轮审核的处理

无。
