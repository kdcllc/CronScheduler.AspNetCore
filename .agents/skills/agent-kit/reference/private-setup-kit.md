# Upgrading from the private setup kit

For projects that previously used the private `setup` skill: re-add with
`npx skills add kdcllc/skills --skill agent-kit`, delete old `setup` compiler copies
under each harness's `skills/` tree, then re-emit with `--upgrade` (see [SKILL.md § Upgrading / re-running](../SKILL.md)). Installs
from the private `setup` kit before 0.27.0 have no embedded `answers` — run Steps 1–4
once, then `--answers … --upgrade`.

**Legacy layout migration:** when `_goals/` or `_research/` still exist, emit moves
them into `_memory/loop/` (loop files) and `_memory/work/` (goal and research scratch)
before writing kit files — `git mv` when tracked, plain `mv` otherwise. `--dry-run`
prints planned actions including `migrate <src> -> <dst>` for these moves. Previously
tracked goal/research trees and `breaker-state.json` are untracked afterward
(`git rm --cached`; files stay on disk). Loop markdown stays tracked. Retired kit
`.gitattributes` / `.gitignore` lines (`_goals/*/orchestration-log.md merge=union`,
`_goals/LEARNINGS.md merge=union`, `_goals/ESCALATIONS.md merge=union`,
`_goals/breaker-state.json`) are removed by exact line match; user lines are kept.
If a target path already exists, emit exits 4 before moving anything unless
`--force` (conflicting sources stay put with a warning; nothing is overwritten).
A second upgrade with nothing left to move reports `migrated 0`. After a move, stderr
prints a hint to run `_kit/memory.sh backfill --plan`. See `_memory/README.md` §
Upgrade migration.

**Warnings after layout migration:**

- `LOOP_WORKTREE=1` users must commit the staged `_memory/loop/` move so worktrees
  see tracked loop files.
- Committing the untracking of goal/research folders removes those paths from
  teammates' working trees on pull — teammates should upgrade locally first, or the
  team should back-fill and coordinate before committing the layout change.

Manifests from older kits may still list `_goals/backlog.md` as a seed; that path is
treated as a seed, not foreign.
