#!/usr/bin/env bash
# what: packs one Extrode.Kiln tool package (a RID, or `pointer` for the pointer + `any` packages) into dist/packages and runs the packed binary once.
#
# NativeAOT cannot cross OS, so release.yml runs this once per RID on a runner of that kind.
# The pointer package names every RID in Kiln.csproj's ToolPackageRuntimeIdentifiers, and
# `dotnet tool install` fails on a RID whose package is missing, so release.yml publishes only
# when all of them are present.
#
# Usage: scripts/pack-tool.sh <rid|pointer> [--no-smoke]
#   --no-smoke  skip running the binary (osx-x64 on arm64 runs under Rosetta when present)
set -euo pipefail

root=$(cd "$(dirname "$0")/.." && pwd)
target=${1:?usage: scripts/pack-tool.sh <rid|pointer> [--no-smoke]}
smoke=yes
[ "${2:-}" = --no-smoke ] && smoke=no
out="$root/dist/packages"
art="$root/tmp/pack-tool/$target"
mkdir -p "$out" "$art"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props" | head -1)

# A fresh artifacts path per target: a publish dir left by an earlier pack (with a .dSYM in it)
# is packed as it stands.
pack() { dotnet pack "$root/src/Kiln" -c Release -o "$out" --artifacts-path "$art" -v q -nologo "$@"; }

if [ "$target" = pointer ]; then
  pack
  pack -r any
  test -s "$out/Extrode.Kiln.$version.nupkg"
  test -s "$out/Extrode.Kiln.any.$version.nupkg"
  [ "$smoke" = no ] || dotnet "$art/publish/Kiln/release_any/kiln.dll" --help >/dev/null
  exit 0
fi

pack -r "$target"
test -s "$out/Extrode.Kiln.$target.$version.nupkg"
exe=kiln
case "$target" in win-*) exe=kiln.exe ;; esac
bin="$art/publish/Kiln/release_$target/$exe"
test -s "$bin"
if [ "$smoke" = yes ]; then
  if [ "$target" = osx-x64 ] && [ "$(uname -m)" = arm64 ]; then
    if arch -x86_64 /usr/bin/true 2>/dev/null; then
      arch -x86_64 "$bin" --help >/dev/null
    else
      echo "pack-tool.sh: no Rosetta, so the osx-x64 binary was not run" >&2
    fi
  else
    "$bin" --help >/dev/null
  fi
fi
echo "packed Extrode.Kiln.$target.$version.nupkg"
