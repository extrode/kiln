#!/usr/bin/env bash
# Produced by docs/no-h1-fixed, docs/originals-removed and the hang investigation (2026-10-17). Three merged docs branches, and the scratch of the hung-publish repro runs (scripts, copies of jaunty-site, Kiln caches).
#
#   scripts/cleanup/hang-investigation.sh                          # dry run
#   scripts/cleanup/hang-investigation.sh -e                       # delete the merged branches
#   scripts/cleanup/hang-investigation.sh -e --delete-scratch      # also the untracked tmp/ entries below
set -euo pipefail

execute=0; delete_scratch=0
for a in "$@"; do
  case "$a" in
    -e|--execute) execute=1 ;;
    --delete-scratch) delete_scratch=1 ;;
    *) printf 'unknown flag: %s\n' "$a" >&2; exit 2 ;;
  esac
done

repo="$(cd "$(dirname "$0")/../.." && pwd -P)"
cur="$(git -C "$repo" rev-parse --abbrev-ref HEAD)"
if [ "$cur" != "dev" ]; then
  printf 'refuse: on branch %s, expected dev.\n' "$cur"; exit 1
fi
failed=0

echo "== 1. merged branches"
branches=(docs/no-h1-fixed docs/originals-removed docs/hang-investigation)
for b in "${branches[@]}"; do
  if ! git -C "$repo" rev-parse --verify --quiet "refs/heads/$b" >/dev/null; then
    printf 'skip:  branch %s no longer exists\n' "$b"
  elif [ $execute -eq 1 ]; then
    git -C "$repo" branch -d "$b" || { echo "  refused: $b is not merged. Left alone."; failed=1; }
  else
    printf 'would: git branch -d %s\n' "$b"
  fi
done

echo "== 2. scratch in tmp/"
for rel in tmp/hang-1; do
  if [ ! -e "$repo/$rel" ]; then
    printf 'skip:  %s is gone\n' "$rel"; continue
  fi
  if git -C "$repo" ls-files --error-unmatch -- "$rel" >/dev/null 2>&1 || [ -n "$(git -C "$repo" ls-files -- "$rel")" ]; then
    printf 'refuse: %s is tracked by git. Propose it as a commit instead. Left alone.\n' "$rel"
    failed=1; continue
  fi
  if [ $execute -eq 1 ] && [ $delete_scratch -eq 1 ]; then
    rm -rf -- "${repo:?}/$rel" || failed=1
    printf 'deleted: %s\n' "$rel"
  else
    printf 'would delete: %s  (needs -e --delete-scratch)\n' "$rel"
  fi
done

echo "== remaining"
for b in "${branches[@]}"; do git -C "$repo" branch --list "$b"; done
for rel in tmp/hang-1; do [ -e "$repo/$rel" ] && echo "  $rel"; done
exit $failed
