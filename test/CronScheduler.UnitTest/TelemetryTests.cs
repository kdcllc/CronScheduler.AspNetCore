using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.BackgroundTask;
using CronScheduler.Extensions.Internal;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest;

public class TelemetryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Run_Emits_Activity_And_Metrics(bool fails)
    {
        var job = new ProbeJob { Throw = fails ? new InvalidOperationException("bad") : null };
        job.Block();
        using var telemetry = new Telemetry(job.Name);
        await using var h = SchedulerHarness.Create(Instance(job));
        await h.StartAsync();

        h.Time.Advance(TimeSpan.FromSeconds(40));
        await UntilAsync(() => job.Runs == 1);
        h.Time.Advance(TimeSpan.FromSeconds(3));
        job.Release();
        await UntilAsync(() => telemetry.Activities.Count == 1, "the activity to stop");

        var activity = telemetry.Activities.Single();
        Assert.Equal($"cronscheduler.job.run {job.Name}", activity.OperationName);
        Assert.Equal("cron", activity.GetTagItem("cronscheduler.job.trigger"));
        Assert.Equal(job.Contexts.Single().RunId, activity.GetTagItem("cronscheduler.job.run_id"));
        Assert.Equal("2026-01-01T00:01:00.0000000+00:00", activity.GetTagItem("cronscheduler.job.scheduled_time"));
        Assert.Equal(fails ? System.Diagnostics.ActivityStatusCode.Error : System.Diagnostics.ActivityStatusCode.Unset, activity.Status);

        var duration = telemetry.Values("cronscheduler.job.duration").Single();
        Assert.Equal(3, duration.Value);
        Assert.Equal("cron", duration.Tags["cronscheduler.job.trigger"]);
        Assert.Equal(fails ? typeof(InvalidOperationException).FullName : null, duration.Tags.GetValueOrDefault("error.type"));
        Assert.Equal(10, telemetry.Values("cronscheduler.job.start_delay").Single().Value);
        Assert.Equal(new double[] { 1, -1 }, telemetry.Values("cronscheduler.job.active").Select(m => m.Value));
    }

    [Fact]
    public async Task Overlap_And_Pause_Increment_The_Skipped_Counter()
    {
        var job = new ProbeJob();
        job.Block();
        using var telemetry = new Telemetry(job.Name);
        await using var h = SchedulerHarness.Create(Instance(job));
        await h.StartAsync();

        await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken);
        await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken);
        Assert.Equal("overlap", telemetry.Values("cronscheduler.job.skipped").Single().Tags["reason"]);
        job.Release();

        h.Control.Pause(job.Name);
        await h.AdvanceUntilAsync(() => telemetry.Values("cronscheduler.job.skipped").Count(m => (string?)m.Tags["reason"] == "paused") == 2, "two paused skips");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pending_Run_Span_Is_Parented_To_The_Activity_That_Queued_It(bool queuedWithParent)
    {
        var job = new ProbeJob();
        job.Block();
        using var telemetry = new Telemetry(job.Name);
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.OverlapPolicy = OverlapPolicy.QueueOne)));
        var ambient = System.Diagnostics.Activity.Current;
        System.Diagnostics.Activity.Current = null;

        using var first = new System.Diagnostics.Activity("first");
        first.Start();
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        first.Stop();
        await UntilAsync(() => job.Runs == 1);

        using var second = queuedWithParent ? new System.Diagnostics.Activity("second") : null;
        second?.Start();
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        second?.Stop();
        System.Diagnostics.Activity.Current = ambient;

        job.Release();
        await UntilAsync(() => telemetry.Activities.Count == 2, "both run activities to stop");

        var runs = telemetry.Activities.ToArray();
        Assert.Equal(first.SpanId, runs[0].ParentSpanId);
        Assert.Equal(second?.SpanId ?? default, runs[1].ParentSpanId);

        if (second != null)
        {
            Assert.Equal(second.TraceId, runs[1].TraceId);
        }
    }

    [Theory]
    [InlineData(JobTrigger.Cron, 1)]
    [InlineData(JobTrigger.Immediate, 0)]
    public async Task Rejected_Start_Of_A_Paused_Job_Counts_Only_A_Cron_Skip(JobTrigger trigger, int skips)
    {
        var job = new ProbeJob();
        using var telemetry = new Telemetry(job.Name);
        await using var h = SchedulerHarness.Create(Instance(job));
        var runner = h.Services.GetRequiredService<JobRunner>();
        Assert.True(h.Control.Pause(job.Name));

        Assert.False(runner.TryStart(job.Name, h.Registration.Jobs[job.Name], trigger, h.Time.GetUtcNow(), CancellationToken.None));

        var skipped = telemetry.Values("cronscheduler.job.skipped");
        Assert.Equal(skips, skipped.Length);
        Assert.All(skipped, m => Assert.Equal("paused", m.Tags["reason"]));
    }

    [Fact]
    public async Task Failing_Startup_Job_Marks_Its_Activity_As_Error()
    {
        using var telemetry = new Telemetry(nameof(FailingStartupJob));
        await using var h = SchedulerHarness.Create(s => s.AddStartupJob<FailingStartupJob>());
        using var scope = h.Services.CreateScope();

        await scope.ServiceProvider.GetRequiredService<CronScheduler.Extensions.StartupInitializer.StartupJobInitializer>()
            .StartJobsAsync(TestContext.Current.CancellationToken);

        var activity = Assert.Single(telemetry.Activities);
        Assert.Equal(System.Diagnostics.ActivityStatusCode.Error, activity.Status);
        Assert.Equal(typeof(InvalidOperationException).FullName, activity.GetTagItem("error.type"));
    }

    private sealed class FailingStartupJob : CronScheduler.Extensions.StartupInitializer.IStartupJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("startup");
        }
    }

    private sealed record Measurement(string Instrument, double Value, Dictionary<string, object?> Tags);

    // the source and meter are process wide, so everything is filtered by the unique job name.
    private sealed class Telemetry : IDisposable
    {
        private readonly System.Diagnostics.ActivityListener _activities;
        private readonly System.Diagnostics.Metrics.MeterListener _meter = new();
        private readonly ConcurrentQueue<Measurement> _measurements = new();
        private readonly string _job;

        public Telemetry(string job)
        {
            _job = job;
            _activities = new System.Diagnostics.ActivityListener
            {
                ShouldListenTo = s => s.Name == "CronScheduler",
                Sample = (ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _) =>
                    System.Diagnostics.ActivitySamplingResult.AllData,
                ActivityStopped = a =>
                {
                    if ((string?)a.GetTagItem("cronscheduler.job.name") == _job)
                    {
                        Activities.Enqueue(a);
                    }
                },
            };
            System.Diagnostics.ActivitySource.AddActivityListener(_activities);
            _meter.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == "CronScheduler")
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _meter.SetMeasurementEventCallback<double>((i, v, tags, _) => Add(i.Name, v, tags));
            _meter.SetMeasurementEventCallback<long>((i, v, tags, _) => Add(i.Name, v, tags));
            _meter.Start();
        }

        public ConcurrentQueue<System.Diagnostics.Activity> Activities { get; } = new();

        public Measurement[] Values(string instrument)
        {
            return _measurements.Where(m => m.Instrument == instrument).ToArray();
        }

        public void Dispose()
        {
            _activities.Dispose();
            _meter.Dispose();
        }

        private void Add(string instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            var map = new Dictionary<string, object?>(tags.ToArray());
            if ((string?)map.GetValueOrDefault("cronscheduler.job.name") == _job)
            {
                _measurements.Enqueue(new Measurement(instrument, value, map));
            }
        }
    }
}
