# 方案提案：VideoRecord 轻量化单文件版本（目标 < 10 MB）

- **Topic ID**：`VR-PKG-001`
- **Round**：`第 1 轮`
- **Author**：`Antigravity（提案方）`
- **Date**：`2026-12-10`
- **工作分支与基线**：已基于 `main` 创建标签 `v1.0.0`（保留 .NET 10 MVP 基线），当前在新分支 `lightweight-version` 推进本方案。

---

## 要决定的问题

1. **目标框架切换**：是否将 `lightweight-version` 分支的目标框架从 `net10.0-windows` 切换为 `net48`（.NET Framework 4.8 WPF，x64），利用 Windows 10/11 系统自带运行时消除 ~60 MB 自包含运行时开销，将单文件 EXE 体积压缩至 **10 MB 以内**（预期约 1.0 ~ 2.0 MB），同时保留 `v1.0.0` 作为 `.NET 10` 基线。
2. **单文件内嵌加载机制**：如何将 C++/CLI 混合模式程序集 `ScreenRecorderLib.dll`（1.10 MB）合法、可靠地内嵌到单个 `VideoRecord.App.exe` 中，并在启动时支持哈希校验、多实例并发安全落盘与加载，且不污染程序运行目录。
3. **.NET 10 → .NET Framework 4.8 兼容性适配范围**：如何以最小、零冗余第三方依赖的改动替换源码与测试工程中的 `.NET 6~10` 专属 API（特别是 `OpenFolderDialog`、`File.Move(..., overwrite: false)`、`Environment.ProcessId`、`ArgumentNullException.ThrowIfNull`、`Task.WaitAsync`）以及补齐高 DPI 清单（`app.manifest`）。
4. **验收口径与停止门槛**：明确体积红线（`< 10 MB`）、零功能回退（全量自动化回归 + 独立空目录单文件实录验收）及不达标时的停下复审条件。

---

## 建议决定

### 1. 路线选择：切换到 `net48`（.NET Framework 4.8 WPF，x64）

- **排除继续使用 `.NET 10` 自包含单文件**：当前 `publish/VideoRecord-SingleFile/VideoRecord.App.exe` 为 **62.3 MB**，而实际业务代码 + `ScreenRecorderLib.dll` 仅 **~1.4 MB**，超过 97% 体积为内置的 `.NET 10` 运行时与 WPF 框架。WPF 官方不支持 NativeAOT，且对 `PublishTrimmed` 支持受限；在 `.NET 10 + WPF + SelfContained` 路线上无法可靠压入 10 MB 以内。
- **采用方案**：将 `src/VideoRecord.App/VideoRecord.App.csproj` 与 `tests/VideoRecord.Tests/VideoRecord.Tests.csproj` 迁移至 `<TargetFramework>net48</TargetFramework>`，维持：
  - `UseWPF=true`、`PlatformTarget=x64`、`Platforms=x64`（解决方案仍仅保留 `Debug|x64` 与 `Release|x64`）；
  - 固定依赖 `ScreenRecorderLib 7.0.1`（已核实其 `build/x64/ScreenRecorderLib.dll` 本身即基于 `NETFramework,Version=v4.8` 编译）；
  - 构建期引入 `<PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net48" Version="1.0.3" PrivateAssets="all" />`（纯编译期参考程序集，不进入运行输出，支持在现有 `.NET SDK 10.0.404` 下直接执行 `dotnet build`）。
- **运行先决条件与支持范围口径**：
  - **目标系统运行时**：依赖 Windows 10（1903+）/ Windows 11 系统自带的 `.NET Framework 4.8+`（本机实测已自带 `4.8.1`，注册表 `Release=533325`），无需随包携带 60 MB 运行时。
  - **既有原生前置依赖不变**：x64 Visual C++ 2015–2022 Redistributable 与 Windows Media Foundation（与 `v1.0.0` 一致）。
  - **测试环境口径**：本机 Windows 10 Pro 22H2 x64 仍为兼容性实测环境；Windows 11 x64 实机验证继续保留为未决假设。

### 2. 单文件内嵌与安全加载机制（针对 C++/CLI 混合模式程序集）

- **技术约束**：`ScreenRecorderLib.dll` 是包含原生 x64 代码的 C++/CLI 混合模式程序集，`.NET` 的 `Assembly.Load(byte[])` 无法直接从内存加载，必须落盘为真实文件后通过 `Assembly.LoadFrom` 加载。
- **构建期嵌入（零第三方打包插件，MSBuild 原生实现）**：
  1. 在 `VideoRecord.App.csproj` 中增加构建目标（可按条件或默认开启单文件发布配置）：构建前将 `ScreenRecorderLib.dll` 使用 GZip 压缩为 `obj/` 下的中间资源文件并作为 `<EmbeddedResource>` 嵌入主程序集，同时将对应的 SHA-256 摘要写入编译期常量/元数据。
  2. 发布（`Release|x64` 单文件发布配置）时抑制将 `ScreenRecorderLib.dll`、`ScreenRecorderLib.pdb`（14.93 MB）、`ScreenRecorderLib.xml` 及 `VideoRecord.App.pdb` 复制到单文件交付目录，使最终交付目录仅包含 **1 个 `VideoRecord.App.exe`**（预期体积 **~1.0 ~ 2.0 MB**，硬红线 **< 10 MB**）。
- **运行期引导与并发安全加载**：
  1. 将 `App.xaml` 改为由自定义入口 `Program.Main` 启动（`<StartupObject>VideoRecord.App.Program</StartupObject>`，`[STAThread]`）。`Program.Main` 自身不直接引用任何 `ScreenRecorderLib` 类型，避免 JIT 提前解析失败。
  2. `Program.Main` 第一时间注册 `AppDomain.CurrentDomain.AssemblyResolve`，仅拦截 `ScreenRecorderLib`。
  3. **解压缓存路径**：`%LOCALAPPDATA%\VideoRecord\runtime\x64\<sha256前16位>\ScreenRecorderLib.dll`（若 `%LOCALAPPDATA%` 不可用/不可写，回退至 `%TEMP%\VideoRecord\runtime\x64\<sha256前16位>\ScreenRecorderLib.dll`）。
  4. **完整性校验与多实例并发安全**：
     - 若目标路径文件已存在且 SHA-256 与内嵌摘要一致，直接复用并 `Assembly.LoadFrom(targetPath)`（后续启动免解压）；
     - 若不存在或哈希不匹配，先解压写入同目录独占临时文件 `ScreenRecorderLib.<pid>.<rand8>.tmp` 并关闭流，再通过 `File.Move(tmpPath, targetPath)` 原子落盘；
     - 若并发双实例同时解压导致 `File.Move` 目标已存在，删除自身临时文件并重新校验 `targetPath` 哈希通过后加载；若因权限/磁盘满导致解压失败，弹出明确中文错误提示并退出（不崩溃无响应）。

### 3. `.NET 10 → net48` 最小兼容适配方案

遵循 `Rules.md`「最小实现、零冗余依赖」原则，逐项处理扫描出的不兼容点：

| 位置 | 当前 `.NET 10` 写法 | `net48` 替换方案 | 风险与核验要点 |
| :--- | :--- | :--- | :--- |
| `WindowInteractionHost.cs:163` | `Microsoft.Win32.OpenFolderDialog`（.NET 8 WPF 新增） | 零第三方依赖：使用 Windows 原生 COM `IFileOpenDialog`（`FOS_PICKFOLDERS \| FOS_FORCEFILESYSTEM`）封装极简选目录辅助，传入主窗句柄 `WindowInteropHelper(owner).Handle` | 体验与现代 Win10/11 文件夹选择器一致，不引入 `System.Windows.Forms` 或第三方 NuGet；需实测取消、路径回显与主窗模态归属 |
| `RecordingFileCommitter.cs:340` | `File.Move(tempFilePath, destinationPath, overwrite: false)` | `File.Move(tempFilePath, destinationPath)`（.NET Framework 4.8 两参数 `File.Move` 底层即不覆盖已有文件，目标已存在时抛 `IOException`） | 需通过现有同名并发单测核验 `IOException.HResult`（`0x800700B7` / `ERROR_ALREADY_EXISTS`）与现有错误码判断逻辑完全一致 |
| `ScreenRecordingService.cs:305`、`MainWindow.xaml.cs:416` | `Environment.ProcessId` | 静态缓存 `Process.GetCurrentProcess().Id` | 避免重复分配 `Process` 对象与句柄 |
| `ScreenRecorderLibBackend.cs:18,39`、`ScreenRecordingService.cs:66` | `ArgumentNullException.ThrowIfNull(config)` | 标准判空 `if (config is null) throw new ArgumentNullException(nameof(config));` | 零行为差异 |
| `RecordingFileCommitter.cs:74` | `Guid.NewGuid().ToString("N")[..8]` | `Guid.NewGuid().ToString("N").Substring(0, 8)` | 避免额外引入 `System.Range`/`System.Index` polyfill |
| `init;`（54 处）、`record`（13 处）、`required`（3 处） | C# 9~11 语言特性 | 开启 `<LangVersion>12.0</LangVersion>` + 极简内部编译期 Polyfill（`IsExternalInit`、`RequiredMemberAttribute`、`CompilerFeatureRequiredAttribute`、`SetsRequiredMembersAttribute`） | 保留现有全部不可变 `record` 模型与 `Nullable` 约束，零业务语义改动 |
| 高 DPI 清单（新增） | `.NET 10` 默认运行时行为 | 新增 `src/VideoRecord.App/app.manifest`，显式声明 `<dpiAwareness>PerMonitorV2</dpiAwareness>` 与 Windows 10/11 `<compatibility>` GUID | 防止 `net48` WPF 在 125% 缩放下退化为模糊或分辨率裁剪 |
| `tests/VideoRecord.Tests` | `Task.WaitAsync`（21 处）、`Environment.ProcessId`（5 处） | 测试工程同步切至 `net48`，补充内部 `WaitAsync` 扩展方法并替换 `Environment.ProcessId` | 保持全部 41/42 个回归用例语义不变，直接验证真实 `net48` 产物 |

### 4. 验收口径与停止门槛

| 验收项 | 通过标准（提案值） |
| :--- | :--- |
| **体积红线** | 最终单文件 `publish/VideoRecord-Lightweight/VideoRecord.App.exe` 体积 **严格 < 10 MB**（预期 1.0 ~ 2.0 MB），且目录内无任何 `.dll` / `.pdb` / `.xml` / `.json` 伴随文件 |
| **独立空目录单文件运行** | 将单个 `VideoRecord.App.exe` 复制到全新空目录，不依赖原构建目录即可双击启动、打开选目录弹窗、正常开始与停止录制并生成有效 MP4 |
| **并发与二次启动** | 双实例几乎同时从独立空目录启动均不报 DLL 占用/覆写错误；第二次启动直接复用哈希缓存 DLL |
| **全量自动化回归** | `VideoRecord.Tests`（`net48`）默认回归 `41/41` 全部通过，含实录回归 `42/42` 全部通过（覆盖 `File.Move` 同名无覆盖并发、停录清理、关窗状态机等） |
| **实录质量与高 DPI 复核** | 本机 Win10 22H2 x64（1920×1080、125% 缩放）下，硬编与软编均输出无裁剪 1920×1080、30 FPS CFR（H.264 / AAC）、系统音可听、`ffmpeg -v error -i <mp4> -f null -` 严格解码退出码 `0`、15 秒样本音画同步满足 `±100 ms`、关窗退出无残留进程且录完文件可直接改名/删除 |
| **停止门槛** | 若出现以下任一情况，立即停止推进并回退复审：(1) 单文件体积超过 10 MB；(2) `net48` 下 C++/CLI 内嵌加载在常规或双实例场景不稳定；(3) 125% 缩放出现画面裁剪或音画同步显著退化 |

---

## 证据

1. **当前体积与构成实测**（2026-12-10 实查）：
   - `publish/VideoRecord-SingleFile/VideoRecord.App.exe`：**62.3 MB**（.NET 10 自包含单文件）；
   - `publish/VideoRecord-win-x64/` 组成：`VideoRecord.App.exe`（0.15 MB）+ `VideoRecord.App.dll`（0.13 MB）+ `ScreenRecorderLib.dll`（1.10 MB）= **1.38 MB**；另含调试符号 `ScreenRecorderLib.pdb`（14.93 MB，运行时非必需）。
2. **`ScreenRecorderLib 7.0.1` 运行时目标实测**（2026-12-10 实查 NuGet 缓存 `build/x64/ScreenRecorderLib.dll`）：
   - 程序集反射与二进制元数据确认：`ProcessorArchitecture = Amd64`，CLR 版本 `v4.0.30319`，目标框架标记 `NETFramework,Version=v4.8`；
   - `README.md` 确认运行依赖：Windows 8+、x64 Visual C++ Redistributable、Windows Media Foundation。
3. **本机环境实测**（2026-12-10）：
   - 注册表 `HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full`：`Release = 533325`、`Version = 4.8.09037`（已内置 .NET Framework 4.8.1 运行时）；
   - `C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework` 为空，且本地 NuGet 缓存暂无 `Microsoft.NETFramework.ReferenceAssemblies.net48`（需在构建阶段通过 NuGet restore 引入）；
   - 已安装 `.NET SDK 10.0.404`（`dotnet --list-sdks`：`9.0.304`、`10.0.404`）。
4. **源码兼容性全量扫描实测**（2026-12-10 扫描 `src/VideoRecord.App` 与 `tests/VideoRecord.Tests`）：
   - `src/VideoRecord.App`：`OpenFolderDialog`（`WindowInteractionHost.cs:163`）、3 参数 `File.Move`（`RecordingFileCommitter.cs:340`）、`Environment.ProcessId`（`ScreenRecordingService.cs:305`、`MainWindow.xaml.cs:416`）、`ArgumentNullException.ThrowIfNull`（`ScreenRecorderLibBackend.cs:18,39`、`ScreenRecordingService.cs:66`）、切片 `[..8]`（`RecordingFileCommitter.cs:74`）、`init;`（54 处）、`record`（13 处）、`required`（3 处）；
   - `App.xaml` / `MainWindow.xaml` 未检出 `.NET 9/10` 专属 XAML 特性（如 `ThemeMode` / Fluent）；
   - `tests/VideoRecord.Tests`：`Task.WaitAsync`（21 处）、`Environment.ProcessId`（5 处）。
5. **Git 状态实测**（2026-12-10）：
   - 已在 `main` 上创建附注标签 `v1.0.0`，并已新建且切换至工作分支 `lightweight-version`。

---

## 未核实

1. **`Microsoft.NETFramework.ReferenceAssemblies.net48` 首次拉取与构建**：本地缓存尚无该参考程序集包，需在第 1 步验证 `dotnet restore` 与 `dotnet build -c Release -p:Platform=x64` 在 `.NET SDK 10.0.404` 下能零错误编译 `net48` WPF 工程（含 XAML BAML 生成）。
2. **`net48` 下隐式/未扫描到的次级 API 差异**：源码扫描基于关键词清单，正式切 `net48` 后仍以编译器报错清单为准，可能存在少量如 `ImplicitUsings` 差异或 `String`/`Stream` 重载差异。
3. **最终单文件精确体积**：预期约 1.0 ~ 2.0 MB，实际字节数须待第 2 步完成 GZip 内嵌与发布后实测确认。
4. **`net48` 下 `File.Move` 错误码、高 DPI（125% 缩放）与 `IFileOpenDialog` 交互**：需在第 2~3 步通过自动化单测与真机窗口/实录验证。
5. **Windows 11 x64 与纯净无 VC++ 运行库主机表现**：当前仍无 Windows 11 实机与无 VC++ 沙箱机，继续保留为未决假设。

---

## 建议顺序

1. **第 1 步 — `net48` 工程迁移与最小编译验证（先跑通基线，再做单文件）**
   1. 在 `lightweight-version` 分支将 `VideoRecord.App.csproj` 与 `VideoRecord.Tests.csproj` 切至 `net48` + `Microsoft.NETFramework.ReferenceAssemblies.net48`（`PrivateAssets="all"`）+ `LangVersion 12.0`。
   2. 补齐编译期 Polyfill、替换扫描到的 `.NET 6~10` API（含 COM `IFileOpenDialog` 替代 `OpenFolderDialog`）、新增高 DPI `app.manifest`。
   3. 执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64` 并运行全部 `VideoRecord.Tests` 回归用例（目标 `41/41` 默认、`42/42` 含实录）。
2. **第 2 步 — 单文件内嵌与安全加载实现**
   1. 实现 MSBuild GZip 压缩内嵌 `ScreenRecorderLib.dll` 与编译期 SHA-256 摘要生成，新增单文件发布配置（输出到 `publish/VideoRecord-Lightweight/`，排除所有伴随 `.dll`/`.pdb`/`.xml`）。
   2. 实现 `Program.Main` 引导入口与 `AssemblyResolve` 哈希校验 + 原子落盘加载器（覆盖 `%LOCALAPPDATA%` 与 `%TEMP%` 回退、多实例并发落盘、失败弹窗提示）。
   3. 补齐加载器并发/损坏自愈单测，并核验单文件实际体积 `< 10 MB`。
3. **第 3 步 — 独立空目录实录验收与 CRDocs 送审**
   1. 将单一 `VideoRecord.App.exe` 复制到独立空目录，完成启动、选目录、硬编/软编录屏、`ffprobe` + `ffmpeg` 严格解码、125% 缩放分辨率、音画同步、双实例并发启动与关窗无残留检查。
   2. 按 `Rules.md` 执行全套 Git 门禁（`git status --short`、`git diff --check`、`git diff --cached --check`）并按 `CRDocs` 流程送审。

---

## 明确不做

- 不删除或覆盖 `main` 分支及 `v1.0.0`（.NET 10 基线）；本次轻量化改造严格在 `lightweight-version` 分支推进。
- 不引入第三方单文件打包框架（如 Costura.Fody / ILMerge / 商业壳 / UPX 加壳，避免杀软误报与 C++/CLI 兼容隐患）。
- 不修改核心录屏引擎（继续固定 `ScreenRecorderLib 7.0.1`）与既有录屏功能边界（不新增麦克风、区域录制、热键、托盘、剪辑等新功能）。
- 不捆绑 Visual C++ Redistributable 安装器或自动下载器（沿用 `v1.0.0` 原生运行先决条件说明）。
- 不在本轮方案中承诺 Windows 11 x64 实机验收（无设备，继续作为未决假设）。

---

## 对上一轮审核的处理

无
