using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest;

/// <summary>Jobs registered with plain <see cref="SchedulerOptions"/> as the custom options type.</summary>
public class SchedulerBuilderOptionsTests
{
    private const string Name = "PlainJob";
    private const string Key = "Jobs:PlainJob:CronSchedule";

    public enum Registration
    {
        Type,
        Factory,
        BindingType,
        BindingFactory
    }

    [Theory]
    [InlineData(Registration.Type, "0 5 * * *")]
    [InlineData(Registration.Factory, "0 5 * * *")]
    [InlineData(Registration.BindingType, "0 1 * * *")]
    [InlineData(Registration.BindingFactory, "0 1 * * *")]
    public async Task Plain_SchedulerOptions_Registers_Binds_Runs_And_Reloads(Registration registration, string expected)
    {
        var ran = new ConcurrentQueue<string>();
        await using var h = SchedulerHarness.Create(
            s =>
            {
                s.AddSingleton(ran);
                s.AddScheduler(b => Add(b, registration, ran));
            },
            new Dictionary<string, string?>
            {
                [Key] = "0 5 * * *",
                ["Jobs:PlainJob:CronTimeZone"] = "UTC"
            });
        await h.StartAsync();
        var monitor = h.Services.GetRequiredService<ISchedulerMonitor>();

        var snapshot = Assert.Single(monitor.GetJobs());
        Assert.Equal(Name, snapshot.Name);
        Assert.Equal(expected, snapshot.CronSchedule);
        Assert.Equal(TimeZoneInfo.Utc.Id, snapshot.CronTimeZone);
        Assert.Equal(OverlapPolicy.QueueOne, snapshot.OverlapPolicy);
        Assert.Equal(expected, h.Services.GetRequiredService<IOptionsMonitor<SchedulerOptions>>().Get(Name).CronSchedule);

        Assert.True(await h.Control.TriggerAsync(Name, TestContext.Current.CancellationToken));
        await UntilAsync(() => ran.Count == 1, "the run");

        h.Configuration[Key] = "0 6 * * *";
        h.Configuration.Reload();

        // configure wins over configuration only for the application-bound overloads.
        var reloaded = expected == "0 5 * * *" ? "0 6 * * *" : expected;
        Assert.Equal(reloaded, monitor.GetJob(Name)!.CronSchedule);
    }

    private static void Add(SchedulerBuilder builder, Registration registration, ConcurrentQueue<string> ran)
    {
        Action<SchedulerOptions> configure = o =>
        {
            o.CronSchedule = "0 1 * * *";
            o.OverlapPolicy = OverlapPolicy.QueueOne;
        };
        Action<SchedulerOptions, IConfiguration> bind = (o, section) =>
        {
            o.CronSchedule = section["CronSchedule"]!;
            o.CronTimeZone = section["CronTimeZone"];
        };

        switch (registration)
        {
            case Registration.Type:
                builder.AddJob<PlainJob, SchedulerOptions>(configure, "Jobs", Name);
                break;
            case Registration.Factory:
                builder.AddJob<PlainJob, SchedulerOptions>(_ => new PlainJob(ran), configure, "Jobs", Name);
                break;
            case Registration.BindingType:
                builder.AddJobWithBinding<PlainJob, SchedulerOptions>(bind, configure, "Jobs", Name);
                break;
            default:
                builder.AddJobWithBinding<PlainJob, SchedulerOptions>(_ => new PlainJob(ran), bind, configure, "Jobs", Name);
                break;
        }
    }

    private sealed class PlainJob(ConcurrentQueue<string> ran) : IScheduledJob
    {
        public string Name => SchedulerBuilderOptionsTests.Name;

        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            ran.Enqueue(Name);

            return Task.CompletedTask;
        }
    }
}
