#!/usr/bin/env bash
set -euo pipefail
# The files are in byte order, whatever the shell's locale says.
export LC_ALL=C
project="${1:?usage: eng/update-public-api.sh <project-dir>}"
file="$project/PublicAPI.Unshipped.txt"
added=""
removed=""
for tf in net10.0 net11.0; do
  out="$(dotnet build "$project" -c Release --no-incremental -p:LibraryTargetFrameworks=$tf -p:TreatWarningsAsErrors=false 2>&1 || true)"
  mine="$(printf "%s\n" "$out" | grep "/${project%/}/" || true)"
  added="$added
$(printf "%s\n" "$mine" | grep -o "RS0016: Symbol '.*' is not part of the declared public API" | sed -E "s/^RS0016: Symbol '(.*)' is not part of the declared public API$/\1/" | sort -u || true)"
  removed="$removed
$(printf "%s\n" "$mine" | grep -o "RS0017: Symbol '.*' is part of the declared API, but is either not public or could not be found" | sed -E "s/^RS0017: Symbol '(.*)' is part of the declared API, but is either not public or could not be found$/*REMOVED*\1/" | sort -u || true)"
done
{ cat "$file"; printf '%s\n' "$added"; printf '%s\n' "$removed"; } | grep -v '^#nullable enable$' | sed '/^$/d' | sort -u > "$file.tmp"
{ echo '#nullable enable'; cat "$file.tmp"; } > "$file"
rm "$file.tmp"
