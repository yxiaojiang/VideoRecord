# 历史实施与自测记录 — VR-CORE-001 第 4 步第 3~5 轮（归档）

> 本文件自活动区 `CRDocs/IMPLEMENTATION.md` 完整迁出，保留第 3~5 轮完整实施与自测记录、证据路径与边界说明，仅按归档路径重定位相对链接。返回 [`INDEX.md`](INDEX.md)。

## 第 5 轮（VR-CORE-001 第 4 步：第 2 轮归档、S4-01 一对一配对与正式日志校验、S4-02 格式/窗口/空测量校验及 S4-04 行锚修正）— 2026-12-09

### 1. 第 2 轮前置归档、S4-04 行锚修正与改动边界

- **前置归档（硬规则）**：写入第 5 轮前，已将第 4 步第 2 轮完整实施、独立复审与状态索引迁出至 [`archive/2026-12-09_VR-CORE-001_第4步第2轮整改与阻塞留证/INDEX.md`](../2026-12-09_VR-CORE-001_第4步第2轮整改与阻塞留证/INDEX.md)（含 `INDEX.md`、`STATUS.md`、`IMPLEMENTATION.md`、`REVIEW.md`，保留历史结论、问题 ID、第 3 轮提示词与重定位相对链接），并登记至 [`archive/INDEX.md`](../INDEX.md)。活动区严格保持最近 3 轮（`IMPLEMENTATION.md` 为第 5、4、3 轮；`REVIEW.md` 为第 4、3 轮待第 5 轮复审写入；`STATUS.md` 索引为第 5、4、3 轮）。
- **`P2 VR-CORE-001-S4-04` 归档行锚修正**：已将第 1 轮归档 [`archive/2026-12-09_VR-CORE-001_第4步第1轮验收与送审/REVIEW.md`](../2026-12-09_VR-CORE-001_第4步第1轮验收与送审/REVIEW.md#L16) 中 `S4-03` 的实施记录行锚由 `#L31` 修正为 `#L30`（准确指向“音频与设备”行），历史裁定正文完全保留。
- **范围边界**：本轮仅修改验收工具脚本（`samples/step4/analyze_samples.ps1`、`run_s4_01_avsync.ps1`、`run_s4_02_endpoint_switch.ps1`、`run_s4_02_mic_antibleed.ps1`）与 `CRDocs/` 文档，**`src/`、`tests/` 与 `VideoRecord.sln` 业务源码零修改**。

### 2. `S4-01` 正式日志与双标记一对一配对修复、历史口径限定与 13 项回归

- **分析与入口修复**：
  - 升级 [`samples/step4/analyze_samples.ps1`](../../../samples/step4/analyze_samples.ps1)：在 `SYNC_LOG_WINDOW` 模式下强制校验首尾触发顺序与非重叠间隔（要求 `EndTriggerSec > StartTriggerSec` 且间隔 `>= 4.0 s`，彻底阻断 `2000/2100 ms` 重叠窗口）、校验 `STOPPED ... Output=` 目标样本文件名一致（按文件名比对，兼容审核复制到独立目录复核）及 `STARTED ... DurationSec=` 容器时长一致（容差 `±5.0 s`），并要求 `STOPPED` 非 `Succeeded=False`。
  - 配对逻辑改为基于索引的**严格一对一配对**（`Find-NearestUnusedIndex` 强制要求 `EndFlashIdx > StartFlashIdx` 与 `EndBeepIdx > StartBeepIdx`，并显式输出 `PAIRED_INDICES`），禁止将同一闪光或同一起音重复计为首尾标记；不满足时返回退出码 `11`（`INVALID_SYNC_LOG_WINDOWS` / `SYNC_LOG_SAMPLE_MISMATCH` / `SYNC_LOG_DURATION_MISMATCH` / `INSUFFICIENT_OR_DUPLICATE_MARKERS`）。
  - 同步微调 [`samples/step4/run_s4_01_avsync.ps1`](../../../samples/step4/run_s4_01_avsync.ps1) 离线校验输出目录时间戳精度至毫秒（`yyyyMMdd_HHmmss_fff`），避免连续调用同秒冲突。
- **历史原因口径限定**：经检索工作区，未留存旧 `SoundPlayer` 独立探针的原始日志与运行命令，因此不将其历史范围 `92.44–221.06 ms` 作为独立可复核证据，亦不将第 3 轮超差唯一归因于旧播放器；历史原因严格限定为：**经更换测试刺激（改为预热连续 WASAPI 共享模式渲染流）后未复现**。
- **13 项回归验证（全部通过）**：完整原始日志见 [`samples/step4/s4_r5_tool_checks/s4_01_regression.log`](../../../samples/step4/s4_r5_tool_checks/s4_01_regression.log)。第 4 轮两条通过原片（15 秒 `Record_20261209_205823.mp4` 与 5 分钟 `Record_20261209_205845.mp4`）、校准日志及第 3 轮超差旧原片均完整保留未改动：

| 回归用例 | 类型 | 预期 / 实际退出码 | 关键结果（均 `PASS=True`） |
| --- | --- | ---: | --- |
| `WRAPPER_BOTH_SKIPPED` | 入口（双跳过） | `8 / 8` | 拒绝无采集假通过 |
| `WRAPPER_SYNTH_PASS` | 入口（合成通过） | `0 / 0` | `PAIRED_INDICES: 0/1/0/1`，`0.0 / 0.0 ms`，`Within100ms=True` |
| `WRAPPER_SYNTH_OOT_180MS` | 入口（合成超差） | `12 / 12` | `PAIRED_INDICES: 0/1/0/1`，`+180.0 / +180.0 ms`，`Within100ms=False` |
| `WRAPPER_SYNTH_OVERLAP_2000_2100` | 入口（合成重叠窗口） | `11 / 11` | `INVALID_SYNC_LOG_WINDOWS (SeparationSec=0.100 MinRequiredSec=4.000)` |
| `ANALYZER_SYNTH_REVERSED_ORDER` | 分析器（合成倒序） | `11 / 11` | `INVALID_SYNC_LOG_WINDOWS (SeparationSec=-10.000)` |
| `ANALYZER_SYNTH_MISMATCH_FILE` | 分析器（合成样本名错配） | `11 / 11` | `SYNC_LOG_SAMPLE_MISMATCH (wrong_sample.mp4 vs synth_01...)` |
| `ANALYZER_SYNTH_MISMATCH_DUR` | 分析器（合成时长错配） | `11 / 11` | `SYNC_LOG_DURATION_MISMATCH (300.000 vs 15.000)` |
| `WRAPPER_SYNTH_INCOMPLETE_LOG` | 入口（合成缺尾标） | `11 / 11` | `INVALID_OR_INCOMPLETE_SYNC_LOG (missing END_MARKER)` |
| `ANALYZER_REAL_R4_15S_PASS` | 第 4 轮通过实录（15 秒） | `0 / 0` | `PAIRED_INDICES: 0/1/0/1`，`+50.4 / +50.4 ms`，漂移 `0.0 ms`，严格解码 `0` |
| `ANALYZER_REAL_R4_5M_PASS` | 第 4 轮通过实录（5 分钟） | `0 / 0` | `PAIRED_INDICES: 0/1/0/1`，`+49.6 / +49.6 ms`，漂移 `0.0 ms`，严格解码 `0` |
| `ANALYZER_REAL_R3_15S_OOT` | 第 3 轮超差旧原片（15 秒） | `12 / 12` | `PAIRED_INDICES: 0/1/0/1`，`+101.0 / +92.3 ms`，漂移 `-8.6 ms` |
| `ANALYZER_REAL_R3_5M_OOT` | 第 3 轮超差旧原片（5 分钟） | `12 / 12` | `PAIRED_INDICES: 0/1/0/1`，`+97.4 / +287.9 ms`，漂移 `+190.5 ms` |
| `ANALYZER_CROSS_LOG_15S_WITH_5M_LOG` | 真实原片跨日志错配 | `11 / 11` | `SYNC_LOG_SAMPLE_MISMATCH (Record_20261209_205845.mp4 vs 205823.mp4)` |

### 3. `S4-02` 混音格式、实际录制起止、空窗口与测量失败校验及硬件阻塞现状

- **工具修复**：
  - 升级 [`samples/step4/run_s4_02_endpoint_switch.ps1`](../../../samples/step4/run_s4_02_endpoint_switch.ps1)：
    1. **端点混音格式校验**：`AudioSwitchProbeR5.ParseAndValidateMixFormat` 解析 `WAVEFORMATEX` / `WAVEFORMATEXTENSIBLE`（含 `KSDATAFORMAT_SUBTYPE_IEEE_FLOAT` / `PCM` 与 `BlockAlign`），支持 `IEEE_FLOAT_32`、`PCM_16`、`PCM_32`；遇到不支持格式时直接抛出 `NotSupportedException` 中止，杜绝释放未填入样本的静默帧。
    2. **同端点独立回环观测**：`PlayToneAndObserveOnDevice` 在目标端点 ID 渲染 440 Hz / 1000 Hz 的同时开启同端点 `AUDCLNT_STREAMFLAGS_LOOPBACK` 采集，以 Goertzel 频域能量鉴别目标频率与对照频率（要求 `RmsDb > -40 dBFS` 且主频高出对照频 `>= 12 dB`），留存两个端点的实际频率输出证据。
    3. **实际录制起止与时间线校验**：强制从 `probe.log` 解析 `已进入录制态` 与 `调用 Stop()`（缺失则返回退出码 `14`，不回退进程计时），校验端点 A 刺激、默认设备切换及端点 B 刺激均严格落在实际录制窗口内（否则返回 `15`）。
    4. **空窗口与测量失败校验**：`Measure-SegmentBand` 先用 `ffprobe` 校验媒体时长与请求窗口范围，并对宽带、目标带通及对照带通分别校验 `ffmpeg` 退出码、`Overall Peak/RMS` 存在性以及 `Number of samples > 0`；合法数字静音（`-inf` 且 `Samples > 0`）与空窗口/缺文件/测量失败（退出码 `16`）严格区分。
  - 同步加固 [`samples/step4/run_s4_02_mic_antibleed.ps1`](../../../samples/step4/run_s4_02_mic_antibleed.ps1)：强制要求 `probe.log` 含实际录制起止标记（缺失返回 `17`，不回退进程计时），并在 `Measure-AudioStandalone` 中增加窗口越界检查与 `Number of samples > 0` 校验。
- **工具自检与硬件阻塞留证**：完整日志见 [`samples/step4/s4_r5_tool_checks/s4_02_verification.log`](../../../samples/step4/s4_r5_tool_checks/s4_02_verification.log)：
  - **本机活动播放端点预检**：`ENDPOINT_PREFLIGHT_PS51` 返回退出码 `2`，仍仅检测到 1 个活动播放端点 `扬声器/听筒 (Realtek(R) Audio) | {0.0.0.00000000}.{18e04d18-5a0f-4370-a30a-f3a95956ccaa}`。双播放端点切换硬件阻塞继续成立，保留在 `DEF-002` 待双端点环境补测。
  - **空窗口复现修复**：对 1 秒合成静音 WAV 请求 `10..12.5 s` 返回退出码 `16`（`BAND_ANALYSIS_OK=False REASON=WINDOW_OUT_OF_RANGE`）；对不存在文件返回退出码 `16`（`MEDIA_NOT_FOUND`）。
  - **有效静音与有效频段对照**：对 1 秒合成数字静音 WAV 请求 `0..1 s` 返回退出码 `0`（`-inf` 且 `Number of samples: 48000`）；对 3 秒合成 440 Hz WAV 请求 `0..2.5 s` 返回退出码 `0`（`BAND_440HZ RMS=-24.24 dBFS` vs `BAND_1000HZ RMS=-67.40 dBFS`，`Number of samples: 120000`）。
  - **混音格式校验**：本机默认端点读得 `Kind=IEEE_FLOAT_32 Tag=0xFFFE SampleRate=48000 Channels=2 Bits=32 BlockAlign=8`；合成 24-bit PCM 格式触发 `NotSupportedException` 被拒绝（`MIX_FORMAT_TEST_EXIT=0`）。
  - **语法校验**：4 份 PowerShell 脚本语法解析均为 `Errors=0`。

### 4. Git 检查与延期边界

- `git diff --check`、`git diff --cached --check`、`git diff "7fc4a22c5f6cb8521611025ee98f05afa57b1675..HEAD" --check` 及新增归档与工具脚本无索引空白检查均通过（退出码 `0`）。
- `DEF-001`（真实无默认播放端点）、`DEF-002`（双播放端点切换与可区分测试声实录，保持两时长首尾 `±100 ms`）、`DEF-003`（Windows 11 x64 实机）、`DEF-004`（P2 `S3-07` 横幅优先级）均保留原关闭条件，未降级。详见 [`DEFERRED.md`](../../DEFERRED.md)。

---

## 第 4 轮（VR-CORE-001 第 4 步：第 1 轮归档、刺激校准与 15 秒/5 分钟 0.0 ms 漂移实测通过、S4-01/S4-02 工具闭环）— 2026-12-09

### 1. 第 1 轮前置归档与业务源码边界

- **前置归档（硬规则）**：写入第 4 轮前，已将第 4 步第 1 轮完整实施、独立审核与状态索引迁出至 [`archive/2026-12-09_VR-CORE-001_第4步第1轮验收与送审/INDEX.md`](../2026-12-09_VR-CORE-001_第4步第1轮验收与送审/INDEX.md)（含 `INDEX.md`、`STATUS.md`、`IMPLEMENTATION.md`、`REVIEW.md`，保留历史结论、问题 ID、第 3 轮更正标注与相对链接），并登记至 [`archive/INDEX.md`](../INDEX.md)。活动区严格保持最近 3 轮（第 4、3、2 轮）。
- **业务源码零改动**：经三层时间线校准定位，第 3 轮的 `+101.0 ms` / `+287.9 ms` 超差完全源于旧测试工具中传统 WinMM `SoundPlayer.Play()` 自身高达 `92.44–221.06 ms` 的随机启动延迟，而非 VideoRecord 录制管线漂移。因此**无需修改 `src/` 或 `tests/` 业务源码**，全部修复限定于验收工具与文档。

### 2. `S4-01` 三层时间线校准定位与 15 秒 / 5 分钟实录复测（均通过 `±100 ms`，漂移 `0.0 ms`）

#### 2.1 刺激延迟独立定位（区分刺激、回环与编码封装）

- **旧刺激源定位**：独立 WASAPI 回环探针实测 `System.Media.SoundPlayer.Play()` 从调用到音频到达默认播放端点回环的耗时达 `92.44 ms`（第 1 次）至 `221.06 ms`（第 2 次），直接解释了第 3 轮原片 `+97.4 ms` / `+287.9 ms` 偏差与 `+190.5 ms` 假性漂移。
- **校准版采集工具**：升级 [`samples/step4/av_sync_harness/Program.cs`](../../../samples/step4/av_sync_harness/Program.cs)（Release x64 构建 0 警告、0 错误），以预热连续 WASAPI 共享模式渲染流（48 kHz 32-bit float，`BufferFrames=1440`）替代 `SoundPlayer`，并在 `sync.log` 中同步记录三层时间线：
  1. **视觉呈现**：WPF `CompositionTarget.Rendering` 回调 `VisualPresentedMs`（距触发调用仅 `+0.81 ~ +1.28 ms`）；
  2. **音频注入与回环到达**：WASAPI 渲染注入 `AudioInjectedMs`（距触发 `+2.48 ~ +4.27 ms`，`Padding=20.00 ms`）与独立 WASAPI `IAudioCaptureClient` 回环观测 `LoopbackObservedMs`（距视觉呈现约 `+30.8 ~ +34.1 ms`，即 Windows 共享模式音频混音管线固有延迟）；
  3. **编码与封装**：最终 MP4 容器同一媒体时间线测得视听偏差 `+49.6 ~ +50.4 ms`（相较回环到达仅增加约 `16–19 ms`，约半帧 30 FPS 粒度），且 **5 分钟全程漂移 `0.0 ms`**。

#### 2.2 真实 `Default` 交互桌面 15 秒与 5 分钟校准实录结果（保留第 3 轮超差旧原片不覆盖）

| 实录样本与 SHA-256 | 桌面身份与刺激校准日志 | 容器时长、帧数与严格解码 | 亮度范围（YAVG） | 开头视/音时间戳与偏差 | 结尾视/音时间戳与偏差 | 首尾变化量（漂移） | ±100 ms 判定与退出码 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| **15 秒校准原片** [`Record_20261209_205823.mp4`](../../../samples/step4/av_sync_15s_20261209_205821/Record_20261209_205823.mp4)（`206,550 bytes`，SHA-256 `F49A89BC54466139282C81C5C30E6FEBED562094D3FB628D1BE357ABE7E6219E`） | `SessionId=1`、`Default/Default`、`QueryValid=True`、`SameDesktop=True`、`Rect=(0,0,1920,1080)`；首/尾 `LoopbackObservedMs - VisualPresentedMs` = `+34.1 / +32.1 ms`（[`sync.log`](../../../samples/step4/av_sync_15s_20261209_205821/sync.log)） | `15.000000 s`；视频 `450` 帧（`0–14.966667 s`）、AAC `703` 包（`0–14.976000 s`）；严格解码 `0` | `450` 帧，`16.008–234.994` | `2.000000 s` / `2.050396 s`（`+50.4 ms`） | `12.500000 s` / `12.550396 s`（`+50.4 ms`） | **`0.0 ms`** | **`True`，退出码 `0`**（[`analysis.log`](../../../samples/step4/av_sync_15s_20261209_205821/analysis.log)） |
| **5 分钟校准原片** [`Record_20261209_205845.mp4`](../../../samples/step4/av_sync_5m_20261209_205844/Record_20261209_205845.mp4)（`3,848,782 bytes`，SHA-256 `561FDC825D0BEA89D3B8004B4C533D080F1C97702AF75FC568F2AE337BA934D7`） | `SessionId=1`、`Default/Default`、`QueryValid=True`、`SameDesktop=True`、`Rect=(0,0,1920,1080)`；首/尾 `LoopbackObservedMs - VisualPresentedMs` = `+30.8 / +31.7 ms`（[`sync.log`](../../../samples/step4/av_sync_5m_20261209_205844/sync.log)） | `300.010667 s`；视频 `9000` 帧（`0–299.966667 s`）、AAC `14063` 包（`0–299.989333 s`）；严格解码 `0` | `9000` 帧，`16.008–234.994` | `2.000000 s` / `2.049583 s`（`+49.6 ms`） | `297.500000 s` / `297.549583 s`（`+49.6 ms`） | **`0.0 ms`** | **`True`，退出码 `0`**（[`analysis.log`](../../../samples/step4/av_sync_5m_20261209_205844/analysis.log)） |

- 两条样本的 `silencedetect -copyts` 交叉核对起音时间与 PCM 采样检测完全一致（`2.050396 / 12.550396 s` 与 `2.049583 / 297.549583 s`，误差 `0.000 ms`），均经 `-RequireSyncLog` + `SYNC_LOG_WINDOW` 严格校验通过。
- 第 3 轮超差旧样本（`samples/step4/av_sync_15s_interactive/`、`samples/step4/av_sync_5m_interactive/`）与 4 组合成对照（`samples/step4/s4_r3_synthetic_checks/`）全部完整保留，未被覆盖。

#### 2.3 `S4-01` 入口退出码与正式 `sync.log` 强校验复测

- 修复 [`samples/step4/run_s4_01_avsync.ps1`](../../../samples/step4/run_s4_01_avsync.ps1)（消除 `Tee-Object` 污染函数返回流，同时禁止 `-Skip15Sec -Skip5Min` 无采集假通过）与 [`samples/step4/analyze_samples.ps1`](../../../samples/step4/analyze_samples.ps1)（新增 `-RequireSyncLog`，日志缺失/不完整/缺 `SameDesktop=True` 时直接返回 `11`，禁止静默退回首尾索引）。
- 入口端到端退出码验证日志见 [`samples/step4/s4_r4_tool_checks/tool_verification.log`](../../../samples/step4/s4_r4_tool_checks/tool_verification.log)（合成对照，仅验证工具入口退出码传播）：
  - 同时跳过 15 秒与 5 分钟：`WRAPPER_BOTH_SKIPPED_EXIT=8`（预期 `8`）
  - 合成通过样本 + 完整 `sync.log`：`WRAPPER_SYNTH_PASS_EXIT=0`（预期 `0`）
  - 合成 `+180 ms` 超差样本 + 完整 `sync.log`：`WRAPPER_SYNTH_OOT_EXIT=12`（预期 `12`）
  - 合成缺尾标 `sync.log`：`WRAPPER_SYNTH_INCOMPLETE_LOG_EXIT=11`（预期 `11`）

### 3. `S4-02` 工具修复与当前硬件边界

- **麦克风防串音脚本** [`samples/step4/run_s4_02_mic_antibleed.ps1`](../../../samples/step4/run_s4_02_mic_antibleed.ps1)：显式指定浮点格式 `aformat=sample_fmts=fltp,astats=metadata=0:reset=0`；严格区分 `ffmpeg` 执行/解析失败（退出码 `16`）与合法数字静音（`-inf`）；依据 `probe.log` 的实际录制态起止时间计算重叠窗口。此前第 3 轮独立麦克风人声实测样本（[`mic_antibleed_r3_standalone.log`](../../../samples/step4/mic_antibleed_实测/mic_antibleed_r3_standalone.log)）已由第 3 轮独立复审核验“该样本及测量条件下未检出串音”。
- **双播放端点切换脚本** [`samples/step4/run_s4_02_endpoint_switch.ps1`](../../../samples/step4/run_s4_02_endpoint_switch.ps1)：完全移除 `System.Media.SoundPlayer`（修复 PowerShell 7 `CS1069` 编译失败），改用纯 COM WASAPI `IAudioRenderClient` 在目标端点 ID（端点 A / 端点 B）上直接定点播放 440 Hz 与 1000 Hz 可区分测试声，按 `probe.log` 实际录制时间对齐切换时刻与分段，并对同一 MP4 分别做宽带与 `440 Hz` / `1000 Hz` 窄带显式浮点 `astats` 分析。
- **硬件阻塞现状**：本机仍仅 1 个活动播放端点 `扬声器/听筒 (Realtek(R) Audio)`（ID 尾缀 `18e04d18-5a0f-4370-a30a-f3a95956ccaa`），`run_s4_02_endpoint_switch.ps1` 只读预检返回 `ENDPOINT_SWITCH_PS51_EXIT=2`（本会话 PATH 中无 `pwsh`，`Add-Type` 源码已零 `System.Media` 依赖）。用户确认当前无第二个播放设备，双播放端点切换继续留证于 `DEF-002`。

### 4. Git 检查与延期边界

- `git diff --check`、`git diff --cached --check`、`git diff "7fc4a22c5f6cb8521611025ee98f05afa57b1675..HEAD" --check` 退出码均为 `0`。
- `DEF-001`（真实无默认播放端点）、`DEF-002`（双播放端点录制中切换实测）、`DEF-003`（Windows 11 x64 实机）、`DEF-004`（P2 `S3-07` 横幅优先级）均保留原关闭条件，详见 [`DEFERRED.md`](../../DEFERRED.md)。

---

## 第 3 轮（VR-CORE-001 第 4 步：复测工具修复、合成对照、真实交互桌面 15 秒/5 分钟实录与麦克风防串音实测）— 2026-12-09

### 1. 本轮范围与结论摘要

- **严格限定在验收工具与文档**：`src/` 与 `tests/` 业务源码零修改。
- **验收工具已按第 2 轮复审意见全部修复并完成合成对照验证**：
  - [`samples/step4/av_sync_harness/Program.cs`](../../../samples/step4/av_sync_harness/Program.cs)：移除 `--allow-mismatch` 放行参数；增加桌面查询失败（`<null>`/`<err:...>`）显式中止（退出码 `6`），桌面不匹配仍中止（退出码 `5`）。Release x64 重新构建 0 警告、0 错误。
  - [`samples/step4/analyze_samples.ps1`](../../../samples/step4/analyze_samples.ps1)：视频 `signalstats` 与音频 `silencedetect` 均加上 `-copyts` 保留容器原始 PTS 时间基准，与音频 `audio_start_time + sampleIndex/48000` 统一在同一容器媒体时间线；支持读取 `sync.log` 刺激窗口（`SYNC_LOG_WINDOW`）配对；对解码失败（退出码 `10`）、缺标/未配对（退出码 `11`）和超 `±100 ms` 容差（退出码 `12`）返回可区分的非零退出码。
  - [`samples/step4/run_s4_01_avsync.ps1`](../../../samples/step4/run_s4_01_avsync.ps1)、[`run_s4_02_mic_antibleed.ps1`](../../../samples/step4/run_s4_02_mic_antibleed.ps1)、[`run_s4_02_endpoint_switch.ps1`](../../../samples/step4/run_s4_02_endpoint_switch.ps1)：三份入口全部改为**带时间戳的新输出目录**（不再递归删除历史原片），修复 Windows PowerShell 5.1 将 `ffmpeg` 正常 stderr 误判为终止错误的问题；`S4-02` 两脚本改为**独立运行** `volumedetect` 与**独立运行浮点** `astats`（不再串接滤镜），记录进程起止/退出码、重叠时段、麦克风有效刺激校验，以及双端点切换前后 440 Hz / 1000 Hz 可区分测试声与实际切换时刻校验。
- **本轮新增真实交互桌面与现场人声实测结果**：
  - **`S4-01`（15 秒与 5 分钟端到端音画同步，真实 `Default` 桌面实录）**：用户已在真实 `Default` 桌面（`SameDesktop=True`、`Rect=(0,0,1920,1080)`）完成 15 秒与 5 分钟原片录制；同一容器媒体时间线实测结果**均超出 `±100 ms` 验收容差**（15 秒首偏差 `+101.0 ms`、尾偏差 `+92.3 ms`、漂移 `-8.6 ms`；5 分钟首偏差 `+97.4 ms`、尾偏差 `+287.9 ms`、漂移 `+190.5 ms`）。如实暴露了长时录制音频滞后漂移问题，供第 3 轮复审与后续专项排查。
  - **`S4-02` 第一子项（独立麦克风人声防串音，真实人声/拍手实录）**：已通过同期参考 WAV + 独立浮点 `astats` 实测确认 **0 串音**（同期重叠约 `7.79 s` 内，麦克风直录参考 RMS `-13.032 dBFS` / 峰值 `0.000 dBFS`，同一时间 VideoRecord MP4 音轨保持近静音 RMS `-127.502 dBFS` / 峰值 `-94.264 dBFS`，严格解码退出码 `0`）。
  - **`S4-02` 第二子项（录制中双播放端点切换）**：本机仍仅检测到 1 个活动播放端点（Realtek，ID 尾缀 `18e04d18-5a0f-4370-a30a-f3a95956ccaa`），用户确认当前无第二个播放设备，新版脚本只读预检返回退出码 `2`，继续保留为硬件阻塞与 `DEF-002` 待测项。
- **`S4-03`（P2 证据表述）**：已逐处在第 1 轮实施正文的默认配置、音频与设备、兼容性及延期小节加入明确更正标注，与第 2/3 轮、`DEFERRED.md`、`STATUS.md` 完全一致。

### 2. 工具合成对照验证（明确标注为合成素材，仅验证分析脚本正确性）

日志见 [`samples/step4/s4_r3_synthetic_checks/synthetic_verification.log`](../../../samples/step4/s4_r3_synthetic_checks/synthetic_verification.log)：

| 合成用例（SYNTHETIC） | 构造方式 | 视频/音频起点 | 实测首尾偏差与漂移 | 判定与退出码 |
| --- | --- | --- | --- | --- |
| `synth_01_zero_start_sync.mp4` | 零起点，2.0 s 与 12.0 s 同步闪光+1 kHz 嘀声 | `0.000000 s` / `0.000000 s` | 首 `0.0 ms` / 尾 `0.0 ms` / 漂移 `0.0 ms` | `Within100ms=True`，退出码 `0` |
| `synth_02_shifted_025s_sync.mkv` | 双轨同移 `+0.25 s`（`-output_ts_offset 0.25`） | `0.250000 s` / `0.250000 s` | 首 `0.0 ms`（`2.250000 s` vs `2.250042 s`）/ 尾 `0.0 ms` / 漂移 `0.0 ms` | `Within100ms=True`，退出码 `0` |
| `synth_03_out_of_tolerance_180ms.mp4` | 音频相对视频固定滞后 `+180 ms` | `0.000000 s` / `0.000000 s` | 首 `+180.0 ms` / 尾 `+180.0 ms` / 漂移 `0.0 ms` | `Within100ms=False`，退出码 `12` |
| `synth_04_missing_flash.mp4` | 全黑视频无闪光，仅 2 次嘀声 | `0.000000 s` / `0.000000 s` | `flashes=0, beeps=2` | `INSUFFICIENT_MARKERS`，退出码 `11` |

### 3. 真实交互桌面与现场人声实测结果（非合成）

#### 3.1 `S4-01` 真实 `Default` 桌面 15 秒与 5 分钟音画同步实测

| 实录样本 | 桌面身份与窗口 | 容器起点与严格解码 | 亮度范围（YAVG） | 开头视/音时间戳与偏差 | 结尾视/音时间戳与偏差 | 首尾变化量（漂移） | ±100 ms 判定与退出码 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 15 秒原片 [`Record_20261209_181136.mp4`](../../../samples/step4/av_sync_15s_interactive/Record_20261209_181136.mp4)（`204,392 bytes`、`15.019 s`） | `SessionId=1`、`Default/Default`、`SameDesktop=True`、`Rect=(0,0,1920,1080)`（[`sync.log`](../../../samples/step4/av_sync_15s_interactive/sync.log)） | `v=0.000000 s`、`a=0.000000 s`、严格解码 `0` | `450` 帧，`16.008–234.994` | `2.000000 s` / `2.100958 s`（`+101.0 ms`） | `12.500000 s` / `12.592333 s`（`+92.3 ms`） | `-8.6 ms` | `False`，退出码 `12`（[`analysis_r3.log`](../../../samples/step4/av_sync_15s_interactive/analysis_r3.log)） |
| 5 分钟原片 [`Record_20261209_181607.mp4`](../../../samples/step4/av_sync_5m_interactive/Record_20261209_181607.mp4)（`3,854,370 bytes`、`300.011 s`） | `SessionId=1`、`Default/Default`、`SameDesktop=True`、`Rect=(0,0,1920,1080)`（[`sync.log`](../../../samples/step4/av_sync_5m_interactive/sync.log)） | `v=0.000000 s`、`a=0.000000 s`、严格解码 `0` | `9000` 帧，`16.008–234.994` | `2.000000 s` / `2.097396 s`（`+97.4 ms`） | `297.500000 s` / `297.787917 s`（`+287.9 ms`） | `+190.5 ms` | `False`，退出码 `12`（[`analysis_r3.log`](../../../samples/step4/av_sync_5m_interactive/analysis_r3.log)） |

- 说明：两条样本均经 `SYNC_LOG_WINDOW` 配对，且 `silencedetect -copyts` 交叉核对起音时间与 PCM 采样检测一致（误差 `< 0.1 ms`）。实测表明本机默认录制管线在 5 分钟长录中存在约 `+190.5 ms` 的音频滞后漂移（超出提案 `±100 ms` 容差），因本轮整改范围严格限定在验收工具与文档，未修改录制业务代码。

#### 3.2 `S4-02` 独立麦克风人声防串音实测（独立 `volumedetect` 与独立浮点 `astats`）

原始日志见 [`samples/step4/mic_antibleed_实测/mic_antibleed_r3_standalone.log`](../../../samples/step4/mic_antibleed_实测/mic_antibleed_r3_standalone.log) 与 [`probe.log`](../../../samples/step4/mic_antibleed_实测/probe.log)：

- **同期录制重叠窗口**：麦克风直录参考 [`mic_reference.wav`](../../../samples/step4/mic_antibleed_实测/mic_reference.wav)（`1,409,162 bytes`、`7.988 s`，创建 `18:12:05.917` 至末写 `18:12:14.417`）与 VideoRecord 探针录制 [`Record_20261209_181205.mp4`](../../../samples/step4/mic_antibleed_实测/Record_20261209_181205.mp4)（`3,578,686 bytes`、`8.000 s`，`probe.log` 录制态 `18:12:05.702` 至 `Stop()` `18:12:13.705`）存在约 `7.79 s` 同期重叠。
- **独立 `volumedetect` 对比**：
  - 麦克风参考 WAV：`mean_volume = -13.0 dB`、`max_volume = 0.0 dB`（有效人声/拍手刺激）。
  - VideoRecord MP4 音轨：`mean_volume = -91.0 dB`、`max_volume = -90.3 dB`。
- **独立浮点 `astats`（不与 `volumedetect` 串接）对比**：
  - 麦克风参考 WAV：`OVERALL Peak = 0.000265 dBFS`、`OVERALL RMS = -13.031565 dBFS`。
  - VideoRecord MP4 音轨：`OVERALL Peak = -94.264076 dBFS`、`OVERALL RMS = -127.501765 dBFS`。
- **严格解码**：`STRICT_DECODE_EXIT = 0`。结论：**独立麦克风人声防串音实测通过**。

#### 3.3 `S4-02` 录制中双播放端点切换（本机硬件阻塞）

- 运行升级后的 `run_s4_02_endpoint_switch.ps1`：`SWITCH_R3_EXIT = 2`，仅检测到 1 个活动播放端点 `扬声器/听筒 (Realtek(R) Audio) | {0.0.0.00000000}.{18e04d18-5a0f-4370-a30a-f3a95956ccaa}`；用户确认当前无第二个播放设备，继续保留在 `DEF-002` 待双端点硬件补测。

### 4. Git 与规范检查

- `git diff --check`、`git diff --cached --check`、`git diff "7fc4a22c5f6cb8521611025ee98f05afa57b1675..HEAD" --check` 退出码均为 `0`。
- `src/` 与 `tests/` 未发生任何修改。
