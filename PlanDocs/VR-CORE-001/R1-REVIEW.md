# 当前方案独立审核（REVIEW）

- **Topic ID**　`VR-CORE-001`
- **Round**　第 1 轮
- **Reviewer**　Codex（独立审核方）
- **Date**　2026-12-08

## 本轮核对了什么

- 核对 [PROPOSAL.md](R1-PROPOSAL.md)、[STATUS.md](R1-STATUS.md)、[DECISIONS.md](../DECISIONS.md) 与 [PlanDocs 规则](../README.md)。提案与送审状态均为 `VR-CORE-001` 第 1 轮，决定文件暂无采纳记录。本次用户授权为独立审核和回写。Windows 全屏、仅系统音频、MP4、默认 30 FPS 及 C# / WPF / ScreenRecorderLib 路线均由提案转述，作为本轮需求输入。主屏限定、8 Mbps、分段 MP4、运行时版本和发布形态属于待审方案。
- 在 `D:\TEmp\VideoRecord` 搜查工作区文件（含隐藏目录），核对 `Tools/BuildPanel.bat`、`Tools/Scripts/BuildPanelServer.py` 和 CRDocs 交接入口。复查 `dotnet --info`、Windows 版本及当前会话的显示器枚举。另用 `python -B -c "import runpy; runpy.run_path('Tools/Scripts/BuildPanelServer.py')"` 检查面板模块能否加载，命令在启动服务前退出。
- 从启用的 nuget.org 读取版本索引，并从同源下载 7.0.1。核对包内 `build/ScreenRecorderLib.targets`、`build/x64/ScreenRecorderLib.xml` 和按架构打包的 DLL。对照标签源码中的 `Options.h`、`AudioSources.h`、`RecordingSources.h`、`Recorder.cpp`，以及原生层的 `OutputManager.cpp`、`RecordingManager.cpp` 和上游示例。用本机 SDK 对包内 `PlatformCheck` 做了独立对照测试。 [NuGet 7.0.1](https://www.nuget.org/packages/ScreenRecorderLib/7.0.1) · [v7.0.1 源码](https://github.com/sskodje/ScreenRecorderLib/tree/v7.0.1)

## 属实

- 本机为 Windows 10 专业版 22H2（10.0.19045，x64），SDK 为 9.0.304，Windows Desktop Runtime 包含 8.0.19。当前会话枚举到一个主屏。该枚举只反映当前会话，未验证物理像素、缩放或多屏行为。
- 工作区暂无解决方案、应用项目或录制测试。单 WPF 工程、独立录制服务及 x64 路线可继续验证。7.0.1 包可从本机下载，上游提供主屏来源和系统输出回环接口，原生代码通过 Media Foundation 写入 MP4，本方案可继续沿无外部 FFmpeg 二进制的路线做验证。 [7.x 使用指南](https://github.com/sskodje/ScreenRecorderLib/wiki/Quickstart-guide-v7.x.x-and-newer) · [原生输出实现](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/OutputManager.cpp)

## 不成立或说重了

- **R1-01 — 运行时与系统支持范围（第 1 步）**。.NET 8 和 9 均于 2026-11-10 结束支持，已安装的 SDK 和桌面运行时只能证明本机环境现状。当前 Windows 10 Pro 22H2 也未列入微软现行 .NET 10 客户端支持表。最小修正是优先评估 `net10.0-windows`，写明所需 x64 SDK、正式验收的受支持 Windows 版本和本机兼容性测试的边界。如确需沿用 .NET 8，提案应写明用途、退出条件并请求用户确认。 [微软 .NET 8/9 生命周期公告](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/) · [微软 Windows 支持表](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions)
- **R1-02 — NuGet 平台选择及运行先决条件（第 1 步）**。7.0.1 使用包内 targets 按 MSBuild `Platform` 注入架构对应的 DLL。对该文件直接运行 `dotnet msbuild ScreenRecorderLib.targets -t:PlatformCheck -p:PlatformTarget=x64 -p:RuntimeIdentifier=win-x64`，附加 `-p:Platform=AnyCPU` 时报告平台错误（退出码 1），附加 `-p:Platform=x64` 时通过（退出码 0）。包内没有按 `net8.0-windows` 分组的库资产，上游 .NET 8 控制台示例使用项目引用。应固定 7.0.1 候选，给出解决方案和项目的 x64 映射及显式构建命令，例如 `dotnet build VideoRecord.sln -c Release -p:Platform=x64`。若交付发布目录，再明确 `win-x64` RID 与部署模式。把 x64 VC++ Redistributable、Media Foundation（Windows N/KN 需 Media Feature Pack）和从独立输出目录加载 Recorder 列入首步验证。 [包与先决条件](https://www.nuget.org/packages/ScreenRecorderLib/7.0.1) · [包构建目标](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/Nuget/ScreenRecorderLib.targets) · [上游 .NET 8 示例工程](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/TestConsoleAppDotNetCore/TestConsoleAppDotNetCore.csproj)
- **R1-03 — 7.x 音频配置与默认设备语义（第 1、2 步）**。7.x 已改用 `AudioOptions.AudioSources`，旧 `IsOutputDeviceEnabled` / `IsInputDeviceEnabled` 不适用。开启 `IsAudioEnabled` 后只加入当次解析出的 `LoopbackAudioSource.Default`，并明确选取 `DisplayRecordingSource.MainMonitor`。两种来源都可能返回空值。应把「跟随默认输出」定义为每次开始时选取，说明录制中换设备的边界，并为无输出设备给出可验收行为，建议报错且不开始录制。另测设备正常但播放静音的情况。 [7.0.0 破坏性变更](https://github.com/sskodje/ScreenRecorderLib/releases/tag/v7.0.0) · [音频设备实现](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/AudioSources.h) · [主屏来源实现](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/RecordingSources.h)
- **R1-04 — 分段 MP4 和编码回退的证据（第 1、4 步）**。属性位于 `VideoEncoderOptions.IsFragmentedMp4Enabled`。源码证明会选择 fragmented MP4 sink。异常终止后能保留多少内容、是否能定位播放、硬编码失败后能否继续录制，均需实测。最小修正是把普通 MP4 与分段 MP4 的正常收尾、播放和定位比较前移至首步。若保留分段默认，再用测试样本记录主动终止进程后的可播放范围。硬编码失败应有明确报错或验证过的软件编码路径。 [编码选项](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/Options.h) · [原生输出实现](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/OutputManager.cpp) · [录制失败处理](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp)

## 遗漏

- **R1-05 — 停录和文件安全（第 2、3 步）**。上游 `Stop()` 发出结束请求，`Idle` 回调可早于终态回调。最小修正是让按钮停录与关闭窗口等待同一次收尾，以 `OnRecordingComplete` 或 `OnRecordingFailed` 判定结果。明确回调迟到、超时和失败时的提示与释放策略，覆盖刚开始录制时关闭、停录中再次关闭以及失败后重试。同秒命名还可能碰撞，应确保原有文件不被覆盖，并说明失败时如何处理该次输出。 [Recorder 接口实现](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/Recorder.cpp) · [终态回调顺序](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp)
- **R1-06 — 可复现的验收（第 1、4 步）**。把 30 FPS 明确为固定帧率或目标帧率，并约定检查方法。7.0.1 的 `IsFixedFramerate` 默认关闭。验收记录应包含播放器及版本、实际视频尺寸与帧时间戳、H.264/AAC 轨道，以及开头和结尾的可见可听同步标记与允许偏差。用可识别的系统播放声和独立的麦克风声音核对采集范围，并至少安排一条长于 10–15 秒的样本检查漂移。两次启停和进程退出只能验证明显的占用和残留，将验收表述收窄至这些可观测项。 [编码帧率选项](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/Options.h)
- **R1-07 — 构建面板与送审基线（第 1、4 步）**。当前目录及其祖先无 Git 工作树，`git status` 和 `git diff --check` 均未能运行。面板当前仅登记 Git 检查任务，模块加载实测在第 37 行因 `false` 触发 `NameError`，第 40 行还有同类写法。建议第 1 步先明确代码送审使用的 Git 基线和 CLI 命令。面板接入可延期，若保留在 MVP 配套范围内，应先恢复加载并验证其任务。另将提案的行数规则更正为 1000 行预警、1500 行硬上限。 [构建面板脚本](../../Tools/Scripts/BuildPanelServer.py#L30) · [项目规则](../../.claude/Rules.md#代码与协作硬约束)

## 顺序

1. 明确运行时、正式支持的 Windows 版本及 Git 基线。用固定版本做最小 x64 WPF 验证，记录还原、编译、从输出目录加载、主屏加系统回环、正常停录与播放的结果。对照两种 MP4 并验证无音频输出时的可预期行为。依据结果确定默认容器和编码失败处理，再进入服务开发。
2. 实现录制服务和文件输出，保证首尾回调归属、防重入、终态等待和重复录制安全。验证成功、失败和重试。
3. 接入 WPF 界面。关闭窗口与按钮停录复用同一收尾路径，验证启动中关闭、重复关闭和失败提示。
4. 在约定的验收环境验证音画、帧率、主屏与缩放、静音、关闭和连续录制，保留可复核结果。运行 Git 检查并按 CRDocs 送审。面板接入按修订后的范围处理。

## 未核实

- 只执行了 NuGet 下载、包检查和独立平台目标测试。现有工作区尚无应用工程，未执行完整项目还原、构建、发布或 DLL 加载。未验证 `.NET 10 + 7.0.1` 的运行兼容性、目标机所需依赖或本机 Windows ESU 状态。
- 未执行实机录屏，也未运行上游录制测试。主屏物理像素、高 DPI/多屏、默认回环和静音行为、GPU 编码及软件路径、MP4 播放/定位与异常终止恢复、帧率和音画同步均待按修订计划验证。

## 结论

`CHANGES_REQUESTED`。可以保留 C#、WPF、ScreenRecorderLib 与 x64 作为候选。提案方应先修订运行时与系统支持范围、包平台和录制配置，再把最小实录验证前移。请 Antigravity 归档第 1 轮稿件，在第 2 轮逐条回应 **R1-01 至 R1-07** 后重新送审。
