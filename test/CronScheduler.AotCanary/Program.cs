using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

// Published with Native AOT in CI: exits 0 only when every registration style ran a job.
var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

var ran = new RunTracker();
builder.Services.AddSingleton(ran);

builder.Services.AddScheduler(scheduler =>
{
    scheduler.AddJob<TypedJob>();
    scheduler.AddJob(sp => new FactoryJob(sp.GetRequiredService<RunTracker>()));
    scheduler.AddJobWithBinding<BoundJob, BoundJobOptions>(
        (options, section) =>
        {
            section.Bind(options);
            options.Greeting = section["Greeting"] ?? string.Empty;
        });
});

using var host = builder.Build();

await host.StartAsync();

var allRan = await Task.WhenAny(ran.All, Task.Delay(TimeSpan.FromSeconds(10))) == ran.All;

var monitoringFailure = await CheckMonitoringAsync(host.Services);

await host.StopAsync();

Console.WriteLine(allRan ? "All jobs ran." : $"Jobs did not all run. Ran: {ran}");
Console.WriteLine(monitoringFailure ?? "Monitoring works.");

return allRan && monitoringFailure == null ? 0 : 1;

// returns null when monitoring and live schedule edits work, otherwise what is wrong.
static async Task<string?> CheckMonitoringAsync(IServiceProvider services)
{
    const string job = nameof(TypedJob);
    var monitor = services.GetRequiredService<ISchedulerMonitor>();
    var editor = services.GetRequiredService<IScheduleEditor>();
    var control = services.GetRequiredService<ISchedulerControl>();
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

    // the job may be running on its own schedule, which rejects the trigger.
    while (!await control.TriggerAsync(job))
    {
        await Task.Delay(20, timeout.Token);
    }

    while (!monitor.GetRuns(job).Any(r => r.Trigger == JobTrigger.Manual && r.Status == JobRunStatus.Succeeded && r.Duration != null))
    {
        await Task.Delay(20, timeout.Token);
    }

    var validated = editor.Validate("*/5 * * * *", null);

    if (!validated.Succeeded || validated.NextOccurrences.Count != 5)
    {
        return $"Validate failed: {validated.Error}";
    }

    var updated = editor.UpdateSchedule(job, "*/5 * * * *", null);

    if (!updated.Succeeded)
    {
        return $"UpdateSchedule failed: {updated.Error}";
    }

    var snapshot = monitor.GetJob(job);

    return snapshot is { ScheduleOverridden: true, CronSchedule: "*/5 * * * *" } && snapshot.JobType == typeof(TypedJob).FullName
        ? null
        : "The snapshot does not show the edit.";
}

internal sealed class RunTracker
{
    private readonly HashSet<string> _names = new();
    private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task All => _all.Task;

    public void Ran(string name)
    {
        lock (_names)
        {
            _names.Add(name);

            if (_names.Count == 3)
            {
                _all.TrySetResult();
            }
        }
    }

    public override string ToString()
    {
        lock (_names)
        {
            return string.Join(", ", _names);
        }
    }
}

internal sealed class TypedJob(RunTracker tracker) : IScheduledJob
{
    public string Name => nameof(TypedJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        tracker.Ran(Name);
        return Task.CompletedTask;
    }
}

internal sealed class FactoryJob(RunTracker tracker) : IScheduledJob
{
    public string Name => nameof(FactoryJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        tracker.Ran(Name);
        return Task.CompletedTask;
    }
}

internal sealed class BoundJobOptions : SchedulerOptions
{
    public string Greeting { get; set; } = string.Empty;
}

internal sealed class BoundJob(RunTracker tracker, IOptionsMonitor<BoundJobOptions> options) : IScheduledJob
{
    public string Name => nameof(BoundJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        // only counts when the custom option was bound from appsettings.json.
        if (options.Get(Name).Greeting == "shalom")
        {
            tracker.Ran(Name);
        }

        return Task.CompletedTask;
    }
}
