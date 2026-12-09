# 历史独立审核记录 — VR-CORE-001 第 4 步第 2 轮（归档）

> 本文件自活动区 `CRDocs/REVIEW.md` 完整迁出，保留原始审核结论、问题 ID、复核证据与第 3 轮执行者整改提示词，仅按归档路径重定位相对链接。返回 [`INDEX.md`](INDEX.md)。

## 第 2 轮独立复审

- **日期与裁定**　2026-12-09，`VR-CORE-001` 第 4 步 `REJECTED`。`S4-01`、`S4-02` 仍为 P1 `OPEN`，验收证据有现场缺口，且复测工具已有可在当前环境修正的判定和留证缺陷。执行者的桌面阻塞与本机双端点硬件阻塞按各自范围记录。已独立核验的 Windows 10 子项继续有效。`S4-03` 仍为 P2 `OPEN`。 [第 4 步验收表](../../../docs/DevelopmentPlan.md#第-4-步验收与-crdocs-送审) · [第 2 轮实施](IMPLEMENTATION.md#第-2-轮vr-core-001-第-4-步s4-01-至-s4-03-整改与环境阻塞留证-2026-12-09)

### P1 阻断项

1. **`VR-CORE-001-S4-01` `OPEN` — 音画分析会误判，15 秒与 5 分钟的实录仍待补。**
   - 送审 `sync.log` 记录 Session 1、线程桌面 `exebox-*`、输入桌面 `Default`、`SameDesktop=False` 及中止行。独立构建 `AvSyncHarness` 的 x64 Release 通过，0 警告、0 错误。源代码在创建刺激窗口和启动录制前调用只读桌面查询，默认在不匹配时返回 5，一键脚本也未传入 `--allow-mismatch`。该参数只能跳过工具自身的中止判断，仍需去掉正式验收路径的放行入口，并对桌面身份读取失败明确中止。审核会话只读查询为 Session 1、`Default/Default`、`SameDesktop=True`，执行者隔离桌面的记录只适用于其会话，本轮未复现其历史退出码，也未启动交互桌面采集。 [桌面送审日志](../../../samples/step4/s4_r2_env_probe/sync.log) · [审核桌面查询](../../../samples/step4/codex_r2_audit_1796811044640/desktop_readonly.log) · [Harness 源码](../../../samples/step4/av_sync_harness/Program.cs#L78)
   - 重跑旧 15 秒原片副本，仍为 0 次闪光、2 次嘀声，结果 `INSUFFICIENT_MARKERS`。另用明确标注为合成的同步对照样本复现脚本错误。两轨同移后，保留原始时间戳读取到两次闪光为 `2.250000/12.250000 s`，两次起音约为 `2.250021/12.250021 s`。当前脚本把归零后的视觉 PTS 与加了原始音轨起点的 PCM 时间相减，报成首尾各 `+228.7 ms`、`Within100ms=False`。一键入口仅把 `INSUFFICIENT_MARKERS` 视为失败，超差或严格解码失败仍可能显示完成。需统一 PTS 基准，按采集日志中的刺激窗口配对，令探针或解码失败、缺标和超差返回可区分的非零结果，并保留报告。 [合成对照与旧样本复核](../../../samples/step4/codex_r2_audit_1796811044640/avsync_checks.log) · [分析脚本](../../../samples/step4/analyze_samples.ps1#L47) · [一键入口](../../../samples/step4/run_s4_01_avsync.ps1#L32)
2. **`VR-CORE-001-S4-02` `OPEN` — 单播放端点阻塞已复现，复测脚本尚不能独立证明切换行为或防串音。**
   - 在现有 PowerShell 7 会话独立运行送审端点脚本的只读前置段，复现退出码 2，唯一活动播放端点的名称和 ID 均与送审日志一致（Realtek，ID 尾缀 `18e04d18-5a0f-4370-a30a-f3a95956ccaa`）。前置证据只覆盖活动播放端点数量。独立麦克风人声防串音无同期现场样本，本轮亦未录制麦克风。 [端点送审日志](../../../samples/step4/s4_r2_env_probe/endpoint_switch_probe.log) · [独立只读结果](../../../samples/step4/codex_r2_audit_1796811044640/endpoint_readonly.log)
   - 双端点脚本轮询系统默认端点，以进程启动后计时，并固定比较 `0–5 s` 和 `10–15 s` 的总电平。探针只启动一段重复交替频率的测试音，脚本未确认确实切换，也未证明测试音分别由两个端点输出。须留存录制起止、实际切换时刻及两个端点 ID，分别确认两端输出可区分的测试声，并对照同一 MP4 判定实际收录行为。 [端点脚本](../../../samples/step4/run_s4_02_endpoint_switch.ps1#L101) · [探针测试音](../../../src/VideoRecord.App/MainWindow.xaml.cs#L414)
   - 麦克风脚本可启动 DirectShow 参考和 VideoRecord 录制，但只报告整段电平，未核对两进程退出码、刺激时段的重叠和参考人声是否有效。两份 S4-02 脚本将 `volumedetect` 与 `astats` 串接，同一近静音原片测得的整体峰值及 RMS 随之偏移。须独立跑浮点 `astats`，保留有明确重叠时段的参考 WAV、原片和可对照的人声标记，校验进程和解码结果。 [麦克风脚本](../../../samples/step4/run_s4_02_mic_antibleed.ps1#L19) · [近静音与滤镜对照](../../../samples/step4/codex_r2_audit_1796811044640/near_silence.log)

### P2 证据表述

- **`VR-CORE-001-S4-03` `OPEN` — 三份文档的当前口径已对齐，实施正文仍有冲突。** 独立复量原片得到 `volumedetect` 均值 `-91.0 dB`、峰值 `-90.3 dB`，浮点 `astats` 整体峰值 `-94.264 dBFS`、RMS `-127.476 dBFS`，对应含非零样本的近静音。启用音频时，后端的 `AudioOptions.AudioSources` 只放入从 `LoopbackAudioSource.Default` 取得的实例。第 2 轮实施摘要、延期清单和送审状态采用了这些口径，但第 1 轮实施正文的默认配置、音频与设备、延期小节仍把旧字段、纯数字静音和 Windows 10 验收写成有效结论。给这些历史表项逐处加明确更正或被替代说明，限定 Windows 10 已完成的环境与输出、125% 缩放软硬编、系统测试音与近静音录轨、已验证的生命周期和文件子项，并保留待测条件。 [默认配置与音频表](../2026-12-09_VR-CORE-001_第4步第1轮验收与送审/IMPLEMENTATION.md#L22) · [延期小节](../2026-12-09_VR-CORE-001_第4步第1轮验收与送审/IMPLEMENTATION.md#L48) · [延期清单](../../DEFERRED.md) · [实际音源配置](../../../src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs#L77)

### 探针留证与执行边界

- 两份送审日志与源码的相应分支一致。日志正文保存桌面身份和端点预检结果，历史进程退出码只见于实施交接。已独立复现端点分支，桌面分支仅核对日志和代码。脚本及审核日志位于 Git 忽略的 `samples/` 下，可在此工作区复核，跨工作区复审需要随交接提供对应文件。
- 可见源码和日志中未发现切换桌面、提权或将合成素材冒充现场实录的证据。一键脚本均存在并通过 PowerShell 7 语法解析。本轮未使用策略绕过。实施文档中的 `-ExecutionPolicy Bypass` 是对历史 PowerShell 进程的策略参数，其本身不能证明跨越 Windows 桌面隔离。审核会话的 Windows PowerShell 5.1 拒绝了直接执行脚本的尝试，审核改用可正常运行的 PowerShell 7 完成只读核验。三份一键入口现有固定输出目录和递归清理逻辑，复测前需改用新输出目录保留既有原片。 [PowerShell 5.1 返回](../../../samples/step4/codex_r2_audit_1796811044640/ps51_analyzer_check.log) · [忽略规则](../../../.gitignore#L30)

### 源码与既有延期边界

- `HEAD` 仍等于基线 `7fc4a22c5f6cb8521611025ee98f05afa57b1675`。解决方案及 `src/`、`tests/` 下的 23 个手写工程文件仍未跟踪，Git 基线无法直接比较其跨轮内容。独立比对旧运行副本与既有测试 PDB 记录的 20 个源码/XAML 文件校验值全部一致。重新构建应用的 DLL、EXE、录制库 DLL 与第 1 轮记录的 SHA-256 相同，测试程序集与 PDB 重建前后相同。两次 x64 Release 构建均为 0 警告、0 错误，默认回归 `41/41`。工作树、暂存区、提交范围、基线到工作树的 `git diff --check` 均退出 0。23 个未跟踪工程文件与 6 个受审工具文件另做 no-index 空白检查，无诊断，最长手写工程文件 996 行。本轮未改业务源码。 [PDB 核对](../../../samples/step4/codex_r2_audit_1796811044640/pdb_sources.log) · [构建](../../../samples/step4/codex_r2_audit_1796811044640/build.log) · [回归](../../../samples/step4/codex_r2_audit_1796811044640/default.log) · [文件校验清单](../../../samples/step4/codex_r2_audit_1796811044640/source_manifest.json)
- `DEF-001` 须在真实无默认播放端点的主机验证提示可读且无输出，`T02` 仍为受控。 `DEF-002` 继续要求现场麦克风、双端点切换及 15 秒和 5 分钟的音画同步实测，关闭以实际证据和 ±100 ms 判定为准，现有脚本的执行记录只作为辅助。 `DEF-003` 仍要求 Windows 11 x64 实机构建与第 4 步验收。 `DEF-004` 仍保留 P2 `S3-07` 的可复现横幅优先级问题及关闭条件。四项验收边界继续有效。 [延期清单](../../DEFERRED.md) · [上阶段归档](../2026-12-09_VR-CORE-001_第3步WPF界面与关窗/INDEX.md)

### 第 3 轮执行者整改提示词

```text
读取项目规则和 CRDocs，按 REVIEW.md 第 2 轮结论处理 VR-CORE-001 第 4 步。先修 S4-01 的媒体时间基准、刺激配对及失败退出，用零起点、两轨共同非零起点、真实超差和缺标合成素材复测，并标明合成。修 S4-02 的麦克风参考录音与 MP4 时间对照、独立浮点电平分析和失败校验，以及同一录制中两个端点各自的可区分测试声、实际切换时刻和收录行为验证。移除验收路径的桌面不匹配放行入口，使用新输出目录保留原始证据。修正 IMPLEMENTATION.md 第 1 轮正文的旧口径，保留历史和 DEF-001 至 DEF-004 的关闭条件。
在具备合规交互桌面、现场人声和两个活动播放端点时，提交 15 秒及 5 分钟原片、按同一媒体时间线给出的首尾偏差、漂移及 ±100 ms 判定、参考 WAV、切换时间线、探针与分析日志。条件不足时，保留具体阻塞与未验证项，明确工具验证和现场验收的范围。将实际结果写入 IMPLEMENTATION.md，更新 STATUS.md 为 READY_FOR_REVIEW，交第 3 轮独立复审。范围限于验收工具与文档。
```
