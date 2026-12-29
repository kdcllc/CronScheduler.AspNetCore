## Calibration exemplars (illustrative shape, not verbatim text)

**NEEDS FIXES exemplar** — an issue survives the temptation to soften it:

> Acceptance criterion AC1: "empty input returns a 400, not a 500."
> Check run: `curl -s -o /dev/null -w '%{http_code}' -X POST /widgets -d '{}'` →
> `500`.
> Temptation: "normal input works fine, this is an edge case, probably safe to note
> as minor and pass." That is the **talk-yourself-into-a-PASS** pattern — recognized
> and rejected.
> Verdict kept: `## Verdict: NEEDS FIXES` with `1. **[blocker]** AC1 handler.go:41 —
> empty body reaches the DB call unchecked, returns 500 instead of 400` listed under
> Issues found — not softened, not dropped.

**PASS exemplar** — every requirement maps to a proving command:

> Requirements: (1) list endpoint paginates; (2) auth-required routes reject
> anonymous calls.
> - (1) → ✅ Verified — `curl '/items?page=2&size=10'` returns 10 items with `next`
>   cursor set.
> - (2) → ✅ Verified — `curl -i /admin` with no token → `401`.
> Verdict: `## Verdict: PASS` — both requirements ✅, targeted tests green, no
> auto-fail triggers fired.

These are shape references for calibration, not scripts to copy verbatim.
