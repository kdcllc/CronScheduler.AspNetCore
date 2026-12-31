# MCP endpoint

Package `CronScheduler.Mcp` (net10.0).

```csharp
builder.Services.AddCronSchedulerMcp(o => o.AllowScheduleEdits = true);
app.MapCronSchedulerMcp("/mcp/cronscheduler").RequireAuthorization();
```

The transport is stateless streamable HTTP, and the endpoint maps POST only. Without an authorization policy every request gets 403. Call `AddScheduler` first. A `POST` that is not JSON, or names an unsupported charset, gets 415.

An app that already has an MCP server can add only the tools with `WithCronSchedulerTools` on its `IMcpServerBuilder`. `AuthorizeToolCalls` (default `true`) checks each tool call against the policy of the current endpoint, or the fallback policy, and returns a tool error when there is none or the caller does not meet it, or there is no HTTP request (stdio). Chain `RequireAuthorization` on your `MapMcp`. Set it to `false` only when the app authorizes callers itself; then anyone who reaches the endpoint can run and pause jobs.

- With `AuthorizeToolCalls` on (the default), the `tools/list` result of an unauthorized caller does not include the CronScheduler tools. Tools from other libraries stay listed. On a `MapMcp` with no authorization policy and no fallback policy, the CronScheduler tools are hidden from everyone.
- A stateful custom `MapMcp` with `PerSessionExecutionContext = true` refuses authorized callers too.
- With the legacy SSE transport, the guard sees the context of the SSE `GET` request.
- `errorMessage` and `errorDetail` can contain exception text and stack traces. In production set `SchedulerMonitorOptions.CaptureExceptionDetails = false`.

## `CronSchedulerMcpOptions`

| Option | Default | Meaning |
|---|---|---|
| `ReadOnly` | `false` | Only the read tools |
| `AllowScheduleEdits` | `false` | Adds `update_job_schedule` (not when `ReadOnly`) |
| `MaxRuns` | `20` | 1 to 100; default and maximum of the `get_job_runs` limit |
| `AuthorizeToolCalls` | `true` | Authorize every tool call |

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

Run history is in memory, per process instance. By default edits and pause state are too, and an options reload replaces an edit. With an [options store](storage.md) edits and pause state are saved, and other instances see them at the next poll.

## Client configuration

Replace the URL. Supply the token at run time: from the `CRON_TOKEN` environment variable (Claude Code, Cursor) or a password prompt (VS Code). Never commit a token.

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
