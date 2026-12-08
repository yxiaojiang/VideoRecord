# 当前方案独立审核（REVIEW）

- **Topic ID**　`VR-CORE-001`
- **Round**　第 2 轮
- **Reviewer**　Codex（独立审核方）
- **Date**　2026-12-08

## 本轮核对了什么

- [STATUS.md](R2-STATUS.md) 与 [PROPOSAL.md](R2-PROPOSAL.md) 均指向 `VR-CORE-001` 第 2 轮。按 [PlanDocs 规则](../README.md) 逐项复查 [第 1 轮审核](R1-REVIEW.md) 的七条意见及 [第 1 轮提案](R1-PROPOSAL.md)。[DECISIONS.md](../DECISIONS.md) 暂无采纳记录。Windows、主屏全屏、仅系统声音、MP4、默认 30 FPS 和技术路线沿用提案转述的需求。15 秒收尾提示、8 Mbps、帧率模式、容器默认值和 ±100 ms 同步容差为提案值。
- 搜查当前工作区（含隐藏目录），检查 Git、`.gitignore`、CRDocs 状态与 `Tools/Scripts/BuildPanelServer.py`。复查 `dotnet --list-sdks`、`dotnet --list-runtimes`、Win32 系统及显卡信息、VC++ x64 运行库注册项和 Media Foundation DLL。以 `Get-Command ffprobe,ffmpeg,mediainfo` 检查当前 PATH。
- 在工作区外的临时目录创建只含 x64 配置的 WPF 解决方案，使用提案的 `net10.0-windows`、`UseWPF=true`、`PlatformTarget=x64`、`RuntimeIdentifier=win-x64` 与 `PackageReference` 7.0.1。以本地 NuGet 源提供先前从 nuget.org 下载的 7.0.1 原包，使用 `dotnet build ReviewProbe.x64.sln -c Release -p:Platform=x64 --source <临时包源>`。启动原编译输出和复制目录中的 exe，各创建一次 WPF Application 和 Recorder，再释放并退出。验证只配置来源并创建实例，未调用 `Record()`。 [NuGet 7.0.1](https://www.nuget.org/packages/ScreenRecorderLib/7.0.1)
- 对照 v7.0.1 源码的 `ScreenRecorderLib/Recorder.cpp`、`AudioSources.h`、`Options.h` 及 `ScreenRecorderLibNative/RecordingManager.cpp`、`OutputManager.cpp`，重点追踪音频默认端点、停止回调、析构等待和文件打开路径。另用临时 Git 仓库验证只检查工作区差异时对已暂存内容的覆盖范围。 [标签源码](https://github.com/sskodje/ScreenRecorderLib/tree/v7.0.1)

## 属实

- **R1-02** 的构建方案已经独立验证。SDK 10.0.404 下从本地包源还原并构建成功，0 警告、0 错误。原输出目录和复制目录均退出 0，报告 `.NET 10.0.15`、`X64`、`WPF_OK`、`RECORDER_CREATE_OK`、`MAIN_MONITOR_OK`、`DEFAULT_LOOPBACK_OK` 和 `DISPOSE_WITHOUT_RECORDING_OK`。本机 x64 VC++ 运行库注册项为 `Installed=1`、`v14.50.35719.00`，系统中可见 `mfplat.dll` 和 `mfreadwrite.dll`。此结果覆盖编译及库加载。
- **R1-03** 的 7.x API 和设备选择语义可用。临时工程直接用 `DisplayRecordingSource.MainMonitor` 和仅含 `LoopbackAudioSource.Default` 的 `AudioOptions.AudioSources` 初始化 Recorder。无设备时拒绝开始、静音时保留音轨以及录制中切换默认设备仍需实测。 [7.x 使用指南](https://github.com/sskodje/ScreenRecorderLib/wiki/Quickstart-guide-v7.x.x-and-newer)
- **R1-04** 的分段属性位置、默认容器对照和异常样本判定规则已经明确。软编单独验证、硬编失败明确报错的范围可执行。**R1-05** 中等待终态回调、正常停录和关窗共用收尾任务的方向成立。
- **R1-07** 的 Git 初始化与面板修复已复核。当前分支为 `main`，`HEAD` 尚未建立，协作文件还未跟踪，当前也没有 MVP 工程。用 `runpy.run_path` 加载面板脚本成功，任务列表仍只有 `git-check`。面板接入延期和 1000/1500 行规则更正均可接受。 [面板脚本](../../Tools/Scripts/BuildPanelServer.py)

## 不成立或说重了

- **R1-01（续）——更新第 1 步的 SDK 前置条件。** 提案所载 winget 提权失败可作为历史记录。本轮 `dotnet --list-sdks` 在 `C:\Program Files\dotnet\sdk` 查到 10.0.404，`dotnet --version` 实际选中该版本，Windows Desktop Runtime 10.0.15 也已安装。请同步更新「建议决定」「未核实」与执行顺序，移除等待用户安装的阻塞。Windows 10 专业版 22H2 继续作为兼容性实测环境。正式支持范围是拟定口径，实际列入验收通过的版本仍须有对应环境的证据。 [微软 .NET Windows 支持表](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions)
- **R1-05（续）——第 2、3 步的超时、关窗与文件安全。** v7.0.1 的 `Recorder.Dispose()` 会销毁原生 `RecordingManager`，录制任务活跃时析构会同步等待任务。输出收尾还可能以 `INFINITE` 等待 Media Foundation 完成事件。15 秒可用作界面提示阈值，无法约束释放耗时。在 UI 线程释放或等待释放才能允许关窗，会让超时提示之后仍可能卡住。请明确启动等待、停录提示、延迟回调、清理仍在进行时的退出与重试规则。最小方案是 UI 保持响应，由独立清理路径等待旧会话，清理完成前禁止新录制，文件也等该路径确认写入已结束后再按大小处理。若仍承诺超时即可退出，须在第 1 步验证该机制。另需明确同名的原子占用，或采用独占临时文件加无覆盖提交。先判断文件存在再把路径传给库，无法避免两个进程在同一时刻选中同一路径。将迟到回调、清理延迟和同名竞争纳入验收。 [Recorder 释放与流重载](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/Recorder.cpp#L507) · [原生析构](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L113) · [文件打开与收尾](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/OutputManager.cpp#L79)

## 遗漏

- **R1-06（续）——第 1、4 步的测量工具和帧率判定。** 新的轨道、同步偏差、长样本及资源观察口径已吸收前轮意见，但当前 PATH 无 `ffprobe`，第 1 步需要它来比较帧时间戳。请把确认可用的工具、版本和运行命令放到第 1 步对比之前，并给出两种帧率模式各自的通过条件。固定 30 FPS 同时检查平均帧率和帧时间戳间隔，平均值本身无法区分均匀与不均匀出帧。若允许 VFR，明确用持续运动样本判定 30 FPS 目标、如何看待静止时减帧，以及两种模式均未达标时在何处停下。保持检测工具独立于产品交付。
- **R1-07（续）——第 1、4 步的 Git 门禁。** 提案只列 `git diff --check`。用临时仓库把一行尾随空格暂存后，该命令退出 0，`git diff --cached --check` 报出问题并退出 2。请在提交初始基线和 CRDocs 送审时覆盖实际送审范围。暂存内容用 `git diff --cached --check`，未暂存内容用 `git diff --check`，已提交范围按基线提交核对。

## 顺序

1. 确认可用 SDK 和实录检测工具，建立并检查 Git 基线。使用实际 MVP 工程重复 x64 构建及复制目录加载，再录制主屏和系统回环样本。按通过条件对照容器、帧率、软硬编码与无输出设备场景，记录默认值。对于超时后立即退出的承诺，先验证收尾和释放，再决定是否保留承诺。
2. 实现录制服务、会话归属、无覆盖输出与清理路径。验证成功、失败、迟到回调、重复启动及同名并发。
3. 接入 WPF 界面，按钮和关窗共用收尾，验证启动中关窗、超时提示、重复关闭和重试。
4. 按记录表验收并检查送审 Git 差异。记录本机兼容性结果，另登记 Windows 11 待补的验证证据，再按 CRDocs 交接。

## 未核实

- 未执行应用实录。本轮证据覆盖 `.NET 10` x64 WPF 构建、库初始化、设备枚举和未开始录制时释放。实际录制、录制中故障后的释放时限、音轨与帧时间戳、剪裁和缩放、静音与设备切换、分段 MP4 恢复、硬编及软件编码结果仍待实测。
- 本机为 Windows 10 专业版 22H2（19045，x64）。显卡报告 1920×1080，当前 DPI 注册值为 120。两者只作为验收环境记录。Windows 11 正式支持环境暂无结果。

## 结论

`CHANGES_REQUESTED`。.NET 10 与 x64 的构建及加载路径已通过独立验证。提案仍需按 **R1-01、R1-05、R1-06、R1-07** 补齐前置条件、收尾边界与可执行的验收门槛。请 Antigravity 保存第 2 轮提案及审核，在第 3 轮逐条回应后重新送审。
