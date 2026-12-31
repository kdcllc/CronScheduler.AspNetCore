---
description: "Trigger, pause and resume CronScheduler jobs at runtime with ISchedulerControl."
---

# Scheduler control

Inject `ISchedulerControl` to control jobs by name.

```csharp
public class JobAdmin
{
    private readonly ISchedulerControl _control;

    public JobAdmin(ISchedulerControl control) => _control = control;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _control.Pause("ReportJob");

        var started = await _control.TriggerAsync("ReportJob", cancellationToken);

        var paused = _control.IsPaused("ReportJob");

        _control.Resume("ReportJob");
    }
}
```

## Trigger

`TriggerAsync` starts a manual run. It follows the job's `OverlapPolicy`. It returns `true` when the run started or was queued. It returns `false` for an unknown job, when the run is dropped, or once the host is stopping.

The task completes when the run is started or queued, not when it ends. The token cancels the request only. A run is canceled when the host stops.

## Pause and resume

- `Pause` stops scheduled runs. A manual run still works.
- `Pause` also drops a queued scheduled run. A queued manual run is kept.
- `Resume` continues from the next occurrence. Missed occurrences are not replayed.
- Both return `false` for an unknown job.

The paused state is kept in memory only, unless an [options store](storage.md) is configured, which saves it.

## See also

- [Monitoring](monitoring.md): read job state and run history, and change schedules at runtime.
- [Dashboard](dashboard.md): view and control jobs from a browser.
