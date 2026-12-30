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
