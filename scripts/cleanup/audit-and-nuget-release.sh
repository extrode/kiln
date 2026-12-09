#!/usr/bin/env bash
# what: removes the scratch of the 2026-12-09 audit and NuGet release work (tmp dirs, dist/, TestResults/, mirror worktree)
# Produced by the full audit + Extrode.Kiln NuGet release session, 2026-12-09.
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

# 1. The boomerang-mirror worktree (its branch stays).
wt="$repo/.worktrees/chore-boomerang-mirror"
if [[ ! -d "$wt" ]]; then
    echo "skip:  $wt is gone"
elif [[ -n "$(git -C "$wt" status --porcelain)" ]]; then
    echo "refuse: $wt has uncommitted changes. Left alone."; failed=1
else
    run git -C "$repo" worktree remove "$wt" || { echo "  refused by git. Left alone."; failed=1; }
fi
run git -C "$repo" worktree prune

# 2. Untracked scratch.
for rel in tmp/audit tmp/pack tmp/pack-tool tmp/icon tmp/review dist TestResults; do
    if [[ ! -e "$repo/$rel" ]]; then echo "skip:  $rel is gone"; continue; fi
    if [[ -n "$(git -C "$repo" ls-files -- "$rel")" ]]; then
        echo "refuse: $rel holds tracked files. Propose it as a commit instead. Left alone."; failed=1; continue
    fi
    if ((execute && scratch)); then rm -r -- "${repo:?}/$rel"; echo "removed $rel"
    else echo "would remove: $rel (needs --execute --delete-scratch)"; fi
done

# 3. What is left.
git -C "$repo" worktree list
ls -d "$repo"/tmp/audit "$repo"/tmp/pack "$repo"/tmp/pack-tool "$repo"/tmp/icon "$repo"/tmp/review "$repo"/dist "$repo"/TestResults 2>/dev/null || true

if ((execute && failed)); then exit 1; fi
