# SessionBrief — VideoRecord

- **更新日期**　2026-12-10
- **当前目标**　`VR-PKG-001`（轻量化单文件版本，`Review Tier: L1 轻量级`）已在 `PlanDocs` 完成第 3 轮独立终审（`CONVERGED (L1)`）并由用户采纳归档；`main` 分支已打标签 `v1.0.0` 保留 `.NET 10` MVP 基线，当前工作分支为 `lightweight-version`，准备按四步计划启动开发。 [轻量化开发计划](../docs/LightweightPlan.md) · [采纳决定](../PlanDocs/DECISIONS.md) · [当前活跃计划](Plan.md)

## 基线现状（v1.0.0 / main）

`VR-CORE-001` 首期 MVP 已完成开发、实录验证与打包交付（`main` 标签 `v1.0.0`，提交 `a733f9cf`）。当前基线为 `.NET 10` WPF x64 应用，固定 `ScreenRecorderLib 7.0.1`，默认采用 `WindowsGraphicsCapture` 录制主屏与系统默认播放端点回环音频（不含麦克风），输出 H.264 / AAC 分段 MP4（30 FPS CFR，默认开启硬编）。状态机、同目录无覆盖原子提交、关窗/停录共享收尾均已通过 `41/41` 默认回归与 `42/42` 含实录回归。单文件自包含 EXE（`publish/VideoRecord-SingleFile/VideoRecord.App.exe`）体积为 62.30 MiB（`65,330,363` 字节），其中约 60 MB 为自包含 `.NET 10` 运行时与 WPF 框架。 [录制模块](contexts/recording.md)

## 本阶段方案与核心约束（VR-PKG-001 / L1 轻量级）

- **目标与路线**：在 `lightweight-version` 分支将 `VideoRecord.App` 与 `VideoRecord.Tests` 迁移至 `net48`（.NET Framework 4.8 WPF，x64），锁定 `.NET SDK 10.0.404`、`Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3`（`PrivateAssets="all"`）与 `<LangVersion>12.0</LangVersion>`，沿用 `ScreenRecorderLib 7.0.1`（底层本身基于 `.NETFramework,Version=v4.8` 编译）。最终白名单交付单一 `publish/VideoRecord-Lightweight/VideoRecord.App.exe`，严格满足十进制 `Length < 10,000,000` 字节，无伴随 `.dll`/`.pdb`/`.xml`/`.json`/`.exe.config`。
- **关键技术落点**：
  1. 自定义 `[STAThread]` 入口先注册 `AssemblyResolve`（显式允许 `RequestingAssembly == null`），经禁止内联方法启动 WPF；缓存落盘 `%LOCALAPPDATA%\VideoRecord\runtime\x64\<64位SHA-256>\ScreenRecorderLib.dll`（不可用回退 `%TEMP%`）；坏缓存先关闭读句柄再以 `MoveFileExW(..., MOVEFILE_REPLACE_EXISTING)` 原子替换，按 `VR-PKG-001-R3-01` 确认替换成功并对新目标二次完成完整 SHA-256 校验后再 `LoadFrom`。
  2. 以零第三方依赖的 Windows 原生 COM `IFileOpenDialog`（`FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM`、`GetResult` + `SIGDN_FILESYSPATH`）替代 `.NET 8` 新增的 `OpenFolderDialog`；嵌入 `app.manifest` 声明 `PerMonitorV2` 并以 `AreDpiAwarenessContextsEqual` 验收；在主界面内置「许可信息」弹窗查阅 `ScreenRecorderLib` MIT 原文。
  3. 协作规则已升级为 `L1 轻量级 / L2 中等级 / L3 高级` 三段式审核制度（`PlanDocs` 与 `CRDocs` 均已更新）。本项目按 **`L1 轻量级`** 执行，不追求极端安全攻防（目录 ACL 遍历、重解析点、跨会话锁、DLL 路径对抗、强杀注入矩阵）。
- **未决假设与延期项**：原始 `.NET Framework 4.8`（非 4.8.1）、无 `.NET 10` 纯净主机、Win10 1903、Win11 x64 与缺 VC++ / Media Feature Pack 负例环境保留为未决假设；既有 `DEF-001` 至 `DEF-004` 继续见 [延期清单](../CRDocs/DEFERRED.md)。
