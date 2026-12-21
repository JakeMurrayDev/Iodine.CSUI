#!/usr/bin/env bash
# Each run gets a fresh template hive, source tree and package cache.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
feed="${1:?usage: bash eng/audit-4/run.sh <feed> [aot-rid]}"
rid="${2:-}"
work="$(mktemp -d "${TMPDIR:-/tmp}/csui-4.XXXXXXXX")"
echo "Audit files: $work"
export NUGET_PACKAGES="$work/packages"
python3 -I "$here/prepare.py" "$feed" "$work/apps"
python3 -I "$here/guide.py" "$work/apps/Dispatch/src/Dispatch"
cd "$work/apps"

exercise() {
    local app="$1" target="$2"
    shift 2
    local args=()
    if [[ "$app" == Dispatch ]]; then args+=(check); fi
    if [[ "${AUDIT_GPU:-1}" != 0 ]]; then args+=("$work/$target/$app"); fi
    echo "$app $target"
    "$@" ${args[@]+"${args[@]}"} | tee "$work/$app-$target.log"
}

for app in Reference Scoped Dispatch; do
    project="$app/src/$app"
    dotnet build "$project" -c Release
    for target in net10.0 net11.0; do
        exercise "$app" "$target" dotnet "$project/bin/Release/$target/$app.dll"
    done
    if [[ -n "$rid" ]]; then
        dotnet publish "$project" -c Release -f net10.0 -r "$rid" -p:PublishAot=true -o "$work/publish/$app" 2>&1 | tee "$work/publish-$app.log"
        exercise "$app" native "$work/publish/$app/$app"
    fi
done

if [[ "${AUDIT_GPU:-1}" != 0 ]]; then
    for target in net10.0 net11.0 ${rid:+native}; do
        diff -qr "$work/$target/Reference" "$work/$target/Scoped"
        python3 -I "$here/../csui-report.py" compare "$work/$target/Dispatch/run.json" "$work/$target/Dispatch/replay.json"
    done
fi
echo "Recorded outcomes reproduced. Review GAP and MISSING lines before release."
