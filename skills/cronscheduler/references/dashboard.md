# Dashboard

Package `CronScheduler.Dashboard` (net10.0). Call `AddScheduler` and `AddCronSchedulerDashboard`, then `MapCronSchedulerDashboard(pattern)` (default `/cron`) and chain `RequireAuthorization`.

## `CronSchedulerDashboardOptions`

| Option | Default | Meaning |
|---|---|---|
| `Title` | `CronScheduler` | Page title |
| `ReadOnly` | `false` | Reject trigger, pause, resume and edits with 403 |
| `AllowScheduleEdits` | `true` | Allow schedule changes |
| `RefreshIntervalSeconds` | `5` | 1 to 300 |

## JSON API (under the mapped path)

| Method and path | Result |
|---|---|
| GET `/api/config` | title, flags, refresh interval, version |
| GET `/api/jobs`, `/api/jobs/{name}` | job snapshots |
| GET `/api/jobs/{name}/runs` | run history, newest first |
| GET `/api/jobs/{name}/occurrences?count=5` | next times, count 1 to 100 |
| GET `/api/startup-jobs` | startup job records |
| POST `/api/jobs/{name}/trigger` | `{"accepted": true}` |
| POST `/api/jobs/{name}/pause`, `/resume` | 204 |
| POST `/api/schedule/validate` | body `{"cronSchedule": "...", "cronTimeZone": "UTC", "count": 5}`; an omitted zone means the server's local time zone |
| PUT `/api/jobs/{name}/schedule` | body `{"cronSchedule": "...", "cronTimeZone": "UTC"}`; omit `cronTimeZone` to keep the job's current time zone; 400 when invalid |

Every POST and PUT needs the header `X-CronScheduler-Dashboard: 1`. The PUT also needs `Content-Type: application/json`. An unknown job is 404.

Schedule edits and pause state are in memory, per process instance. Behind a load balancer each request may reach a different instance.

## Authorization recipes

Cookie or ASP.NET Core Identity (the app already signs users in; recommended for the browser UI):

```csharp
app.MapCronSchedulerDashboard().RequireAuthorization();
```

Policy:

```csharp
builder.Services.AddAuthorizationBuilder().AddPolicy("CronAdmins", p => p.RequireRole("admin"));
app.MapCronSchedulerDashboard().RequireAuthorization("CronAdmins");
```

JWT bearer (for calling the JSON API from tools; a browser does not send a bearer token when it opens the page):

```csharp
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddAuthorizationBuilder().AddPolicy("CronApi", p => p
    .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
    .RequireAuthenticatedUser());
app.MapCronSchedulerDashboard().RequireAuthorization("CronApi");
```

With an explicit `UseRouting()`, add `app.UseAuthorization()` after it, otherwise requests fail with 500. Do not set `SuppressCheckForUnhandledSecurityMetadata`.
