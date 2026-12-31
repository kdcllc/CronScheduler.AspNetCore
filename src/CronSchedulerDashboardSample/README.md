# CronScheduler dashboard sample

A minimal API application that hosts the CronScheduler dashboard, the MCP endpoint and the health check.

## Run

From the repository root:

```bash
dotnet run --project src/CronSchedulerDashboardSample
```

The `http` launch profile listens on port 5080 in the Development environment.

| URL | Purpose | Access |
|-----|---------|--------|
| <http://localhost:5080/cron/> | Dashboard (`/` redirects here) | `CronAdmin` policy |
| <http://localhost:5080/mcp> | MCP endpoint (HTTP POST) | `CronAdmin` policy |
| <http://localhost:5080/healthz> | Health check | anonymous |

`CronSchedulerDashboardSample.http` has a request for every dashboard API endpoint and for the MCP endpoint.

## Jobs

| Job | Schedule | What it shows |
|-----|----------|---------------|
| `HeartbeatJob` | every 10 seconds | a healthy job |
| `ReportJob` | every minute, runs for 20 seconds, `QueueOne` | running and pending states |
| `FlakyJob` | every 30 seconds, fails every second run | failures in the run history |
| `CleanupJob` | 03:00 `America/New_York`, and once at startup | time zones; try pausing it |

`WarmupStartupJob` runs before the application starts. To see a failed startup job (the health check then reports `Degraded`), run:

```bash
dotnet run --project src/CronSchedulerDashboardSample -- --Demo:FailStartupJob=true
```

## Keep edits in SQLite

By default schedule edits and pause state are kept in memory and are lost on restart. To save them in a SQLite database, set `Storage:Sqlite` to a connection string:

```bash
dotnet run --project src/CronSchedulerDashboardSample -- --Storage:Sqlite "Data Source=cronscheduler-sample.db"
```

Edits and pause state then survive a restart. The first start seeds a row for each job from `SchedulerJobs`; after that the stored row wins over `appsettings.json`. `*.db` files are git-ignored.

## Demo authentication

`DemoAuthenticationHandler` signs in `demo-admin` with the `CronAdmin` role without any credentials, and only when the environment is Development, the connection comes from loopback **and** the request has no `X-Forwarded-For`, `X-Forwarded-Host`, `Forwarded`, `X-Original-For` or `X-Real-IP` header. Anywhere else the dashboard and the MCP endpoint answer `401`.

Do not copy it into a real application: use your own authentication scheme and policy. A reverse proxy on the same machine makes every request look like loopback; the header check refuses proxies that add those headers, not ones that forward none.

The sample also sets `AllowedHosts` to loopback names, so a web page cannot reach the demo admin through DNS rebinding. Change it if you serve the sample under another host name.

## Connect an MCP client

Start the sample first. The sample allows schedule edits over MCP (`AllowScheduleEdits = true`); the package default is `false`.

Claude Code:

```bash
claude mcp add --transport http cronscheduler http://localhost:5080/mcp
```

VS Code, `.vscode/mcp.json`:

```json
{
  "servers": {
    "cronscheduler": {
      "type": "http",
      "url": "http://localhost:5080/mcp"
    }
  }
}
```

Cursor, `.cursor/mcp.json`:

```json
{
  "mcpServers": {
    "cronscheduler": {
      "url": "http://localhost:5080/mcp"
    }
  }
}
```
