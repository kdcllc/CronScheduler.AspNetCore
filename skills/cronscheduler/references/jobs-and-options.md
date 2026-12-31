# Jobs and options

## Registration (`SchedulerBuilder`, inside `AddScheduler`)

| Method | Use |
|---|---|
| `AddJob<TJob>(sectionName, jobName, configure)` | Base `SchedulerOptions`; all arguments optional |
| `AddJob<TJob, TJobOptions>(configure, sectionName, jobName)` | Custom options bound by reflection |
| `AddJob<TJob>(factory, ...)`, `AddJob<TJob, TJobOptions>(factory, ...)` | Build the job yourself, for example one class under several names |
| `AddJobWithBinding<TJob, TJobOptions>(bind, ...)` | Custom options, trim and AOT safe |
| `ValidateOnStart(false)` | Turn startup validation off |
| `AddUnobservedTaskExceptionHandler` | Handle unobserved task exceptions |

The default section is `SchedulerJobs`, and the default job name is the class name. `AddSchedulerJob<TJob, TJobOptions>` on the service collection registers one job without the builder.

The scheduler disposes the job a factory returns. A factory that returns a container-owned singleton must set `UseScopePerRun` to `false`.

## `SchedulerOptions`

| Option | Default | Meaning |
|---|---|---|
| `CronSchedule` | empty | Required |
| `CronTimeZone` | unset (local) | IANA or Windows time zone id |
| `CronJitterSeed` | unset | Required when the expression uses `H` |
| `RunImmediately` | `false` | Run once at start |
| `OverlapPolicy` | `Skip` | `Skip`, `Allow`, `QueueOne` |
| `UseScopePerRun` | `true` | New scope and job instance per run |

A configuration reload updates the schedule and these settings. With an [options store](storage.md), the stored row wins over configuration. A reload that cannot be applied keeps the previous schedule and logs an error. Custom members read through `IOptionsMonitor<T>` are not promised to refresh.

## Startup validation

The host does not start when a job has an empty or unparsable schedule, `H` without a seed, no future occurrence, an unknown time zone, a name different from the registered one, or cannot be constructed.

## Run context

`IScheduledJobWithContext` receives a `JobExecutionContext`: `JobName`, `RunId`, `Trigger` (`Cron`, `Immediate`, `Manual`), `ScheduledTime`, `StartTime`, `Services`.

## Jobs at runtime

`ISchedulerRegistration` has `Jobs`, `AddOrUpdate` and `Remove`. Overloads of `AddOrUpdate` without options need options already registered for that name. A job wrapper also exposes `GetPreviousOccurrence`.

## Monitoring records

- `JobSnapshot`: `Name`, `JobType`, `CronSchedule`, `CronTimeZone`, `OverlapPolicy`, `RunImmediately`, `UseScopePerRun`, `IsPaused`, `IsRunning`, `ActiveRunCount`, `HasPendingRun`, `LastRunTime`, `NextRunTime`, `LastRun`, `ConsecutiveFailures`, `TotalRuns`, `TotalFailures`, `ScheduleOverridden`.
- `JobRunRecord`: `RunId`, `JobName`, `Trigger`, `ScheduledTime`, `StartTime`, `EndTime`, `Duration`, `Status` (`Running`, `Succeeded`, `Failed`, `Canceled`), `ErrorType`, `ErrorMessage`, `ErrorDetail`.
- `StartupJobRecord`: `JobType`, `StartTime`, `Duration`, `Status`, `ErrorType`, `ErrorMessage`.

For a job registered by interface or abstract type with a factory, `JobSnapshot.JobType` is the registered type until the first run, then the runtime type of the resolved instance.

Configure history with `builder.Services.Configure<SchedulerMonitorOptions>(o => o.HistorySize = 100)`. `HistorySize` is 1 to 1000; `MaxErrorDetailLength` is 256 to 65536. Error details can contain sensitive data: set `CaptureExceptionDetails` to `false` to omit `ErrorDetail`.
