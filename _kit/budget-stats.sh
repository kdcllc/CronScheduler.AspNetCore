#!/usr/bin/env bash
# budget-stats — dispatch-budget statistics for the AI Orchestration Kit.
# Emitted single-copy to `_kit/budget-stats.sh` (Windows outside Git Bash:
# `_kit\budget-stats.cmd` — Git for Windows required). Reads the orchestration logs and
# prints per-tier percentiles and suggested budgets; writes nothing.
#
# CLI CONTRACT:
#
#   budget-stats.sh [--root DIR] [--goal NAME]...
#
#   --root DIR    project root (default `.`); reads DIR/_memory/work/goals/*/orchestration-log.md
#   --goal NAME   limit to that goal's log; repeatable (default: all goals)
#
#   Exit codes: 0 success · 2 usage (unknown flag, missing value) · 4 no log file found.
#   stdout: a header line, then one tab-separated line per tier (frontier, light, fast, other):
#     tier n context_p50 context_p90 context_max work_n work_p50 work_p90 work_max
#     suggest_context_cap suggest_budget_tokens
#
# RULES:
#   - Each `SPAWN <agent> (...) [#NN]` entry gives context_chars; the matching
#     `OUTCOME [#NN]` line gives work_est_tokens (n/a and missing outcomes are skipped for the
#     token columns only).
#   - Tier by agent: evaluator, qa-evaluator, diagnostician -> frontier; implementer,
#     test-writer, evidence-collector -> light; terminal -> fast; anything else -> other
#     (counted, never used for suggestions).
#   - Percentiles are nearest-rank. suggest_context_cap = ceil(1.5 * context_p90 / 1000) * 1000;
#     suggest_budget_tokens = ceil(1.5 * work_p90 / 1000) * 1000. Each is `-` when its own
#     sample (n for the cap, work_n for the budget) is below 20, and for tier `other`.
#
# Bash 3.2 and awk only.
set -u

die() { printf 'budget-stats: %s\n' "$2" >&2; exit "$1"; }
usage() { printf 'usage: budget-stats.sh [--root DIR] [--goal NAME]...\n' >&2; }

root="."
goals=()
while [ $# -gt 0 ]; do
  case "$1" in
    --root)
      [ $# -ge 2 ] || { usage; die 2 "--root needs a value"; }
      root="$2"; shift 2 ;;
    --goal)
      [ $# -ge 2 ] || { usage; die 2 "--goal needs a value"; }
      goals[${#goals[@]}]="$2"; shift 2 ;;
    *) usage; die 2 "unknown argument: $1" ;;
  esac
done

files=()
if [ "${#goals[@]}" -gt 0 ]; then
  for g in "${goals[@]}"; do
    f="$root/_memory/work/goals/$g/orchestration-log.md"
    [ -f "$f" ] && files[${#files[@]}]="$f"
  done
else
  for f in "$root"/_memory/work/goals/*/orchestration-log.md; do
    [ -f "$f" ] && files[${#files[@]}]="$f"
  done
fi
[ "${#files[@]}" -gt 0 ] || die 4 "no orchestration-log.md found under $root/_memory/work/goals"

awk '
function tier_of(a) {
  if (a == "evaluator" || a == "qa-evaluator" || a == "diagnostician") return "frontier"
  if (a == "implementer" || a == "test-writer" || a == "evidence-collector") return "light"
  if (a == "terminal") return "fast"
  return "other"
}
function sortarr(a, n,   i, j, v) {
  for (i = 2; i <= n; i++) { v = a[i]; j = i - 1
    while (j >= 1 && a[j] > v) { a[j+1] = a[j]; j-- }
    a[j+1] = v }
}
function nrank(a, n, p,   r) {
  r = int((p * n + 99) / 100); if (r < 1) r = 1; if (r > n) r = n
  return a[r]
}
function ceil1k(x,   v) { v = int(x / 1000); if (v * 1000 < x) v++; return v * 1000 }
FNR == 1 { fidx++; cur = "" }
{
  if (index($0, "### ") == 1 && (p = index($0, " — SPAWN ")) > 0) {
    rest = substr($0, p + length(" — SPAWN "))
    split(rest, w, " ")
    if (match($0, /\[#[0-9][0-9]+\]$/)) {
      nn = substr($0, RSTART + 2, RLENGTH - 3) + 0
      key = fidx SUBSEP nn
      agent[key] = w[1]; cur = key
    } else cur = ""
    next
  }
  if (cur != "" && index($0, "- context: ") == 1 && match($0, /context_chars: [0-9]+/)) {
    ctx[cur] = substr($0, RSTART + 15, RLENGTH - 15) + 0; cur = ""
    next
  }
  if (match($0, /^- OUTCOME \[#[0-9]+\]/)) {
    nn = substr($0, 13, RLENGTH - 13) + 0
    s = substr($0, RLENGTH + 1)
    if (match(s, /work_est_tokens: [0-9]+/)) wk[fidx SUBSEP nn] = substr(s, RSTART + 17, RLENGTH - 17) + 0
  }
}
END {
  nt = split("frontier light fast other", T, " ")
  for (k in agent) {
    t = tier_of(agent[k])
    if (k in ctx) { cn[t]++; C[t, cn[t]] = ctx[k] }
    if (k in wk) { wn[t]++; W[t, wn[t]] = wk[k] }
  }
  print "tier\tn\tcontext_p50\tcontext_p90\tcontext_max\twork_n\twork_p50\twork_p90\twork_max\tsuggest_context_cap\tsuggest_budget_tokens"
  for (ti = 1; ti <= nt; ti++) {
    t = T[ti]; n = cn[t] + 0; m = wn[t] + 0
    delete a
    for (i = 1; i <= n; i++) a[i] = C[t, i]
    if (n > 0) { sortarr(a, n); c50 = nrank(a, n, 50); c90 = nrank(a, n, 90); cmx = a[n] } else { c50 = "-"; c90 = "-"; cmx = "-" }
    delete b
    for (i = 1; i <= m; i++) b[i] = W[t, i]
    if (m > 0) { sortarr(b, m); w50 = nrank(b, m, 50); w90 = nrank(b, m, 90); wmx = b[m] } else { w50 = "-"; w90 = "-"; wmx = "-" }
    sc = "-"; sb = "-"
    if (t != "other") {
      if (n >= 20) sc = ceil1k(1.5 * c90)
      if (m >= 20) sb = ceil1k(1.5 * w90)
    }
    printf "%s\t%d\t%s\t%s\t%s\t%d\t%s\t%s\t%s\t%s\t%s\n", t, n, c50, c90, cmx, m, w50, w90, wmx, sc, sb
  }
}' "${files[@]}"
