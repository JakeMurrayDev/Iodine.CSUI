#!/usr/bin/env bash
# Makes apps from the template package, as someone outside the repository would, and builds them:
# eng/template/run.sh <feed folder> <rid> [extra source]
#
# The template is installed into a hive of its own, so the machine's `dotnet new` list stays as it was. The apps
# restore Iodine.CSUI from the feed, which the template's --feed writes into their NuGet.config, and everything else
# from nuget.org or the extra source alone (the extra source takes nuget.org's place in the app's NuGet.config, whose
# source mapping lets only the feed supply Iodine's packages). Packages go to a folder of their own, so a package of the same version
# restored earlier can't stand in for the one just packed. The full app runs its test and publishes with Native AOT
# for the RID; one made with --tests false must build with no test project in it.
set -euo pipefail
feed="$(cd "${1:?usage: run.sh <feed> <rid> [extra source]}" && { pwd -W 2>/dev/null || pwd; })"
rid="${2:?usage: run.sh <feed> <rid> [extra source]}"
extra="${3:-https://api.nuget.org/v3/index.json}"
template="$(ls "$feed"/Iodine.CSUI.Templates.*.nupkg 2>/dev/null | head -1)"
test -n "$template" || { echo "no Iodine.CSUI.Templates package in $feed"; exit 1; }
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
export NUGET_PACKAGES="$work/packages"
hive=(--debug:custom-hive "$work/hive")
mkdir -p "$work/apps"
cat > "$work/apps/NuGet.config" <<XML
<configuration>
  <packageSources>
    <clear />
    <add key="dependencies" value="$extra" />
  </packageSources>
</configuration>
XML

dotnet new install "$template" "${hive[@]}"
dotnet new iodine-app -n Counter -o "$work/apps/Counter" --feed "$feed" --no-update-check "${hive[@]}"
grep -q "$feed" "$work/apps/Counter/NuGet.config" || { echo "the app's NuGet.config doesn't list the feed"; exit 1; }
grep -q '<package pattern="Iodine.CSUI.\*" />' "$work/apps/Counter/NuGet.config" || { echo "the app's NuGet.config doesn't map Iodine's packages to the feed"; exit 1; }
nuget_org="https://api.nuget.org/v3/index.json"
use_extra() {
  if [ "$extra" != "$nuget_org" ]; then
    sed -i.bak "s#$nuget_org#$extra#" "$1/NuGet.config" && rm "$1/NuGet.config.bak"
  fi
}
use_extra "$work/apps/Counter"
grep -q "tests/Counter.Tests/Counter.Tests.csproj" "$work/apps/Counter/Counter.slnx" || { echo "the solution doesn't list the tests"; exit 1; }
(cd "$work/apps/Counter" && dotnet test -c Release)
dotnet publish "$work/apps/Counter/src/Counter" -c Release -r "$rid" -o "$work/out" 2>&1 | tee "$work/publish.log"
test -f "$work/out/Counter" || test -f "$work/out/Counter.exe" || { echo "no native executable"; exit 1; }

dotnet new iodine-app -n Bare -o "$work/apps/Bare" --tests false --feed "$feed" --no-update-check "${hive[@]}"
use_extra "$work/apps/Bare"
test ! -e "$work/apps/Bare/tests" || { echo "--tests false left a test project"; exit 1; }
test ! -e "$work/apps/Bare/global.json" || { echo "--tests false left the test runner's global.json"; exit 1; }
if grep -q "Tests" "$work/apps/Bare/Bare.slnx"; then echo "--tests false left the tests in the solution"; exit 1; fi
dotnet build "$work/apps/Bare/Bare.slnx" -c Release
echo "template check passed"
