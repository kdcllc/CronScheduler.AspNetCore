---
description: "Cron format in CronScheduler: five or six fields, macros, special characters, time zones and deterministic jitter."
---

# Cron expressions

CronScheduler uses [Cronos](https://github.com/HangfireIO/Cronos) 0.13.0 to parse schedules. See the [Cronos format reference](https://github.com/HangfireIO/Cronos#cron-format).

## Format

An expression has five fields, or six when it starts with seconds.

| Field | Values | Special characters |
| --- | --- | --- |
| second (optional) | 0-59 | `* , - / H` |
| minute | 0-59 | `* , - / H` |
| hour | 0-23 | `* , - / H` |
| day of month | 1-31 | `* , - / H L W ?` |
| month | 1-12 or JAN-DEC | `* , - / H` |
| day of week | 0-6 or SUN-SAT (0 and 7 are SUN) | `* , - / H # L ?` |

## Macros

`@every_second`, `@every_minute`, `@hourly`, `@daily`, `@midnight`, `@weekly`, `@monthly`, `@yearly` and `@annually`.

## Jitter

`H` spreads run times in a fixed way. Set `CronJitterSeed` when you use it. The same expression and seed give the same schedule after a restart. Without a seed, `H` is invalid.

```json
{
  "SchedulerJobs": {
    "TelemetryJob": {
      "CronSchedule": "H H * * * *",
      "CronJitterSeed": 1207
    }
  }
}
```

A seed also adds jitter to supported macros, such as `@hourly`.

## Previous occurrence

```csharp
var registration = services.GetRequiredService<ISchedulerRegistration>();
var job = registration.Jobs["TelemetryJob"];
DateTimeOffset? previous = job.GetPreviousOccurrence(DateTimeOffset.UtcNow);
```

It uses the job's time zone. It does not change the scheduler.

## Time zones and daylight saving time

`CronTimeZone` takes a system time zone id. Without it, the local time zone is used. An unknown id fails startup validation.

Daylight saving time follows Cronos:

- Clocks move forward: an occurrence in the skipped hour runs at the next valid time.
- Clocks move back: a fixed-time expression runs once, at the first pass. An interval expression (with `*`, a range or a step) runs in both passes.

Missed occurrences are not replayed. A job runs at most once after a delay or a clock jump.
