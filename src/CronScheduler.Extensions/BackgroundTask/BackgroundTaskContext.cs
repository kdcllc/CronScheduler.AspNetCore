using System.Threading;
using System.Threading.Tasks;

namespace CronScheduler.Extensions.BackgroundTask;

public class BackgroundTaskContext
{
    private int _outstandingTaskCount = 0;
    private TaskCompletionSource<bool>? _allComplete;

    public bool IsComplete => Count == 0;

    public int Count => Volatile.Read(ref _outstandingTaskCount);

    public void RegisterTask()
    {
        Interlocked.Increment(ref _outstandingTaskCount);
    }

    public void MarkAsComplete()
    {
        if (Interlocked.Decrement(ref _outstandingTaskCount) == 0)
        {
            Interlocked.Exchange(ref _allComplete, null)?.TrySetResult(true);
        }
    }

    /// <summary>
    /// Returns a task that completes when the outstanding count drops to zero.
    /// A task registered concurrently can make the signal fire early, so callers re-check <see cref="IsComplete"/>.
    /// </summary>
    internal Task WaitForAllCompleteAsync()
    {
        var created = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var signal = Interlocked.CompareExchange(ref _allComplete, created, null) ?? created;

        // the count may have reached zero before the signal was published.
        if (IsComplete)
        {
            signal.TrySetResult(true);
            Interlocked.CompareExchange(ref _allComplete, null, signal);
        }

        return signal.Task;
    }
}
