---
description: "Install the CronScheduler agent skill with the skills CLI, a Claude Code plugin, the NuGet cache or an AGENTS.md snippet."
---

# AI agent skill

An Agent Skill in [`skills/cronscheduler`](https://github.com/kdcllc/CronScheduler.AspNetCore/tree/master/skills/cronscheduler) teaches coding agents how to use the library. Get it in one of these ways.

## skills CLI

With the [skills](https://skills.sh/) CLI:

```bash
npx skills add kdcllc/CronScheduler.AspNetCore
```

## Claude Code plugin

As a Claude Code plugin:

```text
/plugin marketplace add kdcllc/CronScheduler.AspNetCore
/plugin install cronscheduler@cronscheduler
```

## NuGet cache

From the NuGet cache: the `CronScheduler.Extensions` package carries the skill that matches its version. It is not added to your project; copy it, for example into the Claude Code skills folder:

```bash
mkdir -p .claude/skills
cp -r ~/.nuget/packages/cronscheduler.extensions/<version>/skills/cronscheduler .claude/skills/
```

## AGENTS.md block

Or paste this into your `AGENTS.md` or `.github/copilot-instructions.md`:

```markdown
## CronScheduler

This project schedules jobs with CronScheduler. Before you add or change a job, the dashboard,
the MCP endpoint or health checks, read the skill in the NuGet cache:
`~/.nuget/packages/cronscheduler.extensions/<version>/skills/cronscheduler/SKILL.md`
(online: https://github.com/kdcllc/CronScheduler.AspNetCore/tree/master/skills/cronscheduler).

- A job's `Name` must equal the name it is registered with (by default the class name).
- Each job reads `SchedulerJobs:{jobName}` from configuration and needs a `CronSchedule`.
- Always chain `RequireAuthorization` on the dashboard and MCP endpoints.
- Run history is per process instance, and so are pause state and live schedule edits unless an options store is configured.
```
