# 方案提案：Windows 基础全屏录屏软件 MVP v1

- **Topic ID**：`VR-CORE-001`
- **Round**：`第 1 轮`
- **Author**：`Antigravity（提案方）`
- **Date**：`2026-12-08`

---

## 要决定的问题

1. **技术栈与运行目标**：在 Windows 平台构建基础录屏软件（MVP v1）时，是否采用 `C#` + `.NET 8 (WPF)` + `ScreenRecorderLib` 作为核心实现路线，并锁定 `win-x64` 构建目标？
2. **MVP v1 功能规格与默认参数**：是否确定第一版仅实现“主屏全屏录制 + 仅系统声音（不含麦克风）+ 默认 30 FPS + H.264/AAC 输出 MP4（默认开启分段 MP4 防损坏）”？
3. **工程结构、实施顺序与验收口径**：是否按单 WPF 工程 + 轻量分层（`Models` / `Services` / `ViewModels` / `MainWindow`）分 4 步落地，并以实测可播放、音画同步、无资源泄漏作为验收标准？

---

## 建议决定

### 1. 技术栈与构建目标
- **框架与 UI**：采用 `C#` + `WPF`，目标框架设为 `net8.0-windows`（.NET 8 为 LTS 长期支持版本，且本机已具备运行与编译环境）。
- **平台架构**：**显式锁定 `x64`**（`<PlatformTarget>x64</PlatformTarget>`，不使用 `AnyCPU`），避免原生媒体库加载时发生位数不匹配。
- **录制引擎**：通过 NuGet 引入开源库 **`ScreenRecorderLib`**（7.x 稳定版），直接复用 Windows 原生 `Media Foundation`（硬件加速编码）与 `WASAPI Loopback`（系统音频内录），**不打包外部 FFmpeg 二进制**。

### 2. MVP v1 核心录制规格
- **视频画面**：全屏录制（主显示器），编码格式 H.264，默认帧率 **`30 FPS`**，默认目标码率建议 `8 Mbps`（`8000 * 1000` bps，兼顾 1080p@30fps 清晰度与文件体积）。
- **音频采集**：仅录制**系统音频**（不录麦克风），配置为启用音频总开关 + 启用输出设备内录（WASAPI Loopback）+ 关闭输入设备（麦克风），默认跟随 Windows 当前默认音频输出设备。
- **输出格式与防损坏策略**：
  - 容器格式：`.mp4`；
  - 默认开启 **`IsFragmentedMp4Enabled = true`**（分段 MP4），降低录制中途异常退出导致整个文件无法播放的风险（具体播放器兼容性在实现阶段实测确认，若存在明显兼容问题则回退普通 MP4 并在 `CRDocs` 记录）。
  - 默认输出目录：`%USERPROFILE%\Videos\VideoRecord\`（`Environment.SpecialFolder.MyVideos`），若目录不存在则自动创建；文件命名格式为 `Record_yyyyMMdd_HHmmss.mp4`。

### 3. 最小工程结构与模块边界
遵循 `.claude/Rules.md` 的“最小实现、单一职责、单文件不超 1000 行、全中文注释”约束，第一版采用单 WPF 应用工程，不拆分多余类库：

- `VideoRecord.sln`
- `src/VideoRecord.App/VideoRecord.App.csproj`
- `src/VideoRecord.App/Models/RecordingConfig.cs`：录制默认参数与校验（帧率、码率、输出目录）。
- `src/VideoRecord.App/Models/RecordingState.cs`：状态枚举（`Idle` / `Starting` / `Recording` / `Stopping` / `Error`）。
- `src/VideoRecord.App/Services/IScreenRecordingService.cs` & `ScreenRecordingService.cs`：封装 `ScreenRecorderLib.Recorder`，负责防重入状态机、开始/停止异步协调、事件转发、异常兜底与 `IDisposable` 资源释放。
- `src/VideoRecord.App/ViewModels/MainViewModel.cs`：UI 状态绑定、录制时长计时器、开始/停止命令、输出目录选择与“打开保存目录”命令、可读错误提示。
- `src/VideoRecord.App/MainWindow.xaml` & `MainWindow.xaml.cs`：极简主窗口，包含状态指示、时长显示、开始/停止按钮、保存路径栏；窗口关闭时若处于录制中，拦截并先执行安全停录与写盘收尾。

### 4. MVP v1 验收口径
1. `dotnet build -c Release` 在本机 `win-x64` 下 0 错误编译通过。
2. 点击「开始录制」，在桌面操作并播放带声音的内容约 10~15 秒后点击「停止录制」：
   - 输出目录生成非空 `.mp4` 文件，且可被 Windows 自带播放器正常播放与拖动进度条；
   - 画面完整覆盖主屏、流畅度符合 30 FPS 预期；
   - 音频完整录下系统播放声，且不包含麦克风环境音，音画同步无明显漂移。
3. 连续执行 2 次及以上「开始 -> 停止」循环，不出现文件占用报错、崩溃或后台进程残留。
4. 录制进行中直接点击窗口关闭按钮，程序能安全停止录制并完成收尾后退出，不残留僵尸进程。

---

## 证据

1. **用户明确要求与决策**：
   - 目标平台：Windows 端；
   - 基础功能：全屏录制、视频 + 仅系统声音（不要麦克风）、MP4 格式、默认 30 帧；
   - 路线确认：用户虽熟悉 C++，但已明确认可并选定 `C# + WPF + ScreenRecorderLib` 方案，避免重复造轮子。
2. **本机环境实测**（2026-12-08 执行 `dotnet --info`）：
   - 操作系统：`Windows 10.0.19045`（`win-x64`）
   - 已安装 .NET SDK：`9.0.304`（`C:\Program Files\dotnet\sdk`）
   - 已安装桌面运行时：`Microsoft.WindowsDesktop.App` `6.0.36`、`8.0.19`、`9.0.8`
   - 结论：本机无需额外安装 SDK 或运行时，即可直接编译并运行 `net8.0-windows` WPF 工程。
3. **开源方案调研**：
   - `sskodje/ScreenRecorderLib`（GitHub / NuGet 7.x）原生支持 `net8.0-windows`，基于 Windows Media Foundation 与 WASAPI Loopback 实现硬件加速 H.264 MP4 输出与系统声音采集，无需捆绑 FFmpeg。
4. **当前仓库现状**：
   - 工作区 `d:\TEmp\VideoRecord` 目前仅包含刚初始化的协作目录（`CRDocs/`、`PlanDocs/`、`.claude/`、`Tools/`），无既有业务代码与冲突依赖。

---

## 未核实

以下事项尚未实测，需在实现阶段第 1~4 步逐一核实并记录：

1. **NuGet 源连通性与确切包版本**：尚未执行 `dotnet add package ScreenRecorderLib`，具体可拉取的 7.x 最新版本号及本机网络连通性待 Step 1 实测。
2. **`ScreenRecorderLib` v7.x 确切 API 签名**：外部检索显示配置项包含 `RecorderOptions.IsFragmentedMp4Enabled`、`AudioOptions.IsAudioEnabled` / `IsOutputDeviceEnabled` / `IsInputDeviceEnabled`、`VideoEncoderOptions.Framerate` / `Bitrate`，实际命名与默认值需在安装包后以程序集元数据为准。
3. **多显示器与高 DPI 缩放表现**：本机显示器数量与缩放比例（如 125%/150%/200%）尚未核实；`ScreenRecorderLib` 全屏抓取在高 DPI 下是否出现裁剪或黑边需实测验证。
4. **无音频输出 / 静音场景边界**：系统当前未播放声音、或无可用音频输出设备时，WASAPI Loopback 录制是正常静音填充还是会触发 `OnRecordingFailed`，需实测确认并做好降级或用户提示。
5. **硬件编码与回退行为**：本机 GPU 的 Media Foundation H.264 硬编码支持情况，以及硬编不可用时的自动软编回退策略需实测确认。
6. **分段 MP4（Fragmented MP4）播放器兼容性**：开启 `IsFragmentedMp4Enabled = true` 后，Windows 自带播放器及常见播放器的播放、时长显示与进度条拖动表现需实测验证。

---

## 建议顺序

1. **Step 1 — 工程脚手架与依赖核实**
   - 创建 `VideoRecord.sln` 与 `src/VideoRecord.App`（`net8.0-windows`、`UseWPF=true`、`PlatformTarget=x64`）；
   - 安装 `ScreenRecorderLib` NuGet 包，核实确切 API 签名并验证 `dotnet build` 编译通过。
2. **Step 2 — 录制核心服务封装**
   - 实现 `RecordingConfig`、`RecordingState`、`IScreenRecordingService` 与 `ScreenRecordingService`；
   - 打通“主屏全屏 + 仅系统声音 + 30 FPS + MP4”录制闭环，补齐状态机防重入、错误回调与安全释放逻辑。
3. **Step 3 — WPF 极简界面与生命周期保护**
   - 实现 `MainViewModel` 与 `MainWindow`（开始/停止、录制计时、状态提示、输出目录选择、打开文件夹）；
   - 实现录制中关闭窗口的安全停录拦截。
4. **Step 4 — 实测验收与工程配套收尾**
   - 按验收口径逐项实测（正常录制、播放与音画同步、多次启停、静音/无音频边界、关闭窗口保护、高 DPI 检查）；
   - 将构建/运行命令接入 `Tools/` 构建面板与 `.claude/Rules.md`，并按 `CRDocs` 流程提交代码审查。

---

## 明确不做

以下功能明确排除在 MVP v1 之外，后续迭代再按需立项：

- **麦克风录制与多轨混音**（用户明确指定第一版仅录系统声音）。
- **区域选区录制、单窗口录制、多显示器切换选择**（第一版仅录主屏全屏）。
- **暂停/恢复录制、全局快捷键、系统托盘图标、录制倒计时悬浮条、鼠标高亮特效、摄像头画中画**。
- **视频剪辑、压缩转码、GIF/MKV/AVI 多格式导出**。
- **跨平台支持（macOS / Linux）**及 **FFmpeg 外部二进制集成**。
- **安装包制作（MSIX / Inno Setup）与自动更新**。

---

## 对上一轮审核的处理

无。
