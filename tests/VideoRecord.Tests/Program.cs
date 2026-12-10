using System.IO;
using System.Text;
using VideoRecord.App.Models;
using VideoRecord.App.Services;

namespace VideoRecord.Tests;

/// <summary>
/// VR-CORE-001 第 2 步零外部依赖自动化测试入口。
/// 职责：系统性验证录制服务的会话归属、状态机、幂等停止、异常、无回调/超时、迟到回调、释放中重入，
///       以及真实文件系统下的 CreateNew 占位、无覆盖提交、双实例同名冲突、非冲突 I/O 失败与失败产物保留；
///       并可选执行真实 ScreenRecorderLib 7.0.1 连续启停集成回归。
/// 依赖：依赖 VideoRecord.App 的核心服务与模型。
/// 生命周期边界：独立控制台测试进程，执行完毕按全部通过(0)或存在失败(1)返回退出码。
/// </summary>
internal static class Program
{
    private static string _testRoot = string.Empty;

    private static async Task<int> Main(string[] args)
    {
        bool runReal = args.Contains("--real", StringComparer.OrdinalIgnoreCase);
        string? customOutDir = GetArgValue(args, "--out-dir");

        // 无论是否通过 --out-dir 指定根目录，每次运行均在目标根目录下分配唯一运行子目录，
        // 绝不复用已有用例目录或覆盖历史证据文件（S2-04）。
        _testRoot = ResolveRunOutputDirectory(customOutDir, runReal);
        Console.WriteLine($"=== 本次独立测试输出目录：{_testRoot} ===");

        var tests = new List<(string Name, Func<Task> Action)>
        {
            ("T01_NormalStartStopAndCommit", T01_NormalStartStopAndCommit),
            ("T02_PreStartFailure_NoDisplayOrNoAudio_NoTempFileCreated", T02_PreStartFailure_NoDisplayOrNoAudio_NoTempFileCreated),
            ("T03_StartFailure_RecordThrowsAndFailedEvent_CleanupAndRetry", T03_StartFailure_RecordThrowsAndFailedEvent_CleanupAndRetry),
            ("T04_IdempotentConcurrentStop_SharesSingleTaskAndSingleDispose", T04_IdempotentConcurrentStop_SharesSingleTaskAndSingleDispose),
            ("T05_StopDuringStarting_StopsImmediatelyAfterStartConfirmed", T05_StopDuringStarting_StopsImmediatelyAfterStartConfirmed),
            ("T06_RecordingMidwayFailure_PreservesIncompleteAndAllowsRetry", T06_RecordingMidwayFailure_PreservesIncompleteAndAllowsRetry),
            ("T07_StopCallThrowsException_EntersActiveReleaseWithoutHanging", T07_StopCallThrowsException_EntersActiveReleaseWithoutHanging),
            ("T08_TerminalTimeout_TriggersHintAndActiveRelease", T08_TerminalTimeout_TriggersHintAndActiveRelease),
            ("T09_LateCallbacksFromOldSession_DoNotCorruptNewSession", T09_LateCallbacksFromOldSession_DoNotCorruptNewSession),
            ("T10_ReentrancyBlockedDuringCleaningUp_AllowedAfterDisposeCompletes", T10_ReentrancyBlockedDuringCleaningUp_AllowedAfterDisposeCompletes),
            ("T11_ReserveTempFile_RetriesOnlyOnNameCollision", T11_ReserveTempFile_RetriesOnlyOnNameCollision),
            ("T12_CommitCompletedFile_ExistingTarget_IncrementsSuffixWithoutOverwrite", T12_CommitCompletedFile_ExistingTarget_IncrementsSuffixWithoutOverwrite),
            ("T13_ConcurrentTwoInstancesSameTimestamp_NoOverwriteBothPreserved", T13_ConcurrentTwoInstancesSameTimestamp_NoOverwriteBothPreserved),
            ("T14_NonConflictIoFailure_PreservesTempAndDoesNotIncrement", T14_NonConflictIoFailure_PreservesTempAndDoesNotIncrement),
            ("T15_IncompleteCollisionZeroByteAndLegacyTempUntouched", T15_IncompleteCollisionZeroByteAndLegacyTempUntouched)
        };

        foreach (var (regName, regAction) in Step2RegressionTests.GetAll())
        {
            tests.Add((regName, () => regAction(CreateCaseDir)));
        }

        foreach (var (uiName, uiAction) in Step3UiAndCloseTests.GetAll())
        {
            tests.Add((uiName, () => uiAction(CreateCaseDir)));
        }

        foreach (var (r3Name, r3Action) in Step3ReviewRegressionTests.GetAll())
        {
            tests.Add((r3Name, () => r3Action(CreateCaseDir)));
        }

        if (runReal)
        {
            tests.Add(("T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision", T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision));
        }

        int passed = 0;
        int failed = 0;

        foreach (var (name, action) in tests)
        {
            try
            {
                await action();
                Console.WriteLine($"[PASS] {name}");
                passed++;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FAIL] {name}: {ex.Message}");
                failed++;
            }
        }

        Console.WriteLine($"=== 汇总：通过 {passed} / {tests.Count}，失败 {failed} ===");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// 解析本次测试运行的唯一独立输出目录：无论是否传入 --out-dir，均在目标根目录下创建唯一 run_* 子目录，防止重复执行覆盖已有证据。
    /// </summary>
    internal static string ResolveRunOutputDirectory(string? customOutDir, bool runReal)
    {
        string baseDir = !string.IsNullOrWhiteSpace(customOutDir)
            ? Path.GetFullPath(customOutDir)
            : Path.GetFullPath(@"d:\TEmp\VideoRecord\samples\step2\test-runs");

        string modeTag = runReal ? "real" : "default";
        for (int attempt = 0; attempt < 32; attempt++)
        {
            string runId = $"run_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 8)}_{modeTag}";
            string candidate = Path.Combine(baseDir, runId);
            if (!Directory.Exists(candidate))
            {
                Directory.CreateDirectory(candidate);
                return candidate;
            }
        }

        throw new IOException($"无法在输出根目录 {baseDir} 下分配唯一运行子目录。");
    }

    private static string? GetArgValue(string[] args, string key)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    private static string CreateCaseDir(string caseName)
    {
        string dir = Path.Combine(_testRoot, caseName);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static async Task T01_NormalStartStopAndCommit()
    {
        string dir = CreateCaseDir(nameof(T01_NormalStartStopAndCommit));
        var fixedTime = new DateTime(2026, 12, 9, 10, 0, 0);
        byte[] expectedBytes = Encoding.UTF8.GetBytes("FAKE-MP4-CONTENT-SESSION-1");
        var states = new List<RecordingState>();

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                    inst.WritePayloadBytes(expectedBytes);
                },
                onStop: inst =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Finishing);
                    inst.EmitStatus(BackendRecorderStatus.Idle);
                    inst.EmitCompleted();
                })
        };

        var service = new ScreenRecordingService(
            factory,
            options: new ScreenRecordingServiceOptions { LocalNowProvider = () => fixedTime });
        service.StateChanged += (_, snap) => states.Add(snap.State);

        var start = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start.Succeeded && start.SessionId == 1, "应成功启动会话 #1");
        Assert(service.CurrentState == RecordingState.Recording, "启动后应处于 Recording");
        Assert(File.Exists(start.TempFilePath), "临时占位文件应存在于输出目录");

        var stop = await service.StopAsync();
        Assert(stop.Succeeded, $"正常停录应成功，实际错误：{stop.ErrorMessage}");
        Assert(stop.FinalState == RecordingState.Idle, "正常提交后应回到 Idle");
        Assert(stop.DisposeCount == 1, "后台 Dispose 应严格执行 1 次");

        string expectedFinal = Path.Combine(dir, "Record_20261209_100000.mp4");
        Assert(string.Equals(stop.OutputFilePath, expectedFinal, StringComparison.OrdinalIgnoreCase),
            $"最终路径不符：{stop.OutputFilePath}");
        Assert(File.Exists(expectedFinal), "最终 MP4 文件应存在");
        Assert(!File.Exists(start.TempFilePath), "临时文件提交后不应残留");
        Assert(File.ReadAllBytes(expectedFinal).SequenceEqual(expectedBytes), "提交文件内容应完整一致");
        Assert(states.Contains(RecordingState.Starting) && states.Contains(RecordingState.Recording)
            && states.Contains(RecordingState.Stopping) && states.Contains(RecordingState.CleaningUp)
            && states.Last() == RecordingState.Idle, "状态机应完整经历 Starting->Recording->Stopping->CleaningUp->Idle");
    }

    private static async Task T02_PreStartFailure_NoDisplayOrNoAudio_NoTempFileCreated()
    {
        string dir = CreateCaseDir(nameof(T02_PreStartFailure_NoDisplayOrNoAudio_NoTempFileCreated));
        bool failAudio = true;

        var factory = new FakeRecorderBackendFactory
        {
            ValidateDevicesHandler = _ =>
            {
                if (failAudio)
                {
                    throw new InvalidOperationException("未检测到可用的系统默认播放端点（LoopbackAudioSource.Default 为空），已中止启动且不创建录制文件。");
                }
                return new ResolvedCaptureDevices(@"\\.\DISPLAY1", "Default", "id");
            },
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                    inst.WritePayloadBytes(new byte[] { 1, 2, 3, 4 });
                },
                onStop: inst => inst.EmitCompleted())
        };

        var service = new ScreenRecordingService(factory);
        var failedStart = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });

        Assert(!failedStart.Succeeded, "无默认播放端点时应启动失败");
        Assert(failedStart.FinalState == RecordingState.Error, "启动预检失败后应处于 Error");
        Assert(Directory.GetFiles(dir).Length == 0, "设备预检失败时不得创建任何临时或录制文件");

        // 修复设备后应可直接重试成功。
        failAudio = false;
        var retryStart = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(retryStart.Succeeded && retryStart.SessionId == 2, "预检失败后应允许重试并分配新会话 ID");
        var stop = await service.StopAsync();
        Assert(stop.Succeeded, "重试会话应可正常停录并提交");
    }

    private static async Task T03_StartFailure_RecordThrowsAndFailedEvent_CleanupAndRetry()
    {
        string dir = CreateCaseDir(nameof(T03_StartFailure_RecordThrowsAndFailedEvent_CleanupAndRetry));
        int mode = 0;

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) =>
            {
                int current = mode++;
                return current switch
                {
                    0 => new FakeRecorderInstance(onRecord: (_, _, _) => throw new InvalidOperationException("模拟 Record 异常")),
                    1 => new FakeRecorderInstance(onRecord: (inst, _, _) =>
                    {
                        inst.WritePayloadBytes(Encoding.UTF8.GetBytes("PARTIAL-ON-START-FAIL"));
                        inst.EmitFailed("启动阶段编码器初始化失败");
                    }),
                    _ => new FakeRecorderInstance(
                        onRecord: (inst, _, _) =>
                        {
                            inst.EmitStatus(BackendRecorderStatus.Recording);
                            inst.WritePayloadBytes(Encoding.UTF8.GetBytes("RETRY-OK"));
                        },
                        onStop: inst => inst.EmitCompleted())
                };
            }
        };

        var service = new ScreenRecordingService(factory);

        // 场景 A：Record() 直接抛异常，零字节临时文件应被清理且 Dispose=1。
        var startA = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(!startA.Succeeded && startA.FinalState == RecordingState.Error, "Record 异常应进入 Error");
        Assert(factory.CreatedInstances[0].DisposeCallCount == 1, "Record 异常后应单次 Dispose");
        Assert(Directory.GetFiles(dir).Length == 0, "Record 异常的零字节临时文件应被删除");

        // 场景 B：启动期收到 OnRecordingFailed 且有非空数据，应保留 _incomplete.mp4。
        var startB = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(!startB.Succeeded && startB.FinalState == RecordingState.Error, "启动期失败回调应进入 Error");
        Assert(factory.CreatedInstances[1].DisposeCallCount == 1, "启动期失败回调后应单次 Dispose");
        Assert(!string.IsNullOrWhiteSpace(startB.AccessibleFilePath)
            && startB.AccessibleFilePath!.IndexOf("_incomplete", StringComparison.OrdinalIgnoreCase) >= 0
            && File.Exists(startB.AccessibleFilePath), "启动期非空失败产物应保留为 _incomplete");

        // 场景 C：清理完毕后可直接重试成功。
        var startC = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(startC.Succeeded && startC.SessionId == 3, "失败清理完成后应允许重试");
        var stopC = await service.StopAsync();
        Assert(stopC.Succeeded, "重试后应正常提交");
    }

    private static async Task T04_IdempotentConcurrentStop_SharesSingleTaskAndSingleDispose()
    {
        string dir = CreateCaseDir(nameof(T04_IdempotentConcurrentStop_SharesSingleTaskAndSingleDispose));
        var releaseComplete = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                    inst.WritePayloadBytes(Encoding.UTF8.GetBytes("IDEMPOTENT-STOP-PAYLOAD"));
                },
                onStop: inst =>
                {
                    _ = Task.Run(async () =>
                    {
                        await releaseComplete.Task;
                        inst.EmitCompleted();
                    });
                })
        };

        var service = new ScreenRecordingService(factory);
        var start = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start.Succeeded, "应成功启动");

        // 并发发起 5 次 StopAsync（模拟连点停止按钮 + 关窗并发）。
        var tasks = Enumerable.Range(0, 5).Select(_ => service.StopAsync()).ToArray();
        Assert(tasks.All(t => ReferenceEquals(t, tasks[0])), "所有并发 StopAsync 必须共享同一个 Task 实例");

        releaseComplete.TrySetResult(true);
        var results = await Task.WhenAll(tasks);

        Assert(results.All(r => r.Succeeded && r.OutputFilePath == results[0].OutputFilePath), "全部并发调用方应获得一致的成功结果");
        Assert(factory.CreatedInstances[0].StopCallCount == 1, "底层 Stop() 只能被调用 1 次");
        Assert(factory.CreatedInstances[0].DisposeCallCount == 1, "底层 Dispose() 只能被调用 1 次");
    }

    private static async Task T05_StopDuringStarting_StopsImmediatelyAfterStartConfirmed()
    {
        string dir = CreateCaseDir(nameof(T05_StopDuringStarting_StopsImmediatelyAfterStartConfirmed));
        FakeRecorderInstance? captured = null;
        var recordEntered = new ManualResetEventSlim();

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    captured = inst;
                    recordEntered.Set();
                },
                onStop: inst =>
                {
                    inst.WritePayloadBytes(Encoding.UTF8.GetBytes("STOPPED-AFTER-STARTING"));
                    inst.EmitCompleted();
                })
        };

        var service = new ScreenRecordingService(factory);
        Task<RecordingStartResult> startTask = service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(recordEntered.Wait(3000), "应进入底层 Record()");
        Assert(service.CurrentState == RecordingState.Starting, "此时应处于 Starting");

        // 在 Starting 阶段发出 StopAsync。
        Task<RecordingStopResult> stopTask = service.StopAsync();
        // 随后底层确认进入 Recording。
        captured!.EmitStatus(BackendRecorderStatus.Recording);

        var startRes = await startTask;
        var stopRes = await stopTask;
        Assert(startRes.Succeeded, "启动本身应完成确认");
        Assert(stopRes.Succeeded && stopRes.FinalState == RecordingState.Idle, "启动期挂起的停录应自动衔接并成功提交");
        Assert(captured.StopCallCount == 1 && captured.DisposeCallCount == 1, "应各调用 1 次 Stop 与 Dispose");
    }

    private static async Task T06_RecordingMidwayFailure_PreservesIncompleteAndAllowsRetry()
    {
        string dir = CreateCaseDir(nameof(T06_RecordingMidwayFailure_PreservesIncompleteAndAllowsRetry));
        FakeRecorderInstance? first = null;
        int idx = 0;

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) =>
            {
                if (idx++ == 0)
                {
                    first = new FakeRecorderInstance(onRecord: (inst, _, _) =>
                    {
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                        inst.WritePayloadBytes(Encoding.UTF8.GetBytes("MIDWAY-PARTIAL-DATA"));
                    });
                    return first;
                }

                return new FakeRecorderInstance(
                    onRecord: (inst, _, _) =>
                    {
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                        inst.WritePayloadBytes(Encoding.UTF8.GetBytes("AFTER-MIDWAY-RETRY-OK"));
                    },
                    onStop: inst => inst.EmitCompleted());
            }
        };

        var service = new ScreenRecordingService(factory);
        var start1 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start1.Succeeded, "会话 #1 应启动成功");

        // 录制中途底层突发失败回调。
        first!.EmitFailed("模拟录制中 GPU 设备丢失");
        var stop1 = await service.StopAsync();

        Assert(!stop1.Succeeded && stop1.FinalState == RecordingState.Error, "录制中失败应落入 Error");
        Assert(first.DisposeCallCount == 1, "应后台单次释放");
        Assert(!string.IsNullOrWhiteSpace(stop1.OutputFilePath)
            && stop1.OutputFilePath!.IndexOf("_incomplete", StringComparison.OrdinalIgnoreCase) >= 0
            && File.Exists(stop1.OutputFilePath), "非空产物应保留为 _incomplete");

        // 清理完毕后可重试。
        var start2 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start2.Succeeded && start2.SessionId == 2, "中途失败清理后应允许重新录制");
        var stop2 = await service.StopAsync();
        Assert(stop2.Succeeded, "重试录制应成功提交");
    }

    private static async Task T07_StopCallThrowsException_EntersActiveReleaseWithoutHanging()
    {
        string dir = CreateCaseDir(nameof(T07_StopCallThrowsException_EntersActiveReleaseWithoutHanging));
        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                    inst.WritePayloadBytes(Encoding.UTF8.GetBytes("STOP-THROWS-PARTIAL"));
                },
                onStop: _ => throw new InvalidOperationException("模拟 Stop() 原生异常"))
        };

        var service = new ScreenRecordingService(
            factory,
            options: new ScreenRecordingServiceOptions
            {
                StopWaitHintThreshold = TimeSpan.FromSeconds(5),
                TerminalWaitTimeout = TimeSpan.FromSeconds(10)
            });

        var start = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start.Succeeded, "应启动成功");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var stop = await service.StopAsync();
        sw.Stop();

        Assert(sw.ElapsedMilliseconds < 2000, $"Stop() 抛异常不应傻等超时，实际耗时 {sw.ElapsedMilliseconds} ms");
        Assert(!stop.Succeeded && stop.IsOutcomeUnknown && stop.FinalState == RecordingState.Error,
            "Stop() 异常应按结果未知进入 Error");
        Assert(factory.CreatedInstances[0].DisposeCallCount == 1, "应进入主动释放并单次 Dispose");
        Assert(!string.IsNullOrWhiteSpace(stop.OutputFilePath)
            && stop.OutputFilePath!.IndexOf("_incomplete", StringComparison.OrdinalIgnoreCase) >= 0
            && File.Exists(stop.OutputFilePath), "应保留非空 _incomplete 产物");
    }

    private static async Task T08_TerminalTimeout_TriggersHintAndActiveRelease()
    {
        string dir = CreateCaseDir(nameof(T08_TerminalTimeout_TriggersHintAndActiveRelease));
        bool sawDelayHint = false;

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                onRecord: (inst, _, _) =>
                {
                    inst.EmitStatus(BackendRecorderStatus.Recording);
                    inst.WritePayloadBytes(Encoding.UTF8.GetBytes("NO-CALLBACK-PARTIAL"));
                },
                onStop: inst =>
                {
                    // 仅发 Idle 观察状态，故意不发 OnRecordingComplete / OnRecordingFailed。
                    inst.EmitStatus(BackendRecorderStatus.Idle);
                })
        };

        var service = new ScreenRecordingService(
            factory,
            options: new ScreenRecordingServiceOptions
            {
                StopWaitHintThreshold = TimeSpan.FromMilliseconds(80),
                TerminalWaitTimeout = TimeSpan.FromMilliseconds(240)
            });

        service.StateChanged += (_, snap) =>
        {
            if (snap.State == RecordingState.Stopping && snap.IsStopWaitDelayed)
            {
                sawDelayHint = true;
            }
        };

        var start = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start.Succeeded, "应启动成功");

        var stop = await service.StopAsync();
        Assert(sawDelayHint, "超过提示阈值时应发布 IsStopWaitDelayed=true 状态");
        Assert(!stop.Succeeded && stop.IsOutcomeUnknown && stop.FinalState == RecordingState.Error,
            "仅收到 Idle 且无终态回调时应超时进入结果未知 Error");
        Assert(factory.CreatedInstances[0].DisposeCallCount == 1, "超时后应主动单次释放");
        Assert(!string.IsNullOrWhiteSpace(stop.OutputFilePath)
            && stop.OutputFilePath!.IndexOf("_incomplete", StringComparison.OrdinalIgnoreCase) >= 0
            && File.Exists(stop.OutputFilePath), "无回调超时后非空临时文件应保留为 _incomplete");
    }

    private static async Task T09_LateCallbacksFromOldSession_DoNotCorruptNewSession()
    {
        string dir = CreateCaseDir(nameof(T09_LateCallbacksFromOldSession_DoNotCorruptNewSession));
        var logs = new List<string>();
        EventHandler<string>? retainedOldComplete = null;
        EventHandler<string>? retainedOldFailed = null;
        EventHandler<BackendRecorderStatus>? retainedOldStatus = null;
        int idx = 0;

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) =>
            {
                int current = idx++;
                if (current == 0)
                {
                    // 会话 #1：模拟原生线程仍持有事件委托引用，在超时主动释放并开启会话 #2 后才迟到触发回调。
                    return new LateCallbackRetainingRecorder(
                        onRecord: (inst, stream) =>
                        {
                            inst.FireStatus(BackendRecorderStatus.Recording);
                            var data = Encoding.UTF8.GetBytes("OLD-SESSION-DATA");
                            stream.Write(data, 0, data.Length);
                            stream.Flush();
                        },
                        onStop: _ => { /* 故意不发终态以触发超时主动释放 */ },
                        onCaptureHandlers: (s, c, f) =>
                        {
                            retainedOldStatus = s;
                            retainedOldComplete = c;
                            retainedOldFailed = f;
                        });
                }

                return new FakeRecorderInstance(
                    onRecord: (inst, _, _) =>
                    {
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                        inst.WritePayloadBytes(Encoding.UTF8.GetBytes("NEW-SESSION-2-DATA"));
                    },
                    onStop: inst => inst.EmitCompleted());
            }
        };

        var service = new ScreenRecordingService(
            factory,
            options: new ScreenRecordingServiceOptions
            {
                StopWaitHintThreshold = TimeSpan.FromMilliseconds(50),
                TerminalWaitTimeout = TimeSpan.FromMilliseconds(120)
            });
        service.DiagnosticLogged += (_, msg) => logs.Add(msg);

        // 会话 #1 超时并保留 _incomplete。
        var start1 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start1.Succeeded && start1.SessionId == 1, "会话 #1 应启动");
        var stop1 = await service.StopAsync();
        Assert(!stop1.Succeeded && File.Exists(stop1.OutputFilePath), "会话 #1 应保留不完整产物");
        byte[] oldPreservedBytes = File.ReadAllBytes(stop1.OutputFilePath!);

        // 开启会话 #2。
        var start2 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start2.Succeeded && start2.SessionId == 2 && service.CurrentState == RecordingState.Recording,
            "会话 #2 应正常处于 Recording");

        // 模拟原生层迟到回调在会话 #2 录制期间触发！
        retainedOldStatus?.Invoke(null, BackendRecorderStatus.Idle);
        retainedOldComplete?.Invoke(null, "fake_late.mp4");
        retainedOldFailed?.Invoke(null, "迟到的旧会话错误");

        // 断言：会话 #2 未受任何影响，旧文件未被改动，且日志明确记录忽略迟到回调。
        Assert(service.CurrentState == RecordingState.Recording, "旧会话迟到回调绝不能改变会话 #2 的状态");
        Assert(service.CurrentSnapshot.SessionId == 2, "当前快照会话 ID 必须仍为 #2");
        Assert(File.ReadAllBytes(stop1.OutputFilePath!).SequenceEqual(oldPreservedBytes), "旧会话已保留文件不可被改写");
        Assert(logs.Any(l => l.Contains("[会话 #1]") && l.Contains("忽略迟到")), "应记录忽略旧会话迟到回调的诊断日志");

        var stop2 = await service.StopAsync();
        Assert(stop2.Succeeded && stop2.SessionId == 2 && File.Exists(stop2.OutputFilePath), "会话 #2 应正常完成提交");
    }

    private static async Task T10_ReentrancyBlockedDuringCleaningUp_AllowedAfterDisposeCompletes()
    {
        string dir = CreateCaseDir(nameof(T10_ReentrancyBlockedDuringCleaningUp_AllowedAfterDisposeCompletes));
        var disposeEntered = new ManualResetEventSlim();
        var allowDisposeFinish = new ManualResetEventSlim();
        int idx = 0;

        var factory = new FakeRecorderBackendFactory
        {
            CreateRecorderHandler = (_, _) =>
            {
                if (idx++ == 0)
                {
                    return new FakeRecorderInstance(
                        onRecord: (inst, _, _) =>
                        {
                            inst.EmitStatus(BackendRecorderStatus.Recording);
                            inst.WritePayloadBytes(Encoding.UTF8.GetBytes("CLEANUP-GATE-SESSION-1"));
                        },
                        onStop: inst => inst.EmitCompleted(),
                        onDispose: _ =>
                        {
                            disposeEntered.Set();
                            allowDisposeFinish.Wait(5000);
                        });
                }

                return new FakeRecorderInstance(
                    onRecord: (inst, _, _) =>
                    {
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                        inst.WritePayloadBytes(Encoding.UTF8.GetBytes("AFTER-CLEANUP-SESSION-2"));
                    },
                    onStop: inst => inst.EmitCompleted());
            }
        };

        var service = new ScreenRecordingService(factory);
        var start1 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start1.Succeeded, "会话 #1 应启动");

        Task<RecordingStopResult> stop1Task = service.StopAsync();
        Assert(disposeEntered.Wait(3000), "应进入后台 Dispose()");
        Assert(service.CurrentState == RecordingState.CleaningUp, "释放阻塞期间状态应为 CleaningUp");

        // 释放中重入：必须立即拒绝，不得创建新临时文件。
        int filesBeforeReenter = Directory.GetFiles(dir).Length;
        var reenter = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(!reenter.Succeeded && reenter.RejectedByReentrancy && reenter.FinalState == RecordingState.CleaningUp,
            "CleaningUp 期间重入 StartAsync 必须被拒绝");
        Assert(Directory.GetFiles(dir).Length == filesBeforeReenter, "释放中重入被拒绝时不得创建新临时文件");

        // 放行 Dispose，等待会话 #1 彻底收口后允许启动会话 #2。
        allowDisposeFinish.Set();
        var stop1 = await stop1Task;
        Assert(stop1.Succeeded && service.CurrentState == RecordingState.Idle, "放行后会话 #1 应提交成功并回到 Idle");

        var start2 = await service.StartAsync(new RecordingConfig { OutputDirectory = dir });
        Assert(start2.Succeeded && start2.SessionId == 2, "释放完成后应允许启动新会话");
        var stop2 = await service.StopAsync();
        Assert(stop2.Succeeded, "会话 #2 应正常提交");
    }

    private static Task T11_ReserveTempFile_RetriesOnlyOnNameCollision()
    {
        string dir = CreateCaseDir(nameof(T11_ReserveTempFile_RetriesOnlyOnNameCollision));
        var stamp = new DateTime(2026, 12, 9, 10, 11, 12);
        int pid = 4242;

        // 预先占位第一个候选临时文件。
        string existingTemp = Path.Combine(dir, $".Record_20261209_101112_{pid}_dup00001.tmp.mp4");
        File.WriteAllText(existingTemp, "OCCUPIED-BY-OTHER");

        var tokens = new Queue<string>(new[] { "dup00001", "fresh002" });
        var committer = new RecordingFileCommitter(() => tokens.Dequeue());

        var res = committer.ReserveTempFileStream(dir, stamp, pid);
        Assert(res.Succeeded && res.UsedConflictSuffix && res.OpenedStream is not null, "遇到临时名冲突应自动重试成功");
        res.OpenedStream!.Dispose();

        Assert(Path.GetFileName(res.AccessiblePath) == $".Record_20261209_101112_{pid}_fresh002.tmp.mp4",
            $"应命中第二个候选名，实际：{res.AccessiblePath}");
        Assert(File.ReadAllText(existingTemp) == "OCCUPIED-BY-OTHER", "已有冲突临时文件内容绝不可被覆盖");
        return Task.CompletedTask;
    }

    private static Task T12_CommitCompletedFile_ExistingTarget_IncrementsSuffixWithoutOverwrite()
    {
        string dir = CreateCaseDir(nameof(T12_CommitCompletedFile_ExistingTarget_IncrementsSuffixWithoutOverwrite));
        var stamp = new DateTime(2026, 12, 9, 10, 20, 30);

        string existing0 = Path.Combine(dir, "Record_20261209_102030.mp4");
        string existing1 = Path.Combine(dir, "Record_20261209_102030_1.mp4");
        File.WriteAllText(existing0, "EXISTING-0");
        File.WriteAllText(existing1, "EXISTING-1");

        var committer = new RecordingFileCommitter();
        var reserve = committer.ReserveTempFileStream(dir, stamp, VideoRecord.App.App.CurrentProcessId);
        Assert(reserve.Succeeded && reserve.OpenedStream is not null, "占位应成功");
        byte[] newPayload = Encoding.UTF8.GetBytes("NEW-COMMIT-2");
        reserve.OpenedStream!.Write(newPayload, 0, newPayload.Length);
        reserve.OpenedStream.Dispose();

        var commit = committer.CommitCompletedFile(reserve.AccessiblePath!, stamp);
        Assert(commit.Succeeded && commit.UsedConflictSuffix, "目标已存在时应自动递增后缀提交");
        string expected2 = Path.Combine(dir, "Record_20261209_102030_2.mp4");
        Assert(string.Equals(commit.AccessiblePath, expected2, StringComparison.OrdinalIgnoreCase),
            $"应提交为 _2，实际：{commit.AccessiblePath}");
        Assert(File.ReadAllText(existing0) == "EXISTING-0" && File.ReadAllText(existing1) == "EXISTING-1",
            "原有目标文件内容绝不可被覆盖");
        Assert(File.ReadAllBytes(expected2).SequenceEqual(newPayload), "新提交文件内容应完整");
        return Task.CompletedTask;
    }

    private static async Task T13_ConcurrentTwoInstancesSameTimestamp_NoOverwriteBothPreserved()
    {
        string dir = CreateCaseDir(nameof(T13_ConcurrentTwoInstancesSameTimestamp_NoOverwriteBothPreserved));
        var sameTime = new DateTime(2026, 12, 9, 10, 30, 0);
        byte[] payloadA = Encoding.UTF8.GetBytes("INSTANCE-A-VIDEO-BYTES");
        byte[] payloadB = Encoding.UTF8.GetBytes("INSTANCE-B-VIDEO-BYTES");

        IScreenRecordingService CreateInstance(byte[] payload)
        {
            var factory = new FakeRecorderBackendFactory
            {
                CreateRecorderHandler = (_, _) => new FakeRecorderInstance(
                    onRecord: (inst, _, _) =>
                    {
                        inst.EmitStatus(BackendRecorderStatus.Recording);
                        inst.WritePayloadBytes(payload);
                    },
                    onStop: inst => inst.EmitCompleted())
            };
            return new ScreenRecordingService(
                factory,
                options: new ScreenRecordingServiceOptions { LocalNowProvider = () => sameTime });
        }

        var svcA = CreateInstance(payloadA);
        var svcB = CreateInstance(payloadB);

        var startResults = await Task.WhenAll(
            svcA.StartAsync(new RecordingConfig { OutputDirectory = dir }),
            svcB.StartAsync(new RecordingConfig { OutputDirectory = dir }));
        Assert(startResults.All(r => r.Succeeded), "双实例同目录启动均应成功");

        var stopResults = await Task.WhenAll(svcA.StopAsync(), svcB.StopAsync());
        Assert(stopResults.All(r => r.Succeeded), "双实例同秒并发提交均应成功");
        Assert(!string.Equals(stopResults[0].OutputFilePath, stopResults[1].OutputFilePath, StringComparison.OrdinalIgnoreCase),
            "双实例并发提交绝不能落到同一目标文件名");

        var names = new HashSet<string>(stopResults.Select(r => Path.GetFileName(r.OutputFilePath)!), StringComparer.OrdinalIgnoreCase);
        Assert(names.SetEquals(new[] { "Record_20261209_103000.mp4", "Record_20261209_103000_1.mp4" }),
            $"双实例应分别得到原名与 _1，实际：{string.Join(", ", names)}");
        Assert(File.ReadAllBytes(stopResults[0].OutputFilePath!).SequenceEqual(payloadA), "实例 A 内容完整无覆盖");
        Assert(File.ReadAllBytes(stopResults[1].OutputFilePath!).SequenceEqual(payloadB), "实例 B 内容完整无覆盖");
    }

    private static Task T14_NonConflictIoFailure_PreservesTempAndDoesNotIncrement()
    {
        string dir = CreateCaseDir(nameof(T14_NonConflictIoFailure_PreservesTempAndDoesNotIncrement));
        var stamp = new DateTime(2026, 12, 9, 10, 40, 0);
        var committer = new RecordingFileCommitter();

        // 14a：输出目录路径被同名文件占住 → 占位直接失败。
        string fileAsDir = Path.Combine(dir, "not_a_directory");
        File.WriteAllText(fileAsDir, "i am a file");
        var badReserve = committer.ReserveTempFileStream(fileAsDir, stamp, VideoRecord.App.App.CurrentProcessId);
        Assert(!badReserve.Succeeded && badReserve.OpenedStream is null, "目录路径为普通文件时占位必须失败");

        // 14b：提交阶段发生非冲突 I/O 失败（源文件被外部独占锁占用，触发 ERROR_SHARING_VIOLATION）。
        string subDir = Path.Combine(dir, "locked_commit");
        var reserve = committer.ReserveTempFileStream(subDir, stamp, VideoRecord.App.App.CurrentProcessId);
        Assert(reserve.Succeeded && reserve.OpenedStream is not null, "占位应成功");
        byte[] data = Encoding.UTF8.GetBytes("LOCKED-NON-CONFLICT-DATA");
        reserve.OpenedStream!.Write(data, 0, data.Length);
        reserve.OpenedStream.Dispose();

        // 外部进程/句柄以 FileShare.None 锁住该临时文件，模拟非冲突 I/O 失败。
        using (new FileStream(reserve.AccessiblePath!, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var commit = committer.CommitCompletedFile(reserve.AccessiblePath!, stamp);
            Assert(!commit.Succeeded, "非冲突 I/O 错误必须终止提交并返回失败");
            Assert(!commit.UsedConflictSuffix, "非冲突 I/O 错误绝不能当作同名冲突递增后缀");
            Assert(string.Equals(commit.AccessiblePath, reserve.AccessiblePath, StringComparison.OrdinalIgnoreCase),
                "非冲突失败必须保留原临时文件路径供用户定位");
            Assert(Directory.GetFiles(subDir, "Record_*.mp4").Length == 0, "非冲突失败不得产生任何伪造的递增目标文件");
        }

        Assert(File.Exists(reserve.AccessiblePath!) && File.ReadAllBytes(reserve.AccessiblePath!).SequenceEqual(data),
            "解除外部锁后，原临时文件应完好保留");

        // 14c：目录/临时文件消失 → 立即失败，绝不递增后缀。
        string missingPath = Path.Combine(dir, "vanished_dir", ".Record_20261209_104000_1_missing1.tmp.mp4");
        var missingCommit = committer.CommitCompletedFile(missingPath, stamp);
        Assert(!missingCommit.Succeeded && !missingCommit.UsedConflictSuffix && missingCommit.AccessiblePath is null,
            "目录或临时文件消失时必须直接报错返回");
        return Task.CompletedTask;
    }

    private static Task T15_IncompleteCollisionZeroByteAndLegacyTempUntouched()
    {
        string dir = CreateCaseDir(nameof(T15_IncompleteCollisionZeroByteAndLegacyTempUntouched));
        var stamp = new DateTime(2026, 12, 9, 10, 50, 0);
        var committer = new RecordingFileCommitter();

        // 模拟历史强杀遗留的临时文件。
        string legacyTemp = Path.Combine(dir, ".Record_20261208_010101_9999_legacy01.tmp.mp4");
        File.WriteAllText(legacyTemp, "LEGACY-TEMP-DATA");

        // 已有同名 _incomplete 文件。
        string existingIncomplete = Path.Combine(dir, "Record_20261209_105000_incomplete.mp4");
        File.WriteAllText(existingIncomplete, "OLD-INCOMPLETE");

        // 场景 A：非空失败临时文件遇到同名 _incomplete 冲突 → 保留为 _incomplete_1.mp4。
        var resNonEmpty = committer.ReserveTempFileStream(dir, stamp, VideoRecord.App.App.CurrentProcessId);
        byte[] incompletePayload = Encoding.UTF8.GetBytes("NEW-INCOMPLETE-BYTES");
        resNonEmpty.OpenedStream!.Write(incompletePayload, 0, incompletePayload.Length);
        resNonEmpty.OpenedStream.Dispose();

        var preserveNonEmpty = committer.PreserveIncompleteFileOrCleanupZeroByte(resNonEmpty.AccessiblePath!, stamp);
        Assert(preserveNonEmpty.Succeeded && preserveNonEmpty.UsedConflictSuffix, "非空 _incomplete 冲突应递增后缀");
        Assert(Path.GetFileName(preserveNonEmpty.AccessiblePath) == "Record_20261209_105000_incomplete_1.mp4",
            $"应保留为 _incomplete_1.mp4，实际：{preserveNonEmpty.AccessiblePath}");
        Assert(File.ReadAllText(existingIncomplete) == "OLD-INCOMPLETE", "已有 _incomplete 文件不可被覆盖");

        // 场景 B：零字节失败临时文件 → 确认删除。
        var resZero = committer.ReserveTempFileStream(dir, stamp, VideoRecord.App.App.CurrentProcessId);
        resZero.OpenedStream!.Dispose();
        var preserveZero = committer.PreserveIncompleteFileOrCleanupZeroByte(resZero.AccessiblePath!, stamp);
        Assert(preserveZero.Succeeded && preserveZero.DeletedZeroByteTempFile && !File.Exists(resZero.AccessiblePath!),
            "零字节临时文件应在释放后被删除");

        // 断言历史遗留临时文件完好无损，绝不被认领或误删。
        Assert(File.Exists(legacyTemp) && File.ReadAllText(legacyTemp) == "LEGACY-TEMP-DATA",
            "历史遗留临时文件绝不得被后续会话认领或删除");
        return Task.CompletedTask;
    }

    private static async Task T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision()
    {
        string dir = CreateCaseDir(nameof(T16_RealScreenRecorderLib_TwoConsecutiveSessions_SameSecondCollision));
        // 固定相同时间戳，验证真实 ScreenRecorderLib 7.0.1 连续两次启停均能正常写入并无覆盖递增提交。
        var fixedTime = new DateTime(2026, 12, 9, 10, 55, 0);
        var service = new ScreenRecordingService(
            options: new ScreenRecordingServiceOptions { LocalNowProvider = () => fixedTime });

        var cfg = RecordingConfig.CreateDefault() with { OutputDirectory = dir };

        var s1 = await service.StartAsync(cfg, Path.Combine(dir, "session1.srl.log"));
        Assert(s1.Succeeded && s1.SessionId == 1, $"真实会话 #1 启动失败：{s1.ErrorMessage}");
        await Task.Delay(1500);
        var r1 = await service.StopAsync();
        Assert(r1.Succeeded && r1.DisposeCount == 1 && File.Exists(r1.OutputFilePath),
            $"真实会话 #1 停录提交失败：{r1.ErrorMessage}");

        var s2 = await service.StartAsync(cfg, Path.Combine(dir, "session2.srl.log"));
        Assert(s2.Succeeded && s2.SessionId == 2, $"真实会话 #2 启动失败：{s2.ErrorMessage}");
        await Task.Delay(1500);
        var r2 = await service.StopAsync();
        Assert(r2.Succeeded && r2.DisposeCount == 1 && File.Exists(r2.OutputFilePath),
            $"真实会话 #2 停录提交失败：{r2.ErrorMessage}");

        Assert(Path.GetFileName(r1.OutputFilePath) == "Record_20261209_105500.mp4", $"会话 #1 文件名异常：{r1.OutputFilePath}");
        Assert(Path.GetFileName(r2.OutputFilePath) == "Record_20261209_105500_1.mp4", $"会话 #2 冲突递增文件名异常：{r2.OutputFilePath}");
        Assert(new FileInfo(r1.OutputFilePath!).Length > 10_000, "真实会话 #1 文件应非空");
        Assert(new FileInfo(r2.OutputFilePath!).Length > 10_000, "真实会话 #2 文件应非空");
        Assert(Directory.GetFiles(dir, "*.tmp.mp4").Length == 0, "两次提交后不应残留任何 .tmp.mp4");
    }

    /// <summary>
    /// 专用于 T09 的测试桩：保留服务订阅过的委托，以便在服务退订并开启新会话后模拟原生线程迟到回调。
    /// </summary>
    private sealed class LateCallbackRetainingRecorder : IRecorderInstance
    {
        private readonly Action<LateCallbackRetainingRecorder, Stream> _onRecord;
        private readonly Action<LateCallbackRetainingRecorder> _onStop;
        private readonly Action<EventHandler<BackendRecorderStatus>?, EventHandler<string>?, EventHandler<string>?> _onCaptureHandlers;

        private EventHandler<BackendRecorderStatus>? _status;
        private EventHandler<string>? _complete;
        private EventHandler<string>? _failed;

        public LateCallbackRetainingRecorder(
            Action<LateCallbackRetainingRecorder, Stream> onRecord,
            Action<LateCallbackRetainingRecorder> onStop,
            Action<EventHandler<BackendRecorderStatus>?, EventHandler<string>?, EventHandler<string>?> onCaptureHandlers)
        {
            _onRecord = onRecord;
            _onStop = onStop;
            _onCaptureHandlers = onCaptureHandlers;
        }

        public event EventHandler<BackendRecorderStatus>? StatusChanged
        {
            add { _status += value; _onCaptureHandlers(_status, _complete, _failed); }
            remove { /* 测试桩故意把原始引用保留给外层以模拟原生层已取出待派发的迟到回调 */ }
        }

        public event EventHandler<string>? RecordingCompleted
        {
            add { _complete += value; _onCaptureHandlers(_status, _complete, _failed); }
            remove { }
        }

        public event EventHandler<string>? RecordingFailed
        {
            add { _failed += value; _onCaptureHandlers(_status, _complete, _failed); }
            remove { }
        }

        private int _disposeConfirmed;
        public bool IsDisposeConfirmed => Volatile.Read(ref _disposeConfirmed) == 1;

        public void FireStatus(BackendRecorderStatus status) => _status?.Invoke(this, status);

        public void Record(Stream outputStream, string outputPath) => _onRecord(this, outputStream);
        public void Stop() => _onStop(this);
        public void Dispose() => Volatile.Write(ref _disposeConfirmed, 1);
    }
}
