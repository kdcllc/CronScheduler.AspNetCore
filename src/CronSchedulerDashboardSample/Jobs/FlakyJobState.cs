using System.Threading;

namespace CronSchedulerDashboardSample.Jobs;

/// <summary>
/// The run counter of <see cref="FlakyJob"/>.
/// </summary>
public sealed class FlakyJobState
{
    private int _runs;

    public int NextRun()
    {
        return Interlocked.Increment(ref _runs);
    }
}
