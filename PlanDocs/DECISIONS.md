# 已采纳的计划决定

> 仅在用户明确采纳后，由指定收口方追加记录，包含日期、话题编号、决定、顺序、未决假设与定稿路径。

## 2026-12-08　VR-CORE-001

- 用户在第 3 轮终审后明确采纳。MVP 采用 C#、.NET 10 WPF、x64 和固定版 ScreenRecorderLib 7.0.1。首期支持主屏全屏、仅默认系统播放端点回环、目标 30 FPS、H.264/AAC MP4。
- 先准备检测工具并完成可复核的最小实录，然后依次实现录制服务、WPF 窗口与最终验收。容器、帧率模式和码率配置在通过实录门槛后定稿。相关提交走 CRDocs。
- 停录等待与释放走同一次后台清理流程。15 秒为 UI 提示阈值。正式文件须有有效成功回调并完成释放，使用同目录无覆盖移动。无回调、释放延迟和文件提交失败的行为按详细设计执行。
- 未决假设包括 Windows 11 x64 正式支持、实际录制与设备边界、播放器兼容性、帧率及编码表现、故障收尾与双实例。第 1 步以本机 Windows 10 22H2 x64 验证启动条件，Windows 11 结果另行补测。
- 定稿 [详细设计](../docs/Design.md) · [开发计划](../docs/DevelopmentPlan.md) · [第 3 轮提案](VR-CORE-001/R3-PROPOSAL.md) · [第 3 轮终审](VR-CORE-001/R3-REVIEW.md) · [收口状态](VR-CORE-001/R3-STATUS.md)。

## 2026-12-10　VR-PKG-001（L1 轻量级）

- 用户在第 3 轮独立终审（`CONVERGED (L1)`）后明确采纳。在 `main` 保留 `v1.0.0`（.NET 10 基线）标签，于 `lightweight-version` 分支将项目迁移至 `net48`（.NET Framework 4.8 WPF，x64），锁定 `.NET SDK 10.0.404`、`Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3` 与 `ScreenRecorderLib 7.0.1`，消除自包含运行时体积，最终交付严格 `< 10,000,000` 字节的单文件 `VideoRecord.App.exe` 且保持既有录屏功能无回归。
- 实施顺序分四步：第 1 步先过可行性验证（无 `.exe.config` 的 `net48` x64 WPF 探针、BAML 生成与允许空请求方的 `AssemblyResolve` 静态绑定）；第 2 步完成 `App` 与 `Tests` 全量 API 迁移、COM `IFileOpenDialog`、`PerMonitorV2` 清单并跑通目录版 `41/41` 与 `42/42` 回归；第 3 步实现单 EXE 打包闭环（对比原样内嵌与 GZip 定稿、白名单单文件输出、界面 MIT 许可弹窗、释放读句柄后 `MoveFileExW` 坏缓存自愈且按 `VR-PKG-001-R3-01` 确认替换成功并二次校验完整 SHA-256 后再加载）；第 4 步仅复制单 EXE 到独立空目录完成硬/软编实录、严格解码、CFR、15 秒与 5 分钟同步及关窗无残留验收，通过后走 `CRDocs`（`L1` 尺度）送审。
- 按 `L1 轻量级` 约定，目录 ACL 遍历、重解析点校验、跨会话内核锁、DLL 搜索路径对抗与双进程强杀时点注入不列为本次必验条件。
- 未决假设包括原始 `.NET Framework 4.8`（非 4.8.1）、无 `.NET 10` 桌面运行时纯净主机、Windows 10 1903、Windows 11 x64 以及缺 x64 VC++ / Media Feature Pack 负例环境；既有 `DEF-001` 至 `DEF-004` 继续按延期清单跟踪。
- 定稿 [轻量化开发计划](../docs/LightweightPlan.md) · [第 3 轮提案](VR-PKG-001/R3-PROPOSAL.md) · [第 3 轮终审](VR-PKG-001/R3-REVIEW.md) · [收口状态](VR-PKG-001/R3-STATUS.md)。
