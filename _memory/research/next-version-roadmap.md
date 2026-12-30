---
title: "CronScheduler next version (post-4.0.0) roadmap"
topic: next-version-roadmap
date: 2026-12-29
status: shipped
recheck_by: 2027-06-30
shipped_in: [5.0.0]
goals: [release-5-0-0]
supersedes: []
memory: [20261229T223701Z-60f9e825]
---

# CronScheduler next version (post-4.0.0) roadmap

## Question

What should CronScheduler add or change after 4.0.0? The study covers comparable
schedulers, .NET 10 platform features, observability, the correctness of the execution
model, Native AOT, Cronos, developer-experience features and the support matrix.

## Load-bearing conclusions

- 4.0.0 has execution-model bugs: jobs overlap themselves, shutdown does not wait for running jobs, job exceptions go unlogged, missed occurrences replay, `RunImmediately` runs again on reload, and the background queue hangs at shutdown after a failed item. All were verified against the code.
- `TaskFactory.StartNew(async …)` must become `Task.Run`, with tracked runs awaited on stop [1].
- Per-run DI scope, an overlap policy, a manual trigger and basic telemetry are standard in peer libraries (Coravel, NCronJob, TickerQ, Sundial, Quartz).
- Libraries should instrument with `System.Diagnostics` `ActivitySource` and `Meter` only, never the OpenTelemetry SDK [2]. No OpenTelemetry semantic convention exists for scheduled jobs.
- Native AOT is broken today. `Bet.Extensions.Options` (last released 2021) blocks options binding, and `AddJob<T>` lacks `[DynamicallyAccessedMembers]`. A canary app must assert that a job actually runs.
- Cronos 0.13.0 is still the newest release. An unreleased fix (#94) affects `GetPreviousOccurrence` across DST.
- Keep `netstandard2.0` and `CronScheduler.AspNetCore`. ASP.NET Core 2.3 packages are supported on .NET Framework with no stated end date [3].

## Per-question findings

Confidence: **high** = documented by an official source · **medium** = several
independent sources agree · **low** = inferred or single community source.

### Q1: Ecosystem baseline
Overlap control and per-run scope are standard. Retries and manual triggers are common.
Dashboards, chaining and clustering separate the heavier products. — confidence: medium

### Q2: .NET 9/10 platform features
Adopt `TimeProvider` (with `Microsoft.Bcl.TimeProvider` on netstandard2.0),
`FakeTimeProvider` in tests, and `[LoggerMessage]`. Skip `PeriodicTimer`, and sleep until the
next occurrence instead. On .NET 10, `BackgroundService.ExecuteAsync` runs fully on a
background thread [4], so keep startup validation out of `ExecuteAsync`. — confidence: high

### Q3: Observability
Use `ActivitySource` and `Meter` named `CronScheduler`. Metrics: `cronscheduler.job.duration`,
`.active`, `.start_delay` and `.skipped`. Attributes: `cronscheduler.job.name`,
`cronscheduler.job.trigger` and `error.type`. — confidence: medium (the names are a
proposal modeled on Quartz and NCronJob)

### Q4: Execution model
Use `Task.Run` and track runs. Await them on stop, bounded by `ShutdownTimeout` (30 s by
default on 10.0). Compute the next occurrence from `max(NextRunTime, now)`. Sleep for
`min(next due − now, 30–60 s)` with an early wake-up when registrations change. — confidence: high (Task.Run) / low (sleep cap)

### Q5: AOT
Set `IsAotCompatible` on net10.0 only. Turn on the binding generator. Annotate `TJob` and
`TJobOptions`. Use app-supplied binding delegates, or `[RequiresDynamicCode]`, for custom
options. Add a CI canary. — confidence: low (untested)

### Q6: Cronos
0.13.0 (2026-04-29) is the latest. Unreleased fixes: #94 (DST and previous occurrence) and
#95 (reversed day-of-week range). Open issues were not determined. — confidence: medium

### Q7: Developer experience
Highest value: an overlap option, a manual trigger, startup validation (which also catches
job-name and options-key mismatches), and an execution context. Pause/resume is medium
value. Minimal-API registration complicates AOT. — confidence: low

### Q8: Support matrix
Keep netstandard2.0 this cycle. Its costs: no default interface methods, extra polyfill
packages and conditional AOT annotations. — confidence: medium

## Decisions

- **Adopted:** goal `release-5-0-0`: a single 5.0.0 release with the ranked changes 1–10, plus a GitHub Pages docs site and a paid-help support offer.
- **Rejected:** retries and timeouts in the core (apps can use Polly or a `CancellationTokenSource`), chaining, persistence, dashboards and distributed locking in the core. Health checks and locking may become optional add-on packages later.

## Open questions

- Open Cronos issues on DST, jitter and performance (not determined).
- What users ask for in this repo's issues (not fetched).
- Whether anyone relies on the current overlap or replay behavior. This informs the default-change decision.
- Whether the AOT fixes give a warning-free publish across the whole public API.

## Sources

1. [Task.Run vs Task.Factory.StartNew](https://devblogs.microsoft.com/dotnet/task-run-vs-task-factory-startnew/) — Microsoft .NET Blog, accessed 2026-12-29
2. [Distributed tracing instrumentation](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing-instrumentation-walkthroughs) — Microsoft Learn, accessed 2026-12-29
3. [ASP.NET Core 2.3 packages support](https://dotnet.microsoft.com/en-us/platform/support/policy/aspnet/2.3-packages) — Microsoft, accessed 2026-12-29
4. [BackgroundService ExecuteAsync breaking change (.NET 10)](https://learn.microsoft.com/en-us/dotnet/core/compatibility/extensions/10.0/backgroundservice-executeasync-task) — Microsoft Learn, accessed 2026-12-29
5. [TimeProvider overview](https://learn.microsoft.com/en-us/dotnet/standard/datetime/timeprovider-overview) — Microsoft Learn, accessed 2026-12-29
6. [Configuration binding source generator](https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration-generator) — Microsoft Learn, accessed 2026-12-29
7. [Cronos](https://github.com/HangfireIO/Cronos) — HangfireIO, accessed 2026-12-29
