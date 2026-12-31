---
description: "What changes when you upgrade CronScheduler to 5.x, including 5.1."
---

# Migrating to 5.x

## 5.0 → 5.1

There is no breaking change. Existing code compiles and runs.

- `CronScheduler.Extensions` now depends on `Microsoft.Extensions.Diagnostics.HealthChecks`.
- A failed `AddOrUpdate` with a new job instance on a scheduled job no longer replaces the registered instance.
- The [dashboard](dashboard.md) (`CronScheduler.Dashboard`) and the [MCP endpoint](mcp.md) (`CronScheduler.Mcp`) are opt-in packages.
- A schedule changed through `IScheduleEditor`, the dashboard or MCP is kept in memory, for one process instance. It is not persisted: a restart loses it, and an options reload of the job replaces it. Subscribe to `ScheduleChanged` to persist it yourself. See [Monitoring](monitoring.md).

## 4.x → 5.0

`IScheduledJob` did not change, so existing jobs compile. Some defaults changed.

| Change | To keep the 4.x behavior or adapt |
| --- | --- |
| Overlapping runs are skipped | `OverlapPolicy = OverlapPolicy.Allow` |
| Each run gets its own DI scope | `UseScopePerRun = false` |
| The scheduler disposes factory results | a factory returning a container-owned singleton must set `UseScopePerRun = false` |
| Invalid jobs, including an empty `CronSchedule`, fail startup | `ValidateOnStart(false)` |
| Startup validation builds each job once | keep side effects out of constructors |
| Missed occurrences are not replayed | none |
| `RunImmediately` applies only once | call `ISchedulerControl.TriggerAsync` |
| `AddJob` no longer registers `IScheduledJob` | use `ISchedulerRegistration.Jobs` |
| Generic options overloads warn under AOT | use `AddJobWithBinding` |
| `Bet.Extensions.Options` was removed | add the package yourself if your app uses it |
| Background queue shutdown waits asynchronously | raise `HostOptions.ShutdownTimeout` if needed |
| A queue you register first is kept | remove it to use the built-in queue |

Read the full [Migration Guide](https://github.com/kdcllc/CronScheduler.AspNetCore/blob/master/Migration.md) before you upgrade.
