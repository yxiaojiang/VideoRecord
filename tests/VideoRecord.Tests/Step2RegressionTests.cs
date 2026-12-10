using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using VideoRecord.App.Models;
using VideoRecord.App.Services;

namespace VideoRecord.Tests;

/// <summary>
/// VR-CORE-001 第 2 步第 1 轮审核问题（S2-01 ~ S2-05）的专项回归测试集。
/// 职责：独立复现并断言启动确认紧跟终态、释放/刷盘失败资源归属与恢复、慢预检不阻塞调用线程、以及锁外诊断派发。
/// 依赖：依赖 ScreenRecordingService、RecordingFileCommitter 与 FakeRecorderBackend。
/// 生命周期边界：由 Program.Main 注册执行，每个用例使用独立子目录。
/// </summary>
internal static class Step2RegressionTests
{
    public static IReadOnlyList<(string Name, Func<Func<string, string>, Task> Action)> GetAll() =>
        new (string, Func<Func<string, string>, Task>)[]
        {
            ("T17_S2_01_StartConfirmedImmediatelyFollowedByTerminal", T17_S2_01_StartConfirmedImmediatelyFollowedByTerminal),
            ("T18_S2_02_RecorderDisposeThrows_RetainsOwnershipBlocksReentryAndRecovers", T18_S2_02_RecorderDisposeThrows_RetainsOwnershipBlocksReentryAndRecovers),
            ("T19_S2_02_StreamFlushThrows_StillDisposesStreamNoMiscommitAndAllowsRetry", T19_S2_02_StreamFlushThrows_StillDisposesStreamNoMiscommitAndAllowsRetry),
            ("T20_S2_03_SlowPreStartDoesNotBlockCaller_StopDuringPreStartAbortsCleanly", T20_S2_03_SlowPreStartDoesNotBlockCaller_StopDuringPreStartAbortsCleanly),
            ("T21_S2_05_DiagnosticLoggedOutsideLock_NoDeadlockOnCrossThreadRead", T21_S2_05_DiagnosticLoggedOutsideLock_NoDeadlockOnCrossThreadRead),
            ("T22_S2_01_DelayedRecordingPublish_DoesNotOverwriteTerminalAndMatchesSession", T22_S2_01_DelayedRecordingPublish_DoesNotOverwriteTerminalAndMatchesSession),
            ("T23_S2_02_RealAdapterDisposeFailure_BlocksNoOpRetryAndRetainsOwnership", T23_S2_02_RealAdapterDisposeFailure_BlocksNoOpRetryAndRetainsOwnership),
            ("T24_S2_04_RepeatedCustomOutDir_AllocatesUniqueRunSubdirAndPreservesHashes", T24_S2_04_RepeatedCustomOutDir_AllocatesUniqueRunSubdirAndPreservesHashes),
            ("T25_S2_05_ClockProviderOutsideLock_NoDeadlockOnCrossThreadRead", T25_S2_05_ClockProviderOutsideLock_NoDeadlockOnCrossThreadRead),
            ("T26_S2_01_DirectDispatchTwoSubscribers_MonotonicOrderSameAndCrossSession", T26_S2_01_DirectDispatchTwoSubscribers_MonotonicOrderSameAndCrossSession),
            ("T27_S2_01_ResubscribeAndReplaceSubscriber_IsolatesPreSubscriptionQueuedActions", T27_S2_01_ResubscribeAndReplaceSubscriber_IsolatesPreSubscriptionQueuedActions),
            ("T28_S2_06_MulticastUnsubscribe_MatchesStandardContiguousLastOccurrence", T28_S2_06_MulticastUnsubscribe_MatchesStandardContiguousLastOccurrence)
        };

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static async Task T17_S2_01_StartConfirmedImmediatelyFollowedByTerminal(Func<string, string> createCaseDir)
    {
        // 子场景 A：Record() 返回前依次发出 Recording 和 OnRecordingFailed。
        string dirA = createCaseDir("T17A_StartThenImmediateFail");
        var statesA = new List<RecordingState>();
        int idxA = 0;

        var factoryA = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) =>
            {
                if (idxA++ == 0)
                {
                    return new FakeRecorderInstance(onRecord: (inst, _, _) =>
                    {
                        inst.WritePayloadBytes(Encoding.UTF8.GetBytes("IMMEDIATE-FAIL-BYTES"));
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                        inst.EmitFailed("启动确认紧跟失败");
                    });
                }

                return new FakeRecorderInstance(
                    onRecord: (inst, _, _) =>
                    {
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                        inst.WritePayloadBytes(Encoding.UTF8.GetBytes("RETRY-AFTER-S2-01"));
                    },
                    onStop: inst => inst.EmitCompleted());
            }
        };

        var serviceA = new ScreenRecordingService(factoryA);
        serviceA.StateChanged += (_, snap) => statesA.Add(snap.State);

        var startA = await serviceA.StartAsync(new RecordingConfig { OutputDirectory = dirA });
        Assert(!startA.Succeeded, "启动确认紧跟失败时，StartAsync 不得返回成功");
        Assert(startA.FinalState == RecordingState.Error && serviceA.CurrentState == RecordingState.Error,
            $"最终状态应为 Error，实际：Result={startA.FinalState}, Service={serviceA.CurrentState}");
        Assert(!statesA.Contains(RecordingState.Recording), "已失败会话绝不得发布 Recording 状态");
        Assert(factoryA.CreatedInstances[0].DisposeCallCount == 1, "应自动执行且仅执行 1 次后台 Dispose");
        Assert(!string.IsNullOrWhiteSpace(startA.AccessibleFilePath)
            && startA.AccessibleFilePath!.IndexOf("_incomplete", StringComparison.OrdinalIgnoreCase) >= 0
            && File.Exists(startA.AccessibleFilePath), "非空产物应保留为 _incomplete");

        // 无需手动 StopAsync，可直接重试会话 #2。
        var retryA = await serviceA.StartAsync(new RecordingConfig { OutputDirectory = dirA });
        Assert(retryA.Succeeded && retryA.SessionId == 2, "收尾后应可直接重试");
        var stopRetryA = await serviceA.StopAsync();
        Assert(stopRetryA.Succeeded, "重试会话应正常提交");

        // 子场景 B：Record() 返回前依次发出 Recording 和提前 OnRecordingComplete。
        string dirB = createCaseDir("T17B_StartThenImmediateComplete");
        var statesB = new List<RecordingState>();
        var factoryB = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(onRecord: (inst, _, _) =>
            {
                inst.WritePayloadBytes(Encoding.UTF8.GetBytes("IMMEDIATE-COMPLETE-BYTES"));
                inst.EmitStatus(BackendRecorderStatus.Recording);
                inst.EmitCompleted();
            })
        };

        var serviceB = new ScreenRecordingService(factoryB);
        serviceB.StateChanged += (_, snap) => statesB.Add(snap.State);

        var startB = await serviceB.StartAsync(new RecordingConfig { OutputDirectory = dirB });
        Assert(!startB.Succeeded, "启动确认时已提前结束，StartAsync 不应谎称当前处于录制中");
        Assert(startB.FinalState == RecordingState.Idle && serviceB.CurrentState == RecordingState.Idle,
            $"提前完成提交后状态应为 Idle，实际：Result={startB.FinalState}, Service={serviceB.CurrentState}");
        Assert(!statesB.Contains(RecordingState.Recording), "提前完成时不应发布 Recording 状态");
        Assert(factoryB.CreatedInstances[0].DisposeCallCount == 1, "提前完成应只收尾并释放 1 次");
        Assert(!string.IsNullOrWhiteSpace(startB.AccessibleFilePath) && File.Exists(startB.AccessibleFilePath),
            "提前完成的有效非空产物应已完成无覆盖提交");
    }

    private static async Task T18_S2_02_RecorderDisposeThrows_RetainsOwnershipBlocksReentryAndRecovers(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T18_RecorderDisposeThrows");
        bool throwOnDispose = true;
        TrackingFlushStream? trackedStream = null;
        int idx = 0;

        var committer = new RecordingFileCommitter(
            streamDecorator: raw =>
            {
                var wrapper = new TrackingFlushStream(raw, throwOnFlush: false);
                if (idx == 1)
                {
                    trackedStream = wrapper;
                }
                return wrapper;
            });

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) =>
            {
                int current = idx++;
                if (current == 0)
                {
                    return new FakeRecorderInstance(
                        onRecord: (inst, _, _) =>
                        {
                            inst.EmitStatus(BackendRecorderStatus.Recording);
                            inst.WritePayloadBytes(Encoding.UTF8.GetBytes("DISPOSE-THROW-DATA"));
                        },
                        onStop: inst => inst.EmitCompleted(),
                        onDispose: _ =>
                        {
                            if (throwOnDispose)
                            {
                                throw new InvalidOperationException("模拟原生 Recorder.Dispose() 异常");
                            }
                        });
                }

                return new FakeRecorderInstance(
                    onRecord: (inst, _, _) =>
                    {
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                        inst.WritePayloadBytes(Encoding.UTF8.GetBytes("SESSION-2-AFTER-RECOVERY"));
                    },
                    onStop: inst => inst.EmitCompleted());
            }
        };

        var service = new ScreenRecordingService(factory, committer);
        var s1 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(s1.Succeeded, "会话 #1 应启动");
        // 注意：streamDecorator 在 CreateRecorder 之前被调用，直接从 factory 实例拿到已打开流。
        trackedStream = factory.CreatedInstances[0].LastOutputStream as TrackingFlushStream;
        Assert(trackedStream is not null, "应获取到受监控的独占流");

        var stop1 = await service.StopAsync();
        Assert(!stop1.Succeeded && stop1.IsOutcomeUnknown && stop1.FinalState == RecordingState.Error,
            $"Dispose 异常应返回 Unknown=True / Error，实际：Succeeded={stop1.Succeeded}, Unknown={stop1.IsOutcomeUnknown}, State={stop1.FinalState}");
        Assert(!trackedStream!.IsDisposed, "原生释放未确认前，独占流必须保持打开，绝不可提前关闭");
        Assert(string.Equals(stop1.OutputFilePath, s1.TempFilePath, StringComparison.OrdinalIgnoreCase),
            "释放未确认时应报告并保留原临时文件路径");
        Assert(Directory.GetFiles(dir, "Record_*.mp4").Length == 0, "释放未确认时绝不可误提交为正式 MP4");

        // 此时仍有未释放资源，重入 StartAsync 必须被拒绝！
        var blockedStart = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(!blockedStart.Succeeded && blockedStart.RejectedByReentrancy,
            "存在未确认释放的旧会话资源时，StartAsync 必须被重入保护拒绝");

        // 恢复路径：允许再次 Dispose 成功，调用 StopAsync 重试释放。
        throwOnDispose = false;
        var recoverStop = await service.StopAsync();
        Assert(!recoverStop.Succeeded && recoverStop.IsOutcomeUnknown && recoverStop.FinalState == RecordingState.Error,
            "重试释放因先前结果未知，绝不可误提交为成功");
        Assert(trackedStream.IsDisposed, "重试释放确认成功后，独占流应被关闭");
        Assert(!string.IsNullOrWhiteSpace(recoverStop.OutputFilePath)
            && recoverStop.OutputFilePath!.IndexOf("_incomplete", StringComparison.OrdinalIgnoreCase) >= 0
            && File.Exists(recoverStop.OutputFilePath), "恢复后应将非空产物保留为 _incomplete");

        // 恢复完成后允许开启新录制！
        var s2 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(s2.Succeeded && s2.SessionId == 2, "重试释放恢复后应允许启动新会话");
        var r2 = await service.StopAsync();
        Assert(r2.Succeeded, "恢复后的新会话应可正常提交");
    }

    private static async Task T19_S2_02_StreamFlushThrows_StillDisposesStreamNoMiscommitAndAllowsRetry(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T19_StreamFlushThrows");
        TrackingFlushStream? firstStream = null;
        int streamIndex = 0;

        var committer = new RecordingFileCommitter(
            streamDecorator: raw =>
            {
                bool isFirst = streamIndex++ == 0;
                var wrapped = new TrackingFlushStream(raw, throwOnFlush: false);
                if (isFirst)
                {
                    firstStream = wrapped;
                }
                return wrapped;
            });

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                    inst.WritePayloadBytes(Encoding.UTF8.GetBytes("FLUSH-FAIL-BYTES"));
                },
                onStop: inst => inst.EmitCompleted())
        };

        var service = new ScreenRecordingService(factory, committer);
        var s1 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(s1.Succeeded, $"会话 #1 应启动，实际错误：{s1.ErrorMessage}");

        // 启动并写入载荷完成后，注入收尾阶段刷盘 Flush() 异常。
        firstStream!.ThrowOnFlush = true;

        var stop1 = await service.StopAsync();
        Assert(firstStream is not null && firstStream.IsDisposed && firstStream.DisposeCount == 1,
            "即使 Flush() 抛异常，流 Dispose() 也必须执行 1 次以防句柄泄漏");
        Assert(!stop1.Succeeded && stop1.FinalState == RecordingState.Error,
            "Flush() 失败绝不可误提交为成功 Idle");
        Assert(!string.IsNullOrWhiteSpace(stop1.OutputFilePath)
            && stop1.OutputFilePath!.IndexOf("_incomplete", StringComparison.OrdinalIgnoreCase) >= 0
            && File.Exists(stop1.OutputFilePath), "Flush 失败后原生与流已释放，应保留为 _incomplete 而非正式 MP4");

        // 验证句柄已彻底关闭，可直接重命名或重试。
        var s2 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(s2.Succeeded && s2.SessionId == 2, "Flush 失败清理完成后应允许直接重试");
        var stop2 = await service.StopAsync();
        Assert(stop2.Succeeded, "重试会话应正常提交");
    }

    private static async Task T20_S2_03_SlowPreStartDoesNotBlockCaller_StopDuringPreStartAbortsCleanly(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T20_SlowPreStartNonBlocking");
        var preCheckEntered = new ManualResetEventSlim();
        var allowPreCheckFinish = new ManualResetEventSlim();
        int validateCall = 0;

        var factory = new FakeRecorderBackendFactory
        {
            ValidateDevicesHandler = _ =>
            {
                if (Interlocked.Increment(ref validateCall) == 1)
                {
                    preCheckEntered.Set();
                    allowPreCheckFinish.Wait(5000);
                }
                return new ResolvedCaptureDevices(@"\\.\DISPLAY1", "Default Loopback", "id-1");
            },
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                    inst.WritePayloadBytes(Encoding.UTF8.GetBytes("AFTER-SLOW-ABORT-OK"));
                },
                onStop: inst => inst.EmitCompleted())
        };

        var service = new ScreenRecordingService(factory);

        // 测量 StartAsync 同步返回 Task 的耗时：即使预检被阻塞，绝不可阻塞调用线程（WPF Dispatcher）。
        var sw = Stopwatch.StartNew();
        Task<RecordingStartResult> startTask = service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        sw.Stop();

        Assert(sw.ElapsedMilliseconds < 100, $"StartAsync 不应同步阻塞调用线程，实际同步耗时 {sw.ElapsedMilliseconds} ms");
        Assert(preCheckEntered.Wait(3000), "后台线程应进入设备预检");
        Assert(service.CurrentState == RecordingState.Starting, "预检期间状态应为 Starting");

        // 预检阻塞期间，调用线程仍可立即发起 StopAsync（模拟关窗/取消）。
        Task<RecordingStopResult> stopTask = service.StopAsync();
        allowPreCheckFinish.Set();

        var startRes = await startTask;
        var stopRes = await stopTask;
        Assert(!startRes.Succeeded && startRes.FinalState == RecordingState.Error, "预检期收到停止应中止启动");
        Assert(!stopRes.Succeeded && stopRes.FinalState == RecordingState.Error, "挂起的 StopAsync 应获得一致的中止结果");
        Assert(factory.CreatedInstances.Count == 0, "预检期已请求停止，不应继续创建 Recorder");
        Assert(Directory.GetFiles(dir).Length == 0, "预检期中止不得残留任何临时文件");

        // 随后正常启动应成功。
        var s2 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(s2.Succeeded && s2.SessionId == 2, "中止后应可正常启动新会话");
        var r2 = await service.StopAsync();
        Assert(r2.Succeeded, "新会话应正常提交");
    }

    private static async Task T21_S2_05_DiagnosticLoggedOutsideLock_NoDeadlockOnCrossThreadRead(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T21_DiagnosticOutsideLock");
        var releaseStop = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int diagnosticCount = 0;

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                    inst.WritePayloadBytes(Encoding.UTF8.GetBytes("LOCK-FREE-DIAGNOSTIC"));
                },
                onStop: inst =>
                {
                    _ = Task.Run(async () =>
                    {
                        await releaseStop.Task;
                        inst.EmitCompleted();
                    });
                })
        };

        var service = new ScreenRecordingService(factory);
        service.DiagnosticLogged += (_, _) =>
        {
            Interlocked.Increment(ref diagnosticCount);
            // 若服务在持有 _syncRoot 时调用 DiagnosticLogged，此处的跨线程读取必然无法获取 _syncRoot 而超时死锁。
            bool readCompleted = Task.Run(() =>
            {
                _ = service.CurrentState;
                _ = service.CurrentSnapshot;
            }).Wait(TimeSpan.FromSeconds(2));

            if (!readCompleted)
            {
                throw new TimeoutException("检测到在 _syncRoot 锁内派发 DiagnosticLogged 导致跨线程读取死锁！");
            }
        };

        var s1 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(s1.Succeeded, "会话 #1 应启动");

        // 触发重入拒绝路径（原锁内派发点 1）。
        var reenter = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(!reenter.Succeeded && reenter.RejectedByReentrancy, "录制中重入应被拒绝且不死锁");

        // 触发重复 StopAsync 路径（原锁内派发点 2）。
        var stop1 = service.StopAsync();
        var stop2 = service.StopAsync();
        releaseStop.TrySetResult(true);
        var results = await Task.WhenAll(stop1, stop2);
        Assert(results.All(r => r.Succeeded), "重复 StopAsync 应安全复用且不死锁");
        Assert(diagnosticCount >= 5, $"应收到多条锁外派发的诊断日志，实际={diagnosticCount}");
    }

    private static async Task T22_S2_01_DelayedRecordingPublish_DoesNotOverwriteTerminalAndMatchesSession(Func<string, string> createCaseDir)
    {
        // 子场景 A：录制态通知入队前失败终态已完成清理，断言旧 Recording 无法覆盖终态、收尾一次、启动结果与本会话一致。
        string dirA = createCaseDir("T22A_DelayedRecordingPublish");
        var dispatchQueue = new ConcurrentQueue<Action>();
        var observations = new List<(long SessionId, RecordingState State, long Version)>();
        var terminalRecorder = new FakeRecorderInstance(onRecord: (recorder, _, _) =>
        {
            recorder.WritePayloadBytes(Encoding.UTF8.GetBytes("S2-01-DELAYED-PUBLISH"));
            recorder.EmitStatus(BackendRecorderStatus.Recording);
        });

        ScreenRecordingService? service = null;
        int delayOnce = 0;
        service = new ScreenRecordingService(
            new FakeRecorderBackendFactory
            {
                CreateRecorderHandler = (_, _) => terminalRecorder
            },
            options: new ScreenRecordingServiceOptions
            {
                EventDispatcher = action =>
                {
                    if (service!.CurrentState == RecordingState.Recording &&
                        Interlocked.Exchange(ref delayOnce, 1) == 0)
                    {
                        Task.Run(async () =>
                        {
                            terminalRecorder.EmitFailed("状态入队前到达的失败终态");
                            await service.StopAsync();
                        }).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
                    }
                    dispatchQueue.Enqueue(action);
                }
            });

        service.StateChanged += (_, snap) => observations.Add((snap.SessionId, snap.State, snap.Version));
        var startRes = await service.StartAsync(new RecordingConfig { OutputDirectory = dirA });
        while (dispatchQueue.TryDequeue(out var deliver))
        {
            deliver();
        }

        Assert(!startRes.Succeeded && startRes.SessionId == 1 && startRes.FinalState == RecordingState.Error,
            $"启动结果应与本会话失败终态一致，实际：Succeeded={startRes.Succeeded}, SessionId={startRes.SessionId}, FinalState={startRes.FinalState}");
        Assert(service.CurrentState == RecordingState.Error, $"服务状态应为 Error，实际={service.CurrentState}");
        Assert(terminalRecorder.DisposeCallCount == 1, $"应仅收尾释放 1 次，实际={terminalRecorder.DisposeCallCount}");
        Assert(observations.Count > 0 && observations[observations.Count - 1].State == RecordingState.Error,
            $"最后观察到的状态必须为 Error，不能被旧 Recording 覆盖，实际序列={string.Join(",", observations.Select(o => o.State))}");
        Assert(!observations.Any(o => o.State == RecordingState.Recording),
            $"旧 Recording 快照在 Error 之后执行时必须被过滤，实际序列={string.Join(",", observations.Select(o => o.State))}");

        // 子场景 B：跨会话过期快照过滤（会话 #1 的延迟动作在会话 #2 启动并派发后才执行，绝不可覆盖会话 #2）。
        string dirB = createCaseDir("T22B_CrossSessionStaleSnapshot");
        var heldSession1Actions = new List<Action>();
        var liveObservations = new List<(long SessionId, RecordingState State)>();
        int createdIdx = 0;
        ScreenRecordingService? crossService = null;
        crossService = new ScreenRecordingService(
            new FakeRecorderBackendFactory
            {
                CreateRecorderHandler = (_, _) =>
                {
                    int idx = Interlocked.Increment(ref createdIdx);
                    return new FakeRecorderInstance(
                        onRecord: (rec, _, _) =>
                        {
                            rec.WritePayloadBytes(Encoding.UTF8.GetBytes($"CROSS-SESSION-{idx}"));
                            rec.EmitStatus(BackendRecorderStatus.Recording);
                        },
                        onStop: rec => rec.EmitCompleted());
                }
            },
            options: new ScreenRecordingServiceOptions
            {
                EventDispatcher = action =>
                {
                    if (crossService!.CurrentSnapshot.SessionId == 1)
                    {
                        heldSession1Actions.Add(action);
                    }
                    else
                    {
                        action();
                    }
                }
            });

        crossService.StateChanged += (_, snap) => liveObservations.Add((snap.SessionId, snap.State));
        var s1 = await crossService.StartAsync(new RecordingConfig { OutputDirectory = dirB });
        Assert(s1.Succeeded && s1.SessionId == 1, "会话 #1 应启动");
        var stop1 = await crossService.StopAsync();
        Assert(stop1.Succeeded, "会话 #1 应正常结束");

        var s2 = await crossService.StartAsync(new RecordingConfig { OutputDirectory = dirB });
        Assert(s2.Succeeded && s2.SessionId == 2, "会话 #2 应启动");

        // 此时补发会话 #1 滞留的全部旧快照动作，必须全部被过滤。
        int countBeforeReplay = liveObservations.Count;
        foreach (var staleAction in heldSession1Actions)
        {
            staleAction();
        }
        Assert(liveObservations.Count == countBeforeReplay && liveObservations[liveObservations.Count - 1] == (2, RecordingState.Recording),
            "会话 #1 滞留快照绝不可在会话 #2 派发后被消费覆盖");

        var stop2 = await crossService.StopAsync();
        Assert(stop2.Succeeded, "会话 #2 应正常提交");
    }

    private static async Task T23_S2_02_RealAdapterDisposeFailure_BlocksNoOpRetryAndRetainsOwnership(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T23_RealAdapterDisposeFailure");
        var productionType = typeof(ScreenRecorderLibBackendFactory)
            .GetNestedType("ScreenRecorderLibInstance", BindingFlags.NonPublic)!;

        // 跳过真实原生 Recorder 构造，复现真实适配器在原生 Dispose() 前发生异常且无法确认释放的场景。
        var realAdapter = (IRecorderInstance)FormatterServices.GetUninitializedObject(productionType);
        var failingWrapper = new FakeRecorderInstance(
            onRecord: (recorder, _, _) =>
            {
                recorder.WritePayloadBytes(Encoding.UTF8.GetBytes("REAL-ADAPTER-UNCONFIRMED"));
                recorder.EmitStatus(BackendRecorderStatus.Recording);
            },
            onStop: recorder => recorder.EmitCompleted(),
            onDispose: _ => realAdapter.Dispose());

        var service = new ScreenRecordingService(new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => failingWrapper
        });

        var start1 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start1.Succeeded, "会话 #1 应启动");
        Stream? retainedStream = failingWrapper.LastOutputStream;
        Assert(retainedStream is not null, "应获取到会话 #1 的独占流");

        try
        {
            var firstStop = await service.StopAsync();
            Assert(!firstStop.Succeeded && firstStop.IsOutcomeUnknown && firstStop.FinalState == RecordingState.Error,
                "真实适配器首轮释放异常应返回 Error 且 IsOutcomeUnknown=True");
            Assert(firstStop.DisposeCount == 0 && !realAdapter.IsDisposeConfirmed,
                "首轮释放异常后累计成功释放次数必须为 0 且适配器未确认释放");
            Assert(retainedStream!.CanWrite, "首轮释放未确认时独占流必须保持打开");
            Assert(Directory.GetFiles(dir, "*_incomplete*.mp4").Length == 0, "未确认释放时绝不可移动为 _incomplete");

            var blockedAfterFirst = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
            Assert(!blockedAfterFirst.Succeeded && blockedAfterFirst.RejectedByReentrancy,
                "首轮释放未确认时必须拒绝新会话");

            // 二次 StopAsync 重试：真实适配器绝不可把无操作重试当成释放成功！
            var retryStop = await service.StopAsync();
            Assert(!retryStop.Succeeded && retryStop.IsOutcomeUnknown && retryStop.FinalState == RecordingState.Error,
                "真实适配器二次重试释放仍必须报告失败与结果未知");
            Assert(retryStop.DisposeCount == 0 && !realAdapter.IsDisposeConfirmed,
                $"二次重试不得谎报成功释放，实际 DisposeCount={retryStop.DisposeCount}, Confirmed={realAdapter.IsDisposeConfirmed}");
            Assert(retainedStream.CanWrite, "二次重试仍未确认释放时，独占流必须继续保持打开");
            Assert(Directory.GetFiles(dir, "*_incomplete*.mp4").Length == 0,
                "二次重试仍未确认释放时，临时文件绝不可被移为 _incomplete");

            var blockedAfterRetry = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
            Assert(!blockedAfterRetry.Succeeded && blockedAfterRetry.RejectedByReentrancy,
                "二次重试仍未确认释放时，必须继续维持重入保护");
        }
        finally
        {
            // 测试收尾手动关闭受控注入遗留的测试文件流，防止测试进程持有句柄。
            retainedStream?.Dispose();
        }
    }

    private static Task T24_S2_04_RepeatedCustomOutDir_AllocatesUniqueRunSubdirAndPreservesHashes(Func<string, string> createCaseDir)
    {
        string customRoot = createCaseDir("T24_RepeatedCustomOutDir");
        string preExistingDir = Path.Combine(customRoot, "T12_CommitCompletedFile_ExistingTarget_IncrementsSuffixWithoutOverwrite");
        Directory.CreateDirectory(preExistingDir);
        string sentinelFile = Path.Combine(preExistingDir, "Record_20261209_100100.mp4");
        File.WriteAllText(sentinelFile, "REVIEW-SENTINEL-DO-NOT-OVERWRITE");
        string sentinelHashBefore = ComputeSha256(sentinelFile);

        string runDir1 = Program.ResolveRunOutputDirectory(customRoot, runReal: false);
        string run1CaseDir = Path.Combine(runDir1, "T12_CommitCompletedFile_ExistingTarget_IncrementsSuffixWithoutOverwrite");
        Directory.CreateDirectory(run1CaseDir);
        string run1File = Path.Combine(run1CaseDir, "Record_20261209_100100.mp4");
        File.WriteAllText(run1File, "RUN-1-EVIDENCE");
        string run1HashBefore = ComputeSha256(run1File);

        string runDir2 = Program.ResolveRunOutputDirectory(customRoot, runReal: false);
        string run2CaseDir = Path.Combine(runDir2, "T12_CommitCompletedFile_ExistingTarget_IncrementsSuffixWithoutOverwrite");
        Directory.CreateDirectory(run2CaseDir);
        string run2File = Path.Combine(run2CaseDir, "Record_20261209_100100.mp4");
        File.WriteAllText(run2File, "RUN-2-EVIDENCE");

        Assert(!string.Equals(runDir1, runDir2, StringComparison.OrdinalIgnoreCase),
            $"同 --out-dir 连续两次运行必须分配不同子目录：{runDir1} vs {runDir2}");
        Assert(runDir1.StartsWith(customRoot, StringComparison.OrdinalIgnoreCase) &&
            runDir2.StartsWith(customRoot, StringComparison.OrdinalIgnoreCase),
            "两次运行的唯一子目录均应位于指定的 --out-dir 根目录下");
        Assert(string.Equals(sentinelHashBefore, ComputeSha256(sentinelFile), StringComparison.Ordinal),
            "指定根目录下已有证据文件的 SHA-256 绝不可被覆盖改写");
        Assert(string.Equals(run1HashBefore, ComputeSha256(run1File), StringComparison.Ordinal),
            "首次运行的证据文件 SHA-256 在二次运行后必须保持完全不变");

        return Task.CompletedTask;
    }

    private static async Task T25_S2_05_ClockProviderOutsideLock_NoDeadlockOnCrossThreadRead(Func<string, string> createCaseDir)
    {
        string dir = createCaseDir("T25_ClockOutsideLock");
        ScreenRecordingService? timedService = null;
        bool clockReadBlocked = false;
        int clockCalls = 0;

        timedService = new ScreenRecordingService(
            new FakeRecorderBackendFactory
            {
                CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                    onRecord: (rec, _, _) =>
                    {
                        rec.EmitStatus(BackendRecorderStatus.Recording);
                        rec.WritePayloadBytes(Encoding.UTF8.GetBytes("LOCK-FREE-CLOCK"));
                    },
                    onStop: rec => rec.EmitCompleted())
            },
            options: new ScreenRecordingServiceOptions
            {
                LocalNowProvider = () =>
                {
                    Interlocked.Increment(ref clockCalls);
                    clockReadBlocked = !Task.Run(() =>
                    {
                        _ = timedService!.CurrentState;
                        _ = timedService!.CurrentSnapshot;
                    }).Wait(TimeSpan.FromSeconds(1));
                    return new DateTime(2026, 12, 9, 10, 30, 0);
                }
            });

        var start = await timedService.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start.Succeeded, $"外部时钟在锁外执行时启动应成功，实际错误：{start.ErrorMessage}");
        Assert(clockCalls == 1, $"应调用外部时钟 1 次，实际={clockCalls}");
        Assert(!clockReadBlocked, "在 LocalNowProvider 内跨线程读取 CurrentSnapshot 不得被会话锁阻塞！");

        var stop = await timedService.StopAsync();
        Assert(stop.Succeeded, "正常停录提交应成功");
    }

    private static async Task T26_S2_01_DirectDispatchTwoSubscribers_MonotonicOrderSameAndCrossSession(Func<string, string> createCaseDir)
    {
        foreach (bool crossSession in new[] { false, true })
        {
            string dir = createCaseDir(crossSession ? "T26B_DirectTwoSubCrossSession" : "T26A_DirectTwoSubSameSession");
            var firstEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var letFirstComplete = new ManualResetEventSlim();
            var sub1Received = new ConcurrentQueue<(long SessionId, RecordingState State, long Version)>();
            var sub2Received = new ConcurrentQueue<(long SessionId, RecordingState State, long Version)>();
            int created = 0;

            FakeRecorderInstance MakeRecorder(byte payload) => new(
                onRecord: (rec, _, _) =>
                {
                    rec.WritePayloadBytes(new[] { payload });
                    rec.EmitStatus(BackendRecorderStatus.Recording);
                },
                onStop: rec => rec.EmitCompleted());

            var rec1 = MakeRecorder(1);
            var rec2 = MakeRecorder(2);
            var service = new ScreenRecordingService(new FakeRecorderBackendFactory
            {
                CreateRecorderHandler = (_, _) => Interlocked.Increment(ref created) == 1 ? rec1 : rec2
            });

            // 订阅者 1：在会话 #1 的 Recording 通知中暂停，并验证回调内跨线程/直接读取服务状态不阻塞。
            service.StateChanged += (_, snap) =>
            {
                sub1Received.Enqueue((snap.SessionId, snap.State, snap.Version));
                _ = service.CurrentSnapshot;
                if (snap.SessionId == 1 && snap.State == RecordingState.Recording)
                {
                    firstEntered.TrySetResult(true);
                    if (!letFirstComplete.Wait(TimeSpan.FromSeconds(5)))
                    {
                        throw new TimeoutException("等待主线程放行订阅者 1 超时");
                    }
                }
            };

            // 订阅者 2：无阻塞记录实际收到的每个快照。
            service.StateChanged += (_, snap) =>
            {
                _ = service.CurrentState;
                sub2Received.Enqueue((snap.SessionId, snap.State, snap.Version));
            };

            var config = new RecordingConfig { OutputDirectory = dir };
            var start1Task = service.StartAsync(config);
            await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            try
            {
                rec1.EmitFailed("受控并发失败");
                var stop1 = await service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
                Assert(!stop1.Succeeded && stop1.FinalState == RecordingState.Error, "会话 #1 应以 Error 收尾");

                if (crossSession)
                {
                    var start2 = await service.StartAsync(config).WaitAsync(TimeSpan.FromSeconds(5));
                    Assert(start2.Succeeded && start2.SessionId == 2, "跨会话场景下会话 #2 应启动成功");
                }
            }
            finally
            {
                letFirstComplete.Set();
            }

            var start1Res = await start1Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert(!start1Res.Succeeded && start1Res.SessionId == 1 && start1Res.FinalState == RecordingState.Error,
                $"会话 #1 启动结果应为 1:False/Error，实际={start1Res.SessionId}:{start1Res.Succeeded}/{start1Res.FinalState}");
            Assert(rec1.DisposeCallCount == 1, $"会话 #1 应严格释放 1 次，实际={rec1.DisposeCallCount}");

            var s1List = sub1Received.ToArray();
            var s2List = sub2Received.ToArray();
            AssertStrictlyMonotonic(s1List, $"订阅者 1 (crossSession={crossSession})");
            AssertStrictlyMonotonic(s2List, $"订阅者 2 (crossSession={crossSession})");

            if (!crossSession)
            {
                Assert(s2List.Length > 0 && s2List[s2List.Length - 1].SessionId == 1 && s2List[s2List.Length - 1].State == RecordingState.Error,
                    $"同会话订阅者 2 末尾应为 1:Error，实际={FormatSeq(s2List)}");
                Assert(s1List.Length > 0 && s1List[s1List.Length - 1].SessionId == 1 && s1List[s1List.Length - 1].State == RecordingState.Error,
                    $"同会话订阅者 1 末尾应为 1:Error，实际={FormatSeq(s1List)}");
                Assert(!s2List.Any(x => x.SessionId == 1 && x.State == RecordingState.Recording),
                    $"同会话订阅者 2 绝不可在 Error 之后收到旧 Recording，实际={FormatSeq(s2List)}");
            }
            else
            {
                Assert(s2List.Length > 0 && s2List[s2List.Length - 1].SessionId == 2 && s2List[s2List.Length - 1].State == RecordingState.Recording,
                    $"跨会话订阅者 2 末尾应为 2:Recording，实际={FormatSeq(s2List)}");
                Assert(s1List.Length > 0 && s1List[s1List.Length - 1].SessionId == 2 && s1List[s1List.Length - 1].State == RecordingState.Recording,
                    $"跨会话订阅者 1 末尾应为 2:Recording，实际={FormatSeq(s1List)}");
                Assert(!s2List.Any(x => x.SessionId == 1 && x.State == RecordingState.Recording),
                    $"跨会话订阅者 2 绝不可在会话 #2 之后收到会话 #1 的旧 Recording，实际={FormatSeq(s2List)}");

                var stop2 = await service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
                Assert(stop2.Succeeded && stop2.FinalState == RecordingState.Idle, "跨会话场景下会话 #2 应正常提交");
            }
        }
    }

    private static void AssertStrictlyMonotonic((long SessionId, RecordingState State, long Version)[] seq, string label)
    {
        for (int i = 1; i < seq.Length; i++)
        {
            Assert(seq[i].Version > seq[i - 1].Version,
                $"{label} 观察到版本号回退或重复：{FormatSeq(seq)}");
        }
    }

    private static string FormatSeq((long SessionId, RecordingState State, long Version)[] seq) =>
        string.Join(",", seq.Select(x => $"{x.SessionId}:{x.State}:v{x.Version}"));

    private static async Task T27_S2_01_ResubscribeAndReplaceSubscriber_IsolatesPreSubscriptionQueuedActions(Func<string, string> createCaseDir)
    {
        foreach (bool sameHandlerResubscribe in new[] { false, true })
        {
            string dir = createCaseDir(sameHandlerResubscribe ? "T27B_ResubscribeSameHandler" : "T27A_ReplaceWithNewHandler");
            var queue = new ConcurrentQueue<Action>();
            var factory = new FakeRecorderBackendFactory
            {
                CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                    onRecord: (rec, _, _) =>
                    {
                        rec.WritePayloadBytes(new byte[] { 1, 2, 3 });
                        rec.EmitStatus(BackendRecorderStatus.Recording);
                    },
                    onStop: rec => rec.EmitCompleted())
            };

            var service = new ScreenRecordingService(
                factory,
                options: new ScreenRecordingServiceOptions { EventDispatcher = queue.Enqueue });

            var observedAfterSwitch = new List<(long SessionId, RecordingState State, long Version)>();
            EventHandler<RecordingSessionSnapshot> handlerA = (_, snap) =>
                observedAfterSwitch.Add((snap.SessionId, snap.State, snap.Version));
            EventHandler<RecordingSessionSnapshot> handlerB = (_, snap) =>
                observedAfterSwitch.Add((snap.SessionId, snap.State, snap.Version));

            EventHandler<RecordingSessionSnapshot> firstSub = sameHandlerResubscribe ? handlerA : (_, _) => { };
            EventHandler<RecordingSessionSnapshot> secondSub = sameHandlerResubscribe ? handlerA : handlerB;

            service.StateChanged += firstSub;
            var config = new RecordingConfig { OutputDirectory = dir };
            var start1 = await service.StartAsync(config);
            var stop1 = await service.StopAsync();
            Assert(start1.Succeeded && stop1.Succeeded, "会话 #1 应正常启停");

            var queuedBeforeSwitch = queue.ToArray();
            while (queue.TryDequeue(out _))
            {
            }

            // 退订旧订阅者，再重订同一处理程序或替换为不同处理程序。
            service.StateChanged -= firstSub;
            observedAfterSwitch.Clear();
            service.StateChanged += secondSub;

            var start2 = await service.StartAsync(config);
            Assert(start2.Succeeded && start2.SessionId == 2, "会话 #2 应正常启动");

            // 在会话 #2 通知尚未出队前，回放订阅前积压的全部会话 #1 动作。
            foreach (var oldAction in queuedBeforeSwitch)
            {
                oldAction();
            }

            Assert(observedAfterSwitch.Count == 0,
                $"订阅前积压的旧动作绝不可被新/重订订阅者消费（sameHandler={sameHandlerResubscribe}），实际收到={FormatSeq(observedAfterSwitch.ToArray())}");

            while (queue.TryDequeue(out var nextAction))
            {
                nextAction();
            }

            Assert(observedAfterSwitch.Count >= 2
                && observedAfterSwitch.All(x => x.SessionId == 2)
                && observedAfterSwitch[observedAfterSwitch.Count - 1].State == RecordingState.Recording,
                $"会话 #2 队列派发后应仅收到会话 #2 快照，实际={FormatSeq(observedAfterSwitch.ToArray())}");
            AssertStrictlyMonotonic(observedAfterSwitch.ToArray(), $"T27(sameHandler={sameHandlerResubscribe})");

            var stop2 = await service.StopAsync();
            while (queue.TryDequeue(out var tailAction))
            {
                tailAction();
            }
            Assert(stop2.Succeeded, "会话 #2 应正常停录提交");
        }
    }

    private static async Task T28_S2_06_MulticastUnsubscribe_MatchesStandardContiguousLastOccurrence(Func<string, string> createCaseDir)
    {
        static FakeRecorderBackendFactory MakeSimpleFactory() => new()
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (rec, _, _) =>
                {
                    rec.WritePayloadBytes(new byte[] { 9, 9 });
                    rec.EmitStatus(BackendRecorderStatus.Recording);
                },
                onStop: rec => rec.EmitCompleted())
        };

        // 场景 1：无连续匹配 [A, C, B] -= (A + B) -> 应与标准多播委托一致保留 A,C,B。
        string dir1 = createCaseDir("T28A_NoContiguousMatch");
        var trace1 = new List<string>();
        EventHandler<RecordingSessionSnapshot> a = (_, s) => { if (s.State == RecordingState.Starting) trace1.Add("A"); };
        EventHandler<RecordingSessionSnapshot> b = (_, s) => { if (s.State == RecordingState.Starting) trace1.Add("B"); };
        EventHandler<RecordingSessionSnapshot> c = (_, s) => { if (s.State == RecordingState.Starting) trace1.Add("C"); };
        EventHandler<RecordingSessionSnapshot> ab = a + b;

        EventHandler<RecordingSessionSnapshot>? std1 = a + c + b;
        std1 -= ab;
        std1?.Invoke(null, new RecordingSessionSnapshot { State = RecordingState.Starting });
        string expected1 = string.Join(",", trace1);
        trace1.Clear();

        var svc1 = new ScreenRecordingService(MakeSimpleFactory());
        svc1.StateChanged += a;
        svc1.StateChanged += c;
        svc1.StateChanged += b;
        svc1.StateChanged -= ab;
        await svc1.StartAsync(new RecordingConfig { OutputDirectory = dir1 });
        await svc1.StopAsync();
        string actual1 = string.Join(",", trace1);
        Assert(actual1 == expected1 && actual1 == "A,C,B",
            $"无连续匹配退订应保留 A,C,B，标准={expected1}，实际={actual1}");

        // 场景 2：存在多个连续匹配 [A, B, C, A, B] -= (A + B) -> 仅移除最后一段连续匹配，剩余 A,B,C。
        string dir2 = createCaseDir("T28B_MultipleContiguousMatches");
        trace1.Clear();
        EventHandler<RecordingSessionSnapshot>? std2 = a + b + c + a + b;
        std2 -= ab;
        std2?.Invoke(null, new RecordingSessionSnapshot { State = RecordingState.Starting });
        string expected2 = string.Join(",", trace1);
        trace1.Clear();

        var svc2 = new ScreenRecordingService(MakeSimpleFactory());
        svc2.StateChanged += a + b + c + a + b;
        svc2.StateChanged -= ab;
        await svc2.StartAsync(new RecordingConfig { OutputDirectory = dir2 });
        await svc2.StopAsync();
        string actual2 = string.Join(",", trace1);
        Assert(actual2 == expected2 && actual2 == "A,B,C",
            $"多个连续匹配退订应仅移除最后一段，标准={expected2}，实际={actual2}");
    }

    private static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        using var sha256 = SHA256.Create();
        return BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", string.Empty);
    }

    /// <summary>
    /// 监控 Flush 与 Dispose 行为的流装饰器，用于确定性验证 Flush 异常时 Dispose 仍必被调用。
    /// </summary>
    private sealed class TrackingFlushStream : Stream
    {
        private readonly FileStream _inner;

        public TrackingFlushStream(FileStream inner, bool throwOnFlush)
        {
            _inner = inner;
            ThrowOnFlush = throwOnFlush;
        }

        public bool ThrowOnFlush { get; set; }
        public bool IsDisposed { get; private set; }
        public int DisposeCount { get; private set; }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => _inner.CanWrite;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }

        public override void Flush()
        {
            if (ThrowOnFlush)
            {
                throw new IOException("模拟 Flush() 刷盘失败（磁盘 I/O 异常）");
            }
            _inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => _inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (!IsDisposed)
            {
                IsDisposed = true;
                DisposeCount++;
                if (disposing)
                {
                    _inner.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
