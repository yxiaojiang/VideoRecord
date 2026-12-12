# 实施与自测记录（IMPLEMENTATION）

## 第 3 轮　VR-UI-001 抽屉与最大化双向窗高整改交接（2026-12-12）

- **响应意见**　仅处理第 2 轮保留的唯一 `P1 OPEN`（`VR-UI-001-R1-01`），未修改已关闭的 `VR-UI-001-R1-02` 布局，未扩大业务范围。 [第 2 轮复审记录](REVIEW.md#vr-ui-001-r2)
- **修复 `VR-UI-001-R1-01`（双向最大化与最小窗还原日志区）**　在 [MainWindow.xaml.cs](../src/VideoRecord.App/MainWindow.xaml.cs#L150-L154) 订阅 `StateChanged += MainWindow_StateChanged`，并在 [窗高协调区](../src/VideoRecord.App/MainWindow.xaml.cs#L355-L472) 重构为单一状态不变量 `_appliedLogExpandDelta`（记录当前普通窗/还原高度中已叠加的展开增量）+ 统一对齐方法 `SyncNormalWindowHeightForLogDrawer()`：
  - 最大化/最小化期间点击展开或收起均不丢弃 `_appliedLogExpandDelta`，且非普通窗展开时不提前抬高 `MinHeight`，避免还原前篡改普通窗基准高度；
  - 窗口从最大化或最小化切换回 `WindowState.Normal` 时，通过 `DispatcherPriority.Loaded`（低于 `Render`，避免读到旧最大化 `ActualHeight`）补做同步：若处于收起态且 `_appliedLogExpandDelta > 0`，立即撤销原增量恢复展开前高度；若处于展开态且 `_appliedLogExpandDelta == 0`，自动按工作区上限应用展开增量并抬高 `MinHeight = 480` DIP，保证最小窗还原后 `LogBox` 保有充裕可读高度且再次收起时精确还原。
- **补充自动化回归**　在 [Step3ReviewRegressionTests.cs](../tests/VideoRecord.Tests/Step3ReviewRegressionTests.cs#L386-L492) 新增真实 WPF 用例 `T43_VR_UI_001_LogDrawerHeightAndMaximizeRoundTrip_RestoresSymmetricHeightAndVisibleLogBox`，覆盖默认普通窗、近工作区上限、普通窗展开→最大化→收起→还原、最小窗高→最大化→展开→还原（校验 `LogBox.ActualHeight >= 60`）→收起四条路径。

### 本轮构建、发布与实测证据

- **编译与全量回归**：SDK `10.0.404` 执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64` 零警告、零错误；运行含实录测试 `--real` 全量回归 `43/43` 全部通过（含新增 `T43` 与 `T16`）。 [构建日志](../artifacts/vr-ui-001-r3/build.log) · [全量回归日志](../artifacts/vr-ui-001-r3/real.log)
- **刷新单文件发布**：执行 `dotnet build src\VideoRecord.App\VideoRecord.App.csproj -c Release -p:Platform=x64 -p:LightweightPackage=true -t:PublishLightweight` 零警告、零错误，输出目录唯一文件 `VideoRecord.App.exe` 为 `2,051,072` 字节（`< 10,000,000` 字节），SHA-256 为 `2BF6B9214468547521FB34C0F45A3118C0BA664D84ADC684754B60CFFB6C9DCC`。 [发布日志](../artifacts/vr-ui-001-r3/publish.log) · [发布产物](../publish/VideoRecord-Lightweight/VideoRecord.App.exe)
- **空目录实机专项复测（125% DPI）**：将上述发布 EXE 单独复制到空目录运行 UIAutomation 验证：
  - 默认普通窗：`975×500 → 975×744 → 975×500 px`；
  - 近工作区上限：`975×890 → 975×980 → 975×890 px`；
  - 反向最大化（展开→最大化→最大化时收起→还原）：`975×500 → 975×744 → 1938×1048 → 还原 975×500 px`；
  - 正向默认窗最大化（最大化→展开→还原→收起）：`975×500 → 最大化展开 → 还原 975×744 px`（`LogBoxHeight = 263 px`）`→ 收起 975×500 px`；
  - 正向最小窗高最大化（`800×438 px`→最大化→展开→还原→收起）：还原后 `800×682 px`（`LogBoxHeight = 201 px`，日志全文清晰可读），再收起恢复 `800×438 px`；
  - 实机按钮启停生成 `Record_20261212_161215.mp4`（`574,852` 字节）。 [R3 实测日志](../artifacts/vr-ui-001-r3/verify-r3.log) · [最小窗高还原展开截图](../artifacts/vr-ui-001-r3/min-restored-expanded.png)
- **代码门禁**：工作树与暂存区 `git diff --check` 均退出码 `0`；精确物理行数（`File.ReadAllLines`）：`MainWindow.xaml` 483 行、`MainWindow.xaml.cs` 758 行、`FluentGlassTheme.xaml` 383 行、`MainViewModel.cs` 1009 行（未改动，维持千行维护预警）、`Step3ReviewRegressionTests.cs` 603 行，全工程手写源码均低于 1500 行硬上限。
- **未验证边界**：Windows 10 22H2 x64（125% DPI）、Framework 4.8.1、单显示器与单交互实例；原始 Framework 4.8、Windows 11 与既有硬件项沿用项目延期边界。 [延期清单](DEFERRED.md)

## 第 2 轮　VR-UI-001 整改与复测交接（2026-12-12）

- **响应意见**　仅处理第 1 轮两项 `P1 OPEN`（`VR-UI-001-R1-01`、`VR-UI-001-R1-02`），未扩大业务范围。 [第 1 轮审核记录](REVIEW.md#阻断问题)
- **修复 `VR-UI-001-R1-01`（抽屉窗高对称还原）**　在 [MainWindow.xaml.cs](../src/VideoRecord.App/MainWindow.xaml.cs#L353-L420) 新增 `_appliedLogExpandDelta` 字段，仅在普通窗口展开时记录实际生效的增高差值（并确保 `maxHeight` 不小于展开前 `beforeHeight`）；收起时无论是否经过最大化切换或接近工作区上限，仅反向撤销 `_appliedLogExpandDelta` 并始终复位 `MinHeight = CollapsedMinWindowHeight`（`350` DIP）。
- **修复 `VR-UI-001-R1-02`（错误横幅可读性与底栏可达性）**　在 [MainWindow.xaml](../src/VideoRecord.App/MainWindow.xaml#L42-L388) 中调整默认窗口高为 `400` DIP（`MinHeight = 350` DIP），将主控卡、路径卡与 `NoticeBanner` 放入第 0 行 `MainScrollViewer`（内边距 `6,2,6,4` 避免裁剪阴影），将 `LogToggleButton`、`EnvInfoText` 与 `LicenseButton` 固定到第 1 行底栏（置于滚动区外，确保任何有效窗高下均处于窗口底边之内）；并在探针模式下将 `MainContentRow.Height` 设为 `Auto` 以免挤压 `CanvasRow`。

### 本轮构建、发布与实测证据

- **编译与全量回归**：SDK `10.0.404` 执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64` 零警告、零错误；运行含实录测试 `--real` 回归 `42/42` 全部通过（含 `T16` 与 `T34`/`T35`/`T40`）。 [构建日志](../artifacts/vr-ui-001-r2/build.log) · [全量回归日志](../artifacts/vr-ui-001-r2/real.log)
- **刷新单文件发布**：执行 `dotnet build src\VideoRecord.App\VideoRecord.App.csproj -c Release -p:Platform=x64 -p:LightweightPackage=true -t:PublishLightweight` 成功刷新，输出目录唯一文件 `VideoRecord.App.exe` 为 `2,050,560` 字节（`< 10,000,000` 字节），SHA-256 为 `ADAC5FA2D2CA788685EC04289AB576659D35975CF4BCF7416DBEE94093113201`。 [发布日志](../artifacts/vr-ui-001-r2/publish.log) · [发布产物](../publish/VideoRecord-Lightweight/VideoRecord.App.exe)
- **空目录实机专项复测（125% DPI）**：将上述发布 EXE 单独复制到空目录运行 UIAutomation 验证：
  - `VR-UI-001-R1-01`：默认普通窗 `500 → 744 → 500 px`；拉高至近工作区上限 `890 → 980 → 890 px`；默认窗最大化并展开（`1048 px`）后还原（`500 px`）再收起保持 `500 px`；实机按钮启停生成 `Record_20261212_143000.mp4`（`1,193,275` 字节）。
  - `VR-UI-001-R1-02`：输出目录指向超长同名 `.txt` 文件并触发真实启动报错，默认窗高下 `WinBottom=765`、`LogBottom=739`、`LicBottom=737`，错误原因完整可读；缩至最小普通窗高 `800×438 px` 下 `WinBottom=703`、`LogBottom=677`、`LicBottom=675`，`MainScrollViewer` 可纵向滚动至 `100%` 读完全文，且错误态下点击 `LogToggleButton` 可正常展开 `LogBox`。 [R2 实测日志](../artifacts/vr-ui-001-r2/verify-r2.log) · [默认高度报错渲染](../artifacts/vr-ui-001-r2/render-error-default.png) · [最小高度滚动渲染](../artifacts/vr-ui-001-r2/render-error-minheight-scrolled.png)
- **代码门禁**：`git diff --check` 退出码 `0`；精确物理行数（`File.ReadAllLines`）：`MainWindow.xaml` 483 行、`MainWindow.xaml.cs` 699 行、`FluentGlassTheme.xaml` 383 行、`MainViewModel.cs` 1009 行（未改动，维持原有千行维护预警，全工程手写源码均低于 1500 行硬上限）。

## 第 1 轮　VR-UI-001 主界面「微光磨砂」视觉与布局重构（2026-12-12）

- **等级与基线**　`L1（轻量级）`，`lightweight-version` 工作树基于 `f3c8257`（含未合入的 `VR-DESKTOP-001` 桌面集成代码，原待审快照已按任务切换规则归档）。 [实施方案](../PlanDocs/VR-UI-001/R1-PROPOSAL.md) · [VR-DESKTOP-001 归档](archive/2026-12-12_VR-DESKTOP-001_图标托盘与全局快捷键/INDEX.md)
- **主题字典**　新增纯原生 WPF 资源字典，集中管理冰蓝/珊瑚微光背景渐变、半透明磨砂卡片、高对比聚焦环、珊瑚红主录制渐变按钮、深色停止/重试按钮、磨砂次级按钮、带 `PART_ContentHost` 的只读路径槽与日志折叠开关模板。 [微光磨砂主题](../src/VideoRecord.App/Themes/FluentGlassTheme.xaml)
- **窗口与交互**　重构 `MainWindow.xaml` 布局为微光氛围层、主控卡片（保留状态区 A 款图标，增加 `Ctrl+R+C` 提示胶囊、动态状态徽章与深色时间码胶囊）、路径与输出卡片、提醒横幅、底部日志开关/环境摘要/许可信息条及默认折叠且支持自动换行的日志抽屉；全量保留 12 项主界面核心 `AutomationId`、`MotionCanvasBorder` 探针画布及 `MainViewModel` 零侵入契约。XAML 使用枚举字符串触发器替代本地 `clr-namespace` 静态引用，避免触发 `_wpftmp.csproj` 导致 `RecorderPayloadHash` 解析顺序冲突。 [主窗口 XAML](../src/VideoRecord.App/MainWindow.xaml) · [主窗口代码](../src/VideoRecord.App/MainWindow.xaml.cs)
- **窗高协调**　在 `MainWindow.xaml.cs` 新增 `LogToggleButton_Checked` / `LogToggleButton_Unchecked`，在普通窗口状态下先读取当前 `ActualHeight` 再调整 `MinHeight` 与增量（`195` DIP），确保折叠态与展开态对称回缩。

### 构建与运行证据

- 使用 SDK `10.0.404` 执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64`，零警告、零错误；运行默认回归测试 `41/41` 全部通过（含 `T34`/`T35`/`T40` 真实 WPF `MainWindow` 绑定与关窗测试）。 [构建日志](../artifacts/vr-ui-001/build.log) · [默认回归日志](../artifacts/vr-ui-001/default.log)
- 执行 `dotnet build src\VideoRecord.App\VideoRecord.App.csproj -c Release -p:Platform=x64 -p:LightweightPackage=true`，零警告、零错误，生成轻量单文件 `VideoRecord.App.exe`（`2,050,560` 字节，严格小于 `10,000,000` 字节；SHA-256 `629AA0E3AE8BC61C0F4F637D3076EC01B2F0F1788A9ED3E6002C0670B287EAE7`）。 [轻量构建日志](../artifacts/vr-ui-001/lightweight-build.log)
- 渲染主窗口默认折叠态与展开日志态位图并人工核查排版与对比度；另将上述单文件 EXE 单独复制到空目录运行实机 UIAutomation 与录制验证：12 项核心 `AutomationId` 全部存在，125% DPI 下窗体尺寸为 `975×444` → 展开日志 `975×688` → 收起 `975×444`，点击「开始录制」与「停止录制」成功生成 `Record_20261212_141346.mp4`（`1,429,168` 字节）。 [折叠态渲染](../artifacts/vr-ui-001/render-collapsed.png) · [展开态渲染](../artifacts/vr-ui-001/render-expanded.png) · [实机 UI 验证日志](../artifacts/vr-ui-001/ui-verify.log)
- 行数与空白检查：`git diff --check` 退出码 `0`；`MainWindow.xaml` 479 行、`MainWindow.xaml.cs` 673 行、`FluentGlassTheme.xaml` 383 行、`MainViewModel.cs` 975 行，均低于 1000 行预警与 1500 行硬上限。

### 证据边界与未完成项

- 执行 `PublishLightweight` 目标覆盖 `publish/VideoRecord-Lightweight/VideoRecord.App.exe` 时，因本机后台仍有用户此前启动的旧版托盘实例（PID `28124`）占用目标文件，MSBuild 报 `MSB3231` 拒绝访问；未强杀用户进程，待用户退出旧托盘实例后重新执行 `PublishLightweight` 即可刷新发布目录。
- 本轮未重跑 `--real` 全量测试集（含 `T16`）与 FFmpeg 轨道解码，仅完成空目录 UI 按钮启停生成 MP4 文件长度非空核验；Windows 11、原始 Framework 4.8 等环境沿用项目既有延期边界。 [延期清单](DEFERRED.md)
