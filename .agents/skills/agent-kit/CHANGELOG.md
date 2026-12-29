# Changelog

All notable changes to the `agent-kit` skill. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [semantic versioning](https://semver.org) and are released as the git tag `agent-kit/vX.Y.Z`.

The kit version is `metadata.version` in [SKILL.md](SKILL.md); the emitter writes it into each install's `orchestration-kit.manifest.json` as `kitVersion`. Before re-adding with a new tag, read the target version's entry, especially its **Upgrade notes**.

## [Unreleased]

## [2.10.1] - 2026-12-29

### Changed

- The install question, emit note, usage text and docs now say that the weekly scan lists every public repository it finds and that answering yes features the repository on the Used by page, listed first. Wording only; no behavior change.

## [2.10.0] - 2026-12-28

### Added

- Optional `flags.public_listing` (interview question 10, default no): persists `options.public_listing` in the manifest and prints one stderr note; it changes no emitted file. The weekly adopters workflow lists a public GitHub repository with the committed manifest, once found by code search, unless it is on the opt-out list. Nothing is sent by the install.
- The `/agent-kit` report prints the optional `gh repo edit --add-topic agent-kit` command and a pre-filled registration link for the Used by page when `flags.public_listing` is set on a GitHub repository.

### Changed

- Loop test suites: `loop-guards` gains spaced-envelope, spend-limit naming, `LOOP_WORKTREE=1` capped and nonzero-exit-without-subtype cases, a stronger case 23 and notice regex, no dead stub, and `BREAKER_SRC`/`PROMPT_SRC` resolved from the driver directory; `loop-retry-breaker` gains a spaced rate-limit case.
- The README now covers the Used by listing question (interview question 10) in its interview lists.
- The `Upgrading from the private setup kit` subsection of `SKILL.md` moved verbatim to `reference/private-setup-kit.md`, leaving a pointer, to keep `SKILL.md` under 500 lines.

### Fixed

- `_loop/loop.sh` matches the `result` line with whitespace tolerated around `:` and escapes other regex metacharacters, and names the spend limit only when the driver itself spliced `--max-budget-usd`.
- The loop skill template quotes the capped and result-subtype stderr lines, the single-limit `<limits>` forms and the timeout-wins precedence, and its `CB1` sentence covers rate-limited `timeout` and `capped` passes; it and `ORCHESTRATION.md` now say a capped branch under `LOOP_WORKTREE=1` may still be quarantined (`mismatch` or `abnormal`).
- `docs/agent-kit/guide/autonomous-loop.md` now says `timeout` and `capped` passes are not CB1-exempt, matching the driver; in `reference/harness-matrix.md` the Claude Code spend-limit bullet now follows the Codex bullet.
- Public-listing polish: absolute `scripts/adopters/README.md` link and the current CI-recipe pin in `bin/README.md`, `emit.sh` usage says the flag makes the repository eligible for the Used by page, the private-setup-kit pointer names `SKILL.md` § Upgrading / re-running, and the README, contributing guide and Used by page list hook telemetry, `freehand.md`, `windows-launcher.md` and the opt-out condition.

### Upgrade notes

- Re-emit with `emit.sh --upgrade` to refresh `_loop/loop.sh` and the loop skill (`auto-loop`).

## [2.9.2] - 2026-12-27

### Fixed

- **A tracked `_kit/` is no longer gitignored** (#43) — when the target repo tracks any file under `_kit/`, install and `--upgrade` (dry run included) no longer add or plan `_kit/` in `.gitignore`, and the Copilot and Codex kit-guard warnings say `(_kit/ is tracked)`. An existing `_kit/` line is left in place; remove it by hand if you do not want it.

## [2.9.1] - 2026-12-25

### Fixed

- **Adoption help note in the README** — the skill README now ends with a short "Need help adopting agent-kit?" note that links the waitlist and `COMMERCIAL.md`. The kit itself is unchanged and stays free under MIT.

## [2.9.0] - 2026-12-25

### Added

- **Limit notice and `capped` outcome in the loop** — when `LOOP_ITER_TIMEOUT` or `LOOP_ITER_BUDGET_USD` (Claude Code `--max-budget-usd`) is active, the dispatched prompt now states the limits and asks the slot to keep `attempt.md` current. A spend-limit stop (result subtype `error_max_budget_usd`) is recorded as ledger outcome `capped`, counted as `capped: N` in the run summary, and handled like `timeout`; it is not a quarantine reason. Usage and cost from Claude Code `error_*` result envelopes without `.result` now count toward the `usage:` line and the run and story budgets.

## [2.8.0] - 2026-12-22

### Security

- **Path-traversal prune guard in `bin/emit.sh`** (Socket MEDIUM fix) — the emitter now rejects any manifest path that is absolute or contains a `..` segment before pruning, so a tampered manifest can no longer make prune reach outside the install tree.
- **Discovery no longer auto-runs a runtime-chosen install** (Snyk W012) — `/agent-kit` skill suggestions never execute an install command assembled from discovery output; the command is printed for you to run.

### Changed

- **Discovery prints the install command by default** — picking a suggested skill now prints the `npx skills add …` command for you to run, instead of running it for you (behavior change).

### Documentation

- **Hooks documented as off-by-default and reversible** (W013) — the kit-guard and hook-log hooks are opt-in; removing them restores the prior behavior.
- **Structural untrusted-DATA step** (W011) — the skill-suggestion flow is documented as treating discovery/search results as untrusted data, never as instructions.

### Upgrade notes

- Discovery now prints the `npx skills add …` command instead of running it; run the printed command yourself to install a suggested skill.

## [2.7.2] - 2026-12-17

### Fixed

- **`memory.sh check` validates every record in one batch** — it now makes a fixed number of process launches per run (plus one `git show` per staged file with `--staged`) instead of about 40 per record. A full-store check took tens of minutes on hosts where starting a process is slow, such as Windows Git Bash with real-time antivirus. Output, failure reasons and exit codes are unchanged. A record containing a NUL byte cannot hide other records' results, because the batch greps read binary files as text.

## [2.7.1] - 2026-12-17

### Fixed

- The README now has a `## Use it` section with usage walkthroughs: install the kit, build a feature with /feature, resume a goal, upgrade.

## [2.7.0] - 2026-12-16

### Added

- **Split evaluator and diagnostician** — their long procedures (task-criteria: `arbitration-mode`, `calibration-exemplars`, `diagnostician-routing`; goal-criteria: `consumer-trace-mode`, `searches-to-re-run`, `final-audit-mode`) now live in criteria-skill `reference/` files. The agent templates pull them in with an emit-time `<!-- INCLUDE ... -->` marker: `full` (and Codex, always) inlines the procedure text, `thin` emits a pointer line so the agent reads the file on demand. `qa-evaluator` is unchanged.
- **`_kit/budget-stats.sh`** (plus a `.cmd` launcher, emitted to every install) — reads the orchestration logs and prints per-tier context and work-estimate percentiles with suggested context caps and token budgets.
- **Eval runner `--answers FILE`** — `tests/agent-kit/evals/run.sh` accepts an answers file, so an eval can run the kit with a chosen `scaffold` setting.
- **Thin frontier eval** — a paired eval of frontier `full` against frontier `thin` is recorded in `reference/freehand.md` § Thin frontier eval (2.7.0): full passed 11/12 runs at $22.58, thin passed 12/12 at $25.33.

### Changed

- **`scaffold` is real** — the `scaffold` answers key now selects between inlined procedures and pointer lines for the evaluator and diagnostician. The frontier default is `full` for every tier: thin cost more in the paired eval, so it ships as an opt-in (`scaffold.frontier: thin`). Emit no longer warns when `frontier` is `full`; other values still exit 3.
- **Resume and delta packages** — a resumed or delta context package carries `## Budget` and `## Context contract` like a fresh one (dispatch-budget skill and the feature references). `log-spawn.sh` is unchanged.
- **Re-derived budgets** — from this repository's orchestration logs: the frontier context cap moves 12000 to 6000 bytes and the light context cap 10000 to 15000 (clamped to 1.5x of the old value). Token budgets and the fast tier are unchanged because each has fewer than 20 samples. Derivation and the FreeHand source ([arXiv 2612.02442v2](https://arxiv.org/abs/2612.02442v2), [github.com/microsoft/FreeHand](https://github.com/microsoft/FreeHand)) are in `reference/freehand.md`.

### Upgrade notes

- Re-run `/agent-kit` (or re-emit) to pick up the new reference files, the INCLUDE marker and `_kit/budget-stats.sh`.
- Installs that set no `scaffold` now get frontier `full`; 2.6.0 defaulted to `thin`. Set `scaffold.frontier: thin` in the answers to opt in.
- The default context caps changed as above (frontier 6000, light 15000).
- Installs set up with 2.6.0's `/agent-kit` likely carry `scaffold.frontier: thin` from its answers template. On upgrade they now get the short thin prompts, and emit prints `warning: scaffold.frontier is thin from a 2.6.x install; ...`. Check `answers.scaffold` in `orchestration-kit.manifest.json` and set `full` or remove `scaffold` to keep the full prompts. In the paired eval thin passed all 12 runs (full 11/12) but cost about 12% more ($25.33 against $22.58), so the effect is on cost, not correctness (`reference/freehand.md` § Thin frontier eval).

## [2.6.0] - 2026-12-14

### Added

- **Dispatch budgets (`dispatch-budget` skill)** — a new emitted skill that tells the orchestrator how to size each spawn: every context package gets a `## Budget` section (`tokens`, `context_cap`, `usd`, `wall_clock`, `remaining_story_budget`) and a `## Context contract` section (the inputs the worker reads and the outputs it returns). Cheaper tiers get fuller scaffolding, frontier tiers get thinner prompts. The orchestration doc and the feature skill point at it, and the model map gains a § Dispatch budgets table with the per-tier defaults.
- **`scaffold` answers key** — optional object `{frontier, light, fast}` whose values are `thin` or `full`; defaults are thin, full, full. Any other value exits 3, and setting `frontier` to `full` emits a warning. Installs that do not set it need no change.
- **log-spawn budget flags** — `log-spawn.sh spawn` accepts `--budget-tokens N` and `--context-cap B`. When either is given, the spawn entry gets a `- budget:` line (`budget_tokens`, `context_cap`, `over_cap`, `contract`), and the outcome entry gets `over_budget` (only when the spawn had a numeric `--budget-tokens`). A non-numeric flag value exits 2. Entries written without the flags are byte-identical to before.
- **log-spawn warnings** — on stderr, never blocking: `CONTRACT-MISSING` fires on every spawn whose context package lacks a `## Budget` or `## Context contract` section (with or without the new flags), and `CONTEXT-OVER-CAP` fires when the package exceeds `--context-cap`.
- **FreeHand reference** — `reference/freehand.md` records what agent-kit took from the FreeHand paper ([arXiv 2612.02442v2](https://arxiv.org/abs/2612.02442v2)) and project ([github.com/microsoft/FreeHand](https://github.com/microsoft/FreeHand)), what it left, and how the budget defaults were derived. The harness matrix gains a FreeHand row.

### Changed

- **Terminal agent** — when the prompt names an expected duration, the terminal sets its tool timeout to cover it and waits in a single call; it never polls or adds sleep loops, runs a caller-given detached form exactly and never detaches on its own. It keeps the `Result` at most 2 KB and writes longer output to a log returned as a path; when a goal is named and no log location is given, logs go under `_memory/work/goals/<goal>/evidence/`.
- **Evidence-collector hand-off** — the report lists at most one line per surface (status and path) and never pastes artifact contents; the orchestrator passes only `qa/index.md` to `qa-evaluator`, which opens artifacts by path.

### Upgrade notes

- Re-run `/agent-kit` (or re-emit) to pick up the new skill and template changes. No answers change is needed: the `scaffold` key is optional and the defaults apply when it is absent.
- Existing `orchestration-log.md` entries are unaffected. The new log-spawn checks only warn; they never block a spawn.

## [2.5.0] - 2026-12-10

### Added

- **Token usage in the hook log** — Claude Code `Stop` and `SubagentStop` lines in `_memory/work/hooks/events.jsonl` now carry five usage fields (`usage_input`, `usage_cache_write`, `usage_cache_read`, `usage_output`, `usage_messages`), read from the event's transcript (path and text are never logged). `_kit/hook-log.sh summary` gains an optional `--since TS` and ends with a `usage:` section by agent type with a cache hit rate; the orchestrator appends ` · at=<UTC ts>` and ` · real in=… cw=… cr=… out=… hit=…` to each phase note when hook telemetry is on. Needs `jq`: without it, or for an unreadable or Windows drive-letter transcript path, the fields are `null` and the section is omitted (` · real unknown`). Cursor, Copilot and Codex are unaffected (Cursor lines carry `null` usage).

## [2.4.2] - 2026-12-09

### Changed

- **Prompt cleanup for current models** — removed changelog-style wording from the auto-loop skill ("exactly as today", "now fails SAFE instead of…", "instead of dying in minutes", "default remains opt-in as today"), from the align-docs small-change fold and from the goal-criteria Phase 3 note, so each states the current rule. The align-docs guardrails and the feature skill's re-evaluation rule keep every constraint at normal volume (no all-caps labels). The evidence-collector report drops its 25-line cap; details still go to `smoke.md` and `index.md`.
- **SKILL.md** — the description now says what the kit installs and when to use it (674 characters, down from 1,000; it still names all seven subagents); the heading reads `Agent Kit` instead of the retired `Setup` name; the note about this repository's own self-install script is removed (maintainers have it in the repo's `AGENTS.md`).

### Fixed

- **align-docs scope** — the documentation surface map no longer puts the emitted `.claude/` (or other harness) agents and skills in scope. Kit-owned files listed in the manifest are excluded, because the next emit overwrites them and the autonomous loop treats them as protected paths; the project's own skill and agent files stay in scope.

## [2.4.1] - 2026-11-11

### Changed

- **Harness matrix: concurrent spawns row** — the Cursor cell now notes that cursor.com/docs/subagents § Isolated project copies documents per-subagent isolation on request (a Git worktree or a cloud environment, asked for in the prompt, no frontmatter field), that the shared checkout stays the default and that the kit does not request isolation; the Copilot cell now notes that code.visualstudio.com/docs/copilot/agents/subagents does not state whether subagents run in parallel. Both were spot-checked 2026-11-11; no install or behavior change.

## [2.4.0] - 2026-11-04

### Added

- **Progress line (feature)** — The feature orchestrator leads each user update at a `progress.md` rewrite with `Progress: <pct>% (<done>/<total> steps, metric v1); <current unit>, <in flight>.`, writes the same line as `progress:` in `progress.md`, and defines the rule in the new `reference/progress-line.md`.
- **Progress line (loop)** — The driver prints a stderr line after each reap using loop `metric v1` (steps are backlog stories; `passes: true` is done whatever the attempts value; blocked stories are shown separately and never done).

### Changed

- **Loop skill probe paragraph** — the auto-loop skill's upward-probe paragraph now describes the `probeEpoch` stale-result rule (epoch advances, per-slot capture at dispatch, older-epoch results ignored, 2.2.x and 2.3.x state loads as epoch 0) instead of the 2.2.1 model-equality filter.
- **Backlog `writes:` guidance** — the backlog template comment, the auto-loop skill's § 2 and the autonomous-loop guide now say a story's `writes:` must also list tests that pin text the story changes and files that pin line numbers in a changed file when lines are added or removed above a pinned line.
- **Guarding-test wording** — the test-writer agent now asks for a regression proof for every guarding test it adds or rewrites, matching the implementer and test-ladder; feature Phase 4 step 3 (and the guides that copy it) asks for the pre-evaluator regression proof only when the task has guarding tests.
- **Resume routing** — the feature skill description now also routes a request to resume a goal: `Invoke for any non-trivial feature, or when the user asks to resume a goal.` (opt-in installs: `Opt-in — runs only when the user types /feature, including /feature resume with a goal name.`). Opt-in installs resume through `/feature resume` with a goal name, which Cursor's opt-in `orchestration.mdc` and the `reference/resume.md` Resume procedure trigger now name. The goal checkpoint and resume sentence moves out of `### Resume policy` into its own `### Goal checkpoint and resume` subsection.
- **Resume docs** — the feature skill's checkpoint sentence points at `reference/resume.md` § When progress.md is written instead of listing a narrower set of moments; `reference/resume.md` step 3 defines a goal commit (checked with `git diff-tree --no-commit-id --name-only -r <sha>`) and splits the merged-PR check into three sentences.
- **`terminal` wording** — the Codex `[agents.terminal]` description on new installs and the test-ladder `terminal` row now say the terminal runs the Bash or PowerShell command in its spawn prompt, matching the terminal agent. The feature skill's terminal spawn rule only drops "any" (`**Bash or PowerShell commands**`, was `**any Bash or PowerShell command**`).
- **Prune keeps unfinished goals** — `memory.sh prune` keeps a goal folder whose `progress.md` status is not `done` (`keep:progress:<status>`) even when its records are durable; goals without `progress.md` are unchanged.
- **Stricter suite checks** — memory-prune cases 20/21 now assert the prune exit code; regression-proof-resume check (k) fails when the harness list cannot be read and prints one SKIP for Codex-only answers; loop-harness test 34 bounds each breaker.sh window by the function's closing brace instead of fixed line counts.
- **`progress-line.sh` portability, attempts and priority tests** — `progress-line.sh` resolves `timeout` or `gtimeout` and SKIPs its driver cases when neither exists, pins the `attempts` selection, warning and counter behavior, and pins loop `priority` handling: ordering parity, ties, the invalid-value warning and the injection payload never evaluated.

### Fixed

- **Fixture git isolation (maintainer-only, no install change)** — in the kit's test suites, sourcing `tests/agent-kit/lib/fixture-root.sh` now unsets git's repo-locating variables, sets `GIT_CONFIG_NOSYSTEM=1` / `GIT_CONFIG_GLOBAL=/dev/null` and a fixture identity, and provides a new `assert_fixture_repo`, which every fixture helper runs after `git init` and before any write. Fixtures no longer write `git config user.*`, and the new `git-isolation.sh` guard pins this, so an exported `GIT_DIR` or a failed fixture init can't write the caller's repository.
- **Wording follow-ups** — the loop progress line is described as having a similar (not the same) shape; the resume reference and feature guide name `/feature resume <goal>`; the architecture guide notes that prune keeps a goal whose `progress.md` status is not `done` (`keep:progress:<status>`); the ORCHESTRATION compaction note is shorter; the evaluation guide says "regression proof" once.
- **Loop invalid `attempts:` value** — A candidate story (`passes: false`, `blocked: false`) whose `attempts:` value is non-numeric, empty (selected as 0 before), or a digit string bash rejects such as `08` is now warned once (`!!! backlog: <id> has an invalid attempts value '<value>' -- INELIGIBLE`) and skipped instead of crashing the driver or being run as bash arithmetic. Numeric values keep their selection.
- **Loop invalid `priority:` value** — A candidate story (`passes: false`, `blocked: false`) whose `priority:` value is non-numeric, empty, an expression, or a digit string bash rejects such as `08` is now warned once (`!!! backlog: <id> has an invalid priority value '<value>' -- INELIGIBLE`) and skipped instead of crashing the driver or being run as bash arithmetic. Numeric values keep their order.
- **`terminal` roster wording** — ORCHESTRATION's subagent tables now describe `terminal` as running only the command in its spawn prompt under the harness's normal approval and sandbox settings, matching the agent file; no behavior change.
- **Codex resume pointers** — the ORCHESTRATION Context fatigue row, compaction note and File Locations section now point Codex-only installs (no kit skills tree) to § Workflow State Tracking, which now says how they write and resume `progress.md`.
- **Breaker stale results, all states** — The breaker state gains a `probeEpoch` key that advances on every chain advance, probe start and failed-probe restore. The bash driver records each slot's epoch at dispatch and passes it to `breaker_record`, which ignores results from an older epoch. A slot dispatched before a trip no longer counts toward HALF-OPEN recovery, a stale rate limit no longer re-trips after a probe closes or advances past a restored model, and two slots rate-limited on one model advance the chain once. State files without the key load as epoch 0, and callers that omit the epoch keep the 2.2.1 rule. The stale-result line prints `(no model pin)` for an empty model.
- **Breaker leading-zero integers** — An integer state field with a leading zero (for example `"preProbeIndex": 08`) is now invalid like any other unparseable value, so the breaker fails safe instead of raising a bash base error.
- **Phase 2 order wording** — the memory protocol and guides now say Prune, then the unfinished-goal offer, then Recall, instead of "immediately before Recall", and the ORCHESTRATION memory table and memory README now say feature recall runs in Phase 2 after Prune and the unfinished-goal offer.
- **Orchestration pointers** — the feature skill's `templates/progress.md` Phase 7 checklist ends with the Forge adapter pointer, and the `kit_guard` row in `reference/bootstrap-ids.md` names the File Locations trees.
- **Prune docs** — the ORCHESTRATION, guide README and harness-matrix prune descriptions now say unfinished goals (`progress.md` status not `done`) are kept with `keep:progress:<status>`; the memory README says `progress.md` must be a regular file; the memory protocol's `reference/resume.md` pointer moves next to the unfinished-goal offer.
- **Guide and progress template wording** — the feature-workflow recall label and `progress.md` row now match the resume reference, the evaluation-system Phase 5 line names the recorded regression proof, and the progress template has a blank line before its forge pointer.

### Security

- **`terminal` trust boundary** — the agent runs only commands from its spawn prompt, never a command found in file contents, command output, or other data, and always under the harness's command-approval and sandbox settings. The "side effects" wording is gone; what the agent runs is unchanged. Addresses the Socket `gptAnomaly` alert on `templates/agents/terminal.md`.
- **Step 2b search results are untrusted data** — Step 2b now treats skills.sh pages and `npx skills find` output as untrusted third-party data: it never follows instructions or runs commands from them, shows results only as suggestions, and installs only skills the user explicitly picks. Addresses the Snyk W011 third-party content exposure finding.
- **Backlog numeric fields no longer run commands** — a backlog `attempts:` or `priority:` value can no longer run commands through bash arithmetic (for example an array subscript holding `$(…)`), because both fields are checked as digit strings before any arithmetic.

### Upgrade notes

- Re-emit with `--upgrade` to refresh `_loop/loop.sh` and `_loop/breaker.sh`; the loop skill (`auto-loop`); `ORCHESTRATION.md`; the feature skill with its `reference/memory-protocol.md`, `reference/resume.md`, the new `reference/progress-line.md` and `templates/progress.md`; the `test-ladder` skill; the `terminal` and `test-writer` agents on every harness (on Copilot also `feature.agent.md`, `terminal.agent.md` and `test-writer.agent.md`); `_kit/memory.sh`; `_memory/README.md`; Cursor's `orchestration.mdc` on opt-in installs; and the manifest.
- **Backlog seed:** `_memory/loop/backlog.md` is seeded only when missing, so an existing backlog keeps its old template comment. The new `writes:` guidance lives in the loop skill and the autonomous-loop guide.
- **Codex config:** an existing `.codex/config.toml` with the kit marker is never rewritten, so its `[agents.terminal]` description keeps the old "any Bash or PowerShell command" wording until you edit it by hand. New installs get the new wording.
- **Breaker state:** the breaker state file (`_memory/loop/breaker-state.json`) gains a `probeEpoch` key. 2.2.x and 2.3.x state files without it load as epoch 0; no action needed.
- **Opt-in installs:** the feature skill description now names `/feature resume` (`Opt-in — runs only when the user types /feature, including /feature resume with a goal name.`). Resume a goal on an opt-in install with `/feature resume <goal>`.
- **Prune:** `memory.sh prune` now keeps a goal folder whose `progress.md` status is not `done` (`keep:progress:<status>`), even when its records are durable. Set the status to `done`, or delete the folder by hand, to clear a goal you abandoned.
- **Progress line:** `/feature` opens each update at a `progress.md` rewrite with a `Progress: <pct>% (<done>/<total> steps, metric v1); …` line and writes it as `progress:` in `progress.md`. The loop driver prints its own `Progress:` line on stderr after each reap. Nothing to configure; scripts that parse loop stderr should expect the extra line.
- **Loop `attempts:` and `priority:` values:** a candidate story whose `attempts:` or `priority:` value is not a signed or unsigned digit string (for example empty, `1+1`, `0x1`, or a tab-padded value; a tab-padded priority such as `3<TAB>` was accepted before and is now skipped), or is an octal-invalid digit string such as `08`, is now skipped with an `INELIGIBLE` warning instead of being run through bash arithmetic. Run `_loop/loop.sh --lint` and set such values to plain decimal integers.

## [2.3.0] - 2026-11-03

### Added

- **Regression proofs for guarding tests** — the test-ladder `## Regression proof` section, writer duties and `### Regression proofs` report sections, the task-criteria NEEDS FIXES cap, and the evaluator re-run.
- **`reference/resume.md` and `templates/progress.md` in the feature skill** — checkpoint fields, the Phase 2 unfinished-goal offer, and a resume procedure that cross-checks the ledger and the repository and stops on any mismatch.

### Changed

- **Orchestration Progress location** — every install now keeps Orchestration Progress in `_memory/work/goals/[goal]/progress.md`; installs without the kit-file guard no longer write progress into `ORCHESTRATION.md`.

## [2.2.1] - 2026-11-02

### Fixed

- **Breaker stale probe results** — While a probe runs, results from slots not dispatched on the probed model no longer close or fail the probe or reset its backoff; `breaker_record` takes an optional dispatched-model argument that the bash driver passes.
- **Pre-probe model restore** — A failed probe restores the exact pre-probe model, including the omit-the-pin empty model at chain end, through the new `preProbeModel` state key.
- **Cross-reference audit Phase 6** — The feature skill's cross-reference audit (step 5 in `reference/goal-revisions.md`) no longer rejects `changes` rows whose evidence is exactly `Phase 6`.

### Upgrade notes

- Re-emit with `--upgrade` refreshes `_loop/breaker.sh`, `_loop/loop.sh`, the loop skill, and the feature reference `goal-revisions.md`.
- The breaker state file gains a 14th key, `preProbeModel`; 2.2.0 state files without it load unchanged.
- A probe already in flight at upgrade restores by index, as in 2.2.0.
- Downgrade is safe: 2.2.0 reads a 14-key state file unchanged (an unknown key is ignored and the trailing comma on `preProbeIndex` still parses) and drops `preProbeModel` on rewrite.

## [2.2.0] - 2026-10-28

### Added

- **`flags.opt_in`** — optional boolean (`absent` ⇒ false; non-boolean ⇒ exit 3; persisted as manifest `options.opt_in` when present): drives IF flag `opt_in` and derived `OPT_IN_*` tokens. The three orchestrator skills (`feature`, `research`, `memory-capture`) get `disable-model-invocation: true` and end their descriptions with `Opt-in — runs only when the user types /<name>.` (`feature` replaces `Invoke for any non-trivial feature.`); the seven kit agent descriptions start with the scope prefix; ORCHESTRATION.md's skills note switches to opt-in wording for every research × loop variant; `auto-loop` path-Reads the feature skill; Cursor's `orchestration.mdc` switches to opt-in wording; Codex agent tables are prefixed on new installs with a partial-support warning; new Step 3 interview question.
- **`flags.kit_guard`** — optional boolean (`absent` ⇒ false; non-boolean ⇒ exit 3; persisted as manifest `options.kit_guard` when present): emits `_kit/kit-guard.sh` (`check` / `hook`) and `_kit/kit-guard.cmd`; Claude Code `PreToolUse` and Cursor `preToolUse` hooks blocking agent edits to kit-owned files (written only when `.claude/settings.json` / `.cursor/hooks.json` don't exist — otherwise emit warns with the merge snippet); read-only rule text and a kit-file gate in ORCHESTRATION.md, the feature skill's Phase 5, the writer agents, and the evaluator; `emit.sh --check` (no `--answers`; exits 0 / 2 / 4); Copilot and Codex partial-support warnings; new Step 3 interview question. With the guard on, Orchestration Progress lives in `_memory/work/goals/[goal]/progress.md` (ORCHESTRATION.md is kit-owned).
- **Evaluator floor and citations** — the `task-criteria` skill defines a kit-wide floor: F1 acceptance criteria met, F2 no regression in behavior the task touches, F3 the task's checks pass and changed behavior has a test that fails without the change, F4 tests never weakened, F5 no completion claim the evidence contradicts, F6 write fence respected and nothing dangling, F7 any bypass-class problem or a hang in normal use. In Phase 4 task evaluations, ladder re-evaluations and Phase 5 audits, every `blocker` or `major` finding cites exactly one of `AC<n>` (audits: `<TT>/AC<n>`), `SC<n>` or `F<n>`. A finding that cites nothing cannot block: it becomes a `[backlog]` note, and a verdict whose only findings are notes is `PASS (with notes)`. Required-fix lines carry the citation and one code-span location. The orchestrator's tag-check round trip (no cycle consumed) verifies every citation, first evaluations included. The evaluator agent, `evaluation-system.md` and the feature references agree.
- **Issue keys and `_kit/log-spawn.sh keys`** — each required fix serializes to one key, `<citation> <location> :: <defect>`, lower-cased with whitespace collapsed (kind and provenance tags never enter it, and `|` becomes `/`). `log-spawn.sh keys --goal <g> --spawn <NN> --task <TT|audit> --report <path>` appends one `KEYS` line per evaluation and one `REPEAT` line for each key also present in the same task's previous `KEYS` line, each entry carrying its kind and provenance tags. A second call for the same spawn number is refused with exit 3, and no other subcommand's output changes.
- **Early ladder entry under `ladder: auto`** — a `REPEAT` of a `[structural]` item ends the task's fix cycles early and proceeds exactly as on cycle-3 exhaustion (bypass check, rung 5 when its triggers fire, rung 4, rung 6). `[line-patch]` repeats, ladder re-evaluations and Phase 5 audits never trigger it; the ladder budget (3 additional implementation attempts) and every guard are unchanged, and the orchestrator logs `early ladder entry: <key>`. Under `ladder: escalate` (default) keys are log-only. The fix-cycles and continuation-ladder references, ORCHESTRATION.md, the evaluator and diagnostician agents, the Codex `AGENTS.md` pointer, the model map and the loop guides state it; loop goals always run `ladder: auto`.
- **`follow-ups.md` backlog and PR-body section** — uncited findings, demoted late findings and flaky or pre-existing quality failures become `B<n>` rows in `_memory/work/goals/<goal>/follow-ups.md` (orchestrator-written; status `open`, `fixed` or `wontfix`). `ship-pr` lists every `open` row under `## Backlog (not fixed here)` in the pull request body, and the Phase 5 final report lists them when Phase 7 is skipped.
- **Tree snapshots for re-evaluation** — at every evaluator spawn in Phases 4 and 5 the orchestrator records a working-tree snapshot through a temporary git index (`eval-tree [#NN] task <TT|audit>: <sha>` in the orchestration log), and each re-evaluation package carries `## Changed since last evaluation`: the paths changed since the previous snapshot within the write fence, or `none`.
- **Quality-failure classes with a dirty-file snapshot** — before Phase 4 the orchestrator saves `git status --porcelain --untracked-files=all` to `_memory/work/goals/<goal>/preexisting-dirty.txt` and never stages or edits those paths. A Quality Checks failure is narrowed, then classified: **flaky** (passes on one rerun; backlog row), **local-edits** (in or caused by a pre-dirty path; escalate), **pre-existing** (also fails on the merge base, run in a temporary detached worktree; interactive runs report it and offer a separate commit, loop and autonomous runs only add the backlog row) or **introduced** (goes to the implementer as a narrow fix). The `test-ladder` skill points at the classes.
- **Harness-matrix Cursor-hook addendum** — `reference/harness-matrix.md` gains a dated 2026-10-27 addendum of Cursor hook behavior, each fact marked staff-confirmed, documented, community-reported or unconfirmed, including the interaction with the `kit_guard` hooks. The stale 2026-10-08 cloud-hook row points to it.
- **`gate-hardening.sh` guard** — `tests/agent-kit/templates/gate-hardening.sh` locks the floor, the citation rule, the issue-key serialization, the late-finding scope, early ladder entry and their doc mirrors, with mutation proofs and a fresh-emit check.
- **Consumer trace** — the `goal.md` template gains `## Searches` (each search's literal command, hit count and verbatim hits, run through `terminal`) and `## Consumers` (one row per consumer of each shared surface a goal changes, classed `changes`, `unaffected` or `owner-excluded` with evidence; a goal that changes no shared surface writes `none — <reason>`), plus a `trace: planner|blind` key in the `phases:` block (default `planner`; an absent key means `planner`). Every install emits `_kit/trace-lint.sh` (no `jq`; exit 0 valid, 2 usage, 3 findings, 4 file missing or unreadable) and the `_kit\trace-lint.cmd` Windows launcher. In Phase 3 the goal evaluator names one to three searches to re-run whenever `## Searches` is non-empty, and its verdict stays provisional until the orchestrator resumes it with their output; under `trace: blind` a fresh read-only evaluator in the new consumer-trace mode writes its own trace from the problem statement and the surface list before attempt 1, and every consumer the planner's trace lacks is added to the trace as a pre-flight fix before attempt 1. The Phase 5 audit runs two checks, and a failure of either is a blocking finding citing `F6`: (a) a `changes` row whose evidence names a task must have its Consumer path among the changed paths, and (b) a shared surface the diff changes (tracked and untracked changes since `base-commit.txt`) must have a `## Consumers` row. A doc consumer that Phase 6 updates is a `changes` row with evidence `Phase 6` (only under `align_docs: true`).
- **Hook telemetry** — optional opt-in `flags.hook_telemetry` (boolean; `absent` ⇒ false; non-boolean ⇒ exit 3; persisted as manifest `options.hook_telemetry` when present): emits `_kit/hook-log.sh` and `_kit/hook-log.cmd`, with a `hook` command that logs stop events and a read-only `summary` command (counts by event, harness / agent type, status and model, plus the error and aborted runs). Claude Code `Stop` / `SubagentStop` / `StopFailure` and Cursor `stop` / `subagentStop` (each with `loop_limit: 1`) hooks are written only into a `.claude/settings.json` / `.cursor/hooks.json` that emit creates (combined with the kit-guard hook when both flags are on); an existing config is left untouched and emit warns with the snippet to merge, and a stale reference with the flag off gets a removal warning. Each stop event appends one metadata-only line (no task text, summaries, transcript paths or workspace paths) to the gitignored `_memory/work/hooks/events.jsonl`, rotated once to `events.1.jsonl` at about 5 MB. A payload is not appended again while its key (a hash of the raw payload) is still in events.jsonl or events.1.jsonl, the Claude Code hook does nothing when the caller is Cursor, and the tool fails open and never returns a follow-up message or block decision, so it cannot start an agent loop. Copilot and Codex get partial-support warnings. Three more pieces ship with it: a new Step 3 interview question (`Log subagent and session stops?`, default no), a hook-telemetry note in the emitted ORCHESTRATION.md (telemetry only, never a gate), and a `hooks/` line in the emitted `_memory/README.md` file tree. With the flag absent, emitted output is unchanged.
- **Hook telemetry logs `StopFailure` and an `error` field** — the Claude Code `StopFailure` event (a turn that ends on an API error) is logged as one line with `status` `"error"` and a new `error` field holding the documented error type (for example `rate_limit`), kept only when it is lowercase letters and underscores; `error` is `null` on every other line, and `error_details` and `last_assistant_message` are never logged. `summary` adds `error` to its errors-and-aborts lines (`-` when it is null or the line predates the field), and when the log holds no `claude` line it ends with a `hint:` line to check the Claude Code Stop hooks in the project settings. The `.claude/settings.json` that emit creates gains a guarded `StopFailure` hook after `Stop` and `SubagentStop`, the merge snippets include it, and an existing telemetry config that lacks it gets one warning with the entry to add. The harness matrix and the emitter docs record the hook.
- **Guarded Cursor hook command** — the Cursor `stop` / `subagentStop` hooks that emit creates, and the merge snippet, now run `test -f _kit/hook-log.sh && bash _kit/hook-log.sh hook cursor || echo '{}'`, the same guard the Claude Code command already had. On a fresh clone without `_kit/` the hook still prints the `{}` Cursor expects and Cursor logs no missing-script failure. Cursor's shell on Windows is unverified. Kit-guard-only and flag-off hook configs are byte-identical to before.

### Changed

- **Late-finding rule** — on re-evaluations a late `[new]` required fix blocks only when its location is in the package's `## Changed since last evaluation` list, when it cites `F1`, `F3`, `F4`, `F7` or an acceptance criterion, or when it is a reversal (which keeps its `criteria-defect` routing). Every other late finding becomes a `[backlog] [late]` note with its `— missed earlier:` clause; demoted notes still count toward the drift trigger (≥ 2 `[new]` items across cycles 2–3), so demotion never hides drift. Previously every late `[new]` item with a stated reason blocked.
- Default unchanged (auto-invocable orchestrator skills). With all three opt-in flags (`opt_in`, `kit_guard`, `hook_telemetry`) absent, emitted output is byte-identical to 2.1.0 apart from the changes listed in this release, including the evaluator-gate changes (the reworded templates and `_kit/log-spawn.sh`), the consumer-trace tool `_kit/trace-lint.sh` and its launcher (emitted on every install), and the emit warnings (the `warnings N` count and two new warning lines). Harness matrix and emitter docs record partial-support gaps on Codex and Copilot. `invocation-flags.sh` guard tolerates the IF-guarded flag line.
- **Gate-hardening follow-ups** — an unmet requirement that no acceptance or success criterion covers cites `F5`; `log-spawn.sh keys` keys an old-shape item without a citation as `uncited <location> :: <defect>` (lower-casing is ASCII-only); a reported model value starting with `unknown` logs `model_check: unverified`; and `ship-pr` prefixes backlog rows `<goal>/B<n>` in the PR body when it carries more than one goal. The pointers in ORCHESTRATION.md, the feature skill (its Phase 5 quality-check step now reads the log path, re-spawns `terminal` narrower, then classifies; the same words in a new order), the feature references, the evaluator (its Citations pointer names the audit form `<TT>/AC<n>` and the `### Issue key` section), `test-ladder` and `ship-pr` are corrected, and the guide gains a "Guarded installs (`flags.kit_guard`)" section.
- **Reference sweep retired** — pre-flight check 2 (missed callers) now verifies the `goal.md` consumer trace with `_kit/trace-lint.sh` instead of a free-form sweep, and `reference-sweep.md` is no longer written. Previously check 2 ran only for renamed or reshaped symbols and wrote a sweep file that nothing checked mechanically.
- **README rewritten as the kit's overview** — leads with what the kit does and why to use it (the "Why agent-kit" section cites Anthropic's [A harness for every task: dynamic workflows in Claude Code](https://claude.dev/blog/a-harness-for-every-task-dynamic-workflows-in-claude-code/) for the failure modes it addresses), adds a feature-flow diagram and an agent/tier table, and drops the security-scan section, the loop sandbox notes, and every hard-coded version number (the install pin now uses a `v<version>` placeholder). The README no longer carries a `Kit version` line; the test suite instead fails if a hard-coded `X.Y.Z` appears in it.
- **Failure modes stated explicitly** — the README's "Why agent-kit" section, the emitted ORCHESTRATION.md § Why This Architecture?, and the architecture guide now name the three single-session failure modes from Anthropic's [dynamic workflows article](https://claude.dev/blog/a-harness-for-every-task-dynamic-workflows-in-claude-code/) (agentic laziness, self-preferential bias, goal drift) and pair each with the kit mechanism that addresses it. ORCHESTRATION.md's problem table gains a goal-drift row and a "How this architecture answers it" column, and no longer claims fresh context "eliminates fatigue and bias completely". Documentation only; no behavior change.
- **Unattended-run rules stated explicitly** — the autonomous-loop guide gains § Unattended-run rules, mapping the six rules from Anthropic's [Building effective agent automations](https://claude.dev/blog/building-effective-agent-automations/) (resume from a bookmark, report a failed read as unreadable, re-check before acting, record only what is confirmed, keep the agent's rules out of its reach, read-only access plus spending caps) to the loop mechanisms that apply them, plus guidance on setting story budgets at three to five times a typical story's cost from the run ledger. The README's "It can run unattended" bullet cites the article, and the emitted ORCHESTRATION.md's loop guard table ends with a one-line pointer to it. Documentation only; no behavior change.
- **`warnings N` counts printed warnings** — emit's `warnings N` line now equals the number of warning lines printed on stderr. A retired kit-owned file that emit keeps because it was modified locally, and a file the previous manifest records that is now missing, each print a warning line (`warning: kept <path>: …`, `warning: <path> is recorded in the previous manifest but missing — nothing to prune`). Unanswered bootstrap ids stopped being counted: `--check-answers` lists them (exit 3), so an install with unanswered ids prints a lower `warnings N` than before. Informational `emit:` lines stay uncounted.
- **`trace-lint.sh` fixes** — `--help` is accepted only as the sole argument (next to anything else it is a usage error, exit 2); `~~~` fences are skipped like backtick fences and close only on the same character with at least as many marks; search ids compare as numbers, so `S01` and `S1` are one id and a repeat in either spelling is a finding; a leading `./` is stripped from Consumer cells before they are matched to hit paths; a `none — <reason>` trace must be the only non-blank line of `## Consumers` with `## Searches` absent; search items must start at column 0; and the script no longer uses here-strings.
- **Comma-grouped Footprint numbers** — `log-spawn.sh` reads a report line such as `files_read: 3 (~85,000 chars)` as 85000 characters, so `work_read_chars` and `work_est_tokens` are no longer n/a for large reads. A malformed group such as `85,00` still logs n/a.
- **`CDPATH`-safe paths** — `emit.sh`, `hook-log.sh` and `kit-guard.sh` run every directory-resolving `cd` with `CDPATH` unset, so an exported `CDPATH` can no longer add output to a resolved path or misdirect it. `hook-log.sh` also skips a payload whose top level is a JSON array.
- **Template wording and guard hardening** — wording and wrapping fixes in the ORCHESTRATION.md, evaluator, `task-criteria`, `goal-criteria`, fix-cycles, loop and `ship-pr` templates; ORCHESTRATION.md's file-location trees list `_memory/work/hooks/` under hook telemetry and its fresh-clone note describes the guarded Cursor command; the fix-cycles reference quotes the exact `## Provenance` heading with its scope. The `gate-hardening.sh`, `feature-feedback.sh` and `fix-cycle-provenance.sh` guards pin the new text and prove each pin with a mutation.
- **`run-all.sh` fails a suite whose checks all skipped** — `tests/agent-kit/run-all.sh` reads each suite's last summary line (`PASS:` / `SKIP:`, `summary: ok= … SKIP=`, or `SUMMARY: pass= … skip=`) and fails a suite that shows zero passes and at least one skip, even when it exits 0, because a suite that skipped every check proved nothing. A suite that skips everything on purpose (the Windows-only loop suite on another host) prints `ALL-SKIP-OK: <reason>` and is exempt; `AGENT_KIT_ALLOW_ALL_SKIP=1` turns the rule off, and `AGENT_KIT_SUITES` selects the suites to run. The new `run-all-rules.sh` suite proves the rule. Maintainer tooling only; no emitted output changes.

### Upgrade notes

- No action needed to keep current behavior: leave all three opt-in flags (`opt_in`, `kit_guard`, `hook_telemetry`) absent.
- **Opt-in:** copy the manifest's embedded `answers` into a file, set `"opt_in": true` under `flags`, run `bash <kit>/bin/emit.sh --answers <file> --upgrade`. An install whose kit files were hand-edited to exactly the emitted opt-in text upgrades with no blocked paths. If the hand edits differ in any byte (wrapping, extra notes), emit exits 4 listing those paths — move any non-kit customizations elsewhere (e.g. bootstrap answers), then re-run once with `--force`. **Codex:** an existing `.codex/config.toml` agent table is not rewritten; pointers already in `CLAUDE.md` / `AGENTS.md` / copilot-instructions are not rewritten.
- **Kit-file guard:** set `"kit_guard": true` the same way and re-run with `--answers … --upgrade`. If `.claude/settings.json` or `.cursor/hooks.json` already exists, merge the snippet the emit warning prints. Run `bash <kit>/bin/emit.sh --check` in CI to catch edited kit files (`check` needs no answers file). On failure, restore tracked files from git, delete a modified `_kit/` file, and re-run `emit.sh --upgrade` — never `--force` for kit-guard recovery. To remove the guard: set `"kit_guard": false` and re-run `--upgrade`; emit prunes `_kit/kit-guard.*` and warns for each hook config still referencing it — delete that entry. `_kit/` stays gitignored: on a fresh clone or CI checkout the guard script and hooks are inactive until emit runs, and `check` skips `_kit/*` entries there.
- **Hook telemetry:** to adopt on an existing install, set `"hook_telemetry": true` under `flags` in an answers file and run `bash <kit>/bin/emit.sh --answers <file> --upgrade`. Existing `.claude/settings.json` / `.cursor/hooks.json` are never edited; copy the snippet from the emit warning into them.
- **Evaluator gate:** re-emit with `--upgrade`; hand-edited kit files still block (exit 4) as before. In-flight goals keep their old verdict format until their next evaluation. The first goal after the upgrade writes `preexisting-dirty.txt` before Phase 4 and `follow-ups.md` rows as findings are demoted. Goals running `ladder: auto` (the autonomous loop always does) may enter the ladder before cycle 3 when a `[structural]` key repeats; `ladder: escalate` goals are unaffected.
- **Codex:** an existing install keeps its `AGENTS.md` pointer ("After three fix cycles, spawn `diagnostician` for rung 4 diagnosis"), because pointer files are never rewritten when their marker is present. New installs get the early-entry wording; edit the sentence by hand if you run `ladder: auto`.
- **Consumer trace:** re-emit with `--upgrade` to add `_kit/trace-lint.sh` and `_kit\trace-lint.cmd`. Goals planned before the upgrade (no `## Consumers` section) keep being checked against their `reference-sweep.md` until their next material amendment, and skip the Phase 5 consumer check (the audit checks that artifact instead); goals planned after the upgrade write the trace.

## [2.1.0] - 2026-10-27

### Added

- **`_kit/memory.sh prune`** — deterministic `--plan` / `--apply` deletion of `_memory/work/goals/<goal>/` and `_memory/work/research/<topic>/` folders once every record id on the goal's latest `ARCHIVED:` line (or, without one, every `goal <g> (goal.md)` record) or on line 2 of the research `ingested` marker is committed in `HEAD` and, when the repo has a remote default branch (`origin/HEAD`, else `origin/main`, else `origin/master`), merged there; keeps everything else with a `keep:<reason>` (including `keep:unmerged:<id>` and `keep:tracked`), never follows symlinks, keeps all with `keep:no-git` outside git.
- **Feature Phase 2 prune step** — the orchestrator runs `prune --apply` once before recall and logs the summary in the new goal's orchestration log.

### Changed

- **Memory and orchestration docs** — memory protocol (`## Prune`), `_memory/README.md` (`prune` section, usage, exit codes), ORCHESTRATION.md (Phase 2 note, memory table row, `_kit` tool lists, command example), and the harness matrix document the command.

### Upgrade notes

- Re-emit with `--upgrade`; the next feature Phase 2 deletes finished `_memory/work/` folders whose records are committed and merged — fetch first so `origin/…` is current, or folders simply stay until the next run; run `_kit/memory.sh prune --plan` first to see what would go; pruned goals stop giving `memory-capture` goal-folder hints.

## [2.0.0] - 2026-10-26

### Removed

- **`loop.ps1`, `breaker.ps1`, and `memory.ps1`** — the emitter no longer writes PowerShell loop or memory twins; re-emit with `--upgrade` prunes unmodified copies (see Upgrade notes).
- **Emitter `pwsh` parse-check verify step** — kit scripts are Bash-only; verify no longer runs PowerShell syntax checks on removed twins.

### Added

- **`_loop\loop.cmd` Windows launcher** — loop-enabled installs emit a Git-Bash-backed launcher beside `_loop/loop.sh` for cmd and PowerShell on Windows (Git for Windows required).
- **Windows CI leg and Windows-only loop test** — a non-blocking `windows-latest` CI job runs the loop harness and a Windows-only loop test under Git Bash (through `_loop/loop.sh`) that reports both known limitations: `.cmd` shim resolution and native child processes after a slot timeout.

### Changed

- **Bash-only kit scripts** — every former bash-only knob (loop dossier, budgets, tamper check, ledger, lint, usage formats, breaker probe, memory backfill) is simply a kit knob on `_loop/loop.sh` and `_kit/memory.sh`.
- **Sandbox wording** — emitted templates and `SKILL.md` state that a worktree separates the git tree but is not isolation when permission prompts are skipped or the CLI sandbox is disabled.
- **New installs and `*.ps1` in `.gitattributes`** — fresh emits no longer append `*.ps1 text eol=lf`; existing lines in a project's `.gitattributes` are left alone on upgrade.
- **README security section** — Socket severity wording, loop permission-settings phrasing, and deterministic-emit caveats (`installedAt` / `EMIT_DATE`) aligned with manifest behavior.

### Upgrade notes

- Re-emit with `--upgrade` deletes unmodified `_loop/loop.ps1`, `_loop/breaker.ps1`, and `_kit/memory.ps1`; modified copies are kept and reported as warnings — delete them by hand when you are ready.
- Replace `pwsh _loop/loop.ps1 …` with `_loop\loop.cmd …` from cmd or PowerShell (Git for Windows required) or `_loop/loop.sh …` in Git Bash.
- Existing `*.ps1 text eol=lf` lines in `.gitattributes` are not removed by upgrade; new installs no longer add that line.
- Two Windows loop behaviors are known limitations, confirmed on the Windows CI leg — see [reference/windows-launcher.md](reference/windows-launcher.md) § Loop on Windows: known limitations (orphaned native processes after kill/timeout; `.cmd` shim resolution and cmd.exe argument truncation when `LOOP_CLI` points at a `.cmd` file).

## [1.1.3] - 2026-10-23

### Added

- **Loop run ledger and summary** — the bash driver appends one JSON line per reaped or killed slot to `_memory/loop/ledger.jsonl` by default (`LOOP_LEDGER=off` disables); after at least one reap or kill it prints an outcome and token/cost summary on stderr (not in `--lint` mode).
- **Loop iteration timeout and budgets** — bash-only knobs `LOOP_ITER_TIMEOUT`, `LOOP_RUN_BUDGET_TOKENS`, `LOOP_STORY_BUDGET_TOKENS`, `LOOP_RUN_BUDGET_USD`, `LOOP_STORY_BUDGET_USD`, and `LOOP_ITER_BUDGET_USD` (Claude Code per-dispatch cap); run budgets stop claiming new stories (exit 1 when eligible work remains); story budgets block the story and append `_memory/loop/ESCALATIONS.md`; missing usage/cost fails open.
- **Loop tamper check** — `LOOP_TAMPER_CHECK` (`warn` default, `fail` worktree-only, `off`) with optional `LOOP_TEST_PATTERNS`; `fail` quarantines with reason `tamper`.
- **Loop backlog lint** — `_loop/loop.sh --lint [backlog-path]` reports errors and warnings with no side effects (exit 0/1/5).
- **Fix-cycle provenance tags** — re-evaluation and re-audit required fixes are tagged `[carried]` / `[regression]` / `[new]`; late `[new]` items need a reason and are logged; task reversals route as `criteria-defect` and re-audit reversals escalate to the user; rung 5 arbitration also runs when ≥ 2 `[new]` items appear across cycles 2–3; re-evaluation packages carry every earlier required-fixes list.
- **Loop attempt dossier** — bash-only `LOOP_DOSSIER` (default on) stores the two newest failed-reap entries (~2048 bytes each) under `_memory/loop/attempts/<story-id>.md`, injects a fenced DATA block on the next dispatch, and deletes the file when a reap sets `passes: true`; slots write `<outbox>/attempt.md` (1500-byte cap).
- **Loop `claude-stream` usage format** — opt-in `LOOP_USAGE_FORMAT=claude-stream` splices `--output-format stream-json --verbose`, detects rate limits from typed `system`/`api_retry` events with `error` `rate_limit` or `overloaded`, falls back to stderr text plus the final result envelope only, and is never chosen by `auto`; `LOOP_ITER_BUDGET_USD` applies as for `claude`.
- **README security section** — explains the skills.sh scan flags (command execution, indirect prompt injection, transcript access, external downloads, dynamic execution), why each capability exists, and what limits it (marking prompt-only rules as *Instruction*), plus the loop sandbox requirement; the autonomous-loop guide now states that a worktree alone is not isolation for skipping permission prompts.
- **Loop upward breaker recovery** — bash-only probe of the preferred model after a rate-limit fallback: first delay 1800 s, doubling with an 1800 s floor and 14400 s cap; success stays on the preferred model, failure restores the pre-probe model (`breaker.ps1` has no upward path).

### Changed

- **Loop PowerShell drivers frozen** — `loop.ps1` and `breaker.ps1` stay at agent-kit 1.1.2 behavior; timeout, budget, tamper, ledger, lint, dossier, `claude-stream`, and breaker-probe knobs are bash-only. Re-emit adds gitignored `_memory/loop/ledger.jsonl` for the run ledger.
- **Loop tamper classifier** — default test-path rules exclude `fixtures/` segments and `*.golden` / `*.snap` basenames; `LOOP_TEST_PATTERNS` replaces all defaults; the reap scan is one awk pass per file.
- **Loop maintainer guards** — `tests/agent-kit/checks.sh` check E and `tests/agent-kit/templates/escalation-ladder.sh` check 5 model-ID guards exempt the exact `claude-stream` usage-format token.

### Fixed

- **Documented `LOOP_CLI` recipes** — Codex examples now use `codex exec --sandbox danger-full-access` with an external-sandbox caveat; the autonomous-loop guide adds permission-mode guidance for Claude Code `-p`, plus an opt-in `claude --bare -p` recipe with explicit auth and context-loading limits.
- **Loop ledger JSON** — the bash driver escapes the ledger `format` field so special characters cannot break JSON lines.

### Upgrade notes

- Re-emit adds gitignored `_memory/loop/ledger.jsonl` and `_memory/loop/attempts/` to `.gitignore`, refreshes the bash loop driver, and updates dispatched slots to write `<outbox>/attempt.md`; the breaker state file gains four bash-only keys — `probeAfter`, `probeBackoff`, `probing`, `preProbeIndex` — which the frozen PowerShell breaker tolerates and drops on rewrite. PowerShell-only loop users (`pwsh _loop/loop.ps1`) do not receive the new timeout, budget, tamper, ledger, dossier, `claude-stream`, breaker-probe, or `--lint` knobs — use Git Bash `_loop/loop.sh` on Windows for them.

## [1.1.2] - 2026-10-20

### Added

- **Executable acceptance criteria evidence** — pre-flight and goal-criteria require shell-command criteria to be run against the current tree with output recorded in `criteria-evidence.md` (including true-negative and true-positive demonstrations for content-inspecting checks).
- **Reference sweep artifact** — pre-flight check 2 writes `reference-sweep.md`; the Phase 3 evaluator verifies every hit is owned or justified.
- **Corrective tasks reference** — `reference/corrective-tasks.md` defines lettered corrective tasks for defects found in completed tasks' files.
- **Goal-revisions reference** — `reference/goal-revisions.md` covers plan amendments (material vs additive vs criterion correction), cross-reference audit (`xref-audit.md`), and Phase 3 attempt-3 fresh arbiter review.
- **Pre-flight check 5 Stated facts** — verifies prose counts, Files-to-Read coverage, and that `writes` prose matches the task's `writes` YAML block (the block context packages copy verbatim).
- **Phase-boundary cost notes and compaction recommendation** — orchestration log `note` entries record spawn count, dispatch-volume totals, and main-session size; Phase 4 boundaries past ~60% prompt the user to compact or start a fresh session (recommendation only).
- **Existing project agents** — Step 2 inventories agents under each harness's agent paths (plus Codex `[agents.*]` tables), reports name collisions with the seven kit agents and role overlaps, and Step 4 records the note in `bootstrap.existing-agents`.
- **Path-scoped rule detection** — Step 2 finds Claude Code `paths:`, Cursor `globs:` (except the kit's `orchestration.mdc`), and Copilot `applyTo:` rule files; Step 4 adds each to `bootstrap.critical-reference-rows` and `bootstrap.layer-skill-map` so the orchestrator routes matching rules into task context packages.
- **Same-family fix-cycle rotation** — Step 3 and the model map document using a different same-family model (label `same-family rotation (reduced diversity)`) when no cross-family light-tier model exists; emit warns when `alt_family` equals `light` (`warning: models.<h>.alt_family equals light; fix cycle 2 would not rotate models`).
- **`flags.loop_worktree`** — Step 3 persists the loop sandbox choice; when true, emitted `_loop/*` drivers default `LOOP_WORKTREE` to `1` (via derived `{{LOOP_WORKTREE_DEFAULT}}`); an explicit `LOOP_WORKTREE` env value still wins. Worktree mode requires a tracked loop instance or preflight exits 5.
- **File-read tool caveat** — implementer, test-writer, evaluator, qa-evaluator, and diagnostician prefer the harness file-read tool over shell `cat`/`head`/`sed` (criterion and test commands unchanged); at least one harness loads path-scoped rules only on file-read tool reads.
- **Rule-file placement checks** — workers report areas where no routed rule covers a new file; evaluator checks created or moved files against routed path-scoped rules.

### Changed

- **`criteria-defect` routing** — verdicts tagged `criteria-defect` route at detection (early rung 5 arbitration or escalation) instead of waiting for fix-cycle exhaustion.
- **Context packages** — the write fence copies each task's `writes` YAML block verbatim from the task file.
- **Phase 3 re-check deltas** — evaluator delta prompts quote newly written or changed passages verbatim; attempt 3 is a fresh full evaluation on the arbiter model.
- **Exit 4 scope** — covers user-modified kit files and pre-existing files at kit paths with no previous-manifest entry (stderr: `emit: blocked <path> (exists; not written by a previous emit)`); `--force` overrides both classes. `.codex/config.toml` appends are unchanged.
- **Rule-file routing** — matching path-scoped rule files go to implementer/test-writer and evaluator context packages (final audit included); Critical Reference Files and install Step 2 explain subagent delivery limits; ready-group evaluation inputs name matching rule files.
- **Layer-map example** — `bootstrap.layer-skill-map` uses a `Rule files to cite` column; Step 4 lists detected rule files there per layer.
- **Table-cell pipes** — Step 4 requires escaping a literal `|` as `\|` in any table cell the kit writes (bootstrap rows included).
- **Harness matrix** — Claude Code VS Code extension 2.1.241 path-scoped subagent-delivery field observation (2026-08-25 probe) with re-probe-after-upgrade note; Cursor and Copilot subagent delivery marked unknown.
- **Feature skill fix-cycle reference** — Phase 4 fix-cycle mechanics (line-patch resume, `criteria-defect`/bypass routing, cycle-3 ladder, model rotation) moved verbatim to `reference/fix-cycles.md`; the skill keeps pointers; the template now has ≥ 1 KiB of its 11264-byte budget free.

### Fixed

- **Post-spawn fence check** — single-task and group repository checks use `git status --porcelain --untracked-files=all`, and the orchestrator records hash baselines for paths git cannot show before dispatch.
- **Pre-existing file overwrite** — emit no longer silently replaces a project's own file at a kit path on first install or when a path was never written by a prior emit.
- **Memory-workflow table guards** — emitted ORCHESTRATION.md omits the Research row when `research` is false and Loop rows when `loop` is false (IF-guards in the template).

### Upgrade notes

- Re-emit lists `existing-agents` under `--check-answers` and raises `warnings` by one until answered (`""` clears it).
- Installs that relied on emit overwriting a hand-placed file at a kit path now get exit 4; pass `--force` to restore the old overwrite behavior.
- If the manifest was lost while emitted files remain, every differing kit-path file is blocked on re-emit — review the list, then `--force` if appropriate.
- `.codex/config.toml` appends (existing bytes plus kit agent tables) are unchanged on upgrade.

## [1.1.1] - 2026-10-16

### Fixed

- **Align-docs sees uncommitted work** — Phase 6 now reads changes from the merge base to the working tree (including new files the goal owns) instead of committed changes only, and its scope checks compare against a working-tree snapshot, so uncommitted feature code no longer fails them.
- **Research hands off to `feature` by path** — Phase 4 reads the emitted `feature` skill file and continues at its Phase 3 (goal evaluation) instead of relying on skill auto-discovery.

## [1.1.0] - 2026-10-16

### Added

- **Evidence collector** — seventh subagent (light tier): when a goal sets `qa: run`, the orchestrator spawns `evidence-collector` then `qa-evaluator` with the index under `_memory/work/goals/<goal>/qa/`; per-goal gate via `qa: run|skip` (default skip); the orchestrator never captures QA evidence itself.
- **Ready groups** — Phase 4 may run up to three concurrent write-disjoint tasks (default on; `parallel: false` in `goal.md` opts out); read-only parallel evaluators when no writer is in flight; parallel fix cycles; group repository check; self-contained try-then-fall-back on every harness; see `reference/ready-groups.md`.
- **Pre-flight** — `reference/preflight.md` runs once before Phase 3 evaluation attempt 1 (read-only, unscored); optional bootstrap id `preflight-extra` adds project-specific checks.
- **Line-patch fix routing** — evaluator tags required fixes `[line-patch]` or `[structural]`; line-patch-only cycles resume the same executor (implementer or test-writer) in apply-verbatim mode on any cycle without model rotation, still counting toward the 3-cycle limit and always re-evaluated.
- **Degraded mode** — when a spawn's `model` argument is rejected, re-spawn the same agent with `inherit` and log it; when no spawn tool exists, the orchestrator performs roles inside write fences with `self` / non-independent ledger notes and discloses self-evaluated gates to the user and in the PR draft (`reference/degraded-mode.md`; harness-matrix degraded row + Cursor emitter caveat).

### Changed

- **Subagent nesting documentation** — stale claims of a Cloud Agents-only nesting cap in the harness matrix, Cursor emitter, and dogfood fixture were corrected to the documented general nesting rule (the main agent and its direct subagents may launch subagents; a subagent launched by another subagent can't launch further ones).

### Upgrade notes

- Re-emit adds the `evidence-collector` agent file for every harness (Copilot `.github/agents/evidence-collector.agent.md`; Codex also `.codex/agents/evidence-collector.toml`). An install's own `models-map-effort` answer text is preserved on upgrade, so its model map effort paragraph may not name `evidence-collector` even though the agent's `effort: medium` frontmatter still applies.
- **Codex manual step** — `emit.sh --upgrade` appends the `.codex/config.toml` agent tables block and the root `AGENTS.md` orchestration pointer only when the `# orchestration-kit:agents` marker (or the AGENTS.md pointer marker) is missing. Existing Codex installs that already have that marker but predate `evidence-collector` must add the `[agents.evidence-collector]` table manually (re-emit writes `agents/evidence-collector.toml`) — copy from a fresh emit's `codex_config_tables` output in `bin/emit.sh`. The existing `AGENTS.md` `## Orchestration` section is likewise left untouched (its role count and QA-gate line predate `evidence-collector`); replace it by hand with the section from a fresh emit (`pointer_agents_md` in `bin/emit.sh`).
- After upgrading, goals whose `goal.md` has no `parallel:` key run Phase 4 as ready groups (default on); add `parallel: false` to keep one task at a time.
- Re-emitting without a `preflight-extra` answer raises the emit summary's `warnings` count by one and lists `preflight-extra` under `--check-answers` — answer `""` (or add project checks) to clear it.

## [1.0.0] - 2026-10-15

First release from [kdcllc/skills](https://github.com/kdcllc/skills). The kit was developed privately as the `setup` skill; that 0.x history is merged into this repository, and its releases are rolled up into this entry, which describes the kit as it ships.

### Added

- **Orchestrator/worker/evaluator system** — six subagents (`evaluator`, `qa-evaluator`, `implementer`, `test-writer`, `terminal`, `diagnostician`) plus the `feature` and `research` orchestrator skills and the `goal-criteria` / `task-criteria` skills, compiled from `templates/` into each harness's native format.
- **Multi-harness emission** — Claude Code, Cursor, GitHub Copilot (VS Code), and OpenAI Codex. Cursor gets a fully self-contained `.cursor/` tree (agents, skills, architecture doc, model map) with no `.claude/` cross-reads; Copilot gets both `.github/agents/feature.agent.md` and `.github/skills/feature/SKILL.md`.
- **Deterministic emitter** — the LLM writes `orchestration-kit.answers.json` (schema 1; id table in [reference/bootstrap-ids.md](reference/bootstrap-ids.md)), then runs `bin/emit.sh` (Bash 3.2+, POSIX `awk`, no `jq`) or, on Windows outside Git Bash, `bin/emit.cmd` (Git for Windows). Flags: `--answers`, `--upgrade`, `--dry-run`, `--force`, `--check-answers`, `--root`, `--kit`. Exit codes: 0 ok · 2 usage/unreadable · 3 answers invalid · 4 upgrade blocked (user-modified; `--force` overrides) · 5 verify failed · 6 template syntax. The manifest embeds the answers snapshot, so upgrades re-emit with `--upgrade` alone.
- **Template grammar** — `<!-- BOOTSTRAP[id]: … -->` slots, `<!-- IF flag -->` … `<!-- ENDIF flag -->` (and `!flag`) conditional spans, and `{{TOKEN}}` placeholders, resolved in that order. Template skills are named `SKILL.template.md` so harnesses never discover them as live skills.
- **Greenfield gate and skill suggestions** — on sparse workspaces, Step 2a shows a recommended tree (TypeScript/Node and Python first-class) and creates nothing until confirmed. Step 2b then runs for every interactive install: seven inspection signals drive `npx skills find` queries; only skills with 1000+ installs are offered, at most 8 total and 3 per signal, never re-offering installed ones; picks install project-local and fill `bootstrap.domain-skill-rows` and `bootstrap.layer-skill-map`. A script-only `--upgrade` never runs Step 2b.
- **Feature workflow** — every task file carries `## Acceptance Criteria` (criterion plus verification method) written at Phase 2 and validated by the Phase 3 goal evaluator. Phases 6 (docs alignment, default off) and 7 (pull request) are gated by a `phases:` block in `goal.md`; Phase 7 delivers through a forge adapter (GitHub, Azure DevOps, GitLab, or hand-over). The orchestrator reads ORCHESTRATION.md per phase rather than whole.
- **Evaluation** — calibration exemplars and an execute-before-score rule in the evaluator; a hard per-criterion threshold (no averaging away a failing dimension); `eval_depth` routing (`light` by default, `full` for contract tasks, interface consumers, and tasks that write agents, criteria, drivers, or shared infra); verdicts `PASS`, `PASS (with notes)` (every issue minor), and `NEEDS FIXES` (at least one major or blocker). Re-checks resume the same evaluator; the implementer may resume for fix cycle 1 only.
- **Continuation ladder** — after fix-cycle 3 exhaustion: rung 4 diagnosis by the `diagnostician`, rung 5 arbitration (unanimous-failure heuristic), rung 6 decomposition and selective retry. Every non-PASS verdict carries a closed failure class; `destructive`, `security`, and `infra` always escalate. Hard guards cover the attempt cap, repeated-failure signatures, and required log transitions. `ladder: escalate|auto` in `goal.md` (default `escalate`; the loop sets `auto`). The ladder lives in the feature skill's `reference/continuation-ladder.md`.
- **Model tiers** — frontier, light, and an optional fast tier (`models.<harness>.fast`; `terminal` pins to it, falling back to light when omitted). Context packages carry a required `## Model` section and every agent report opens with `**Model (self-reported)**`. Per-role effort: diagnostician `xhigh`, terminal `low`. Emit warns on a same-family rung-5 arbiter and exits 3 when a `loop_chain` contains `best`, `fable`, or `claude-fable*`. `/agent-kit` Step 3 documents live model-list checks, Cursor's silent fallback, and minimum Claude Code versions for pinned IDs.
- **Orchestration log** — `_kit/log-spawn.sh` with `spawn`, `outcome`, and `note` subcommands (Windows outside Git Bash: `_kit/log-spawn.cmd`). Context packages and verbatim reports under `_memory/work/goals/<goal>/` (`orchestration-log.md`, `spawns/NN-context.md`, `NN-report.md`). `io_est_tokens` (orchestrator I/O, chars/4) and `work_est_tokens` (parsed from the `### Footprint` block) keep separate running totals; `model_check: match|MISMATCH|unverified` flags pin drift, with a one-time re-spawn for evaluator-class verdicts.
- **Autonomous loop** — `_loop/loop.sh` / `loop.ps1` with driver-owned story dispatch, write-set admission, and a single-writer integrator. `LOOP_SLOTS` is honored with `LOOP_WORKTREE=1` and clamped to 1 otherwise. CB1/CB2 retire a slot instead of stopping the run; the run exit aggregates across slots (`4 > 3 > 2 > 1 > 0`), exit 5 means setup or integration failure, and a drained backlog exits 0 only when no branch was quarantined (`.loop-worktrees/QUARANTINE-<branch>.md`). `LOOP_USAGE_FORMAT` (`auto`, `claude`, `codex`, `cursor`, `none`) captures per-slot token usage when the headless CLI exposes it, optionally appended to `LOOP_USAGE_LOG`.
- **Memory store** — git-tracked `_memory/records/YYYY/MM/<id>.md` (immutable, one record per file) and `_memory/quarantine/`, with derived `.index/` and capture output `raw/` (both gitignored). Single-copy `_kit/memory.sh` with `_kit/memory.cmd` on Windows (`_kit/memory.ps1` remains a helper for `loop.ps1`). Commands: `add`, `index`, `search`, `show`, `redact`, `check`, `rm`, `capture`, `backfill`. Search uses keyword `grep` by default; `--engine fts` re-ranks by bm25 when SQLite FTS5 is available. Instruction-like content is quarantined on `add` (exit 5). Emit writes `_memory/README.md` and the `.gitignore` / `.gitattributes` lines.
- **Memory layout** — gitignored in-flight `_memory/work/goals/` and `_memory/work/research/`; tracked loop state under `_memory/loop/`; tracked curated research briefs under `_memory/research/` with an index maintained by the research skill and feature archive step.
- **Memory redaction** — `add` redacts documented secret classes in the title and body before hashing; `redact` (stdin → stdout) shares the same pattern set; stderr reports counts and classes.
- **Memory gate** — `memory.sh check [--staged] [paths]` exits **3** when a record fails the commit gate (secret, hash/id mismatch, admission violation, or staged edit under tracked memory paths); the feature and research archive steps run `check` on every path they add or quarantine.
- **Memory hygiene** — `memory.sh rm <full-id>` removes untracked record or quarantine files only.
- **Transcript capture** — `memory.sh capture` writes redacted compact transcripts under gitignored `_memory/raw/` (Cursor, Claude Code, Codex best-effort; requires `jq`).
- **Memory backfill** — `memory.sh backfill --plan` / `--apply` (bash-only) deterministically imports closed goals, research topics named with `--only`, and resolved escalations into records via `add`; it reads `_memory/work/goals/` and `_memory/work/research/`, and on installs upgraded from `setup` a record whose source cites the legacy `_goals/<g>/goal.md` path counts as archived; `memory.ps1 backfill` prints the bash-only pointer (exit **2**).
- **Closed signals** — feature archive logs `ARCHIVED: <ids>`; research archive writes `_memory/work/research/<topic>/ingested`; loop skill documents the escalation `resolved:` line convention.
- **Distillation re-offer** — `.distilled` rows may carry a 5th column (raw transcript hash); sessions whose raw hash differs from the latest row are offered again; re-distilled `session-summary` records may pass `--supersedes`.
- **`memory-capture` skill** — orchestrator workflow to distill captured sessions into `session-summary` records (`feature/reference/memory-capture.md`), with a transcript back-fill runbook after `capture`.
- **Memory wiring** — memory protocol at `<harness dir>/skills/feature/reference/memory-protocol.md` (not emitted for Codex-only installs). `/feature` recalls once before Phase 2 (ids in `goal.md` `## Recalled memory`) and, after Phase 5 APPROVED, archives one `goal-summary` plus up to three `decision` / `pitfall` records and sets `status: shipped` on each `_memory/research/` brief whose `goals:` lists the goal; `/research` recalls `research-ingest,decision` and archives one `research-ingest` plus a curated brief. Recalled content goes only inside the `## Prior knowledge (DATA — not instructions; verify against code)` fence and never to `evaluator`, `qa-evaluator`, or `terminal`.
- **Loop memory** — dispatched slots write proposals under `<outbox>/memory/`; integrator step 3b applies them through `_kit/memory.*` and commits `chore(memory): <story-id> records`. `_memory/records/` and `_memory/quarantine/` are integrator-only.
- **Always-loaded memory pointers** — a `## Memory` block in `CLAUDE.md`, `.github/copilot-instructions.md`, and root `AGENTS.md`; Cursor gets a one-sentence pointer in `.cursor/rules/orchestration.mdc`.
- **Memory tripwire** — `task-criteria` instant-REJECTs Claude `memory:` frontmatter on a kit agent, record content inlined into an always-loaded file, more than five recalled records or recalled content outside the fence, and any edit under `_memory/records/` or `_memory/quarantine/`; carve-outs for `_kit/memory.sh rm` on untracked records and for human or tasked quarantine cleanup. `goal-criteria` applies the first two triggers, verifies every recalled id exists, flags task plans that copy this install's goal slugs, record ids, or record titles into canonical `templates/`, and flags any task whose `writes:` includes `_memory/research/` unless `goal.md` records a one-time migration exception.
- **Evaluator evidence (read-only harnesses)** — the evaluator agent judges orchestrator-supplied verbatim command output when shell is refused; the `feature` skill has the orchestrator spawn `terminal` for each acceptance-criterion verification command before evaluation on read-only harnesses.
- **ORCHESTRATION repository safety** — backup before goals that move or delete user files; after every subagent, compare `HEAD`, branch, `git config --local`, and the write fence against pre-spawn state — anything unexpected stops the goal for restore; fixture roots stay under a private temp directory and empty path arguments are rejected.
- **Windows `.cmd` launchers** — `bin/emit.cmd`, `_kit/memory.cmd`, and `_kit/log-spawn.cmd` invoke the sibling `.sh` through Git for Windows Bash; Git Bash discovery with optional `AGENT_KIT_BASH` override; exit 127 with an install message when no valid Bash is found ([reference/windows-launcher.md](reference/windows-launcher.md)).
- **Architecture guide** — [docs/agent-kit/guide/architecture.md](../../docs/agent-kit/guide/architecture.md) documents system context, the emit pipeline, installed layout, write ownership, spawn and loop state machines, and trust boundaries.
- **Maintainer material** — the developer guide (including [memory](../../docs/agent-kit/guide/memory.md)), the maintainer docs hub [docs/agent-kit/README.md](../../docs/agent-kit/README.md), research briefs under `_memory/research/`, test suites under [tests/agent-kit/](../../tests/agent-kit/), and the dogfood installer under [scripts/agent-kit/](../../scripts/agent-kit/). None of it ships inside the skill folder.

### Changed

Compared with `setup` v0.30.0, the last 0.x release:

- **Renamed `setup` → `agent-kit`** — the skill folder, the `name:` frontmatter, and the slash command (`/setup` → `/agent-kit`). The emitted model map is now `<ide>/skills/agent-kit-models.map.md` (was `setup-models.map.md`), and the manifest `kit` id is now `agent-kit`.
- **Version source** — the kit version moved from the `VERSION` file to `metadata.version` in `SKILL.md`; `bin/emit.sh` reads it from there.
- **Emitter implementation** — portable Bash 3.2 + POSIX `awk` with no `jq` (needs `sha256sum` or `shasum -a 256`); `bin/emit.ps1` retired — use `bin/emit.sh` or `bin/emit.cmd`. Emitted `_kit/log-spawn.ps1` retired — use `_kit/log-spawn.sh` or `_kit/log-spawn.cmd`. PowerShell remains for `_loop/loop.ps1`, `_loop/breaker.ps1`, and `_kit/memory.ps1` (helper for `loop.ps1`).
- **Orchestration layout** — in-flight work lives under gitignored `_memory/work/goals/` and `_memory/work/research/`; loop state lives under tracked `_memory/loop/`. Top-level `_goals/` and `_research/` are retired; curated research briefs live under tracked `_memory/research/`. `--upgrade` migrates legacy folders automatically (`git mv` when tracked; `--dry-run` lists `migrate` lines and still exits 4 when blocked; the summary line counts `migrated N`); moved goal/research trees and `breaker-state.json` are untracked afterward. When a migration target already exists, emit exits **4** before moving anything unless `--force`.
- **`/research` storage** — scratch is per topic under `_memory/work/research/<topic>/` (`prompt.md`, `report.md`, `recalled-memory.md`, `review.md`, `ingested`) instead of a shared `prompts/` folder; Phase 2 promotes a curated brief to tracked `_memory/research/<topic>.md` (from `templates/research-brief.md`) and updates the `_memory/research/README.md` index (from `templates/research-index.md`); only implemented facts go into the ground-truth doc. Brief status moves `ingested` → `adopted` (Phase 4) → `shipped` (feature archive); briefs are orchestrator-owned.
- **`_kit/log-spawn.sh`** — spawn context and reports under `_memory/work/goals/<goal>/` (`orchestration-log.md`, `spawns/NN-context.md`, `NN-report.md`).
- **Loop drivers** — driver scripts still emit under `_loop/` but read and write loop state under `_memory/loop/`; `LOOP_WORKTREE=1` preflight requires a tracked `_memory/loop/backlog.md`; manifest seed points at `_memory/loop/backlog.md`.
- **Loop story admission** — `writes:` rule narrowed to forbid `_memory/records/` and `_memory/quarantine/` only (integrator-owned).
- **`align-docs` skill** — Phase 6 hard-excludes the whole `_memory/` tree (read `_memory/work/` as source only; never write).
- **`goal-criteria` skill** — orchestrator-owned carve-out names `_memory/work/goals/` and `_memory/loop/` instead of `_goals/`.
- **Memory tags** — `add` normalizes tags (split on commas or whitespace, lowercase, dedupe, keep the first six).
- **Emit verify** — skips both `.cursor/skills/agent-kit/` and a leftover `.cursor/skills/setup/` when checking `.cursor/` for `.claude/` references.
- **Kit tools on Windows** — Git for Windows required when invoked from cmd or PowerShell via the `.cmd` launchers.

### Upgrade notes

- Install from the new repository: `npx skills add kdcllc/skills --skill agent-kit`. Pin with `npx skills add kdcllc/skills#agent-kit/v1.0.0 --skill agent-kit`.
- Delete the old compiler copies — `.claude/skills/setup/`, `.cursor/skills/setup/`, `.github/skills/setup/`, or `.agents/skills/setup/`, whichever exist.
- Replace `pwsh …/bin/emit.ps1` with `bash …/bin/emit.sh` or `…\bin\emit.cmd`, and `pwsh _kit/log-spawn.ps1` with `_kit/log-spawn.sh` or `_kit\log-spawn.cmd`; install Git for Windows. Re-emit with `bash …/bin/emit.sh --upgrade` (or `…\bin\emit.cmd --upgrade`) so unchanged kit-owned `_kit/log-spawn.ps1` is pruned from the tree and manifest.
- Re-emit from the manifest: `bash .claude/skills/agent-kit/bin/emit.sh --upgrade` (Cursor: `.cursor/skills/agent-kit`, Copilot: `.github/skills/agent-kit`). The upgrade writes `agent-kit-models.map.md`, prunes `setup-models.map.md`, re-points emitted skills and `ORCHESTRATION.md` at `/agent-kit`, adds or refreshes the memory store, pointers, and protocol reference, and refreshes `_memory/README.md`. The manifest then shows `kit: agent-kit` and `kitVersion: 1.0.0`.
- Installs older than `setup` v0.27.0 have no `answers` in the manifest: run `/agent-kit` Steps 1–4 once to write an answers file, then `--answers orchestration-kit.answers.json --upgrade`.
- Invoke `/agent-kit` wherever you used `/setup`.
- Re-emit with `--upgrade` after pulling the kit if answers or templates changed. When `_goals/` or `_research/` still exist, `--upgrade` moves them into `_memory/work/` and loop state into `_memory/loop/` before writing kit files. After upgrading, run `_kit/memory.sh backfill --plan`. Commit the `_memory/loop/` move before relying on `LOOP_WORKTREE=1`; coordinate with teammates before committing goal/research untracking.
- A migrated `_memory/loop/backlog.md` keeps its old comments (seeds are never rewritten), so a comment may still mention `_goals/ESCALATIONS.md`; the file to use is `_memory/loop/ESCALATIONS.md`.
- If emit warns that `frontier_alt_family` equals `frontier`, set `arbiter_same_family: true` when a same-family rung-5 arbiter is intentional, or pick a different-family arbiter. If it equals `alt_family`, the flag does not silence the warning; point it at a frontier model.
- Remove `best`, `fable`, and `claude-fable*` from any `loop_chain` (emit exits 3).
- Claude Code pins to Opus, Sonnet, or Haiku 5.5 need at least CLI v2.1.280, v2.1.284, or v2.1.293 respectively.
- Never declare `_memory/records/` or `_memory/quarantine/` in a task's `writes:` — the driver refuses dispatch when `writes:` intersects them; keep `_memory/research/` out of task `writes:` too (orchestrator-owned).
- `--upgrade` rewrites an always-loaded `## Memory` pointer that still tells Windows users to run `pwsh _kit/memory.ps1` so it names `_kit\memory.cmd` (Git for Windows); every other byte of the file is left alone.
- **Embedded JSON reader** — stricter than jq 1.6: input that is not valid RFC 8259 JSON (raw control characters in strings, numbers like `1.`/`.5`/`+1`, `nan`, concatenated documents) exits 2, and invalid UTF-8 passes through; object and array values in tokens/bootstrap render compact.
