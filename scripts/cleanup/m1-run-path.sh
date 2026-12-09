#!/usr/bin/env bash
# Produced by kiln M1 (2026-10-17): integration tests and probes under tmp/ left `dotnet run` build dirs under
# ~/Library/Application Support/dotnet/runfile/, and feat/m1-run-path was merged into dev.
#
#   scripts/cleanup/m1-run-path.sh                                    # dry run
#   scripts/cleanup/m1-run-path.sh -e                                 # delete merged branch
#   scripts/cleanup/m1-run-path.sh -e --delete-runfile-dirs           # also delete test build dirs
set -euo pipefail

execute=0; delete_runfile=0
for a in "$@"; do
  case "$a" in
    -e|--execute) execute=1 ;;
    --delete-runfile-dirs) delete_runfile=1 ;;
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
for b in $(git -C "$repo" branch --format='%(refname:short)' --list 'feat/m1-run-path'); do
  if ! git -C "$repo" rev-parse --verify --quiet "refs/heads/$b" >/dev/null; then
    printf 'skip:  branch %s no longer exists\n' "$b"; continue
  fi
  if [ $execute -eq 1 ]; then
    git -C "$repo" branch -d "$b" || { echo "  refused: not merged. Left alone."; failed=1; }
  else
    printf 'would: git branch -d %s\n' "$b"
  fi
done

echo "== 2. SDK runfile dirs built from $repo/tmp/"
runfile="$HOME/Library/Application Support/dotnet/runfile"
if [ -d "$runfile" ]; then
  for d in "$runfile"/*/; do
    start="$d/build-start.cache"
    [ -f "$start" ] || continue
    src="$(cat "$start")"
    case "$src" in "$repo/tmp/"*) ;; *) continue ;; esac
    if [ $execute -eq 1 ] && [ $delete_runfile -eq 1 ]; then
      rm -rf -- "$d" && printf 'deleted: %s (%s)\n' "$d" "$src"
    else
      printf 'would delete: %s (%s)\n' "$d" "$src"
    fi
  done
else
  echo "skip:  $runfile does not exist"
fi

echo "== remaining"
git -C "$repo" branch --list
if [ $execute -eq 1 ] && [ $failed -eq 1 ]; then exit 1; fi
