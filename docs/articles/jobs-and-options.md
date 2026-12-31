---
description: "Register CronScheduler jobs and configure schedules, overlap policy and scope per run."
---

# Jobs and options

## Registration

```csharp
services.AddScheduler(ctx =>
{
    // settings from SchedulerJobs:ReportJob
    ctx.AddJob<ReportJob>();

    // set values in code
    ctx.AddJob<CleanupJob>(configure: o => o.CronSchedule = "@daily");

    // custom options type, derived from SchedulerOptions
    ctx.AddJob<GreetingJob, GreetingJobOptions>();
});
```

For `AddJob<TJob>` the `configure` action wins over configuration. For `AddJob<TJob, TJobOptions>` configuration wins over `configure`.

With a factory registration, you build the job yourself. Pass `jobName` to register one type more than once. The name must match `IScheduledJob.Name`.

```csharp
ctx.AddJob(
    sp => new NamedJob("Nightly", sp.GetRequiredService<ILogger<NamedJob>>()),
    o => o.CronSchedule = "@daily",
    jobName: "Nightly");
```

## Settings

| `SchedulerOptions` member | Default |
| --- | --- |
| `CronSchedule` | empty (a startup error) |
| `CronTimeZone` | local time zone |
| `CronJitterSeed` | none |
| `RunImmediately` | `false` |
| `OverlapPolicy` | `Skip` |
| `UseScopePerRun` | `true` |

`RunImmediately` applies on the first registration only.

## Overlap policy

It sets what happens when a job is due while its previous run is active.

- `Skip` (default): the occurrence is dropped.
- `Allow`: runs overlap. This is the 4.x behavior.
- `QueueOne`: one run waits and starts when the active run ends.

## Scope per run

Each run gets a new dependency injection scope, so a job can take scoped services. Set `UseScopePerRun = false` to build the job once from the root provider.

The scheduler disposes the job a factory returns. A factory that returns a container-owned singleton must set `UseScopePerRun = false`.

## Execution context

Implement `IScheduledJobWithContext` to get details about each run.

```csharp
public class ReportJob : IScheduledJobWithContext
{
    public string Name => nameof(ReportJob);

    // the scheduler calls the context overload.
    public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
    {
        Console.WriteLine($"{context.JobName} {context.RunId} {context.Trigger} {context.ScheduledTime}");
        return Task.CompletedTask;
    }
}
```

`JobExecutionContext` has `JobName`, `RunId`, `Trigger` (`Cron`, `Immediate` or `Manual`), `ScheduledTime`, `StartTime` and `Services`.

## Errors

An unhandled job exception is logged at Error with the job name and run id. To handle it, add `AddUnobservedTaskExceptionHandler` inside `AddScheduler`.

## Startup validation

The host does not start when a job is invalid: an empty or unparsable `CronSchedule`, `H` without a seed, no future occurrence, an unknown `CronTimeZone`, a mismatched job name, or a job that cannot be built. Each `AddJob` job is built once to check it. Turn this off with `ctx.ValidateOnStart(false)`.

## Configuration reload

A configuration reload updates a job's schedule and scheduler settings (`SchedulerOptions` members). Values your job reads from its own `IOptions<TJobOptions>` or `IOptionsMonitor<TJobOptions>` behave as in 4.x and are not promised to refresh. With an [options store](storage.md), a stored row wins over configuration for these settings.

A reload to an empty or invalid expression keeps the old schedule. A reload with an unknown `CronTimeZone` also keeps the previous schedule and logs an error; a job that started with an unknown zone (`ValidateOnStart(false)`) rejects reloads until the zone is fixed. A reload with a configuration value that cannot be bound, such as an unknown `OverlapPolicy`, also keeps the previous schedule and logs an error. A reload to a valid expression with no future occurrence removes the schedule.

Jobs can also be rescheduled at runtime through `IScheduleEditor.UpdateSchedule`. By default the edit is kept in memory, for one process instance, and an options reload of the job replaces it. With an [options store](storage.md), the edit is saved. Omit the time zone to keep the job's current zone. See [Monitoring](monitoring.md).
