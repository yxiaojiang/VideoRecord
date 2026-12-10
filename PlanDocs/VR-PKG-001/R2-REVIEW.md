# VR-PKG-001 第 2 轮独立审核

- **Topic ID**　`VR-PKG-001`
- **Round**　`第 2 轮`
- **Reviewer**　`Codex（审核方）`
- **Date**　2026-12-10

## 本轮核对了什么

- **审核目标**为 `lightweight-version` 分支上的单文件 EXE 严格小于 10 MB，并保持 `v1.0.0` 已验收的录屏行为。逐项比对第 1 轮的八项意见、第 2 轮回应、正文、四阶段顺序和验收表。确认 `main`、`lightweight-version`、`v1.0.0` 指向 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`，工作树中的提案与交接改动属于文档。检查两个项目文件、WPF 启动与目录选择链路、基线测试入口、NuGet 7.0.1 的 x64 DLL 和 LICENSE，以及既有 CFR 验收标准。第 1 轮归档审核与本轮开始前的顶层审核文件 SHA-256 一致。 [第 2 轮提案](PROPOSAL.md) · [第 1 轮审核](VR-PKG-001/R1-REVIEW.md) · [采纳决定](DECISIONS.md)
- **本轮独立探针**运行在 Windows 10 Pro 22H2 x64 `19045.6456`、Framework 4.8.1（`Release=533325`）；项目当前 SDK 为 `10.0.404`。在 D 盘 NTFS 临时目录用 Framework x64 `csc.exe /platform:x64` 编译最小绑定探针，直接引用包内原始 `ScreenRecorderLib.dll`。探针读取相同 SHA-256 的缓存文件，持 `FileShare.Read` 调用 `Assembly.LoadFrom`，记录 `AssemblyLoad`、`AssemblyResolve.RequestingAssembly`、预加载 `Location`，最后经 `NoInlining` 方法读取静态引用的 `typeof(Recorder).Assembly`。通过独立进程分别检查空目录、同目录带官方 DLL 的副本及预先拒绝该副本的分支。另用受控数据文件检查 `MoveFileExW`，用两个标准 DPI 上下文常量检查 DPI 验收 API 的区分能力。探针覆盖装载和文件原语，录屏回归及 WPF 端到端结果仍待实施。

## 属实

| 第 1 轮意见 | 第 2 轮落点及判定 |
| --- | --- |
| `VR-PKG-001-R1-01` 坏缓存自愈 | **部分闭环。** 正文第 2 节和实施第 3 步已有独占临时写入、临时文件验哈希、缺失/坏缓存分支和异常处理。实测释放坏文件读句柄后，同目录替换成功。修复前句柄生命周期、覆盖所有共享缓存写者的锁和故障恢复口径仍需补齐。见 R2-03、R2-04。 [缓存流程](PROPOSAL.md#L47) |
| `VR-PKG-001-R1-02` 环境与迁移 API | **已落入方案。** 正文第 1、3.1 节补齐参考包、SDK 与已知 App/Tests API 缺口，第 2 步要求按原断言跑 `41/41` 与 `42/42`。复核 `Enum.Parse<T>`、尾索引、流写入、非泛型 `TaskCompletionSource` 及超时语义，无已知迁移项被删减。第 1 步仍需在无 Developer Pack 的环境确认参考包可独立构建。 [迁移清单](PROPOSAL.md#L69) · [测试入口](../tests/VideoRecord.Tests/Program.cs#L20) |
| `VR-PKG-001-R1-03` 防默认探测绕过 | **未闭环。** 主动预加载与 `Location` 核验已写入正文，但最终静态引用可绑定另一份 DLL，空目录解析也可能传空请求方。见 R2-01。 [入口与解析](PROPOSAL.md#L56) |
| `VR-PKG-001-R1-04` 缓存与原生搜索边界 | **部分闭环。** 已明确完整摘要、重解析点检查、读共享模式与同用户信任边界。目标路径和祖先目录的有效权限、锁范围及实际原生搜索规则仍需明确。见 R2-02 至 R2-04。 [信任边界](PROPOSAL.md#L39) |
| `VR-PKG-001-R1-05` 单文件与许可 | **部分闭环。** 白名单 EXE、同一解析输入、增量验证与内嵌包原始 LICENSE 已写入正文和验收。包内 LICENSE 的 SHA-256 为 `53050706F559F3D9526036DE5E795C514A8175A8C773FCA47881AA5E4410BD83`。无配置验证在回应表与第 1 步范围不一致，命令行许可查阅缺少可验证的输出方式。见 R2-06。 [打包与许可](PROPOSAL.md#L63) |
| `VR-PKG-001-R1-06` COM 与 DPI | **部分闭环。** COM 的 STA、父 HWND、vtable、释放与取消码已有定义，manifest 指定了正确的共享 GUID。目录结果及退化路径需明确，现有验收 API 不能区分 PerMonitor V1 和 V2。见 R2-05。 [COM 与 DPI 契约](PROPOSAL.md#L87) |
| `VR-PKG-001-R1-07` 支持范围 | **支持口径已落入方案。** 正文区分 Win10 1903 接口下限、本机已安装的 Framework 4.8.1 环境与原始 4.8、Windows 11、无 .NET 10 等待验证项。Win10 22H2 随系统版本实际为 4.8，当前机器已安装 4.8.1。修订「自带」字样，发布说明要把匹配的 x64 VC++ v14 和 Media Foundation（N/KN 的 Media Feature Pack）列为运行先决条件。 [提案支持口径](PROPOSAL.md#L32) · [微软系统与 Framework 版本表](https://learn.microsoft.com/en-us/dotnet/framework/install/on-windows-and-server) |
| `VR-PKG-001-R1-08` 验收与停止门槛 | **部分闭环。** 十进制字节红线、严格音视频解码、15 秒和 5 分钟 `±100 ms`、按钮及关窗收尾、双真实发布进程已写入。适用的 CFR 数字已有基线可引用，重叠启动及截断恢复的测试仍缺可区分的通过/失败条件。见 R2-07。 [验收表](PROPOSAL.md#L101) · [CFR 基线](../docs/DevelopmentPlan.md#L38) |

## 不成立或说重了

- **VR-PKG-001-R2-01｜第 1、3 步｜必须验证实际静态绑定。** 探针中，缓存预加载的 `FullName` 和 `Location` 均正确。EXE 同目录有一份字节完全相同的官方 DLL 时，随后静态引用加载了同目录副本，`ReferenceEquals` 为 `false`，对应探针退出 `23`。在空目录，解析请求方为 `null`，只接受入口程序集的策略使静态引用抛 `FileNotFoundException 0x80070002`（探针退出 `24`）。仅针对完整预期标识、已验证实例允许必要的空请求方后，同一探针绑定成功（退出 `0`）。独立跑拒绝同目录副本分支时，在装载前退出 `20`。**最小修正**是在任何产品类型绑定前拒绝默认探测范围内的外来同名 DLL，明确完整标识、允许的请求方（包括实测的空请求方场景）和启动时期的处理。第 1 步正负例都应检查实际产品静态引用返回的程序集实例，运行时记录额外同标识装载并及时终止。预加载后检查 `Location` 可留作其中一项。将普通 GUI 和 `--probe` 一并纳入最终验收。 [提案绑定流程](PROPOSAL.md#L56) · [CLR 绑定顺序](https://learn.microsoft.com/en-us/dotnet/framework/deployment/how-the-runtime-locates-assemblies) · [加载上下文与类型标识](https://learn.microsoft.com/en-us/dotnet/framework/deployment/best-practices-for-assembly-loading)
- **VR-PKG-001-R2-02｜第 1、3 步｜原生搜索配置仍不能兑现声明的信任边界。** `SetDllDirectory("")` 只移除当前工作目录的搜索项。EXE 所在目录和 `PATH` 仍可能参与搜索；直接换用 `LOAD_LIBRARY_SEARCH_DEFAULT_DIRS` 也仍包含应用目录和显式添加的目录。**最小修正**是第 1 步在候选策略中明确原生依赖允许从哪些受信目录解析，检查 Win32 调用返回值及错误，并核对真实模块路径。将 EXE 目录、进程工作目录和 `PATH` 分开验收，覆盖应用目录权限宽松的处理。用第 3、4 步确认策略下的 VC++、Media Foundation、WPF 和录制链路相容性。按故障阶段区分托管绑定失败、位数/映像错误和原生依赖丢失，单凭 `FileNotFoundException`、`BadImageFormatException` 或 `0x8007007E` 不能断定缺 VC++。 [Windows DLL 搜索顺序](https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-search-order) · [SetDefaultDllDirectories 搜索标志](https://learn.microsoft.com/en-us/windows/win32/api/libloaderapi/nf-libloaderapi-setdefaultdlldirectories)

## 遗漏

- **VR-PKG-001-R2-03｜第 3 步｜坏缓存的锁和句柄所有权需要写清。** `Local\` 命名互斥锁只在 Windows 会话内共享，同一账户的两个会话可能访问同一个 `%LOCALAPPDATA%` 缓存。当前名字只有摘要，无法表达用户和实际缓存路径边界。用数据文件实测，坏目标的 `FileShare.Read` 读句柄仍打开时，`MoveFileExW(MOVEFILE_REPLACE_EXISTING)` 返回 Win32 `5`，源与坏目标均保留；释放后替换成功且目标字节正确。**最小修正**是让所有共享同一规范缓存目录的写者持同一把锁，例如在受限缓存目录用独占锁文件，或使用按用户及路径区分且带权限的跨会话互斥对象。明确取得锁或接管后重查，替换前先释放本进程持有的坏目标读句柄，保留锁，再发布候选并重新以 `FileShare.Read` 打开最终目标。空缺发布、同名竞争、替换及回退都走最终打开、完整验哈希、加载的相同契约。对错误码 `5` 记录操作与上下文，给出有界失败或可靠回退。 [Windows 会话对象命名空间](https://learn.microsoft.com/en-us/windows/win32/termserv/kernel-object-namespaces) · [MoveFileExW](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-movefileexw)
- **VR-PKG-001-R2-04｜第 1、3 步｜路径检查需验证可写边界。** 正文只给 `%TEMP%` 回退明确写出了独占可写校验。位于用户 Profile 下、显示规范路径、没有 `ReparsePoint`，仍无法证明已有目录、目标文件或可替换它的祖先对其他非信任账户不可写。**最小修正**是对主缓存、TEMP 和占用回退目录执行同一套本地卷、目录链及有效权限校验，以真实打开对象确认归属；创建缓存时限制权限，拒绝可被非信任账户修改文件或重命名/替换相关路径组件的权限配置。若实测读句柄兼容即保持到装载完成，无法保持时明确能保证的目录边界，边界无法确认则终止。缓存键应写为完整 `256` 位摘要、`64` 个十六进制字符。第 3 步补测已有普通目录但权限过宽的拒绝。 [缓存目录规则](PROPOSAL.md#L42)
- **VR-PKG-001-R2-05｜第 2、4 步｜COM 路径和 PerMonitorV2 应单独断言。** 本机调用 `GetAwarenessFromDpiAwarenessContext`，V1 和 V2 均返回 `2`，`AreDpiAwarenessContextsEqual` 可区分。**最小修正**是以窗口 DPI 上下文与 `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2` 相等为通过条件，保留 100%/125% UI 和实录四边检查。COM 在 `Show` 成功后明确用 `GetResult` + `GetDisplayName(SIGDN_FILESYSPATH)` 返回单个实际路径；初始目录过期或 UNC 在后台探测后变慢时，按既有 `S3-05` 的响应约束验收，关注 STA 上 `SHCreateItemFromParsingName/SetFolder` 可能再次触达网络。明确仅初始目录失效时允许默认目录回退，其它失败按诊断处理。 [既有后台探测](../src/VideoRecord.App/ViewModels/MainViewModel.cs#L345) · [微软文件对话框示例](https://learn.microsoft.com/en-us/windows/win32/learnwin32/example--the-open-dialog-box) · [比较 DPI 上下文](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-aredpiawarenesscontextsequal)
- **VR-PKG-001-R2-06｜第 1、3、4 步｜统一无配置验证口径与许可输出。** 第 1 轮回应表把无 `.exe.config` 启动和实录都放在第 1 步，正文和顺序只安排探针启动及加载，完整实录在第 4 步。**最小修正**是三个位置统一，第 1 步用无配置 WPF 探针证明 BAML、窗口启动与真实消费方绑定，第 4 步仅复制最终 EXE 执行完整实录。白名单发布用新建或已核实为空的专用交付目录，校验恰好一个文件且名称正确，资源和摘要与当前发布配置及解析到的输入一致。许可界面读取包内原文。若保留 `--license`，定义 `WinExe` 下可复验的终端或重定向输出及退出码，保证查看许可无需先加载录制 DLL。 [发布流程](PROPOSAL.md#L63) · [阶段顺序](PROPOSAL.md#L144) · [项目输出类型](../src/VideoRecord.App/VideoRecord.App.csproj#L4) · [Windows 标准输出句柄](https://learn.microsoft.com/en-us/windows/console/getstdhandle)
- **VR-PKG-001-R2-07｜第 3、4 步｜验收需给出可复现的触发点与数字。** 「两个真实进程」「无破坏性残留」允许串行执行或两次未命中关键时机也通过。**最小修正**是控制双方确实在同一空缓存或预置坏缓存上重叠启动，留存各自 PID 和时间，分别断言正确装载、单一最终文件与完整摘要。在持锁并部分写入、发布后未加载两个代表性时点中断，定义下一次启动必须成功重新校验或恢复；明确正常/受控失败应清理自身临时文件，强杀残留不可被当成有效 DLL，如何清理由修订稿指定。第 3 步用「恰好一个指定文件」统一停止判据。第 4 步固定发布与检测命令并引用 CFR 数值，平均 `30±0.5 FPS`，至少 `95%` 帧间隔在 `28.3–38.3 ms`，最大间隔 `≤100 ms`；保留严格解码、15 秒和 5 分钟首尾分别 `±100 ms`、实际编码路径及原片。 [提案验收与停止门槛](PROPOSAL.md#L101) · [CFR 验收方法](../docs/DevelopmentPlan.md#L35)

## 顺序

1. **修订并复核后进入可行性关口。** 先把实际静态绑定、原生目录与缓存权限、无配置探针边界写成可运行的通过条件。用锁定 SDK 和参考包证明 x64 WPF/BAML，留存无 Developer Pack 环境证据。验证空目录实际消费方绑定成功及同目录外来 DLL 在装载前被拒绝，记录 `FileShare.Read` 与实际原生模块加载路径。任一关键原语失败，停在此关口。
2. **跑通目录版。** 按迁移清单保留编译和运行语义，完成 COM 和 manifest，目录版 Release x64 跑完 `41/41` 和 `42/42`，验证 `--probe`、提交错误码、目录交互及窗口 PMv2。必验行为失败或证据不足，停在目录版。
3. **制作并验证单 EXE。** 依据原样内嵌和 GZip 结果定稿，验证白名单、许可、增量生成与最终程序集绑定。用同步双进程和中断用例验证缓存修复、权限与路径拒绝和可诊断失败。最终目录必须恰好一个指定 EXE、低于 `10,000,000` 字节且实际加载通过已定义的信任边界。
4. **最终实录与 CRDocs 送审。** 仅复制最终 EXE，执行完整音画、目录交互与收尾验收，留存产物与测试证据。仅在全部必验项通过后执行 Git 门禁并送审。

## 未核实

- 完整 `net48` WPF 迁移、无 `.exe.config` 的最终发布物、界面与命令行许可展示、真正双发布进程和多会话下的协调、原生模块搜索策略与实际硬编/软编回归仍待验证。本轮实测覆盖了托管绑定、文件替换和 DPI API 区分，未生成或验收轻量产品 EXE。
- 无 Developer Pack 构建机、原始 Framework 4.8、无 .NET 10 的运行主机、Win10 1903、Windows 11 x64 以及缺 VC++ 或 Media Foundation 的负例仍待取证。原有实录基线及延期项作为对照保留。 [延期清单](../CRDocs/DEFERRED.md)

## 结论

**`CHANGES_REQUESTED`。** 第 2 轮已补齐迁移清单、体积红线和四阶段框架。实际静态绑定偏离已校验缓存的行为已复现，原生搜索与跨进程缓存信任边界仍存在待定设计。当前稿不能作为可行性关口及后续实施的启动依据。交回 `Antigravity（提案方）` 保存第 2 轮材料，按 `VR-PKG-001-R2-01` 至 `VR-PKG-001-R2-07` 修订正文、顺序和验收，进入第 3 轮。按交接规则，第 3 轮结论为 `CONVERGED` 或 `BLOCKED`。 [交接规则](README.md)
