namespace VideoRecord.Tests;

/// <summary>
/// 职责：在 net48 测试中保留限时等待行为。依赖：Task 和 CancellationTokenSource。
/// 生命周期边界：等待结束即释放本次计时器，不取消源任务。
/// </summary>
internal static class TaskTimeoutExtensions
{
    /// <summary>限时等待源任务，传播其异常或取消。</summary>
    /// <param name="task">被等待的源任务。</param>
    /// <param name="timeout">最长等待时间。</param>
    /// <returns>等待结果任务。</returns>
    /// <exception cref="TimeoutException">源任务未在限时内完成。</exception>
    public static async Task WaitAsync(this Task task, TimeSpan timeout)
    {
        if (!task.IsCompleted && timeout != Timeout.InfiniteTimeSpan)
        {
            using var timerCancellation = new CancellationTokenSource();
            Task timer = Task.Delay(timeout, timerCancellation.Token);
            if (await Task.WhenAny(task, timer).ConfigureAwait(false) == timer)
            {
                throw new TimeoutException();
            }
            timerCancellation.Cancel();
        }

        await task.ConfigureAwait(false);
    }

    /// <summary>限时等待源任务并保留其泛型结果。</summary>
    /// <typeparam name="T">源任务的结果类型。</typeparam>
    /// <param name="task">被等待的源任务。</param>
    /// <param name="timeout">最长等待时间。</param>
    /// <returns>包含源任务结果的等待任务。</returns>
    /// <exception cref="TimeoutException">源任务未在限时内完成。</exception>
    public static async Task<T> WaitAsync<T>(this Task<T> task, TimeSpan timeout)
    {
        await ((Task)task).WaitAsync(timeout).ConfigureAwait(false);
        return await task.ConfigureAwait(false);
    }
}
