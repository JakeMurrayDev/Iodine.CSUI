#!/usr/bin/env bash
# Packs every package eng/packages.txt lists into a folder: eng/pack.sh <feed folder> [--this-os].
#
# A package carries every platform's native libraries, so the pack restores HarfBuzz for all three OSes
# (IodineAllNatives=true). --this-os packs only the build machine's, for a quick local check of the chain;
# such packages are not for anyone else.
set -euo pipefail
feed="${1:?usage: eng/pack.sh <feed folder> [--this-os]}"
natives=(-p:IodineAllNatives=true)
if [ "${2:-}" = "--this-os" ]; then
  natives=(-p:IodinePackThisOS=true)
fi
root="$(cd "$(dirname "$0")/.." && pwd)"
mkdir -p "$feed"
for package in $(cat "$root/eng/packages.txt"); do
  project="$root/src/$package"
  [ -d "$project" ] || project="$root/templates/$package"
  dotnet pack "$project" -c Release -o "$feed" "${natives[@]}"
done
ls -la "$feed"
