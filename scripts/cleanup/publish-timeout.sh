#!/usr/bin/env bash
# Produced by feat/publish-timeout, docs/install-and-cleanup and docs/ikhbat-original-removed (2026-10-17). Three merged branches; the
# probes, e2e run and break script of the timeout work; the old kiln binary in tmp/kiln-out (the
# PATH symlink now points at ~/.local/share/kiln); an untracked draft of plan 001; two wp1 scripts.
#
#   scripts/cleanup/publish-timeout.sh                                   # dry run
#   scripts/cleanup/publish-timeout.sh -e                                # delete the merged branches
#   scripts/cleanup/publish-timeout.sh -e --delete-scratch               # also the untracked tmp/ entries below
#   scripts/cleanup/publish-timeout.sh -e --delete-draft-plan            # also the untracked docs/plans draft
#   scripts/cleanup/publish-timeout.sh -e --delete-wp1-files             # also the files left in wp1's ~/tmp (over ssh)
set -euo pipefail

execute=0; delete_scratch=0; delete_draft=0; delete_wp1=0
for a in "$@"; do
  case "$a" in
    -e|--execute) execute=1 ;;
    --delete-scratch) delete_scratch=1 ;;
    --delete-draft-plan) delete_draft=1 ;;
    --delete-wp1-files) delete_wp1=1 ;;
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
branches=(feat/publish-timeout docs/install-and-cleanup docs/ikhbat-original-removed)
for b in "${branches[@]}"; do
  if ! git -C "$repo" rev-parse --verify --quiet "refs/heads/$b" >/dev/null; then
    printf 'skip:  branch %s no longer exists\n' "$b"
  elif [ $execute -eq 1 ]; then
    git -C "$repo" branch -d "$b" || { echo "  refused: $b is not merged. Left alone."; failed=1; }
  else
    printf 'would: git branch -d %s\n' "$b"
  fi
done

# remove <rel> <flag-set> <flag-name>
remove() {
  local rel="$1" allowed="$2" flag="$3"
  if [ ! -e "$repo/$rel" ]; then
    printf 'skip:  %s is gone\n' "$rel"; return
  fi
  if [ -n "$(git -C "$repo" ls-files -- "$rel")" ]; then
    printf 'refuse: %s is tracked by git. Propose it as a commit instead. Left alone.\n' "$rel"
    failed=1; return
  fi
  if [ $execute -eq 1 ] && [ "$allowed" -eq 1 ]; then
    rm -rf -- "${repo:?}/$rel" || failed=1
    printf 'deleted: %s\n' "$rel"
  else
    printf 'would delete: %s  (needs -e %s)\n' "$rel" "$flag"
  fi
}

echo "== 2. scratch in tmp/"
scratch=(tmp/dump-probe tmp/timeout-e2e tmp/break-hang.sh tmp/break-hang.log tmp/kiln.bundle tmp/wp1-cd.ps1 tmp/wp1-hang.ps1 tmp/kiln-out)
for rel in "${scratch[@]}"; do
  if [ "$rel" = tmp/kiln-out ] && [ "$(readlink "$HOME/.local/bin/kiln" 2>/dev/null)" = "$repo/tmp/kiln-out/kiln" ]; then
    printf 'refuse: ~/.local/bin/kiln still points into %s. Left alone.\n' "$rel"; failed=1; continue
  fi
  remove "$rel" $delete_scratch --delete-scratch
done

echo "== 3. untracked draft plan"
draft=docs/plans/2026-10-17-005-m1-kiln-run-path-cache-key-jit-path-background-aot-publish-j.md
remove "$draft" $delete_draft --delete-draft-plan

echo "== 4. files on wp1 (~/tmp)"
wp1_files=('tmp\wp1-hang.ps1' 'tmp\wp1-cd.ps1')
for w in "${wp1_files[@]}"; do
  if [ $execute -eq 1 ] && [ $delete_wp1 -eq 1 ]; then
    if ssh -o BatchMode=yes wp1 "Remove-Item -LiteralPath \$HOME\\$w -ErrorAction Stop" 2>/dev/null; then
      printf 'deleted: wp1:%s\n' "$w"
    else
      printf 'failed or gone: wp1:%s\n' "$w"; failed=1
    fi
  else
    printf 'would delete: wp1:%s  (needs -e --delete-wp1-files)\n' "$w"
  fi
done

echo "== remaining"
for b in "${branches[@]}"; do git -C "$repo" branch --list "$b"; done
for rel in "${scratch[@]}" "$draft"; do [ -e "$repo/$rel" ] && echo "  $rel"; done
exit $failed
