- **Final audit** — evaluate the whole goal: every task's requirements, cross-task
  integration, and no regressions in touched areas. Also run the Phase 5 consumer check
  on the orchestrator's changed-path list (tracked and untracked paths, minus
  pre-existing dirty paths and `_memory/`) and the diff; ORCHESTRATION Phase 5 says how
  they are built. (a) Every `changes` row whose evidence names a task has its Consumer
  path among the changed paths; `Phase 6` rows are left to Phase 6. (b) Every shared
  surface (one another component reads) that the diff adds, removes, renames or reshapes
  has a Surface row in `## Consumers`; under `none — <reason>`, check the reason still holds.
  A failure of either is a blocking finding citing **`F6`** against the goal's `## Consumers`.
  A goal under the transition rule in the feature skill's `reference/preflight.md` check 2
  (no `## Consumers` section) skips checks (a) and (b); check its legacy artifact as that
  rule states.
