# Troubleshooting

| Symptom | Cause and fix |
|---|---|
| Host fails to start with `OptionsValidationException` | The message lists each invalid job. Check the `SchedulerJobs:{jobName}` section, the schedule, the time zone and `Name` |
| Job runs at the wrong hour | `CronTimeZone` is unset, so local time is used |
| Job runs every minute instead of every second | Five fields are minute-based; add the seconds field |
| Occurrences are missed | The previous run is still active under `Skip`, or the job is paused. See the metric `cronscheduler.job.skipped` |
| Scoped service errors | `UseScopePerRun` is `false`; set it back to `true` |
| Custom options are empty | Read them with `IOptionsMonitor<T>.Get(jobName)` |
| Startup jobs never run | Call `RunStartupJobsAsync` before `RunAsync` |
| `MapCronSchedulerDashboard` or `MapCronSchedulerMcp` throws at startup | `AddScheduler` is missing, or `AddCronSchedulerDashboard` for the dashboard |
| `MapCronSchedulerMcp` throws while mapping the endpoint (the SDK message names `WithHttpTransport()`) | Call `AddCronSchedulerMcp` (and `AddScheduler`) before building the app |
| MCP tool returns `Not authorized to call ...` | The endpoint has no policy or the caller does not meet it; see `AuthorizeToolCalls` in [mcp.md](mcp.md) |
| Dashboard or MCP returns 403 | No authorization policy, `AllowAnonymous`, or the user does not meet the policy |
| Dashboard or MCP returns 401 or a login redirect | The caller is not authenticated |
| Endpoints return 500 | Explicit `UseRouting()` without `app.UseAuthorization()` after it. Do not set `SuppressCheckForUnhandledSecurityMetadata` |
| Dashboard POST or PUT returns 400 | Missing header `X-CronScheduler-Dashboard: 1` |
| A schedule edit disappeared | Without an [options store](storage.md) edits are in memory: restart, options reload, or another instance answered. With a store, another instance sees an edit at the next poll |
