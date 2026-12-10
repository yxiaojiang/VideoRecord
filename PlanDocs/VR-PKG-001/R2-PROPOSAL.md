# 方案提案：VideoRecord 轻量化单文件版本（目标 < 10 MB）

- **Topic ID**：`VR-PKG-001`
- **Round**：`第 2 轮`
- **Author**：`Antigravity（提案方）`
- **Date**：`2026-12-10`
- **工作分支与基线**：`main` 分支已打附注标签 `v1.0.0`（指向 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`，保留 .NET 10 MVP 基线），当前在分支 `lightweight-version` 推进本方案。
- **历史存档**：[R1-PROPOSAL.md](VR-PKG-001/R1-PROPOSAL.md) · [R1-REVIEW.md](VR-PKG-001/R1-REVIEW.md) · [R1-STATUS.md](VR-PKG-001/R1-STATUS.md)

---

## 要决定的问题

1. **目标框架、构建锁定与支持口径**：确认将 `lightweight-version` 分支迁移至 `net48`（.NET Framework 4.8 WPF，x64），锁定 `.NET SDK 10.0.404`、`Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3` 与 C# 12 兼容子集，并严格区分「技术接口下限」「本机兼容性实测环境」与「待验证/未决假设范围」。
2. **受信单文件加载与安全边界**：确认以「入口主动校验与预加载 + 完整 SHA-256 缓存键 + 进程内/跨进程锁 + 坏缓存原子替换自愈 + 无重解析点用户独占目录 + 原生搜索路径收紧」加载 C++/CLI 混合模式 `ScreenRecorderLib.dll`，同时通过白名单发布、验证无 `.exe.config` 启动与内嵌 MIT `LICENSE` 完成单 EXE 闭环。
3. **`.NET 10 → net48` 完整迁移与交互/DPI 契约**：确认按第 1 轮编译器实证补齐 App 与 Tests 全量兼容清单，以 Windows 原生 COM `IFileOpenDialog` 替代 `OpenFolderDialog`，以嵌入 `PerMonitorV2` 清单保证高 DPI 表现。
4. **四阶段实施顺序、可计算验收口径与停止门槛**：确认先过可行性关口、再迁目录版、后做单 EXE、最终在独立空目录实录验收，明确十进制 `< 10,000,000` 字节红线及双发布进程、5 分钟音画同步等必验指标。

---

## 建议决定

### 1. 目标框架、构建锁定与支持范围口径（回应 R1-02、R1-07）

- **目标框架与依赖**：
  - 将 `src/VideoRecord.App/VideoRecord.App.csproj` 与 `tests/VideoRecord.Tests/VideoRecord.Tests.csproj` 迁移至 `<TargetFramework>net48</TargetFramework>`，保留 `UseWPF=true`、`Platforms=x64`、`PlatformTarget=x64`（解决方案仅保留 `Debug|x64` 与 `Release|x64`）。
  - 继续固定 `<PackageReference Include="ScreenRecorderLib" Version="7.0.1" />`（已核实其 `build/x64/ScreenRecorderLib.dll` 为 `PE32Plus / AMD64` 混合模式程序集，CLR `v4.0.30319`，目标框架 `.NETFramework,Version=v4.8`，绑定标识 `ScreenRecorderLib, Version=1.0.9745.611, Culture=neutral, PublicKeyToken=null`）。
  - 构建期引入 `<PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net48" Version="1.0.3" PrivateAssets="all" />`（纯编译期参考程序集，不进入运行输出）。本机虽已有系统 `Reference Assemblies\v4.8`，但固定该 NuGet 包可确保无 Developer Pack 的构建机仍可通过 `dotnet msbuild -p:Platform=x64 -t:GetReferenceAssemblyPaths -getProperty:TargetFrameworkRootPath,TargetFrameworkDirectory` 解析到包内 `build/.NETFramework/v4.8`。
- **语言版本与 SDK 锁定说明**：
  - 明确记录：微软对 `.NET Framework` 默认语言版本为 C# 7.3，将 `<LangVersion>` 显式设为 `12.0` 属于超出官方默认关联版本的显式覆盖。
  - 为控制风险，构建环境锁定 `.NET SDK 10.0.404`，仅使用项目已存在且纯编译期降级的语言特性（`Nullable`、`init`、`record`、`required`、file-scoped namespace），配合 4 个最小内部编译期属性（`IsExternalInit`、`RequiredMemberAttribute`、`CompilerFeatureRequiredAttribute`、`SetsRequiredMembersAttribute`），禁止依赖需要运行库新类型的语法；记录切换参考程序集后的空值注解告警并保持既有路径与空值契约。
- **三层支持口径（严禁混为一谈）**：
  - **技术接口下限**：Windows 10 1903 x64（系统自带 `.NET Framework 4.8`，且项目默认 `WindowsGraphicsCapture` 的 `IGraphicsCaptureItemInterop::CreateForMonitor` 最低要求 Windows 10 1903）。
  - **本机兼容性实测环境**：Windows 10 Pro 22H2 x64（`19045.6456`，自带 `.NET Framework 4.8.1`，已装 x64 VC++ `14.50.35719.00` 与 Media Foundation）。本机通过仅代表本机兼容性实测结果，不作为官方全版本背书。
  - **待验证范围 / 未决假设**：原始 `.NET Framework 4.8`（非 4.8.1）、无 SDK 且无 `.NET 10` 桌面运行时的纯净环境、Windows 10 1903、Windows 11 x64（初版 4.8 / 22H2+ 4.8.1）、以及缺少匹配 x64 VC++ v14 运行库或 Windows N/KN 缺少 Media Feature Pack 的负例环境。

### 2. 受信单文件内嵌、坏缓存自愈与安全加载机制（回应 R1-01、R1-03、R1-04、R1-05）

- **信任边界声明**：以下完整性保护以「可信 `VideoRecord.App.exe` 本体 + 同一登录用户信任边界」为前提，防范意外损坏、并发写坏、旧版误加载及跨用户/工作目录 DLL 劫持。
- **原生 DLL 搜索路径收紧**：
  - 在 `Program.Main` 极早期加载任何原生/混合模块前，先调用 Win32 `SetDllDirectory("")` 移除当前工作目录（并评估 `SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_DEFAULT_DIRS)` 与 `ScreenRecorderLib` 及其 Media Foundation/VC++ 依赖的兼容性），验证不从当前工作目录或全局可写路径加载原生依赖 DLL。
- **缓存目录与安全校验**：
  - 缓存键采用内嵌 DLL 的**完整 64 位十六进制 SHA-256**（如 `6DFA7841...`），不再截断。
  - 默认缓存路径：`%LOCALAPPDATA%\VideoRecord\runtime\x64\<full-sha256>\ScreenRecorderLib.dll`。
  - 创建及使用目录前，逐级校验最终规范路径归属当前用户本地目录，且目录链路与目标文件均不含 `FileAttributes.ReparsePoint`（拒绝符号链接/联接点重定向）。
  - `%TEMP%` 回退仅在 `%LOCALAPPDATA%` 不可用且 `%TEMP%` 同样通过「位于当前用户 Profile 下 + 无重解析点 + 当前用户独占可写边界」校验时才启用；若不满足，拒绝落盘并向用户给出明确可诊断中文提示后退出。
- **跨进程协调、坏缓存原子自愈与不可加载坏文件**：
  - 对同一缓存目标使用「进程内静态锁 + 跨进程命名互斥锁 `Local\VideoRecord.NativeCache.<full-sha256>`（等待超时如 10 秒，捕获 `AbandonedMutexException` 后接管）」。
  - 锁内执行顺序：
    1. 若 `targetPath` 已存在，直接以 `FileMode.Open, FileAccess.Read, FileShare.Read` 打开实际文件并计算完整 SHA-256；匹配即进入加载。
    2. 若不存在或哈希不匹配，用 `FileMode.CreateNew` 在同目录创建独占临时文件 `ScreenRecorderLib.<pid>.<rand8>.tmp`，写出解码后的完整字节并关闭，再读取临时文件复验完整 SHA-256。
    3. **空缺分支**：目标不存在时执行两参数 `File.Move(tmpPath, targetPath)`；仅将 Win32 错误码 `80`（`ERROR_FILE_EXISTS`）/`183`（`ERROR_ALREADY_EXISTS`）视为同名并发竞态并转入复验目标。
    4. **坏缓存替换分支**：目标已存在但校验失败时，执行 Win32 `MoveFileEx(tmpPath, targetPath, MOVEFILE_REPLACE_EXISTING)` 进行同目录原子替换，替换后再次打开 `targetPath` 复验完整 SHA-256。
    5. **异常与失败处理**：任何异常分支必须清理自身临时文件；**任何情况下绝不加载未通过完整 SHA-256 校验的文件**。若因目标被其他进程占用、权限拒绝、磁盘空间不足或锁超时导致无法修复，区分错误类型：对于单纯文件占用导致无法覆写，可走经验证的进程级用户独占子目录（如 `<cacheRoot>\fallback\<pid>_<rand8>\` 且满足同等权限与无重解析点约束）并记录诊断信息，或输出可诊断中文错误提示安全退出（具体策略在第 3 步专项实测中锁定）。
  - **校验到装载窗口**：在可行性关口实测在持 `FileShare.Read`（禁止写入与删除）读句柄期间调用 `Assembly.LoadFrom(targetPath)` 的兼容性；若兼容则保持该读句柄直至 `LoadFrom` 完成，若不兼容则如实记录并依赖用户独占目录与全路径校验边界。
- **主动预加载与防默认探测绕过**：
  - 将 `App.xaml` 改为自定义入口 `<StartupObject>VideoRecord.App.Program</StartupObject>`（`[STAThread]`）。
  - `Program.Main` 自身不引用任何 `ScreenRecorderLib` 或 WPF 窗口类型，先执行原生搜索路径收紧与受信缓存校验，再**主动调用 `Assembly.LoadFrom(trustedPath)` 预加载**（不坐等 CLR 默认探测触发 `AssemblyResolve`，避免同目录意外放置的旧版/外来 `ScreenRecorderLib.dll` 抢先被默认绑定）。
  - 加载后立即核验已加载程序集的 `FullName` 等于 `ScreenRecorderLib, Version=1.0.9745.611, Culture=neutral, PublicKeyToken=null`，且规范化后的 `Location` 严格等于 `trustedPath`；若不符（例如意外命中非受信路径）则立即中止并报明确诊断错误。
  - 同步注册 `AppDomain.CurrentDomain.AssemblyResolve` 作为唯一绑定返还：仅当请求名精确匹配 `ScreenRecorderLib` 且请求方符合预期时返回已校验的静态 `Assembly` 实例，其余请求一律返回 `null`（杜绝递归）。
  - 预加载确认后，通过 `[MethodImpl(MethodImplOptions.NoInlining)]` 独立方法启动 WPF，按既有 `App.g.cs` 行为创建 `App`、执行 `InitializeComponent()`（如生成）与 `Run()`，确保普通 GUI 启动与 `--probe` 探针模式均完整到达 `App.OnStartup`。
  - 针对原生依赖缺失（如目标机缺少 VC++ 运行库导致的 `FileNotFoundException` / `BadImageFormatException` / `0x8007007E`），捕获并给出明确中文提示，指明需安装 x64 Visual C++ Redistributable。
- **单文件打包闭环与 MIT 许可交付**：
  - **MSBuild 唯一输入源**：在 `VideoRecord.App.csproj` 中直接从已解析的 x64 `ScreenRecorderLib` 引用路径（而非硬编码路径）读取 DLL，生成完整 SHA-256 摘要常量与内嵌资源；中间产物按 `$(Configuration)\$(Platform)` 隔离至 `obj/` 下，保留开发期与常规测试工程对包的标准引用。
  - **是否启用 GZip 由实测决定**：第 1 轮已实测未压缩 App EXE + DLL 仅 `1,283,072` 字节（约 1.22 MB），GZip 压缩后 DLL 为 `413,504` 字节（总计约 0.55 MB），两者均远低于 `10,000,000` 字节红线。第 3 步将同时实测记录「原样内嵌」与「GZip 内嵌」的最终字节数、启动延迟和构建复杂度后再定稿（默认倾向简洁度高者，若 GZip 无额外复杂度且稳定可采用）。
  - **白名单单文件输出与 `.exe.config` 验证**：单文件发布目标输出至清空后的 `publish/VideoRecord-Lightweight/`，采用**白名单仅拷贝 `VideoRecord.App.exe`**，禁止携带 `.dll`、`.pdb`、`.xml`、`.json`、`.exe.config`。第 1 步可行性关口即验证在完全独立空目录中**无 `VideoRecord.App.exe.config`** 时能否正常启动、渲染 WPF 并加载 `ScreenRecorderLib`；若发现确有运行时行为依赖 `.exe.config`，先解决依赖再交付。
  - **MIT 许可合规**：构建期将 NuGet 包内的 `LICENSE` 原文一并内嵌为资源编入 `VideoRecord.App.exe`，在主窗口提供可查阅入口（例如底部「许可信息」按钮/弹窗）并支持命令行 `--license` 输出，确保单 EXE 分发严格履行 MIT 许可义务且不增加外部伴随文件。

### 3. `.NET 10 → net48` 完整兼容适配清单（回应 R1-02、R1-06）

#### 3.1 应用与测试工程 API 适配（基于 R1 编译器实证补全）

| 位置 | 当前 `.NET 10` 写法 | `net48` 最小适配与保留语义 |
| :--- | :--- | :--- |
| `src/VideoRecord.App/App.xaml.cs:68,71` | `Enum.Parse<T>(..., ignoreCase: true)` | 改用非泛型 `Enum.Parse(typeof(T), ..., true)` + 显式转换，保持探针忽略大小写、非法值抛错与默认参数语义 |
| `src/VideoRecord.App/ViewModels/WindowInteractionHost.cs:163` | `Microsoft.Win32.OpenFolderDialog` | 改用 Windows 原生 COM `IFileOpenDialog`（见 3.2 节完整契约），零第三方依赖且不引入 `System.Windows.Forms` |
| `src/VideoRecord.App/Services/RecordingFileCommitter.cs:340` | `File.Move(tempFilePath, destinationPath, overwrite: false)` | 改用两参数 `File.Move(tempFilePath, destinationPath)`，第 2 步回归核验 `IOException.HResult`（Win32 `80`/`183`）与现有错误码判定一致 |
| `src/VideoRecord.App/Services/RecordingFileCommitter.cs:74` | `Guid.NewGuid().ToString("N")[..8]` | 改为 `.Substring(0, 8)` |
| `src/VideoRecord.App/Services/ScreenRecordingService.cs:305`、`MainWindow.xaml.cs:416` | `Environment.ProcessId` | 静态缓存 `Process.GetCurrentProcess().Id` |
| `src/VideoRecord.App/Services/ScreenRecorderLibBackend.cs:18,39`、`ScreenRecordingService.cs:66` | `ArgumentNullException.ThrowIfNull(config)` | 改为标准 `if (config is null) throw new ArgumentNullException(nameof(config));` |
| 全工程 `init;`（54 处）、`record`（12 处）、`required`（3 处） | C# 9~11 语法 | 锁定 `<LangVersion>12.0</LangVersion>` + 4 个最小内部编译期 Polyfill 属性 |
| `tests/VideoRecord.Tests/Program.cs:103,272,793`、`Step2RegressionTests.cs:87` 等 | 字符串范围 `[..]`、单参数 `Stream.Write(byte[])`、`string.Contains(string, StringComparison)`、`Environment.ProcessId`（5 处） | 改用等价 `.Substring`、`Stream.Write(buffer, 0, buffer.Length)`、`IndexOf(..., comparison) >= 0`、静态缓存 `Process.GetCurrentProcess().Id` |
| `tests/VideoRecord.Tests/Step2RegressionTests.cs:422,478,704–715,801`、`Step3ReviewRegressionTests.cs:376`、`Step3UiAndCloseTests.cs:250,299,329,397` | 尾部索引 `[^1]` 等 | 替换为基于 `Length` / `Count` 的等价下标访问，保留全部原断言 |
| `tests/VideoRecord.Tests/Step2RegressionTests.cs:492,775,874` | `RuntimeHelpers.GetUninitializedObject`、`ConcurrentQueue.Clear`、`SHA256.HashData`、`Convert.ToHexString` | 分别替换为 `FormatterServices.GetUninitializedObject`、确认无生产者时 `while (queue.TryDequeue(out _))`、`using var sha = SHA256.Create(); sha.ComputeHash(stream)` 与等价大写十六进制格式化 |
| `tests/VideoRecord.Tests` 多处非泛型 `TaskCompletionSource`（如 `Step2RegressionTests.cs:628`、`Step3ReviewRegressionTests.cs:293,386,448,473`、`Step3UiAndCloseTests.cs:337` 等）及 `Task.WaitAsync`（21 处） | 非泛型 `TaskCompletionSource` 与 `Task.WaitAsync(TimeSpan)` | 替换为 `TaskCompletionSource<bool>`（保留 `TaskCreationOptions.RunContinuationsAsynchronously`）；实现测试辅助 `WaitAsync` 扩展方法，严格保留泛型结果、源任务异常与取消传播、超时抛 `TimeoutException` 且超时后源任务仍可继续完成 |

#### 3.2 COM `IFileOpenDialog` 选目录与高 DPI `app.manifest` 契约（回应 R1-06）

- **COM `IFileOpenDialog` 契约**：
  - 严格按 Windows SDK 声明 `CLSID_FileOpenDialog`、`IID_IFileOpenDialog`、`IID_IShellItem`、完整 vtable 槽位顺序与 `[PreserveSig]` `HRESULT` 返回值。
  - 在 UI Dispatcher 的 STA 线程上获取已创建主窗的 `WindowInteropHelper(owner).Handle` 作为 `Show(hwndOwner)` 父句柄，保证模态归属正确。
  - 先调用 `GetOptions(out options)` 保留默认标志，再按位或 `FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM`（确保单选文件系统目录）；设置中文标题，若初始目录存在则通过 `SHCreateItemFromParsingName` + `SetFolder` 设定初始路径（目录存在性探测保持在后台，不阻塞 UI 线程）。
  - 仅当 `Show` 返回 `0x800704C7`（`ERROR_CANCELLED`）时视为用户取消并返回 `null`；其余非零 `HRESULT` 沿既有错误反馈路径上报。
  - `finally` 中确定性调用 `Marshal.ReleaseComObject` 释放所有自有 COM 对象，并用 `Marshal.FreeCoTaskMem` 释放 `IShellItem.GetDisplayName` 返回的指针缓冲区。
  - 验收覆盖：取消、连续再次打开、中文/Unicode 路径、已失效初始目录、网络共享路径（若有）及模态窗口归属。
- **高 DPI `app.manifest` 契约**：
  - 新增 `src/VideoRecord.App/app.manifest` 并通过 `<ApplicationManifest>` 嵌入最终 EXE。
  - 使用 Windows 10 1607+ 命名空间 `http://schemas.microsoft.com/SMI/2016/WindowsSettings` 声明 `<dpiAwareness>PerMonitorV2</dpiAwareness>`，并声明 Windows 10/11 共用 `<supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}" />`。
  - 验收时**分开核验、不混为一谈**：(1) 调用 Win32 `GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(hwnd))` 记录主窗实际 DPI Awareness；(2) 检查 100% / 125% 缩放下 UI 清晰度与布局；(3) 独立核验 125% 缩放下录出 MP4 的实际像素宽高（1920×1080）与四边内容无裁剪。

### 4. 可计算验收口径与各阶段停止门槛（回应 R1-08）

| 验收项 | 可计算通过标准与留证要求 |
| :--- | :--- |
| **体积红线（严格十进制）** | 固定发布命令产出的 `publish/VideoRecord-Lightweight/VideoRecord.App.exe` 满足 **`Length < 10,000,000` 字节**（`>= 10,000,000` 立即停止）；记录精确字节数与 SHA-256；枚举交付目录所有条目，**仅允许存在该 1 个 EXE 文件** |
| **构建与增量健壮性** | 验证干净构建、增量构建、资源缺失报错、模拟输入 DLL 变更触发重算摘要、以及发布目标重复执行均正确无残留 |
| **目录版全量自动化回归** | `net48` 常规目录版下 `VideoRecord.Tests` 默认套件 **`41/41`**、含实录套件 **`42/42`** 全部通过；验证 `--probe`、`File.Move` 同名竞争错误码、COM 选目录与主窗 DPI Awareness |
| **单 EXE 加载、安全与双进程并发** | 使用**两个真实发布 EXE 进程**在独立空目录补测：(1) 共享冷缓存并发启动；(2) 热缓存二次启动复用；(3) 预置坏缓存后自动原子修复且不加载坏文件；(4) 缓存被占用/权限拒绝/越界重解析点时的安全回退或可诊断退出；(5) 同目录放置外来同名 `ScreenRecorderLib.dll` 时拒绝加载外来 DLL 并校验实际加载 `Location` 与完整哈希；(6) 进程异常中断后无破坏性残留临时文件。每项留存实际加载路径、SHA-256、终态与目录枚举记录 |
| **MIT 许可查阅** | 独立空目录运行单 EXE，验证界面许可入口与 `--license` 均可查阅完整 `ScreenRecorderLib` MIT 原文 |
| **独立空目录实录质量（对齐 VR-CORE-001）** | 仅复制单 EXE 到全新空目录执行实录（本机 Win10 22H2 x64、1920×1080、125% 缩放）：<br>- 严格解码：`ffmpeg -v error -xerror -i <mp4> -map 0:v:0 -map 0:a:0 -f null -`，保存退出码（必须为 `0`）与 `stderr`；<br>- 轨道与帧率：`ffprobe` 验证 H.264 / AAC、1920×1080 四边无裁剪、硬编与软编均留存实录样本与编码路径记录、30 FPS CFR 帧间 `Δpts` 满足既往容差；<br>- 音画同步：校准样本 **15 秒与 5 分钟** 首尾偏差均满足 `±100 ms`，记录首尾差及漂移；<br>- 音频与收尾：默认端点音频可听、无播放近静音、无麦克风串音；按钮停录与录制中关窗正常收尾、录完文件可直接改名/删除、退出后无残留进程 |

---

## 证据

1. **Git 基线与体积实测**（2026-12-10，提案方与审核方交叉复核）：
   - `main`、`lightweight-version` 与附注标签 `v1.0.0` 均指向提交 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`；
   - `publish/VideoRecord-SingleFile/VideoRecord.App.exe` 为 `65,330,363` 字节（约 62.30 MiB）；目录包中 App EXE（`162,304` B）+ App DLL（`133,632` B）+ `ScreenRecorderLib.dll`（`1,151,488` B）= `1,447,424` 字节；`ScreenRecorderLib.pdb` 为 `15,659,008` 字节；
   - 微软官方将 WPF 列为裁剪不兼容框架。
2. **`ScreenRecorderLib 7.0.1` 与装载原语实测**（2026-12-10，双方交叉复核）：
   - `build/x64/ScreenRecorderLib.dll` 为 `PE32Plus / AMD64`（非 `ILOnly`），CLR `v4.0.30319`，`.NETFramework,Version=v4.8`，绑定标识 `ScreenRecorderLib, Version=1.0.9745.611, Culture=neutral, PublicKeyToken=null`，SHA-256 为 `6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`；导入表依赖 `MSVCP140`、`CONCRT140`、`VCRUNTIME140_1` 与 `MF/MFPlat/MFReadWrite`；
   - CLR 4 下 `Assembly.Load(byte[])` 以 `0x80131019` 失败，`Assembly.LoadFrom` 从真实文件成功加载并取得 `ScreenRecorderLib.Recorder`；
   - 审核方实测：单独 GZip 压缩 DLL 为 `413,504` 字节；诊断版 `net48` App EXE + 未压缩 DLL 合计 `1,283,072` 字节；构建还会产出 `VideoRecord.App.exe.config`（`174` 字节）。
3. **本机环境与编译诊断实测**（2026-12-10，双方复核）：
   - Windows 10 Pro 22H2 x64（`19045.6456`），主屏 `1920×1080` / `125%` 缩放；SDK `9.0.304` 与 `10.0.404`（当前选中后者）；注册表 `Release=533325` / `Version=4.8.09037`（`.NET Framework 4.8.1`）；VC++ x64 `14.50.35719.00`；
   - 复核更正：本机 `C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8` 已存在参考程序集，且审核方临时副本通过 `Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3` 成功 restore 并经 `GetReferenceAssemblyPaths` 解析至包内路径，编译产出 App EXE 与 `MainWindow.baml`；
   - 坏缓存原语实测：两参数 `File.Move` 移向已存在坏文件抛 `IOException 0x800700B7`，源与坏目标均原样保留（证实 R1 流程无法自愈）。
4. **源码全量核对**（2026-12-10，双方交叉复核）：
   - 已确认 3.1 节列出的全部 App 与 Tests 文件路径及行号（含 `App.xaml.cs:68/71`、`WindowInteractionHost.cs:163`、`RecordingFileCommitter.cs:74/340`、`Program.cs:103/272/793`、`Step2RegressionTests.cs:87/422/492/628/775/874`、`Step3ReviewRegressionTests.cs:293/376/386/448/473`、`Step3UiAndCloseTests.cs:250/299/329/337/397` 等）；
   - 原版 `.NET 10` Release 基线构建 0 警告 0 错误，默认回归 `41/41` 通过；历史 15 秒与 5 分钟原片经 `ffmpeg -v error -xerror -map 0:v:0 -map 0:a:0 -f null -` 复解码退出码均为 `0`。

---

## 未核实

1. **无 `.exe.config` 启动与读锁加载兼容性**：尚未实测在独立空目录去除 `VideoRecord.App.exe.config` 后的真实启动与实录，也未实测持有 `FileShare.Read` 读句柄期间调用 `Assembly.LoadFrom` 是否与 CLR 4 / Windows 映像加载兼容（第 1 步可行性关口优先核实）。
2. **完整 `net48` 迁移、COM 选目录与 DPI 实测**：尚无完整提交代码，未实测 `net48` 下 `42/42` 回归、COM `IFileOpenDialog` 各类边界交互、以及嵌入 `PerMonitorV2` 清单后主窗实际 DPI Awareness 与 125% 实录画质。
3. **最终单 EXE 体积、GZip 对比与双发布进程并发修复**：最终发布物字节数、原样内嵌 vs GZip 内嵌对比结论、以及双发布进程冷/热/坏缓存/外来同目录 DLL 拦截均待第 3 步实测。
4. **独立空目录完整实录验收**：单 EXE 在独立空目录的硬/软编实录、15 秒与 5 分钟音画同步及无残留检查待第 4 步实测。
5. **未决假设（环境覆盖）**：原始 `.NET Framework 4.8`（非 4.8.1）、无 `.NET 10` 桌面运行时纯净主机、Windows 10 1903、Windows 11 x64、以及缺少 VC++ 运行库或 Windows N/KN 缺少 Media Feature Pack 的负例环境均未实测；原项目 `DEF-001` 至 `DEF-004` 继续按既有延期清单跟踪。

---

## 建议顺序

1. **第 1 步 — 可行性关口（先证核心原语，不达标即停）**
   1. 用固定 `.NET SDK 10.0.404` + `Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3` 验证最小 `net48` x64 WPF 探针：核对 `GetReferenceAssemblyPaths`、BAML 生成、以及在独立空目录**无 `.exe.config`** 时的正常启动。
   2. 在独立空目录验证受信路径落盘、持 `FileShare.Read` 读句柄与 `Assembly.LoadFrom` 的兼容性、实际加载程序集 `Location`/完整标识核验、以及 `SetDllDirectory("")` 收紧原生搜索路径。
   3. **停止门槛**：任一关键原语（参考包解析、无 `.exe.config` 启动、受信路径加载或原生搜索收紧）失败，立即停在可行性阶段复审，不进入迁移。
2. **第 2 步 — 迁移常规目录版并跑通全量回归**
   1. 按 3.1 与 3.2 节完成 `VideoRecord.App` 与 `VideoRecord.Tests` 的 `net48` 迁移、COM `IFileOpenDialog` 封装与 `app.manifest`（`PerMonitorV2` + Win10/11 GUID）。
   2. 以常规 `Release|x64` 目录版跑通默认回归 **`41/41`** 与含实录回归 **`42/42`**，逐项验证 `--probe`、`File.Move` 同名提交错误码、COM 选目录全边界及主窗实际 DPI Awareness。
   3. **停止门槛**：编译告警未清零原因不明、任一回归用例失败、或录屏/DPI 契约出现差异即停，保留命令、日志与样本。
3. **第 3 步 — 实现单 EXE 打包闭环与双进程安全验证**
   1. 对比记录「原样内嵌」与「GZip 内嵌」的字节数与复杂度并定稿；实现基于解析引用的 MSBuild 资源/SHA-256 生成、配置隔离中间输出、MIT `LICENSE` 内嵌与查阅入口、以及白名单单文件发布到 `publish/VideoRecord-Lightweight/`。
   2. 实现 `Program.Main` 主动预加载、跨进程命名 `Mutex`、坏缓存 `MoveFileEx` 原子自愈、无重解析点目录校验与可诊断错误提示。
   3. 先验证干净构建、增量构建、资源缺失、输入变更与发布重跑；再使用**两个真实发布 EXE 进程**完成冷/热启动、坏缓存修复、占用/权限/越界路径拒绝、同目录外来 DLL 拦截及异常中断恢复测试。
   4. **停止门槛**：交付目录多于 1 个文件、EXE `Length >= 10,000,000` 字节、实际绑定 `Location` 或哈希不符、或任一安全/坏缓存恢复用例失败，立即停止推进。
4. **第 4 步 — 独立空目录实录验收与 CRDocs 送审**
   1. 仅复制单一 `VideoRecord.App.exe` 到全新空目录，按第 4 节验收表完成硬编/软编实录、`ffmpeg -v error -xerror -map 0:v:0 -map 0:a:0 -f null -` 严格解码、`ffprobe` 帧间 PTS、125% 缩放分辨率与四边检查、15 秒与 5 分钟音画同步、MIT 许可查阅与关窗无残留检查，完整留存命令、版本、产物 SHA-256 与原片证据。
   2. 全部适用门槛通过后执行 `git status --short`、`git diff --check`、`git diff --cached --check` 及提交范围检查，按 `CRDocs` 流程送审；任一必验项失败或缺决定性证据均不送审，记录复现与恢复条件。

---

## 明确不做

- 不删除或覆盖 `main` 分支及 `v1.0.0`（.NET 10 基线）；全部轻量化改动严格限定在 `lightweight-version` 分支。
- 不引入第三方单文件打包框架或加壳工具（如 Costura.Fody、ILMerge、UPX 等），亦不引入 `System.Windows.Forms`。
- 不修改核心录屏引擎（固定 `ScreenRecorderLib 7.0.1`）与既有录屏功能范围（不新增麦克风、区域录制、热键、托盘、剪辑等）。
- 不捆绑 Visual C++ Redistributable 安装器或自动下载器。
- 不在无实机条件下宣称已通过原始 `.NET Framework 4.8`、Windows 10 1903、Windows 11 x64 或无 `.NET 10` 纯净主机验证（均保留为未决假设）。

---

## 对上一轮审核的处理

| 编号 | 处理 | 依据与改动位置 |
| :--- | :--- | :--- |
| **VR-PKG-001-R1-01** 坏缓存无法按现有流程自愈 | **采纳** | 经复核两参数 `File.Move` 遇已存在坏文件确抛 `0x800700B7` 且不覆盖，原流程会死循环。已改为进程内锁 + 按完整 SHA-256 命名的跨进程 `Mutex`，锁内复查完整摘要、`CreateNew` 写同目录临时文件并先验临时文件摘要，空缺走无覆盖 `File.Move`（仅 Win32 `80`/`183` 视为竞态），坏缓存走 `MoveFileEx(..., MOVEFILE_REPLACE_EXISTING)` 原子替换分支，异常清理临时文件且严禁加载坏文件。见「建议决定」第 2 节、「证据」第 3 条、「建议顺序」第 3 步。 |
| **VR-PKG-001-R1-02** 编译环境与迁移清单需订正 | **采纳** | 已独立复核本机 `Reference Assemblies\v4.8` 实际存在，同时保留 `Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3` 保障无 Developer Pack 环境；明确记录 `<LangVersion>12.0</LangVersion>` 属于超出 Framework 默认 7.3 的显式覆盖并锁定 `.NET SDK 10.0.404`；补全 `App.xaml.cs:68/71` 及 `VideoRecord.Tests` 全部编译器实证迁移项与 `Task.WaitAsync` 完整语义。见「建议决定」第 1、3.1 节、「证据」第 3、4 条。 |
| **VR-PKG-001-R1-03** 哈希校验覆盖不了默认程序集探测 | **采纳** | `AssemblyResolve` 晚于 CLR 默认探测，确有被同目录旧/外来 DLL 抢先绑定的风险。已改为 `[STAThread] Program.Main` 极早期先主动校验并 `Assembly.LoadFrom(trustedPath)` 预加载，随后核验 `FullName` 与规范化 `Location` 严格等于受信路径，再经 `[MethodImpl(MethodImplOptions.NoInlining)]` 独立方法启动 WPF 并保持 `App` 资源初始化与 `--probe` 路径；同目录外来 DLL 拦截纳入第 3 步验收。见「建议决定」第 2、4 节、「建议顺序」第 3 步。 |
| **VR-PKG-001-R1-04** 补齐可执行缓存的信任边界 | **采纳** | 缓存键升级为完整 64 位 SHA-256；优先当前用户独占 `%LOCALAPPDATA%` 并逐级检查规范路径与拒绝 `FileAttributes.ReparsePoint`，`%TEMP%` 仅在满足同等边界时允许回退；从实际打开的 `FileStream` 校验摘要并在第 1 步实测持 `FileShare.Read` 读句柄与 `LoadFrom` 兼容性；启动极早期调用 `SetDllDirectory("")` 收紧原生 DLL 搜索路径并区分诊断各类错误，明确同一用户信任边界前提。见「建议决定」第 2 节、「未核实」第 1 条、「建议顺序」第 1、3 步。 |
| **VR-PKG-001-R1-05** 打包输入和单文件输出需闭环 | **采纳** | 交付目录改为白名单仅输出 `VideoRecord.App.exe`；第 1 步可行性关口实测无 `VideoRecord.App.exe.config` 启动与实录；MSBuild 从解析到的 x64 引用取同一输入并按配置隔离中间产物，覆盖干净/增量/缺失/变更/重跑验证；第 3 步实测对比原样内嵌与 GZip 内嵌再定稿；将包内 MIT `LICENSE` 原文内嵌进单 EXE 并提供界面与 `--license` 查阅入口。见「建议决定」第 2、4 节、「未核实」第 1、3 条、「建议顺序」第 1、3 步。 |
| **VR-PKG-001-R1-06** COM 与 DPI 需落到可复验的行为 | **采纳** | 补齐 COM `IFileOpenDialog` 完整契约（IID/vtable/`HRESULT`、STA + 主窗 HWND、保留原选项 + `FOS_PICKFOLDERS \| FOS_FORCEFILESYSTEM`、仅 `0x800704C7` 视作取消、确定性释放 COM 与 `GetDisplayName` 缓冲区、后台存在性探测及全边界实测）与嵌入 `app.manifest`（2016 `PerMonitorV2` 与 Win10/11 GUID），并明确分开验收主窗实际 DPI Awareness、UI 清晰度与 125% 实录分辨率/四边内容。见「建议决定」第 3.2、4 节、「建议顺序」第 2、4 步。 |
| **VR-PKG-001-R1-07** 区分技术下限、交付范围与验证环境 | **采纳** | 明确拆分「技术接口下限（Win10 1903 x64）」「本机兼容性实测环境（Win10 Pro 22H2 x64 + 4.8.1）」与「待验证/未决假设（原始 4.8、无 .NET 10 纯净环境、Win10 1903、Win11 x64、缺 VC++ / Media Feature Pack 负例）」，不再混写。见「建议决定」第 1 节、「未核实」第 5 条、「明确不做」。 |
| **VR-PKG-001-R1-08** 验收与停止口径需要可计算 | **采纳** | 体积红线精确为十进制 `Length < 10,000,000` 字节（等于也停）并枚举单文件交付目录；严格解码统一为 `ffmpeg -v error -xerror -i <mp4> -map 0:v:0 -map 0:a:0 -f null -`；补齐 15 秒与 5 分钟同步门槛、硬/软编与 `ffprobe` PTS 及音频/收尾全项；新增双真实发布 EXE 进程专项并发与恢复测试；全面采纳审核方提出的四阶段实施顺序与各阶段停止门槛。见「建议决定」第 4 节、「建议顺序」第 1~4 步。 |
