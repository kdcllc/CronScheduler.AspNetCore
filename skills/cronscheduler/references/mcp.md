# MCP endpoint

Package `CronScheduler.Mcp` (net10.0).

```csharp
builder.Services.AddCronSchedulerMcp(o => o.AllowScheduleEdits = true);
app.MapCronSchedulerMcp("/mcp/cronscheduler").RequireAuthorization();
```

The transport is stateless streamable HTTP, and the endpoint maps POST only. Without an authorization policy every request gets 403. Call `AddScheduler` first. An app that already has an MCP server can add only the tools with `WithCronSchedulerTools` on its `IMcpServerBuilder`. That route is not guarded: the endpoint you map with `MapMcp` is open to anonymous callers, who can run and pause jobs, unless you chain `RequireAuthorization` on it.

## `CronSchedulerMcpOptions`

| Option | Default | Meaning |
|---|---|---|
| `ReadOnly` | `false` | Only the read tools |
| `AllowScheduleEdits` | `false` | Adds `update_job_schedule` (not when `ReadOnly`) |
| `MaxRuns` | `20` | 1 to 100; default and maximum of the `get_job_runs` limit |

## Tools

| Tool | Arguments | Available |
|---|---|---|
| `list_jobs` | none | always |
| `get_job` | `name` | always |
| `get_job_runs` | `name`, `limit` (default `MaxRuns`) | always |
| `get_next_occurrences` | `name`, `count` (5) | always |
| `list_startup_jobs` | none | always |
| `validate_schedule` | `cronSchedule`, `cronTimeZone` (an omitted zone means the server's local time zone), `count` (5) | always |
| `trigger_job` | `name` | not `ReadOnly` |
| `pause_job`, `resume_job` | `name` | not `ReadOnly` |
| `update_job_schedule` | `name`, `cronSchedule`, `cronTimeZone` (omit `cronTimeZone` to keep the job's current time zone) | edits allowed |

Edits and pause state are in memory, per process instance, and history is too. An options reload replaces an edit.

## Client configuration

Replace the URL, and supply the token from the environment. Never commit a token.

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
