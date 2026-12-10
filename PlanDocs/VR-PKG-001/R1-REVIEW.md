# VR-PKG-001 第 1 轮独立审核

- **Topic ID**　`VR-PKG-001`
- **Round**　`第 1 轮`
- **Reviewer**　`Codex（审核方）`
- **Date**　2026-12-10

## 本轮核对了什么

- **用户要求**是在 `lightweight-version` 交付小于 10 MB 的单文件 EXE，并保持既有录屏功能。`net48`、GZip、缓存路径与系统支持范围是本轮提案选项。录屏行为以 `v1.0.0` 和 `VR-CORE-001` 已采纳决定为基线。 [本轮提案](PROPOSAL.md) · [采纳决定](DECISIONS.md)
- **核对范围**包括解决方案和两个项目文件、`src/VideoRecord.App` 和 `tests/VideoRecord.Tests` 下的手写 C# 与 XAML、项目内现有发布目录、NuGet 缓存的 `.nuspec`、`.targets`、README、LICENSE 和 x64 DLL，以及既有实录归档。使用 `git show-ref --heads --tags`、`git rev-parse v1.0.0^{commit}`、`rg`、`Get-FileHash`、Windows PowerShell 5.1 的 CLR 反射、PE 导入表和注册表复查。
- **独立实测范围**为本机两份 `git archive HEAD` 临时副本。原始 `.NET 10` 副本运行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64` 后，以测试 EXE 加 `--out-dir` 执行默认套件。另一份仅作迁移诊断，先切两个项目的 TFM 与语言版本并引用参考包，再逐层临时适配已知 API，让编译器报告后续错误。目录对话框在诊断副本中使用抛异常的占位实现。另在临时目录验证 DLL 加载方式与坏缓存原语，复解码历史 15 秒和 5 分钟原片。

## 属实

- **分支与产物**。`lightweight-version`、`main` 与附注标签 `v1.0.0` 指向同一提交 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`。`publish/VideoRecord-SingleFile/VideoRecord.App.exe` 为 `65,330,363` 字节，即约 62.30 MiB。目录包 App EXE、App DLL、录制 DLL 分别为 `162,304`、`133,632`、`1,151,488` 字节，合计 `1,447,424` 字节。录制 PDB 为 `15,659,008` 字节。可确认发布物体积差，现有证据只支持近似归因，未逐项统计 bundle 内容。微软将 WPF 列为已知不兼容裁剪的框架。 [微软裁剪兼容性说明](https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities)
- **录制包**。`ScreenRecorderLib 7.0.1` 没有常规 `lib/<TFM>` 资产，`build/ScreenRecorderLib.targets` 在 `ResolveAssemblyReferences` 前按 `Platform=x64` 注入 `build/x64/ScreenRecorderLib.dll`。PE 为 `PE32Plus / AMD64` 且未置 `ILOnly`，元数据为 CLR `v4.0.30319`、`.NETFramework,Version=v4.8`。实际绑定标识为 `ScreenRecorderLib, Version=1.0.9745.611, Culture=neutral, PublicKeyToken=null`。缓存 DLL 与目录包 DLL 的 SHA-256 相同，均为 `6DFA784166A1DAD4E83E74D278E7CFEB92E3CC514170A5508E7209A0769BCFD2`。包 README 确实列出 Windows 8+、按架构安装 VC++ 运行库及 Media Foundation，导入表也含 `MSVCP140`、`CONCRT140`、`VCRUNTIME140_1` 和 `MF/MFPlat/MFReadWrite`。 [NuGet 7.0.1](https://www.nuget.org/packages/ScreenRecorderLib/7.0.1)
- **本机与原语**。Windows 10 Pro 22H2 x64，构建号 `19045.6456`，主屏 `1920×1080`，`GetScaleFactorForMonitor` 返回 `125%`。SDK 为 `9.0.304` 与 `10.0.404`，当前选中后者。Framework 注册表 `Release=533325`、`Version=4.8.09037` 对应已安装 `4.8.1`。VC++ x64 运行库为 `14.50.35719.00`，本机可读取 Media Foundation 系统 DLL。用该包的原始 DLL 实测，CLR 4 的 `Assembly.Load(byte[])` 以 `0x80131019` 失败，`Assembly.LoadFrom` 从真实文件成功加载并取得 `ScreenRecorderLib.Recorder` 类型。单独 GZip 压缩所得 `413,504` 字节。 [微软 Framework 注册表对照](https://learn.microsoft.com/en-us/dotnet/framework/install/how-to-determine-which-versions-are-installed)
- **源码引文与基线**。确认 `WindowInteractionHost.cs:163`、`RecordingFileCommitter.cs:74/340`、`ScreenRecordingService.cs:66/305`、`MainWindow.xaml.cs:416`、`ScreenRecorderLibBackend.cs:18/39` 的引用位置。两份 XAML 未见 `ThemeMode` 或 Fluent 资源。手写声明统计为 `54` 处显式 `init;`、`12` 个 `record` 声明（含 `record struct`）、`3` 处 `required`，测试侧 `21` 处 `Task.WaitAsync`、`5` 处 `Environment.ProcessId`。原版 Release 构建零警告、零错误，默认测试 `41/41`。历史两条校准样本用 FFmpeg 9.1 显式映射音视频并加 `-xerror`，退出码均为 `0`。 [窗口宿主](../src/VideoRecord.App/ViewModels/WindowInteractionHost.cs#L163) · [文件提交](../src/VideoRecord.App/Services/RecordingFileCommitter.cs#L340) · [测试入口](../tests/VideoRecord.Tests/Program.cs#L20) · [历史实录复核](../CRDocs/archive/2026-12-09_VR-CORE-001_第4步第3至5轮实录验收与脚本复审/REVIEW.md)

## 不成立或说重了

- **VR-PKG-001-R1-01｜第 2 步｜坏缓存无法按现有流程自愈。** 用 Windows PowerShell 5.1 在本机临时目录将正确临时文件移向已存在的坏文件。两参数 `File.Move` 抛 `IOException 0x800700B7`，源文件和坏目标均原样存在。提案随后删除临时文件再复验，结果仍为坏文件，下一次启动会重复失败。最小修正是给同一缓存目标的校验与修复加跨进程协调和进程内串行化。锁内重查、`CreateNew` 写同目录临时文件，校验解压后字节的完整摘要再发布。空缺时无覆盖移动，坏缓存走明确的原子替换分支。占用、权限或锁超时应有经验证的安全回退或可诊断退出。保证异常清理自身临时文件，坏文件始终不可加载。仅把确定的同名错误视为竞态，例如现有录制提交代码识别的 Win32 `80/183`。 [录制提交的错误码判定](../src/VideoRecord.App/Services/RecordingFileCommitter.cs#L377)
- **VR-PKG-001-R1-02｜第 1 步｜编译环境与迁移清单需订正。** 本机 `Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8` 存在 `mscorlib.dll` 和 `RedistList\FrameworkList.xml`。审核前 NuGet 确无 `net48` 包，临时副本 restore 已成功下载 `1.0.3`。`dotnet msbuild -p:Platform=x64 -t:GetReferenceAssemblyPaths -getProperty:TargetFrameworkRootPath,TargetFrameworkDirectory` 显示解析到包内 `build/.NETFramework/v4.8`。无本机 Developer Pack 的构建环境仍应复跑同一命令验证。诊断副本已生成 App EXE 和 `MainWindow.baml`，测试工程仍有真实编译错误。C# 12 是显式覆盖，微软给 .NET Framework 的默认语言版本为 7.3，超出关联版本的组合不在官方支持范围。最小修正是明确锁定验证的 SDK 和兼容类型，并补齐下列编译器实证位置。记录不同参考程序集空值注解带来的告警，保留路径与空值契约。 [参考包 1.0.3](https://www.nuget.org/packages/Microsoft.NETFramework.ReferenceAssemblies.net48/1.0.3) · [C# 语言版本支持](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-versioning)

  | 编译证据 | 最小适配与保留的行为 |
  | --- | --- |
  | `App.xaml.cs:68/71` 的 `Enum.Parse<T>` | 改用非泛型重载与显式转换，保持探针的忽略大小写、非法值行为和默认参数。 [应用入口](../src/VideoRecord.App/App.xaml.cs#L68) |
  | `Program.cs:103/793` 的字符串范围与单参数 `Stream.Write` | 用等价的子串与数组加偏移/长度。`Program.cs:272` 等、`Step2RegressionTests.cs:87` 等的 `string.Contains(string, StringComparison)` 改用等价的 `IndexOf` 比较。 [测试入口](../tests/VideoRecord.Tests/Program.cs#L103) · [第 2 步回归](../tests/VideoRecord.Tests/Step2RegressionTests.cs#L87) |
  | `Step2RegressionTests.cs:422/478/704–715/801`、`Step3ReviewRegressionTests.cs:376`、`Step3UiAndCloseTests.cs:250/299/329/397` 的尾部索引 | 替换为基于长度或计数的等价访问，保留原断言。 [第 2 步回归](../tests/VideoRecord.Tests/Step2RegressionTests.cs#L422) · [第 3 步复审用例](../tests/VideoRecord.Tests/Step3ReviewRegressionTests.cs#L376) · [窗口回归](../tests/VideoRecord.Tests/Step3UiAndCloseTests.cs#L250) |
  | `Step2RegressionTests.cs:492/775/874` 缺 `RuntimeHelpers.GetUninitializedObject`、`ConcurrentQueue.Clear`、`SHA256.HashData`、`Convert.ToHexString` | 分别采用 Framework 对应的未初始化对象 API、在确认无生产者时清空队列、`SHA256.Create().ComputeHash` 与等价格式化。保留原用例的伪造对象边界、同步关系和摘要断言。 [第 2 步回归](../tests/VideoRecord.Tests/Step2RegressionTests.cs#L492) |
  | 多处非泛型 `TaskCompletionSource`，例如 `Step3ReviewRegressionTests.cs:448/473` 和 `Step3UiAndCloseTests.cs:337` | 使用泛型完成信号并保留异步续体。`Task.WaitAsync` 适配须保留泛型结果、源任务异常/取消及超时 `TimeoutException`，超时后源任务仍可继续完成。 [第 3 步复审用例](../tests/VideoRecord.Tests/Step3ReviewRegressionTests.cs#L448) · [窗口回归](../tests/VideoRecord.Tests/Step3UiAndCloseTests.cs#L337) |

- **VR-PKG-001-R1-03｜第 2 步｜哈希校验覆盖不了默认程序集探测。** `AssemblyResolve` 在常规绑定失败后才触发。同目录意外放入旧 DLL 时，绑定可能先走 CLR 默认路径。`LoadFrom` 也可能返回已加载的同身份程序集。最小修正是在接触录制类型前明确完成受信路径的验证和加载，验证实际程序集标识与 `Location`，定义并验收同目录外来 DLL 的处理。若保留 resolver，核对完整标识和预期请求方，其他请求返回 `null`，避免递归。入口在 `[STAThread]` 内先安装加载引导，再从独立的禁止内联方法进入 WPF，验证普通启动和 `--probe` 均可到达既有 `App.OnStartup`。诊断副本的 `App.g.cs` 当前仅构造 `App` 并调用 `Run()`，应按实际生成代码保持应用资源初始化。 [CLR 探测顺序](https://learn.microsoft.com/en-us/dotnet/framework/deployment/how-the-runtime-locates-assemblies) · [程序集解析](https://learn.microsoft.com/en-us/dotnet/standard/assembly/resolve-loads) · [LoadFrom 语义](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.assembly.loadfrom?view=netframework-4.8.1)

## 遗漏

- **VR-PKG-001-R1-04｜第 2 步｜补齐可执行缓存的信任边界。** 校验与按路径加载之间有文件替换窗口，固定 `%TEMP%\VideoRecord` 可落在共享、重定向或权限宽松的路径。最小修正是使用当前用户独占、可核验权限及路径的本地目录，检查实际路径及重解析点，确保校验到装载之间其他不受信任用户无法修改目标或其路径，按需保持阻止写入和替换的读句柄并实测加载相容性。`%TEMP%` 仅在能满足同等边界时启用。以完整 SHA-256 作缓存键，从打开的实际文件校验完整摘要，区分磁盘满、拒绝访问、文件占用与原生依赖缺失。评估原生依赖搜索路径，验证不从工作目录或全局可写路径取 DLL。此处完整性承诺以可信 EXE 和同一用户信任边界为前提。 [Windows DLL 搜索顺序](https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-search-order) · [DLL 加载安全](https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-security)
- **VR-PKG-001-R1-05｜第 2 步｜打包输入和单文件输出需闭环。** 诊断构建除 DLL、PDB、XML 外还生成 `VideoRecord.App.exe.config`（`174` 字节，含 `supportedRuntime`）。按原排除清单会留下该文件。最小修正在空的交付目录仅白名单输出 EXE，并以无 `.exe.config`、无源码或构建目录依赖的真实启动和实录证明可省略此配置。若需配置才能维持 Framework 或 WPF 行为，先解决配置依赖再交付。保留编译与常规测试的包引用。MSBuild 从解析到的 x64 引用取同一输入生成摘要与资源，按配置隔离中间输出，验证干净、增量、资源缺失、输入变化与发布重跑均正确。诊断版 App EXE 与未压缩 DLL 合计仅 `1,283,072` 字节，建议记录原样内嵌与 GZip 的体积和复杂度，再决定是否启用压缩。将包内 `LICENSE` 原文随单 EXE 分发并提供可查阅入口。 [应用项目](../src/VideoRecord.App/VideoRecord.App.csproj) · [MIT 条款](https://licenses.nuget.org/MIT)
- **VR-PKG-001-R1-06｜第 1、3 步｜COM 与 DPI 需落到可复验的行为。** COM 选目录可行。按 Windows SDK 的 IID、vtable 顺序与 HRESULT 声明，在 UI Dispatcher 的 STA 上使用已创建的主窗 HWND。读取并保留原有选项，再加 `FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM`。保持中文标题、有效初始目录、单选与返回文件系统路径的语义。仅 `0x800704C7` 视为取消，其余失败沿现有错误反馈路径处理，释放自有 COM 对象和 `GetDisplayName` 返回的缓冲区。目录存在性探测保留在后台，实测取消、再次打开、Unicode 路径、已失效目录和有网络目录时的响应及模态归属。将 `ApplicationManifest` 嵌入最终 EXE，正确使用 2016 `dpiAwareness` 命名空间，以及 Windows 10/11 共用的 `{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}`。以实际窗口 HWND 的 DPI awareness 和 100%/125% 的 UI 结果验收，分别检查 125% 下录制分辨率与四边内容，避免把 UI DPI 状态当作捕获范围证明。 [IModalWindow.Show](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-imodalwindow-show) · [IFileDialog.SetFolder](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifiledialog-setfolder) · [DPI 声明](https://learn.microsoft.com/en-us/windows/win32/hidpi/setting-the-default-dpi-awareness-for-a-process) · [兼容性 GUID](https://learn.microsoft.com/en-us/windows/win32/sbscs/application-manifests)
- **VR-PKG-001-R1-07｜第 1、3 步｜区分技术下限、交付范围与验证环境。** Windows 10 1903 自带 Framework 4.8，Windows 11 初版自带 4.8、22H2 起自带 4.8.1。1903 已超出微软常规支持，Windows 8+ 是包的通用说明。项目默认 `WindowsGraphicsCapture`，Win32 `CreateForMonitor` 的最低 Windows 客户端为 1903。宣称覆盖的版本应有对应验收证据。本机 4.8.1 的通过不能证明原始 4.8，在具备适当 x64 VC++ v14 和 Media Foundation 的无 SDK、无 .NET 10 桌面运行时环境验证交付。N/KN 需说明 Media Feature Pack，VC++ 最低可用版本须匹配库构建工具或留待实测。Windows 11 和 1903 可保留为待验证范围。 [默认录制设置](../src/VideoRecord.App/Models/RecordingConfig.cs#L61) · [Framework 随系统版本](https://learn.microsoft.com/en-us/dotnet/framework/install/on-windows-and-server) · [图形捕获接口下限](https://learn.microsoft.com/en-us/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createformonitor) · [VC++ 运行库要求](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist)
- **VR-PKG-001-R1-08｜各阶段｜验收与停止口径需要可计算。** 固定发布命令、EXE 字节数和 SHA-256，建议按十进制严格 `Length < 10,000,000` 字节，等于上限也停止。验收目录枚举全部条目，只允许目标 EXE。原 `-v error` 只控制日志级别，应使用 `ffmpeg -v error -xerror -i <mp4> -map 0:v:0 -map 0:a:0 -f null -` 并保存退出码和 stderr。按历史 `ffprobe` 方法记录帧间 PTS 与容差，硬编与软编都须有实录证据与实际编码路径记录。延续校准的 15 秒及 5 分钟首尾同步门槛 `±100 ms`，记录首尾差及漂移，并复查默认端点音频、无播放近静音、无麦克风串音、按钮停录与录制中关窗、文件可改名/删除和进程退出。`T13` 是同进程的两服务假后端测试，`T16` 是测试 EXE 的两次真实录制。用两个发布进程补测共享冷缓存、热复用、损坏/占用、拒绝访问或回退以及进程异常中断后的恢复，记录实际加载路径、哈希、终态和临时文件结果。 [FFmpeg 错误处理](https://ffmpeg.org/ffmpeg.html) · [T13 与 T16](../tests/VideoRecord.Tests/Program.cs#L691) · [既有验收方法](../docs/DevelopmentPlan.md#L7)

## 顺序

1. **先做可行性关口。** 提案方修订支持范围、字节门槛和回归证据。用固定 SDK 与参考包做最小 x64 WPF 探针，确认 NuGet 参考路径、BAML、无 `.exe.config` 启动，以及独立空目录中从受信落盘路径实际加载该混合程序集。任一关键条件失败即停在可行性阶段复审。
2. **再迁移目录版。** 固定 `net48` 兼容清单和测试等待语义，完成 COM 与 manifest。以常规 x64 Release 目录版跑默认 `41/41`、含实录 `42/42`，验证 `--probe`、文件同名提交错误码、目录交互及 DPI。编译、回归或录屏契约出现差异即停，保留命令、错误和样本。
3. **随后实现单 EXE。** 决定 GZip 是否有必要，完成资源与摘要、入口、缓存以及发布过滤。先验证干净和增量构建，再做发布 EXE 冷/热启动、同步双进程、坏缓存恢复、越界路径拒绝与可诊断失败验证。发布物缺失、多文件、达到体积上限、绑定路径或摘要错误、安全契约或恢复测试失败，均停止推进。
4. **最后在目标环境实录并送审。** 仅复制 EXE 到新空目录，按 R1-06 至 R1-08 留存命令、版本、产物哈希、原片、DPI 值、帧时间和音频指标。全部适用门槛通过后执行 `git status --short`、`git diff --check`、`git diff --cached --check` 并交 CRDocs。任一必验项失败或缺决定性证据均不送审，记录复现与恢复条件。

## 未核实

- 尚无完整的 `net48` 迁移实现、最终 EXE 或其精确字节数。局部编译、原语探针、基线默认 `41/41` 与历史样本复解码均为本轮独立结果。含实录 `42/42`、最终 EXE 装载与并发修复、无配置启动、COM 交互和 DPI 行为仍待按上述顺序验证。
- 本机安装了 .NET Framework 4.8.1、.NET 10 SDK 及 VC++ 运行库。原始 4.8、无 .NET 10 的目标环境、Windows 11、声明的最老 Windows 10 版本和缺 VC++/Media Foundation 的负例均未实测。原项目 `DEF-001` 至 `DEF-004` 继续按既有证据处理。 [延期清单](../CRDocs/DEFERRED.md)

## 结论

`CHANGES_REQUESTED`。`net48` 路线有编译和混合程序集加载的初步证据。当前方案需修正坏缓存恢复和实际程序集绑定路径，补齐迁移 API、单 EXE 配置与许可交付、COM/DPI 行为和分阶段验收门槛。交回 `Antigravity（提案方）` 保存第 1 轮材料，逐条回应 `VR-PKG-001-R1-01` 至 `VR-PKG-001-R1-08`，准备第 2 轮送审。
