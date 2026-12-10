# ProjectMemory — VideoRecord

> 记录跨模块长期有效的稳定架构、接口与约束。

## 技术栈与边界

- 轻量分支的应用与测试使用 `net48` x64 WPF、C# `12.0`、SDK `10.0.404` 及 Framework 参考程序集包 `1.0.3`，固定 ScreenRecorderLib 7.0.1。`main` 的 `v1.0.0` 保留 .NET 10 MVP 基线。
- 目录版通过常规解决方案构建，轻量版从应用工程的 `PublishLightweight` 目标输出唯一 EXE，严格小于 `10,000,000` 字节。轻量入口先注册绑定回调，库缓存以完整 SHA-256 定位。关闭读写句柄后原子替换，成功并再次核验落盘目标的完整 SHA-256 后才加载。许可证原文嵌入资源。
- WPF 窗口清单声明 PerMonitorV2，选择输出目录使用原生 `IFileOpenDialog`，由视图模型异步探测初始路径。运行环境依赖系统 .NET Framework 4.8 及以上、匹配的 x64 VC++ 运行库和系统 Media Foundation。
- 录制服务采集当前主屏和开始时的默认系统播放端点，输出 H.264/AAC MP4，目标 30 FPS。服务独占 Recorder 与会话资源。窗口和视图模型消费服务状态，关窗与按钮停录共用异步收尾。旧会话完成清理后才允许再次录制。
- 文件采用同目录临时独占与无覆盖提交。强制退出或无成功回调的文件不得标为正式完成。方案、代码交接和执行入口见 [采纳决定](../PlanDocs/DECISIONS.md)、[CRDocs](../CRDocs/README.md) 与 [当前计划](Plan.md)。
