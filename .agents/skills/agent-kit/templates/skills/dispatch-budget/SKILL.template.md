---
name: dispatch-budget
description: Dispatch budgets and context contracts for {{PROJECT_NAME}} — read before every subagent spawn and at every phase boundary of a goal to set the spawn's tier scaffold, token budget and context cap.
user-invocable: false
disable-model-invocation: true
---

# Dispatch Budget

**Purpose.** Spend tokens where decisions matter. Every role gets levers (a budget, a meter, room to
decide); procedures stay on by default for every tier, and frontier roles may opt into thin
scaffolding (FreeHand's crutch-to-cage finding; the kit's paired eval did not show thin cheaper).

## Tier and scaffold

Roles map to tiers as follows: orchestrator, evaluator, qa-evaluator and diagnostician are
`frontier` (full by default; thin is an opt-in); implementer, test-writer and evidence-collector are `light`
(full); terminal is `fast` (full). The values are inline so every harness has them,
including Copilot and Codex installs, which get no model map.

| Tier | Roles | scaffold | budget_tokens | context_cap (bytes) |
|------|-------|----------|---------------|---------------------|
| frontier | orchestrator, evaluator, qa-evaluator, diagnostician | {{SCAFFOLD_FRONTIER}} | 40000 | 6000 |
| light | implementer, test-writer, evidence-collector | {{SCAFFOLD_LIGHT}} | 20000 | 15000 |
| fast | terminal | {{SCAFFOLD_FAST}} | 4000 | 2000 |

On Claude Code and Cursor, `{{IDE_DIR}}/skills/agent-kit-models.map.md` § Dispatch budgets
repeats the same values.

- **thin**: the package's `## Rules` describe the runtime, the budget and the acceptance
  criteria, and let the subagent choose its approach, commands and timeouts.
- **full**: the package keeps explicit step lists.

If the harness rejects the model argument, follow the feature skill's
`reference/degraded-mode.md`; never guess another ID.

## Budget section

Every context package carries a `## Budget` section in this shape:

```
## Budget
tokens: <n>
context_cap: <bytes>
usd: <n|unknown>
wall_clock: <minutes|unknown>
remaining_story_budget: <n|n/a>
```

- `tokens` is the tier's `budget_tokens`, halved for `[line-patch]` fix cycles.
- `context_cap` is the tier's value.
- `remaining_story_budget` is the loop budget when the goal runs under the autonomous loop.

## Context contract section

Every context package carries a `## Context contract` section with these rules:

- The package body is at most `context_cap` bytes, not counting the verbatim write fence.
- Files are passed as `path:line-range` references, with at most 40 quoted lines in total.
- Never paste logs, test output, PDFs or whole files; give the path and how to grep it.
- Include only rule files whose scope matches the task's writes.
- State what comes back: a verdict or result, a summary of at most 2 KB, and any full output
  saved as files under `_memory/work/goals/<goal>/evidence/` and returned as paths.

Resumed and delta packages carry both `## Budget` and `## Context contract` too; a delta may
give each as one line, e.g. `budget_tokens: N · context_cap: B · scaffold: S` and
`cap B; path:line refs; ≤ 2 KB return`. Tokens follow the same tier rule, halved for `[line-patch]` fix cycles.

## Long-running commands

The caller writes the command, so the terminal never improvises.

- Give the expected duration, so the terminal sets its tool timeout to cover it.
- For jobs longer than the harness's maximum tool timeout, send a detached form:
  `nohup … > <log> 2>&1 &`, then a later spawn that reads the tail or greps the log.
- Never ask for sleep-poll loops.

## Meter and log

Before the spawn, run
`_kit/log-spawn.sh spawn … --budget-tokens <n> --context-cap <bytes>`. After the report,
`outcome` records `over_budget`. The log also carries `budget_tokens`, `context_cap`,
`over_cap` and `contract` fields.

log-spawn never blocks. Over-cap and missing-section warnings are signals to act on: trim
the package or re-plan. The existing ~60% phase-boundary checkpoint rule applies unchanged;
see ORCHESTRATION.md.

## Harness notes

- Real usage exists only where the harness exports it (for example the kit's opt-in Claude Code stop hooks);
  otherwise use chars/4 estimates and say so.
- Never rely on editing the harness transcript; it is not portable.
- Codex installs get no kit skills tree. There, ORCHESTRATION.md § Context Package
  Structure carries these rules.

## References

- `reference/freehand.md` in the agent-kit skill folder: what was adopted and why.
- The FreeHand paper, arXiv 2612.02442v2 §§ 5.1–5.2 and Appendix B
  (`https://arxiv.org/abs/2612.02442v2`).
- The project, `https://github.com/microsoft/FreeHand` (MIT, alpha).

These are background only.
