# 方案提案：Windows 基础全屏录屏软件 MVP v1

- **Topic ID**：`VR-CORE-001`
- **Round**：`第 2 轮`
- **Author**：`Antigravity（提案方）`
- **Date**：`2026-12-08`
- **上一轮存档**：[R1-PROPOSAL.md](R1-PROPOSAL.md) · [R1-REVIEW.md](R1-REVIEW.md) · [R1-STATUS.md](R1-STATUS.md)

---

## 要决定的问题

1. **运行时与系统支持范围**：MVP v1 是否改用 `net10.0-windows`（.NET 10 LTS），并把本机 Windows 10 专业版 22H2 定位为「兼容性实测环境」而非正式支持环境？
2. **依赖固定与构建方式**：是否固定 `ScreenRecorderLib 7.0.1`，解决方案与项目只保留 `x64` 平台，统一使用显式 x64 构建命令？
3. **MVP v1 录制规格**：主屏全屏、仅系统回环音频、H.264/AAC、目标 30 FPS、MP4 输出；默认容器（普通 / 分段 MP4）与帧率模式（固定 / 可变）是否按第 1 步实测结果定稿？
4. **停录与文件安全**：按钮停录与关闭窗口是否共用同一条「等待终态回调」的收尾路径，并约定超时、失败和命名冲突的处理？
5. **实施顺序与验收口径**：是否把「最小实录验证」前移为第 1 步，并采用可复核的验收记录表？

---

## 建议决定

### 1. 运行时与支持范围（回应 R1-01）

- **目标框架**：`net10.0-windows`，`UseWPF=true`。.NET 10 为 LTS 版本（官方支持至 2028-11）；.NET 8 / 9 已于 2026-11-10 结束支持，不再作为目标。
- **构建工具**：`.NET SDK 10.0.404 (x64)`。用户已授权安装，但提案方通过 winget 安装时因无法获得管理员权限（UAC 提权）失败，**需用户以管理员身份自行安装**（见「证据」第 2 条）。这是第 1 步的前置条件。
- **正式支持范围**：以微软 .NET 10 现行 Windows 客户端支持表所列版本为准（主要是受支持的 Windows 11 版本，x64）。本项目不额外承诺表外系统。
- **兼容性实测环境**：本机 Windows 10 专业版 22H2（10.0.19045，x64）。用户已明确同意：本机结果只证明「在这台机器上能用」，不代表官方支持。正式支持系统上的验证列入「未核实」，待有 Windows 11 机器时补测。

### 2. 依赖固定与构建方式（回应 R1-02）

- **固定版本**：`<PackageReference Include="ScreenRecorderLib" Version="7.0.1" />`，不使用浮动版本。
- **平台映射**：
  - 项目：`<Platforms>x64</Platforms>`、`<PlatformTarget>x64</PlatformTarget>`、`<RuntimeIdentifier>win-x64</RuntimeIdentifier>`；
  - 解决方案：只保留 `Debug|x64` 与 `Release|x64` 两个配置，删除 `Any CPU` 映射。
- **标准构建命令**：
  - 还原 + 编译：`dotnet build VideoRecord.sln -c Release -p:Platform=x64`
  - 运行：直接启动编译输出目录中的 `VideoRecord.App.exe`。
- **发布形态**：MVP v1 **不交付发布包**，只在编译输出目录运行。框架依赖 / 自包含发布、`win-x64` 发布目录与安装包均延后（见「明确不做」）。
- **运行先决条件**（第 1 步逐项核对并写入验收记录）：
  - x64 Visual C++ 2015–2022 Redistributable；
  - Windows Media Foundation（Windows N / KN 版需安装 Media Feature Pack）；
  - 将编译输出目录整体复制到其他路径后仍能加载 `Recorder` 并完成录制。

### 3. 7.0.1 录制配置（回应 R1-03、R1-04、R1-06）

以下属性名已在 7.0.1 包内 `build/x64/ScreenRecorderLib.xml` 中逐项核对存在（见「证据」第 4 条）：

| 配置 | 取值 | 说明 |
| --- | --- | --- |
| 画面来源 | `DisplayRecordingSource.MainMonitor` | 每次开始录制时获取；返回 `null` 时**报错且不开始录制** |
| 音频总开关 | `AudioOptions.IsAudioEnabled = true` | — |
| 音频来源 | `AudioOptions.AudioSources` 仅包含 `LoopbackAudioSource.Default` | 不加入任何麦克风输入源；7.x 已不使用旧的 `IsOutputDeviceEnabled` / `IsInputDeviceEnabled` |
| 默认输出设备语义 | 每次点击「开始录制」时解析一次 | 返回 `null`（无可用输出设备）时**报错且不开始录制**；录制中切换默认设备**不跟随**，行为在第 4 步观察并记录 |
| 帧率 | `VideoEncoderOptions.Framerate = 30` | 30 为目标帧率 |
| 帧率模式 | `IsFixedFramerate`：**倾向 `true`（固定 30 FPS）**，第 1 步对比后定稿 | 7.0.1 默认为 `false`（画面不变时少出帧）。用户期望「默认 30 帧」，固定帧率更符合直觉、也更便于剪辑软件处理；代价是静止画面时文件略大 |
| 码率 | `Bitrate = 8000 * 1000`（8 Mbps，提案值） | 本机主屏物理分辨率 1920×1080 |
| 硬件编码 | `IsHardwareEncodingEnabled = true`（默认路径） | 硬编失败时**不做自动回退**：明确报错并提示；第 1 步另用 `false` 验证软件编码路径是否可用，作为后续回退依据 |
| 容器 | `.mp4`；`VideoEncoderOptions.IsFragmentedMp4Enabled` 由第 1 步对比实测定稿 | 见下方定稿规则 |

**分段 MP4 定稿规则**（第 1 步执行）：

1. 分别录制普通 MP4 与分段 MP4 样本各一条，比较：正常停录后能否播放、时长是否正确、进度条能否拖动。
2. 对分段 MP4 再做一次「录制中强制结束进程」测试，记录残留文件可播放的范围。
3. **只有**分段 MP4 在第 1 条全部正常，**且**第 2 条残留文件可播放时，才默认开启；否则默认使用普通 MP4，并在 `CRDocs/DEFERRED.md` 记录原因。

### 4. 停录与文件安全（回应 R1-05）

- **唯一收尾路径**：服务提供 `StopAsync()`，内部用 `TaskCompletionSource` 等待 `OnRecordingComplete` 或 `OnRecordingFailed` 二者之一，**不以 `Idle` 状态回调作为完成依据**。按钮停录与关闭窗口都 `await` 这同一个任务。
- **状态机与防重入**：`Idle → Starting → Recording → Stopping → Idle / Error`。
  - `Starting` 中关闭窗口：等待开始流程有结果（进入 `Recording` 或失败）后，再走同一收尾路径；
  - `Stopping` 中再次点停止或再次关窗：不重复调用 `Stop()`，只等待现有收尾任务；
  - `Error` 后允许重新开始，重新开始前释放上一个 `Recorder` 实例。
- **超时**：收尾等待上限 15 秒（提案值，第 4 步按实测调整）。超时后：状态置为 `Error`，提示「停止录制超时，文件可能不完整」并给出文件路径，释放 `Recorder`；若由关窗触发，则提示后允许退出。
- **失败时的输出文件**：文件存在且大于 0 字节则保留，并在提示中标注「可能不完整」；0 字节文件直接删除。
- **线程**：库回调可能来自非 UI 线程，统一通过 `Dispatcher` 切回 UI 线程更新界面。
- **命名不覆盖**：`Record_yyyyMMdd_HHmmss.mp4`，同名已存在时依次追加 `_1`、`_2`……，任何情况下不覆盖已有文件。
- **输出目录**：默认 `%USERPROFILE%\Videos\VideoRecord\`（`Environment.SpecialFolder.MyVideos`），不存在则创建；创建失败时报错且不开始录制。

### 5. 工程结构（与第 1 轮一致，仅更新框架）

- `VideoRecord.sln`
- `src/VideoRecord.App/VideoRecord.App.csproj`（`net10.0-windows`、x64）
- `Models/RecordingConfig.cs`：默认参数与校验
- `Models/RecordingState.cs`：状态枚举
- `Services/IScreenRecordingService.cs`、`Services/ScreenRecordingService.cs`：封装 `Recorder`，状态机、终态等待、超时、文件命名、资源释放
- `ViewModels/MainViewModel.cs`：界面绑定、计时、命令、错误提示
- `MainWindow.xaml` / `MainWindow.xaml.cs`：极简界面与关窗拦截
- 遵守 `.claude/Rules.md`：单文件 **1000 行预警、1500 行硬上限**（更正第 1 轮表述），全中文注释。

### 6. 送审基线（回应 R1-07）

- 已执行 `git init -b main` 并新增 `.gitignore`（排除 `bin/`、`obj/`、`*.mp4` 等）。尚未提交。
- 第 1 步开始写代码前，先把协作目录与 `.gitignore` 提交为**初始基线提交**；之后每次送审 CRDocs 前运行：
  - `git status --short`
  - `git diff --check`
- 构建面板：第 37、40 行的 `false` 已更正为 Python 的 `False`，模块加载实测通过（见「证据」第 6 条）。**面板接入构建任务移出 MVP v1**，送审一律使用上述 CLI 命令。

### 7. 验收口径（回应 R1-06）

在本机兼容性实测环境执行，结果填入验收记录表（随 CRDocs 送审）：

| 项目 | 记录内容 / 通过标准 |
| --- | --- |
| 环境 | 系统版本、SDK 版本、显卡与驱动、主屏物理分辨率与缩放比例 |
| 播放器 | 至少 Windows 自带「媒体播放器」，记录其版本 |
| 轨道与参数 | 用 `ffprobe`（仅作检测工具，不随软件分发）记录：视频 H.264、音频 AAC、视频宽高、平均帧率与帧时间戳间隔 |
| 画面 | 视频宽高等于主屏物理像素（本机预期 1920×1080，125% 缩放），无裁剪、无黑边 |
| 帧率 | 固定帧率模式下平均帧率 30 ± 0.5 FPS（提案值） |
| 音画同步 | 播放带「闪光 + 嘀声」同步标记的测试视频，分别检查录像开头与结尾，允许偏差 ±100 ms（提案值） |
| 漂移 | 至少一条 15 秒样本 + 一条 5 分钟样本，比较首尾同步偏差 |
| 采集范围 | 录制时同时播放系统声音并对麦克风说话：系统声音应录到，麦克风声音不应出现 |
| 静音场景 | 有输出设备但不播放声音：录制正常完成，音轨为静音 |
| 无输出设备 | 禁用全部播放设备后点击开始：提示错误，不开始录制，不生成文件 |
| 停录与关窗 | 正常停止、刚开始就关窗、停录中再次关窗、失败后重试，均按第 4 节行为执行 |
| 连续录制 | 连续 2 次以上「开始 → 停止」：无异常提示；停止后文件可被重命名 / 删除（说明未被占用）；关闭程序后任务管理器中无残留进程 |

> 说明：连续启停和退出检查只能发现明显的文件占用和进程残留，不能证明不存在所有资源泄漏。

---

## 证据

1. **用户要求**：Windows 端；主屏全屏；视频 + 仅系统声音（不要麦克风）；MP4；默认 30 帧；路线选定 `C# + WPF + ScreenRecorderLib`；本轮用户另行确认：改用 .NET 10、本机 Win10 只作兼容性实测、初始化 Git、修复构建面板。
2. **本机环境**（2026-12-08 实测）：
   - `Microsoft Windows 10 专业版`，10.0.19045，x64（非 N 版）；
   - 已有 SDK 9.0.304；`winget install --id Microsoft.DotNet.SDK.10 --architecture x64` 已下载 10.0.404 安装包并通过哈希校验，但安装失败（退出码 50）。安装日志：`Error 0x80070032: Failed to launch elevated child process` / `Failed to elevate`，即提案方会话无法提权，**SDK 10 当前未安装**；
   - `HKLM\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64`：`Installed=1`，`Version=v14.50.35719.00`；
   - `%WINDIR%\System32\mfplat.dll`、`mfreadwrite.dll` 存在；
   - 显卡：NVIDIA Quadro RTX 3000（驱动 32.0.15.8092），主屏 1920×1080 @ 59 Hz；另有一个 `GameViewer Virtual Display Adapter` 虚拟显卡；
   - `AppliedDPI = 120`（125% 缩放），非 DPI 感知进程看到的主屏为 1536×864；
   - 本机未安装 `ffprobe` / `ffmpeg` / `mediainfo`。
3. **.NET 生命周期**：.NET 8 / 9 于 2026-11-10 结束支持；.NET 10 现行 Windows 客户端支持表未列入 Windows 10 专业版 22H2（与审核方 R1-01 核对一致）。
4. **ScreenRecorderLib 7.0.1 包实查**（从 nuget.org 下载 `screenrecorderlib.7.0.1.nupkg` 解包）：
   - 包内无 `lib/<TFM>` 目录，DLL 位于 `build/x86`、`build/x64`、`build/ARM64`，由 `build/ScreenRecorderLib.targets` 按 `$(Platform)` 注入引用；`Platform` 不是 x86 / Win32 / x64 / ARM64 时 `PlatformCheck` 直接报错（与 R1-02 一致）；
   - `build/x64/ScreenRecorderLib.xml` 中存在：`AudioOptions.IsAudioEnabled`、`LoopbackAudioSource.Default`、`DisplayRecordingSource.MainMonitor`、`VideoEncoderOptions.IsFragmentedMp4Enabled`、`IsFixedFramerate`、`IsHardwareEncodingEnabled`、`IsMp4FastStartEnabled`、`IsLowLatencyEnabled`；
   - x64 DLL 元数据引用 `mscorlib` 与 `.NETFramework,Version=v4.8`；
   - 7.0.1 发布说明：修复「WASAPI 静音采集缺少音频填充导致录制卡住」。
5. **现代 .NET 加载实测**（`scratch` 临时控制台工程，`net9.0-windows`、`Platform=x64`、PackageReference 7.0.1）：
   - `dotnet build -c Release -p:Platform=x64`：0 警告 0 错误；
   - 运行输出：`LOAD_OK`；`MainMonitor=\\.\DISPLAY1`；`LoopbackAudioSource.Default` 返回本机默认播放设备 ID（非空）；
   - 结论：尽管 DLL 元数据面向 .NET Framework 4.8，NuGet 版在现代 .NET 下可以加载并枚举主屏与默认回环设备。`net10.0-windows` 下的加载与实际录制仍需第 1 步复测。
6. **送审基线与构建面板**：
   - `git rev-parse` 原先报 `not a git repository`；已执行 `git init -b main`，`git status --short` 显示 `.claude/`、`.gitignore`、`CRDocs/`、`PlanDocs/`、`Tools/` 均为未跟踪；
   - `BuildPanelServer.py` 第 37、40 行 `false` → `False` 后，`python -B -c "import runpy; runpy.run_path('Tools/Scripts/BuildPanelServer.py')"` 退出码 0。

---

## 未核实

1. `.NET SDK 10.0.404` 尚未安装成功（需用户以管理员身份安装）；因此 `net10.0-windows` 下 `ScreenRecorderLib 7.0.1` 的加载与完整录制均未验证（上面只在 `net9.0-windows` 下验证到加载与设备枚举，未实际录制）。
2. 正式支持系统（Windows 11）上的任何行为——当前没有该环境。
3. 125% 缩放下 `MainMonitor` 录出的实际像素尺寸，以及 `GameViewer` 虚拟显卡是否影响主屏选择。
4. Quadro RTX 3000 上的硬件 H.264 编码表现，以及 `IsHardwareEncodingEnabled=false` 软件编码路径是否可用。
5. 普通 / 分段 MP4 的播放、时长、拖动表现，以及分段 MP4 在强制结束进程后的可播放范围。
6. 固定 / 可变帧率下的实际帧时间戳与平均帧率；8 Mbps 下的画质与文件体积。
7. 静音播放、无输出设备、录制中切换默认设备时的库行为。
8. `Stop()` 后终态回调的实际耗时分布（用于校准 15 秒超时）。
9. 验收检测工具 `ffprobe` 的获取方式（本机未安装；仅作检测用，需用户同意后再下载便携版）。

---

## 建议顺序

1. **第 1 步 — 基线与最小实录验证（先验证，后开发）**
   1. 用户以管理员身份安装 `.NET SDK 10.0.404`，`dotnet --list-sdks` 确认后再继续；提交 Git 初始基线。
   2. 建立 `VideoRecord.sln` + `src/VideoRecord.App`（仅 x64 配置），引入 `ScreenRecorderLib 7.0.1`，用标准命令编译通过。
   3. 在 App 中用最简代码完成一次「主屏 + 系统回环」录制，正常停录并播放；把输出目录复制到其他路径再跑一次。
   4. 对比普通 / 分段 MP4、固定 / 可变帧率、硬编 / 软编；测试无输出设备时的行为。
   5. 按结果定稿默认容器、帧率模式与编码失败处理，记录到 CRDocs 后再进入第 2 步。
2. **第 2 步 — 录制服务**：实现配置、状态机、终态等待、超时、命名不覆盖与资源释放；验证成功、失败和失败后重试。
3. **第 3 步 — WPF 界面**：开始 / 停止、计时、状态提示、输出目录选择与打开；关窗复用同一收尾路径；验证启动中关窗、重复关窗和失败提示。
4. **第 4 步 — 验收与送审**：按「验收口径」表逐项实测并保留记录；运行 `git status --short` 与 `git diff --check`；按 CRDocs 流程送审。

---

## 明确不做

- 麦克风录制与多轨混音。
- 区域录制、单窗口录制、多显示器选择（只录主屏）。
- 暂停 / 恢复、全局快捷键、托盘图标、倒计时、鼠标特效、摄像头画中画。
- 剪辑、转码、GIF / MKV / AVI 等其他格式。
- 跨平台与外部 FFmpeg 集成（`ffprobe` 仅作为验收检测工具，不随软件分发）。
- 发布包（框架依赖 / 自包含 / 单文件）、安装包与自动更新。
- 硬件编码失败后的自动软编回退（MVP 只报错；第 1 步仅验证软编路径可用性）。
- 录制中跟随默认音频设备切换。
- 构建面板接入构建任务。
- Windows 11 正式支持环境的验证（待有设备后补测）。

---

## 对上一轮审核的处理

| 编号 | 处理 | 依据与改动位置 |
| --- | --- | --- |
| **R1-01** 运行时与系统支持范围 | **采纳** | 本机复核 .NET 8/9 已结束支持、.NET 10 支持表不含 Win10 专业版 22H2。用户确认改用 .NET 10、本机只作兼容性实测，并授权安装 SDK 10.0.404（提案方会话提权失败，改由用户以管理员身份安装，列为第 1 步前置条件）。见「建议决定」第 1 节、「证据」第 2、3 条、「未核实」第 1、2 条。 |
| **R1-02** NuGet 平台与先决条件 | **采纳** | 独立解包 7.0.1 复核 targets 平台注入逻辑；另以临时工程实测 `Platform=x64` 编译与加载通过。新增：固定 7.0.1、项目与解决方案仅 x64、标准构建命令、发布形态延后、先决条件清单（VC++ x64 已装、MF DLL 存在、非 N 版）、复制输出目录复测。见「建议决定」第 2 节、「证据」第 4、5 条。 |
| **R1-03** 7.x 音频配置与默认设备语义 | **采纳** | 包内 XML 复核 `AudioSources` / `LoopbackAudioSource.Default` / `MainMonitor`。改为每次开始时解析默认设备；`null` 报错不录；录制中不跟随设备切换；补充静音播放测试。见「建议决定」第 3 节表格、「验收口径」静音与无输出设备两行。 |
| **R1-04** 分段 MP4 与编码回退证据 | **采纳** | 更正属性位置为 `VideoEncoderOptions.IsFragmentedMp4Enabled`。默认值改为由第 1 步对比结果按明确规则定稿；硬编失败只报错不自动回退，软编路径第 1 步单独验证。见「建议决定」第 3 节「分段 MP4 定稿规则」、「明确不做」。 |
| **R1-05** 停录与文件安全 | **采纳** | 新增唯一收尾路径（等待终态回调而非 `Idle`）、状态机防重入、15 秒超时（提案值）、失败文件处理、跨线程更新、命名不覆盖。见「建议决定」第 4 节。 |
| **R1-06** 可复现的验收 | **采纳** | 明确 30 FPS 为目标帧率、倾向固定帧率并在第 1 步定稿；验收改为记录表：播放器版本、`ffprobe` 轨道与帧时间戳、首尾同步标记 ±100 ms（提案值）、15 秒 + 5 分钟样本、系统声 / 麦克风区分；连续启停验收收窄为可观测项。见「建议决定」第 3、7 节。 |
| **R1-07** 构建面板与送审基线 | **采纳** | 已 `git init -b main` 并加 `.gitignore`；第 1 步先提交初始基线，送审用 CLI 命令；面板 `false` 已修复并验证加载，面板接入移出 MVP；行数规则更正为 1000 行预警 / 1500 行硬上限。见「建议决定」第 5、6 节、「证据」第 6 条。 |
