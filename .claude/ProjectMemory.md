# ProjectMemory — VideoRecord

> 记录跨模块长期有效的稳定架构、接口与约束。

## 技术栈与边界

- 项目为单工程 C# WPF 应用，目标 `net10.0-windows` 和 x64，固定 ScreenRecorderLib 7.0.1。MVP 采集当前主屏和开始时的默认系统播放端点，输出 H.264/AAC MP4，目标 30 FPS。
- 录制服务独占 Recorder 与会话资源。窗口与录制视图模型消费服务状态，关窗和按钮停录共用同一异步收尾。旧会话完成清理后才允许再次录制。
- 文件采用同目录临时占用及无覆盖提交。强制退出或无成功回调的文件不得标为正式完成。播放器、帧率模式和码率由最小实录结果定稿。
- 方案、代码交接和执行入口分别见 [采纳决定](../PlanDocs/DECISIONS.md)、[CRDocs](../CRDocs/README.md) 与 [当前计划](Plan.md)。
