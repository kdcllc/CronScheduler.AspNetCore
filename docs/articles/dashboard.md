---
description: "Add the CronScheduler web dashboard and JSON API to an ASP.NET Core app: run history, job actions and live schedule edits."
---

# Jobs dashboard

![CronScheduler dashboard](https://raw.githubusercontent.com/kdcllc/CronScheduler.AspNetCore/master/img/dashboard.png)

The `CronScheduler.Dashboard` package (`net10.0`) serves a web page and a JSON API from your app: job state, search and filter, run history, next occurrences, trigger, pause and resume, live schedule edits and startup job results.

```bash
dotnet add package CronScheduler.Dashboard
```

After `AddScheduler`, two lines add the dashboard:

```csharp
builder.Services.AddCronSchedulerDashboard();

app.MapCronSchedulerDashboard("/cron").RequireAuthorization("CronAdmins");
```

The app supplies authentication and the policy; the package has no login page. A complete `Program.cs` with cookie authentication:

```csharp
using CronScheduler.Extensions.Scheduler;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
builder.Services.AddAuthorizationBuilder().AddPolicy("CronAdmins", p => p.RequireRole("admin"));
builder.Services.AddScheduler(b => b.AddJob<CleanupJob>(configure: o => o.CronSchedule = "0 * * * *"));
builder.Services.AddCronSchedulerDashboard(o => o.Title = "My jobs");

var app = builder.Build();
app.MapCronSchedulerDashboard("/cron").RequireAuthorization("CronAdmins");
await app.RunAsync();

public class CleanupJob : IScheduledJob
{
    public string Name => nameof(CleanupJob);

    public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
```

## Why it fails closed

The dashboard can run, pause and reschedule jobs, so it is never open by default, including in Development. With no authorization policy on the endpoint (no `RequireAuthorization` and no fallback policy), or with `AllowAnonymous`, every request gets `403`.

A host that calls `UseRouting()` explicitly must call `app.UseAuthorization()` after it, otherwise protected endpoints return `500`. Do not set `SuppressCheckForUnhandledSecurityMetadata` to hide that error.

## Options

Set them with `AddCronSchedulerDashboard(o => ...)`.

| `CronSchedulerDashboardOptions` | Default | Meaning |
|---|---|---|
| `Title` | `CronScheduler` | Title shown by the dashboard |
| `ReadOnly` | `false` | Reject trigger, pause, resume and schedule changes with `403` |
| `AllowScheduleEdits` | `true` | Allow schedule changes |
| `RefreshIntervalSeconds` | `5` | How often the page reloads its data, 1 to 300 |

## JSON API

Paths are relative to the mapped pattern (`/cron` by default). Every endpoint is behind the same authorization. Every `POST` and `PUT` also needs the header `X-CronScheduler-Dashboard: 1`, otherwise it gets `400`.

| Method | Path | Description |
|---|---|---|
| `GET` | `/` | The dashboard page |
| `GET` | `/assets/{file}` | Script and style sheet of the page |
| `GET` | `/api/config` | `title`, `readOnly`, `allowScheduleEdits`, `refreshIntervalSeconds`, `version`, `captureExceptionDetails` |
| `GET` | `/api/jobs` | All jobs |
| `GET` | `/api/jobs/{name}` | One job, `404` when unknown |
| `GET` | `/api/jobs/{name}/runs` | Run history, newest first |
| `GET` | `/api/jobs/{name}/occurrences` | Next times; `?count=` 1 to 100, default 5 |
| `GET` | `/api/startup-jobs` | Startup job results |
| `POST` | `/api/jobs/{name}/trigger` | Run now; returns `{ "accepted": true }` or `false` |
| `POST` | `/api/jobs/{name}/pause` | Pause; `204` |
| `POST` | `/api/jobs/{name}/resume` | Resume; `204` |
| `POST` | `/api/schedule/validate` | Check a schedule: `{ "cronSchedule": "0 * * * *", "cronTimeZone": "UTC", "count": 5 }`; an omitted zone means the server's local time zone |
| `PUT` | `/api/jobs/{name}/schedule` | Change a schedule: `{ "cronSchedule": "0 * * * *", "cronTimeZone": "UTC" }` with `Content-Type: application/json`; omit `cronTimeZone` to keep the job's current time zone; `400` when invalid |

Each job route also has a form that takes the name in the query, which reaches names that a path segment cannot hold, such as `.`, `..` or one with a backslash. The dashboard page uses these. A missing or empty `name` gets `400`.

| Method | Path |
|---|---|
| `GET` | `/api/job?name=`, `/api/job/runs?name=`, `/api/job/occurrences?name=&count=` |
| `POST` | `/api/job/trigger?name=`, `/api/job/pause?name=`, `/api/job/resume?name=` |
| `PUT` | `/api/job/schedule?name=` |

An unknown job returns `404`. A `PUT` without `Content-Type: application/json` returns `415`.

A browser does not send a bearer token when it opens the page, so use cookie or ASP.NET Core Identity authentication for the UI. By default, state is per process instance; behind a load balancer each request may reach a different instance. With an [options store](storage.md), schedule edits and pause state are shared, and other instances see them at the next poll; run history stays per instance. See [Monitoring and health checks](monitoring.md).
