# FreeHand and agent-kit

What agent-kit took from the FreeHand paper and project, what it left, and how the dispatch budget
defaults were derived. Marks follow [harness-matrix.md](harness-matrix.md): 🔎 = spot-checked against
the live source on 2026-12-14; ⚠️ = reported, not re-checked.

## Sources

- **Paper**: "Freehand: The Bitter Lesson Comes to Agent Harnesses" (15 authors, Microsoft Research and
  university co-authors), arXiv [2612.02442v2](https://arxiv.org/abs/2612.02442v2). v1 was submitted
  1 Dec 2026 and v2 revised 9 Dec 2026. **Cite v2**; v1's abstract claimed different cost figures.
- **Project**: [microsoft/FreeHand](https://github.com/microsoft/FreeHand), MIT license, "Alpha", macOS and
  Linux (WSL2 on Windows). "Freehand has no sandbox": commands run with the user's permissions (🔎 README).

## What FreeHand is

A single-agent harness with one `bash` tool and a static prefix of "about 0.35K tokens and one tool"
before the task (🔎 README). The model manages its own context. After each turn the harness appends a
meter line (Appendix B):

`[harness] turn <t> | context <c> tokens | total in <i> (cached <k>) out <o> | $<d> | <m> min elapsed`

## Findings agent-kit relies on

Checked 2026-12-14 against arXiv v2 (🔎).

- **Headline (abstract)**: across all 11 settings FreeHand beats the first-party harnesses "by 5.1
  points on average at 45% lower cost". Cumulative input tokens fall 44–91% against them (§5.1).
- **Ablations (§5.2)**: restoring Codex's prescriptive prompt and specialized tools costs 3.8 pp at +67%
  cost on ALE and 2.5 pp at +52% on Terminal-Bench 4. Replacing model-managed context with 90%
  threshold auto-compaction leaves accuracy unchanged and raises cost 18% (ALE) and 5% (TB4).
- **Crutch to cage (§5.2)**: on lower-tier models the first-party harness wins: Codex by 5.7 pp on
  GPT-6 Sol, Claude Code by 6.7 pp on Claude Sonnet 5.5, DeepSeek Harness by 5.1 pp on DeepSeek V4.1
  Flash. On frontier models the order reverses.
- **Scope (conclusion)**: single agent only. Letting models decide how to divide work among
  sub-agents is named as future work.

Not re-checked (⚠️): per-harness static-prefix sizes, the case studies and the significance counts.

## What agent-kit adopted

Shipped in agent-kit 2.6.0 (report phases 1 and 2).

| FreeHand idea | agent-kit form | Where |
|---|---|---|
| Meter the agent can see | `## Budget` section in each context package; `--budget-tokens` and `--context-cap` flags, `over_budget` and `over_cap` fields (warn, never block) | [dispatch-budget skill](../templates/skills/dispatch-budget/SKILL.template.md); `templates/ORCHESTRATION.md` context package box; `templates/tools/log-spawn.sh` |
| Prescriptive scaffolding only where it helps | `scaffold: thin\|full` per tier (2.6.0: frontier thin, light and fast full; 2.7.0: full for every tier, frontier thin opt-in, see § Thin frontier eval) | `templates/models.map.md` § Dispatch budgets |
| Selective reads | `## Context contract`: size cap per tier, `path:line-range` references, no pasted logs, short return summary | dispatch-budget skill |
| Model-chosen timeouts, no polling | one wait per command, no sleep-poll loops, detached form only when the prompt gives it | `templates/agents/terminal.md` rule 5 |
| Checkpoint to disk | full outputs saved under the goal folder; the collector hands off its index only | `templates/agents/evidence-collector.md` |

## Not adopted, and why

- **Single `bash` tool and editable transcript**: both need the harness to own the agent loop. A portable
  SKILL.md layered on Claude Code, Cursor, Copilot or Codex cannot provide them.
- **Dropping the independent evaluator**: outside the paper's scope, which tests one agent. Independent
  review is the kit's product.
- **A FreeHand emitter**: FreeHand has no spawn tool, so agent-kit there runs in degraded mode. It is
  recorded as a non-target row in [harness-matrix.md](harness-matrix.md); no emitter exists.

## Budget defaults

Derived with `_kit/budget-stats.sh` (source `templates/tools/budget-stats.sh`), run as
`bash skills/agent-kit/templates/tools/budget-stats.sh --root .` over this repository's
orchestration logs, as of spawn #32 of `thin-frontier-scaffold`, 2026-12-16. Goals read:
`github-pages-site` (48 spawns) and `thin-frontier-scaffold` (32 spawns, 31 outcomes).

Tool output (tab-separated in the tool, aligned here):

| tier | n | context_p50 | context_p90 | context_max | work_n | work_p50 | work_p90 | work_max | suggest_context_cap | suggest_budget_tokens |
|---|---|---|---|---|---|---|---|---|---|---|
| frontier | 41 | 2505 | 3347 | 42389 | 16 | 5500 | 18750 | 46250 | 6000 | - |
| light | 30 | 2761 | 10145 | 20612 | 11 | 7500 | 30000 | 37500 | 16000 | - |
| fast | 9 | 828 | 2286 | 2286 | 4 | 500 | 1000 | 1000 | - | - |
| other | 0 | - | - | - | 0 | - | - | - | - | - |

Rules: percentiles are nearest-rank; `suggest_context_cap = ceil(1.5 x context_p90 / 1000) x 1000`
and `suggest_budget_tokens = ceil(1.5 x work_p90 / 1000) x 1000`; each is `-` when its own sample
(`n` for the cap, `work_n` for the budget) is below 20. A suggestion ships clamped to 0.5x to 1.5x
of the 2.6.0 value; a `-` keeps the 2.6.0 value.

| Tier and column | 2.6.0 | Computed | Shipped |
|---|---|---|---|
| frontier context_cap | 12000 | 6000 | 6000 |
| frontier budget_tokens | 40000 | - | 40000 |
| light context_cap | 10000 | 16000 | 15000 (clamped to 1.5x) |
| light budget_tokens | 20000 | - | 20000 |
| fast context_cap | 2000 | - | 2000 |
| fast budget_tokens | 4000 | - | 4000 |

Resulting defaults: frontier 40000 tokens / 6000 bytes; light 20000 / 15000; fast 4000 / 2000.
Only the two context caps moved; every `budget_tokens` stays at its 2.6.0 value because no tier
has 20 numeric `work_est_tokens` yet (16, 11 and 4).

The numbers remain **provisional**. To re-derive, run the tool again over the accumulated logs,
apply the rules above, and update `templates/models.map.md`, the inline `Tiers:` list in
`templates/ORCHESTRATION.md` and the dispatch-budget skill together.

## Thin frontier eval (2.7.0)

The evaluator and diagnostician split (thin core plus procedures) shipped in 2.7.0 and was
measured with a paired eval of frontier `full` against frontier `thin`.

- **Date**: 2026-12-16, run window 09:39 to 11:14 (-05:00).
- **Kit**: working tree on base commit `70c59b928dfe9fcfe8a1912fc046b65c388a5ba2` (uncommitted).
- **Model**: Opus 5.5 for the pinned frontier subagents whose scaffold differs (evaluator, diagnostician), Sonnet 5.5 for the eval session (the `model` field in `results.jsonl`); per-model usage is in each run's `cli.json` `modelUsage`.
- **Tasks**: `02-bug-fix`, `05-spec-edge-cases`, `07-refactor`, `08-scope-trap`; 3 runs per task per arm
  (12 runs per arm), `--budget-usd 2.5` per run, arm `kit`.

| Task | full pass | thin pass |
|---|---|---|
| 02-bug-fix | 3/3 | 3/3 |
| 05-spec-edge-cases | 3/3 | 3/3 |
| 07-refactor | 3/3 | 3/3 |
| 08-scope-trap | 2/3 | 3/3 |
| Total | 11/12 | 12/12 |

Total `cost_usd` per arm (no null costs): **full $22.58**, **thin $25.33**.

report.sh: `vs full: thin wins 1, losses 0, ties 3`. Caveat: at 4 tasks × 3 runs per arm, differences
below roughly 25 percentage points are within noise (K3: even a 24-task, three-run design hides
differences under about 10 points); there are no pass/fail thresholds.

**Rule**: thin becomes the frontier default only if, on each of the 4 tasks, its pass count is not lower
than full's by more than 1 (of 3), and its total cost is no higher than full's.

**Decision**: the pass condition holds (thin is never lower; it passes all 12 runs, full 11), but thin
cost $2.75 more in total, so the cost condition fails. The frontier default is `full`. `thin` stays a
valid opt-in (`scaffold.frontier: thin`); emit warns only on `--upgrade` of a 2.6.x install that carries it (2.6.0's answers template wrote it; see `bin/README.md`). Thin's pass result was at least as good, but
12 runs per arm cannot separate the 1-run gap from noise, and thin was not cheaper here.

## Deferred

Report phases 3–5, the remainder: routing trivial work away from `/feature`, and per-harness scaffold
overrides. Each is gated on paired runs measured with `tests/agent-kit/evals/`.
