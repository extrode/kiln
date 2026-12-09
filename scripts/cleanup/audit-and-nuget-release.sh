#!/usr/bin/env bash
# what: removes the scratch of the 2026-12-09 audit and NuGet release work (tmp dirs, dist/, TestResults/, mirror and docs-worker worktrees)
# Produced by the full audit + Extrode.Kiln NuGet release session, 2026-12-09; public-release
# leftovers added 2026-12-10.
# Dry run by default. --execute removes the worktree; --execute --delete-scratch also deletes the
# untracked scratch dirs. Branches are kept.
set -euo pipefail

repo="$(cd "$(dirname "$0")/../.." && pwd)"
execute=0; scratch=0
for a in "$@"; do
    case "$a" in
        --execute|-e) execute=1 ;;
        --delete-scratch) scratch=1 ;;
        *) echo "unknown flag: $a"; exit 2 ;;
    esac
done
failed=0

current="$(git -C "$repo" branch --show-current)"
if [[ "$current" != "dev" ]]; then
    echo "refuse: run this from dev (on '$current')."; exit $((execute ? 1 : 0))
fi

run() { if ((execute)); then "$@"; else printf 'would run: %s\n' "$*"; fi; }

# 1. The boomerang-mirror and public-docs worker worktrees (their branches stay).
for wt in "$repo/.worktrees/chore-boomerang-mirror" "$repo/.worktrees/worker-kiln-public-docs"; do
    if [[ ! -d "$wt" ]]; then
        echo "skip:  $wt is gone"
    elif [[ -n "$(git -C "$wt" status --porcelain)" ]]; then
        echo "refuse: $wt has uncommitted changes. Left alone."; failed=1
    else
        run git -C "$repo" worktree remove "$wt" || { echo "  refused by git. Left alone."; failed=1; }
    fi
done
run git -C "$repo" worktree prune

# 2. Untracked scratch.
scratch_paths=(tmp/audit tmp/pack tmp/pack-tool tmp/icon tmp/review dist TestResults tmp/docs-check tmp/alpine-fix tmp/ci-fail.log tmp/review-diff.patch)
for rel in "${scratch_paths[@]}"; do
    if [[ ! -e "$repo/$rel" ]]; then echo "skip:  $rel is gone"; continue; fi
    if [[ -n "$(git -C "$repo" ls-files -- "$rel")" ]]; then
        echo "refuse: $rel holds tracked files. Propose it as a commit instead. Left alone."; failed=1; continue
    fi
    if ((execute && scratch)); then rm -r -- "${repo:?}/$rel"; echo "removed $rel"
    else echo "would remove: $rel (needs --execute --delete-scratch)"; fi
done

# 3. What is left.
git -C "$repo" worktree list
for rel in "${scratch_paths[@]}"; do [[ -e "$repo/$rel" ]] && echo "$repo/$rel"; done; true

if ((execute && failed)); then exit 1; fi
