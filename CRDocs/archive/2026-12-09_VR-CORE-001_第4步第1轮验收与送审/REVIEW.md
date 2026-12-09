# 历史独立审核记录 — VR-CORE-001 第 4 步第 1 轮（归档）

> 本文件自活动区 `CRDocs/REVIEW.md` 完整迁出，保留原始审核结论、问题 ID、媒体复核表与执行者整改提示词，仅按归档路径重定位相对链接。返回 [`INDEX.md`](INDEX.md)。

## 第 1 轮独立审核

- **日期与结论**　2026-12-09，`VR-CORE-001` 第 4 步 `REJECTED`。第 3 步归档、五条送审录像、构建、默认回归和运行副本检查通过。第 4 步验收表中的端到端音画同步和本机音频设备行为仍缺实测，共 2 项 P1、1 项 P2。 [验收表](../../../docs/DevelopmentPlan.md#第-4-步验收与-crdocs-送审) · [第 1 轮实施](IMPLEMENTATION.md#第-1-轮vr-core-001-第-4-步验收与-crdocs-送审-2026-12-09)

### P1 阻断项

1. **`VR-CORE-001-S4-01` `OPEN` — 缺少 15 秒及 5 分钟端到端音画同步证据。** 15 秒尝试样本 `av_sync_15s_v4` 检出两次嘀声，独立测得起音约为 `2.122937 s`、`12.604563 s`，间隔约 `10,481.6 ms`。449 帧全帧平均亮度仅在 `221.142–221.168` 间变化，两个预定刺激窗口均缺少可配对闪光，也未提交 5 分钟样本。音轨起音间隔与触发日志之间约 `−15 ms` 的差值仅能说明音频间隔。执行者已披露 `exebox` 隔离和视觉刺激不可见，送审的同步日志只记录窗口可见、触发和收尾，无法单独证明录制时的桌面身份。本轮只读查询得到审核线程及输入桌面均为 `Default`，应在实际采集时记录线程桌面、输入桌面和刺激可见性，先确认闪光与嘀声均进入录制，再留存 15 秒和 5 分钟原片。以同一媒体时间基准提取两段各自首、尾的视听时间戳，报告偏差、首尾变化及 ±100 ms 判定。 [开发计划](../../../docs/DevelopmentPlan.md#L64) · [送审刺激日志](../../../samples/step4/av_sync_15s_v4/sync.log) · [独立媒体复核](../../../samples/step4/codex_r1_audit/media.log)
2. **`VR-CORE-001-S4-02` `OPEN` — 独立麦克风防串音和录制中默认播放端点切换仍缺实测。** 本轮只读核对本机仅有 1 个活动播放端点和 1 个录音端点。送审的近静音录轨和回环源配置可以证明当前轨道行为及源选择，人工麦克风输入和双播放端点切换在提交中均有明确待测标记。按验收表补人工麦克风刺激与系统回环的可区分样本，并在同一录制中记录切换前后两个播放端点及各自测试音的实际收录行为。无默认播放端点继续按 `DEF-001` 登记，本轮 T02 仍为受控预检验证。 [开发计划](../../../docs/DevelopmentPlan.md#L63) · [源配置](../../../src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs#L77) · [延期清单](../../DEFERRED.md)

### P2 证据表述

- **`VR-CORE-001-S4-03` `OPEN` — 静音与 Windows 10 验收的表述超出证据。** 静音样本的 `volumedetect` 均值 `−91.0 dB`、峰值 `−90.3 dB` 可复核，独立浮点 `astats` 测得峰值 `−94.264 dBFS`、RMS `−127.476 dBFS`，为接近静音且含非零样本。当前后端配置实际只把默认回环播放端点放进 `AudioOptions.AudioSources`，未使用实施记录所述的 `IsAudioInputDeviceEnabled` 字段。请把三份送审文档的相关描述统一到已完成的 Windows 10 实测子项，改正静音和麦克风配置描述，保留各自待补验证。 [实施记录](IMPLEMENTATION.md#L30) · [实际音源配置](../../../src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs#L77) · [Windows 11 延期条目](../../DEFERRED.md#L9)

### 第 3 步归档核对

- 指定归档目录包含 `INDEX.md`、`STATUS.md`、`REVIEW.md` 和 `IMPLEMENTATION.md`，总索引已登记。对照归档前记录，归一化等价相对链接后，状态、三轮实施正文及第 1、2 轮审核正文一致。第 3 轮审核与上轮结论逐项核对，保留第 1、2 轮 `REJECTED`、第 3 轮 `APPROVED`、`S3-01` 至 `S3-06` 的结论与 `S3-07/DEF-004` 的边界。归档文件引用目标均存在。 [第 3 步归档](../2026-12-09_VR-CORE-001_第3步WPF界面与关窗/INDEX.md) · [归档总索引](../INDEX.md)

### 实录像素、帧率、PTS 与音轨

- 独立查询本机 Windows 10 Pro 22H2 x64（19045）、SDK `10.0.404`，主屏 `1920×1080`、`120 DPI` 即 125%，NVIDIA Quadro RTX 3000 驱动 `32.0.15.8092`。使用 FFmpeg/ffprobe `9.1-essentials_build`。两条 15 秒样本的探针日志分别记录硬件编码选项 `True` 和 `False`，两条 `cropdetect` 均为 `1920:1080:0:0`。对送审文件独立读取轨道、所有视频帧 PTS、容器参数，按 `-v error -xerror -map 0:v:0 -map 0:a:0` 解码。五条均为 H.264 `1920×1080`、AAC `48 kHz` 双声道，视频实际平均帧率约 30 FPS，帧间隔 `33.333–33.334 ms`。 [原始测量与命令结果](../../../samples/step4/codex_r1_audit/media.log)

| 送审样本 | 容器时长 | 有效视频 PTS | 首末视频 PTS | 相邻间隔在 28.3–38.3 ms 内 | 严格解码 |
| --- | ---: | ---: | --- | ---: | --- |
| `hw_cfr_15s` | 15.018667 s | 450/450 | 0–14.966667 s | 449/449 | 0 |
| `sw_cfr_15s` | 15.033333 s | 450/450 | 0.033333–15.000000 s | 449/449 | 0 |
| `silent_audio_6s` | 6.016000 s | 180/180 | 0–5.966667 s | 179/179 | 0 |
| `T16` 原名 | 1.500000 s | 45/45 | 0–1.466667 s | 44/44 | 0 |
| `T16` 后缀 `_1` | 1.500000 s | 45/45 | 0–1.466667 s | 44/44 | 0 |

- 两条开启测试音的样本均录得约 `−31.2 dB` 均值及 `−10.1 dB` 峰值。T16 两条文件的 SHA-256 不同且均严格解码通过，复核确认同名录制的两个产物均存在。执行者的 `42/42` 及收尾后重命名、删除为送审记录，探针原始日志可核对释放确认和最终提交。审核轮独立解码送审录像，独立重跑默认回归。 [媒体日志](../../../samples/step4/codex_r1_audit/media.log) · [文件提交探针](../../../samples/step4/file_unlock_check/probe.log)

### 两项构建与默认回归

- `dotnet build VideoRecord.sln -c Release -p:Platform=x64 --no-incremental`、`dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore` 均为 0 警告、0 错误。
- `dotnet run --project tests/VideoRecord.Tests/VideoRecord.Tests.csproj -c Release --no-build -- --out-dir samples/step4/codex_r1_audit/default` 通过 `41/41`。T02 注入设备预检错误，验证可读提示与无新输出文件，真实无端点和 Windows 11 x64 分别保留 `DEF-001`、`DEF-003`。第 3 步的横幅优先级 `DEF-004` 保持延期。 [默认回归日志](../../../samples/step4/codex_r1_audit/default.log) · [延期清单](../../DEFERRED.md)

### 运行副本与退出

- `VideoRecord_RunCopy` 与当前构建逐项比较 SHA-256，应用 DLL 为 `089A477CA014B1D211D3B4FA1C37F63B440A313BB65AE41441F4BE8EFB8F3157`，录制库 DLL 为 `6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`，应用 EXE 为 `65BAB4A2FF7CE99CE43949E1114F7CB5DEA47E69AFA81C4022353D14698C68EA`，均一致。
- 独立启动运行副本，等待空闲窗口句柄就绪后发送 `CloseMainWindow()`，返回 `True`，退出码 0，启动前及退出后 `VideoRecord.App` 进程均为 0。

### 源码行数与 Git 基线范围

- 23 个手写工程文件均低于 1000 行预警线，最长为 `MainViewModel.cs` 的 996 行。工作树、暂存区、`7fc4a22c5f6cb8521611025ee98f05afa57b1675..HEAD` 和从基线到已跟踪工作树的 `git diff --check` 均通过。`HEAD` 与基线是同一提交，23 个工程文件仍未跟踪，另逐一做了行数与空白检查，并用支持 CRLF 的 `git diff --no-index --check` 检查这 23 个文件及 4 个当前归档文件，均通过。`samples/` 中的实录无跟踪文件。

### 第 2 轮执行者整改提示词

```text
读取项目规则和 CRDocs，整改 VR-CORE-001 第 4 步第 1 轮 S4-01 至 S4-03。用可采集到测试窗口的交互桌面先确认闪光与嘀声均入轨，再留存 15 秒及 5 分钟原片、桌面身份、采集和分析命令。以同一媒体时间线记录两条样本各自首尾的闪光和嘀声时间戳、偏差、首尾变化及 ±100 ms 判定。补独立麦克风人声防串音与两个播放端点在同一录制中的切换实测，记录刺激方式、端点与结果。把静音样本表述修正为近静音，引用实际 AudioSources 回环配置，并明确 Windows 10 已完成与仍待测的子项。按 DEFERRED.md 单列无播放端点、Windows 11 及已有 P2 延期；环境仍不足时准确记录阻塞与已有原始证据。将新增证据及边界写入 IMPLEMENTATION.md，回写 STATUS.md 为 READY_FOR_REVIEW，交第 2 轮独立复审。
```
