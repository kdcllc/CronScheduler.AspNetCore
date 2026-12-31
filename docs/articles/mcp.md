---
description: "Expose CronScheduler jobs to AI agents with the MCP endpoint, tools and client setup."
---

# MCP server for AI agents

The `CronScheduler.Mcp` package (`net10.0`) exposes the jobs to AI agents over the [Model Context Protocol](https://modelcontextprotocol.io/), using stateless streamable HTTP.

```bash
dotnet add package CronScheduler.Mcp
```

```csharp
builder.Services.AddCronSchedulerMcp(o => o.ReadOnly = true);

app.MapCronSchedulerMcp().RequireAuthorization(); // default path /mcp/cronscheduler
```

`MapCronSchedulerMcp` fails closed like the dashboard: without an authorization policy every request gets `403`. Call `AddScheduler` first. The note about `UseRouting()` in [Why it fails closed](dashboard.md#why-it-fails-closed) applies here too.

> **Warning:** an app with its own MCP server can add only the tools with `WithCronSchedulerTools` on its `IMcpServerBuilder`. That endpoint, mapped with your own `MapMcp`, is **not guarded**: chain `RequireAuthorization` on it, or anonymous callers can run and pause jobs.

| `CronSchedulerMcpOptions` | Default | Meaning |
|---|---|---|
| `ReadOnly` | `false` | Register only the read tools |
| `AllowScheduleEdits` | `false` | Add `update_job_schedule` (no effect when `ReadOnly`) |
| `MaxRuns` | `20` | Default and maximum number of runs from `get_job_runs`, 1 to 100 |

| Tool | Arguments | Available |
|---|---|---|
| `list_jobs` | none | always |
| `get_job` | `name` | always |
| `get_job_runs` | `name`, `limit` (optional) | always |
| `get_next_occurrences` | `name`, `count` (default 5) | always |
| `list_startup_jobs` | none | always |
| `validate_schedule` | `cronSchedule`, `cronTimeZone` (optional; an omitted zone means the server's local time zone), `count` (default 5) | always |
| `trigger_job` | `name` | unless `ReadOnly` |
| `pause_job` | `name` | unless `ReadOnly` |
| `resume_job` | `name` | unless `ReadOnly` |
| `update_job_schedule` | `name`, `cronSchedule`, `cronTimeZone` (optional; omit `cronTimeZone` to keep the job's current time zone) | `AllowScheduleEdits` and not `ReadOnly` |

With the defaults the server has 9 tools. `ReadOnly` leaves 6, and `AllowScheduleEdits` adds a tenth.

> [!TIP]
> Before `update_job_schedule`, pass the job's `cronTimeZone` (from `get_job`) to `validate_schedule`. An omitted zone means the server's local time zone when validating, but the job's current time zone when updating.

Edits, pause state and run history are in memory, per process instance. An options reload replaces an edit.

## Connect a client

The examples use a bearer token, so the app needs a scheme that accepts it, such as JWT bearer. Replace the URL with yours. Never commit a token.

Claude Code:

```bash
claude mcp add --transport http cronscheduler https://localhost:5001/mcp/cronscheduler --header "Authorization: Bearer $CRON_TOKEN"
```

VS Code, `.vscode/mcp.json`:

```json
{
  "inputs": [{ "type": "promptString", "id": "cron-token", "description": "CronScheduler MCP bearer token", "password": true }],
  "servers": {
    "cronscheduler": {
      "type": "http",
      "url": "https://localhost:5001/mcp/cronscheduler",
      "headers": { "Authorization": "Bearer ${input:cron-token}" }
    }
  }
}
```

Cursor, `.cursor/mcp.json`:

```json
{
  "mcpServers": {
    "cronscheduler": {
      "url": "https://localhost:5001/mcp/cronscheduler",
      "headers": { "Authorization": "Bearer ${env:CRON_TOKEN}" }
    }
  }
}
```
