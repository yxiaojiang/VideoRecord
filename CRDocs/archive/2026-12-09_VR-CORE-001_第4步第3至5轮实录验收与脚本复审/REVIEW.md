# 历史独立审核记录 — VR-CORE-001 第 4 步第 3~5 轮（归档）

> 本文件自活动区 `CRDocs/REVIEW.md` 完整迁出，保留第 3~5 轮原始审核结论、问题 ID、复核证据与执行者提示词，仅按归档路径重定位相对链接。返回 [`INDEX.md`](INDEX.md)。

## 第 5 轮独立复审

- **日期与裁定**　2026-12-09，`VR-CORE-001` 第 4 步 `REJECTED`。`S4-01` 的一对一配对和两条校准实录通过复核，正式日志仍可缺项通过。`S4-02` 已拒绝空窗口，双端点报告仍可接受不完整音轨，切换时间线和采集线程清理也有缺口。两项均维持 P1 `OPEN`。`S4-03` 延续 `RESOLVED`，`S4-04` 本轮 `RESOLVED`。 [第 4 步验收口径](../../../docs/DevelopmentPlan.md#L59) · [第 5 轮实施](IMPLEMENTATION.md#第-5-轮vr-core-001-第-4-步第-2-轮归档s4-01-一对一配对与正式日志校验s4-02-格式窗口空测量校验及-s4-04-行锚修正-2026-12-09)

### P1 `VR-CORE-001-S4-01` `OPEN` — 正式日志缺少时长或成功状态仍可通过

- 独立复跑送审 13 项，退出码全部符合预期。重叠和倒序触发窗口均拒绝，四条原片均配对为 `0/1/0/1`、严格解码退出 `0`。校准原片的 15 秒首尾为 `+50.4 / +50.4 ms`，5 分钟为 `+49.6 / +49.6 ms`，两条首尾变化均 `0.0 ms`，分析退出 `0`。旧原片的 15 秒为 `+101.0 / +92.3 ms`，5 分钟为 `+97.4 / +287.9 ms`，分析均退出 `12`。四条独立副本均与原片 SHA-256 一致。 [入口与合成回归](../../../samples/step4/codex_r5_audit_01a25aff/avsync_controls.log) · [校准 15 秒](../../../samples/step4/codex_r5_audit_01a25aff/r4_15s/analysis.log) · [校准 5 分钟](../../../samples/step4/codex_r5_audit_01a25aff/r4_5m/analysis.log) · [旧 15 秒](../../../samples/step4/codex_r5_audit_01a25aff/r3_15s/analysis.log) · [旧 5 分钟](../../../samples/step4/codex_r5_audit_01a25aff/r3_5m/analysis.log)
- 正式入口 `-VerifyExistingSample` 会传入 `-RequireSyncLog`。对同一通过的合成样本，分别删去 `STARTED` 的 `DurationSec`、删去 `STOPPED` 的 `Succeeded=True`、交换首尾标记在日志中的行位置但保留原触发数值，三个变体仍全部退出 `0`。代码只在成功匹配时长时比较容器，并仅排斥字面 `Succeeded=False`。首尾正则各自搜索整份日志，因而只验证触发数值的先后。正式模式应验证同一次采集的有序且完整的记录，必需字段缺失、重复冲突或完成失败时应退出 `11`。 [正式入口](../../../samples/step4/run_s4_01_avsync.ps1#L18) · [日志解析](../../../samples/step4/analyze_samples.ps1#L95) · [时长判断](../../../samples/step4/analyze_samples.ps1#L137) · [三项复现](../../../samples/step4/codex_r5_audit_01a25aff/avsync_controls.log#L69)
- 旧 `SoundPlayer` 的独立探针原始证据仍未找到。当前证据支持更换刺激后未复现超差。第 4 轮实施正文中关于 `92.44–221.06 ms` 和唯一归因的历史表述应补就地索引至第 5 轮限定口径，便于单独查阅旧记录。 [历史表述](IMPLEMENTATION.md#L67) · [本轮证据边界](IMPLEMENTATION.md#L20)

### P1 `VR-CORE-001-S4-02` `OPEN` — 双端点测量仍缺音轨覆盖和可靠的切换时间线

- **分段校验用容器时长和正样本数。** 8 秒合成 MP4 中放入仅 1.2 秒的音轨，请求 `1.0–3.5 s`，只量到 `9,600` 个样本（约 `0.2 s`），函数仍返回成功。另用真实报告分支复跑 8 秒纯静音 MP4，以受控端点观察和时间线作输入，报告给出 `SWITCH_AND_BANDS_MEASURED`、退出 `0`，两段目标与对照频带的 RMS 都是 `-inf`。有效静音可以作为设备行为的测量结果。验收报告仍需先验证音轨覆盖，再分别给出两个目标频率在 MP4 中检出或未检出的判定，明确区别测量失败、有效未检出和目标频率检出。 [区间及频带判断](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L435) · [报告判定](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L619) · [部分音轨与静音对照](../../../samples/step4/codex_r5_audit_01a25aff/endpoint_branch_control.log)
- **切换时间记录的是阻塞调用结束后的首次观察。** 主循环同步执行端点 A 约 2.5 秒的播放及回环观测，期间暂停默认设备轮询。若用户在 A 播放中切换，下一次轮询可能将切换时间记在 A 结束以后，顺序校验随之通过。首个新 ID 锁定后也未核对 B 刺激期间的默认设备，切回 A 时仍可在 B 定点播放并通过时间线。需持续观测默认端点，或明确记录可验证的切换时间区间，并确认端点状态覆盖对应刺激段。此项为代码路径核验。 [默认设备轮询与切换记录](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L511) · [A 段同步调用](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L523) · [顺序校验](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L595)
- **渲染失败会跳过回环线程停机。** `capThread.Start()` 之后，`Render.Start/GetCurrentPadding/GetBuffer/ReleaseBuffer` 任一错误会跳至仅释放格式指针的 `finally`。前台采集线程可能持续轮询，外层即使捕获渲染异常也无法保证进程退出。采集错误分支也未把 HRESULT 纳入观测结果。应覆盖采集线程启动后的所有退出路径，停止并回收线程和客户端，明确报告采集故障。此项为代码路径核验，未在本机注入原生故障。 [启动与渲染](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L324) · [采集错误](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L269) · [成功路径和清理](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L365)
- **本机复核边界**　PowerShell 7 只读预检枚举到一个活动 Realtek 播放端点并退出 `2`。Windows PowerShell 5.1 在审核环境直接执行受本机执行策略限制。离线越界与缺文件分别退出 `16`，有效数字静音和 `440 Hz` 对照均退出 `0`。麦克风脚本原测量函数复跑历史 WAV/MP4 的媒体 `2–6 s` 段，RMS 为 `-13.087 / -127.570 dBFS`，有效静音与越界也正确区分。麦克风防串音结论限于历史样本及其测量条件。双端点切换、同端点回环和故障清理仍待具备相应条件后验证。 [端点预检和离线复跑](../../../samples/step4/codex_r5_audit_01a25aff/endpoint_preflight_and_offline.log) · [麦克风测量复跑](../../../samples/step4/codex_r5_audit_01a25aff/mic_measure_control.log)

### 归档、源码与延期边界

- 第 2 轮归档含索引、状态快照、实施和独立审核，保留当轮 `REJECTED`、三个问题 ID、证据和第 3 轮提示词，并登记在总索引。核对了相关归档的 92 个本地链接路径和行锚范围。`S4-04` 指向的第 1 轮归档实施 `#L30` 现为音频与设备行。回写后活动区保留第 5、4、3 轮。 [第 2 轮归档](../2026-12-09_VR-CORE-001_第4步第2轮整改与阻塞留证/INDEX.md) · [总索引](../INDEX.md) · [链接复核](../../../samples/step4/codex_r5_audit_01a25aff/archive_links.log)
- `HEAD` 仍为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案、`src/` 与 `tests/` 的 23 个工程文件与第 2 轮独立清单的路径及 SHA-256 全部匹配。四份脚本语法检查通过，`AvSyncHarness` x64 Release 构建零警告、零错误。受审脚本位于 Git 忽略的 `samples/` 下，工作区脚本以直接读取和运行复核。 [文件校验](../../../samples/step4/codex_r5_audit_01a25aff/source_check.log) · [Harness 构建](../../../samples/step4/codex_r5_audit_01a25aff/harness_build.log) · [Git 与语法检查](../../../samples/step4/codex_r5_audit_01a25aff/git_and_syntax.log)
- `DEF-001` 至 `DEF-004` 保留原关闭条件。`DEF-002` 仍需两个活动播放端点、实际切换、可区分的测试声与同一 MP4 的收录行为留证，并保持 15 秒和 5 分钟的首尾偏差均在 `±100 ms` 内。 [延期清单](../../DEFERRED.md)

### 第 6 轮执行者整改提示词

```text
读取项目规则和 CRDocs。写入第 6 轮前先完整归档第 3 轮实施、独立审核和状态索引并登记总索引。按第 5 轮独立复审修复 S4-01，正式模式校验一次有序采集的必需字段及成功终态，保留四条原片与已有回归，补缺时长、缺成功状态、日志行乱序和冲突记录用例。第 4 轮 SoundPlayer 历史归因补就地证据限定。修复 S4-02，按音轨实际覆盖验证测量窗口，分别给出两频段的检出结果，保留有效静音和测量失败的区分。补部分音轨、静音及错频对照，用受控时间线验证提前切换和切回的判定，并覆盖 WASAPI 采集/渲染异常的停机清理。具备两个活动播放端点时再补实际切换及同一 MP4 留证，硬件仍受限则保留在 DEF-002。保留 DEF-001 至 DEF-004 的关闭条件。范围限于验收工具和文档，写入 IMPLEMENTATION.md 和 STATUS.md 后交第 6 轮独立复审。
```

## 第 4 轮独立复审

- **日期与裁定**　2026-12-09，`VR-CORE-001` 第 4 步 `REJECTED`。两条校准后的 Windows 10 实录均满足 ±100 ms，`S4-01` 的实机同步子项通过。正式分析仍可重复使用同一组标记并误报通过，`S4-01` 保持 P1 `OPEN`。`S4-02` 的麦克风实测结论继续有效，双端点分支仍有分析假成功和硬件缺口，保持 P1 `OPEN`。`S4-03` 延续 `RESOLVED`。 [开发计划](../../../docs/DevelopmentPlan.md#L57) · [第 4 轮实施](IMPLEMENTATION.md#第-4-轮vr-core-001-第-4-步第-1-轮归档刺激校准与-15-秒5-分钟-00-ms-漂移实测通过s4-01s4-02-工具闭环-2026-12-09)

### 成果与归档核对

- 第 1 轮归档含索引、历史状态快照、实施及独立审核正文。对照归档前记录，保留了 `REJECTED`、三个问题 ID 及当时分级、两份正文的验收数据和证据边界、第 3 轮就地更正标注及第 2 轮提示词。状态文件是第 1 轮的独立快照。总索引和四个归档文件的相对路径均可解析。写入后 `REVIEW.md`、`IMPLEMENTATION.md` 与状态索引均只有第 4、3、2 轮。 [第 1 轮档案](../2026-12-09_VR-CORE-001_第4步第1轮验收与送审/INDEX.md) · [总索引](../INDEX.md)
- **P2 `VR-CORE-001-S4-04` `OPEN`**。归档 `REVIEW.md` 的 `S4-03` 原“实施记录”行锚 `#L31` 在归档后落到音画同步行，实际音频与设备在 `#L30`。本次重连了活动审查正文中三个仍指向旧活动实施位置的链接。归档正文按送审版保留，后续校正该行锚即可，历史裁定正文保留。 [归档引用](../2026-12-09_VR-CORE-001_第4步第1轮验收与送审/REVIEW.md#L16) · [归档目标](../2026-12-09_VR-CORE-001_第4步第1轮验收与送审/IMPLEMENTATION.md#L30) · [链接核对](../../../samples/step4/codex_r4_audit_1796821774461/archive_links.log)

### P1 `VR-CORE-001-S4-01` `OPEN` — 两条校准实录通过，正式配对可重复计同一刺激

送审日志记录 Session 1、`Default/Default`、`QueryValid=True`、`SameDesktop=True` 和可见的全屏窗口。对两条 SHA-256 与送审一致的原片副本，独立提取亮度起跳与 `silencedetect -copyts` 音频起点，并复跑正式分析。H.264 均为 30 FPS，AAC 包时间戳连续，两个样本的严格解码与分析退出均为 0。

| 样本 | 容器时长 | 首闪光 / 起音 | 尾闪光 / 起音 | 首偏差 | 尾偏差 | 首尾变化 |
| --- | ---: | --- | --- | ---: | ---: | ---: |
| [15 秒原片](../../../samples/step4/av_sync_15s_20261209_205821/Record_20261209_205823.mp4) | 15.000000 s | 2.000000 / 2.050396 s | 12.500000 / 12.550396 s | +50.4 ms | +50.4 ms | 0.0 ms |
| [5 分钟原片](../../../samples/step4/av_sync_5m_20261209_205844/Record_20261209_205845.mp4) | 300.010667 s | 2.000000 / 2.049583 s | 297.500000 / 297.549583 s | +49.6 ms | +49.6 ms | 0.0 ms |

- 三层校准有可复核日志。15 秒回环观察减 WPF 渲染回调的首尾值为 `34.08/32.05 ms`，5 分钟为 `30.77/31.70 ms`。源码确为预热的连续 WASAPI 渲染和独立回环采集。回环日志记收到超过幅值阈值的包时的线程时刻，WPF 日志记渲染回调时刻，故差值只代表这两类观察点。两条新样本支持更换刺激后同步通过。本工作区未找到旧 `SoundPlayer` 的 `92.44–221.06 ms` 独立探针原始记录，无法复核该历史范围，也无法把以前的全部偏差唯一归因于旧播放器。 [15 秒采集日志](../../../samples/step4/av_sync_15s_20261209_205821/sync.log) · [5 分钟采集日志](../../../samples/step4/av_sync_5m_20261209_205844/sync.log) · [校准差值](../../../samples/step4/codex_r4_audit_1796821774461/calibration_check.log) · [15 秒复量](../../../samples/step4/codex_r4_audit_1796821774461/15s_independent.log) · [5 分钟复量](../../../samples/step4/codex_r4_audit_1796821774461/5m_independent.log)
- PowerShell 7 独立复跑双跳过、离线通过、离线超差和缺尾日志，返回 `8/0/12/11`。一键入口的报告正文和整数返回值已分离。补充合成对照将正式日志的首尾触发分别写为 `2000/2100 ms`，两窗口重叠。分析器将开头同一闪光和同一起音同时作为首、尾，忽略 12 秒的第二次刺激并退出 0。须校验正式日志首尾顺序、间隔及目标样本匹配，并要求首尾各使用独立刺激。此缺陷不影响上述两条原片的独立复量结果。 [送审入口日志](../../../samples/step4/s4_r4_tool_checks/tool_verification.log) · [独立入口复跑](../../../samples/step4/codex_r4_audit_1796821774461/wrapper_recheck.log) · [实际配对逻辑](../../../samples/step4/analyze_samples.ps1#L183)
- 第 3 轮两条超差原片及四条合成素材均匹配第 3 轮独立副本的 SHA-256。Harness x64 Release 构建 0 警告、0 错误，四份 PowerShell 脚本语法检查通过。 [历史素材校验](../../../samples/step4/codex_r4_audit_1796821774461/source_and_prior_media.log) · [Harness 构建](../../../samples/step4/codex_r4_audit_1796821774461/harness_build.log)

### P1 `VR-CORE-001-S4-02` `OPEN` — 单端点阻塞已复现，切换分支仍可能将空测量判为成功

- PowerShell 7.6.9 独立运行原脚本只读前置段，内嵌 C# 编译成功，仅枚举到一个活动 Realtek 播放端点，ID 尾缀 `18e04d18-5a0f-4370-a30a-f3a95956ccaa`，退出 2。麦克风分析函数用历史 WAV/MP4、合成静音和不存在的文件独立复跑。显式浮点 `astats` 可将有效 `-inf` 与执行失败区分。脚本会用录制态及停录日志对齐，缺少标记时回退进程时间，麦克风起点也仍以进程启动时间估算。第 3 轮防串音结论继续限定于其样本和测量条件。 [只读端点前置](../../../samples/step4/codex_r4_audit_1796821774461/endpoint_preflight.log) · [音频对照](../../../samples/step4/codex_r4_audit_1796821774461/audio_control.log) · [麦克风对齐实现](../../../samples/step4/run_s4_02_mic_antibleed.ps1#L72)
- 双端点脚本已按 ID 调用 WASAPI，意图分别向 A/B 渲染 440/1000 Hz，并基于实际录制起点换算 MP4 分段。当前渲染只按 `bitsPerSample == 32` 写入浮点，未核验实际格式类型，其他位深仍会释放未填入测试声的帧。切换计划使用进程计时，事后只解析录制开始，未验证切换和两段刺激都落在有效录制时间内，也缺少各端点实际输出的独立观测。按完整脚本的测量函数对 1 秒合成 WAV 请求 10–12.5 秒音频，无整体电平结果，函数仍返回 `True`，可让切换分支在空样本下报告 `SWITCH_AND_BANDS_MEASURED`。应校验目标混音格式、录制起止、真实输出与频段测量存在性，再补双端点原片。 [定点渲染](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L119) · [切换与分析](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L208) · [空窗口复现](../../../samples/step4/codex_r4_audit_1796821774461/audio_control.log)

### 源码与延期边界

- `HEAD` 仍为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案、`src/` 与 `tests/` 的 23 个未跟踪文件逐项匹配第 2 轮独立 SHA-256 清单，本轮未改业务源码。工作树、暂存区、提交范围、基线到工作树的 `git diff --check` 均通过，未跟踪工程、受审工具和第 1 轮归档另做无索引空白检查。 [文件哈希](../../../samples/step4/codex_r4_audit_1796821774461/source_and_prior_media.log) · [Git 检查](../../../samples/step4/codex_r4_audit_1796821774461/git_checks.log)
- `DEF-001` 仍要求真实无默认播放端点时提示可读且无输出，`T02` 保持受控边界。`DEF-002` 仍要求双端点在同一录制中的切换、可区分测试声实际输出与原片收录，并保持两个时长首尾 ±100 ms。`DEF-003` 保留 Windows 11 x64 实机构建与验收。`DEF-004` 保留同会话详情横幅终态原因与目录反馈条件。四项关闭标准未降级。 [延期清单](../../DEFERRED.md)

### 第 5 轮执行者整改提示词

```text
读取项目规则和 CRDocs。写入第 5 轮前先完整归档第 2 轮实施、审核和状态索引并登记总索引。按 REVIEW.md 第 4 轮复审修复 S4-01 正式日志与双标记一对一配对，补重叠窗口、错配日志以及通过/超差旧原片的回归，保留本轮通过的两条原片和校准日志。若能取得，补交旧 SoundPlayer 独立探针的原始日志及运行命令；否则将历史原因限定为经更换测试刺激后未复现。修复 S4-02 对实际录制起止、端点混音格式、空窗口与测量失败的校验，具备两活动播放端点时补两个端点的实际频率输出、切换时间线、同一 MP4 的收录行为和原始证据；仍受限则保留硬件阻塞，继续按 DEF-002 待测。修正第 1 轮归档中 S4-03 的实施行锚。保留 DEF-001 至 DEF-004 的关闭条件，范围限于验收工具和文档，交第 5 轮独立复审。
```

## 第 3 轮独立复审

- **日期与裁定**　2026-12-09，`VR-CORE-001` 第 4 步 `REJECTED`。实录已补齐，`S4-01` 两种时长均超出 ±100 ms，且一键入口仍会吞掉失败退出码。`S4-02` 的麦克风防串音子项通过本次样本复核，双播放端点切换仍缺实际证据。`S4-03` `RESOLVED`。 [第 4 步验收表](../../../docs/DevelopmentPlan.md#L59) · [第 3 轮实施](IMPLEMENTATION.md#第-3-轮vr-core-001-第-4-步复测工具修复合成对照真实交互桌面-15-秒5-分钟实录与麦克风防串音实测-2026-12-09)

### P1 `VR-CORE-001-S4-01` `OPEN` — 音画同步实录超差，入口仍会误报退出码

视听偏差按音频起音减闪光 PTS 计算，首尾变化按尾偏差减首偏差计算。对送审原片逐一计算 SHA-256，在与原片字节一致的副本上复跑当前分析器，并单独用 `-copyts` 复核画面亮度起跳、音频起音和 AAC 包时间戳。两条捕获日志均记录 Session 1、`Default/Default` 和可见的全屏刺激窗口，原片各含两次完整刺激。两条样本均严格解码通过，AAC 包时间戳连续。

| 样本 | 容器时长 | 开头闪光 / 起音 | 结尾闪光 / 起音 | 首偏差 | 尾偏差 | 首尾变化 | 判定 |
| --- | ---: | --- | --- | ---: | ---: | ---: | --- |
| [15 秒原片](../../../samples/step4/av_sync_15s_interactive/Record_20261209_181136.mp4) | 15.018667 s | 2.000000 / 2.100958 s | 12.500000 / 12.592333 s | +101.0 ms | +92.3 ms | −8.6 ms | 超差，12 |
| [5 分钟原片](../../../samples/step4/av_sync_5m_interactive/Record_20261209_181607.mp4) | 300.010667 s | 2.000000 / 2.097396 s | 297.500000 / 297.787917 s | +97.4 ms | +287.9 ms | +190.5 ms | 超差，12 |

- 独立的 `silencedetect -copyts` 起音与 PCM 对应值相差约 0.063 ms。15 秒首偏差仅略超阈值，应结合约 33.3 ms 的视频帧粒度复测。5 分钟尾偏差超阈值 187.9 ms，明确不达标。5 分钟视频标记间隔约 295.500 s，与触发日志一致，音轨标记间隔约 295.691 s。Harness 用 WPF 更新画面和异步 `SoundPlayer.Play()` 分别触发刺激，日志记调用时刻。这批原片确认样本存在首尾变化，仍需独立校准刺激输出时刻才能定位到播放、回环、采集或封装环节。 [15 秒分析](../../../samples/step4/codex_r3_audit_1796812262240/15s_analyzer.log) · [15 秒独立 PTS](../../../samples/step4/codex_r3_audit_1796812262240/15s_independent_pts.log) · [5 分钟分析](../../../samples/step4/codex_r3_audit_1796812262240/5m_analyzer.log) · [5 分钟独立 PTS](../../../samples/step4/codex_r3_audit_1796812262240/5m_independent_pts.log) · [15 秒采集日志](../../../samples/step4/av_sync_15s_interactive/sync.log) · [5 分钟采集日志](../../../samples/step4/av_sync_5m_interactive/sync.log) · [刺激实现](../../../samples/step4/av_sync_harness/Program.cs#L198)
- 分析器的四组送审合成对照独立复跑分别返回 `0/0/12/11`，无效 MP4 返回 `10`。视频和起音交叉检查均使用 `-copyts`，第 2 轮因 AAC 导致两轨起点不同的同移样本复跑也为 0。两条实录都采用 `SYNC_LOG_WINDOW`，两个给错的窗口返回 `11`。显式传入只有一个标记的合成日志时，分析器会退回首尾索引并返回 0。正式录制应在日志缺失、不完整或无法配对时失败。 [送审合成日志](../../../samples/step4/s4_r3_synthetic_checks/synthetic_verification.log) · [独立合成复跑](../../../samples/step4/codex_r3_audit_1796812262240/synthetic_recheck.log) · [补充对照](../../../samples/step4/codex_r3_audit_1796812262240/additional_controls.log) · [配对实现](../../../samples/step4/analyze_samples.ps1#L124)
- 一键入口的采集替身测试保留了原有分析与退出路径。分析器返回 0 时，入口错误显示未通过。分析器返回 12 时，入口进程实际返回 0。原因是 `Tee-Object` 将报告正文与函数返回的退出码放入同一成功输出流。两个时长同时跳过也会显示全部通过。须让入口返回单一退出码并拒绝无采集的通过结论，用合成样本验证整个入口的成功、超差和异常传播。 [入口复现](../../../samples/step4/codex_r3_audit_1796812262240/wrapper_recheck.log) · [一键入口](../../../samples/step4/run_s4_01_avsync.ps1#L33)

### P1 `VR-CORE-001-S4-02` `OPEN` — 麦克风子项有实测，双播放端点切换受阻

- 对参考 WAV 和对应 MP4 独立解码均为 0，分别运行 `volumedetect` 和显式浮点 `astats`。参考 WAV RMS 为 `−13.032 dBFS`，MP4 音轨 RMS 为 `−127.502 dBFS`、峰值为 `−94.264 dBFS`。两段各取媒体 2–6 秒，RMS 分别为 `−13.087/−127.570 dBFS`。约 7.79 秒重叠由文件时间与录制态、停录日志估算，送审记录将刺激记为现场人声或拍手。支持本次样本在有明确麦克风刺激时未检出串音。录轨仍有低电平非零样本，应将实施记录中的“0 串音”限定为该样本和测量条件。 [送审复测日志](../../../samples/step4/mic_antibleed_实测/mic_antibleed_r3_standalone.log) · [独立整段复量](../../../samples/step4/codex_r3_audit_1796812262240/mic_recheck.log) · [中段复量](../../../samples/step4/codex_r3_audit_1796812262240/mic_middle_recheck.log)
- 两份脚本已拆开 `volumedetect` 与 `astats`。近静音 MP4 的 AAC 解码格式为浮点，参考 WAV 为 `s16`，麦克风脚本只拆开滤镜而未显式指定浮点。它还把 MP4 电平测量缺失与静音共用 `-999`，可能在参考刺激有效时让测量失败通过。应明确区分缺少测量值和有效的 `-inf`，验证原生命令返回值，并以日志记录的实际采集范围计算重叠。 [麦克风脚本](../../../samples/step4/run_s4_02_mic_antibleed.ps1#L67)
- PowerShell 7 中，升级脚本的只读前置段在内嵌 C# 引用 `SoundPlayer` 时报 `CS1069`。独立隔离其 CoreAudio 枚举段后复跑，仍仅一个活动 Realtek 端点，ID 尾缀 `18e04d18-5a0f-4370-a30a-f3a95956ccaa`，退出 2。硬件阻塞成立，双端点交互未验证。切换路径虽新增 440 Hz / 1000 Hz 和轮询日志，调用 `SoundPlayer` 前查询的默认设备只说明当时的系统默认值。脚本仍以进程启动计时的固定窗口比较电平，未验证两个频率分别由标记的端点输出，也未按频率确认 MP4 收录。需补兼容性及基于实际录制和切换时刻的端点与频率留证。 [PowerShell 7 只读前置段](../../../samples/step4/codex_r3_audit_1796812262240/endpoint_readonly.log) · [CoreAudio 枚举](../../../samples/step4/codex_r3_audit_1796812262240/endpoint_mmdevice.log) · [切换脚本](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L132)

### P2 `VR-CORE-001-S4-03` `RESOLVED` — 第 1 轮历史表述已更正

- 默认配置、音频与设备、兼容性及延期小节均有就地更正标注。近静音数值、启用音频时 `AudioOptions.AudioSources` 只含默认回环源、Windows 10 已完成子项的口径一致。旧内容仍可按第 1 轮历史上下文追溯。 [历史正文](../2026-12-09_VR-CORE-001_第4步第1轮验收与送审/IMPLEMENTATION.md#第-1-轮vr-core-001-第-4-步验收与-crdocs-送审-2026-12-09) · [当前延期](../../DEFERRED.md) · [实际配置](../../../src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs#L77)

### 工具、业务源码与延期边界

- 三份一键入口均使用带时间戳的新目录，已移除历史目录的递归清理。四份 PowerShell 脚本语法检查通过。`AvSyncHarness` x64 Release 构建 0 警告、0 错误，源码已移除 `--allow-mismatch`，查询失败和不匹配分别在创建刺激窗口前返回 6 和 5。两条原片的历史日志没有新版 `QueryValid` 字段，支持交互桌面采集与离线复测结论。新版中止分支为代码核验，本轮未改变桌面状态复现。 [Harness 构建](../../../samples/step4/codex_r3_audit_1796812262240/harness_build.log) · [中止分支](../../../samples/step4/av_sync_harness/Program.cs#L83) · [语法及源码校验](../../../samples/step4/codex_r3_audit_1796812262240/source_recheck.log)
- `HEAD` 仍为 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案、`src/` 与 `tests/` 的 23 个未跟踪手写工程文件与第 2 轮独立清单逐一匹配，SHA-256 全部一致。两条音画原片和麦克风原件仅作只读复核。`git diff --check` 系列与未跟踪文件的空白检查通过。 [源码校验](../../../samples/step4/codex_r3_audit_1796812262240/source_recheck.log) · [Git 检查](../../../samples/step4/codex_r3_audit_1796812262240/git_checks.log)
- `DEF-001` 保留真实无端点主机上可读提示且无输出，`T02` 维持受控边界。`DEF-002` 仍需双端点切换及可区分测试声的原始证据，以及两个时长各自首尾通过 ±100 ms。条目新增的“经专项评审确认替代口径”属于未来待审批事项，本轮无采纳记录，当前继续执行 ±100 ms。`DEF-003` 保留 Windows 11 x64 实机构建与第 4 步验收。`DEF-004` 保留 P2 `S3-07` 原关闭条件。 [延期清单](../../DEFERRED.md) · [开发计划](../../../docs/DevelopmentPlan.md#L63)
- 本轮写入后活动区为第 1 至第 3 轮。下轮写入第 4 轮实施或审核记录之前，先完整归档第 1 轮实施、审核和状态索引并登记总索引。 [归档规则](../../README.md#归档流程硬规则) · [归档总索引](../INDEX.md)

### 第 4 轮执行者整改提示词

```text
读取项目规则和 CRDocs。新增第 4 轮记录前，完整归档第 1 轮实施、审核和状态索引并登记 CRDocs/archive/INDEX.md，保留证据链接和历史裁定。按第 3 轮复审处理 S4-01/S4-02。修复 S4-01 一键入口退出码和无采集假通过，正式采集要求完整有效的 sync.log。保留合成复现和首尾超差样本。先校准闪光实际呈现与嘀声实际输出的时间，再重复 15 秒与 5 分钟实录，区分刺激延迟、回环采集和编码封装时间线。根据定位结果提出最小修复，涉及业务源码时先明确变更范围。继续用同一媒体时间线核对每条首尾 ±100 ms，报告首尾变化与严格解码结果。
修 S4-02 脚本的 PowerShell 兼容性、浮点格式、分析失败与无声的区分。具备两活动播放端点时，按实际录制时间对齐切换和音频标记，分别留存两个端点的可区分测试声实际输出及同一 MP4 收录证据；硬件仍不足则继续留证。保留 DEF-001 至 DEF-004 的关闭条件。将实际结果写入 IMPLEMENTATION.md，更新 STATUS.md 为 READY_FOR_REVIEW，交第 4 轮独立复审。
```
