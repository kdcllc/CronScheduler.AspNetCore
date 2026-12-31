using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Storage;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Primitives;

using Xunit;

namespace CronScheduler.UnitTest.Storage;

public class StoredPauseAtStartTests
{
    [Fact]
    public async Task A_Stored_Pause_Is_Applied_When_Start_Returns_And_A_Resume_Is_Saved()
    {
        using var store = new GatedStore();
        await using var h = SchedulerHarness.Create(s => s.AddScheduler(b =>
        {
            b.AddJob(_ => new ProbeJob("A"), jobName: "A");
            b.UseOptionsStore(_ => store);
        }));

        var services = h.Services.GetServices<IHostedService>().ToList();
        // StartAsync does not subscribe to the store, so the only subscription from here on is the loop's.
        store.HoldSubscriptions = true;
        var starts = services.Select(s => s.StartAsync(CancellationToken.None)).ToArray();

        // the background loop is held at its subscription, so only work done by StartAsync is visible.
        var pausedAtStart = h.Control.IsPaused("A");
        h.Control.Resume("A");
        await Task.WhenAll(starts);
        await store.LoopHeld.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        store.Gate.Set();

        // stopping awaits the loop, so its own apply of the stored state has run when the results are read.
        foreach (var s in services)
        {
            await s.StopAsync(CancellationToken.None);
        }

        Assert.Equal((true, false, false), (pausedAtStart, h.Control.IsPaused("A"), store.Row.IsPaused));

        // only the resume wrote; applying the stored state wrote nothing.
        Assert.Equal(1, store.PauseSaves);
    }

    private sealed class GatedStore : ISchedulerOptionsStore, IDisposable
    {
        public ManualResetEventSlim Gate { get; } = new();

        public TaskCompletionSource LoopHeld { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int PauseSaves { get; private set; }

        public bool HoldSubscriptions { get; set; }

        public StoredJobOptions Row { get; } = new() { JobName = "A", CronSchedule = "0 0 1 1 *", CronTimeZone = "UTC", IsPaused = true, Version = 1 };

        public StoredJobOptions? Get(string jobName)
        {
            return Copy();
        }

        public StoredJobOptions GetOrAdd(StoredJobOptions seed)
        {
            return Copy();
        }

        public StoredJobOptions SaveSchedule(StoredJobOptions options)
        {
            return Copy();
        }

        public StoredJobOptions SavePaused(StoredJobOptions options)
        {
            Row.IsPaused = options.IsPaused;
            Row.Version++;
            PauseSaves++;
            return Copy();
        }

        public IChangeToken GetChangeToken()
        {
            if (HoldSubscriptions)
            {
                LoopHeld.TrySetResult();
                Gate.Wait(TimeSpan.FromSeconds(30));
            }

            return new CancellationChangeToken(CancellationToken.None);
        }

        public void Dispose()
        {
            Gate.Dispose();
        }

        private StoredJobOptions Copy()
        {
            return new() { JobName = Row.JobName, CronSchedule = Row.CronSchedule, CronTimeZone = Row.CronTimeZone, IsPaused = Row.IsPaused, Version = Row.Version };
        }
    }
}
