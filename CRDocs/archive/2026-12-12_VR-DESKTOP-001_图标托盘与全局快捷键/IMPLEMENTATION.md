# 实施与自测记录（IMPLEMENTATION）

## 第 1 轮　VR-DESKTOP-001 桌面集成（2026-12-10）

- **等级与基线**　`L1（轻量级）`，`lightweight-version` 工作树基于 `f3c8257`。 [实施方案](../../../PlanDocs/VR-DESKTOP-001/R1-PROPOSAL.md)
- **图标**　ICO 含 16、20、24、32、40、48、64、128、256 像素九个尺寸。同一资源作为 Windows EXE 图标、主窗及任务栏图标、界面状态区图标和通知区域图标。2026-12-12 用户选定 A「极简取景」，详见本轮更新记录。 [ICO](../../../src/VideoRecord.App/Assets/VideoRecord.ico)
- **托盘**　普通主窗口关闭时拦截 Closing 并排队隐藏。双击图标或右键选择「打开 VideoRecord」恢复。右键「退出 VideoRecord」走既有按会话关窗和停录收尾。真实退出移除托盘图标并注销快捷键。探针沿用自动退出。
- **快捷键**　主窗口通过 Raw Input 接收后台键盘消息，只维护组合键按下状态。Ctrl、R 与 C 同时按下触发一次，长按重复消息不会重复切换，前台应用继续收到原按键。启停与现有按钮共享调用及状态门禁。 [窗口协调](../../../src/VideoRecord.App/MainWindow.xaml.cs) · [托盘](../../../src/VideoRecord.App/DesktopIntegration.cs) · [快捷键](../../../src/VideoRecord.App/RecordingShortcut.cs)

### 构建与运行证据

- 使用 SDK `10.0.404` 执行 `dotnet build VideoRecord.sln -c Release -p:Platform=x64`，零警告、零错误。默认回归 `41/41`，含实录 `42/42`。 [构建](../../../artifacts/vr-desktop-001/build.log) · [默认回归](../../../artifacts/vr-desktop-001/default.log) · [含实录回归](../../../artifacts/vr-desktop-001/real.log)
- 2026-12-10 初版使用 `PublishLightweight` 执行 Release x64 发布。目录只有 `VideoRecord.App.exe`，`2,037,760` 字节，严格低于 `10,000,000` 字节。SHA-256 为 `1AB745F214274ADD701654C2D274D626FE2FB4B09761008B3265B9AF376E789D`。 [发布](../../../artifacts/vr-desktop-001/publish.log) · [初版实测副本](../../../artifacts/vr-desktop-001/shell-d7223b68/launch/VideoRecord.App.exe)
- Windows 10 22H2 x64 与 Framework 4.8.1。仅复制送审 EXE 到空目录，检查主窗口大小图标句柄、EXE 图标提取和通知溢出区图标。触发窗口关闭后进程存活，通过 Explorer 的实际托盘右键菜单恢复主窗。令测试窗保持前台，发送 `Ctrl+R` 或 `Ctrl+C` 时没有录制。同时按下三键后开始，模拟 C 键长按消息期间继续录制，再次按下三键后完成保存。在第二次录制中关闭窗口仍保持录制，托盘右键退出后确认第二条 MP4 完成提交，进程退出码为零。两个样本均通过 FFmpeg 视频与音频轨道严格解码。 [桌面实测](../../../artifacts/vr-desktop-001/desktop.log) · [程序实录日志](../../../artifacts/vr-desktop-001/shell-d7223b68/app.log)
- 同一 EXE 另从空目录运行 `--probe`，自动退出码为零，H.264/AAC 原片严格解码通过。 [探针日志](../../../artifacts/vr-desktop-001/probe-1ce6b858/probe.log)
- 工作树与暂存区空白检查通过。主视图模型为 1009 行，触发既有 1000 行维护预警，手写源码均低于 1500 行硬上限。

### 证据边界

测试使用本机 Windows 10 与单交互实例。Windows 11、原始 Framework 4.8 等环境边界与既有延期项沿用前一轮记录。打包产物和本机实录证据位于 Git 忽略目录。 [轻量基线归档](../2026-12-10_VR-PKG-001_轻量单文件交付/INDEX.md) · [延期清单](../../DEFERRED.md)

### 2026-12-12 图标定稿与重打包

- 按用户选择替换共用 ICO 为 A「极简取景」。空目录启动后，比对 EXE 提取图标和 Windows 实际显示的窗口左上角、应用状态区、任务栏及托盘图标。点关闭后隐藏，通过托盘右键菜单正常退出，退出码 `0`。 [实机图标](../../../artifacts/vr-desktop-icon-a/windows-preview.png) · [验证日志](../../../artifacts/vr-desktop-icon-a/desktop.log)
- Release x64 构建零警告、零错误，默认回归 `41/41`。唯一发布 EXE 为 `2,037,760` 字节，SHA-256 为 `C67CE1B253B82052DC5DECC005D7D1D2F3AF835711D38080E109B15FAEA3A034`，与空目录启动副本一致。 [发布日志](../../../artifacts/vr-desktop-icon-a/publish.log) · [回归日志](../../../artifacts/vr-desktop-icon-a/default.log) · [当前产物](../../../publish/VideoRecord-Lightweight/VideoRecord.App.exe)
