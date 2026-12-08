# VideoRecord MVP v1 开发计划

**话题** `VR-CORE-001` · **基线日期** 2026-12-08

新对话从 [当前活跃计划](../.claude/Plan.md) 开始。实现契约见 [详细设计](Design.md)，代码审查按 [CRDocs](../CRDocs/README.md) 交接。

## 第 1 步　工具、基线与最小实录

1. 检查 `dotnet --version` 与 `dotnet --list-sdks`。本机已确认 SDK 10.0.404。确认 VC++ x64 运行库、Media Foundation、测试用户的主屏和默认播放端点。准备独立的 `ffprobe`，取得必要的下载或安装授权，在项目目录外存放并记录绝对路径、版本和来源。
2. 以本次文档和协作文件的首次提交作为 Git 基线，开发时确认工作树状态并记录其提交哈希。若新对话从这个提交开始，直接沿用基线。
3. 创建 `VideoRecord.sln` 和 `src/VideoRecord.App`，配置 .NET 10 WPF 与 x64，再加入固定版本的 `ScreenRecorderLib 7.0.1`。如使用模板，先创建工程和解决方案，再把 `Debug|x64`、`Release|x64` 映射到项目 x64，移除 Any CPU，最后执行标准构建。

```powershell
dotnet new sln --name VideoRecord --format sln
dotnet new wpf --framework net10.0 --name VideoRecord.App --output src/VideoRecord.App --no-restore
dotnet sln VideoRecord.sln add src/VideoRecord.App/VideoRecord.App.csproj
# 完成 x64 平台映射、RID 和包版本配置后执行构建
dotnet build VideoRecord.sln -c Release -p:Platform=x64
```

4. 用最小 WPF 工程配置主屏、系统回环、H.264/AAC、目标 30 FPS，打通创建、开始、正常停止、终态和写盘。记录进程架构、运行时版本以及 `Stop()` 到终态和 `Dispose()` 的耗时。完整复制构建输出到另一个目录，重新验证加载和最小录制。
5. 用安全的测试画面和系统测试音频，比较容器、帧率、软硬编码和无播放端点行为。每组只改变当前测试变量。记录操作系统、显示器实际像素、缩放、显卡与驱动、播放器版本、配置和命令。确认输出目录和验收样本均能复核。

### 轨道和时间戳

先用一条可播放的测试样本确认命令能读出预期的视频轨、音频轨及有效帧 PTS。执行时用实际工具路径和文件路径。

```powershell
& $ffprobe -version
& $ffprobe -v error -show_streams -show_format -show_entries 'stream=index,codec_type,codec_name,width,height,avg_frame_rate,r_frame_rate,bit_rate:format=duration,size,bit_rate' -of json $samplePath
& $ffprobe -v error -select_streams v:0 -show_frames -show_entries 'frame=pts_time' -of json $samplePath
```

按显示时间戳计算相邻帧间隔，报告有效样本数、各阈值覆盖率和最大间隔。缺失时间戳的样本需补证，容器总码率与视频轨码率分开记录。

| 模式 | 样本 | 本阶段通过标准 |
| --- | --- | --- |
| CFR（优先） | 15 秒，约 5 秒静止加 10 秒连续运动 | 平均 30 ± 0.5 FPS，至少 95% 帧间隔位于 28.3–38.3 ms，最大间隔 ≤ 100 ms |
| VFR（CFR 未通过时） | 15 秒持续运动 | 平均 28.5–30.5 FPS，至少 95% 帧间隔 ≤ 50 ms。允许静止时减帧，并记录为目标 30 FPS VFR |

录制普通 MP4 和分段 MP4，用同一播放器验证正常停录后的播放、时长与拖动定位。分段样本另做一次在测试录像中主动结束进程的恢复验证，记录已写部分的可播放范围。分段 MP4 同时满足正常使用和恢复要求时才作为默认。普通 MP4 回退也要通过正常停录、播放和定位。

**进入第 2 步的条件**。实际 MVP 工程可构建和加载，主屏画面与系统回环音频闭环，至少一种 MP4 容器通过，CFR 或 VFR 至少一项达标。确认默认配置并记录到 CRDocs。任一基础条件未通过就停在第 1 步，保留原始数据和错误，定位后再继续。软编可用性单独记录，后续不因此自动加回退功能。

## 第 2 步　录制服务与文件提交

- 实现实录配置、每次会话归属、状态机、停止幂等、终态与后台清理。让组件可验证成功、启动失败、终态失败、无回调、迟到回调和释放中重入。
- 验证临时文件确实通过 `CreateNew` 占用，库能够写入该文件或流。正常、非空的不完整文件，以及清理后的零字节文件按设计处理。
- 验证目标已存在、同名并发、目录不可写或消失等情况。只因同名冲突重新编号，其他失败保留文件证据并报告。旧会话未释放时禁止新录，确认清理完毕后再测试重试。

## 第 3 步　WPF 界面与关窗

- 接入开始、停止、时长、状态和保存路径。空闲时可以选择目录，任一活动或清理状态禁止开始。界面收到错误时显示原因及可用文件路径。
- 按钮停录与关窗共享一次收尾。验证开始中关窗、启动迟迟无结果、重复关窗、15 秒提示、终态已到但释放仍进行、继续等待和确认后强制退出。
- 核对计时及事件订阅的退出行为，关闭后检查任务管理器，确认正常退出不残留进程。

## 第 4 步　验收与 CRDocs 送审

| 项目 | 验收记录 |
| --- | --- |
| 环境与输出 | SDK、运行时、系统、显卡、主屏分辨率、缩放、播放器和检测工具版本。记录 H.264/AAC、视频尺寸、帧率、PTS 和选定码率模式 |
| 主屏与 125% 缩放 | 视频尺寸等于主屏物理像素，画面无裁剪或黑边。软硬编均报告实际结果 |
| 音频与设备 | 正常测试中可听见系统测试音，独立麦克风测试声不出现。有端点但静音时可正常收尾且音轨静音。无端点时提示且无输出。记录录制中切换默认设备的行为 |
| 音画同步 | 用经确认的闪光与嘀声测试素材。15 秒和 5 分钟样本分别比较开头、结尾的音视频标记，记录偏差及首尾变化。提案容差 ±100 ms |
| 生命周期与输出安全 | 覆盖成功、失败、超时、迟到回调、双实例同名、非冲突 I/O 失败、失败后重试及连续至少两次启停。正常收尾后文件可重命名或删除，正常退出后无残留进程 |
| 兼容性 | 在本机 Windows 10 22H2 记录上述结果。Windows 11 x64 对应版本的实机结果待补 |

提交初始基线和送审前覆盖暂存内容。后续送审同时检查工作区和实际提交范围，按 [CRDocs 规则](../CRDocs/RULES.md) 回写 `IMPLEMENTATION.md` 与 `STATUS.md`，再提交独立审核。

```powershell
git status --short
git diff --check
git diff --cached --check
# 已提交的送审内容用实际起始提交进行比较
git diff "$baselineCommit..HEAD" --check
```

实录样本不提交到 Git。验收记录保留样本位置、工具版本、命令、结果与未验证边界。
