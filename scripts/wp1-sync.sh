#!/usr/bin/env bash
# Dev helper. Copies the current branch to wp1's clone through a bundle, then runs a PowerShell command there.
set -euo pipefail
cd "$(dirname "$0")/.."
b=$(git branch --show-current)
git bundle create tmp/kiln.bundle "$b" 2>/dev/null
scp -q tmp/kiln.bundle wp1:tmp/kiln.bundle 2>&1 | grep -v -e WARNING -e 'This session' -e 'server may' || true
ssh wp1 "cd \$env:USERPROFILE\\tmp\\kiln; git fetch -q ..\\kiln.bundle ${b}:refs/remotes/b/${b} 2>&1; git reset -q --hard b/${b}; \$env:NO_COLOR=1; $1" 2>&1 \
  | grep -v -e WARNING -e 'This session' -e 'server may' | sed 's/\x1b\[[0-9;]*m//g'
