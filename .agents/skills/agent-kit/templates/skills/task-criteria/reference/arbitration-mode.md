## Arbitration mode

Orchestrator-invoked only — the evaluator does not self-trigger this mode.

**Trigger** — Ladder rung 5: unanimous same-item failure across every cycle that ran (three, fewer on early ladder entry) (every
evaluator flagged the same required-fix item and it still fails after every cycle that ran), or early arbitration when `criteria-defect` stops fix cycles at detection on any cycle: with `ladder: auto` run rung 5 arbitration now; with `ladder: escalate` escalate with arbitration offered as option 1.
Arbitration also runs when the **drift trigger** fires: the cycle 2–3 verdicts recorded
in the orchestration log together carry ≥ 2 `[new]` items.
Demoted `[backlog] [late]` notes count toward this total.

**Model** — `{{MODEL_FRONTIER_ALT_FAMILY}}`. Per the kit's Cursor silent-fallback
caveat, the arbiter states in its verdict which model actually produced it (the harness
may silently substitute a fallback). When the model map marks the arbiter as
same-family, the verdict header states `same-family arbiter` so the audit trail shows
the reduced independence.

**Inputs** — The task file (including its `## Acceptance Criteria` section), the verdict(s) so far, and the fix-cycle evaluator verdicts and implementer reports of every cycle that ran. Early arbitration costs no implementation attempt; criteria-defective, or any arbiter/primary disagreement, escalates to the user, a criterion correction the user approves is a criterion-correction amendment, and a criterion the user upholds resumes the task at its next fix cycle.

**Scope** — Evaluates the **criteria**, never the code. Reads no diffs and scores no implementation — the arbiter decides whether a flagged or repeatedly-failed criterion is itself
defective, not whether the code satisfies it. Execute-before-score does not apply: no
code is under review; arbiter evidence is acceptance-criteria citation only.

**Output** — Exactly one of (`criteria-sound` / `criteria-defective` — not PASS,
NEEDS FIXES, or REJECT):

- **`criteria-sound`** — the criterion is well-formed; the orchestrator continues the
  continuation ladder at rung 4 (diagnosis-first) after fix-cycle exhaustion (cycle 3, or earlier on early ladder entry); on early arbitration it is an arbiter/primary disagreement and escalates to the user.
- **`criteria-defective`** — name the specific criterion, state the defect type
  (`contradiction` / `unsatisfiable` / `untestable` / `ambiguous`), and cite the
  criterion (e.g. acceptance criterion N in the task file's `## Acceptance Criteria`
  section).

Single stateless spawn — no cross-spawn memory (Copilot-safe). The arbiter receives the
full input package in one prompt; it carries no memory from other spawns.

**Dual-evaluator rule** — If the arbiter's view of the criteria conflicts with the primary
evaluator's applied interpretation, the orchestrator escalates to the human. Arbitration
never auto-overrides the primary evaluator and never rewrites the task file's acceptance
criteria itself.
