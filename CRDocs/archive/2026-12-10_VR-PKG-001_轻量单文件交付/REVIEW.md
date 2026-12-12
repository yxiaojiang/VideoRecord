# 独立审核记录（REVIEW）

## 第 1 轮独立审核 — VR-PKG-001（2026-12-10）

- **结论**　`APPROVED`，`Review Tier: L1（轻量级）`。本轮 P0、P1、P2 均为 0。
- **范围**　`lightweight-version` 工作树，基于 `bfd3b5a65f6a0f34dec066c9ff53299c605bad3c`。`main` 与 `v1.0.0` 均为 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`。审核覆盖目录版迁移、单 EXE 构建与交付、缓存加载、许可及独立目录原片。 [实施记录](IMPLEMENTATION.md) · [轻量化计划](../../../docs/LightweightPlan.md)

### VR-PKG-001-R3-01 — RESOLVED

- 源码中，首次 `HasExpectedHash` 返回前释放校验读流，临时资源流与写流均离开 `using` 后才进入 `MoveFileExW(MOVEFILE_REPLACE_EXISTING)`。替换返回失败立即抛出，`finally` 清理本次临时文件。替换返回成功后重新打开目标并对完整文件计算 SHA-256。校验成功后 `PrepareRecorderFile` 才返回目标路径，外层随后调用 `Assembly.LoadFrom`。入口先注册解析事件再调用禁止内联的 WPF 启动方法，解析器按库简名匹配，允许空请求方。送审 PE 与干净源码重建的入口、解析、准备和校验方法 IL 字节一致。 [缓存准备](../../../src/VideoRecord.App/Program.cs#L89) · [替换及二次核验](../../../src/VideoRecord.App/Program.cs#L100) · [加载调用点](../../../src/VideoRecord.App/Program.cs#L83) · [二进制复核](../../../artifacts/vr-pkg-001-review-r1/binary.log)
- 使用 Framework 4.8.1 运行送审 PE 的实际私有缓存函数，在隔离缓存根复测冷启动、热复用和翻转一字节后的同长度坏缓存。以不共享删除的读句柄占用坏文件时，替换返回 Win32 `5`，函数抛出，原目标摘要保持，未留下临时文件。释放占用后，目标恢复至包内完整 SHA-256 `6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`。二次校验失败分支采用源码与重建 IL 核对。 [隔离缓存实测](../../../artifacts/vr-pkg-001-review-r1/cache.log)

### 构建、回归与交付

- 在只复制源码和工程文件的快照中，用 SDK `10.0.404` 重新运行解决方案 Release x64 构建，`0` 警告、`0` 错误。默认 `41/41`、含实录 `42/42`。检查 API 迁移与原生目录选择调用路径，核对已有真实 Shell 交互记录、同名移动 Win32 `183` 和产品主窗 PMv2 断言。 [独立构建](../../../artifacts/vr-pkg-001-review-r1/clean-build.log) · [默认回归](../../../artifacts/vr-pkg-001-review-r1/default.log) · [含实录回归](../../../artifacts/vr-pkg-001-review-r1/real.log) · [目录选择](../../../artifacts/vr-pkg-001-step2/com-probe/run-5ccd4725/stdout.log) · [PMv2](../../../artifacts/vr-pkg-001-step2/pmv2.log)
- 重新枚举发布目录，只有 AMD64 `net48` 的 `VideoRecord.App.exe`，`1,291,264` 字节，严格低于 `10,000,000`。送审 SHA-256 为 `EB291F4DEBA006AD8E99EC017554D18BEED3A3306AAEAB0ACC2127A1FBCAEF0D`，与三份原片的启动副本及本轮直接实录副本一致。独立快照发布同样仅生成一个等长 EXE，整文件摘要不同，已单独保留。直接读取送审件的 DLL 和 MIT 许可原文资源，摘要分别与 NuGet 包一致。 [交付与原片摘要](../../../artifacts/vr-pkg-001-review-r1/media.log) · [独立发布](../../../artifacts/vr-pkg-001-review-r1/clean-publish.log) · [资源摘要](../../../artifacts/vr-pkg-001-review-r1/cache.log)

### 实录复核

- 从新目录仅复制送审 EXE，独立执行软编 `--probe`，退出 `0`，新原片严格解码退出 `0`、stderr `0` 字节。将同名普通文件作为输出目录时，探针退出 `1`。运行目录仍只有 EXE。 [独立实录与负例](../../../artifacts/vr-pkg-001-review-r1/direct.log)
- 对送审的三条空目录原片独立重跑严格解码和帧时间戳统计。三条退出码均为 `0`、stderr 为空，均为 1920×1080 H.264/AAC、`30.0000 FPS`，`100%` 帧间隔落在要求范围，最大 `33.334 ms`。对最外侧四边采样均命中定位色。产品日志和 GPU 计数对应硬编、软编、按钮停录和录制中关窗。 [独立媒体复核](../../../artifacts/vr-pkg-001-review-r1/media.log)
- 以降采样亮度和 `−40 dBFS` 音频阈值在校准窗口内独立配对。15 秒样本首尾 `+57.58 / +32.39 ms`、漂移 `−25.19 ms`，5 分钟样本首尾 `+50.79 / +60.79 ms`、漂移 `+10.00 ms`，全部满足 `±100 ms`。麦克风同期参考 RMS `−23.52 dBFS`，长样本回环轨同期 RMS `−127.58 dBFS`，软编原片静音窗口 RMS `−127.57 dBFS`。 [独立媒体复核](../../../artifacts/vr-pkg-001-review-r1/media.log)

### 非阻断备注与验证边界

- `MainViewModel.cs` 为 1006 行，触发 1000 行维护预警，手写源文件均低于 1500 行硬上限。工作树、暂存区和基线范围空白检查均通过。 [审核 Git 门禁](../../../artifacts/vr-pkg-001-review-r1/git-gate.log)
- 本轮在 Windows 10 Pro 22H2 x64 `19045.6456`、Framework 4.8.1 环境复核。两条长短校准原片来自送审采集，本轮独立完成解码、同步和音频重测。原始 Framework 4.8、无 .NET 10 纯净机、Windows 10 1903、Windows 11、缺少 VC++ 或媒体组件和产品 `%TEMP%` 回退仍为未实机验证边界。既有延期项继续见 [DEFERRED.md](../../DEFERRED.md)。
