# 当前任务 — VR-PKG-001

- **状态**　`APPROVED`
- **Review Tier: L1（轻量级）**
- **日期与分支**　2026-12-10，`lightweight-version`，审核工作树基于 `bfd3b5a65f6a0f34dec066c9ff53299c605bad3c`。`main` 与 `v1.0.0` 均为 `a733f9cfcb642127f7cdd37ae51eec037c4e965c`。
- **通过范围**　`net48` x64 WPF 目录版、COM 选目录与 PMv2、单 EXE 交付与内嵌 MIT 许可、缓存替换和空目录实录。
- **审核结论**　L1 独立审核通过，P0/P1/P2 均为 0。`VR-PKG-001-R3-01` 已关闭。独立构建成功，默认 `41/41`、含实录 `42/42`。唯一送审 EXE 为 `1,291,264` 字节，SHA-256 为 `EB291F4DEBA006AD8E99EC017554D18BEED3A3306AAEAB0ACC2127A1FBCAEF0D`，与实录启动副本一致。严格解码、CFR、四边画面、首尾同步与同期麦克风对照通过。
- **证据边界**　实测环境为 Windows 10 Pro 22H2 x64 与 Framework 4.8.1。原始 Framework 4.8、无 .NET 10 的纯净主机、Windows 10 1903、Windows 11、缺运行组件和产品临时目录回退仍待实机验证。 [独立审核](REVIEW.md) · [既有延期项](../../DEFERRED.md)
- **下一步**　本轮审核收口，交付依据为本次实测的产物摘要及 [实施记录](IMPLEMENTATION.md)。

| 轮次 | 执行材料 | 独立审核 |
| --- | --- | --- |
| 第 1 轮 | [实施与自测证据](IMPLEMENTATION.md) | [APPROVED（L1）](REVIEW.md) |

历史任务见 [归档总索引](../INDEX.md)。
