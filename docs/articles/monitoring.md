---
description: "Read job state and run history, edit schedules at runtime and add the CronScheduler health check."
---

# Monitoring and health checks

`AddScheduler` registers two services in `CronScheduler.Extensions.Monitoring`:

- <xref:CronScheduler.Extensions.Monitoring.ISchedulerMonitor> reads jobs, run history and startup job results.
- <xref:CronScheduler.Extensions.Monitoring.IScheduleEditor> checks and changes schedules at runtime.

## Read jobs and runs

| Method | Returns |
| --- | --- |
| `GetJobs` | every registered job, ordered by name |
| `GetJob` | one job, or `null` when unknown |
| `GetRuns` | the runs of a job, newest first, including runs in progress |
| `GetNextOccurrences` | the next times of a schedule, `count` 1 to 100 |
| `GetStartupJobs` | the startup jobs, in execution order |

The snippets on this page that use monitoring types assume this `using` directive.

```csharp
using CronScheduler.Extensions.Monitoring;

public class JobReport
{
    private readonly ISchedulerMonitor _monitor;

    public JobReport(ISchedulerMonitor monitor) => _monitor = monitor;

    public void Print()
    {
        foreach (var job in _monitor.GetJobs())
        {
            Console.WriteLine($"{job.Name}: next {job.NextRunTime}, failures {job.ConsecutiveFailures}");

            foreach (var run in _monitor.GetRuns(job.Name))
            {
                Console.WriteLine($"  {run.StartTime} {run.Status} {run.ErrorMessage}");
            }
        }
    }
}
```

## Run history options

Run history is kept in memory. Configure it with `services.Configure<SchedulerMonitorOptions>`.

| `SchedulerMonitorOptions` | Default | Meaning |
| --- | --- | --- |
| `HistorySize` | `50` | Runs kept per job, 1 to 1000 |
| `CaptureExceptionDetails` | `true` | Keep the full exception text in `ErrorDetail` |
| `MaxErrorDetailLength` | `8192` | Longest `ErrorDetail`, 256 to 65536 |

```csharp
builder.Services.Configure<SchedulerMonitorOptions>(o =>
{
    o.HistorySize = 100;
    o.CaptureExceptionDetails = false;
});
```

Exception details can hold sensitive data such as file paths, and the [dashboard](dashboard.md) and the [MCP tools](mcp.md) return them. Set `CaptureExceptionDetails` to `false` to omit `ErrorDetail`; the error type and message are still recorded.

## Change a schedule at runtime

`Validate` changes nothing. `UpdateSchedule` changes the schedule of one job. Bad schedule input returns a result with `Succeeded` set to `false` and an `Error`.

```csharp
public class Rescheduler
{
    private readonly IScheduleEditor _editor;

    public Rescheduler(IScheduleEditor editor) => _editor = editor;

    public bool Hourly(string jobName)
    {
        // no zone: the job keeps its current time zone.
        var result = _editor.UpdateSchedule(jobName, "0 * * * *", cronTimeZone: null);

        return result.Succeeded;
    }
}
```

- An omitted zone means different things. `UpdateSchedule` keeps the job's current zone. `Validate` uses the server's local time zone.
- Without an [options store](storage.md), edits are kept in memory only and are lost on restart, and an options reload of a job replaces the edit of that job. With a store, edits are saved.
- To persist edits, register an [options store](storage.md), or subscribe to the `ScheduleChanged` event and persist them in your app.

## State is per process instance

Manual triggers, run history and startup job results are held in memory. So are pause state and live schedule edits by default: they are not shared across replicas and are lost on restart. With an [options store](storage.md), edits and pause state are saved, survive restarts and reach other instances at the next poll.

## Health check

The health check reports jobs that fail repeatedly and failed startup jobs. It requires `AddScheduler`.

```csharp
builder.Services.AddHealthChecks().AddCronScheduler();

app.MapHealthChecks("/health");
```

`AddCronScheduler` takes `name` (default `cronscheduler`), `tags` and `configure`. `configure` applies to that check only, on top of the unnamed `Configure<CronSchedulerHealthCheckOptions>` values, so a second check with another `name` can have its own thresholds. A check named with the empty default name shares the unnamed options, so its `configure` changes every check that reads them.

| `CronSchedulerHealthCheckOptions` | Default | Meaning |
| --- | --- | --- |
| `DegradedFailureThreshold` | `1` | Consecutive failures that report `Degraded` |
| `UnhealthyFailureThreshold` | `3` | Consecutive failures that report `Unhealthy` |
| `IgnorePausedJobs` | `true` | Paused jobs do not affect the status |
| `FailedStartupJobIsDegraded` | `true` | A failed startup job reports `Degraded` |
