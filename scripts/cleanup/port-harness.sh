#!/usr/bin/env bash
# Produced by docs/keep-one-offs and docs/port-harness (2026-10-17). Two merged branches.
#
#   scripts/cleanup/port-harness.sh       # dry run
#   scripts/cleanup/port-harness.sh -e    # delete the merged branches
set -euo pipefail

execute=0
for a in "$@"; do
  case "$a" in
    -e|--execute) execute=1 ;;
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
branches=(docs/keep-one-offs docs/port-harness)
for b in "${branches[@]}"; do
  if ! git -C "$repo" rev-parse --verify --quiet "refs/heads/$b" >/dev/null; then
    printf 'skip:  branch %s no longer exists\n' "$b"
  elif [ $execute -eq 1 ]; then
    git -C "$repo" branch -d "$b" || { echo "  refused: $b is not merged. Left alone."; failed=1; }
  else
    printf 'would: git branch -d %s\n' "$b"
  fi
done

echo "== remaining"
for b in "${branches[@]}"; do git -C "$repo" branch --list "$b"; done
exit $failed
