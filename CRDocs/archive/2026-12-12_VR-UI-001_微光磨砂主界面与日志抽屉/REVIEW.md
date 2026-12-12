# 独立审核记录（REVIEW）

<a id="vr-ui-001-r3"></a>

## 第 3 轮　VR-UI-001 独立复审（2026-12-12）

**结论**　`APPROVED`，`L1（轻量级）`，`lightweight-version` 工作树基于 `f3c8257`，含并审的 `VR-DESKTOP-001`。两项首轮 P1 均已关闭，另登记一项可恢复的窗高变化为 P2 延期。当前共三轮。 [当前状态](STATUS.md) · [实施记录](IMPLEMENTATION.md)

| ID | 级别与状态 | 独立复核结论 |
| --- | --- | --- |
| `VR-UI-001-R1-01` | `P1` · `RESOLVED` | 普通窗 `500→744→500 px`，近工作区上限 `890→980→890 px`。先展开、最大化后收起再还原，回到原 `500 px`。先最大化再展开，回普通窗为 `744 px`，收起回 `500 px`。最小普通窗最大化展开后还原至 `682 px`，日志区可视高 `201 px`，收起回 `438 px`。先展开再最小化、还原保持 `744 px`，收起回 `500 px`。源码保留非普通窗口期间的增量，在还原后由 `StateChanged` 排队执行同步。 [窗高逻辑](../src/VideoRecord.App/MainWindow.xaml.cs#L364) · [复测日志](../artifacts/vr-ui-001-review-r3/drawer.log) · [最小窗还原截图](../artifacts/vr-ui-001-review-r3/run-99b0fea2/min-restored-expanded.png) |
| `VR-UI-001-R1-02` | `P1` · `RESOLVED` | 继续使用同名文件占用输出目录触发真实预检错误。默认 `975×500 px` 和最小 `800×438 px` 下底栏均可见，最小窗能滚到末尾读完错误，并能打开许可弹窗与运行日志。 [错误态复测](../artifacts/vr-ui-001-review-r3/error-ui.log) |
| `VR-UI-001-R3-01` | `P2` · `DEFERRED` | 普通窗在上限 `980 px` 打开日志，本次展开增量为 `0`。维持展开，手动缩到 `700 px`，最大化再直接还原会增到 `944 px`，收起日志可回到 `700 px`。同步方法将增量为零视为尚待展开，重新应用增量。日志仍可读，正常启停与本轮验收路径通过。 [窗高逻辑](../src/VideoRecord.App/MainWindow.xaml.cs#L443) · [复测日志](../artifacts/vr-ui-001-review-r3/drawer.log) · [延期条件](DEFERRED.md) |

### 第 3 轮独立证据

- **发布与构建**　送审目录仅含 `VideoRecord.App.exe`，`2,051,072` 字节，低于 `10,000,000` 字节。SHA-256 `2BF6B9214468547521FB34C0F45A3118C0BA664D84ADC684754B60CFFB6C9DCC` 与执行者和独立实测的空目录副本相符。按执行者的 `d:` 工程路径重建，轻量输出摘要一致。Release x64 解决方案和轻量重建均为零构建警告、零错误。 [摘要核验](../artifacts/vr-ui-001-review-r3/sha256-rebuild-d.log) · [轻量重建](../artifacts/vr-ui-001-review-r3/lightweight-rebuild-d.log) · [发布件](../publish/VideoRecord-Lightweight/VideoRecord.App.exe)
- **回归与媒体**　独立 `--real` 回归 `43/43`。`T43` 使用真实 WPF 窗口与测试录制后端验证四条窗高路径，`T16` 为真实录制。工作树和暂存区 `git diff --check` 均通过，手写源码低于 1500 行硬上限。空目录副本实测按钮启停，独立样本及执行者样本均通过 H.264 `1920×1080`、`30 FPS` 与 AAC 双轨严格解码。 [回归日志](../artifacts/vr-ui-001-review-r3/real.log) · [空目录实录](../artifacts/vr-ui-001-review-r3/drawer.log) · [执行者原片核验](../artifacts/vr-ui-001-review-r3/executor-media.log)
- **并审桌面与探针**　同摘要空目录副本复测 A 款图标、关窗隐藏、托盘菜单恢复、后台 `Ctrl+R+C` 启停和长按去重。录制中关窗仍录制，托盘退出完成提交且返回 `0`。两条桌面原片与自动退出探针原片均通过严格解码。 [桌面实测](../artifacts/vr-ui-001-review-r3/desktop-retry.log) · [探针实测](../artifacts/vr-ui-001-review-r3/probe-result.log)

**验证边界**　Windows 10 22H2 x64、125% DPI、Framework 4.8.1、单显示器和单交互实例。原始 Framework 4.8、Windows 11 和既有硬件组合沿用此前验证边界。 [延期清单](DEFERRED.md)

<a id="vr-ui-001-r2"></a>

## 第 2 轮　VR-UI-001 整改复审（2026-12-12）

**结论**　`REJECTED`，`L1（轻量级）`，`lightweight-version` 工作树基于 `f3c8257`。首轮错误详情与底栏问题已关闭。普通窗展开日志后，在最大化时收起再还原，仍无法恢复展开前的窗高，保留 `VR-UI-001-R1-01` 为唯一 P1。 [当前状态](STATUS.md) · [整改交接](IMPLEMENTATION.md)

| ID | 级别与状态 | 独立复核与验收条件 |
| --- | --- | --- |
| `VR-UI-001-R1-01` | `P1` · `OPEN` | 刷新 EXE 在 125% DPI 下通过默认 `500→744→500 px`、近工作区上限 `890→980→890 px`，以及最大化后展开、还原后收起 `500→1048→500→500 px`。反向顺序仍失败。普通窗口 `500 px` 展开到 `744 px`，再最大化到 `1048 px`，在最大化时收起后还原为 `744 px`，比展开前高 `244 px`。`Unchecked` 先清零 `_appliedLogExpandDelta`，再因窗口仍最大化提前返回，普通窗的恢复高度未被校正。另从 `438 px` 最小窗高最大化后展开再还原，开关仍为展开态，但 `LogBox` 无可视区域。复审须在两个最大化切换方向中核实，收起时恢复普通窗展开前的高度，展开状态还原后应保有可读日志区，并保留默认与近工作区上限路径的对称性。 [窗高处理](../src/VideoRecord.App/MainWindow.xaml.cs#L362) · [窗高复测](../artifacts/vr-ui-001-review-r2/drawer.log) · [最小窗还原截图](../artifacts/vr-ui-001-review-r2/run-62be951d/min-restored-expanded.png) |
| `VR-UI-001-R1-02` | `P1` · `RESOLVED` | 复用同名文件占用输出目录的真实预检故障。默认 `975×500 px` 与最小 `800×438 px` 下，日志开关与许可入口底边均在窗口内。最小窗纵向滚动到 `100%` 后，完整三行错误与路径位于滚动区的可视范围内。实际打开许可弹窗并关闭，随后展开日志确认 `LogBox` 可读，收起恢复 `438 px`。源码中长横幅归入可滚动主区，底栏独占外部行。 [主窗口布局](../src/VideoRecord.App/MainWindow.xaml#L40) · [错误态复测](../artifacts/vr-ui-001-review-r2/error-ui.log) · [最小窗错误截图](../artifacts/vr-ui-001-review-r2/run-52594671/minimum-error.png) |

### 第 2 轮独立证据

- **发布件**　`publish/VideoRecord-Lightweight/` 只有 `VideoRecord.App.exe`，`2,050,560` 字节，满足 `< 10,000,000` 字节。复核过程中发布目标重建了原发布目录，文件重建前后 SHA-256 均为 `ADAC5FA2D2CA788685EC04289AB576659D35975CF4BCF7416DBEE94093113201`。该摘要同时与独立轻量 `Rebuild` 结果、执行者两份空目录副本和独立实测副本相符。执行者原片与本轮独立按钮启停生成的 `611,882` 字节原片均通过 H.264/AAC 双轨严格解码。 [SHA-256 核验](../artifacts/vr-ui-001-review-r2/sha256.log) · [轻量重建日志](../artifacts/vr-ui-001-review-r2/lightweight-rebuild.log) · [空目录实录](../artifacts/vr-ui-001-review-r2/drawer.log) · [发布件](../publish/VideoRecord-Lightweight/VideoRecord.App.exe)
- **源码与回归**　与基线比对保留 14 个 `AutomationId`，另有新日志开关。独立启动发布件检出 12 项常用入口。探针模式保留独立星号画布行。Release x64 构建零警告、零错误，`--real` 回归 `42/42` 通过。工作树和暂存区 `git diff --check` 通过，手写源码均低于 1500 行。 [主窗口](../src/VideoRecord.App/MainWindow.xaml) · [构建日志](../artifacts/vr-ui-001-review-r2/build.log) · [回归日志](../artifacts/vr-ui-001-review-r2/real.log)
- **并审桌面与探针**　使用同摘要发布件的空目录副本，复核 A 款图标、关窗隐藏、托盘菜单恢复、后台组合键启停和长按去重。录制中普通关窗持续录制，托盘菜单退出完成提交并返回 `0`。桌面两条原片和自动退出探针原片均严格解码通过。 [桌面实测](../artifacts/vr-ui-001-review-r2/desktop-retry.log) · [探针实测](../artifacts/vr-ui-001-review-r2/probe-result.log)

**验证边界**　Windows 10 22H2 x64、125% DPI、Framework 4.8.1、单显示器与单交互实例。原始 Framework 4.8、Windows 11 与既有硬件组合沿用此前的验证边界。 [延期清单](DEFERRED.md)

## 第 1 轮　VR-UI-001 与 VR-DESKTOP-001 并审（2026-12-12）

**结论**　`REJECTED`，`L1（轻量级）`，基于 `lightweight-version` 的 `f3c8257` 工作树。`VR-UI-001` 有两项 P1，分别影响日志抽屉的窗高恢复和出错时的界面可达性。并审的 `VR-DESKTOP-001` 桌面路径独立复测通过，本轮未发现桌面集成的 P0/P1。 [当前状态](STATUS.md) · [VR-UI-001 方案](../PlanDocs/VR-UI-001/R1-PROPOSAL.md) · [VR-DESKTOP-001 待审快照](archive/2026-12-12_VR-DESKTOP-001_图标托盘与全局快捷键/INDEX.md)

### 阻断问题

| ID | 级别与状态 | 独立复现与影响 | 复审条件 |
| --- | --- | --- | --- |
| `VR-UI-001-R1-01` | `P1` · `OPEN` | 在 125% DPI 下把普通窗口拉高到 `890 px`，点击运行日志展开到 `980 px`，收起后变为 `736 px`，丢失了用户设定的 `154 px`。另从默认 `444 px` 最大化后展开、还原并收起，窗口变为 `406 px`。展开时受工作区限高或跳过增高，收起时仍固定减去 `195 DIP`，违反普通窗口对称调节约定。 [窗高处理](../src/VideoRecord.App/MainWindow.xaml.cs#L360) · [复现日志](../artifacts/vr-ui-001-review-r1/drawer-resize.log) | 在默认普通窗、接近工作区上限的普通窗、最大化切换后还原三条路径中核实。收起应反向撤销实际应用的展开增量，并保持与当前抽屉状态对应的最小窗高。 |
| `VR-UI-001-R1-02` | `P1` · `OPEN` | 默认 `975×444 px` 折叠窗口，使用 `--manual-output-dir` 指向已存在的同名文件，再点击开始录制，真实预检返回输出路径错误。可换行的错误横幅位于底栏上方，固定窗高且没有纵向滚动出口，横幅末尾被截断，日志开关和许可入口整体落在窗口底边之外。屏幕坐标中窗口底边为 `737 px`，两个入口顶边分别为 `747 px`、`748 px`。 [窗口布局](../src/VideoRecord.App/MainWindow.xaml#L357) · [复现日志](../artifacts/vr-ui-001-review-r1/banner-layout.log) · [实测截图](../artifacts/vr-ui-001-review-r1/ui-error-default-height.png) | 在默认与最小普通窗高下复测可换行的输出目录错误，确保能读到完整原因，并能操作日志和许可入口。 |

### 独立核验

- **源码与主题**　核对 `f3c8257` 至当前工作树的 diff 和新增文件。窗口直接合并原生 WPF 主题字典，保留标题栏、探针画布和基线全部 14 个 `AutomationId`，新增 `LogToggleButton`。只读路径槽保留 `PART_ContentHost`。托盘和 Raw Input 在普通启动中挂接，快捷键复用界面启停入口，托盘真实退出复用按会话收尾。实数核对 `MainViewModel.cs` 为 `1009` 行，实施记录中的 `975` 行不适用于当前并审工作树。该文件达到维护预警，手写源码仍低于 `1500` 行硬上限。 [主题](../src/VideoRecord.App/Themes/FluentGlassTheme.xaml) · [托盘](../src/VideoRecord.App/DesktopIntegration.cs) · [快捷键](../src/VideoRecord.App/RecordingShortcut.cs)
- **构建与回归**　SDK `10.0.404` 的 Release x64 解决方案构建与 `PublishLightweight` 均为零构建警告、零错误。独立运行 `--real` 回归 `42/42`，含真实 WPF 生命周期用例与 T16 实录。工作树及暂存区 `git diff --check` 通过。 [构建日志](../artifacts/vr-ui-001-review-r1/build.log) · [回归日志](../artifacts/vr-ui-001-review-r1/real.log)
- **发布物**　复核时旧托盘进程已退出。重跑 `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release -p:Platform=x64 -p:LightweightPackage=true -t:PublishLightweight` 成功。发布目录只含 `VideoRecord.App.exe`，`2,050,560` 字节，低于 `10,000,000` 字节。SHA-256 为 `629AA0E3AE8BC61C0F4F637D3076EC01B2F0F1788A9ED3E6002C0670B287EAE7`，与轻量构建输出及原空目录测试副本一致，之前的 `MSB3231` 阻塞已解除。 [发布日志](../artifacts/vr-ui-001-review-r1/publish.log) · [发布物](../publish/VideoRecord-Lightweight/VideoRecord.App.exe)
- **空目录与界面**　原空目录副本、应用日志及 `1,429,168` 字节原片相符，原片经 FFmpeg 严格解码。原交接的 `ui-recording.png` 客户区为空白，视觉核验采用重新抓取的发布物截图。将发布 EXE 单独复制到空目录，复现 12 项 UI Automation 查找、默认折叠/展开/收起 `975×444 → 975×688 → 975×444`，实测按钮启停生成 `509,715` 字节原片，H.264 `1920×1080`、`30 FPS` 与 AAC 严格解码通过。录制态徽章、计时以及启停按钮状态在新截图中可见。 [原测试日志](../artifacts/vr-ui-001/ui-verify.log) · [独立 UI 日志](../artifacts/vr-ui-001-review-r1/ui.log) · [折叠态](../artifacts/vr-ui-001-review-r1/ui-collapsed.png) · [展开态](../artifacts/vr-ui-001-review-r1/ui-expanded.png) · [录制态](../artifacts/vr-ui-001-review-r1/ui-recording.png) · [媒体核验](../artifacts/vr-ui-001-review-r1/ui-media.log)
- **并审桌面路径**　同摘要 EXE 从空目录启动，核对九尺寸 ICO 及 EXE、标题栏、状态区、任务栏和托盘的 A 款图标。实测普通关窗隐藏，托盘双击和右键菜单均可恢复。其他应用在前台时，单独 `Ctrl+R` 或 `Ctrl+C` 未触发，三键开始、长按不重复切换、再按停录通过。录制中普通关窗保持录制，托盘退出完成保存且退出码为 `0`，两段原片严格解码通过。同一发布物从空目录运行 `--probe` 自动退出 `0`，原片严格解码通过。 [托盘与快捷键](../artifacts/vr-ui-001-review-r1/desktop.log) · [双击与空闲退出](../artifacts/vr-ui-001-review-r1/tray-double-click.log) · [探针结果](../artifacts/vr-ui-001-review-r1/probe-result.log)

**验证边界**　Windows 10 22H2 x64、125% DPI、Framework 4.8.1、单显示器和单交互实例。Windows 11、原始 Framework 4.8 及未覆盖的硬件组合沿用现有延期边界。 [延期清单](DEFERRED.md)
