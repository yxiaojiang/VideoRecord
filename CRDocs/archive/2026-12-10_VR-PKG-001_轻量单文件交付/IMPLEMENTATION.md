# 实施与自测记录（IMPLEMENTATION）

## 第 1 轮　VR-PKG-001 轻量化单文件版本（2026-12-10）

- **审核等级**　`Review Tier: L1（轻量级）`。
- **分支与基线**　`lightweight-version`，送审改动基于 `bfd3b5a` 的工作树。`main` 与 `v1.0.0` 均指向 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`。实施顺序见 [轻量化开发计划](../../../docs/LightweightPlan.md)。
- **实测环境**　Windows 10 Pro 22H2 x64 `19045.6456`，主屏 1920×1080、120 DPI（125%），交互桌面 `WinSta0\Default`。目标框架 `net48`，本机运行时为 .NET Framework 4.8.1（注册表 Release `533325`）。FFmpeg 与 FFprobe 使用仓库本机工具目录中的 9.1 版本。

### 第 1 步　可行性

锁定 SDK `10.0.404`，`GetReferenceAssemblyPaths` 解析到参考包 `Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3`。探针为 AMD64 PE32+，生成 `ProbeWindow.baml`。仅复制探针 EXE 至独立空目录，WPF 报告 `ContentRendered`，主窗正常关闭、退出码 `0`。通过 `NoInlining` 路径求值 `typeof(ScreenRecorderLib.Recorder)` 时实测 `RequestingAssembly == null`，静态绑定落在独立缓存中的真实 `ScreenRecorderLib 7.0.1`。 [参考路径](../../../artifacts/vr-pkg-001-step1/20261210-105313-082/reference-paths.log) · [运行证据](../../../artifacts/vr-pkg-001-step1/20261210-105313-082/evidence-d0e9021a.log)

### 第 2 步　目录版迁移与回归

- `App` 和 `Tests` 使用 `net48`、`x64` 和 C# `12.0`，参考包为 `PrivateAssets="all"`。适配旧框架 API 与内部编译属性，测试的限时等待保留源任务结果、异常、取消与超时语义。
- 原生 `IFileOpenDialog` 以 WPF UI STA 与主窗 HWND 创建，保留后台初始路径探测。用实际主窗和真实 Shell 对话框核验取消、重开、中文子目录回传，并直接传入失效初始目录实测可回退和取消。产品主窗调用 `AreDpiAwarenessContextsEqual` 与 PMv2 比较返回 `True`，`GetDpiForWindow` 返回 `120`。同名 `File.Move` 返回 HRESULT `0x800700B7`（Win32 `183`），源与目标内容保持原样。 [COM 实测](../../../artifacts/vr-pkg-001-step2/com-probe/run-5ccd4725/stdout.log) · [PMv2](../../../artifacts/vr-pkg-001-step2/pmv2.log) · [File.Move](../../../artifacts/vr-pkg-001-step2/file-move.log)
- 目录版 `--probe` 退出码 `0`，提交一条有声硬编原片并通过严格解码。全部实现完成后，重跑 Release x64，构建 `0` 警告 `0` 错误，默认 `41/41`、含实录 `42/42`。 [目录版探针](../../../artifacts/vr-pkg-001-step2/probe-763b492b/probe.log) · [最终构建](../../../artifacts/vr-pkg-001-step4/final-directory-build.log) · [默认回归](../../../artifacts/vr-pkg-001-step4/final-default.log) · [含实录回归](../../../artifacts/vr-pkg-001-step4/final-real.log)

### 第 3 步　单文件发布与缓存

运行目录版构建与单 EXE 发布的命令如下。

```powershell
dotnet build VideoRecord.sln -c Release -p:Platform=x64
dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release -p:Platform=x64 -p:LightweightPackage=true -t:PublishLightweight
```

- MSBuild 从已解析的唯一 x64 引用生成由 64 个十六进制字符构成的 SHA-256 常量，内嵌原始 DLL 和 NuGet 包内 MIT `LICENSE`。中间目录按平台、配置和发布模式隔离。原样内嵌为 **1,291,264 字节**，GZip 为 **566,272 字节**。采用原样内嵌以省去压缩生成和运行时解压路径。 [体积对比](../../../artifacts/vr-pkg-001-step3/size-comparison.log)
- [发布目录中的唯一 EXE](../../../artifacts/vr-pkg-001-review-r1/direct-6d2ba0a3/launch/VideoRecord.App.exe) 为 **1,291,264 字节**，严格小于 `10,000,000` 字节，SHA-256 为 `EB291F4DEBA006AD8E99EC017554D18BEED3A3306AAEAB0ACC2127A1FBCAEF0D`。 [发布日志](../../../artifacts/vr-pkg-001-step3/publish.log)
- `VR-PKG-001-R3-01` 已实施。自定义 STA 入口注册解析回调后才进入生成的 WPF 启动链路，回调仅匹配库简名并允许空请求方。校验读流和临时写流均关闭后调用 `MoveFileExW(MOVEFILE_REPLACE_EXISTING)`。只有调用返回成功且替换目标的完整 SHA-256 二次核验通过后，才加载该 DLL。
- 从空目录分别核验冷启动、热启动和坏缓存修复，正常退出均为 `0`。热启动保留测试时间戳。同长度翻转一字节后出现不同摘要，随后恢复为包内 SHA-256 `6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`。进程加载路径与缓存路径一致，无临时项残留。实际按钮打开 MIT 弹窗，1091 字符逐字与 NuGet `LICENSE` 一致。 [运行和资源证据](../../../artifacts/vr-pkg-001-step3/verification.log)

### 第 4 步　从全新空目录实录

每个场景先确认启动目录为空，仅复制与发布摘要一致的 `VideoRecord.App.exe`。刺激画面、分析工具和日志位于独立路径。两段校准样本由产品的普通主窗启录，测试工具仅驱动按钮、关闭及独立音画刺激。软编使用同一发布 EXE 的 `--probe --hw false`。

| 样本 | 录制与收尾 | 严格解码 | 帧率与画面 | 音画同步 |
| --- | --- | --- | --- | --- |
| [15 秒硬编](../../../artifacts/vr-pkg-001-step4/sync-15s-2ed32824/evidence/Record_20261210_154752.mp4) | 按钮停录，确认提交并解除文件独占，退出 `0` | 退出 `0`，stderr `0` 字节 | H.264/AAC，1920×1080，452 帧，30.000 FPS，区间占比 100%，最大 33.334 ms，四边无裁剪 | 首 `+57.6 ms`，尾 `+34.2 ms`，漂移 `−23.3 ms` |
| [5 分钟硬编](../../../artifacts/vr-pkg-001-step4/sync-300s-277966ca/evidence/Record_20261210_154851.mp4) | 录制中关窗，等待同会话停录与提交，退出 `0` | 退出 `0`，stderr `0` 字节 | H.264/AAC，1920×1080，9004 帧，30.000 FPS，区间占比 100%，最大 33.334 ms，四边无裁剪 | 首 `+50.8 ms`，尾 `+60.8 ms`，漂移 `+10.0 ms` |
| [12 秒软编](../../../artifacts/vr-pkg-001-step4/software-c2f628db/evidence/Record_20261210_155458.mp4) | `--probe --hw false`，正常停止并退出 `0` | 退出 `0`，stderr `0` 字节 | H.264/AAC，1920×1080，360 帧，30.000 FPS，区间占比 100%，最大 33.334 ms，四边无裁剪 | 同步门槛使用上面两条校准样本 |

- 三个样本均直接核验 `x=0/1919`、`y=0/1079` 最外侧定位色与 120 DPI。五次硬编 `VideoEncode` 有效采样为 14%–19%，软编四次同进程计数为 0%。原片实际改名并删除后从事先保全的同文件硬链接恢复，SHA-256 保持一致，各运行均无残留产品进程。 [15 秒核验](../../../artifacts/vr-pkg-001-step4/sync-15s-2ed32824/evidence/recording-verification.log) · [5 分钟核验](../../../artifacts/vr-pkg-001-step4/sync-300s-277966ca/evidence/recording-verification.log) · [软编核验](../../../artifacts/vr-pkg-001-step4/software-c2f628db/evidence/recording-verification.log) · [硬编引擎](../../../artifacts/vr-pkg-001-step4/sync-300s-277966ca/evidence/gpu-engine.log) · [软编引擎](../../../artifacts/vr-pkg-001-step4/software-c2f628db/evidence/gpu-engine.log)
- 同一 MP4 时间线上独立配对亮度闪光与 1000 Hz 系统音，均满足首尾 `±100 ms`。静音窗口 RMS `−127.57 dBFS`，校准音清晰可辨。长样本中另行捕获活动 Realtek 麦克风参考，RMS `−23.52 dBFS`。覆盖整个同期窗口的产品回环录轨 RMS `−127.58 dBFS`，此条件下未检出麦克风串音。 [15 秒同步](../../../artifacts/vr-pkg-001-step4/sync-15s-2ed32824/evidence/sync-analysis.log) · [5 分钟同步](../../../artifacts/vr-pkg-001-step4/sync-300s-277966ca/evidence/sync-analysis.log) · [麦克风对照](../../../artifacts/vr-pkg-001-step4/sync-300s-277966ca/evidence/mic-verification.log)
- Git 门禁核对工作树与暂存区的空白检查、`v1.0.0` 基线范围、分支和引用。`MainViewModel.cs` 为 1006 行，触发项目 1000 行预警，工程内手写源文件均未触及 1500 行硬上限。 [Git 门禁](../../../artifacts/vr-pkg-001-step4/git-gate.log)

### 实测边界

上述证据存于 Git 忽略的 `artifacts/` 和 `publish/`，独立审核需在保留这些文件的工作区进行。原始 Framework 4.8、无 .NET 10 桌面运行时的纯净电脑、Windows 10 1903、Windows 11 x64、缺 VC++ 或 Media Feature Pack 负例以及 `%TEMP%` 回退仍未实机验证。既有 [延期项](../../DEFERRED.md) 保留。当前状态待独立审核。
