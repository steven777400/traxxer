using Microsoft.Extensions.Time.Testing;

namespace Traxxer2.Core.Tests.TestData;

public static class FakeTimeProviderExtensions
{
    /// <summary>
    /// Advances the fake clock in <paramref name="step"/> increments until <paramref name="task"/> completes.
    /// FakeTimeProvider runs timer callbacks synchronously, so code awaiting <c>Task.Delay(..., timeProvider)</c>
    /// resumes during <c>Advance</c>; the yield only gives any other continuations a chance to run.
    /// </summary>
    public static async Task AdvanceUntilCompleteAsync(
        this FakeTimeProvider time, Task task, TimeSpan step, int maxSteps = 200)
    {
        for (var i = 0; i < maxSteps && !task.IsCompleted; i++)
        {
            time.Advance(step);
            await Task.Yield();
        }

        await task;
    }

    public static async Task<T> AdvanceUntilCompleteAsync<T>(
        this FakeTimeProvider time, Task<T> task, TimeSpan step, int maxSteps = 200)
    {
        await time.AdvanceUntilCompleteAsync((Task)task, step, maxSteps);
        return await task;
    }
}
