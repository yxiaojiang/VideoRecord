# 实施与自测记录（IMPLEMENTATION）

> 本文件仅保留当前任务最近 3 轮执行记录、验证证据和未验证边界。超过 3 轮前须先归档最旧轮次至 [`archive/INDEX.md`](archive/INDEX.md)。

## 第 3 轮（VR-CORE-001 第 1 步整改：关闭 S1-02 关窗竞态与 S1-04 配置注释）— 2026-12-09

### 1. 本轮问题整改对照

| 问题 ID | 级别 | 整改内容与闭环证据 |
| --- | --- | --- |
| `VR-CORE-001-S1-02` | P1 | 在 `MainWindow.xaml.cs` 中抽出唯一手动收尾入口 `StopAndCleanupManualAsync()`：进入时在 UI 线程同步认领并立即清空 `_recorder` / `_manualTerminalTcs` / `_manualStopClock` 所有权，同时保存 `_manualStopTask`。新增 `MainWindow_Closing` 事件拦截：若正在停录/释放（或录制中）收到关窗请求，设 `e.Cancel = true` 并置 `_closePendingAfterStop = true`，待唯一收尾任务完成终态等待与单次后台 `Dispose()` 后再自动调用 `Close()`；`MainWindow_Closed` 不再可能访问已移交的手动 `Recorder`。 |
| `VR-CORE-001-S1-04` | P2 | 更新 `src/VideoRecord.App/Models/RecordingConfig.cs` 注释：`IsFragmentedMp4Enabled` 明确区分 `r2_05` 异常退出样本的视频恢复范围（7.700 s，最后 PTS 7.666667 s）与 AAC 尾部边界（完整至 7.530667 s、该帧结束约 7.552 s、下一包在 7.552000 s 处截断损坏）；`BitrateMode` 改为引用第 2 轮同画面对照数据（`r2_02` 整轨 3.045 Mbps、静止段 2.202 Mbps、运动段 3.467 Mbps，高于 `Quality=70` 的 1.156 Mbps，体积较 `CBR 8M` 小约 32%）。 |

### 2. “点击停止后立刻关窗”实测证据

- **日志路径**：`samples/step1-r2/r3_manual_stop_then_close.log`（及原生日志 `.srl.log`）
- **录像路径**：`samples/step1-r2/manual-close/ManualRecord_20261209_092813.mp4`
- **关键事件时序（节选自日志，进程退出码 `0`）**：
  1. `[09:28:20.318]` `[手动] 调用 Stop()，等待终态回调...`
  2. `[09:28:20.333]` `[手动][关窗] 检测到正在停录/释放，已拦截关窗并等待当前收尾任务完成...`
  3. `[09:28:20.346]` `[手动][事件] OnStatusChanged: Finishing`
  4. `[09:28:20.388]` `[手动][事件] OnStatusChanged: Idle`
  5. `[09:28:20.390]` `[手动][事件] OnRecordingComplete: ... Stop到终态=65 ms`
  6. `[09:28:20.392]` `[手动] 收到终态: Success=True, ... Stop到终态耗时=65 ms`
  7. `[09:28:20.440]` `[手动] Dispose() 完成（本次会话累计释放次数=1），耗时: 45 ms`
  8. `[09:28:20.446]` `[手动][关窗] 收尾已完成，执行挂起的窗口关闭。`
- **录像 `ffprobe` / `ffmpeg` 解码核验**：
  - 容器与流：`6.528 s`、`2,730,989 bytes`、总码率 `3.347 Mbps`、视频 `H.264 Main 1920x1080`（`3.280 Mbps`）、音频 `AAC`（`64.7 kbps`）
  - PTS：`195` 帧、`missing=0`、`30.00 FPS`、`100.0%` 位于 `28.3–38.3 ms`、最大间隔 `33.334 ms`
  - 完整解码与定位：`ffmpeg -v error -i <mp4> -f null NUL` 零错误；`-ss 4.0` 抽帧定位解码通过。

### 3. 构建、副本哈希、空白检查与精确行数

- **两项 x64 构建**：
  - `dotnet build VideoRecord.sln -c Release -p:Platform=x64` → 0 警告 0 错误
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore` → 0 警告 0 错误
- **当前构建与工程内 `VideoRecord_RunCopy/` 同步哈希（SHA-256）**：
  - `VideoRecord.App.dll`（构建输出与 `VideoRecord_RunCopy` 一致）：`00CC6B62DE272EC5318CD2F6914B4B6B169D9A332EE39111B7ACB001FE16AAAD`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **逐文件空白与精确行数（门禁 1000/1500，`git diff --no-index --check` 全部通过）**：
  - `VideoRecord.sln`：27 行
  - `src/VideoRecord.App/VideoRecord.App.csproj`：20 行
  - `src/VideoRecord.App/Models/RecordingConfig.cs`：78 行
  - `src/VideoRecord.App/App.xaml`：7 行
  - `src/VideoRecord.App/App.xaml.cs`：100 行
  - `src/VideoRecord.App/AssemblyInfo.cs`：7 行
  - `src/VideoRecord.App/MainWindow.xaml`：90 行
  - `src/VideoRecord.App/MainWindow.xaml.cs`：829 行

---

## 第 2 轮（VR-CORE-001 第 1 步整改：关闭 R1 全部 6 项问题）— 2026-12-09

### 1. 本轮问题逐项整改对照

| 问题 ID | 级别 | 整改内容与闭环证据 |
| --- | --- | --- |
| `VR-CORE-001-S1-01` | P1 | 升级 `MainWindow.xaml` / `MainWindow.xaml.cs` 前台高对比度大面积动画画布（5 个高对比度色块 + 整屏扫动光带 + 阶段大字与毫秒时钟），在探针模式下最大化置顶显示。使用当前 Release x64 构建在同一前台画面（5 秒静止 + 10 秒连续运动）复录 `Quality=70`、`UnconstrainedVBR 8M`、`CBR 8M`、普通 MP4 与 `VideoRecord_RunCopy`（`samples/step1-r2/`）。320×180 灰度 5fps 抽帧像素差验证：前 5 秒静止段均 `0.00%–0.01%`，后 10 秒运动段均 `16.80%–16.97%`（峰值 `19.22%–20.24%`）；5 组 PTS 均 100% 落在 `28.3–38.3 ms`（30.00 FPS，最大 `33.334 ms`）。 |
| `VR-CORE-001-S1-02` | P1 | 重构 `MainWindow.xaml.cs` 手动启停流程：点击“停止录制”先在后台调用 `Stop()`，通过 `TaskCompletionSource` 等待 `OnRecordingComplete` / `OnRecordingFailed` 终态回调（设 30 秒超时保护），记录并保留实际状态结果后，再后台调用 `Dispose()`。实测交互点击启停（日志 `samples/step1-r2/r2_08_manual_interactive.log`、样本 `samples/step1-r2/manual/ManualRecord_20261208_222406.mp4`）：严格按 `Stop()` → `Finishing` → `Idle` → `OnRecordingComplete (67 ms)` → `Dispose() (42 ms)` 次序执行，界面保留 `状态：录制完成（ManualRecord_20261208_222406.mp4）`，产物 6.42 s、1920×1080 30.00 FPS 完整可解码。 |
| `VR-CORE-001-S1-03` | P2 | `App.xaml.cs` 中裸 `--probe` 全部缺省参数改为直接沿用 `RecordingConfig.CreateDefault()`（WGC + 分段 MP4 + CFR 30 + HW + UnconstrainedVBR 8 Mbps）。将当前构建输出完整同步到工程内 `VideoRecord_RunCopy/`，`VideoRecord.App.dll` SHA-256 均为 `61CA07CD75E0E738E51B45EBD1755AA8EB65BCF09D40AC1AE8A11436A24DB802`；从 `VideoRecord_RunCopy\VideoRecord.App.exe` 不传覆盖参数执行 `--probe`（`r2_07_runcopy_default.mp4`），有效配置、前台运动帧差、PTS 与音视频全部通过。 |
| `VR-CORE-001-S1-04` | P2 | 修正 `MainWindow.xaml.cs` 强杀日志措辞为 `Environment.Exit(99)`；修正 `RecordingConfig.cs` 注释中 `DesktopDuplication` 因果表述，仅陈述本机观测到 `0x80070005 (E_ACCESSDENIED)` 导致黑屏且切 WGC 后正常（不将虚拟显示驱动断言为唯一根因）；对 `r2_05_frag_kill_recovery.mp4` 分别注明视频可解码范围（7.70 s，最后 PTS `7.666667 s`）与 AAC 音频可解码范围（至 `7.530667 s` 完整，在 `7.552000 s / dts=362496` 处出现 `Packet corrupt` 与 `partial file` 截断提示）。 |
| `VR-CORE-001-S1-05` | P2 | 将 `src/VideoRecord.App/AssemblyInfo.cs` 英文模板注释改为规范中文注释；清理 `src/VideoRecord.App/App.xaml` 尾随空白；对全部 8 个源文件逐一执行 `git diff --no-index --check -- NUL <文件>` 均通过。 |
| `VR-CORE-001-S1-06` | P2 | 将 `VideoRecord.App.csproj` 条件调整为 `<Platform Condition="'$(Platform)' == '' or '$(Platform)' == 'AnyCPU'">x64</Platform>`。实测 `dotnet msbuild src/VideoRecord.App/VideoRecord.App.csproj -getProperty:Platform` 返回 `x64`，直接执行 `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore` 0 警告 0 错误通过。 |

### 2. 工具位置、构建产物哈希与代码行数门禁

- **独立检测工具（已迁入工程内并由 `.git/info/exclude` 忽略）**：`VideoRecord_Tools\ffmpeg-9.1-essentials_build\bin\ffprobe.exe` 与同目录 `ffmpeg.exe`（`9.1-essentials_build-www.gyan.dev`）
- **工程内复制运行目录（由 `.git/info/exclude` 忽略）**：`VideoRecord_RunCopy\`
- **当前 Release x64 构建与副本 SHA-256**：
  - `src\VideoRecord.App\bin\x64\Release\net10.0-windows\win-x64\VideoRecord.App.dll`：`61CA07CD75E0E738E51B45EBD1755AA8EB65BCF09D40AC1AE8A11436A24DB802`
  - `VideoRecord_RunCopy\VideoRecord.App.dll`：`61CA07CD75E0E738E51B45EBD1755AA8EB65BCF09D40AC1AE8A11436A24DB802`
  - `ScreenRecorderLib.dll`：`6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`
- **当前手写源码行数（门禁 1000/1500，全部逐文件 `git diff --no-index --check` 通过）**：
  - `VideoRecord.sln`：27 行
  - `src/VideoRecord.App/VideoRecord.App.csproj`：20 行
  - `src/VideoRecord.App/Models/RecordingConfig.cs`：58 行
  - `src/VideoRecord.App/App.xaml`：7 行
  - `src/VideoRecord.App/App.xaml.cs`：100 行
  - `src/VideoRecord.App/AssemblyInfo.cs`：6 行
  - `src/VideoRecord.App/MainWindow.xaml`：90 行
  - `src/VideoRecord.App/MainWindow.xaml.cs`：763 行

### 3. R2 受控前景实录与交互停录复测数据（`samples/step1-r2/`，已由 `.gitignore` 忽略）

所有样本均为 `H.264 Main 1920x1080` + `AAC`、`blackdetect = none`、`PTS 帧率 = 30.00 FPS`、`missing = 0`、`100.0%` 帧间隔位于 `28.3–38.3 ms`（最大 `33.334 ms`）。探针组系统测试音 `volumedetect` 均为 `mean_volume ≈ -31.2 dB`、`max_volume ≈ -10.1 ~ -10.2 dB`。

| 样本文件（`samples/step1-r2/`） | 测试变量 | 时长 / 大小（字节） | 视频整轨 / 0-5s静止 / 5s-末运动码率（Mbps） | 画面像素差（0-4.5s静止 / 5.4s+运动均值与峰值） | Stop→终态 / Dispose |
| --- | --- | --- | --- | --- | --- |
| `r2_01_frag_cfr_hw_quality70.mp4` | 分段MP4, CFR, HW, **Quality=70**（前台受控） | 15.019 s / 2,074,139 | 1.016 / 0.736 / 1.160 | 0.00% (max 0.00%) / 16.83% (max 19.25%) | 147 ms / 271 ms |
| `r2_02_frag_cfr_hw_vbr8m.mp4` | 分段MP4, CFR, HW, **UnconstrainedVBR 8M**（候选默认，前台受控） | 15.000 s / 5,878,362 | 3.045 / 2.202 / 3.478 | 0.00% (max 0.00%) / 16.97% (max 20.24%) | 113 ms / 262 ms |
| `r2_03_frag_cfr_hw_cbr8m.mp4` | 分段MP4, CFR, HW, **CBR 8M**（前台受控） | 15.019 s / 8,639,711 | 4.518 / 3.651 / 4.967 | 0.00% (max 0.00%) / 16.91% (max 19.33%) | 129 ms / 266 ms |
| `r2_04_normal_cfr_hw_vbr8m.mp4` | **普通MP4**, CFR, HW, UnconstrainedVBR 8M（前台受控） | 15.019 s / 5,820,675 | 3.025 / 2.194 / 3.453 | 0.01% (max 0.09%) / 16.80% (max 19.38%) | 151 ms / 260 ms |
| `r2_07_runcopy_default.mp4` | **工程内 `VideoRecord_RunCopy` 裸 `--probe` 默认配置**（前台受控） | 15.019 s / 5,578,518 | 2.885 / 2.080 / 3.298 | 0.00% (max 0.01%) / 16.85% (max 19.22%) | 102 ms / 262 ms |
| `r2_05_frag_kill_recovery.mp4` | 分段MP4, 约8秒调用 `Environment.Exit(99)` 模拟异常退出 | 7.700 s / 3,823,684 | 3.884 / 3.656 / 4.361 | 视频恢复至 `7.666667 s`（231 帧）；AAC 完整至 `7.530667 s`，`7.552000 s (dts=362496)` 报告 `Packet corrupt` / `partial file` | 异常退出无 Stop |
| `r2_06_frag_cfr_sw_vbr8m.mp4` | 分段MP4, CFR, **软编(HW=false)**, UnconstrainedVBR 8M | 15.033 s / 4,010,695 | 2.049 / 1.760 / 2.194 | 软编独立可用性验证 | 521 ms / 255 ms |
| `manual/ManualRecord_20261208_222406.mp4` | **窗口交互点击开始/停止按钮**（产品默认配置，无测试音播放） | 6.421 s / 3,024,891 | 3.700 / 3.375 / 4.980 | 192 帧 30.00 FPS 完整可解码；音轨静音 `-91.0 dB`（当时未播放系统音） | **67 ms / 42 ms**（先终态后释放） |

- **同一前台画面下默认配置选型依据**：
  - `Quality=70`（`r2_01`）在 17% 像素连续运动下仅 `1.160 Mbps`，压缩偏重；
  - `CBR 8M`（`r2_03`）在静止段仍维持 `3.651 Mbps`、体积增加 47% 且文档说明软编可能不兼容；
  - **`UnconstrainedVBR 8M`（`r2_02`）** 静止段自动回落至 `2.202 Mbps`、运动段提升至 `3.478 Mbps`，兼顾清晰度、体积与软硬编兼容；搭配 **分段 MP4**（正常定位正常且强杀可恢复 7.70 s 视频 / 7.53 s 音频）与 **WGC**、**CFR 30 FPS** 作为第 1 步最终默认配置。

- **本轮 `VideoRecord_RunCopy` 复测命令**：
  ```powershell
  D:\TEmp\VideoRecord\VideoRecord_RunCopy\VideoRecord.App.exe --probe --output D:\TEmp\VideoRecord\samples\step1-r2\r2_07_runcopy_default.mp4 --log D:\TEmp\VideoRecord\samples\step1-r2\r2_07_runcopy_default.log --static-sec 5 --motion-sec 10 --tone true
  ```

- **本轮验证命令与结果**：
  - `dotnet build VideoRecord.sln -c Release -p:Platform=x64` → 0 警告 0 错误
  - `dotnet build src/VideoRecord.App/VideoRecord.App.csproj -c Release --no-restore` → 0 警告 0 错误（`Platform=x64`）
  - `git status --short`、`git diff --check`、`git diff --cached --check` 及逐文件 `git diff --no-index --check` → 全部通过

---

## 第 1 轮（VR-CORE-001 第 1 步：工具、基线、x64 WPF 工程与最小实录）— 2026-12-08

### 1. 基线与工具环境

- **Git 基线提交**：`7fc4a22c5f6cb8521611025ee98f05afa57b1675`（`建立 VideoRecord MVP 设计与开发基线`），当前分支 `main`
- **操作系统**：Microsoft Windows 10 专业版 22H2 x64（`10.0.19045`）
- **显卡与驱动**：NVIDIA Quadro RTX 3000（驱动 `32.0.15.8092`），另本机存在虚拟显示适配器 `GameViewer Virtual Display Adapter`（驱动 `15.6.5.199`）
- **主屏与缩放**：`\\.\DISPLAY1`，物理像素 `1920x1080` @ 59 Hz，逻辑区域 `1536x864`（系统 DPI 缩放 **125%**）
- **音频设备**：Realtek Audio / NVIDIA High Definition Audio；默认回环端点 `{0.0.0.00000000}.{18e04d18-5a0f-4370-a30a-f3a95956ccaa}`
- **.NET 与运行库**：SDK `10.0.404`，`Microsoft.WindowsDesktop.App 10.0.15`，VC++ x64 Runtime `v14.50.35719.00`
- **本机播放器**：Windows Media Player `12.0.19041.1`、电影和电视（`Microsoft.ZuneVideo 10.26091.10011.0`）
- **独立 `ffprobe` 工具（存放于项目目录外）**：
  - 绝对路径：`D:\TEmp\VideoRecord_Tools\ffmpeg-9.1-essentials_build\bin\ffprobe.exe`
  - 版本：`ffprobe version 9.1-essentials_build-www.gyan.dev`
  - 来源：`https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip`

### 2. 本轮新增/改动文件与行数门禁

| 文件 | 变更说明 | 行数（门禁 1000/1500） |
| --- | --- | --- |
| `VideoRecord.sln` | 仅保留 `Debug\|x64` 与 `Release\|x64` 并映射到项目 x64，移除 `Any CPU` 与 `x86` | 27 |
| `src/VideoRecord.App/VideoRecord.App.csproj` | `net10.0-windows`、`UseWPF=true`、`Platforms=x64`、`PlatformTarget=x64`、`RuntimeIdentifier=win-x64`、`SelfContained=false`，固定 `ScreenRecorderLib 7.0.1` | 20 |
| `src/VideoRecord.App/Models/RecordingConfig.cs` | 录制配置快照模型，写入第 1 步定稿默认配置 | 58 |
| `src/VideoRecord.App/App.xaml` / `App.xaml.cs` | 移除 `StartupUri`，统一在 `OnStartup` 解析可选 `--probe` 参数启动主窗口 | 8 / 94 |
| `src/VideoRecord.App/MainWindow.xaml` / `MainWindow.xaml.cs` | 第 1 步最小 WPF 实录窗口与 `--probe` 自动化实录探针 | 86 / 596 |

全部手写文件均远低于 1000 行预警线。

### 3. 关键发现：DesktopDuplication 黑屏根因与 WGC 切换

- 使用 ScreenRecorderLib 7.0.1 默认 `RecorderApi.DesktopDuplication` 时，虽正常收到 `OnRecordingComplete` 且音轨/帧率正常，但 `ffmpeg blackdetect` 检出**全程黑屏**（诊断样本保留在 `samples/step1/diag_DesktopDuplication.mp4` 及 `samples/step1/diag_DesktopDuplication.log.srl.log`）。
- 开启 `LogOptions` 底层调试日志后，确认根因为 `InitializeDesktopDuplication` 返回 `hr = 0x80070005 (E_ACCESSDENIED)`（本机存在虚拟显示驱动 `GameViewer Virtual Display Adapter`），导致采集线程反复重试并输出黑帧。
- 切换为 `DisplayRecordingSource.RecorderApi = RecorderApi.WindowsGraphicsCapture`（WGC）后立即恢复正常，7 组 WGC 实录样本均为零黑屏、真实 `1920x1080` 主屏画面。

### 4. WGC 实录对照结果（样本保留在工程目录 `samples/step1/WGC/`，已被 `.gitignore` 忽略不入库）

检测命令：
```powershell
& $ffprobe -v error -show_streams -show_format -show_entries 'stream=index,codec_type,codec_name,width,height,avg_frame_rate,r_frame_rate,bit_rate:format=duration,size,bit_rate' -of json $samplePath
& $ffprobe -v error -select_streams v:0 -show_frames -show_entries 'frame=pts_time' -of json $samplePath
& $ffmpeg -v info -i $samplePath -af volumedetect -vn -f null NUL
& $ffmpeg -v info -i $samplePath -vf "blackdetect=d=0.5:pix_th=0.1" -an -f null NUL
```

所有样本进程架构均为 `X64`、运行时 `.NET 10.0.15`、视频 `h264 (1920x1080)`、音频 `aac (~98-99 kbps)`、`blackdetect = none`，`volumedetect` 均检出系统回环播放的测试提示音（`mean_volume: -17.8 ~ -21.5 dB`, `max_volume: -0.6 ~ -4.7 dB`）。

| 样本文件（`samples/step1/WGC/`） | 测试变量 | 时长 | 文件大小 | 总码率 / 视频码率 | 有效帧数 / PTS 帧率 / 28.3-38.3ms 占比 / 最大间隔 | Stop→终态 / Dispose |
| --- | --- | --- | --- | --- | --- | --- |
| `wgc_01_normal_cfr_hw_quality70.mp4` | 普通MP4, CFR, HW, Quality=70 | 15.00 s | 2.18 MB | 1.22 / 1.12 Mbps | 450 帧 / 30.00 FPS / 100.0% / 33.33 ms | 215 ms / 261 ms |
| `wgc_02_normal_cfr_hw_vbr8m.mp4` | 普通MP4, CFR, HW, UnconstrainedVBR 8M | 15.02 s | 6.54 MB | 3.65 / 3.55 Mbps | 450 帧 / 30.00 FPS / 100.0% / 33.33 ms | 149 ms / 260 ms |
| `wgc_03_normal_cfr_hw_cbr8m.mp4` | 普通MP4, CFR, HW, CBR 8M | 15.00 s | 10.62 MB | 5.94 / 5.84 Mbps | 450 帧 / 30.00 FPS / 100.0% / 33.33 ms | 96 ms / 251 ms |
| `wgc_04_frag_cfr_hw_vbr8m.mp4` | 分段MP4, CFR, HW, UnconstrainedVBR 8M | 15.04 s | 6.96 MB | 3.88 / 3.77 Mbps | 451 帧 / 30.00 FPS / 100.0% / 33.33 ms | 117 ms / 263 ms |
| `wgc_05_frag_kill_recovery.mp4` | 分段MP4, 约8秒时强杀进程 (`Exit(99)`) | 7.70 s | 3.43 MB | 3.74 / 3.63 Mbps | 231 帧 / 30.00 FPS / 100.0% / 33.33 ms | 强杀无 Stop |
| `wgc_06_normal_cfr_sw_vbr8m.mp4` | 普通MP4, CFR, **软编(HW=false)**, VBR 8M | 15.03 s | 9.39 MB | 5.24 / 5.15 Mbps | 450 帧 / 30.00 FPS / 100.0% / 33.33 ms | 636 ms / 244 ms |
| `wgc_07_copied_dir_minimal.mp4` | **复制到 `D:\TEmp\VideoRecord_RunCopy` 启动** | 6.02 s | 5.59 MB | 7.80 / 7.72 Mbps | 180 帧 / 30.00 FPS / 100.0% / 33.33 ms | 72 ms / 262 ms |

- **播放器人工核验**：用户已在本机确认普通 MP4（`wgc_02`）、分段 MP4（`wgc_04`）和分段强杀恢复（`wgc_05`）播放与拖动定位均正常。

### 5. 定稿默认配置与验证命令

- **第 1 步定稿默认配置**（已写入 `RecordingConfig.cs`）：
  - 采集 API：`RecorderApi.WindowsGraphicsCapture`
  - 容器：分段 MP4（`IsFragmentedMp4Enabled = true`）
  - 帧率：固定帧率 CFR（`IsFixedFramerate = true`, `Framerate = 30`）
  - 视频编码：`H264VideoEncoder`、`H264Profile.Main`、`IsHardwareEncodingEnabled = true`、`H264BitrateControlMode.UnconstrainedVBR`、`Bitrate = 8_000_000`
  - 音频：`IsAudioEnabled = true`、仅 `LoopbackAudioSource.Default`（AAC）
- **构建与格式检查**：
  - `dotnet build VideoRecord.sln -c Release -p:Platform=x64` → 0 警告 0 错误
  - `git status --short` → `samples/` 已被 `.gitignore` 忽略，无样本入库风险
  - `git diff --check` 与 `git diff --cached --check` → 通过

### 6. 未验证边界

- 无系统播放端点场景（本机存在有效播放端点，未禁用设备实测，留待第 2/4 步）。
- 独立麦克风发声排除测试、静音端点录制、录制中切换默认设备行为、15 秒/5 分钟音画同步偏差测试（留待第 4 步）。
- Windows 11 x64 实机验证（留待对应环境实机验收）。
