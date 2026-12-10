# VR-PKG-001 第 3 轮独立终审

- **Topic ID**　`VR-PKG-001`
- **Round**　`第 3 轮`
- **Review Tier**　`L1（轻量级）`
- **Reviewer**　`Codex（审核方）`
- **Date**　2026-12-10

## 本轮核对了什么

- 以用户指定的 L1 为尺度，核对单文件 EXE 严格小于 `10,000,000` 字节、正常启动与录屏功能保留。比对第 2 轮归档、第 3 轮正文、四步顺序、验收表和逐条回应。复查两个项目文件、`App.OnStartup` 与目录选择链路、测试入口、基线 CFR 门槛和 NuGet 缓存。`lightweight-version`、`main` 与附注标签 `v1.0.0` 的提交均为 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`，基线单文件仍为 `65,330,363` 字节。 [L1 规则](README.md) · [本轮提案](PROPOSAL.md) · [上一轮审核](VR-PKG-001/R2-REVIEW.md) · [采纳决定](DECISIONS.md)
- 本机 Windows 10 Pro 22H2 x64 `19045.6456`，已安装 Framework 4.8.1，当前 SDK 为 `10.0.404`。本轮在临时目录重跑 x64 CLR 4 静态绑定探针，去掉主动预加载，仅注册解析器，按程序集简名返回经 SHA-256 校验的原始包 DLL。EXE 目录只有探针 EXE。另用临时数据文件验证 `MoveFileExW` 的目标缺失与坏目标替换分支，并复算包 DLL 和 LICENSE 摘要。WPF 应用入口和真实录屏留待提案规定的关口验证。

## 属实

| 核对项 | 终审结果 |
| --- | --- |
| **静态绑定与空请求方** | 正文先注册 `AssemblyResolve`，再经禁止内联的方法进入应用，同时允许空请求方。独立探针实测 `RequestingAssembly=null`，`typeof(Recorder).Assembly` 绑定到缓存路径，进程退出 `0`。第 1 步明确要求用无配置的 WPF 探针验证真实静态消费方。 [入口与解析](PROPOSAL.md#L45) · [CLR 程序集解析](https://learn.microsoft.com/en-us/dotnet/standard/assembly/resolve-loads) |
| **关闭读句柄后替换坏缓存** | 正文先释放自己的校验读句柄，关闭临时写入流，再同目录调用 `MoveFileExW(MOVEFILE_REPLACE_EXISTING)`。本轮实测目标缺失和存在坏文件两种情况均成功，临时文件名消失，目标取得新字节。第 3 步要求冷启动、热复用和预置坏缓存后三项实查。 [缓存流程](PROPOSAL.md#L48) · [MoveFileExW](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-movefileexw) |
| **COM 与 PMv2** | COM 保留 UI STA、主窗 HWND、后台目录探测、取消语义和资源释放；成功后取 `SIGDN_FILESYSPATH`，仅初始目录失效可回退。PMv2 以窗口 DPI 上下文与 V2 常量直接比对，能区分上一轮确认的 V1/V2 差异。界面清晰度与 125% 实录四边单独检查。 [COM 与 DPI](PROPOSAL.md#L70) · [既有后台探测](../src/VideoRecord.App/ViewModels/MainViewModel.cs#L345) · [DPI 上下文比较](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-aredpiawarenesscontextsequal) |
| **无配置、单 EXE、MIT** | 正文、顺序和回应一致。第 1 步验证无 `.exe.config` 的 WPF 探针和实际绑定，第 3 步交付目录只允许一个指定 EXE，第 4 步仅复制该 EXE 完成实录。界面展示 NuGet 包内 LICENSE 完整原文，验收从单 EXE 打开许可入口。原始许可摘要复算与提案一致。 [白名单与许可](PROPOSAL.md#L40) · [四步顺序](PROPOSAL.md#L102) |
| **迁移与录屏验收** | 保留 `net48` 参考包、已知 API 迁移、目录版 `41/41` 与 `42/42`。单 EXE 要求显式映射音视频的 `ffmpeg -xerror` 解码退出 `0`、硬/软编留证、H.264/AAC、平均 `30±0.5 FPS`、至少 `95%` 帧间隔在 `28.3–38.3 ms`、最大 `≤100 ms`，以及 15 秒与 5 分钟校准样本首尾分别在 `±100 ms` 内。系统音、近静音、麦克风串音及关窗收尾都保留。 [验收表](PROPOSAL.md#L75) · [CFR 基线](../docs/DevelopmentPlan.md#L38) · [实录测试入口](../tests/VideoRecord.Tests/Program.cs#L20) |

## 不成立或说重了

- 未发现会阻断正常使用路径的关键事实错误。约 `0.6–1.5 MB` 属估算，既有诊断产物只证明体积可行性。最终发布以实际字节数、SHA-256 及目录枚举为准。 [体积口径](PROPOSAL.md#L75)

## 遗漏

- **VR-PKG-001-R3-01｜第 3 步，实施说明。** 坏缓存分支末尾直接写了 `LoadFrom`，后文承诺只加载通过摘要检查的文件。实施时先确认 `MoveFileExW` 返回成功，再用完整 SHA-256 验证新落盘目标并加载。失败沿既有清理与提示路径退出。此处沿用现有完整性要求，可在第 3 步的冷启动与坏缓存验证中一并验收。 [缓存流程](PROPOSAL.md#L48) · [MoveFileExW 返回值](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-movefileexw)

## 顺序

不改。第 1 步先证无配置 WPF、BAML 和静态绑定，第 2 步完成目录版迁移与回归，第 3 步验证最终单文件、许可与正常缓存行为，第 4 步在独立空目录做完整实录，必验项通过后交 CRDocs。 [实施顺序](PROPOSAL.md#L102)

## 未核实

- 无配置的 WPF 产品入口、完整 `net48` 回归、真实 COM 交互和窗口 PMv2、最终 EXE 字节数与完整实录均待实施取证。原始 Framework 4.8、无 .NET 10 桌面运行时的主机、Windows 11 和 Windows 10 1903 仍是待验证环境。 [未核实清单](PROPOSAL.md#L94)

## 结论

**`CONVERGED`（L1）。** 方案具备启动第 1 步可行性验证的条件，交由用户决定是否采纳。可行性关口通过后才进入目录版迁移。按 L1 约定，目录 ACL、重解析点、跨会话锁、DLL 路径对抗及强杀注入不列为本次通过条件。 [状态与采纳规则](README.md)
