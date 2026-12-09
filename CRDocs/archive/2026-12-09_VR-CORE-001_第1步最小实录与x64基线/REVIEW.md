# 独立审核记录（REVIEW）

> 本文件仅保留当前任务最近 3 轮独立审核/整改交接，最新在前。超过 3 轮前须先归档最旧轮次至 [`archive/INDEX.md`](archive/INDEX.md)。

## 第 3 轮 · VR-CORE-001 第 1 步 · 2026-12-09

**结论**　`APPROVED`。第 1 步的 6 项问题已全部关闭，满足进入第 2 步的条件。

### 整改复审

| ID | 级别 / 状态 | 独立复核 |
| --- | --- | --- |
| `VR-CORE-001-S1-02` | P1 / `RESOLVED` | [停止入口](../src/VideoRecord.App/MainWindow.xaml.cs#L397) 在 UI 线程先取走并清空 Recorder、终态任务和计时器字段，再保存收尾任务。重复停止复用进行中的任务，开始入口也检查该任务。[关窗拦截](../src/VideoRecord.App/MainWindow.xaml.cs#L159) 在等待终态或后台释放期间取消关闭并记下请求；手动录制中直接关窗也进入同一停止入口。活动实例已移交，[Closed 处理](../src/VideoRecord.App/MainWindow.xaml.cs#L187) 无法再次访问它。实测留存日志和原生日志均支持成功终态之后单次释放，再执行挂起的关闭。 |
| `VR-CORE-001-S1-04` | P2 / `RESOLVED` | [配置注释](../src/VideoRecord.App/Models/RecordingConfig.cs#L28) 已区分样本 `r2_05` 的视频时长 7.700 秒与 AAC 截断。复算确认视频最后 PTS 为 7.666667 秒，最后可解码 AAC 帧的起始 PTS 为 7.530667 秒（1024 个采样，48 kHz），下一包在 7.552000 秒损坏。按视频包 PTS 以 5 秒切分复算，同画面 VBR 整轨/静止/运动分别为 3.045/2.202/3.467 Mbps，Quality=70 运动段 1.156 Mbps，VBR 文件体积比分段 CBR 小约 32%。注释已采用这些对照值，并明确 8 Mbps 是设定目标。 |

### 构建、源码与副本

- 已独立执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64`、`dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`，以及解决方案的非增量重建，均为 0 警告、0 错误。MSBuild 求值确认直接构建采用 `Platform=x64`、`PlatformTarget=x64`、`RuntimeIdentifier=win-x64`。
- 当前构建与工程内副本的 8 个输出文件哈希一致；非增量重建后再次核实两个 `VideoRecord.App.dll` 的 SHA-256 均为 `00CC6B62DE272EC5318CD2F6914B4B6B169D9A332EE39111B7ACB001FE16AAAD`。
- 8 个手写工程文件均完成逐文件 `git diff --no-index --check -- NUL <文件>`，无空白诊断。行数为解决方案 27、项目 20、`App.xaml` 7、`App.xaml.cs` 100、`AssemblyInfo.cs` 7、`MainWindow.xaml` 90、`MainWindow.xaml.cs` 829、`RecordingConfig.cs` 78，均低于 1000/1500 行门禁。两处整改的说明性注释已检查。
- `main` 的 `HEAD` 仍为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案和工程源码仍未跟踪，工作区、暂存区和基线范围的 `git diff --check` 均通过。

### 停录后立即关窗

- [手动日志](../samples/step1-r2/r3_manual_stop_then_close.log) 在 09:28:20.318 发出 `Stop()`，15 ms 后拦截关窗，随后收到 `OnRecordingComplete`（回调耗时 65 ms），一次 `Dispose()` 完成（45 ms，计数为 1），最后执行挂起的关闭。[原生日志](../samples/step1-r2/r3_manual_stop_then_close.log.srl.log) 记录输出收尾及一次 Media Foundation 关闭。实施记录报告退出码 0，本轮独立复审查阅了留存日志，未重新触发桌面录制。
- [手动录像](../samples/step1-r2/manual-close/ManualRecord_20261209_092813.mp4) 是 6.528 秒的分段 MP4，共 2,730,989 字节。视频为 1920×1080 H.264 Main、195 帧、30.00 FPS，PTS 无缺失，194 个相邻间隔均在 28.3–38.3 ms，最大 33.334 ms。AAC LC 音轨完整解码，平均电平 −91.0 dB。
- 使用工程内 FFmpeg/ffprobe `9.1-essentials_build-www.gyan.dev`。对手动样本执行 `ffmpeg -v error -xerror -i <样本> -map 0:v:0 -map 0:a:0 -f null NUL`，退出码 0。用 `-ss 4 -map 0:v:0 -frames:v 1 -f framehash -` 验证定位后可解码。

第 1 步验收基于本机 Windows 10 22H2 和留存样本。停止调用异常后的资源处理、无回调与迟到回调、释放中重入和文件提交按第 2 步验证；完整关窗流程按第 3 步验证。环境和设备验证仍见 [延期清单](DEFERRED.md)。

## 第 2 轮 · VR-CORE-001 第 1 步 · 2026-12-09

**结论**　`REJECTED`。原 6 项中 4 项 `RESOLVED`，`S1-02`（P1）和 `S1-04`（P2）仍为 `OPEN`。两种构建入口、受控实录和普通手动停录证据均通过。手动停录期间关窗仍可从另一条路径释放同一个 Recorder，第 1 步需要先解决这处竞态。

### 六项复审

| ID | 级别 / 状态 | 独立复核 |
| --- | --- | --- |
| `VR-CORE-001-S1-01` | P1 / `RESOLVED` | `r2_02` 的 2、6、11 秒抽帧可见静止和运动阶段标识，运动阶段色块持续换位。`r2_01/02/03/04/07` 静止段像素变化均值 0.000%–0.006%，运动段 16.800%–16.970%，全部通过 CFR 门槛。相同画面下，VBR 运动段约 3.47 Mbps、静止段约 2.20 Mbps，运动段高于 Quality 的 1.16 Mbps，文件体积比分段 CBR 小约 32%。证据支持保留 WGC、分段 MP4、CFR 30 和 UnconstrainedVBR 8 Mbps 设定；实测整轨视频码率为 3.045 Mbps。画质依据为本轮画面和码率对照，未做客观画质评分。 |
| `VR-CORE-001-S1-02` | P1 / `OPEN` | **窗口关闭可绕过手动停录的终态等待，或与后台重复释放。** 普通点击停止已正确等待终态并保留结果，日志及录像通过。当前 [停止处理](../src/VideoRecord.App/MainWindow.xaml.cs#L352) 取得 Recorder 后，直到 `finally` 才清空 `_recorder`；若用户在等待终态时关窗，[Closed 处理](../src/VideoRecord.App/MainWindow.xaml.cs#L156) 可立即释放同一实例并抑制终态；若在后台 `Dispose()` 执行时关窗，两条路径可并发进入同一原生析构。7.0.1 的原生指针在 `delete` 返回后才置空。该竞态由调用链确认，本轮未触发原生崩溃。请让停录流程独占清理所有权，至少在等待终态和释放期间阻止关窗绕过该流程，并补证一次“点击停止后立刻关窗”。完整关窗交互仍按第 3 步实施。 [Recorder 析构](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/Recorder.cpp#L481-L491) · [原生析构等待](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L107-L115) · [终态通知条件](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L354-L362) |
| `VR-CORE-001-S1-03` | P2 / `RESOLVED` | 解决方案非增量重建后，输出目录和工程内副本的文件清单及哈希一致。`r2_07` 日志显示实际从 `VideoRecord_RunCopy` 加载，命令明确提供输出、日志和探针测试阶段参数，编码配置未覆盖。源码从 `RecordingConfig.CreateDefault()` 取缺省配置，日志与样本复核确认 WGC、分段 MP4、CFR 30、UnconstrainedVBR 8 Mbps 设定和回环音频。 |
| `VR-CORE-001-S1-04` | P2 / `OPEN` | 探针日志与源码均为 `Environment.Exit(99)`，DesktopDuplication 注释已限于本机观测。恢复样本的 7.700 秒是视频时长；AAC 最后一帧起始 PTS 为 7.530667 秒，该帧结束约 7.552 秒，下一包在 7.552000 秒损坏。实施记录已列出音视频边界，但 [分段 MP4 的配置注释](../src/VideoRecord.App/Models/RecordingConfig.cs#L28) 仍写“保住 7.70 s”，需明确是视频并注明 AAC 尾部截断。可直接采用本轮复测数据。同文件码率注释仍引用旧样本的整轨 7.7 Mbps 作为动态表现，也应随证据说明更新。 |
| `VR-CORE-001-S1-05` | P2 / `RESOLVED` | `AssemblyInfo.cs` 的模板注释已改为中文，`App.xaml` 第 6 行尾随空白已清除。独立逐文件核查全部 8 个手写工程文件，无空白诊断，通过 1000/1500 行门禁。 |
| `VR-CORE-001-S1-06` | P2 / `RESOLVED` | MSBuild 求值得到 `Platform=x64`、`PlatformTarget=x64`、`RuntimeIdentifier=win-x64`。直接构建与标准解决方案构建均为 0 警告、0 错误，并输出到同一 x64 目录。 |

### 构建、源码与副本

- 已执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64` 和 `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`，另执行一次解决方案非增量重建，结果均通过。解决方案保留 Debug/Release 两条 x64 映射，依赖固定为 ScreenRecorderLib 7.0.1。
- 当前构建和工程内副本的 `VideoRecord.App.dll` SHA-256 均为 `61CA07CD75E0E738E51B45EBD1755AA8EB65BCF09D40AC1AE8A11436A24DB802`，录制库 DLL 均为 `6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`。
- 实际行数为解决方案 27、项目 20、`App.xaml` 7、`App.xaml.cs` 100、`AssemblyInfo.cs` 7、`MainWindow.xaml` 90、`MainWindow.xaml.cs` 763、`RecordingConfig.cs` 76。实施表将 `AssemblyInfo.cs` 记作 6 行、`RecordingConfig.cs` 记作 58 行。
- 分支 `main`，`HEAD` 仍为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案和 7 个工程文件仍未跟踪。工作区、暂存区及基线范围 `git diff --check` 通过；用 `git diff --no-index --check -- NUL <文件>` 逐一覆盖新增文件，无空白诊断。已核实工具、副本和样本均被 Git 忽略。

### 样本与交互停录

使用工程内 FFmpeg/ffprobe `9.1-essentials_build-www.gyan.dev` 检查 8 个文件。全部为 1920×1080 H.264 Main/AAC，视频 PTS 无缺失，30.00 FPS，100% 相邻间隔在 28.3–38.3 ms，最大 33.334 ms，未检出持续至少 0.5 秒的黑段。下表分段码率按视频包 PTS 以 5 秒切分，第二段以视频流时长为分母终点；灰度抽帧为 320×180、5 FPS，像素亮度差阈值大于 12，静止段取至 4.5 秒，运动段取 5.4–14.8 秒。

| 样本 | 容器 | 时长 / 视频帧 | 视频整轨 / 前 5 秒 / 5 秒后（Mbps） | 两阶段像素变化均值 |
| --- | --- | --- | --- | --- |
| `r2_01` Quality | 分段 | 15.019 s / 450 | 1.016 / 0.736 / 1.156 | 0.000% / 16.833% |
| `r2_02` VBR | 分段 | 15.000 s / 450 | 3.045 / 2.202 / 3.467 | 0.000% / 16.970% |
| `r2_03` CBR | 分段 | 15.019 s / 450 | 4.518 / 3.651 / 4.951 | 0.000% / 16.907% |
| `r2_04` 普通 MP4 | 普通 | 15.019 s / 450 | 3.025 / 2.194 / 3.441 | 0.006% / 16.800% |
| `r2_05` 异常退出 | 分段 | 7.700 s / 231 | 3.884 / 3.656 / 4.307 | 近静止画面，用于恢复验证 |
| `r2_06` 软编 | 分段 | 15.033 s / 450 | 2.049 / 1.760 / 2.192 | 近静止画面，用于软编可用性验证 |
| `r2_07` 工程内副本 | 分段 | 15.019 s / 450 | 2.885 / 2.080 / 3.287 | 0.000% / 16.849% |
| `r2_08` 手动 | 分段 | 6.421 s / 192 | 3.700 / 3.375 / 4.862 | 手动启停证据 |

- FFmpeg 定位并解码 `r2_02/04` 的 14.5 秒、`r2_05` 的 7.5 秒、手动样本的 6 秒视频帧。异常样本最后视频 PTS 为 7.666667 秒；AAC 到 7.552 秒附近后损坏。七组探针的可读音轨均检测到 440/880 Hz 交替提示音。手动样本保有 AAC 音轨，平均电平 −91.0 dB。
- [手动日志](../samples/step1-r2/r2_08_manual_interactive.log) 记录 `Stop()` → `Finishing` → `Idle` → `OnRecordingComplete`（67 ms）→ `Dispose()`（42 ms）。录像与终态路径一致，视频和音频完整解码。这条证据覆盖普通成功停录；关窗竞态由独立源码复核发现。
- 复审使用已有录像和日志，独立重建与解码，未发起新桌面录制或重新运行 Windows 播放器。无系统播放端点、麦克风排除、设备切换、音画同步和 Windows 11 验收仍按 [延期清单](DEFERRED.md) 推进。

## 第 1 轮 · VR-CORE-001 第 1 步 · 2026-12-08

**结论**　`REJECTED`。Release x64 构建通过。样本支持本机默认采用 WGC，也支持分段 MP4 的视频恢复能力。第 1 步还需补齐连续运动条件下的 CFR 和码率对照，并打通窗口手动停录的终态。

### 分级问题

| ID | 级别 / 状态 | 发现与复核条件 |
| --- | --- | --- |
| `VR-CORE-001-S1-01` | P1 / `OPEN` | **CFR 运动条件及 8 Mbps 选型证据不足。** `DevelopmentPlan.md` 要求约 5 秒静止、10 秒连续运动。抽看候选默认样本 `wgc_04` 的 2、6、11 秒帧，均为近乎静止的桌面，画面中看不到探针动画。抽取 `wgc_02/03/04` 每秒 5 帧，缩至 320×180 灰度后，相邻抽帧中亮度差大于 12 的像素占比最高仅约 0.07%，第 5 秒后的变化幅度与前段接近。日志只证明配置了测试阶段。按视频包 PTS 分段计算，`wgc_04` 前 5 秒约 3.42 Mbps、后 10 秒约 3.62 Mbps。`wgc_07` 的 7.72 Mbps 来自另一段 6 秒、普通 MP4 的录制。请让可辨认的测试画面在被采集主屏前台，复录约 5 秒静止和 10 秒连续运动，复算 PTS 门槛，并在同一画面与节奏下对比 Quality、UnconstrainedVBR 和 CBR，记录分段/整轨码率与可辨认画面，再确认默认值。 |
| `VR-CORE-001-S1-02` | P1 / `OPEN` | **手动停录直接释放，可能丢失成功或失败终态。** [手动停录](../src/VideoRecord.App/MainWindow.xaml.cs#L264) 连续调用 `Stop()` 和 `Dispose()`，随后无条件显示空闲。库的 `Stop()` 发出取消请求，活动任务在析构时会标记正在销毁，随后原生代码跳过终态通知。[自动探针](../src/VideoRecord.App/MainWindow.xaml.cs#L407) 等待终态后才释放，本轮样本仅覆盖探针。请让手动停录等待成功或失败终态、再后台释放，并保留实际结果。补录一次交互启停，在日志中记录终态与释放次序，并用播放器或解码验证输出。 [7.0.1 停录请求](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L366-L371) · [析构与终态条件](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L107-L115) · [终态通知](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L354-L362) |
| `VR-CORE-001-S1-03` | P2 / `OPEN` | **迁入后的复制目录和本轮代码缺少对应证据。** `wgc_07` 的日志记录旧目录和普通 MP4。历史副本的 `VideoRecord.App.dll` SHA-256 前缀为 `47D1545A`，本轮构建为 `9B631B17`。`App.xaml.cs:62–64` 中裸 `--probe` 的码率模式为 Quality，产品配置为 UnconstrainedVBR。补录时应将本轮完整输出复制到工程内 `VideoRecord_RunCopy/`，记录 DLL 哈希、完整命令、输出路径和有效配置，并显式指定 VBR 或让探针沿用产品默认。 |
| `VR-CORE-001-S1-04` | P2 / `OPEN` | **实施记录的故障表述超出证据。** `wgc_05` 的视频到 7.70 秒，AAC 可解码到约 7.51 秒，随后有损坏包与截断提示，需分别注明。探针日志写 `Environment.FailFast`，当前源码调用 `Environment.Exit(99)`，需核对生成样本的版本和实际命令。DesktopDuplication 日志只定位到采集被拒绝。本机同时存在虚拟显示驱动，缺少控制变量证据来确定该驱动是根因。请同步修正实施说明、探针日志及配置注释中的因果和恢复范围。 [Microsoft DuplicateOutput 返回值](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_2/nf-dxgi1_2-idxgioutput1-duplicateoutput#return-value) |
| `VR-CORE-001-S1-05` | P2 / `OPEN` | **新文件仍有注释和空白门禁问题。** [AssemblyInfo.cs](../src/VideoRecord.App/AssemblyInfo.cs#L3) 保留五行模板英文注释，[App.xaml](../src/VideoRecord.App/App.xaml#L6) 第 6 行有尾随空白。请按中文注释规范处理并检查送审 diff，覆盖新增文件。 |
| `VR-CORE-001-S1-06` | P2 / `OPEN` | **直接构建项目会落到 AnyCPU。** [项目条件](../src/VideoRecord.App/VideoRecord.App.csproj#L9) 只在 `Platform` 为空时设置 x64。`dotnet msbuild … -getProperty:Platform` 实测为 `AnyCPU`，`dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore` 被 7.0.1 的平台门禁拒绝。标准解决方案命令及映射正常。请使直接构建也默认选择 x64，或明确直接构建时须传 `-p:Platform=x64`。 |

### 解决方案、源码、构建与 Git

- 基线和 `HEAD` 均为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`，分支 `main`。`git status --short --untracked-files=all` 显示解决方案和 7 个工程文件未跟踪。工作区、暂存区及基线至 `HEAD` 的 `git diff --check` 均通过。逐文件补跑 `git diff --no-index --check -- NUL <文件>`，检出 `App.xaml:6` 尾随空白。
- 逐一检查 `VideoRecord.sln` 及 7 个工程文件。行数依次为解决方案 27、项目 20、`App.xaml` 8、`App.xaml.cs` 94、`AssemblyInfo.cs` 10、`MainWindow.xaml` 86、`MainWindow.xaml.cs` 596、`RecordingConfig.cs` 76，均低于 1000/1500 行门禁。实施表中的 `RecordingConfig.cs` 58 行是旧数值。
- `dotnet build VideoRecord.sln -c Release -p:Platform=x64` 使用 SDK 10.0.404，通过，0 警告、0 错误。解决方案仅映射 Debug/Release x64。项目为 `net10.0-windows`、WPF、`win-x64`、框架依赖部署，固定 `ScreenRecorderLib 7.0.1`。应用 EXE、应用 DLL 和录制库 DLL 的 PE Machine 都是 `0x8664`，录制库与 7.0.1 包中的 x64 DLL 哈希一致。
- `VideoRecord_RunCopy/` 和 `VideoRecord_Tools/` 已从原同级位置迁入工程根目录。审核使用迁入后的独立工具 `VideoRecord_Tools/ffmpeg-9.1-essentials_build/bin/ffprobe.exe` 与同版 `ffmpeg.exe`（`9.1-essentials_build-www.gyan.dev`）。两目录使用本仓库的 `.git/info/exclude` 忽略，`samples/` 由 `.gitignore` 忽略。历史日志保留原始绝对路径。

### WGC 实录样本复测

对 `samples/step1/WGC/` 的 7 个样本全部复算。样本均为 H.264 Main 1920×1080、AAC 97.6–99.3 kbps。仅按 PTS 数字判断，七组相邻帧间隔均 100% 落在 28.3–38.3 ms，最大 33.334 ms，PTS 帧率 30.00 FPS，无缺失 PTS。所有 WGC 样本均未检出持续至少 0.5 秒的黑段。尺寸、时长、总码率、轨道码率和正常组的日志耗时与送审数据吻合。实施表的文件大小按 MiB 计算。

| 样本 | 秒 | 字节 | 总码率 / 视频码率（Mbps） | 有效视频帧 | Stop 到终态 / Dispose（ms，历史日志） |
| --- | ---: | ---: | ---: | ---: | ---: |
| `wgc_01` | 15.000 | 2,286,504 | 1.219 / 1.117 | 450 | 215 / 261 |
| `wgc_02` | 15.019 | 6,855,276 | 3.652 / 3.554 | 450 | 149 / 260 |
| `wgc_03` | 15.000 | 11,136,435 | 5.939 / 5.837 | 450 | 96 / 251 |
| `wgc_04` | 15.040 | 7,294,224 | 3.880 / 3.768 | 451 | 117 / 263 |
| `wgc_05` | 7.700 | 3,598,062 | 3.738 / 3.628 | 231 | 异常退出 |
| `wgc_06` | 15.033 | 9,850,743 | 5.242 / 5.149 | 450 | 636 / 244 |
| `wgc_07` | 6.016 | 5,866,348 | 7.801 / 7.719 | 180 | 72 / 262 |

- **采集 API**　[DesktopDuplication 原生日志](../samples/step1/diag_DesktopDuplication.log.srl.log) 从第 4–5 行起反复出现 duplicate-output 初始化失败、`0x80070005` 与重新初始化，共 24 次 HRESULT 记录。对应视频时长 6.433 秒，`blackdetect` 报告 `0.000–6.400` 秒，覆盖至最后一帧；探针仍收到了正常终态。与同批 `diag_WindowsGraphicsCapture.mp4` 对照，后者无黑段，WGC 默认选择有本机证据。
- **系统回环**　两条正常对照 `wgc_02/04` 的音轨均通过完整解码，在约 2 秒间隔检出探针生成的 440/880 Hz 交替提示音；`wgc_05` 可解码的前缀也检出该音型。七组的电平范围与实施记录一致。音源配置只加入 `LoopbackAudioSource.Default`。设备切换、独立麦克风排除与同步仍以 [延期清单](DEFERRED.md) 为准。
- **容器**　`ffprobe -v trace` 确认 `wgc_02` 为普通 MP4，`wgc_04/05` 有多个 `moof/mdat`。FFmpeg 可对前两组定位至 14.5 秒并解码视频帧，对异常样本定位至 7.5 秒并解码，最后视频 PTS 为 7.666667 秒。异常样本 AAC 在 PTS 7.509333 秒出现损坏包，随后报告 `partial file`。Windows 播放器播放和拖动来自送审中的用户确认，本轮独立执行了 FFmpeg 定位、解码与抽帧。
- **实际选项**　`RecordingConfig.CreateDefault()` 经 `BuildRecorderOptions` 在交互入口应用 WGC、分段 MP4、CFR 30 FPS、H.264 Main、硬编启用和 UnconstrainedVBR 8,000,000 bps。样本日志支持 HW=true/false 两组配置均产出文件，样本流信息无法确认实际选中的硬件编码器。8 Mbps 是设定目标，候选默认样本的实测整轨视频码率约 3.77 Mbps。阶段验收仍缺 P1 中的运动对照与手动停录证据。

主要复测命令如下。使用工程内工具的实际绝对路径作为 `$ffprobe` 和 `$ffmpeg`，以样本路径代入 `$sample`。

```powershell
& $ffprobe -v error -show_streams -show_format -show_entries 'stream=index,codec_type,codec_name,profile,width,height,avg_frame_rate,r_frame_rate,bit_rate:format=duration,size,bit_rate' -of json $sample
& $ffprobe -v error -select_streams v:0 -show_frames -show_entries 'frame=pts_time' -of json $sample
& $ffprobe -v error -select_streams v:0 -show_packets -show_entries 'packet=pts_time,size' -of json $sample
& $ffprobe -v warning -select_streams a:0 -show_packets -show_entries 'packet=pts_time,duration_time,flags,size' -of csv=p=0 $sample
& $ffmpeg -hide_banner -nostats -v info -i $sample -vf 'blackdetect=d=0.5:pix_th=0.1' -af volumedetect -f null NUL
& $ffmpeg -v error -ss 7.5 -i $sample -map 0:v:0 -frames:v 1 -f framehash -
```

本轮复测覆盖保留样本、历史日志和本轮构建，迁入后未启动新录制。完整会话服务、输出提交和关窗流程按第 2、3 步实施及验收。现有延期项仍有效。
