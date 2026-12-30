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

public class StartupValidationTests
{
    [Theory]
    [InlineData(EveryMinute, "Not/AZone", "unknown CronTimeZone 'Not/AZone'")]
    [InlineData("H * * * *", "UTC", "is invalid")]
    [InlineData("0 0 30 2 *", "UTC", "no future occurrence")]
    [InlineData("", "UTC", "CronSchedule is empty")]
    public async Task Bad_Schedule_Fails_The_Start(string cron, string zone, string expected)
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, o =>
        {
            o.CronSchedule = cron;
            o.CronTimeZone = zone;
        }));

        var error = await Assert.ThrowsAsync<OptionsValidationException>(h.StartAsync);

        var failure = Assert.Single(error.Failures);
        Assert.Contains(job.Name, failure);
        Assert.Contains(expected, failure);
    }

    [Fact]
    public async Task Name_Mismatch_Unbuildable_Job_And_Bad_Schedule_Are_Aggregated()
    {
        await using var h = SchedulerHarness.Create(s => s.AddScheduler(b =>
        {
            b.AddJob(_ => new ArgumentJob("actual", new()), Cron(), jobName: "registered");
            b.AddJob<ProbeJob>(_ => throw new InvalidOperationException("no ctor"), Cron(), jobName: "broken");
            b.AddJob(_ => new ArgumentJob("late", new()), Cron("0 0 30 2 *"), jobName: "late");
        }));

        var error = await Assert.ThrowsAsync<OptionsValidationException>(h.StartAsync);

        Assert.Contains(error.Failures, f => f.Contains("'registered'") && f.Contains("'actual' differs"));
        Assert.Contains(error.Failures, f => f.Contains("'broken' cannot be constructed: no ctor"));
        Assert.Contains(error.Failures, f => f.Contains("'late'") && f.Contains("no future occurrence"));
    }

    [Fact]
    public async Task Custom_Registration_Is_Checked_For_Name_Mismatch()
    {
        var wrapper = new SchedulerTaskWrapper(Cronos.CronExpression.Parse(EveryMinute), new ProbeJob("actual"), DateTimeOffset.MaxValue, TimeZoneInfo.Utc);
        var registration = new Moq.Mock<ISchedulerRegistration>();
        registration.SetupGet(r => r.Jobs).Returns(new Dictionary<string, SchedulerTaskWrapper> { ["key"] = wrapper });
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddSingleton(registration.Object);
            s.AddScheduler();
        });

        var error = await Assert.ThrowsAsync<OptionsValidationException>(h.StartAsync);

        Assert.Contains("'actual' differs", Assert.Single(error.Failures));
    }

    [Fact]
    public async Task ValidateOnStart_False_Starts_And_Skips_The_Impossible_Job_With_An_Error()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddScheduler(b => b.ValidateOnStart(false));
            s.AddSingleton<IScheduledJob>(job);
            s.Configure(job.Name, Cron("0 0 30 2 *"));
        });

        await h.StartAsync();

        Assert.False(h.Registration.Jobs.ContainsKey(job.Name));
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(job.Name));
    }
}
