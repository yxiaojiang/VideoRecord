# SessionBrief — VideoRecord

- **更新日期**　2026-12-09
- **当前目标**　`VR-CORE-001` 首期 MVP 已完成开发、实录验证并完成 x64 Release 打包交付；`CRDocs` 与 `PlanDocs` 均已收口置为 `IDLE`，等待用户实际试用反馈或后续新需求。 [当前状态](../CRDocs/STATUS.md) · [延期清单](../CRDocs/DEFERRED.md)

## 已验收的实现与核心约束

项目是 .NET 10 WPF x64 桌面应用，解决方案配置为 `Debug|x64` 与 `Release|x64`，录制引擎固定为 `ScreenRecorderLib 7.0.1`。默认采用 `WindowsGraphicsCapture` 录制主屏与系统默认播放端点的回环音频（`AudioOptions.AudioSources` 仅含 `LoopbackAudioSource.Default`，不接入麦克风），输出 H.264 / AAC 分段 MP4（目标 30 FPS CFR，默认开启硬编）。

主窗口通过 `IScreenRecordingService` 发起与停止录制，设备预检、原生录制调用与文件收尾全部在后台运行，WPF 通过 Dispatcher 消费按会话与版本过滤的状态快照。录制会话独占配置、临时流、原生实例与收尾任务：成功终态且原生释放确认后才关闭流，经同目录无覆盖移动提交，仅同名冲突时递增文件名；失败或结果未知时尽量保留非空文件为 `_incomplete`，清理零字节文件；原生释放异常时保留归属并禁止新录制。按钮停录与关窗共享同一收尾链路，支持启动中排队关窗、二次关窗继续等待或强退，并保证正常关闭只触发一次。 [录制模块](contexts/recording.md)

## 第 4 步实机验证与收口边界

`VR-CORE-001` 第 1~3 步均已通过独立终审（`APPROVED`），默认回归 `41/41`、含实录回归 `42/42` 全部通过，第 4 步验收期间业务源码零改动。Windows 10 Pro 22H2 x64（主屏 1920×1080、125% 缩放）已独立复核通过：硬编与软编均输出无裁剪 1920×1080、30 FPS CFR；系统测试音可听、无播放时近静音；独立麦克风人声/拍手实测样本未检出串音；校准后 15 秒（首尾 `+50.4 ms`）与 5 分钟（首尾 `+49.6 ms`）端到端音画同步均满足 `±100 ms` 且全程漂移 `0.0 ms`，严格解码退出码均为 `0`；录完文件可直接改名/删除，关窗退出无残留进程。

第 4 步第 5 轮复审保留 `REJECTED` 仅源于 `samples/step4/` 验收辅助脚本的日志/双端点分支校验细节与本机仅 1 个活动播放端点的硬件条件。用户确认软件本体已满足日常录屏需求，决定停止脚本迭代并归档收口。 [第 4 步第 3~5 轮归档](../CRDocs/archive/2026-12-09_VR-CORE-001_第4步第3至5轮实录验收与脚本复审/INDEX.md)

## 打包交付与保留延期项

- **单文件独立 EXE（推荐直接拷贝使用）**：`publish/VideoRecord-SingleFile/VideoRecord.App.exe`（约 62.3 MB，自包含 .NET 10 运行时与 `ScreenRecorderLib` 原生自解压，零外部 `.dll`/`.pdb` 依赖；已在独立空目录实测真实录屏生成 MP4 且严格解码退出码 `0`）。
- **轻量目录包与压缩包**：`publish/VideoRecord-win-x64/` 与 `publish/VideoRecord-win-x64.zip`（依赖本机 .NET 10 桌面运行时）。
- **保留延期项（`DEFERRED.md`）**：`DEF-001`（真实无默认播放端点主机实测）、`DEF-002`（双播放端点录制中切换实测）、`DEF-003`（Windows 11 x64 实机验收）、`DEF-004`（P2 `S3-07` 同会话慢目录失败覆盖详情横幅）。
