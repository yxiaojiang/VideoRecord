# 历史实施记录 — VR-CORE-001 第 4 步第 1 轮（归档）

> 本文件自活动区 `CRDocs/IMPLEMENTATION.md` 完整迁出，保留原始数据、结论、问题 ID 与第 3 轮就地更正标注，仅按归档路径重定位相对链接。返回 [`INDEX.md`](INDEX.md)。

## 第 1 轮（VR-CORE-001 第 4 步：验收与 CRDocs 送审）— 2026-12-09

### 1. 阶段切换前置归档

- 在进入第 4 步前，已将第 3 步（WPF 界面与关窗）第 1~3 轮活动记录完整归档至 [`archive/2026-12-09_VR-CORE-001_第3步WPF界面与关窗/INDEX.md`](../2026-12-09_VR-CORE-001_第3步WPF界面与关窗/INDEX.md)（包含 `INDEX.md`、`STATUS.md`、`REVIEW.md`、`IMPLEMENTATION.md`，保留原始结论、问题 ID 与证据边界，仅重定位相对链接），并登记至 [`archive/INDEX.md`](../INDEX.md)。

### 2. 环境与工具基线（本机实测）

| 项目 | 实测记录 |
| --- | --- |
| 操作系统 | `Microsoft Windows 10 Pro` `10.0.19045`（22H2）64-bit |
| .NET SDK / 运行时 | SDK `10.0.404`；运行时 `Microsoft.NETCore.App 10.0.15`、`Microsoft.WindowsDesktop.App 10.0.15` |
| 显卡与驱动 | `NVIDIA Quadro RTX 3000`（驱动 `32.0.15.8092`，`1920x1080 @ 59 Hz`）；另检测到虚拟显示适配器 `GameViewer Virtual Display Adapter`（`15.6.5.199`） |
| 主屏物理分辨率与缩放 | 主屏 `\\.\DISPLAY1`，物理像素 `1920x1080`，`DpiX = 120`（**125% DPI 缩放**），逻辑工作区 `1536x864` |
| 音频端点 | 活动播放端点仅 1 个：`扬声器/听筒 (Realtek(R) Audio)`；活动麦克风端点 1 个：`麦克风阵列 (Realtek(R) Audio)` |
| 本机播放器版本 | `Microsoft.ZuneVideo`（电影和电视）`10.26091.10011.0`；`Windows Media Player` `12.0.19041.1`（`C:\Program Files\Windows Media Player\wmplayer.exe`） |
| 检测工具 | `D:\TEmp\VideoRecord\VideoRecord_Tools\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe` 与 `ffprobe.exe`（`9.1-essentials_build-www.gyan.dev`） |
| 默认录制配置 | `WindowsGraphicsCapture`、H.264 / AAC、目标 `30 FPS` CFR、分段 MP4（`IsFragmentedMp4Enabled = true`）、硬编默认开启（`IsHardwareEncodingEnabled = true`）、码率模式 `UnconstrainedVBR`（`BitrateBps = 8,000,000`、`Quality = 70`）、系统回环音频开启且禁用麦克风输入（`IsAudioInputDeviceEnabled = false`）【第 3 轮更正（S4-03）：原句字段名有误，实际代码 [`ScreenRecorderLibBackend.cs`](../../../src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs#L77-L83) 未使用 `IsAudioInputDeviceEnabled`，而是开启音频时仅将 `LoopbackAudioSource.Default` 放入 `AudioOptions.AudioSources`，不添加任何麦克风输入源】 |

### 3. 对照 `docs/DevelopmentPlan.md` 第 4 步验收表逐项核验

| 验收项 | 验证方式 | 实测证据与结论 |
| --- | --- | --- |
| **环境与输出** | 本机实录 + `ffprobe` / `ffmpeg` | `hw_cfr_15s`（`samples/step4/hw_cfr_15s/Record_20261209_172829.mp4`，`5,374,257 bytes`、`15.019 s`）：H.264 `1920x1080` + AAC，总码率 `2,862,707 bps`，视频码率 `2,776,116 bps`，音频码率 `75,258 bps`；PTS `450` 帧（`449` 间隔），`avg_fps = 30.000`，`min/avg/max dt = 33.33 ms`，`449/449 (100.00%)` 落入 `28.3–38.3 ms`，`ffmpeg -v error -xerror -map 0:v:0 -map 0:a:0 -f null -` 严格解码退出码 `0`。 |
| **主屏与 125% 缩放（软/硬编）** | 本机 125% 缩放实录 + `cropdetect` + 抽帧核查 | 本机主屏为 125% 缩放（`DpiX=120`，物理 `1920x1080`）。<br>① **硬编**（`samples/step4/hw_cfr_15s/Record_20261209_172829.mp4`）：输出 `1920x1080`，`avg_fps = 30.000`，`449/449 (100.00%)` 帧间隔 `33.33 ms`，`cropdetect = 1920:1080:0:0`，严格解码退出码 `0`。<br>② **软编**（`samples/step4/sw_cfr_15s/Record_20261209_172847.mp4`，`3,046,528 bytes`、`15.033 s`，总码率 `1,621,212 bps`，视频码率 `1,534,626 bps`）：输出 `1920x1080`，`avg_fps = 30.000`，`449/449 (100.00%)` 帧间隔 `33.33 ms`，`cropdetect = 1920:1080:0:0`，严格解码退出码 `0`。<br>③ 抽帧视觉核验（`samples/step4/av_sync_15s_v4/frame_1s.png`）：完整包含 `1920x1080` 桌面与任务栏，无裁剪、无黑边。 |
| **音频与设备** | 本机实录 + 受控测试 + 待补边界 | ① **系统测试音可听**：`hw_cfr_15s` 与 `sw_cfr_15s` 均测得 `mean_volume = -31.2 dB`、`max_volume = -10.1 dB`；`av_sync_15s_v4` 的 1000 Hz 嘀声测得 `mean_volume = -21.7 dB`、`max_volume = -1.5 dB`。<br>② **有端点但静音**：`samples/step4/silent_audio_6s/Record_20261209_172905.mp4`（`6.016 s`，`1,983,861 bytes`）正常收尾，严格解码退出码 `0`，音轨呈纯数字静音（`mean_volume = -91.0 dB`、`max_volume = -90.3 dB`）【第 3 轮更正（S4-03）：应为**近静音（含极低电平非零样本）**，独立浮点 `astats` 整体峰值 `-94.264 dBFS`、RMS `-127.476 dBFS`】。<br>③ **麦克风防串音**：代码固定 `IsAudioInputDeviceEnabled = false`（`ScreenRecorderLibBackend.cs`），且在主机存在活动麦克风阵列时 `silent_audio_6s` 保持 `-91.0 dB` 纯静音；**人工对麦克风发声的声学防串音测试仍待现场实机补测**（见 `DEF-002`）【第 3 轮更正（S4-03）：实际代码为 `AudioOptions.AudioSources` 仅含 `LoopbackAudioSource.Default`，且该项第 3 轮已补完现场人声同期参考 WAV 实测】。<br>④ **无默认播放端点**：受控测试 `T02_PreStartFailure_NoDisplayOrNoAudio_NoTempFileCreated` 验证返回可读错误且不创建输出文件；**本机未禁用真实声卡驱动，无播放端点实机仍保留在 `DEF-001`**。<br>⑤ **录制中切换默认设备**：本机仅 1 个活动播放端点（`扬声器/听筒 (Realtek(R) Audio)`），**双播放端点实机切换待补测**（见 `DEF-002`）。 |
| **音画同步（15 秒 / 5 分钟，±100 ms）** | 实测发现环境边界 + 备妥测试工具，待真实交互桌面实测 | 当前自动化执行会话位于隔离桌面 `DESKTOP=exebox-F22CCJDZ6S3HYOTOAANXXMJMMF`（Session 1），而 `\\.\DISPLAY1` 采集的是物理交互 `Default` 桌面；隔离桌面中启动的刺激窗口无法覆盖 `Default` 桌面，因此本轮无法从隔离环境注入同步视觉闪光。已实测验证音频嘀声间隔稳定性（`samples/step4/av_sync_15s_v4/Record_20261209_173425.mp4`：触发间隔 `10,496.6 ms`，录制音轨嘀声起音间隔 `10,481.4 ms`，差值 `-15.2 ms`），并保留可直接在用户交互桌面运行的闪光+嘀声工具 `samples/step4/av_sync_harness/` 与分析脚本 `samples/step4/analyze_samples.ps1`。**15 秒与 5 分钟端到端音画同步（±100 ms）明确标记为待真实交互桌面实测**（见 `DEF-002`）。 |
| **生命周期与输出安全** | 默认回归 + 实录回归 + 文件解锁实测 + 正常退出实测 | ① **默认回归 `41/41`**（`samples/step4/default_regression/run_20261209_173728_21852d16_default`）：覆盖成功、启动/中途失败、超时、迟到回调、双实例同名无覆盖、非冲突 I/O 失败、失败后重试、WPF 关窗与并发交错。<br>② **含真实集成回归 `42/42`**（`samples/step4/real_regression/run_20261209_173814_e052ab18_real`）：`T16` 连续两次实录同秒撞名产出 `Record_20261209_105500.mp4`（`562,330 bytes`）与 `Record_20261209_105500_1.mp4`（`559,635 bytes`），均为 `1.500 s` `1920x1080` `30.000 FPS`（`44/44` 间隔 `33.33 ms`），严格解码退出码均为 `0`。<br>③ **收尾后文件可重命名与删除**：实录 `samples/step4/file_unlock_check/Record_20261209_173734.mp4`（`883,571 bytes`，`PROBE_EXIT=0`）收尾后直接重命名为 `renamed_after_finalize.mp4`（`RENAME_OK=True`）并删除（`DELETE_OK=True`），确认零句柄残留。<br>④ **正常退出无残留进程**：`VideoRecord_RunCopy/VideoRecord.App.exe`（`PID=1972`，`HWND=1576148`）经 `CloseMainWindow()=True` 正常退出（退出码 `0`），前后 `VideoRecord.App` 进程数均为 `0`。 |
| **兼容性** | 本机 Windows 10 实测 + Windows 11 延期 | 已在本机 Windows 10 Pro 22H2（10.0.19045）x64 记录上述全部结果【第 3 轮更正（S4-03）：仅指上述已完成的环境与输出、125% 缩放软硬编、系统测试音与近静音录轨、已验证的生命周期和文件子项，不含待补或未通过的 `S4-01`/`S4-02`/`DEF-001`】；Windows 11 x64 实机验收继续保留在 [`DEFERRED.md`](../../DEFERRED.md)（`DEF-003`）。 |

### 4. 构建、哈希、行数与 Git 检查

- **两项 x64 Release 干净构建（0 警告 0 错误）**：
  - `dotnet build 'd:\TEmp\VideoRecord\VideoRecord.sln' -c Release -p:Platform=x64 --no-incremental`
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore`
- **构建输出与 `VideoRecord_RunCopy/` SHA-256 哈希一致**：
  - `VideoRecord.App.dll`：`089A477CA014B1D211D3B4FA1C37F63B440A313BB65AE41441F4BE8EFB8F3157`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
  - `VideoRecord.App.exe`：`65BAB4A2FF7CE99CE43949E1114F7CB5DEA47E69AFA81C4022353D14698C68EA`
- **Git 与规范检查**：
  - `git diff --check`、`git diff --cached --check`、`git diff "7fc4a22c5f6cb8521611025ee98f05afa57b1675..HEAD" --check` 退出码均为 `0`。
  - 源码与测试工作树未发生变更，23 个手写工程文件仍全部低于 1000 行预警线（最长 `MainViewModel.cs` 996 行、`ScreenRecordingService.cs` 966 行），实录样本全部留在 Git 忽略的 `samples/` 目录，未纳入版本库。

### 5. 未验证边界与延期项核对（对应 [`DEFERRED.md`](../../DEFERRED.md)）

- **`DEF-001`（无默认播放端点实机）**：受控测试 `T02` 已验证提示可读且不创建输出文件；本机未禁用系统声卡驱动，真实零播放端点主机待补测。
- **`DEF-002`（部分音频/设备与音画同步实机）**：已完成本机静音端点录轨实测与麦克风输入禁用核验；**独立麦克风人声防串音、双播放端点录制中切换默认设备、真实交互桌面下的 15 秒与 5 分钟闪光+嘀声音画同步（±100 ms）**仍待真实交互桌面与多端点硬件环境补测。【第 3 轮更正（S4-03）：静音实测为近静音、音源配置为 `AudioOptions.AudioSources` 仅含 `LoopbackAudioSource.Default`；最新进展见第 3 轮与 [`DEFERRED.md`](../../DEFERRED.md)】
- **`DEF-003`（Windows 11 x64 实机）**：本轮仅完成 Windows 10 Pro 22H2 x64 验收，Windows 11 x64 待补测。【第 3 轮更正（S4-03）：Windows 10 仅完成环境与输出、125% 缩放软硬编、系统测试音与近静音录轨、已验证的生命周期与文件子项，仍保留待测/未通过项与 `DEF-001`】
- **`DEF-004`（P2 `S3-07` 横幅优先级）**：同会话录制终态失败后慢目录打开报错覆盖详情横幅的问题保持登记，待后续统一 UI 错误优先级时处理。
- **其他非本机实测边界**：真实原生 C++/CLI `Recorder.Dispose()` 故障、断连 SMB 网络卷与人工点选原生强退弹窗仍以受控回归覆盖。
