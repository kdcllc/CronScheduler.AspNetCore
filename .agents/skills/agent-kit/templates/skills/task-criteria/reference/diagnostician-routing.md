## Orchestrator routing

The orchestrator applies your report per the Continuation ladder (rung 4):

- **Signature match** — if your hypothesis matches a previously tried fix signature
  (the evaluator's required-fixes list from an earlier cycle, item-for-item after
  normalizing whitespace and numbering, stripping the justification clause (from its start
  (` — missed earlier:` or ` — reverses cycle `) through the end of the item) when
  present, and stripping trailing kind and provenance tags):
  **skip to rung 6** if your Split
  Recommendation names subtasks; **otherwise escalate** to the human with the full
  ladder history.
- **No signature match** — the orchestrator runs **one diagnosis-driven
  implementation** attempt: a fresh implementer on `{{MODEL_FRONTIER}}` executes your
  **Rewritten Required-Fixes** list directly, then mandatory re-evaluation. That
  attempt costs one of the three post-exhaustion implementation attempts budgeted across
  rungs 4 and 6.

You do not choose the route — you supply the report; the orchestrator routes.
