using System.IO;
using System.Text;
using System.Windows.Threading;
using VideoRecord.App;
using VideoRecord.App.Models;
using VideoRecord.App.Services;
using VideoRecord.App.ViewModels;

namespace VideoRecord.Tests;

/// <summary>
/// 可控假计时器，用于确定性验证录制时长刷新与退出停止/退订行为。
/// 职责：替代 WPF DispatcherTimer，在单测中手动触发 Tick 并断言运行与释放状态。
/// 依赖：实现 IUiTimer。
/// 生命周期边界：由单个测试用例创建与释放。
/// </summary>
internal sealed class FakeUiTimer : IUiTimer
{
    public bool IsRunning { get; private set; }
    public bool IsDisposed { get; private set; }
    public int StartCount { get; private set; }
    public int StopCount { get; private set; }

    public event EventHandler? Tick;

    public void Start()
    {
        IsRunning = true;
        StartCount++;
    }

    public void Stop()
    {
        IsRunning = false;
        StopCount++;
    }

    public void RaiseTick()
    {
        if (IsRunning && !IsDisposed)
        {
            Tick?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose()
    {
        IsRunning = false;
        IsDisposed = true;
        Tick = null;
    }
}

/// <summary>
/// 可控窗口交互宿主桩，用于验证目录选择、打开路径、重复关窗弹窗、继续等待、确认强退与自动关窗。
/// 职责：记录所有交互调用并按预设委托返回目录或强退确认结果，避免测试弹出阻塞窗口或终止测试进程。
/// 依赖：实现 IWindowInteractionHost。
/// 生命周期边界：由单个测试用例创建与检查。
/// </summary>
internal sealed class FakeWindowInteractionHost : IWindowInteractionHost
{
    public string? FolderToPick { get; set; }
    public Func<string, string, bool>? OnConfirmForceExit { get; set; }
    public Action? OnRequestWindowClose { get; set; }
    public Action<string>? OnOpenDirectory { get; set; }
    public Action<string>? OnOpenFileLocation { get; set; }

    public List<string> OpenedDirectories { get; } = new();
    public List<string> OpenedFileLocations { get; } = new();
    public List<(string PhaseTitle, string DetailMessage)> ForceExitPrompts { get; } = new();
    public int RequestWindowCloseCount { get; private set; }
    public bool ForceExitCalled { get; private set; }
    public int? ForceExitCode { get; private set; }

    public string? PickFolder(string initialDirectory) => FolderToPick;

    public void OpenDirectory(string directoryPath)
    {
        OnOpenDirectory?.Invoke(directoryPath);
        lock (OpenedDirectories)
        {
            OpenedDirectories.Add(directoryPath);
        }
    }

    public void OpenFileLocation(string filePath)
    {
        OnOpenFileLocation?.Invoke(filePath);
        lock (OpenedFileLocations)
        {
            OpenedFileLocations.Add(filePath);
        }
    }

    public bool ConfirmForceExit(string phaseTitle, string detailMessage)
    {
        ForceExitPrompts.Add((phaseTitle, detailMessage));
        return OnConfirmForceExit?.Invoke(phaseTitle, detailMessage) ?? false;
    }

    public void RequestWindowClose()
    {
        RequestWindowCloseCount++;
        OnRequestWindowClose?.Invoke();
    }

    public void ForceExitProcess(int exitCode)
    {
        ForceExitCalled = true;
        ForceExitCode = exitCode;
    }
}

/// <summary>
/// VR-CORE-001 第 3 步（WPF 界面与关窗）回归测试集。
/// 职责：验证第 3 步交互、关窗共享收尾及 S3-01 至 S3-05 专项回归（真实 WPF Closing 弹窗重入、跨会话停录归属、
///       释放重试状态与二次失败保护、零字节删除后空路径清除，以及慢文件系统不阻塞 Dispatcher）。
/// 依赖：依赖 MainViewModel、MainWindow、ScreenRecordingService 与 FakeRecorderBackendFactory。
/// 生命周期边界：由 VideoRecord.Tests.Program 依次调度执行。
/// </summary>
internal static class Step3UiAndCloseTests
{
    private static readonly byte[] SamplePayload = Encoding.ASCII.GetBytes("FAKE-MP4-STEP3-PAYLOAD");

    public static IReadOnlyList<(string Name, Func<Func<string, string>, Task> Action)> GetAll()
    {
        return new (string, Func<Func<string, string>, Task>)[]
        {
            ("T29_Step3_StartStopTimerDirectoryAndSavedPath", T29_Step3_StartStopTimerDirectoryAndSavedPath),
            ("T30_Step3_ErrorShowsReasonAndAccessiblePath_AndUnreleasedBlocksStart", T30_Step3_ErrorShowsReasonAndAccessiblePath_AndUnreleasedBlocksStart),
            ("T31_Step3_ButtonStopAndCloseShareSingleCleanup", T31_Step3_ButtonStopAndCloseShareSingleCleanup),
            ("T32_Step3_CloseDuringStarting_AndSlowStartupDuplicateCloseWaitOrForceExit", T32_Step3_CloseDuringStarting_AndSlowStartupDuplicateCloseWaitOrForceExit),
            ("T33_Step3_15sHint_CleanupDelay_DuplicateCloseContinueWaitingAndForceExit", T33_Step3_15sHint_CleanupDelay_DuplicateCloseContinueWaitingAndForceExit),
            ("T34_Step3_RealWpfMainWindow_BindingAndCleanExitTeardown", T34_Step3_RealWpfMainWindow_BindingAndCleanExitTeardown),
            ("T35_S3_01_RealWpfClosingModalDialog_CleanupCompletesDuringWait_SingleClosedNoReentrancy", T35_S3_01_RealWpfClosingModalDialog_CleanupCompletesDuringWait_SingleClosedNoReentrancy),
            ("T36_S3_02_CrossSessionStopTaskAndLateResult_DoesNotBypassNewSessionClose", T36_S3_02_CrossSessionStopTaskAndLateResult_DoesNotBypassNewSessionClose),
            ("T37_S3_03_RetryRelease_ClosePendingDuplicatePromptAndReFailureProtection", T37_S3_03_RetryRelease_ClosePendingDuplicatePromptAndReFailureProtection),
            ("T38_S3_04_ZeroByteTempDeletedAfterRetry_ClearsAccessibleFilePathAndKeepsError", T38_S3_04_ZeroByteTempDeletedAfterRetry_ClearsAccessibleFilePathAndKeepsError),
            ("T39_S3_05_SlowFilesystemOpenDirectoryAndFile_DoesNotBlockDispatcherStopOrClose", T39_S3_05_SlowFilesystemOpenDirectoryAndFile_DoesNotBlockDispatcherStopOrClose)
        };
    }

    private static FakeRecorderBackendFactory CreateAutoFactory(
        bool autoConfirmStart = true,
        bool autoCompleteOnStop = true,
        bool writePayload = true,
        Action<FakeRecorderInstance>? onDispose = null,
        Action? onBeforeValidate = null)
    {
        var factory = new FakeRecorderBackendFactory();
        if (onBeforeValidate is not null)
        {
            factory.ValidateDevicesHandler = _ =>
            {
                onBeforeValidate();
                return new ResolvedCaptureDevices(@"\\.\DISPLAY1", "Default Loopback", "loopback-001");
            };
        }

        factory.CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
            onRecord: (inst, _, _) =>
            {
                if (writePayload)
                {
                    inst.WritePayloadBytes(SamplePayload);
                }
                if (autoConfirmStart)
                {
                    _ = Task.Run(() => inst.EmitStatus(BackendRecorderStatus.Recording));
                }
            },
            onStop: inst =>
            {
                if (autoCompleteOnStop)
                {
                    _ = Task.Run(() => inst.EmitCompleted(inst.LastOutputPath ?? string.Empty));
                }
            },
            onDispose: onDispose);

        return factory;
    }

    private static async Task T29_Step3_StartStopTimerDirectoryAndSavedPath(Func<string, string> createCaseDir)
    {
        string initialDir = createCaseDir("T29_Initial");
        string pickedDir = createCaseDir("T29_Picked");
        var factory = CreateAutoFactory();
        var service = new ScreenRecordingService(
            backendFactory: factory,
            options: new ScreenRecordingServiceOptions
            {
                LocalNowProvider = () => new DateTime(2026, 12, 9, 11, 20, 0)
            });
        var timer = new FakeUiTimer();
        var host = new FakeWindowInteractionHost { FolderToPick = pickedDir };

        DateTimeOffset fakeUtc = new(2026, 12, 9, 3, 20, 0, TimeSpan.Zero);
        using var vm = new MainViewModel(service, timer, host, initialDir, () => fakeUtc);

        Assert(vm.CanStart && !vm.CanStop && vm.CanSelectDirectory, "空闲态按钮初始状态不符");
        Assert(vm.ElapsedDisplay == "00:00:00", "初始计时应为 00:00:00");

        Assert(await vm.SelectOutputDirectoryAsync(), "空闲态应允许选择保存目录");
        Assert(vm.OutputDirectory == pickedDir, $"保存目录应更新为 {pickedDir}");
        Assert(await vm.OpenOutputDirectoryAsync() && host.OpenedDirectories.Contains(pickedDir), "打开目录应调用宿主");

        var startResult = await vm.StartRecordingAsync();
        Assert(startResult.Succeeded, $"启动失败：{startResult.ErrorMessage}");
        Assert(vm.CurrentState == RecordingState.Recording, "应处于录制中");
        Assert(!vm.CanStart && vm.CanStop && !vm.CanSelectDirectory, "录制中应禁用开始与目录切换、启用停止");
        Assert(timer.IsRunning, "进入录制态后计时器应已启动");

        host.FolderToPick = initialDir;
        Assert(!await vm.SelectOutputDirectoryAsync(), "录制中尝试切换目录应被拒绝");
        Assert(vm.OutputDirectory == pickedDir, "录制中目录不应被修改");

        DateTimeOffset startedAt = service.CurrentSnapshot.RecordingStartedAtUtc ?? fakeUtc;
        fakeUtc = startedAt.AddSeconds(65);
        timer.RaiseTick();
        Assert(vm.ElapsedDisplay == "00:01:05", $"计时显示应为 00:01:05，实际为 {vm.ElapsedDisplay}");

        var stopResult = await vm.StopRecordingAsync();
        Assert(stopResult.Succeeded && !string.IsNullOrWhiteSpace(stopResult.OutputFilePath), "停录应成功提交文件");
        Assert(stopResult.OutputFilePath!.StartsWith(pickedDir, StringComparison.OrdinalIgnoreCase), "文件应保存在所选目录中");
        Assert(!timer.IsRunning, "停录后计时器应停止");
        Assert(vm.CurrentState == RecordingState.Idle, "停录后应回到空闲态");
        Assert(vm.CanStart && !vm.CanStop && vm.CanSelectDirectory, "回到空闲态后应恢复开始与选目录");
        Assert(vm.AccessibleFilePath == stopResult.OutputFilePath, "界面应显示最终保存路径");
        Assert(vm.CanOpenFileLocation && await vm.OpenAccessibleFileAsync(), "应允许定位已保存文件");
        Assert(host.OpenedFileLocations.Contains(stopResult.OutputFilePath), "定位文件应传入最终保存路径");
    }

    private static async Task T30_Step3_ErrorShowsReasonAndAccessiblePath_AndUnreleasedBlocksStart(Func<string, string> createCaseDir)
    {
        string dirA = createCaseDir("T30_MidwayFail");
        var factoryA = CreateAutoFactory(autoCompleteOnStop: false);
        var serviceA = new ScreenRecordingService(
            backendFactory: factoryA,
            options: new ScreenRecordingServiceOptions
            {
                LocalNowProvider = () => new DateTime(2026, 12, 9, 11, 21, 0)
            });
        var timerA = new FakeUiTimer();
        var hostA = new FakeWindowInteractionHost();
        using var vmA = new MainViewModel(serviceA, timerA, hostA, dirA);

        var startA = await vmA.StartRecordingAsync();
        Assert(startA.Succeeded, "子场景 A 启动应成功");
        factoryA.CreatedInstances[factoryA.CreatedInstances.Count - 1].EmitFailed("模拟编码器崩溃");

        await WaitUntilAsync(() => vmA.CurrentState == RecordingState.Error, TimeSpan.FromSeconds(5), "等待进入 Error 态");
        Assert(vmA.HasError && vmA.ErrorMessage!.Contains("模拟编码器崩溃"), $"界面应显示失败原因：{vmA.ErrorMessage}");
        string incompletePath = vmA.AccessibleFilePath ?? string.Empty;
        Assert(incompletePath.Contains("_incomplete"), $"失败后界面应展示保留的 _incomplete 路径：{incompletePath}");
        Assert(vmA.DetailNotice.Contains("模拟编码器崩溃") && vmA.DetailNotice.Contains(incompletePath),
            $"错误横幅应同时包含原因与可用路径：{vmA.DetailNotice}");
        Assert(vmA.CanStart && vmA.CanSelectDirectory, "清理完成的普通错误态应允许重试与切换目录");

        string dirB = createCaseDir("T30_Unreleased");
        var factoryB = CreateAutoFactory(onDispose: _ => throw new InvalidOperationException("模拟原生释放失败"));
        var serviceB = new ScreenRecordingService(backendFactory: factoryB);
        var timerB = new FakeUiTimer();
        var hostB = new FakeWindowInteractionHost { OnConfirmForceExit = (_, _) => false };
        using var vmB = new MainViewModel(serviceB, timerB, hostB, dirB);

        var startB = await vmB.StartRecordingAsync();
        Assert(startB.Succeeded, "子场景 B 启动应成功");
        var stopB = await vmB.StopRecordingAsync();
        Assert(!stopB.Succeeded && stopB.FinalState == RecordingState.Error, "Dispose 异常应落入 Error");
        Assert(vmB.HasUnreleasedResources, "快照与 ViewModel 应标记 HasUnreleasedResources=true");
        Assert(!vmB.CanStart && !vmB.CanSelectDirectory, "未确认释放时必须禁止开始新录制与切换目录");
        Assert(vmB.CanStop && vmB.StopButtonText == "重试释放", "未确认释放时应允许通过按钮重试释放");

        bool allowClose = vmB.HandleWindowClosing();
        Assert(!allowClose, "存在未释放资源时关窗应被拦截");
        Assert(hostB.ForceExitPrompts.Count == 1, "存在未释放资源时关窗应弹出强退确认");
        Assert(!hostB.ForceExitCalled, "选择不强退时不应退出进程");
    }

    private static async Task T31_Step3_ButtonStopAndCloseShareSingleCleanup(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T31_SharedStop");
        var factory = CreateAutoFactory(autoCompleteOnStop: false);
        var service = new ScreenRecordingService(backendFactory: factory);
        var timer = new FakeUiTimer();
        var host = new FakeWindowInteractionHost();
        using var vm = new MainViewModel(service, timer, host, dir);

        var start = await vm.StartRecordingAsync();
        Assert(start.Succeeded, "启动应成功");

        Task<RecordingStopResult> stopButtonTask = vm.StopRecordingAsync();
        await WaitUntilAsync(() => vm.CurrentState == RecordingState.Stopping, TimeSpan.FromSeconds(5), "等待进入 Stopping");

        bool allowClose = vm.HandleWindowClosing();
        Assert(!allowClose, "Stopping 期间首次关窗应拦截并挂起自动关闭");
        Assert(vm.IsClosingPending, "应进入 IsClosingPending=true");
        var inst = factory.CreatedInstances[factory.CreatedInstances.Count - 1];
        Assert(inst.StopCallCount == 1, $"原生 Stop() 只能调用 1 次，实际 {inst.StopCallCount}");

        inst.EmitCompleted(inst.LastOutputPath ?? string.Empty);
        RecordingStopResult stopResult = await stopButtonTask;
        Assert(stopResult.Succeeded && stopResult.DisposeCount == 1, "共享收尾应成功且仅释放 1 次");
        await WaitUntilAsync(() => host.RequestWindowCloseCount == 1, TimeSpan.FromSeconds(5), "收尾后应自动触发一次关窗");
        Assert(vm.HandleWindowClosing(), "收尾完成后的挂起关窗应直接放行");
        Assert(host.ForceExitPrompts.Count == 0 && !host.ForceExitCalled, "单次正常共享收尾不应触发强退弹窗");
    }

    private static async Task T32_Step3_CloseDuringStarting_AndSlowStartupDuplicateCloseWaitOrForceExit(Func<string, string> createCaseDir)
    {
        string dirA = createCaseDir("T32_CloseInStarting");
        var factoryA = CreateAutoFactory(autoConfirmStart: false, autoCompleteOnStop: true);
        var serviceA = new ScreenRecordingService(
            backendFactory: factoryA,
            options: new ScreenRecordingServiceOptions { StartTimeout = TimeSpan.FromSeconds(5) });
        var timerA = new FakeUiTimer();
        var hostA = new FakeWindowInteractionHost();
        using var vmA = new MainViewModel(serviceA, timerA, hostA, dirA);

        Task<RecordingStartResult> startTaskA = vmA.StartRecordingAsync();
        await WaitUntilAsync(() => vmA.CurrentState == RecordingState.Starting && factoryA.CreatedInstances.Count == 1,
            TimeSpan.FromSeconds(5), "等待进入 Starting 且创建实例");

        bool allowCloseA = vmA.HandleWindowClosing();
        Assert(!allowCloseA && vmA.IsClosingPending, "启动中关窗应被拦截并记为待关闭");
        Assert(vmA.DetailNotice.Contains("启动中"), $"界面应明确显示启动中阶段：{vmA.DetailNotice}");

        var instA = factoryA.CreatedInstances[factoryA.CreatedInstances.Count - 1];
        instA.EmitStatus(BackendRecorderStatus.Recording);
        await startTaskA;
        await WaitUntilAsync(() => hostA.RequestWindowCloseCount == 1, TimeSpan.FromSeconds(5), "启动收敛停录后应自动关闭窗口");
        Assert(instA.DisposeCallCount == 1, "启动中关窗也应严格单次释放");
        Assert(!hostA.ForceExitCalled, "正常收敛不应强退");

        string dirB = createCaseDir("T32_SlowStartupForceExit");
        var preflightGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryB = CreateAutoFactory(onBeforeValidate: () => preflightGate.Task.Wait(TimeSpan.FromSeconds(10)));
        var serviceB = new ScreenRecordingService(backendFactory: factoryB);
        var timerB = new FakeUiTimer();
        int promptStep = 0;
        var hostB = new FakeWindowInteractionHost
        {
            OnConfirmForceExit = (title, detail) =>
            {
                promptStep++;
                Assert(title.Contains("启动中"), $"强退弹窗标题应体现启动中阶段：{title}");
                Assert(detail.Contains("损坏") || detail.Contains("残留"), $"强退弹窗应提示输出损坏/残留风险：{detail}");
                return promptStep >= 2;
            }
        };
        using var vmB = new MainViewModel(serviceB, timerB, hostB, dirB);

        Task<RecordingStartResult> startTaskB = vmB.StartRecordingAsync();
        await WaitUntilAsync(() => vmB.CurrentState == RecordingState.Starting, TimeSpan.FromSeconds(5), "等待进入慢预检 Starting");

        Assert(!vmB.HandleWindowClosing() && vmB.IsClosingPending, "首次关窗应拦截并进入待关闭");
        Assert(hostB.ForceExitPrompts.Count == 0, "首次关窗不应直接弹出强退确认");

        Assert(!vmB.HandleWindowClosing(), "重复关窗应继续拦截");
        Assert(hostB.ForceExitPrompts.Count == 1 && !hostB.ForceExitCalled, "选择继续等待后不应强退");
        Assert(vmB.IsClosingPending && !vmB.IsDisposed, "继续等待时窗口应保持活跃与挂起关闭态");

        Assert(!vmB.HandleWindowClosing(), "强退路径由 ForceExitProcess 终止");
        Assert(hostB.ForceExitPrompts.Count == 2 && hostB.ForceExitCalled && hostB.ForceExitCode == 2,
            "确认强退后应调用 ForceExitProcess(2)");
        Assert(vmB.IsDisposed && timerB.IsDisposed, "强退前应完成 ViewModel 与计时器释放");

        preflightGate.TrySetResult(true);
        await startTaskB;
    }

    private static async Task T33_Step3_15sHint_CleanupDelay_DuplicateCloseContinueWaitingAndForceExit(Func<string, string> createCaseDir)
    {
        string dirA = createCaseDir("T33_HintAndContinueWait");
        var disposeGateA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryA = CreateAutoFactory(
            autoCompleteOnStop: false,
            onDispose: _ => disposeGateA.Task.Wait(TimeSpan.FromSeconds(10)));
        var serviceA = new ScreenRecordingService(
            backendFactory: factoryA,
            options: new ScreenRecordingServiceOptions
            {
                StopWaitHintThreshold = TimeSpan.FromMilliseconds(80),
                TerminalWaitTimeout = TimeSpan.FromSeconds(10)
            });
        var timerA = new FakeUiTimer();
        var hostA = new FakeWindowInteractionHost { OnConfirmForceExit = (_, _) => false };
        using var vmA = new MainViewModel(serviceA, timerA, hostA, dirA);

        Assert((await vmA.StartRecordingAsync()).Succeeded, "子场景 A 启动应成功");
        Task<RecordingStopResult> stopTaskA = vmA.StopRecordingAsync();
        await WaitUntilAsync(() => vmA.IsStopWaitDelayed, TimeSpan.FromSeconds(5), "等待触发 15 秒停录等待提示");
        Assert(vmA.PhaseLabel.Contains("15 秒") && vmA.DetailNotice.Contains("仍在收尾"),
            $"界面应展示 15 秒等待提示：Phase={vmA.PhaseLabel}, Notice={vmA.DetailNotice}");

        var instA = factoryA.CreatedInstances[factoryA.CreatedInstances.Count - 1];
        instA.EmitCompleted(instA.LastOutputPath ?? string.Empty);
        await WaitUntilAsync(() => vmA.CurrentState == RecordingState.CleaningUp, TimeSpan.FromSeconds(5), "等待进入 CleaningUp");
        Assert(!vmA.CanStart && !vmA.CanSelectDirectory, "后台释放中必须禁止开始与选目录");
        Assert(vmA.DetailNotice.Contains("后台释放"), $"界面应提示终态已到且后台释放中：{vmA.DetailNotice}");

        Assert(!vmA.HandleWindowClosing() && vmA.IsClosingPending, "释放中首次关窗应拦截并挂起");
        Assert(!vmA.HandleWindowClosing(), "释放中重复关窗应弹窗");
        Assert(hostA.ForceExitPrompts.Count == 1 && hostA.ForceExitPrompts[0].PhaseTitle.Contains("清理释放"),
            $"强退弹窗应展示清理释放阶段：{hostA.ForceExitPrompts[0].PhaseTitle}");
        Assert(!hostA.ForceExitCalled, "选择继续等待不应强退");

        disposeGateA.TrySetResult(true);
        RecordingStopResult stopResultA = await stopTaskA;
        Assert(stopResultA.Succeeded && stopResultA.DisposeCount == 1, "继续等待后应正常提交并单次释放");
        await WaitUntilAsync(() => hostA.RequestWindowCloseCount == 1, TimeSpan.FromSeconds(5), "释放完成后应自动关闭窗口");

        // 子场景 B（S3-01）：弹窗期间收尾完成并选“继续等待”，直接返回 true 放行本次关窗而非重入 RequestWindowClose。
        string dirB = createCaseDir("T33_CompleteDuringDialog");
        var disposeGateB = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryB = CreateAutoFactory(
            autoCompleteOnStop: true,
            onDispose: _ => disposeGateB.Task.Wait(TimeSpan.FromSeconds(10)));
        var serviceB = new ScreenRecordingService(backendFactory: factoryB);
        var timerB = new FakeUiTimer();
        Task<RecordingStopResult>? stopTaskB = null;
        var hostB = new FakeWindowInteractionHost
        {
            OnConfirmForceExit = (_, _) =>
            {
                disposeGateB.TrySetResult(true);
                stopTaskB!.Wait(TimeSpan.FromSeconds(5));
                return false;
            }
        };
        using var vmB = new MainViewModel(serviceB, timerB, hostB, dirB);
        Assert((await vmB.StartRecordingAsync()).Succeeded, "子场景 B 启动应成功");
        stopTaskB = vmB.StopRecordingAsync();
        await WaitUntilAsync(() => vmB.CurrentState == RecordingState.CleaningUp, TimeSpan.FromSeconds(5), "等待子场景 B 进入 CleaningUp");
        Assert(!vmB.HandleWindowClosing() && vmB.IsClosingPending, "子场景 B 首次关窗应挂起");
        bool allowDirectClose = vmB.HandleWindowClosing();
        Assert(allowDirectClose && hostB.RequestWindowCloseCount == 0 && !hostB.ForceExitCalled,
            "弹窗期间收尾完成并选继续等待时，应直接放行本次关窗事件且不重入 RequestWindowClose");

        // 子场景 C：释放延迟期间重复关窗并确认强退。
        string dirC = createCaseDir("T33_ForceExitDuringCleanup");
        var disposeGateC = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryC = CreateAutoFactory(
            autoCompleteOnStop: true,
            onDispose: _ => disposeGateC.Task.Wait(TimeSpan.FromSeconds(10)));
        var serviceC = new ScreenRecordingService(backendFactory: factoryC);
        var timerC = new FakeUiTimer();
        var hostC = new FakeWindowInteractionHost { OnConfirmForceExit = (_, _) => true };
        using var vmC = new MainViewModel(serviceC, timerC, hostC, dirC);
        Assert((await vmC.StartRecordingAsync()).Succeeded, "子场景 C 启动应成功");
        Task<RecordingStopResult> stopTaskC = vmC.StopRecordingAsync();
        await WaitUntilAsync(() => vmC.CurrentState == RecordingState.CleaningUp, TimeSpan.FromSeconds(5), "等待子场景 C 进入 CleaningUp");
        Assert(!vmC.HandleWindowClosing(), "子场景 C 首次关窗应挂起");
        Assert(!vmC.HandleWindowClosing(), "子场景 C 重复关窗应确认强退");
        Assert(hostC.ForceExitCalled && hostC.ForceExitCode == 2 && vmC.IsDisposed,
            "释放中确认强退应终止进程并清理界面订阅");
        disposeGateC.TrySetResult(true);
        await stopTaskC;
    }

    private static Task T34_Step3_RealWpfMainWindow_BindingAndCleanExitTeardown(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T34_WpfWindow");
        return RunOnStaWpfAsync(async (dispatcher) =>
        {
            var factory = CreateAutoFactory();
            var service = new ScreenRecordingService(
                backendFactory: factory,
                options: new ScreenRecordingServiceOptions
                {
                    EventDispatcher = action => dispatcher.BeginInvoke(action)
                });
            var timer = new FakeUiTimer();
            var host = new FakeWindowInteractionHost();

            var window = new MainWindow(
                probeOptions: null,
                manualLogPath: null,
                manualOutputDir: dir,
                recordingService: service,
                interactionHost: host,
                durationTimer: timer);

            host.OnRequestWindowClose = () => dispatcher.BeginInvoke(new Action(window.Close));

            int closedCount = 0;
            var closedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) =>
            {
                closedCount++;
                closedTcs.TrySetResult(true);
            };

            window.Show();
            Assert(window.OutputDirectoryText.Text == dir, "XAML 应绑定输出目录");
            Assert(window.StartButton.IsEnabled && !window.StopButton.IsEnabled, "初始按钮绑定应正确");

            var start = await window.ViewModel.StartRecordingAsync();
            Assert(start.Succeeded, "WPF 窗口启动录制应成功");
            Assert(timer.IsRunning, "WPF 窗口录制中计时器应运行");

            window.Close();
            Assert(closedCount == 0, "录制中直接 Close() 应被拦截等待收尾");

            await closedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert(closedCount == 1, $"应仅触发一次 Closed，实际 {closedCount}");
            Assert(window.ViewModel.IsDisposed, "Closed 后 ViewModel 应已 Dispose");
            Assert(!timer.IsRunning && timer.IsDisposed, "Closed 后计时器应已停止并释放");
            Assert(factory.CreatedInstances.Count == 1 && factory.CreatedInstances[0].DisposeCallCount == 1,
                "底层录制器应严格释放 1 次");
        });
    }

    private static Task T35_S3_01_RealWpfClosingModalDialog_CleanupCompletesDuringWait_SingleClosedNoReentrancy(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T35_S3_01_ModalClosing");
        return RunOnStaWpfAsync(async (dispatcher) =>
        {
            var disposeGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var factory = CreateAutoFactory(
                autoCompleteOnStop: true,
                onDispose: _ => disposeGate.Task.Wait(TimeSpan.FromSeconds(10)));
            var service = new ScreenRecordingService(
                backendFactory: factory,
                options: new ScreenRecordingServiceOptions
                {
                    EventDispatcher = action => dispatcher.BeginInvoke(action)
                });
            var timer = new FakeUiTimer();

            int promptCount = 0;
            MainWindow? window = null;
            window = new MainWindow(
                probeOptions: null,
                manualLogPath: null,
                manualOutputDir: dir,
                recordingService: service,
                interactionHost: null, // 使用真实生产 WpfWindowInteractionHost
                durationTimer: timer,
                confirmForceExitOverride: (title, detail) =>
                {
                    promptCount++;
                    Assert(title.Contains("清理释放"), $"弹窗标题应体现清理释放阶段：{title}");
                    // 模拟模态 MessageBox 嵌套消息循环期间后台 Dispose 完成且状态通知被派发。
                    var nestedFrame = new DispatcherFrame();
                    disposeGate.TrySetResult(true);
                    _ = Task.Run(async () =>
                    {
                        await WaitUntilAsync(() => service.CurrentState == RecordingState.Idle,
                            TimeSpan.FromSeconds(5), "等待后台释放回到 Idle");
                        await Task.Delay(30);
                        nestedFrame.Continue = false;
                    });
                    Dispatcher.PushFrame(nestedFrame);
                    return false; // 用户选择“继续等待”
                });

            int closedCount = 0;
            var closedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) =>
            {
                closedCount++;
                closedTcs.TrySetResult(true);
            };

            window.Show();
            Assert((await window.ViewModel.StartRecordingAsync()).Succeeded, "启动录制应成功");

            // 第 1 次 Close()：拦截并进入 CleaningUp（被 disposeGate 卡住）。
            window.Close();
            await WaitUntilAsync(() => window.ViewModel.CurrentState == RecordingState.CleaningUp,
                TimeSpan.FromSeconds(5), "等待进入 CleaningUp");

            // 第 2 次 Close()：进入真实 WPF Closing -> 嵌套模态循环期间收尾完成 -> 选“继续等待” -> 不抛出 VerifyNotClosing 异常并正常关闭。
            window.Close();
            await closedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert(promptCount == 1, $"应仅弹出 1 次确认框，实际 {promptCount}");
            Assert(closedCount == 1, $"应仅触发 1 次 Closed，实际 {closedCount}");
            Assert(window.ViewModel.IsDisposed && timer.IsDisposed, "关闭后应彻底释放 ViewModel 与计时器");
            Assert(factory.CreatedInstances.Count == 1 && factory.CreatedInstances[0].DisposeCallCount == 1,
                "底层录制器应严格释放 1 次");
        });
    }

    private static async Task T36_S3_02_CrossSessionStopTaskAndLateResult_DoesNotBypassNewSessionClose(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T36_S3_02_CrossSession");
        var sessionAStopReturnedGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int sessionIndex = 0;
        var factory = new FakeRecorderBackendFactory();
        factory.CreateRecorderHandler = (_, _) =>
        {
            int idx = Interlocked.Increment(ref sessionIndex);
            return new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.WritePayloadBytes(SamplePayload);
                    _ = Task.Run(() => inst.EmitStatus(BackendRecorderStatus.Recording));
                },
                onStop: inst =>
                {
                    if (idx == 1)
                    {
                        _ = Task.Run(() => inst.EmitCompleted(inst.LastOutputPath ?? string.Empty));
                    }
                    else
                    {
                        // 会话 B 的终态由测试主动触发，确保验证期间 B 停留在 Stopping。
                    }
                });
        };

        var queuedActions = new Queue<Action>();
        var service = new ScreenRecordingService(
            backendFactory: factory,
            options: new ScreenRecordingServiceOptions
            {
                EventDispatcher = action => { lock (queuedActions) { queuedActions.Enqueue(action); } },
                LocalNowProvider = () => new DateTime(2026, 12, 9, 16, 30, 0)
            });

        void DrainQueue()
        {
            while (true)
            {
                Action? next;
                lock (queuedActions)
                {
                    next = queuedActions.Count > 0 ? queuedActions.Dequeue() : null;
                }
                if (next is null) break;
                next();
            }
        }

        // 用一个包装服务在会话 A 的 StopAsync 已发布 Idle 后、返回给 ViewModel 前暂停，精确复现 S3-02 交错窗口。
        var delayedService = new DelayedSessionStopService(service, sessionIdToDelay: 1, sessionAStopReturnedGate.Task);
        var timer = new FakeUiTimer();
        var host = new FakeWindowInteractionHost();
        using var vm = new MainViewModel(delayedService, timer, host, dir);

        Assert((await vm.StartRecordingAsync()).Succeeded, "会话 A 启动应成功");
        DrainQueue();
        Assert(vm.CurrentState == RecordingState.Recording, "会话 A 应处于 Recording");

        Task<RecordingStopResult> stopATask = vm.StopRecordingAsync();
        await WaitUntilAsync(() => service.CurrentState == RecordingState.Idle, TimeSpan.FromSeconds(5), "等待会话 A 发布 Idle");
        DrainQueue();
        Assert(vm.CurrentState == RecordingState.Idle && vm.CanStart, "会话 A 已发布 Idle，界面允许开始会话 B");
        Assert(!stopATask.IsCompleted, "此时会话 A 的 StopAsync 结果尚未返回给 ViewModel");

        // 启动会话 B（此时会话 A 的 _inFlightStopTask 仍在等待返回）。
        Assert((await vm.StartRecordingAsync()).Succeeded, "会话 B 启动应成功");
        DrainQueue();
        Assert(vm.CurrentState == RecordingState.Recording && service.CurrentSnapshot.SessionId == 2, "会话 B 应处于 Recording");
        var instB = factory.CreatedInstances[1];

        // 在会话 B 录制中点击关闭窗口：绝不能复用会话 A 的停录任务，必须向会话 B 发起真正 Stop()。
        Assert(!vm.HandleWindowClosing() && vm.IsClosingPending, "会话 B 关窗应被拦截并挂起");
        await WaitUntilAsync(() => instB.StopCallCount == 1, TimeSpan.FromSeconds(5), "会话 B 必须收到自己的原生 Stop()");
        DrainQueue();
        Assert(vm.CurrentState == RecordingState.Stopping, "会话 B 应进入 Stopping");

        // 放行会话 A 迟到的停录结果：绝不能覆盖会话 B 路径或提前放行关闭！
        sessionAStopReturnedGate.TrySetResult(true);
        RecordingStopResult resA = await stopATask;
        Assert(resA.SessionId == 1, "返回的应为会话 A 的结果");
        DrainQueue();
        Assert(host.RequestWindowCloseCount == 0, "会话 A 迟到结果绝不能放行会话 B 的关窗");
        Assert(vm.CurrentState == RecordingState.Stopping && vm.IsClosingPending, "会话 B 应继续等待自己的终态");

        // 放行会话 B 自己的终态：随后应单次释放并正常请求关闭窗口 1 次。
        instB.EmitCompleted(instB.LastOutputPath ?? string.Empty);
        await WaitUntilAsync(() => host.RequestWindowCloseCount == 1, TimeSpan.FromSeconds(5), "会话 B 收口后应自动请求关窗");
        DrainQueue();
        Assert(instB.DisposeCallCount == 1, "会话 B 应严格释放 1 次");
        Assert(vm.HandleWindowClosing(), "会话 B 收口后再次关窗应直接放行");
    }

    private static async Task T37_S3_03_RetryRelease_ClosePendingDuplicatePromptAndReFailureProtection(Func<string, string> createCaseDir)
    {
        // 子场景 A：释放失败 -> 重试释放进入 CleaningUp -> 按钮禁用、首次关窗挂起、重复关窗显示清理阶段 -> 成功后自动关窗。
        string dirA = createCaseDir("T37_RetrySuccess");
        int disposeAttemptA = 0;
        var retryGateA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryA = CreateAutoFactory(onDispose: _ =>
        {
            if (Interlocked.Increment(ref disposeAttemptA) == 1)
            {
                throw new InvalidOperationException("首次原生释放失败");
            }
            retryGateA.Task.Wait(TimeSpan.FromSeconds(10));
        });
        var serviceA = new ScreenRecordingService(backendFactory: factoryA);
        var timerA = new FakeUiTimer();
        var hostA = new FakeWindowInteractionHost { OnConfirmForceExit = (_, _) => false };
        using var vmA = new MainViewModel(serviceA, timerA, hostA, dirA);

        Assert((await vmA.StartRecordingAsync()).Succeeded, "子场景 A 启动应成功");
        var firstStopA = await vmA.StopRecordingAsync();
        Assert(!firstStopA.Succeeded && vmA.HasUnreleasedResources && vmA.CanStop, "首次释放失败后应显示重试释放");

        Task<RecordingStopResult> retryTaskA = vmA.StopRecordingAsync();
        await WaitUntilAsync(() => vmA.CurrentState == RecordingState.CleaningUp, TimeSpan.FromSeconds(5), "等待重试进入 CleaningUp");
        Assert(!vmA.HasUnreleasedResources, "进入 CleaningUp 重试释放后快照不应残留旧 HasUnreleasedResources=true");
        Assert(!vmA.CanStop && !vmA.CanStart, "重试释放期间停止与开始按钮均应禁用");

        Assert(!vmA.HandleWindowClosing() && vmA.IsClosingPending, "重试释放期间首次关窗应挂起自动关闭");
        Assert(hostA.ForceExitPrompts.Count == 0, "重试释放期间首次关窗不应直接弹强退确认");

        Assert(!vmA.HandleWindowClosing(), "重试释放期间重复关窗应弹窗");
        Assert(hostA.ForceExitPrompts.Count == 1 && hostA.ForceExitPrompts[0].PhaseTitle.Contains("清理释放"),
            $"重复关窗应显示实际清理释放阶段：{hostA.ForceExitPrompts[0].PhaseTitle}");

        retryGateA.TrySetResult(true);
        await retryTaskA;
        await WaitUntilAsync(() => hostA.RequestWindowCloseCount == 1, TimeSpan.FromSeconds(5), "重试释放完成后应自动关窗");

        // 子场景 B：重试释放再次失败 -> 取消自动关窗、继续保护临时文件与禁止新录。
        string dirB = createCaseDir("T37_RetryFailAgain");
        var retryGateB = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int disposeAttemptB = 0;
        var factoryB = CreateAutoFactory(onDispose: _ =>
        {
            if (Interlocked.Increment(ref disposeAttemptB) >= 2)
            {
                retryGateB.Task.Wait(TimeSpan.FromSeconds(10));
            }
            throw new InvalidOperationException("持续原生释放失败");
        });
        var serviceB = new ScreenRecordingService(backendFactory: factoryB);
        var timerB = new FakeUiTimer();
        var hostB = new FakeWindowInteractionHost { OnConfirmForceExit = (_, _) => false };
        using var vmB = new MainViewModel(serviceB, timerB, hostB, dirB);

        Assert((await vmB.StartRecordingAsync()).Succeeded, "子场景 B 启动应成功");
        await vmB.StopRecordingAsync();
        Task<RecordingStopResult> retryTaskB = vmB.StopRecordingAsync();
        await WaitUntilAsync(() => vmB.CurrentState == RecordingState.CleaningUp, TimeSpan.FromSeconds(5), "等待子场景 B 进入 CleaningUp");
        Assert(!vmB.HandleWindowClosing() && vmB.IsClosingPending, "首次关窗应挂起");
        retryGateB.TrySetResult(true);
        await retryTaskB;
        Assert(hostB.RequestWindowCloseCount == 0 && !vmB.IsClosingPending, "再次释放失败时绝不自动关闭窗口");
        Assert(vmB.HasUnreleasedResources && !vmB.CanStart && vmB.CanStop, "再次释放失败应继续阻断新录并允许重试释放");
    }

    private static async Task T38_S3_04_ZeroByteTempDeletedAfterRetry_ClearsAccessibleFilePathAndKeepsError(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T38_S3_04_ZeroByte");
        int attempt = 0;
        var factory = CreateAutoFactory(
            writePayload: false, // 0 字节临时文件
            onDispose: _ =>
            {
                if (Interlocked.Increment(ref attempt) == 1)
                {
                    throw new InvalidOperationException("首次释放失败（零字节文件）");
                }
            });
        var service = new ScreenRecordingService(backendFactory: factory);
        var timer = new FakeUiTimer();
        var host = new FakeWindowInteractionHost();
        using var vm = new MainViewModel(service, timer, host, dir);

        Assert((await vm.StartRecordingAsync()).Succeeded, "启动应成功");
        RecordingStopResult firstStop = await vm.StopRecordingAsync();
        Assert(!firstStop.Succeeded && !string.IsNullOrWhiteSpace(vm.AccessibleFilePath), "首次释放异常时应展示保留的临时路径");
        Assert(vm.CanOpenFileLocation, "有临时路径时允许定位");

        RecordingStopResult retryStop = await vm.StopRecordingAsync();
        Assert(!retryStop.Succeeded && retryStop.FinalState == RecordingState.Error, "重试释放后应按结果未知落入 Error");
        Assert(string.IsNullOrWhiteSpace(retryStop.OutputFilePath), "零字节临时文件删除后结果路径应为空");
        Assert(vm.AccessibleFilePath is null && !vm.HasAccessibleFilePath && !vm.CanOpenFileLocation,
            $"零字节删除后界面必须清除旧路径并禁用定位，实际路径={vm.AccessibleFilePath}");
        Assert(vm.AccessibleFileDisplay == "暂无输出文件", "界面应回退为暂无输出文件");
        Assert(vm.HasError && !string.IsNullOrWhiteSpace(vm.ErrorMessage), "清除路径同时应保留可读错误信息");
    }

    private static Task T39_S3_05_SlowFilesystemOpenDirectoryAndFile_DoesNotBlockDispatcherStopOrClose(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T39_S3_05_SlowFs");
        return RunOnStaWpfAsync(async (dispatcher) =>
        {
            var slowIoStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var slowIoRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var factory = CreateAutoFactory();
            var service = new ScreenRecordingService(
                backendFactory: factory,
                options: new ScreenRecordingServiceOptions
                {
                    EventDispatcher = action => dispatcher.BeginInvoke(action)
                });
            var timer = new FakeUiTimer();
            var host = new FakeWindowInteractionHost
            {
                OnOpenDirectory = _ =>
                {
                    slowIoStarted.TrySetResult(true);
                    slowIoRelease.Task.Wait(TimeSpan.FromSeconds(10));
                }
            };

            using var vm = new MainViewModel(service, timer, host, dir);
            Assert((await vm.StartRecordingAsync()).Succeeded, "启动录制应成功");

            // 发起会阻塞在慢文件系统上的“打开目录”，随后在 Dispatcher 线程上验证停录与关窗立即响应而不卡死。
            Task<bool> slowOpenTask = vm.OpenOutputDirectoryAsync();
            await slowIoStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert(!slowOpenTask.IsCompleted, "慢打开目录此时应在后台线程阻塞");

            // 即使后台打开目录被卡住，UI 线程上的停录与关窗仍能立刻完成！
            RecordingStopResult stopResult = await vm.StopRecordingAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert(stopResult.Succeeded && vm.CurrentState == RecordingState.Idle, "慢目录打开期间停录应立即响应并成功");
            Assert(vm.HandleWindowClosing(), "慢目录打开期间空闲关窗应立即放行而不被阻塞");

            slowIoRelease.TrySetResult(true);
            Assert(await slowOpenTask.WaitAsync(TimeSpan.FromSeconds(5)), "放行慢 I/O 后打开任务应正常结束");
        });
    }

    private static Task RunOnStaWpfAsync(Func<Dispatcher, Task> body)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Dispatcher? dispatcher = null;
            try
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                dispatcher.BeginInvoke(new Action(async () =>
                {
                    try
                    {
                        await body(dispatcher);
                        tcs.TrySetResult(true);
                    }
                    catch (Exception ex)
                    {
                        tcs.TrySetException(ex);
                    }
                    finally
                    {
                        dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                    }
                }));
                Dispatcher.Run();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
                dispatcher?.BeginInvokeShutdown(DispatcherPriority.Normal);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan timeout, string description)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!predicate())
        {
            if (sw.Elapsed > timeout)
            {
                throw new TimeoutException($"等待条件超时（{timeout.TotalMilliseconds:F0} ms）：{description}");
            }
            await Task.Delay(15);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    /// <summary>
    /// 用于 S3-02 精确复现的服务包装器：延迟指定会话的 StopAsync 结果返回，模拟服务先发布 Idle 后返回 Task 的交错窗口。
    /// </summary>
    private sealed class DelayedSessionStopService : IScreenRecordingService
    {
        private readonly IScreenRecordingService _inner;
        private readonly long _sessionIdToDelay;
        private readonly Task _releaseGate;

        public DelayedSessionStopService(IScreenRecordingService inner, long sessionIdToDelay, Task releaseGate)
        {
            _inner = inner;
            _sessionIdToDelay = sessionIdToDelay;
            _releaseGate = releaseGate;
        }

        public RecordingState CurrentState => _inner.CurrentState;
        public RecordingSessionSnapshot CurrentSnapshot => _inner.CurrentSnapshot;

        public event EventHandler<RecordingSessionSnapshot>? StateChanged
        {
            add => _inner.StateChanged += value;
            remove => _inner.StateChanged -= value;
        }

        public event EventHandler<string>? DiagnosticLogged
        {
            add => _inner.DiagnosticLogged += value;
            remove => _inner.DiagnosticLogged -= value;
        }

        public Task<RecordingStartResult> StartAsync(RecordingConfig config, string? nativeLogPath = null, CancellationToken cancellationToken = default) =>
            _inner.StartAsync(config, nativeLogPath, cancellationToken);

        public async Task<RecordingStopResult> StopAsync()
        {
            RecordingStopResult result = await _inner.StopAsync();
            if (result.SessionId == _sessionIdToDelay)
            {
                await _releaseGate;
            }
            return result;
        }
    }
}
