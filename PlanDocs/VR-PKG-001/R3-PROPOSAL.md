# 方案提案：VideoRecord 轻量化单文件版本（目标 < 10 MB）

- **Topic ID**：`VR-PKG-001`
- **Round**：`第 3 轮`
- **Review Tier**：`L1（轻量级）`（用户于 2026-12-10 明确指定：以正常使用下稳定跑通、体积达标为优先，不过度设计极端安全防御与苛刻负例矩阵）
- **Author**：`Antigravity（提案方）`
- **Date**：`2026-12-10`
- **工作分支与基线**：`main` 分支已打附注标签 `v1.0.0`（指向 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`，保留 .NET 10 MVP 基线），当前在分支 `lightweight-version` 推进本方案。
- **历史存档**：[R1-PROPOSAL.md](VR-PKG-001/R1-PROPOSAL.md) · [R1-REVIEW.md](VR-PKG-001/R1-REVIEW.md) · [R2-PROPOSAL.md](VR-PKG-001/R2-PROPOSAL.md) · [R2-REVIEW.md](VR-PKG-001/R2-REVIEW.md)

---

## 要决定的问题

1. **目标框架切换**：按 `L1 轻量级` 标准，将 `lightweight-version` 分支从 `net10.0-windows` 迁移至 `net48`（.NET Framework 4.8 WPF，x64），利用 Windows 10/11 系统已有运行时消除 ~60 MB 自包含运行时开销，将单文件 EXE 严格压缩至 **< 10,000,000 字节**（预期约 0.6 ~ 1.5 MB），并保持既有录屏功能无回归。
2. **极简单文件内嵌与正常加载**：以最小、无过度防御的实现将 `ScreenRecorderLib.dll` 编入单一 `VideoRecord.App.exe`，启动时通过 `AssemblyResolve` 落盘到本机缓存目录并加载，保证空目录冷启动、二次热启动及损坏缓存覆盖修复均正常可用。
3. **`.NET 10 → net48` 兼容适配与交互/DPI 保持**：按已核实的编译器清单完成 App 与 Tests 迁移，以 Windows 原生 COM `IFileOpenDialog` 替代 `OpenFolderDialog`，嵌入 `PerMonitorV2` 清单保证 125% 缩放下界面与录制分辨率正常。
4. **务实的四步顺序与 L1 验收口径**：确认「可行性验证 → 目录版迁移回归 → 单 EXE 打包验证 → 空目录实录验收与送审」的清晰闭环。

---

## 建议决定

### 1. 目标框架、构建锁定与支持口径

- **目标框架与依赖**：
  - 将 `src/VideoRecord.App/VideoRecord.App.csproj` 与 `tests/VideoRecord.Tests/VideoRecord.Tests.csproj` 切至 `<TargetFramework>net48</TargetFramework>`，保持 `UseWPF=true`、`Platforms=x64`、`PlatformTarget=x64`（解决方案仅保留 `Debug|x64` 与 `Release|x64`）。
  - 固定 `<PackageReference Include="ScreenRecorderLib" Version="7.0.1" />`（已核实其 `build/x64/ScreenRecorderLib.dll` 本身即基于 `.NETFramework,Version=v4.8` 编译，绑定标识 `ScreenRecorderLib, Version=1.0.9745.611, Culture=neutral, PublicKeyToken=null`）。
  - 引入 `<PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net48" Version="1.0.3" PrivateAssets="all" />`（纯编译期参考程序集，不进入运行产物），锁定 `.NET SDK 10.0.404` 构建。
- **语言版本锁定**：
  - 显式设置 `<LangVersion>12.0</LangVersion>`（超出 Framework 默认 7.3 的编译期覆盖），仅用于保留现有纯编译期降级特性（`Nullable`、`init`、`record`、`required`、file-scoped namespace），配合 4 个最小内部编译期属性（`IsExternalInit`、`RequiredMemberAttribute`、`CompilerFeatureRequiredAttribute`、`SetsRequiredMembersAttribute`）。
- **支持与先决条件说明**：
  - **技术接口下限**：Windows 10 1903 x64（随系统提供 `.NET Framework 4.8`，且 `WindowsGraphicsCapture` 的 `CreateForMonitor` 最低要求 1903）。
  - **本机兼容性实测环境**：Windows 10 Pro 22H2 x64（`19045.6456`，Win10 22H2 随系统版本为 4.8，本机已安装 `.NET Framework 4.8.1`，已装 x64 VC++ `14.50.35719.00` 与 Media Foundation）。
  - **运行先决条件**（写入发布说明）：目标电脑需具备匹配的 x64 Visual C++ v14 运行库与 Windows Media Foundation（Windows N/KN 需安装 Media Feature Pack）。
  - **未验证/未决假设**：原始 `.NET Framework 4.8`（非 4.8.1）、无 `.NET 10` 桌面运行时纯净主机、Windows 10 1903、Windows 11 x64 以及缺 VC++ / Media Feature Pack 负例环境。

### 2. 极简单文件内嵌与缓存加载机制（L1 轻量级）

- **构建期嵌入与白名单输出**：
  - 在 `VideoRecord.App.csproj` 中直接从已解析的 x64 `ScreenRecorderLib` 引用路径读取 DLL，生成完整 256 位 SHA-256（64 个十六进制字符）摘要常量与内嵌资源，中间产物按 `$(Configuration)\$(Platform)` 隔离至 `obj/` 下。
  - **是否启用 GZip**：第 3 步实测对比「原样内嵌（约 1.3 MB）」与「GZip 内嵌（约 0.6 MB）」的体积与简洁度后定稿，两者均远低于 `10,000,000` 字节红线。
  - **白名单单 EXE 交付**：发布到专用空目录 `publish/VideoRecord-Lightweight/`，仅白名单输出 1 个 `VideoRecord.App.exe`（不携带 `.dll`、`.pdb`、`.xml`、`.json`、`.exe.config`）。第 1 步先验证无 `VideoRecord.App.exe.config` 时探针可正常启动，第 4 步验证最终单 EXE 实录正常。
  - **MIT 许可合规**：构建期将 NuGet 包内的 `LICENSE` 原文内嵌为文本资源，在主界面提供「许可信息」按钮/弹窗查阅完整原文（不额外增加外部文件，也不在 `WinExe` 中强行实现命令行控制台输出）。
- **运行期引导与缓存加载（简单可靠、无死循环）**：
  - 自定义入口 `<StartupObject>VideoRecord.App.Program</StartupObject>`（`[STAThread]`）。
  - `Program.Main` 第一时间注册 `AppDomain.CurrentDomain.AssemblyResolve`，随后调用 `[MethodImpl(MethodImplOptions.NoInlining)]` 的 `RunApplication()` 创建并运行 `App`（保持原有资源初始化，确保普通 GUI 与 `--probe` 均完整进入 `App.OnStartup`）。
  - `AssemblyResolve` 处理逻辑（已吸取 R2-01 实测经验）：
    1. 仅当请求程序集简名为 `ScreenRecorderLib` 时拦截（**显式允许 `args.RequestingAssembly == null`**，其余请求直接返回 `null` 避免递归）；
    2. 缓存目标路径：`%LOCALAPPDATA%\VideoRecord\runtime\x64\<64位SHA-256>\ScreenRecorderLib.dll`（若 `%LOCALAPPDATA%` 不可用，回退 `%TEMP%\VideoRecord\runtime\x64\<64位SHA-256>\ScreenRecorderLib.dll`）；
    3. 进程内静态锁保护：若目标文件存在，打开计算 SHA-256 后**先关闭文件流**；摘要一致则直接 `Assembly.LoadFrom(targetPath)` 并缓存返回；
    4. 若目标不存在或摘要不一致（坏缓存）：先写出到同目录临时文件 `ScreenRecorderLib.<pid>.<rand8>.tmp` 并关闭流，再通过 Win32 `MoveFileExW(tmpPath, targetPath, MOVEFILE_REPLACE_EXISTING)` 原子覆盖到目标路径（替换前已释放自身校验读句柄，避免自锁错误码 `5`），然后 `Assembly.LoadFrom(targetPath)` 加载；
    5. 若发生异常（如磁盘满、路径无写入权限、文件被占用或缺少 VC++ 导致加载失败），清理自身临时文件并弹出清晰中文错误提示后退出（绝不加载未通过摘要校验的损坏文件）。

### 3. `.NET 10 → net48` 兼容适配清单

#### 3.1 应用与测试工程 API 适配（保持全部业务与回归语义）

| 位置 | 当前 `.NET 10` 写法 | `net48` 最小适配 |
| :--- | :--- | :--- |
| `src/VideoRecord.App/App.xaml.cs:68,71` | `Enum.Parse<T>(..., ignoreCase: true)` | 非泛型 `Enum.Parse(typeof(T), ..., true)` + 显式转换 |
| `src/VideoRecord.App/ViewModels/WindowInteractionHost.cs:163` | `Microsoft.Win32.OpenFolderDialog` | Windows 原生 COM `IFileOpenDialog`（见 3.2 节） |
| `src/VideoRecord.App/Services/RecordingFileCommitter.cs:340` | `File.Move(tempFilePath, destinationPath, overwrite: false)` | 两参数 `File.Move(tempFilePath, destinationPath)`（保留无覆盖语义与错误码测试） |
| `src/VideoRecord.App/Services/RecordingFileCommitter.cs:74` | `Guid.NewGuid().ToString("N")[..8]` | `.Substring(0, 8)` |
| `src/VideoRecord.App/Services/ScreenRecordingService.cs:305`、`MainWindow.xaml.cs:416` | `Environment.ProcessId` | 静态缓存 `Process.GetCurrentProcess().Id` |
| `src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs:18,39`、`ScreenRecordingService.cs:66` | `ArgumentNullException.ThrowIfNull(config)` | 标准 `if (config is null) throw new ArgumentNullException(nameof(config));` |
| 全工程 `init;`（54 处）、`record`（12 处）、`required`（3 处） | C# 9~11 语法 | `<LangVersion>12.0</LangVersion>` + 4 个最小内部编译期 Polyfill |
| `tests/VideoRecord.Tests`（`Program.cs:103,272,793`、`Step2RegressionTests.cs:87,422,478,492,628,704–715,775,801,874`、`Step3ReviewRegressionTests.cs:293,376,386,448,473`、`Step3UiAndCloseTests.cs:250,299,329,337,397` 等） | `[..]` / `[^1]`、单参数 `Stream.Write`、`string.Contains(..., StringComparison)`、`Environment.ProcessId`、`RuntimeHelpers.GetUninitializedObject`、`ConcurrentQueue.Clear`、`SHA256.HashData`、`Convert.ToHexString`、非泛型 `TaskCompletionSource`、`Task.WaitAsync`（21 处） | 逐项替换为 `net48` 等价写法（`Substring`/长度索引、`Stream.Write(buf,0,len)`、`IndexOf`、`FormatterServices.GetUninitializedObject`、出队清空、`SHA256.Create()`、`TaskCompletionSource<bool>` 及保留泛型结果/异常/取消/`TimeoutException` 的 `WaitAsync` 辅助） |

#### 3.2 COM `IFileOpenDialog` 与高 DPI `app.manifest`

- **COM `IFileOpenDialog`**：在 UI STA 线程传入主窗 HWND；读取 `GetOptions` 后叠加 `FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM`；保持中文标题与后台存在性探测；`Show` 返回 `0x800704C7` 视作取消，其余非零走既有错误提示；成功后用 `GetResult` + `GetDisplayName(SIGDN_FILESYSPATH)` 取实际路径；仅初始目录失效时允许回退默认目录；`finally` 确定性释放 COM 对象与 `Marshal.FreeCoTaskMem` 释放字符串缓冲区。
- **高 DPI `app.manifest`**：嵌入最终 EXE，使用 2016 命名空间声明 `<dpiAwareness>PerMonitorV2</dpiAwareness>` 与 Win10/11 共用 GUID `{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}`。验收时使用 `AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(hwnd), DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)` 核验主窗上下文，并分别检查 125% 缩放下 UI 清晰度与实录 1920×1080 四边无裁剪。

### 4. L1 轻量级验收口径与停止门槛

| 验收项 | 通过标准 |
| :--- | :--- |
| **体积与单文件交付** | 固定发布命令产出至 `publish/VideoRecord-Lightweight/`，枚举目录**恰好只有 1 个 `VideoRecord.App.exe`**，且十进制 **`Length < 10,000,000` 字节**（记录精确字节数与 SHA-256） |
| **目录版自动化回归** | `net48` Release x64 目录版运行 `VideoRecord.Tests`：默认 **`41/41`**、含实录 **`42/42`** 全通过；验证 `--probe`、`File.Move` 同名冲突错误码、COM 选目录（取消/重开/中文路径/失效目录）与主窗 `PerMonitorV2` |
| **单 EXE 常规加载与坏缓存修复** | 仅复制单 EXE 到独立空目录，验证：(1) 首次冷启动正常解压并加载 `ScreenRecorderLib`；(2) 二次热启动直接复用缓存；(3) 手动破坏缓存 DLL 后再次启动能自动覆盖修复并正常启动；(4) 界面「许可信息」可正常查阅 MIT 原文 |
| **独立空目录实录验收（对齐 VR-CORE-001）** | 仅复制单 EXE 到全新空目录执行实录（本机 Win10 22H2 x64、1920×1080、125% 缩放）：<br>- 严格解码：`ffmpeg -v error -xerror -i <mp4> -map 0:v:0 -map 0:a:0 -f null -` 退出码 `0`（保存退出码与 stderr）；<br>- 轨道与 CFR：`ffprobe` 验证 H.264 / AAC、1920×1080 四边无裁剪、硬编与软编均实录留证、平均帧率 `30±0.5 FPS`、至少 `95%` 帧间隔在 `28.3–38.3 ms`、最大单帧间隔 `≤ 100 ms`；<br>- 音画同步与收尾：15 秒与 5 分钟校准样本首尾同步满足 `±100 ms`（记录首尾差与漂移）；系统音可听、无播放近静音、无麦克风串音；按钮停录与录制中关窗正常收尾、录完文件可改名/删除、退出无残留进程 |

---

## 证据

1. **Git 基线与体积**：`main`、`lightweight-version`、`v1.0.0` 指向 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`；现单文件 `65,330,363` B（62.30 MiB），App + DLL 合计 `1,447,424` B；审核方实测诊断版 `net48` App EXE + 未压缩 DLL 为 `1,283,072` B，单独 GZip DLL 为 `413,504` B。
2. **包与原语实测**：`ScreenRecorderLib 7.0.1` 为 `PE32Plus / AMD64` 混合模式 DLL（`.NETFramework,Version=v4.8`，SHA-256 `6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`，包内 `LICENSE` SHA-256 `53050706F559F3D9526036DE5E795C514A8175A8C773FCA47881AA5E4410BD83`）；审核方 R2 探针实测确认：空目录 `AssemblyResolve` 的 `RequestingAssembly` 为 `null`，允许该空请求方后静态引用 `typeof(Recorder).Assembly` 绑定成功（退出 `0`）；释放坏文件读句柄后 `MoveFileExW(MOVEFILE_REPLACE_EXISTING)` 替换成功；`AreDpiAwarenessContextsEqual` 可准确区分 `PerMonitor` V1 与 V2。
3. **本机环境与基线**：Win10 Pro 22H2 x64（`19045.6456`，1920×1080 @ 125%），SDK `10.0.404`，已安装 `.NET Framework 4.8.1`（`Release=533325`）与 VC++ `14.50.35719.00`；参考包 `Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3` 已验证可解析并编译产出 App EXE 与 `MainWindow.baml`；原版 `.NET 10` 默认回归 `41/41` 通过。

---

## 未核实

1. 无 `VideoRecord.App.exe.config` 下真实 WPF 窗口启动与录制绑定（第 1 步优先验证）。
2. 完整 `net48` 迁移后的 `42/42` 回归、COM `IFileOpenDialog` 全边界交互、`PerMonitorV2` 实测、最终单 EXE 精确字节数及独立空目录完整实录。
3. 未决假设：原始 `.NET Framework 4.8`（非 4.8.1）、无 `.NET 10` 纯净主机、Win10 1903、Win11 x64、以及缺 VC++ / Media Feature Pack 负例环境；既有 `DEF-001` 至 `DEF-004` 继续按延期清单跟踪。

---

## 建议顺序

1. **第 1 步 — 可行性验证**：用 `.NET SDK 10.0.404` + 参考包 `1.0.3` 跑最小 `net48` x64 WPF 探针，验证 BAML 生成、独立空目录**无 `.exe.config`** 启动、以及 `AssemblyResolve`（含 `RequestingAssembly == null`）成功加载缓存的 `ScreenRecorderLib` 并绑定 `typeof(Recorder)`。任一失败即停。
2. **第 2 步 — 目录版迁移与全量回归**：完成 3.1/3.2 节全部迁移、COM 选目录与 `app.manifest`；目录版 `Release|x64` 跑通 `41/41` 与 `42/42` 回归、验证 `--probe`、文件提交错误码、COM 交互与 `AreDpiAwarenessContextsEqual` PMv2 断言。任一回归失败即停。
3. **第 3 步 — 单 EXE 打包与常规加载验证**：对比原样内嵌与 GZip 内嵌定稿；完成 MSBuild 资源/SHA-256 生成、界面 MIT 许可弹窗与白名单单文件发布到 `publish/VideoRecord-Lightweight/`；在空目录验证恰好 1 个 EXE、`< 10,000,000` 字节、冷启动、热复用与坏缓存覆盖修复。不达标即停。
4. **第 4 步 — 空目录实录验收与 CRDocs 送审**：仅复制单 EXE 到全新空目录，按第 4 节完成硬/软编实录、严格解码、CFR、15 秒与 5 分钟同步及关窗无残留检查；全部通过后执行 Git 门禁检查并交 CRDocs 送审。

---

## 明确不做

- **保留基线**：不改动 `main` 分支与 `v1.0.0` 标签，也不新增录屏业务功能或引入第三方单文件打包框架 / `System.Windows.Forms`。
- **按 `L1 轻量级` 明确裁减的高级安全与极端负例项**（用户明确要求不过度设计安全/漏洞与苛刻复现条件）：
  - 不做跨会话内核对象锁（`Global\` / ACL 安全描述符 Mutex）与多进程强杀时点注入恢复矩阵；
  - 不做祖先目录 ACL 有效权限遍历、重解析点/符号链接劫持校验与持 `FileShare.Read` 读句柄抗 TOCTOU；
  - 不做 `SetDllDirectory` / `SetDefaultDllDirectories` 原生搜索路径对抗、同目录放置外来同名 DLL 劫持对抗及额外加载监控终止；
  - 不在 `WinExe` 中额外实现 `--license` 控制台标准输出重定向（MIT 许可改由界面弹窗直接展示）；
  - 不捆绑 VC++ 安装器，不在无设备时宣称覆盖 Win11 / Win10 1903 / 无 .NET 10 纯净机。

---

## 对上一轮审核的处理

| 编号 | 处理 | 依据与改动位置 |
| :--- | :--- | :--- |
| **VR-PKG-001-R2-01** 验证实际静态绑定与空请求方 | **部分采纳** | **采纳**：吸取探针关键实测结论，在 `AssemblyResolve` 中明确允许 `RequestingAssembly == null` 并精准匹配 `ScreenRecorderLib`，第 1 步直接验证静态引用 `typeof(Recorder)` 绑定成功，覆盖普通 GUI 与 `--probe`。**不采纳（L1 裁减）**：同目录放置外来同名 DLL 的对抗拦截与运行时额外加载监控属于 `L3` 安全防劫持范畴，按用户指定的 `L1 轻量级` 移入「明确不做」。见「建议决定」第 2 节、「建议顺序」第 1 步、「明确不做」。 |
| **VR-PKG-001-R2-02** 原生搜索路径信任边界 | **不采纳（L1 裁减）** | 移除 `SetDllDirectory` / `SetDefaultDllDirectories` 原生搜索路径对抗与多目录权限宽松验证，按 `L1 轻量级` 移入「明确不做」；保留加载失败时的清晰中文错误提示（不武断归因于单一 VC++ 缺失）。见「建议决定」第 2 节、「明确不做」。 |
| **VR-PKG-001-R2-03** 坏缓存锁与读句柄生命周期 | **部分采纳** | **采纳**：明确在 `MoveFileExW(MOVEFILE_REPLACE_EXISTING)` 替换坏缓存前先关闭本进程校验用的文件流，避免实测到的自锁错误码 `5`。**不采纳（L1 裁减）**：跨会话/带 ACL 的内核互斥对象与复杂回退状态机按 `L1 轻量级` 简化为进程内锁 + 失败清理临时文件并提示。见「建议决定」第 2 节、「明确不做」。 |
| **VR-PKG-001-R2-04** 缓存路径有效权限与重解析点校验 | **部分采纳** | **采纳**：将缓存键表述统一为完整 256 位 SHA-256（64 个十六进制字符）。**不采纳（L1 裁减）**：本地卷/祖先目录有效 ACL 遍历、重解析点校验及持读句柄抗 TOCTOU 均属 `L3` 安全模型，按 `L1 轻量级` 移入「明确不做」。见「建议决定」第 2 节、「明确不做」。 |
| **VR-PKG-001-R2-05** COM 路径获取与 PMv2 断言 | **采纳** | 已将主窗 DPI 验收修正为 `AreDpiAwarenessContextsEqual(..., DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)`；COM 选目录明确使用 `GetResult` + `GetDisplayName(SIGDN_FILESYSPATH)`，仅初始目录失效时允许回退默认目录，保留后台存在性探测。见「建议决定」第 3.2 节、「建议顺序」第 2 步。 |
| **VR-PKG-001-R2-06** 统一无配置验证口径与许可输出 | **采纳** | 已统一口径：第 1 步验证无 `.exe.config` 的 WPF 探针启动与绑定，第 4 步仅复制最终单 EXE 完成完整实录；MIT 许可统一通过界面「许可信息」弹窗查阅包内原文，移除 `WinExe` 下不必要的 `--license` 命令行重定向需求。见「建议决定」第 2 节、「建议顺序」第 1、3、4 步、「明确不做」。 |
| **VR-PKG-001-R2-07** 验收数值与双进程注入测试 | **部分采纳** | **采纳**：补全 CFR 精确数值（`30±0.5 FPS`、`95%` 帧间隔 `28.3–38.3 ms`、最大 `≤ 100 ms`）、严格解码命令、15 秒与 5 分钟 `±100 ms` 同步及「恰好只有 1 个 `VideoRecord.App.exe`」判据，并将 Win10 22H2 随系统 4.8 / 本机已装 4.8.1 与先决条件表述订正。**不采纳（L1 裁减）**：同步双发布进程重叠启动及持锁/部分写入强杀时点注入矩阵按 `L1 轻量级` 简化为冷启动、热复用与手动坏缓存自愈验证。见「建议决定」第 1、4 节、「明确不做」。 |
