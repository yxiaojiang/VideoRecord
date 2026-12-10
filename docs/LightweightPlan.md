# VideoRecord 轻量化单文件版本开发计划

**话题** `VR-PKG-001` · **审核等级** `L1（轻量级）` · **工作分支** `lightweight-version` · **基线日期** `2026-12-10`

新对话从 [当前活跃计划](../.claude/Plan.md) 开始。已采纳决定见 [PlanDocs/DECISIONS.md](../PlanDocs/DECISIONS.md)，终稿方案见 [R3-PROPOSAL.md](../PlanDocs/VR-PKG-001/R3-PROPOSAL.md)，代码审查按 [CRDocs](../CRDocs/README.md) 的 **`L1（轻量级）`** 尺度交接。

---

## 核心目标与约束

- **体积红线**：最终交付目录 `publish/VideoRecord-Lightweight/` **恰好只有 1 个 `VideoRecord.App.exe`**，且十进制 **`Length < 10,000,000` 字节**（无 `.dll` / `.pdb` / `.xml` / `.json` / `.exe.config` 伴随文件）。
- **技术路线**：目标框架从 `net10.0-windows` 迁至 `net48`（.NET Framework 4.8 WPF，x64），锁定 `.NET SDK 10.0.404`、`Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3`（`PrivateAssets="all"`）、`<LangVersion>12.0</LangVersion>` 与 `ScreenRecorderLib 7.0.1`。
- **零功能回归**：保留 `v1.0.0`（`main` 分支）既有全部录屏功能（主屏 1920×1080 30 FPS CFR、仅默认系统播放端点回环、H.264/AAC 分段 MP4、同目录无覆盖原子提交、关窗/停录统一收尾）。
- **L1 轻量级边界**：专注正常使用稳定跑通、避免明显崩溃/死循环；不做目录 ACL 遍历、重解析点校验、跨会话内核锁、DLL 搜索路径对抗、双进程强杀注入矩阵与 WinExe 控制台 `--license` 输出。

---

## 第 1 步　可行性验证关口

1. 在临时或最小 `net48` x64 WPF 探针工程中，使用 `.NET SDK 10.0.404` + `Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3` 验证：
   - `dotnet msbuild -p:Platform=x64 -t:GetReferenceAssemblyPaths -getProperty:TargetFrameworkRootPath,TargetFrameworkDirectory` 正确解析参考包；
   - 成功编译产出 x64 EXE 与 XAML BAML；
   - 在独立空目录且**不含 `VideoRecord.App.exe.config`** 时正常启动 WPF 窗口；
   - 注册 `AppDomain.CurrentDomain.AssemblyResolve`（显式允许 `args.RequestingAssembly == null`），在 `[MethodImpl(MethodImplOptions.NoInlining)]` 方法中通过真实静态引用 `typeof(ScreenRecorderLib.Recorder)` 成功绑定并加载缓存目录中的 `ScreenRecorderLib.dll`。
2. **进入第 2 步的条件**：以上 4 项验证全部通过；任一项失败立即停止并复审，不进入目录版迁移。

---

## 第 2 步　目录版迁移与全量回归

1. **项目配置迁移**：
   - 将 `src/VideoRecord.App/VideoRecord.App.csproj` 与 `tests/VideoRecord.Tests/VideoRecord.Tests.csproj` 切至 `net48`、`x64`、`UseWPF=true`、`LangVersion 12.0`，引入 `Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3`（`PrivateAssets="all"`）。
   - 添加最小内部编译期 Polyfill（`IsExternalInit`、`RequiredMemberAttribute`、`CompilerFeatureRequiredAttribute`、`SetsRequiredMembersAttribute`）。
2. **源码兼容适配**：
   - `src/VideoRecord.App/App.xaml.cs:68,71`：`Enum.Parse<T>` → 非泛型 `Enum.Parse(typeof(T), ..., true)` + 显式转换；
   - `src/VideoRecord.App/Services/RecordingFileCommitter.cs:74,340`：`[..8]` → `.Substring(0, 8)`；3 参数 `File.Move` → 两参数 `File.Move(tempFilePath, destinationPath)`；
   - `src/VideoRecord.App/Services/ScreenRecordingService.cs:66,305`、`ScreenRecorderLibBackend.cs:18,39`、`MainWindow.xaml.cs:416`：替换 `ArgumentNullException.ThrowIfNull` 与 `Environment.ProcessId`（静态缓存 `Process.GetCurrentProcess().Id`）；
   - `src/VideoRecord.App/ViewModels/WindowInteractionHost.cs:163`：以零第三方依赖的 Windows 原生 COM `IFileOpenDialog` 替代 `OpenFolderDialog`（UI STA + 主窗 HWND、`GetOptions` 叠加 `FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM`、中文标题、后台存在性探测、`0x800704C7` 视作取消、成功后 `GetResult` + `GetDisplayName(SIGDN_FILESYSPATH)`、仅初始目录失效时回退默认目录、`finally` 确定性释放 COM 与 `Marshal.FreeCoTaskMem`）；
   - 新增并嵌入 `src/VideoRecord.App/app.manifest`：使用 2016 命名空间声明 `<dpiAwareness>PerMonitorV2</dpiAwareness>` 与 Win10/11 GUID `{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}`。
3. **测试工程迁移与回归**：
   - 替换 `tests/VideoRecord.Tests` 中的 `[..]`/`[^1]`、单参数 `Stream.Write`、`string.Contains(..., StringComparison)`、`Environment.ProcessId`、`RuntimeHelpers.GetUninitializedObject`、`ConcurrentQueue.Clear`、`SHA256.HashData`、`Convert.ToHexString`、非泛型 `TaskCompletionSource` 与 21 处 `Task.WaitAsync`（保留泛型结果、源任务异常/取消传播与 `TimeoutException` 语义）。
   - 执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64`，以常规目录版跑通默认回归 **`41/41`** 与含实录回归 **`42/42`**；核验 `--probe`、`File.Move` 同名冲突错误码、COM 选目录（取消/重开/中文路径/失效目录）与 `AreDpiAwarenessContextsEqual(..., DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)` 断言。
4. **进入第 3 步的条件**：编译通过、默认 `41/41` 与含实录 `42/42` 全通过、COM 与 PMv2 断言通过；任一失败即停。

---

## 第 3 步　单 EXE 打包闭环与缓存自愈验证

1. **构建期嵌入与白名单输出**：
   - 在 `VideoRecord.App.csproj` 从已解析的 x64 `ScreenRecorderLib` 引用读取 DLL，生成完整 256 位 SHA-256（64 个十六进制字符）常量与内嵌资源，按 `$(Configuration)\$(Platform)` 隔离中间产物至 `obj/`；
   - 对比记录「原样内嵌」与「GZip 内嵌」的最终字节数与复杂度后定稿；
   - 内嵌 NuGet 包内 `ScreenRecorderLib` MIT `LICENSE` 原文并在主界面提供「许可信息」弹窗查阅入口；
   - 增加单文件发布目标，将产物白名单输出至清空后的 `publish/VideoRecord-Lightweight/`，仅保留唯一 `VideoRecord.App.exe`。
2. **入口引导与坏缓存自愈（含 `VR-PKG-001-R3-01` 实施要求）**：
   - 自定义 `[STAThread]` 入口 `<StartupObject>VideoRecord.App.Program</StartupObject>`，先注册 `AssemblyResolve`（精确匹配 `ScreenRecorderLib` 且允许 `RequestingAssembly == null`，其余返回 `null`），再经 `[MethodImpl(MethodImplOptions.NoInlining)]` 启动 WPF 并保持原有资源初始化与 `--probe` 路径；
   - 缓存路径：`%LOCALAPPDATA%\VideoRecord\runtime\x64\<64位SHA-256>\ScreenRecorderLib.dll`（不可用时回退 `%TEMP%` 同级路径）；
   - 进程内静态锁保护：存在则校验完整 SHA-256 并**先关闭自身校验文件流**；若不存在或损坏，写出同目录临时文件并关闭流，调用 `MoveFileExW(tmpPath, targetPath, MOVEFILE_REPLACE_EXISTING)`，**确认返回成功并对新落盘目标再次完成完整 SHA-256 校验后**再 `Assembly.LoadFrom(targetPath)`；失败时清理自身临时文件并弹窗提示退出，绝不加载坏文件。
3. **进入第 4 步的条件**：交付目录恰好只有 1 个 `VideoRecord.App.exe` 且十进制 `Length < 10,000,000` 字节；独立空目录通过冷启动、二次热复用、预置坏缓存自动修复与界面 MIT 许可查阅验证；任一不达标即停。

---

## 第 4 步　独立空目录实录验收与 CRDocs 送审

1. 仅复制单一 `VideoRecord.App.exe` 到全新空目录，在本机 Win10 Pro 22H2 x64（1920×1080、125% 缩放）完成：
   - 严格解码：`ffmpeg -v error -xerror -i <mp4> -map 0:v:0 -map 0:a:0 -f null -` 退出码 `0`（保存退出码与 stderr）；
   - 轨道与 CFR：`ffprobe` 验证 H.264 / AAC、1920×1080 四边无裁剪、硬编与软编均实录留证、平均帧率 `30±0.5 FPS`、至少 `95%` 帧间隔在 `28.3–38.3 ms`、最大间隔 `≤ 100 ms`；
   - 音画同步与收尾：15 秒与 5 分钟校准样本首尾偏差分别在 `±100 ms` 内（记录首尾差与漂移）；系统音可听、无播放近静音、无麦克风串音；按钮停录与录制中关窗正常收尾、录完文件可改名/删除、退出无残留进程。
2. 全部通过后执行 Git 门禁检查（`git status --short`、`git diff --check`、`git diff --cached --check` 及基线范围检查），按 [CRDocs/README.md](../CRDocs/README.md) 的 **`L1（轻量级）`** 尺度回写 `CRDocs/IMPLEMENTATION.md` 与 `CRDocs/STATUS.md`（标注 `Review Tier: L1（轻量级）`）并提交独立审核。
