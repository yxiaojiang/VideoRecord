# 当前活跃计划（VideoRecord）

> 只列当前活跃事项。`VR-PKG-001` 完整四步实施与验收见 [轻量化开发计划](../docs/LightweightPlan.md)，已采纳决定见 [PlanDocs/DECISIONS.md](../PlanDocs/DECISIONS.md)。

- **活跃任务**：`VR-PKG-001`（轻量化单文件版本，目标 `< 10,000,000` 字节，`net48` x64 WPF，工作分支 `lightweight-version`，审核等级 **`L1 轻量级`**）。
- **当前进度**：方案已完成第 3 轮终审并采纳归档，待按四步顺序启动实施：
  1. **第 1 步**：`net48` x64 WPF 无 `.exe.config` + 允许空请求方 `AssemblyResolve` 可行性验证关口；
  2. **第 2 步**：目录版迁移（API + COM `IFileOpenDialog` + `PerMonitorV2` 清单）与 `41/41`、`42/42` 全量回归；
  3. **第 3 步**：单 EXE 打包闭环（白名单单文件、MIT 许可弹窗、坏缓存 `MoveFileExW` + 二次 SHA-256 校验自愈）；
  4. **第 4 步**：独立空目录完整实录验收与 `CRDocs`（`L1` 尺度）送审。
