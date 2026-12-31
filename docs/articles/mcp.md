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

A `POST` to the `MapCronSchedulerMcp` endpoint whose content type is not JSON, or names an unsupported charset, gets `415`.

An app with its own MCP server can add only the tools with `WithCronSchedulerTools` on its `IMcpServerBuilder`. `AuthorizeToolCalls` (default `true`) then protects the jobs: each tool call is checked against the authorization policy of the current endpoint, or the fallback policy, and returns a tool error when there is no policy, the endpoint allows anonymous access, the caller does not meet the policy, or there is no HTTP request (as with stdio). Chain `RequireAuthorization` on your `MapMcp`:

```csharp
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)
    .WithCronSchedulerTools();

app.MapMcp("/mcp").RequireAuthorization();
```

Set `AuthorizeToolCalls = false` only when your application authorizes the callers itself, for example with stdio or its own middleware. With it off, anyone who reaches your endpoint can run and pause jobs.

```csharp
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)
    .WithCronSchedulerTools(o => o.AuthorizeToolCalls = false);
```

- With `AuthorizeToolCalls` on (the default), the `tools/list` result of an unauthorized caller does not include the CronScheduler tools. Tools from other libraries stay listed. On a `MapMcp` with no authorization policy and no fallback policy, the CronScheduler tools are hidden from everyone.
- On your own stateful `MapMcp` with `PerSessionExecutionContext = true`, tool calls are refused even for authorized callers.
- With the legacy SSE transport, the guard sees the context of the SSE `GET` request, not of the `POST` that carries the call.

| `CronSchedulerMcpOptions` | Default | Meaning |
|---|---|---|
| `ReadOnly` | `false` | Register only the read tools |
| `AllowScheduleEdits` | `false` | Add `update_job_schedule` (no effect when `ReadOnly`) |
| `MaxRuns` | `20` | Default and maximum number of runs from `get_job_runs`, 1 to 100 |
| `AuthorizeToolCalls` | `true` | Authorize every tool call (see above) |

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

Run history is in memory, per process instance. So are edits and pause state by default, and an options reload replaces an edit. With an [options store](storage.md), edits and pause state are saved and shared.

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
