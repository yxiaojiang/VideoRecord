# 方案提案：Windows 基础全屏录屏软件 MVP v1

- **Topic ID**：`VR-CORE-001`
- **Round**：`第 3 轮`
- **Author**：`Antigravity（提案方）`
- **Date**：`2026-12-08`
- **历史存档**：[R1-PROPOSAL.md](R1-PROPOSAL.md) · [R1-REVIEW.md](R1-REVIEW.md) · [R2-PROPOSAL.md](R2-PROPOSAL.md) · [R2-REVIEW.md](R2-REVIEW.md)

---

## 要决定的问题

1. **运行时与支持范围**：确认 MVP v1 采用 `net10.0-windows`（.NET 10 LTS），将本机 Windows 10 专业版 22H2 定位为「兼容性实测环境」，并将拟定正式支持范围（Windows 11 x64）标记为待补证据的未决假设。
2. **依赖固定与构建方式**：确认固定 `ScreenRecorderLib 7.0.1`，解决方案与项目仅保留 `x64` 配置，使用显式 x64 构建命令。
3. **第 1 步实录定稿规则与检测工具**：确认在第 1 步对比实验前先落实独立 `ffprobe` 检测工具，并按明确的 CFR / VFR 通过条件与分段 MP4 定稿规则确定默认配置；不达标时停下复审。
4. **停录收尾、异步清理与无覆盖文件安全**：确认 UI 不阻塞于 `Recorder.Dispose()`、采用独立后台清理路径处理超时/延迟释放，采用「独占临时文件 + 释放后无覆盖原子提交」避免同名竞争。
5. **送审基线与验收口径**：确认使用覆盖未暂存、已暂存与已提交范围的完整 Git 门禁命令，并按可复核记录表完成第 4 步验收。

---

## 建议决定

### 1. 运行时与支持范围（回应 R1-01 续）

- **目标框架**：`net10.0-windows`，`UseWPF=true`。.NET 10 为 LTS 长期支持版本（官方支持至 2028-11）；.NET 8 / 9 已于 2026-11-10 结束支持。
- **构建环境前置条件**：**已满足**。本机已安装 `.NET SDK 10.0.404 (x64)`，`dotnet --version` 实际选中 `10.0.404`，不再存在等待安装 SDK 的阻塞。
- **支持范围口径**：
  - **拟定正式支持范围**：微软 .NET 10 现行 Windows 客户端支持表所列版本（受支持的 Windows 11 x64 版本）。当前无 Windows 11 实机，**正式列入验收通过的版本仍须以对应环境的实测证据为准**，该项作为未决假设保留至有 Windows 11 设备时补测。
  - **本机兼容性实测环境**：本机 Windows 10 专业版 22H2（10.0.19045，x64）。仅用于证明本机可用，不作为官方支持背书。

### 2. 依赖固定与构建方式

- **固定版本**：`<PackageReference Include="ScreenRecorderLib" Version="7.0.1" />`。
- **平台映射**：
  - 项目：`<Platforms>x64</Platforms>`、`<PlatformTarget>x64</PlatformTarget>`、`<RuntimeIdentifier>win-x64</RuntimeIdentifier>`；
  - 解决方案：仅保留 `Debug|x64` 与 `Release|x64`，移除 `Any CPU`。
- **标准构建命令**：`dotnet build VideoRecord.sln -c Release -p:Platform=x64`。
- **发布形态**：MVP v1 不交付发布包或安装包，直接在编译输出目录运行，并在第 1 步验证将输出目录整体复制到其他路径后仍可正常加载和录制。
- **运行先决条件**：x64 Visual C++ 2015–2022 Redistributable、Windows Media Foundation（Windows N/KN 需安装 Media Feature Pack）。

### 3. 7.0.1 录制配置与第 1 步定稿规则（回应 R1-06 续）

| 配置 | 取值 | 说明 |
| --- | --- | --- |
| 画面来源 | `DisplayRecordingSource.MainMonitor` | 每次开始录制时获取；返回 `null` 时报错且不开始录制 |
| 音频总开关 | `AudioOptions.IsAudioEnabled = true` | — |
| 音频来源 | `AudioOptions.AudioSources` 仅含 `LoopbackAudioSource.Default` | 不加入任何麦克风输入源；每次开始时解析一次，返回 `null` 时报错且不开始录制；录制中切换默认设备不跟随 |
| 帧率 | `VideoEncoderOptions.Framerate = 30` | 30 为目标帧率 |
| 帧率模式 | `VideoEncoderOptions.IsFixedFramerate` 由第 1 步按下方通过条件定稿 | 优先测试 `true`（固定 30 FPS）；不达标时再评估 `false`（VFR） |
| 码率 | `Bitrate = 8000 * 1000`（8 Mbps，提案值） | 适配本机 1920×1080 主屏 |
| 硬件编码 | `IsHardwareEncodingEnabled = true`（默认路径） | 硬编失败时明确报错，不做自动回退；第 1 步另测 `false` 软编路径可用性 |
| 容器 | `.mp4`；`VideoEncoderOptions.IsFragmentedMp4Enabled` 由第 1 步对比定稿 | 见下方分段 MP4 定稿规则 |

**检测工具前置准备（第 1 步对比前落实，独立于产品交付）**：
- 经用户同意后，在本机独立目录（如 `D:\Tools\ffmpeg\`，**绝不放入项目源码与输出目录**）准备便携版 `ffprobe`（可通过 `winget install Gyan.FFmpeg.Essentials` 或下载官方便携包）；
- 在验收记录中写明 `ffprobe -version` 输出与实际执行命令：
  - 轨道与基本参数：`ffprobe -v error -show_entries stream=codec_type,codec_name,width,height,avg_frame_rate,r_frame_rate -of default=noprint_wrappers=1 <file.mp4>`
  - 逐帧时间戳：`ffprobe -v error -select_streams v:0 -show_entries frame=pts_time -of csv=p=0 <file.mp4>`

**帧率模式通过条件与停止门槛（全部为提案值）**：
1. **固定帧率（CFR，`IsFixedFramerate = true`）通过条件**：
   - 使用 15 秒混合样本（含约 5 秒静止桌面 + 约 10 秒持续运动画面，如网页连续滚动或计时器动画）；
   - 平均帧率在 `30 ± 0.5 FPS`；
   - 由逐帧 `pts_time` 计算相邻帧间隔 `Δpts`：95% 以上落在 `33.33 ± 5 ms`（`28.3 ~ 38.3 ms`），最大单帧间隔 `≤ 100 ms`。
2. **可变帧率（VFR，`IsFixedFramerate = false`）通过条件**（仅当 CFR 未通过时评估）：
   - 使用 15 秒**持续运动样本**（持续播放 30/60 FPS 视频或连续动画）：平均帧率在 `28.5 ~ 30.5 FPS`，且 95% 以上帧间隔 `≤ 50 ms`；
   - 画面完全静止时允许自动减帧，不视为失败，但在文档中如实标明为“目标 30 FPS 可变帧率”。
3. **停止门槛**：若第 1 步实测中 CFR 与 VFR **均未达标**，立即停止推进至第 2 步，将原始 `ffprobe` 数据写入 `CRDocs` 并启动排查/复审（核查 59 Hz 刷新率、码率、硬/软编差异等），不带病进入后续开发。

**分段 MP4 定稿规则（第 1 步执行）**：
1. 分别录制普通 MP4 与分段 MP4 样本各一条，对比正常停录后的播放、时长显示与进度条拖动。
2. 对分段 MP4 另做一次「录制中强制结束进程」测试，记录残留文件的可播放范围。
3. 仅当分段 MP4 第 1 条全部正常**且**第 2 条残留文件可播放时，才默认开启 `IsFragmentedMp4Enabled = true`；否则默认 `false`（普通 MP4），并将实测结论记入 `CRDocs/DEFERRED.md`。

### 4. 停录收尾、异步清理与文件安全（回应 R1-05 续）

针对 v7.0.1 中 `Recorder.Dispose()` 在录制活跃时会同步等待原生任务、且 Media Foundation 收尾可能阻塞的底层特性，明确以下规则：

1. **状态机与会话归属**：
   - 状态流转：`Idle → Starting → Recording → Stopping → CleaningUp → Idle / Error`。
   - 每次开始录制分配唯一递增 `SessionId`。所有库回调（`OnStatusChanged` / `OnRecordingComplete` / `OnRecordingFailed`）先核对 `SessionId`，并通过 `Dispatcher` 切回 UI 线程更新界面；**迟到或非当前会话的回调只交给对应清理任务收口，不污染新状态**。
2. **唯一收尾路径与 15 秒提示阈值**：
   - 服务提供 `StopAsync()`，以 `TaskCompletionSource` 等待当前会话的 `OnRecordingComplete` 或 `OnRecordingFailed`（不以 `Idle` 回调作为完成依据）。按钮停录与关窗共用这同一任务。
   - **15 秒（提案值）仅作为 UI 提示阈值，不承诺“15 秒内必定完成释放或立即优雅退出”**。等待超过 15 秒未收到终态回调时，UI 保持响应并提示「收尾耗时较长，后台仍在尝试完成保存」，不把 `Recorder.Dispose()` 放到 UI 线程执行。
3. **独立后台清理路径与防重入**：
   - 收到终态回调后（或进入超时清理时），由独立的后台清理任务（`Task.Run`）负责等待旧会话收尾并执行 `Recorder.Dispose()`，再执行文件落盘/删除处理。
   - **在后台清理任务彻底完成前，状态保持 `CleaningUp` 并禁止开始新录制**；仅当清理完成后才回到 `Idle`（或 `Error` 后允许重试）。
4. **启动中关窗与停录/清理中关窗**：
   - `Starting` 中关窗：记录「待关闭」标记并禁用交互；等待启动产生结果（进入 `Recording` 则立即转入 `StopAsync()`；启动失败则直接结束并允许关窗）。
   - `Stopping` 中再次点停止或再次关窗：不重复调用 `Stop()`，继续等待同一收尾任务。
   - 若超过 15 秒提示阈值或处于 `CleaningUp` 时用户再次尝试关闭窗口：弹窗明确告知「后台仍在保存/清理当前录制，强制退出可能导致本次视频损坏」，提供「继续等待」与「强制退出（`Environment.Exit`）」两个选项。**不再承诺“超时即可干净退出”**。
5. **无覆盖原子输出（消除同名竞争）**：
   - 录制阶段不直接写最终目标路径，而是先写入**进程独占临时文件**：`%OUTPUT_DIR%\.Record_yyyyMMdd_HHmmss_<pid>_<rand8>.tmp.mp4`（启动前用 `FileMode.CreateNew` 探测确保无冲突，若冲突则重新生成 `<rand8>`）。
   - 仅在后台清理任务确认收到终态回调**且** `Recorder.Dispose()` 释放文件句柄之后，再处理文件：
     - **录制成功且文件 > 0 字节**：使用 `File.Move(tempPath, finalPath, overwrite: false)` 原子提交到 `Record_yyyyMMdd_HHmmss.mp4`；若因已有文件或并发进程竞争抛出 `IOException`，循环递增 `_1`、`_2`……重试，**严格保证任何情况下不覆盖已有文件**。
     - **录制失败且文件 > 0 字节**：保留文件并重命名为 `Record_yyyyMMdd_HHmmss_incomplete[_N].mp4`（同样 `overwrite: false`），并在提示中标注「录制异常，文件可能不完整」。
     - **文件为 0 字节**：直接删除临时文件。
   - 输出目录默认 `%USERPROFILE%\Videos\VideoRecord\`（`Environment.SpecialFolder.MyVideos`），不存在则创建；创建失败报错且不开始录制。

### 5. 工程结构

- `VideoRecord.sln`（仅 x64 配置）
- `src/VideoRecord.App/VideoRecord.App.csproj`（`net10.0-windows`、`UseWPF=true`、`PlatformTarget=x64`、`RuntimeIdentifier=win-x64`）
- `Models/RecordingConfig.cs`、`Models/RecordingState.cs`
- `Services/IScreenRecordingService.cs`、`Services/ScreenRecordingService.cs`
- `ViewModels/MainViewModel.cs`
- `MainWindow.xaml`、`MainWindow.xaml.cs`
- 遵守 `.claude/Rules.md`：单文件 **1000 行预警、1500 行硬上限**，全中文注释。

### 6. Git 基线与送审门禁（回应 R1-07 续）

- 已完成 `git init -b main` 与 `.gitignore`，当前 `HEAD` 尚未建立。
- **初始基线提交门禁**（第 1 步写代码前）：
  1. `git add .gitignore .claude CRDocs PlanDocs Tools`
  2. `git status --short`
  3. `git diff --cached --check`（检查已暂存内容的空白规范，退出码必须为 0）
  4. 提交初始基线 commit，记录基线提交哈希。
- **后续每次 CRDocs 送审前门禁**（覆盖全部送审范围）：
  1. `git status --short`
  2. `git diff --check`（检查未暂存工作区差异）
  3. `git diff --cached --check`（检查已暂存差异）
  4. 若包含本地提交，另执行 `git diff <基线commit>..HEAD --check` 核对已提交范围。
- 构建面板：`BuildPanelServer.py` 已修复并验证可加载；面板接入构建任务移出 MVP v1，送审一律使用上述 CLI 命令。

### 7. 验收口径（可复核记录表）

在本机兼容性实测环境执行，全部结果填入验收记录表随 CRDocs 送审：

| 项目 | 记录内容 / 通过标准 |
| --- | --- |
| 环境与工具 | 系统版本、SDK/运行时版本、显卡与驱动、主屏物理分辨率与缩放比例、`ffprobe -version` 与完整命令 |
| 播放器 | 至少 Windows 自带「媒体播放器」，记录版本号 |
| 轨道与参数 | `ffprobe` 实测：视频 H.264、音频 AAC、实际宽高、平均帧率、逐帧 `Δpts` 统计 |
| 画面与缩放 | 125% 缩放下实际视频宽高等于主屏物理像素（本机预期 1920×1080），无裁剪、无黑边 |
| 帧率 | 按第 3 节选定模式（CFR 或 VFR）的对应通过条件判定 |
| 音画同步与漂移 | 播放带「闪光 + 嘀声」同步标记视频，对比 15 秒样本与 5 分钟样本的开头/结尾偏差，允许 `±100 ms`（提案值） |
| 采集范围 | 同时播放系统声音并对麦克风说话：系统声音清晰录到，麦克风声音不出现 |
| 静音与无设备 | 有输出设备但不播放声音时正常完成且音轨静音；禁用全部播放设备后点击开始报错且不生成文件 |
| 停录、清理与关窗 | 覆盖：正常停止、启动中关窗、停录中重复点击/关窗、超时提示与清理中禁止新录、迟到回调不污染状态、失败后重试 |
| 同名并发安全 | 单元测试或双实例同时向同一输出目录提交同名文件：均无覆盖、无数据丢失 |
| 连续录制与退出 | 连续 2 次以上「开始 → 停止」无异常；停止后文件可被重命名/删除（未被占用）；退出后任务管理器无残留进程 |

> 说明：连续启停与进程检查仅证明无明显文件占用与进程残留，不代表证明不存在一切底层资源泄漏。

---

## 证据

1. **用户要求与决策**：Windows 端、主屏全屏、仅系统声音（不含麦克风）、MP4、默认 30 帧、`C# + WPF + ScreenRecorderLib`、改用 .NET 10、本机 Win10 仅作兼容性实测、初始化 Git、修复构建面板并延后接入。
2. **本机环境实测**（2026-12-08 复核）：
   - `dotnet --list-sdks`：`9.0.304`、`10.0.404`；`dotnet --version`：`10.0.404`（第 2 轮中 winget 提权失败已由用户手动安装解决，保留在 R2 存档作历史记录）；
   - 审核方第 2 轮独立验证：`net10.0-windows` x64 WPF 临时工程引用 `ScreenRecorderLib 7.0.1` 构建 0 警告 0 错误，原输出目录与复制目录均成功启动，输出 `.NET 10.0.15`、`X64`、`WPF_OK`、`RECORDER_CREATE_OK`、`MAIN_MONITOR_OK`、`DEFAULT_LOOPBACK_OK`、`DISPOSE_WITHOUT_RECORDING_OK`；
   - 系统：`Microsoft Windows 10 专业版` 22H2（10.0.19045，x64，非 N 版）；VC++ x64 运行库 `v14.50.35719.00` 已安装；`mfplat.dll` / `mfreadwrite.dll` 存在；
   - 显卡与显示：NVIDIA Quadro RTX 3000（驱动 32.0.15.8092，主屏 1920×1080 @ 59 Hz）、`GameViewer Virtual Display Adapter`、`AppliedDPI = 120`（125% 缩放）；
   - 当前 PATH 无 `ffprobe` / `ffmpeg` / `mediainfo`。
3. **v7.0.1 包与源码核对**：
   - `build/ScreenRecorderLib.targets` 按 `$(Platform)` 注入架构 DLL；
   - `build/x64/ScreenRecorderLib.xml` 确认 `AudioOptions.IsAudioEnabled`、`LoopbackAudioSource.Default`、`DisplayRecordingSource.MainMonitor`、`VideoEncoderOptions.IsFragmentedMp4Enabled` / `IsFixedFramerate` / `IsHardwareEncodingEnabled`；
   - 审核方第 2 轮源码复核确认：`Recorder.Dispose()` 在录制活跃时会同步等待原生 `RecordingManager` 析构，Media Foundation 收尾可能以 `INFINITE` 等待完成事件。
4. **Git 与面板**：已 `git init -b main` 并建 `.gitignore`；`BuildPanelServer.py` 修复后 `runpy.run_path` 加载退出码 0；审核方已实测 `git diff --check` 不覆盖已暂存改动，需配合 `git diff --cached --check`。

---

## 未核实

1. **实际录制与实测数据**：本机尚未调用 `Record()` 完成真实录制，以下均待第 1 步和第 4 步实测：
   - 125% 缩放下实际录出像素及 `GameViewer` 虚拟显卡是否影响主屏选择；
   - Quadro RTX 3000 硬件 H.264 编码及 `IsHardwareEncodingEnabled=false` 软编可用性；
   - 普通 / 分段 MP4 的播放、时长、拖动及强制结束进程后的恢复范围；
   - CFR / VFR 的实际平均帧率与逐帧 `Δpts` 分布、8 Mbps 画质与体积；
   - 静音播放、无输出设备、录制中切换默认设备时的行为；
   - `Stop()` 到终态回调及 `Dispose()` 的实际耗时分布（用于校准 15 秒 UI 提示阈值）。
2. **未决假设 — 正式支持环境（Windows 11 x64）**：当前无 Windows 11 测试机，拟定正式支持范围暂无实测证据，保留为未决假设待后续补测。
3. **检测工具 `ffprobe` 安装**：尚待用户同意后在第 1 步开始前落盘到本机独立目录。

---

## 建议顺序

1. **第 1 步 — 工具、基线与最小实录验证（先验证，后开发）**
   1. 落实独立 `ffprobe` 检测工具并记录版本与命令；按第 6 节门禁（含 `git diff --cached --check`）提交 Git 初始基线。
   2. 创建实际 `VideoRecord.sln` + `src/VideoRecord.App`（仅 x64），用标准命令编译，并复测原目录与复制目录加载。
   3. 执行最小实录（主屏 + 系统回环），用 `ffprobe` 与自带播放器按第 3 节条件对照：普通 / 分段 MP4（含强杀恢复）、CFR / VFR 帧率时间戳、硬编 / 软编、无输出设备行为，并观察 `Stop()` 与 `Dispose()` 耗时。
   4. 若 CFR 与 VFR 均未达标则停下复审；达标则定稿默认值并记入 CRDocs，再进入第 2 步。
2. **第 2 步 — 录制服务与文件安全**：实现状态机、会话归属、唯一收尾、独立后台清理路径（清理完成前禁止新录）、独占临时文件 + `File.Move(..., overwrite: false)` 无覆盖提交；验证成功、失败、迟到回调、清理延迟、失败后重试与同名并发。
3. **第 3 步 — WPF 极简界面**：实现开始/停止、计时、状态提示、输出目录选择与打开；按钮停录与关窗共用同一收尾路径；验证启动中关窗、15 秒超时提示、清理中关窗二次确认（继续等待 / 强制退出）、重复关闭与重试。
4. **第 4 步 — 验收与送审**：按第 7 节记录表逐项实测并留档；运行完整 Git 门禁检查（工作区、暂存区与基线提交范围）；记录本机兼容性结果与 Windows 11 待补验证清单，按 CRDocs 流程送审。

---

## 明确不做

- 麦克风录制与多轨混音。
- 区域录制、单窗口录制、多显示器选择（只录主屏）。
- 暂停 / 恢复、全局快捷键、托盘图标、倒计时、鼠标特效、摄像头画中画。
- 剪辑、转码、GIF / MKV / AVI 等其他格式。
- 跨平台与外部 FFmpeg 随软件分发（`ffprobe` 仅作独立验收检测工具）。
- 发布包（框架依赖 / 自包含 / 单文件）、安装包与自动更新。
- 硬件编码失败后的自动软编回退（MVP 仅报错；第 1 步单独验证软编路径可用性）。
- 录制中跟随默认音频设备切换。
- 承诺“15 秒超时后保证立即优雅退出”（超时仅提示并由用户选择继续等待或强制退出）。
- 构建面板接入构建任务。
- Windows 11 正式支持环境的实机验证（保留为未决假设，待有设备后补测）。

---

## 对上一轮审核的处理

| 编号 | 处理 | 依据与改动位置 |
| --- | --- | --- |
| **R1-01（续）** SDK 前置条件与正式支持口径 | **采纳** | 本机 `dotnet --list-sdks` 与 `dotnet --version` 实测已选中 `10.0.404`，审核方已完成 `.NET 10` x64 WPF 构建与加载复核。已移除等待安装阻塞；明确拟定正式支持范围（Windows 11 x64）须以对应环境实测证据为准，保留为未决假设。见「建议决定」第 1 节、「证据」第 2 条、「未核实」第 2 条。 |
| **R1-05（续）** 超时、关窗、异步清理与原子无覆盖 | **采纳** | 依据 v7.0.1 源码中 `Recorder.Dispose()` 同步等待析构及 MF 收尾可能阻塞的事实：将 15 秒明确为 UI 提示阈值，不再承诺超时即可优雅退出；引入 `CleaningUp` 状态与独立后台清理任务（清理完前禁止新录，不阻塞 UI 线程）；超时/清理中关窗提供「继续等待 / 强制退出」；改用「进程独占临时文件 + 释放后 `File.Move(..., overwrite: false)`」消除同名竞争，并将迟到回调、清理延迟与同名并发纳入第 2、4 步验收。见「建议决定」第 4、7 节、「建议顺序」第 2、3 步、「明确不做」。 |
| **R1-06（续）** 测量工具前置与 CFR/VFR 判定门槛 | **采纳** | 将独立 `ffprobe` 准备、版本记录与轨道/逐帧 `pts_time` 命令前移至第 1 步对比实验之前；分别给出 CFR（平均帧率 + 95% 帧间隔 + 最大间隔）与 VFR（持续运动段平均帧率 + 帧间隔 + 静止减帧说明）的通过条件，并约定双不达标时停下复审。见「建议决定」第 3、7 节、「建议顺序」第 1 步。 |
| **R1-07（续）** Git 门禁覆盖暂存与已提交范围 | **采纳** | 补全初始基线提交前与后续 CRDocs 送审前的完整门禁：`git status --short`、`git diff --check`、`git diff --cached --check` 以及 `git diff <基线commit>..HEAD --check`。见「建议决定」第 6 节、「建议顺序」第 1、4 步。 |
