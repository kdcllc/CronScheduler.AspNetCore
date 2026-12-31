---
description: "CronScheduler traces and metrics for OpenTelemetry: span names, attributes and instruments."
---

# Observability

The library emits traces and metrics under the name `CronScheduler`. It does not depend on OpenTelemetry. The names are constants in `CronSchedulerDiagnostics`.

## Spans

| Span | Attributes |
| --- | --- |
| `cronscheduler.job.run {jobName}` | `cronscheduler.job.name`, `cronscheduler.job.trigger`, `cronscheduler.job.run_id`, `cronscheduler.job.scheduled_time` |
| `cronscheduler.startup_job.run` | `cronscheduler.job.name` (the job type name) |

A failed run sets the span status to Error and records `error.type` and the exception.

## Metrics

| Instrument | Meaning | Attributes |
| --- | --- | --- |
| `cronscheduler.job.duration` | run time in seconds | job name, trigger, `error.type` on failure |
| `cronscheduler.job.active` | active runs | job name |
| `cronscheduler.job.start_delay` | seconds from due time to start | job name, trigger |
| `cronscheduler.job.skipped` | skipped occurrences | job name, `reason` (`overlap` or `paused`) |

Trigger values are `cron`, `immediate` and `manual`.

## OpenTelemetry

Add the OpenTelemetry packages to your app, plus an exporter.

```csharp
using CronScheduler.Extensions.Diagnostics;

builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource(CronSchedulerDiagnostics.ActivitySourceName))
    .WithMetrics(metrics => metrics.AddMeter(CronSchedulerDiagnostics.MeterName));
```

## Health checks

`AddCronScheduler` adds a health check for the scheduler. It requires `AddScheduler`.

```csharp
builder.Services.AddHealthChecks().AddCronScheduler();

app.MapHealthChecks("/health");
```

It reports jobs that fail repeatedly and startup jobs that failed. A successful run resets a job's count of consecutive failures.

| `CronSchedulerHealthCheckOptions` member | Default | Meaning |
| --- | --- | --- |
| `DegradedFailureThreshold` | `1` | consecutive failures that report Degraded |
| `UnhealthyFailureThreshold` | `3` | consecutive failures that report Unhealthy |
| `IgnorePausedJobs` | `true` | paused jobs are not counted |
| `FailedStartupJobIsDegraded` | `true` | a failed startup job reports Degraded |

`AddCronScheduler` takes optional `name` (default `cronscheduler`), `tags` and `configure` arguments. `configure` applies to that check only, on top of the unnamed `Configure<CronSchedulerHealthCheckOptions>` values, so a second check with another `name` can have its own thresholds. A check named with the empty default name shares the unnamed options, so its `configure` changes every check that reads them.

```csharp
builder.Services.AddHealthChecks()
    .AddCronScheduler(configure: o => o.UnhealthyFailureThreshold = 5);
```
