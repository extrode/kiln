#!/usr/bin/env bash
# Produced by the todo "Now-ish" fixes (backoff, native symbols, fallback cwd, why/throw follow-ups),
# 2026-11-05. worker.js land refused to remove the writers' worktrees because they hold ignored build
# output (bin/, obj/); the branches were merged by hand. This removes the worktrees, the merged
# branches, and the untracked TestResults/ a debug run left at the repo root.
# Dry run by default; --execute acts.
set -euo pipefail

repo="$(cd "$(dirname "$0")/../.." && pwd)"
execute=0
[[ "${1:-}" == "--execute" || "${1:-}" == "-e" ]] && execute=1
failed=0

run() { if ((execute)); then "$@"; else printf 'would run: %s\n' "$*"; fi; }

# 1. Writer worktrees and their branches.
for key in now-ish now-ish-2; do
    wt="$repo/.worktrees/worker-$key"
    branch="chore/worker-$key"
    has_branch=0
    git -C "$repo" show-ref --verify --quiet "refs/heads/$branch" && has_branch=1
    if ((has_branch)) && ! git -C "$repo" merge-base --is-ancestor "$branch" dev; then
        echo "refuse: $branch is not merged into dev. Left alone."; failed=1; continue
    fi
    if [[ -d "$wt" ]]; then
        if [[ -n "$(git -C "$wt" status --porcelain)" ]]; then
            echo "refuse: $wt has uncommitted tracked or untracked changes. Left alone."; failed=1; continue
        fi
        # Only ignored build output remains, which --force deletes.
        run git -C "$repo" worktree remove --force "$wt"
    else
        echo "skip: $wt already gone"
    fi
    if ((has_branch)); then run git -C "$repo" branch -d "$branch"; fi
done

# 2. TestResults/ at the repo root (a --report-xunit-trx run).
rel="TestResults"
if [[ -e "$repo/$rel" ]]; then
    other="$(find "$repo/$rel" -type f ! -name '*.trx' | head -5)"
    if [[ -n "$(git -C "$repo" ls-files -- "$rel")" ]]; then
        echo "refuse: $rel has files tracked by git. Propose it as a commit instead. Left alone."; failed=1
    elif [[ -n "$other" ]]; then
        printf 'refuse: %s holds files that are not test reports (*.trx), e.g.:\n%s\nLeft alone.\n' "$rel" "$other"; failed=1
    else
        run rm -r "$repo/$rel"
    fi
else
    echo "skip: $rel already gone"
fi

# 3. Remaining state.
git -C "$repo" worktree list
exit "$failed"
