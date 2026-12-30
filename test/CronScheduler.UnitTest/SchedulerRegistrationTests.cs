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

public class SchedulerRegistrationTests
{
    [Fact]
    public async Task Successfully_Register_Two_Jobs_With_The_Same_Type()
    {
        var first = new ProbeJob();
        var second = new ProbeJob();
        await using var h = SchedulerHarness.Create(s => s.AddScheduler());
        h.Registration.AddOrUpdate(first, new SchedulerOptions { CronSchedule = "0/2 * * * * *" });
        h.Registration.AddOrUpdate(second, new SchedulerOptions { CronSchedule = "0/4 * * * * *" });
        await h.StartAsync();

        await h.AdvanceUntilAsync(() => first.Runs >= 4 && second.Runs >= 2);

        Assert.True(first.Runs > second.Runs);
    }

    [Fact]
    public async Task Factory_Job_With_Non_DI_Argument_Passes_Provider_Validation_And_Runs()
    {
        var ran = new ConcurrentQueue<string>();
        IServiceCollection services = null!;
        await using var h = SchedulerHarness.Create(
            s =>
            {
                services = s;
                s.AddScheduler(b => b.AddJob(_ => new ArgumentJob("arg", ran), Cron(), jobName: "arg"));
            },
            validateProvider: true);

        Assert.DoesNotContain(services, d => d.ServiceType == typeof(ArgumentJob));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IScheduledJob));
        await h.StartAsync();
        await h.AdvanceUntilAsync(() => !ran.IsEmpty);
    }

    [Fact]
    public async Task Direct_And_AddJob_Registration_Of_One_Name_Run_Once_Per_Occurrence()
    {
        var direct = new ProbeJob("same");
        var added = new ProbeJob("same");
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddSingleton<IScheduledJob>(direct);
            s.AddScheduler(b => b.AddJob(_ => added, Cron(), jobName: "same"));
        });
        await h.StartAsync();

        h.Time.Advance(TimeSpan.FromSeconds(31));
        await UntilAsync(() => added.Runs == 1);
        await SettleAsync();

        Assert.Equal(1, added.Runs);
        Assert.Equal(0, direct.Runs);
        Assert.Single(h.Registration.Jobs);
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("will not run"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddJobWithBinding_Runs_With_Copied_Values_And_Reloads_Twice(bool factory)
    {
        var seen = new ConcurrentQueue<string>();
        await using var h = Bound(seen, b =>
        {
            if (factory)
            {
                b.AddJobWithBinding<BoundJob, BoundOptions>(
                    sp => new BoundJob(sp.GetRequiredService<IOptionsMonitor<BoundOptions>>(), seen),
                    Copy);
            }
            else
            {
                b.AddJobWithBinding<BoundJob, BoundOptions>(Copy);
            }
        });
        await h.StartAsync();

        await h.Control.TriggerAsync(nameof(BoundJob), TestContext.Current.CancellationToken);
        await UntilAsync(() => !seen.IsEmpty);

        Assert.Equal("hello", seen.Single());
        AssertReloadsTwice(h);
    }

    [Fact]
    public async Task Reflection_Bound_Options_Job_Reloads_Twice()
    {
        await using var h = Bound(new(), b => b.AddJob<BoundJob, BoundOptions>());

        AssertReloadsTwice(h);
    }

    [Fact]
    public void Null_Factory_Or_Bind_Is_Rejected()
    {
        var builder = new SchedulerBuilder(new ServiceCollection());

        Assert.Equal("factory", Assert.Throws<ArgumentNullException>(() => builder.AddJob((Func<IServiceProvider, ProbeJob>)null!)).ParamName);
        Assert.Equal("bind", Assert.Throws<ArgumentNullException>(() => builder.AddJobWithBinding<BoundJob, BoundOptions>(null!)).ParamName);
        Assert.Equal("bind", Assert.Throws<ArgumentNullException>(
            () => builder.AddJobWithBinding<BoundJob, BoundOptions>(_ => null!, null!)).ParamName);
    }

    private static void Copy(BoundOptions options, Microsoft.Extensions.Configuration.IConfiguration section)
    {
        options.CronSchedule = section["CronSchedule"]!;
        options.Text = section["Text"]!;
    }

    private static SchedulerHarness Bound(ConcurrentQueue<string> seen, Action<SchedulerBuilder> add)
    {
        return SchedulerHarness.Create(
            s =>
            {
                s.AddSingleton(seen);
                s.AddScheduler(add);
            },
            new Dictionary<string, string?>
            {
                ["SchedulerJobs:BoundJob:CronSchedule"] = "0 0 * * *",
                ["SchedulerJobs:BoundJob:Text"] = "hello",
            });
    }

    private static void AssertReloadsTwice(SchedulerHarness h)
    {
        foreach (var schedule in new[] { "0 6 * * *", "0 12 * * *" })
        {
            h.Configuration["SchedulerJobs:BoundJob:CronSchedule"] = schedule;
            h.Configuration.Reload();

            Assert.Equal(Cronos.CronExpression.Parse(schedule), h.Registration.Jobs[nameof(BoundJob)].Schedule);
        }
    }
}
