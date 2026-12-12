#!/usr/bin/env bash
set -euo pipefail
project="${1:?usage: eng/update-public-api.sh <project-dir>}"
file="$project/PublicAPI.Unshipped.txt"
added=""
for tf in net10.0 net11.0; do
  out="$(dotnet build "$project" -c Release --no-incremental -p:LibraryTargetFrameworks=$tf -p:TreatWarningsAsErrors=false 2>&1 || true)"
  added="$added
$(printf "%s\n" "$out" | grep "/${project%/}/" | grep -o "RS0016: Symbol '.*' is not part of the declared public API" | sed -E "s/^RS0016: Symbol '(.*)' is not part of the declared public API$/\1/" | sort -u || true)"
done
{ cat "$file"; printf '%s\n' "$added"; } | grep -v '^#nullable enable$' | sed '/^$/d' | sort -u > "$file.tmp"
{ echo '#nullable enable'; cat "$file.tmp"; } > "$file"
rm "$file.tmp"
