using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.StartupInitializer;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest.Monitoring;

public class HealthCheckTests
{
    [Fact]
    public async Task Thresholds_Data_And_Paused_Jobs()
    {
        var job = new ProbeJob("flaky") { Throw = new InvalidOperationException() };
        await using var h = await StartAsync(job, o =>
        {
            o.DegradedFailureThreshold = 2;
            o.UnhealthyFailureThreshold = 3;
        });

        await FailAsync(h, job, 1);
        var entry = await CheckAsync(h);
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Empty(entry.Data);

        await FailAsync(h, job, 2);
        entry = await CheckAsync(h);
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(2, entry.Data["flaky"]);
        Assert.Contains("flaky", entry.Description);
        Assert.Contains("tag", entry.Tags);

        await FailAsync(h, job, 3);
        Assert.Equal(HealthStatus.Unhealthy, (await CheckAsync(h)).Status);

        Assert.True(h.Control.Pause(job.Name));
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(h)).Status);
    }

    [Fact]
    public async Task Paused_Jobs_Count_When_Not_Ignored_And_Defaults_Degrade_On_First_Failure()
    {
        var job = new ProbeJob("flaky") { Throw = new InvalidOperationException() };
        await using var h = await StartAsync(job, o => o.IgnorePausedJobs = false);

        await FailAsync(h, job, 1);
        Assert.True(h.Control.Pause(job.Name));

        Assert.Equal(HealthStatus.Degraded, (await CheckAsync(h)).Status);
    }

    [Theory]
    [InlineData(true, HealthStatus.Degraded)]
    [InlineData(false, HealthStatus.Healthy)]
    public async Task Failed_Startup_Job(bool degraded, HealthStatus expected)
    {
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddScheduler();
            s.AddStartupJobInitializer(() => Task.FromException(new InvalidOperationException()));
            s.AddHealthChecks().AddCronScheduler(tags: new[] { "tag" }, configure: o => o.FailedStartupJobIsDegraded = degraded);
        });
        await h.Services.GetRequiredService<StartupJobInitializer>().StartJobsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, (await CheckAsync(h)).Status);
    }

    [Fact]
    public async Task Configure_Applies_To_Its_Own_Check_And_Starts_From_The_Unnamed_Options()
    {
        var job = new ProbeJob("flaky") { Throw = new InvalidOperationException() };
        await using var h = SchedulerHarness.Create(s =>
        {
            Instance(job, Cron("0 0 1 1 *"))(s);
            s.Configure<CronSchedulerHealthCheckOptions>(o =>
            {
                o.DegradedFailureThreshold = 5;
                o.UnhealthyFailureThreshold = 5;
            });
            var checks = s.AddHealthChecks();
            checks.AddCronScheduler("unnamed-only");
            checks.AddCronScheduler("strict", configure: o => o.DegradedFailureThreshold = 1);
            checks.AddCronScheduler("partial", configure: o => o.IgnorePausedJobs = false);
        });
        await h.StartAsync();
        await FailAsync(h, job, 1);

        var report = await h.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, report.Entries["unnamed-only"].Status);
        Assert.Equal(HealthStatus.Degraded, report.Entries["strict"].Status);
        Assert.Equal(HealthStatus.Healthy, report.Entries["partial"].Status);
        var shared = h.Services.GetRequiredService<IOptions<CronSchedulerHealthCheckOptions>>().Value;
        Assert.Equal(5, shared.DegradedFailureThreshold);
        Assert.True(shared.IgnorePausedJobs);
    }

    [Fact]
    public async Task A_Named_Check_Copies_Every_Property_Of_The_Unnamed_Options()
    {
        var properties = typeof(CronSchedulerHealthCheckOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var defaults = new CronSchedulerHealthCheckOptions();

        object NonDefault(PropertyInfo property) => property.GetValue(defaults) switch
        {
            bool value => !value,
            int value => value + 10,
            _ => throw new NotSupportedException($"add a non-default value for {property.Name}")
        };

        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddScheduler();
            s.Configure<CronSchedulerHealthCheckOptions>(o =>
            {
                foreach (var property in properties)
                {
                    property.SetValue(o, NonDefault(property));
                }
            });
            s.AddHealthChecks().AddCronScheduler("named");
        });

        var named = h.Services.GetRequiredService<IOptionsMonitor<CronSchedulerHealthCheckOptions>>().Get("named");

        Assert.NotEmpty(properties);
        Assert.All(properties, p => Assert.Equal(NonDefault(p), p.GetValue(named)));
    }

    private static async Task<SchedulerHarness> StartAsync(ProbeJob job, Action<CronSchedulerHealthCheckOptions> configure)
    {
        var h = SchedulerHarness.Create(s =>
        {
            Instance(job, Cron("0 0 1 1 *"))(s);
            s.AddHealthChecks().AddCronScheduler(tags: new[] { "tag" }, configure: configure);
        });
        await h.StartAsync();

        return h;
    }

    private static async Task FailAsync(SchedulerHarness h, ProbeJob job, int total)
    {
        var monitor = h.Services.GetRequiredService<ISchedulerMonitor>();
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        await UntilAsync(() => monitor.GetJob(job.Name)!.TotalRuns == total && !monitor.GetJob(job.Name)!.IsRunning);
    }

    private static async Task<HealthReportEntry> CheckAsync(SchedulerHarness h)
    {
        var report = await h.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(TestContext.Current.CancellationToken);

        return report.Entries["cronscheduler"];
    }
}
