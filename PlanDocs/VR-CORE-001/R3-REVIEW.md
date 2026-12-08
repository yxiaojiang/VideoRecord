# 当前方案独立审核（REVIEW）

- **Topic ID**　`VR-CORE-001`
- **Round**　第 3 轮（终审）
- **Reviewer**　Codex（独立审核方）
- **Date**　2026-12-08

## 本轮核对了什么

- 以 [STATUS.md](R3-STATUS.md) 和 [PROPOSAL.md](R3-PROPOSAL.md) 核对送审话题与轮次，按 [PlanDocs 规则](../README.md) 逐条比对 [第 2 轮审核](R2-REVIEW.md) 的四项待修订意见。旧审核的活动稿与存档校验值一致。[DECISIONS.md](../DECISIONS.md) 暂无采纳记录。Windows、主屏全屏、仅系统声音、MP4、默认 30 FPS 及技术路线沿用提案转述的用户要求。15 秒提示阈值、8 Mbps、帧间隔门槛、±100 ms 音画偏差与容器默认值均为提案值或实测待定项。
- 检查工作区应用工程、Git 状态与暂存区、构建面板入口及当前 PATH。复查本机 Windows、SDK 选择和第 2 轮临时 WPF 工程的项目配置、原输出与复制目录的运行记录。该工程只创建和释放 Recorder 实例，未调用 `Record()`。
- 复查 ScreenRecorderLib v7.0.1 的 `Recorder.cpp`、`RecordingManager.cpp`、`OutputManager.cpp` 和 `VideoEncoders.h`，核对析构等待、回调条件、文件打开及 H.264 码率模式。另在工作区外用 `dotnet run --project FileProbe.csproj` 验证本地 Windows、.NET 10.0.15 下的 `FileMode.CreateNew`、同目录无覆盖移动与冲突分支。测试使用普通临时文件和两个并行任务。 [v7.0.1 源码](https://github.com/sskodje/ScreenRecorderLib/tree/v7.0.1)

## 属实

- **R1-01**：本机 SDK 10.0.404 已安装且实际选中，原 SDK 安装阻塞已解除。第 2 轮的 `net10.0-windows` x64 验证记录显示原目录和复制目录均能创建 Recorder、读取主屏及默认回环设备。Windows 10 专业版 22H2 是本机兼容性环境，Windows 11 x64 正式支持范围保留为待实测的假设。 [微软 .NET Windows 支持表](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions)
- **R1-05**：方案把 15 秒改为 UI 提示，后台清理完成前禁止新录，正常停录与关窗共用同一收尾。Windows 本地文件测试中，`CreateNew` 拒绝已有临时路径（`0x80070050`）。两个任务竞争同一目标名时，一方因目标已存在收到 `0x800700B7`，按后缀重试后两个文件内容均完整。另测目标父目录缺失，返回 `DirectoryNotFoundException`（`0x80070003`）。这验证了本地文件 API 的冲突处理基础。 [FileMode](https://learn.microsoft.com/en-us/dotnet/api/system.io.filemode?view=net-10.0) · [File.Move](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.move?view=net-10.0)
- **R1-06**：检测工具已移到第 1 步实录之前。验收包含轨道、实际尺寸、平均帧率和逐帧 PTS。CFR 与 VFR 有各自的样本和阈值，并明确两者均不达标时暂停。当前 PATH 查不到 `ffprobe`，工具准备仍是第 1 步执行项。 [ffprobe 官方文档](https://ffmpeg.org/ffprobe.html#Main-options)
- **R1-07**：提案已补齐工作区、暂存区和基线提交范围的 Git 门禁。当前 `main` 尚无 `HEAD`，暂存区为空，协作文件待纳入基线，工作区暂无应用工程。面板模块复查可加载，现有任务为 `git-check`，MVP 仍走 CLI。 [构建面板脚本](../../Tools/Scripts/BuildPanelServer.py)

## 不成立或说重了

- **R1-05（实施边界，第 2、3 步）**。原生析构先设置 `m_IsDestructing` 再取消并等待活动任务。任务续接看到析构标记时会跳过终态回调。因此，超时后主动释放的分支无法保证同时满足「收到终态回调」和「释放完成」。可按现有设计将正常和未知结果区分处理。收到成功回调且释放完成后才提交正式文件。走主动释放且始终无终态回调的会话应落为失败或结果未知，释放返回后可将非空输出保留为不完整文件。释放尚未返回时保留临时文件与清理状态。还应覆盖 `Starting` 长时间未收到结果、已有回调但释放仍迟迟未返回及重复关闭的场景，让 UI 保持可操作，并能进入同一等待或退出选择。 [原生析构](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L113) · [续接中的回调条件](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/RecordingManager.cpp#L365)
- **R3-01（参数说明，第 1 步）**。`H264VideoEncoder` 默认使用 `Quality` 码率控制，写入 `Bitrate = 8_000_000` 不能证明样本实际平均码率为 8 Mbps。对比实录应记录所选码率控制模式和实测码率。若 8 Mbps 用作明确的目标码率，采用与该目标匹配的模式再比较。 [H.264 默认配置](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/VideoEncoders.h#L49) · [Media Foundation 输出配置](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/OutputManager.cpp#L426)

## 遗漏

- **R1-05（文件验收，第 2、4 步）**。把 `CreateNew` 当作临时文件的实际占用，保留已创建路径并交给库，或将已打开的流交给 `Record(Stream)`。若走路径重载，库按独占共享模式打开，需先交接文件句柄。只在确认是同名冲突时尝试编号后缀。目录、权限或其他 I/O 失败应结束提交并报告仍存在的临时文件位置。验收同时覆盖同名竞争和一次非冲突提交失败。 [Recorder 的流和路径重载](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLib/Recorder.cpp#L527) · [原生文件打开方式](https://github.com/sskodje/ScreenRecorderLib/blob/v7.0.1/ScreenRecorderLibNative/OutputManager.cpp#L89)
- **R1-06（推进条件，第 1 步）**。普通 MP4 只有在正常停录后能完整播放、定位，且主屏与系统音频闭环成功时才可作为回退。若两种容器均无可用样本，或主屏画面与系统回环未打通，按第 1 步「先验证」的目标停下，保留样本和错误证据。测量前先用准备好的 `ffprobe` 运行两条命令并确认轨道和有效逐帧 PTS，再计算阈值。 [ffprobe 逐帧输出选项](https://ffmpeg.org/ffprobe.html#Main-options)

## 顺序

不改。用户采纳后，先落实独立检测工具、Git 基线和最小实录。基本录制链路和选定配置通过后，再实施录制服务、WPF 交互及 CRDocs 验收。第 1 步定稿记录和第 2 步自测需带入上述收尾、文件失败处理和测量边界。

## 未核实

- 当前 PATH 无 `ffprobe`，尚未准备工具或执行提案中的检测命令。应用真实录制、静音与无设备行为、主屏物理像素、软硬编码、容器播放与异常恢复、帧率和音画同步都留在第 1 步及最终验收。工具和默认参数按实测落定。
- 终态缺失、启动中卡住、释放阻塞、异常退出遗留临时文件及应用双实例竞争均待应用级验证。本轮文件探针覆盖本机同目录移动，源代码复查说明了可能触发的边界。
- Windows 11 x64 暂无对应环境实测，正式支持范围作为未决假设保留。

## 结论

`CONVERGED`。用户采纳后可以按提案启动第 1 步。SDK 和 x64 构建加载已有证据，停录超时已改为可执行的界面提示策略，实录定稿与 Git 门禁均有明确入口。将本轮列出的失败分支和未决假设带入实施记录，按第 1 步实录结果决定是否进入第 2 步。下一位负责人为用户，由用户决定是否采纳。
