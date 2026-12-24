#!/usr/bin/env bash
# Packs every package into a folder: eng/pack.sh <feed folder> [--this-os].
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
for project in Iodine.CSUI.Core Iodine.CSUI Iodine.CSUI.Testing Iodine.Headless.CSUI Iodine.Validation.CSUI Iodine.CSUI.Skins.Mac Iodine.CSUI.Skins.Windows; do
  dotnet pack "$root/src/$project" -c Release -o "$feed" "${natives[@]}"
done
dotnet pack "$root/templates/Iodine.CSUI.Templates" -c Release -o "$feed"
ls -la "$feed"
