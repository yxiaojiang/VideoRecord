using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VideoRecord.App;
using VideoRecord.App.Models;
using VideoRecord.App.Services;
using VideoRecord.App.ViewModels;

namespace VideoRecord.Tests;

/// <summary>
/// VR-CORE-001 第 3 步第 3 轮专项回归套件（覆盖 S3-02、S3-04、S3-06）。
/// 职责：在真实 WPF 窗口/Dispatcher 与真实 ScreenRecordingService 下，验证排队关窗期间禁用并拦截新录制、
///       同会话迟到启动/停录结果不覆盖释放重试后的空路径与最新错误，以及旧文件定位反馈不覆盖当前关窗提示。
/// 依赖：依赖 MainWindow、MainViewModel、ScreenRecordingService 与 FakeRecorderBackend/FakeUiTimer/FakeWindowInteractionHost。
/// 生命周期边界：由测试入口 Program 调度执行，各用例拥有独立输出目录并在退出前释放窗口与服务。
/// </summary>
internal static class Step3ReviewRegressionTests
{
    private static readonly byte[] SamplePayload = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    /// <summary>
    /// 返回第 3 轮复审整改对应的全部专项回归用例。
    /// </summary>
    /// <returns>用例名称与执行委托列表。</returns>
    public static IReadOnlyList<(string Name, Func<Func<string, string>, Task> Action)> GetAll() =>
    [
        ("T40_S3_02_RealWpfQueuedClose_BlocksNewStartAndReverifiesSessionBeforeClosing", T40_S3_02_RealWpfQueuedClose_BlocksNewStartAndReverifiesSessionBeforeClosing),
        ("T41_S3_04_LateSameSessionStartAndStopResults_AfterRetryRelease_KeepClearedPathAndCurrentError", T41_S3_04_LateSameSessionStartAndStopResults_AfterRetryRelease_KeepClearedPathAndCurrentError),
        ("T42_S3_06_LateFileLocationFallback_DoesNotOverwriteActiveClosing15sNotice", T42_S3_06_LateFileLocationFallback_DoesNotOverwriteActiveClosing15sNotice),
        ("T43_VR_UI_001_LogDrawerHeightAndMaximizeRoundTrip_RestoresSymmetricHeightAndVisibleLogBox", T43_VR_UI_001_LogDrawerHeightAndMaximizeRoundTrip_RestoresSymmetricHeightAndVisibleLogBox)
    ];

    /// <summary>
    /// S3-02 真实 WPF 回归：覆盖从批准延迟关窗到实际 Closed 期间，开始按钮保持禁用、排队的开始点击/调用被拒绝，
    /// 以及即便外部绕过界面启动新会话，延迟关窗执行时也会再次核对会话并撤销旧放行标记。
    /// </summary>
    private static async Task T40_S3_02_RealWpfQueuedClose_BlocksNewStartAndReverifiesSessionBeforeClosing(Func<string, string> createCaseDir)
    {
        // 子场景 A：真实 MainWindow + 生产 WpfWindowInteractionHost + 真实服务；收尾完成到 Closed 之间尝试开始新录制。
        string dirA = createCaseDir("T40_S3_02_QueuedCloseWpf");
        await RunOnStaWpfAsync(async dispatcher =>
        {
            using var releaseFirst = new ManualResetEventSlim();
            int createCount = 0;
            var factory = new FakeRecorderBackendFactory
            {
                CreateRecorderHandler = (_, _) =>
                {
                    int idx = Interlocked.Increment(ref createCount);
                    return new FakeRecorderInstance(
                        onRecord: (inst, _, _) =>
                        {
                            inst.WritePayloadBytes(SamplePayload);
                            inst.EmitStatus(BackendRecorderStatus.Recording);
                        },
                        onStop: inst => inst.EmitCompleted(inst.LastOutputPath ?? string.Empty),
                        onDispose: _ =>
                        {
                            if (idx == 1 && !releaseFirst.Wait(TimeSpan.FromSeconds(5)))
                            {
                                throw new TimeoutException("等待首会话释放闸门超时");
                            }
                        });
                }
            };

            var service = new ScreenRecordingService(
                backendFactory: factory,
                options: new ScreenRecordingServiceOptions
                {
                    EventDispatcher = action => dispatcher.BeginInvoke(action)
                });

            var window = new MainWindow(
                manualOutputDir: dirA,
                recordingService: service)
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Opacity = 0
            };

            var vm = (MainViewModel)window.DataContext;
            var startButton = (Button)window.FindName("StartButton");
            var closedSnapshotTcs = new TaskCompletionSource<RecordingSessionSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            int closedCount = 0;
            window.Closed += (_, _) =>
            {
                closedCount++;
                closedSnapshotTcs.TrySetResult(service.CurrentSnapshot);
            };

            window.Show();
            RecordingStartResult startA = await vm.StartRecordingAsync();
            Assert(startA.Succeeded && startA.SessionId == 1, "会话 A 启动应成功");

            window.Close();
            Assert(vm.IsClosingPending && !closedSnapshotTcs.Task.IsCompleted, "录制中关窗应被拦截挂起");
            await WaitUntilAsync(() => vm.CurrentState == RecordingState.CleaningUp, TimeSpan.FromSeconds(5), "等待会话 A 进入 CleaningUp");

            bool canStartEverReenabledDuringClose = false;
            bool startEnabledAtQueuedClick = false;
            Task<RecordingStartResult>? directStartDuringClose = null;
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(MainViewModel.CanStart) && vm.CanStart)
                {
                    canStartEverReenabledDuringClose = true;
                }
            };

            // 在释放完成、收尾队列即将执行 RequestWindowClose() 时，同帧排入一次开始按钮点击与直接 StartRecordingAsync() 调用。
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(MainViewModel.IsClosingPending) && !vm.IsClosingPending && directStartDuringClose is null)
                {
                    _ = window.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                    {
                        startEnabledAtQueuedClick = startButton.IsEnabled;
                        if (startEnabledAtQueuedClick)
                        {
                            startButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, startButton));
                        }
                    }));
                    directStartDuringClose = vm.StartRecordingAsync();
                }
            };

            releaseFirst.Set();
            RecordingSessionSnapshot atClose = await closedSnapshotTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert(directStartDuringClose is not null, "应已执行排队关闭期间的直接启动尝试");
            RecordingStartResult rejectedStart = await directStartDuringClose!.WaitAsync(TimeSpan.FromSeconds(5));

            Assert(!canStartEverReenabledDuringClose, "从批准延迟关窗到实际 Closed 期间 CanStart 绝不能恢复为 true");
            Assert(!startEnabledAtQueuedClick, "排队关闭期间 StartButton 必须保持禁用");
            Assert(!rejectedStart.Succeeded && rejectedStart.RejectedByReentrancy, "排队关闭期间直接调用 StartRecordingAsync 必须被拒绝");
            Assert(closedCount == 1, $"应仅触发一次 Closed，实际 {closedCount}");
            Assert(atClose.SessionId == 1 && atClose.State == RecordingState.Idle,
                $"Closed 发生时必须仍停留在会话 #1 Idle，实际 SessionId={atClose.SessionId}, State={atClose.State}");
            Assert(factory.CreatedInstances.Count == 1 && factory.CreatedInstances[0].DisposeCallCount == 1,
                $"不应创建会话 B，且会话 A 应严格释放 1 次，实际实例数={factory.CreatedInstances.Count}");
            Assert(vm.IsDisposed, "Closed 后 ViewModel 应已 Dispose");
        });

        // 子场景 B：纵深防御——即使外部代码在延迟关闭已批准但窗口尚未 Closing 时绕过界面直接对服务开启会话 B，
        // HandleWindowClosing() 也必须重新核对当前会话并撤销旧放行标记，直到会话 B 完成收尾后才允许关闭。
        string dirB = createCaseDir("T40_S3_02_ExternalSessionGuard");
        var factoryB = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.WritePayloadBytes(SamplePayload);
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                },
                onStop: inst => inst.EmitCompleted(inst.LastOutputPath ?? string.Empty))
        };
        var serviceB = new ScreenRecordingService(backendFactory: factoryB);
        var hostB = new FakeWindowInteractionHost();
        using var vmB = new MainViewModel(serviceB, new FakeUiTimer(), hostB, dirB);

        Assert((await vmB.StartRecordingAsync()).Succeeded, "子场景 B 会话 1 启动应成功");
        Assert(!vmB.HandleWindowClosing() && vmB.IsClosingPending, "子场景 B 会话 1 关窗应挂起");
        await WaitUntilAsync(() => hostB.RequestWindowCloseCount == 1, TimeSpan.FromSeconds(5), "等待会话 1 批准延迟关窗");
        Assert(!vmB.CanStart, "批准延迟关窗后界面必须禁用开始");

        // 模拟外部绕过界面直接对 serviceB 开启会话 2。
        RecordingStartResult extStart = await serviceB.StartAsync(RecordingConfig.CreateDefault() with { OutputDirectory = dirB });
        Assert(extStart.Succeeded && extStart.SessionId == 2, "外部会话 2 启动应成功");

        // 此时延迟关窗回调到达 HandleWindowClosing()：绝不能凭会话 1 的放行标记跳过会话 2 收尾。
        Assert(!vmB.HandleWindowClosing(), "发现外部新会话 2 时必须撤销旧放行并拦截关窗");
        Assert(vmB.IsClosingPending, "应重新挂起会话 2 的关窗收尾");
        await WaitUntilAsync(() => hostB.RequestWindowCloseCount == 2, TimeSpan.FromSeconds(5), "等待会话 2 收尾完成后再次请求关窗");
        Assert(factoryB.CreatedInstances.Count == 2 && factoryB.CreatedInstances[1].DisposeCallCount == 1,
            "会话 2 必须完整停录并释放 1 次");
        Assert(vmB.HandleWindowClosing(), "会话 2 收尾完成后关窗应正常放行");
    }

    /// <summary>
    /// S3-04 回归：同一会话的旧启动结果与旧停录结果晚于释放重试到达时，必须尊重更新后的服务快照，
    /// 绝不恢复已删除的零字节临时路径、不重新启用定位按钮，且保留重试后的最新错误信息。
    /// </summary>
    private static async Task T41_S3_04_LateSameSessionStartAndStopResults_AfterRetryRelease_KeepClearedPathAndCurrentError(Func<string, string> createCaseDir)
    {
        // 子场景 A：同会话迟到的启动失败结果晚于释放重试到达。
        string dirA = createCaseDir("T41_S3_04_LateStart");
        var factoryA = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) => inst.EmitFailed("受控启动失败"),
                onDispose: inst =>
                {
                    if (inst.DisposeCallCount == 1)
                    {
                        throw new IOException("受控首次释放失败");
                    }
                })
        };
        var innerA = new ScreenRecordingService(backendFactory: factoryA);
        var wrapperA = new DelayedStartService(innerA);
        using var vmA = new MainViewModel(wrapperA, new FakeUiTimer(), new FakeWindowInteractionHost(), dirA);

        Task<RecordingStartResult> startTaskA = vmA.StartRecordingAsync();
        try
        {
            RecordingStartResult failedStart = await wrapperA.CapturedStartResult.Task.WaitAsync(TimeSpan.FromSeconds(5));
            string? retainedPath = failedStart.AccessibleFilePath;
            Assert(!string.IsNullOrWhiteSpace(retainedPath) && File.Exists(retainedPath), "首次释放失败应暂留零字节临时文件");

            await WaitUntilAsync(() => vmA.CanStop, TimeSpan.FromSeconds(5), "等待界面进入可重试释放态");
            RecordingStopResult retryResult = await vmA.StopRecordingAsync();
            Assert(!retryResult.Succeeded && retryResult.SessionId == failedStart.SessionId, "同会话重试释放应收敛到 Error");
            Assert(!File.Exists(retainedPath) && innerA.CurrentSnapshot.AccessibleFilePath is null, "重试释放应已删除零字节临时文件");
            Assert(vmA.AccessibleFilePath is null && !vmA.CanOpenFileLocation, "重试后界面路径应为空且禁用定位");
            string? errorAfterRetry = vmA.ErrorMessage;
            Assert(!string.IsNullOrWhiteSpace(errorAfterRetry), "重试后应保留可读错误");

            // 放行同会话迟到的旧启动失败结果：绝不能恢复已删除路径或覆盖重试后的最新错误。
            wrapperA.PublishGate.TrySetResult(true);
            await startTaskA.WaitAsync(TimeSpan.FromSeconds(5));

            Assert(vmA.AccessibleFilePath is null && !vmA.HasAccessibleFilePath && !vmA.CanOpenFileLocation,
                $"迟到启动结果绝不能恢复已删除路径，实际 AccessibleFilePath={vmA.AccessibleFilePath}");
            Assert(vmA.AccessibleFileDisplay == "暂无输出文件", "界面应维持暂无输出文件");
            Assert(vmA.ErrorMessage == errorAfterRetry,
                $"迟到启动结果不应覆盖重试后的最新错误：期望={errorAfterRetry}，实际={vmA.ErrorMessage}");
        }
        finally
        {
            wrapperA.PublishGate.TrySetResult(true);
        }

        // 子场景 B：同会话迟到的首次停录失败结果晚于释放重试到达。
        string dirB = createCaseDir("T41_S3_04_LateStop");
        var factoryB = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) => inst.EmitStatus(BackendRecorderStatus.Recording), // 不写字节，保持 0 字节临时文件
                onStop: inst => inst.EmitCompleted(inst.LastOutputPath ?? string.Empty),
                onDispose: inst =>
                {
                    if (inst.DisposeCallCount == 1)
                    {
                        throw new IOException("受控首次停录释放失败");
                    }
                })
        };
        var innerB = new ScreenRecordingService(backendFactory: factoryB);
        var wrapperB = new DelayedFirstStopService(innerB);
        using var vmB = new MainViewModel(wrapperB, new FakeUiTimer(), new FakeWindowInteractionHost(), dirB);

        Assert((await vmB.StartRecordingAsync()).Succeeded, "子场景 B 启动应成功");
        Task<RecordingStopResult> firstStopTask = vmB.StopRecordingAsync();
        try
        {
            RecordingStopResult firstStop = await wrapperB.CapturedFirstStop.Task.WaitAsync(TimeSpan.FromSeconds(5));
            string? retainedPathB = firstStop.OutputFilePath;
            Assert(!string.IsNullOrWhiteSpace(retainedPathB) && File.Exists(retainedPathB), "首次停录释放失败应暂留零字节文件");

            // 在首次 StopAsync 结果尚未返回给 ViewModel 前，模拟同会话已在服务侧完成重试释放并更新快照。
            RecordingStopResult retryDirect = await innerB.StopAsync();
            Assert(!retryDirect.Succeeded && retryDirect.SessionId == firstStop.SessionId, "同会话重试释放应完成");
            Assert(!File.Exists(retainedPathB) && innerB.CurrentSnapshot.AccessibleFilePath is null, "重试释放应已删除零字节文件");
            await WaitUntilAsync(() => vmB.AccessibleFilePath is null && !vmB.CanOpenFileLocation, TimeSpan.FromSeconds(5),
                "等待界面同步重试后的空路径快照");
            string? errorAfterRetryB = vmB.ErrorMessage;

            wrapperB.PublishFirstStopGate.TrySetResult(true);
            await firstStopTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert(vmB.AccessibleFilePath is null && !vmB.HasAccessibleFilePath && !vmB.CanOpenFileLocation,
                $"迟到停录结果绝不能恢复已删除路径，实际 AccessibleFilePath={vmB.AccessibleFilePath}");
            Assert(vmB.ErrorMessage == errorAfterRetryB,
                $"迟到停录结果不应覆盖重试后的最新错误：期望={errorAfterRetryB}，实际={vmB.ErrorMessage}");
        }
        finally
        {
            wrapperB.PublishFirstStopGate.TrySetResult(true);
        }
    }

    /// <summary>
    /// S3-06 Dispatcher 交错回归：旧会话文件被移除后点“定位文件”触发后台回退，等待期间新会话启动并进入超过 15 秒的关窗停录等待；
    /// 旧后台回退晚到后绝不覆盖当前关窗等待提示，同时验证无竞争时的正常定位、回退与可读错误行为仍保持不变。
    /// </summary>
    private static Task T42_S3_06_LateFileLocationFallback_DoesNotOverwriteActiveClosing15sNotice(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T42_S3_06_LateFileNotice");
        return RunOnStaWpfAsync(async dispatcher =>
        {
            var fallbackEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var fallbackRelease = new ManualResetEventSlim();
            bool blockFallback = false;
            bool delayStop = false;

            var factory = new FakeRecorderBackendFactory
            {
                CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                    onRecord: (inst, _, _) =>
                    {
                        inst.WritePayloadBytes(SamplePayload);
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                    },
                    onStop: inst =>
                    {
                        if (!delayStop)
                        {
                            inst.EmitCompleted(inst.LastOutputPath ?? string.Empty);
                        }
                    })
            };

            var service = new ScreenRecordingService(
                backendFactory: factory,
                options: new ScreenRecordingServiceOptions
                {
                    EventDispatcher = action => dispatcher.BeginInvoke(action),
                    StopWaitHintThreshold = TimeSpan.FromMilliseconds(70)
                });

            var host = new FakeWindowInteractionHost
            {
                OnOpenDirectory = _ =>
                {
                    if (blockFallback)
                    {
                        fallbackEntered.TrySetResult(true);
                        Assert(fallbackRelease.Wait(TimeSpan.FromSeconds(5)), "等待回退闸门超时");
                    }
                }
            };

            using var vm = new MainViewModel(service, new FakeUiTimer(), host, dir);

            // 1. 先验证无竞争时的正常定位与回退提示均正常工作。
            Assert((await vm.StartRecordingAsync()).Succeeded, "无竞争验证：启动会话 1 应成功");
            RecordingStopResult stop1 = await vm.StopRecordingAsync();
            Assert(stop1.Succeeded && !string.IsNullOrWhiteSpace(stop1.OutputFilePath), "会话 1 应产出可用 MP4");
            Assert(await vm.OpenAccessibleFileAsync(), "文件存在时正常定位应成功");
            Assert(host.OpenedFileLocations.Count == 1, "正常定位应调用 OpenFileLocation");

            File.Delete(stop1.OutputFilePath!);
            Assert(await vm.OpenAccessibleFileAsync(), "无竞争时文件已删应回退打开所在目录");
            Assert(vm.DetailNotice.Contains("原文件已不存在，已为您打开所在目录"),
                $"无竞争时应显示回退目录提示，实际={vm.DetailNotice}");

            // 2. 交错场景：重新触发会话 1 的后台定位回退并暂扣；期间启动会话 2 并关窗进入超 15 秒（70 ms）停录等待。
            blockFallback = true;
            Task<bool> lateLocateTask = vm.OpenAccessibleFileAsync();
            try
            {
                await fallbackEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                delayStop = true;
                Assert((await vm.StartRecordingAsync()).Succeeded, "会话 2 启动应成功");
                Assert(!vm.HandleWindowClosing() && vm.IsClosingPending, "会话 2 关窗应被拦截并挂起");
                await WaitUntilAsync(() => vm.IsStopWaitDelayed, TimeSpan.FromSeconds(5), "等待会话 2 触发超 15 秒停录提示");

                string noticeBefore = vm.DetailNotice;
                Assert(noticeBefore.Contains("15 秒") && noticeBefore.Contains("自动关闭窗口") && noticeBefore.Contains("强制退出"),
                    $"触发前应展示完整 15 秒关窗等待提示，实际={noticeBefore}");

                // 放行会话 1 迟到的回退反馈：绝不能覆盖会话 2 当前关窗提示！
                fallbackRelease.Set();
                Assert(await lateLocateTask.WaitAsync(TimeSpan.FromSeconds(5)), "旧定位任务本身应完成");

                Assert(vm.CurrentState == RecordingState.Stopping && vm.IsClosingPending && vm.IsStopWaitDelayed,
                    "旧定位返回后会话 2 应仍处于超 15 秒停录关窗等待");
                Assert(vm.DetailNotice == noticeBefore,
                    $"旧定位反馈绝不能覆盖当前关窗提示：期望={noticeBefore}，实际={vm.DetailNotice}");
            }
            finally
            {
                fallbackRelease.Set();
                var lastInstance = factory.CreatedInstances[factory.CreatedInstances.Count - 1];
                lastInstance.EmitCompleted(lastInstance.LastOutputPath ?? string.Empty);
                await WaitUntilAsync(() => service.CurrentState == RecordingState.Idle, TimeSpan.FromSeconds(5), "等待会话 2 收口");
            }

            await WaitUntilAsync(() => host.RequestWindowCloseCount == 1, TimeSpan.FromSeconds(5), "会话 2 收口后应自动请求关窗");
        });
    }

    /// <summary>
    /// VR-UI-001-R1-01 真实 WPF 回归：覆盖默认普通窗、近工作区上限普通窗、
    /// 普通窗展开→最大化→收起→还原，以及最小窗高→最大化→展开→还原→收起四条路径，
    /// 验证窗高对称还原与展开态还原后 LogBox 保持可读可视高度。
    /// </summary>
    private static async Task T43_VR_UI_001_LogDrawerHeightAndMaximizeRoundTrip_RestoresSymmetricHeightAndVisibleLogBox(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T43_VR_UI_001_LogDrawer");
        await RunOnStaWpfAsync(async dispatcher =>
        {
            var factory = new FakeRecorderBackendFactory();
            var service = new ScreenRecordingService(
                backendFactory: factory,
                options: new ScreenRecordingServiceOptions
                {
                    EventDispatcher = action => dispatcher.BeginInvoke(action)
                });

            var window = new MainWindow(
                manualOutputDir: dir,
                recordingService: service)
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = 40,
                Top = 40
            };

            try
            {
                window.Show();
                await WaitUntilAsync(() => window.IsLoaded && window.ActualHeight > 0, TimeSpan.FromSeconds(5), "等待 MainWindow 加载完成");

                var toggle = (System.Windows.Controls.Primitives.ToggleButton)window.FindName("LogToggleButton");
                var logBox = (TextBox)window.FindName("LogBox");
                Assert(toggle is not null && logBox is not null, "应能定位 LogToggleButton 与 LogBox");

                static async Task SettleUiAsync() => await Task.Delay(80);
                static bool ApproxEqual(double a, double b) => Math.Abs(a - b) <= 2.0;

                // 路径 1：默认普通窗（400 DIP）展开 → 收起对称还原。
                double defaultHeight = window.ActualHeight;
                toggle!.IsChecked = true;
                await SettleUiAsync();
                double expandedDefaultHeight = window.ActualHeight;
                Assert(expandedDefaultHeight > defaultHeight + 100, $"默认窗展开应增高：before={defaultHeight}, after={expandedDefaultHeight}");
                Assert(logBox!.ActualHeight >= 60, $"默认窗展开后 LogBox 应可见可读：ActualHeight={logBox.ActualHeight}");

                toggle.IsChecked = false;
                await SettleUiAsync();
                Assert(ApproxEqual(window.ActualHeight, defaultHeight), $"默认窗收起应对称还原：expected={defaultHeight}, actual={window.ActualHeight}");

                // 路径 2：近工作区上限普通窗展开 → 收起对称还原。
                double nearMaxBase = Math.Max(520.0, SystemParameters.WorkArea.Height - 100.0);
                window.Height = nearMaxBase;
                await SettleUiAsync();
                double actualNearMaxBase = window.ActualHeight;

                toggle.IsChecked = true;
                await SettleUiAsync();
                toggle.IsChecked = false;
                await SettleUiAsync();
                Assert(ApproxEqual(window.ActualHeight, actualNearMaxBase),
                    $"近工作区上限普通窗收起应对称还原：expected={actualNearMaxBase}, actual={window.ActualHeight}");

                // 路径 3（反向最大化）：默认窗展开 → 最大化 → 最大化时收起 → 还原，应恢复展开前高度。
                window.Height = defaultHeight;
                await SettleUiAsync();
                double reverseBase = window.ActualHeight;

                toggle.IsChecked = true;
                await SettleUiAsync();
                window.WindowState = WindowState.Maximized;
                await SettleUiAsync();
                toggle.IsChecked = false;
                await SettleUiAsync();
                window.WindowState = WindowState.Normal;
                await WaitUntilAsync(() => window.WindowState == WindowState.Normal && ApproxEqual(window.ActualHeight, reverseBase),
                    TimeSpan.FromSeconds(3),
                    $"普通窗展开后最大化收起再还原应恢复展开前高度（expected={reverseBase}, actual={window.ActualHeight}）");

                // 路径 4（正向最小窗最大化）：最小窗高（350 DIP）→ 最大化 → 最大化时展开 → 还原（LogBox 必须可读）→ 收起恢复最小窗高。
                window.Height = 350.0;
                await SettleUiAsync();
                double minBase = window.ActualHeight;

                window.WindowState = WindowState.Maximized;
                await SettleUiAsync();
                toggle.IsChecked = true;
                await SettleUiAsync();
                window.WindowState = WindowState.Normal;
                await WaitUntilAsync(() => window.WindowState == WindowState.Normal && logBox.ActualHeight >= 60,
                    TimeSpan.FromSeconds(3),
                    $"最小窗高最大化展开后还原应保有可读日志区（Height={window.ActualHeight}, LogBox={logBox.ActualHeight}）");

                toggle.IsChecked = false;
                await SettleUiAsync();
                Assert(ApproxEqual(window.ActualHeight, minBase),
                    $"最小窗高展开还原后再收起应恢复原最小窗高：expected={minBase}, actual={window.ActualHeight}");
            }
            finally
            {
                window.Close();
            }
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
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>
    /// 延迟 StartAsync 结果返回的服务包装器，用于 S3-04 精确复现同会话旧启动结果晚于释放重试。
    /// </summary>
    private sealed class DelayedStartService(IScreenRecordingService inner) : IScreenRecordingService
    {
        public TaskCompletionSource<RecordingStartResult> CapturedStartResult { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> PublishGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public RecordingState CurrentState => inner.CurrentState;
        public RecordingSessionSnapshot CurrentSnapshot => inner.CurrentSnapshot;
        public event EventHandler<RecordingSessionSnapshot>? StateChanged { add => inner.StateChanged += value; remove => inner.StateChanged -= value; }
        public event EventHandler<string>? DiagnosticLogged { add => inner.DiagnosticLogged += value; remove => inner.DiagnosticLogged -= value; }

        public async Task<RecordingStartResult> StartAsync(RecordingConfig config, string? nativeLogPath = null, CancellationToken cancellationToken = default)
        {
            RecordingStartResult result = await inner.StartAsync(config, nativeLogPath, cancellationToken);
            CapturedStartResult.TrySetResult(result);
            await PublishGate.Task;
            return result;
        }

        public Task<RecordingStopResult> StopAsync() => inner.StopAsync();
    }

    /// <summary>
    /// 延迟首次 StopAsync 结果返回的服务包装器，用于 S3-04 精确复现同会话旧停录结果晚于释放重试。
    /// </summary>
    private sealed class DelayedFirstStopService(IScreenRecordingService inner) : IScreenRecordingService
    {
        private int _stopCount;
        public TaskCompletionSource<RecordingStopResult> CapturedFirstStop { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> PublishFirstStopGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public RecordingState CurrentState => inner.CurrentState;
        public RecordingSessionSnapshot CurrentSnapshot => inner.CurrentSnapshot;
        public event EventHandler<RecordingSessionSnapshot>? StateChanged { add => inner.StateChanged += value; remove => inner.StateChanged -= value; }
        public event EventHandler<string>? DiagnosticLogged { add => inner.DiagnosticLogged += value; remove => inner.DiagnosticLogged -= value; }

        public Task<RecordingStartResult> StartAsync(RecordingConfig config, string? nativeLogPath = null, CancellationToken cancellationToken = default) =>
            inner.StartAsync(config, nativeLogPath, cancellationToken);

        public async Task<RecordingStopResult> StopAsync()
        {
            RecordingStopResult result = await inner.StopAsync();
            if (Interlocked.Increment(ref _stopCount) == 1)
            {
                CapturedFirstStop.TrySetResult(result);
                await PublishFirstStopGate.Task;
            }
            return result;
        }
    }
}
