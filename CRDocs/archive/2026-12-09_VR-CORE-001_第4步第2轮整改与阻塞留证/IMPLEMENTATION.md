# 历史实施与自测记录 — VR-CORE-001 第 4 步第 2 轮（归档）

> 本文件自活动区 `CRDocs/IMPLEMENTATION.md` 完整迁出，保留原始实施内容、工具升级、探针留证与边界说明，仅按归档路径重定位相对链接。返回 [`INDEX.md`](INDEX.md)。

## 第 2 轮（VR-CORE-001 第 4 步：S4-01 至 S4-03 整改与环境阻塞留证）— 2026-12-09

### 1. 本轮整改范围与处理结论

- **业务源码零改动**：`src/` 与 `tests/` 均未改动；沿用第 1 轮已通过的两项 x64 Release 构建、运行副本 SHA-256 哈希核验、默认回归 `41/41`、含实录回归 `42/42`、五条送审实录严格解码、文件解锁重命名/删除与正常退出无残留证据。
- **`VR-CORE-001-S4-03`（P2 证据表述）已整改**：
  - **静音表述修正**：统一将 `samples/step4/silent_audio_6s/Record_20261209_172905.mp4` 音轨表述由“纯数字静音”修正为**近静音（含极低电平非零样本）**，并同步列出 `volumedetect`（均值 `-91.0 dB`、峰值 `-90.3 dB`）与独立浮点 `astats`（峰值 `-94.264 dBFS`、RMS `-127.476 dBFS`，见 [`samples/step4/codex_r1_audit/media.log`](../../../samples/step4/codex_r1_audit/media.log)）实测值。
  - **实际回环音源配置修正**：删除此前误写的 `IsAudioInputDeviceEnabled = false` 字段描述，按实际代码 [`src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs`](../../../src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs#L77-L83) 统一表述为：仅将系统默认回环播放端点 `LoopbackAudioSource.Default` 放入 `AudioOptions.AudioSources`，不添加任何麦克风/音频输入源。
  - **Windows 10 验收表述修正**：在 [`IMPLEMENTATION.md`](IMPLEMENTATION.md)、[`DEFERRED.md`](../../DEFERRED.md) 与 [`STATUS.md`](STATUS.md) 三份送审文档中统一限定为“已完成 Windows 10 Pro 22H2 x64 的环境与输出、125% 缩放软/硬编、系统测试音与近静音录轨、生命周期与输出安全（含文件解锁与正常退出）子项”，明确保留 `S4-01`、`S4-02` 及 `DEF-001`/`DEF-003`/`DEF-004` 待补项。
- **`VR-CORE-001-S4-01`（P1 音画同步 15 秒与 5 分钟）当前受环境阻塞，已升级采集/分析工具并留存桌面身份证据**：
  - **环境阻塞事实**：执行者命令行会话位于受沙盒隔离的后台桌面 `ThreadDesktop=exebox-32TNFRVHQC2DU7NCPAUY7HUI26`（`SessionId=1`），而主屏 `\\.\DISPLAY1` 采集目标为活动交互桌面 `InputDesktop=Default`（`SameDesktop=False`）。受安全与沙盒边界约束，执行者不尝试越权突破 `exebox` 隔离向 `Default` 桌面投射窗口，因此本轮无法由自动化会话直接产出包含可见闪光的 15 秒与 5 分钟原片。
  - **已升级工具与探针日志**：
    - 升级 [`samples/step4/av_sync_harness/Program.cs`](../../../samples/step4/av_sync_harness/Program.cs)（Release x64 构建通过，0 警告 0 错误）：启动即记录 `SessionId`、`ThreadDesktop`、`InputDesktop`、`SameDesktop` 及刺激窗口可见性；当 `SameDesktop=False` 时中止并返回退出码 `5`，防止再产出不可见闪光的无效样本。
    - 升级 [`samples/step4/analyze_samples.ps1`](../../../samples/step4/analyze_samples.ps1)：读取 `ffprobe` 的 `video_start_time` 与 `audio_start_time`，将视频 `signalstats` `YAVG` 闪光起跳 `pts_time` 与音频 48 kHz PCM 起音（叠加 `audio_start_time`）对齐到**同一媒体时间线**，并以 `silencedetect` 交叉核对，输出首尾视听时间戳、首尾偏差、漂移变化量及 `±100 ms` 判定。
    - 新增一键交互脚本 [`samples/step4/run_s4_01_avsync.ps1`](../../../samples/step4/run_s4_01_avsync.ps1)，供用户在真实 `Default` 桌面一键采集 15 秒与 5 分钟原片并自动分析。
    - 实测探针日志：[`samples/step4/s4_r2_env_probe/sync.log`](../../../samples/step4/s4_r2_env_probe/sync.log)（`HARNESS_EXIT=5`，实录 `DESKTOP_IDENTITY SessionId=1 ThreadDesktop=exebox-32TNFRVHQC2DU7NCPAUY7HUI26 InputDesktop=Default SameDesktop=False`）。
- **`VR-CORE-001-S4-02`（P1 独立麦克风防串音与录制中双播放端点切换）当前受硬件/现场条件阻塞，已留存端点探针证据与一键脚本**：
  - **硬件阻塞事实**：经 CoreAudio `IMMDeviceEnumerator`（`DEVICE_STATE_ACTIVE|DISABLED|UNPLUGGED`）与 PnP 查询，本机当前仅有 **1 个**活动播放端点 `扬声器/听筒 (Realtek(R) Audio)`（`{0.0.0.00000000}.{18e04d18-5a0f-4370-a30a-f3a95956ccaa}`），其余 4 个 NVIDIA 输出端点（`Mi TV` 与 3 个 `NVIDIA Output`）均为 `UNPLUGGED`；用户已确认当前无第二个可用播放设备。活动录音端点仅 1 个：`麦克风阵列 (Realtek(R) Audio)`（`{0.0.1.00000000}.{e73f93c2-8752-413e-8e33-b53378c9c0ae}`，DirectShow 别名 `@device_cm_{33D9A762-90C8-11D0-BD43-00A0C911CE86}\wave_{E73F93C2-8752-413E-8E33-B53378C9C0AE}`），自动化环境无现场人声刺激。
  - **已备妥一键脚本与探针日志**：
    - [`samples/step4/run_s4_02_mic_antibleed.ps1`](../../../samples/step4/run_s4_02_mic_antibleed.ps1)：同时录制 `ffmpeg -f dshow` 麦克风直录参考音频与 VideoRecord 探针 MP4，并用 `volumedetect` + `astats` 对比两边音量。
    - [`samples/step4/run_s4_02_endpoint_switch.ps1`](../../../samples/step4/run_s4_02_endpoint_switch.ps1)：枚举活动播放端点并在录制中轮询默认端点与分析切换前后分段音量。
    - 实测探针日志：[`samples/step4/s4_r2_env_probe/endpoint_switch_probe.log`](../../../samples/step4/s4_r2_env_probe/endpoint_switch_probe.log)（`SWITCH_PROBE_EXIT=2`，确认当前活动播放端点仅 1 个）。

### 2. 本轮新增命令与检查结果

- `dotnet build "d:\TEmp\VideoRecord\samples\step4\av_sync_harness\AvSyncHarness.csproj" -c Release -p:Platform=x64`：0 警告、0 错误。
- `AvSyncHarness.exe 15 D:\TEmp\VideoRecord\samples\step4\s4_r2_env_probe`：`HARNESS_EXIT=5`，写入 `sync.log` 证明当前会话 `ThreadDesktop=exebox-*`、`InputDesktop=Default`、`SameDesktop=False`。
- `powershell -ExecutionPolicy Bypass -File "D:\TEmp\VideoRecord\samples\step4\run_s4_02_endpoint_switch.ps1"`：`SWITCH_PROBE_EXIT=2`，写入 `endpoint_switch_probe.log` 证明当前活动播放端点仅 1 个。
- `git diff --check`、`git diff --cached --check`、`git diff "7fc4a22c5f6cb8521611025ee98f05afa57b1675..HEAD" --check`：退出码均为 `0`。

### 3. 仍未验证项与延期边界

- **本轮仍未闭环的 P1 阻塞项（待真机交互桌面与双播放设备环境补测）**：
  - `S4-01`：真实 `Default` 交互桌面下的 15 秒与 5 分钟闪光+嘀声端到端音画同步（同一媒体时间线首尾偏差、变化量及 `±100 ms` 判定）。
  - `S4-02`：独立麦克风人声防串音实测、同一录制中双播放端点切换默认设备实测。
- **既有延期项（详见 [`DEFERRED.md`](../../DEFERRED.md)）**：`DEF-001`（真实无默认播放端点实机）、`DEF-002`（上述交互桌面与多端点硬件实测项）、`DEF-003`（Windows 11 x64 实机）、`DEF-004`（P2 `S3-07` 横幅优先级）。
