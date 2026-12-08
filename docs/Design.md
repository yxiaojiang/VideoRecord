# VideoRecord MVP v1 详细设计

**话题** `VR-CORE-001` · **采纳日期** 2026-12-08

本文给出 MVP 实现契约。执行顺序、实测条件和送审证据见 [开发计划](DevelopmentPlan.md)。范围依据见 [采纳决定](../PlanDocs/DECISIONS.md) 和 [终审](../PlanDocs/VR-CORE-001/R3-REVIEW.md)。

## 产品范围与运行环境

- 在 Windows 上录制当前主显示器的全屏画面，只采集开始录制时的默认系统播放端点。输出 H.264 视频和 AAC 音频的 MP4，目标 30 FPS。每次开始时重新解析主屏和默认播放端点。录制过程中不跟随默认设备切换。
- 一个位于桌面的 WPF 窗口提供开始、停止、录制时长、当前状态、保存目录选择和打开目录。启动、停录、文件提交失败均有可读提示。
- 采用 C#、`net10.0-windows`、WPF、固定版 `ScreenRecorderLib 7.0.1`。解决方案与项目只配置 x64。项目设定 `UseWPF=true`、`Platforms=x64`、`PlatformTarget=x64`、`RuntimeIdentifier=win-x64`。从编译输出目录运行，依赖 x64 .NET Desktop Runtime 10、x64 VC++ Redistributable 和 Windows Media Foundation。Windows N/KN 需要 Media Feature Pack。 [NuGet 7.0.1](https://www.nuget.org/packages/ScreenRecorderLib/7.0.1)
- Windows 10 专业版 22H2 x64 是本机兼容性验证环境。拟支持仍受微软 .NET 10 支持的 Windows 11 x64 版本，各版本通过验收后才列入已验证范围。 [微软 .NET Windows 支持表](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions)
- 区域和窗口录制、多屏切换、麦克风、暂停、全局快捷键、托盘、剪辑、转码、安装包和独立发布包留作后续需求。FFmpeg 与 ffprobe 均不随应用交付。

## 工程结构

以一个 `VideoRecord.sln` 和一个 WPF 应用工程 `src/VideoRecord.App/VideoRecord.App.csproj` 为起点。录制状态、文件和原生资源归服务管理。

| 文件 | 职责与生命周期 |
| --- | --- |
| `Models/RecordingConfig.cs` | 保存输出目录和第 1 步选定的录制配置，每次开始将当前值固定为会话快照 |
| `Models/RecordingState.cs` | 定义可观察的录制状态 |
| `Services/IScreenRecordingService.cs` | 提供开始、停止和可观察状态的契约 |
| `Services/ScreenRecordingService.cs` | 管理会话、录制库调用、终态回调、后台释放和文件提交。每次开始创建一个 Recorder |
| `ViewModels/MainViewModel.cs` | 绑定服务状态、录制计时、按钮可用性、目录选择及界面提示。窗口退出时停止计时和状态订阅 |
| `MainWindow.xaml`、`MainWindow.xaml.cs` | 布局与窗口关闭协调。关窗和停止按钮走同一个收尾流程 |

## 录制配置

| 配置 | 初始值与决定方式 |
| --- | --- |
| 画面 | `DisplayRecordingSource.MainMonitor`。若返回空值，提示后结束本次启动 |
| 音频 | `AudioOptions.IsAudioEnabled = true`，`AudioOptions.AudioSources` 仅加入 `LoopbackAudioSource.Default`。无播放端点时提示并结束，且不创建录制文件 |
| 视频编码与码率 | 显式使用 `H264VideoEncoder`。8 Mbps 是首轮比较的建议目标。第 1 步记录码率控制模式和实测视频码率。默认 `Quality` 模式下单独设置 `Bitrate` 无法确认样本达到 8 Mbps |
| 音频编码 | AAC。以实录流信息核验 |
| 帧率 | `VideoEncoderOptions.Framerate = 30`。优先试 `IsFixedFramerate = true`，按开发计划里的帧间隔门槛判定，再决定是否评估 VFR |
| 容器 | `VideoEncoderOptions.IsFragmentedMp4Enabled` 由第 1 步播放、定位与异常恢复结果决定 |
| 编码路径 | 首先验证 `IsHardwareEncodingEnabled = true`，再用 `false` 独立验证软编。运行时硬编失败显示错误，自动软编回退留待后续 |

默认码率控制方式见 [H.264 编码器选项](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/VideoEncoders.h#L49)。

## 会话与状态

每次开始分配单独的会话编号，持有当次配置、Recorder、临时路径、事件订阅和完成任务。服务在同一同步边界内认领当前会话和收尾任务，锁内只进行状态更新及所有权移交。库回调携带会话身份，界面更新通过 WPF Dispatcher 异步派发。迟到回调只能更新所属会话，不能改写后来会话、覆盖已提交结果或触发第二次清理。

| 状态 | 操作与转换 |
| --- | --- |
| `Idle` | 接受开始请求。预检目录、主屏和播放端点，转为 `Starting` |
| `Starting` | 等待库确认开始或报告失败。关窗请求记为待关闭，开始成功后立即进入同一停止流程，启动失败则交由清理 |
| `Recording` | 启动计时，允许停止。开始和目录切换保持禁用 |
| `Stopping` | 首次调用 `StopAsync()` 请求库停止。后续停止、关窗共享同一个任务。以 `OnRecordingComplete` 或 `OnRecordingFailed` 获取结果，库的 `Idle` 回调仅用于观察 |
| `CleaningUp` | 后台释放 Recorder，处理录制文件与事件订阅。此时禁止新录制 |
| `Error` | 显示失败原因及仍可访问的文件路径。旧会话清理完成后允许重试 |

停录超过 15 秒未收到终态时提示仍在收尾，UI 保持响应。启动状态长时间无结果或终态已到但释放延迟时也应显示实际阶段，允许用户请求关闭。库调用、原生释放和文件处理不得同步阻塞 Dispatcher。15 秒为提示阈值，释放耗时由实测记录。清理期间再次关闭时，用户可继续等待，或在确认本次输出可能损坏后强制退出。

主动释放可以抑制原生终态回调。若进入主动释放分支，后台清理依释放结果推进，不能无限等待可能已被抑制的回调。缺少有效成功回调的会话按失败或结果未知处理。释放尚未返回时保留临时文件并保持清理状态。 [原生录制管理器](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L113) · [终态回调条件](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L365)

## 输出与文件所有权

1. 用 `Environment.SpecialFolder.MyVideos` 解析实际“视频”目录，再拼接 `VideoRecord`。首次必要时创建目录。目录无效或不可写时停止启动并说明原因。
2. 录制前用 `FileMode.CreateNew` 实际占用当前输出目录里的 `.Record_yyyyMMdd_HHmmss_<pid>_<随机串>.tmp.mp4`。确认临时名冲突时生成新名，其他创建失败直接返回。路径重载下关闭占用句柄后将已创建的路径交给库，保留该文件以防其他协作实例选中同名。若实录验证选择流重载，则按库的释放时机管理已打开的流。 [Recorder 重载](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/Recorder.cpp#L527)
3. 收到有效成功回调、完成释放且文件非空后，以同目录 `File.Move(tempPath, finalPath, overwrite: false)` 提交到 `Record_yyyyMMdd_HHmmss.mp4`。确认目标名冲突时试 `_1`、`_2` 等后缀。目录消失、权限错误或其他 I/O 失败应终止移动，保留临时文件并显示位置。 [File.Move](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.move?view=net-10.0)
4. 录制失败或终态未知时，在释放完成后把非空输出尽可能保留为 `Record_yyyyMMdd_HHmmss_incomplete[_N].mp4`，仍使用无覆盖移动。释放后确认属于本次会话且为零字节的临时文件可以删除。强制退出后可能遗留临时文件，后续启动不得把它认领为已完成的录制。

## 验收证据边界

前轮证据覆盖临时 .NET 10 x64 WPF 工程的构建、从原目录及复制目录加载、Recorder 创建与设备枚举，也覆盖本机临时文件的无覆盖移动。真实录制、录制中故障后的释放、应用双实例提交、多种 MP4 的兼容性及 Windows 11 测试按开发计划取证。
