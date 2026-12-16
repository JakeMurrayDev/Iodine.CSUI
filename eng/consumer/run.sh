#!/usr/bin/env bash
# Builds an app from the packages alone, as someone outside the repository would:
# eng/consumer/run.sh <feed folder> <rid> [extra source]
#
# The app is copied out of the repository so none of its build files apply, restores Iodine.CSUI from the feed
# (and its dependencies from nuget.org, or the extra source), publishes with Native AOT for the RID, and runs. Then the
# Bridge, Chandlery, Channel 16, Charter, Galley, Logbook and Tide board samples, whose design systems are their own, are built the same way.
# NuGet gets a folder of its own for packages: the user's keeps an earlier build of the same version and would win.
# On Windows (Git Bash) the feed's path is written as Windows spells it, since NuGet reads it from the config.
set -euo pipefail
feed="$(cd "${1:?usage: run.sh <feed> <rid> [extra source]}" && { pwd -W 2>/dev/null || pwd; })"
rid="${2:?usage: run.sh <feed> <rid> [extra source]}"
extra="${3:-https://api.nuget.org/v3/index.json}"
here="$(cd "$(dirname "$0")" && pwd)"
version="$(ls "$feed" | sed -nE 's/^Iodine\.CSUI\.([0-9].*)\.nupkg$/\1/p' | head -1)"
test -n "$version" || { echo "no Iodine.CSUI package in $feed"; exit 1; }
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
export NUGET_PACKAGES="$work/packages"
sed "s/@VERSION@/$version/" "$here/Consumer.csproj.in" > "$work/Consumer.csproj"
cp "$here/Program.cs" "$work/"
cat > "$work/NuGet.config" <<XML
<configuration>
  <packageSources>
    <clear />
    <add key="iodine" value="$feed" />
    <add key="dependencies" value="$extra" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="iodine">
      <package pattern="Iodine.CSUI" />
      <package pattern="Iodine.CSUI.*" />
      <package pattern="Iodine.Headless.CSUI" />
      <package pattern="Iodine.Validation.CSUI" />
    </packageSource>
    <packageSource key="dependencies">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
XML
echo "Iodine.CSUI $version for $rid"
dotnet publish "$work/Consumer.csproj" -c Release -r "$rid" -o "$work/out" 2>&1 | tee "$work/publish.log"
ls -la "$work/out"
app="$work/out/Consumer"
[ -f "$app" ] || app="$work/out/Consumer.exe"
"$app"
for sample in Bridge Chandlery Channel16 Charter Galley Logbook TideBoard; do
  mkdir "$work/$sample"
  cp "$here/../../samples/Iodine.CSUI.$sample"/*.cs "$work/$sample/"
  sed -e "s/@VERSION@/$version/" -e 's/Iodine\.CSUI\.Testing/Iodine.Headless.CSUI/' "$here/Consumer.csproj.in" > "$work/$sample/$sample.csproj"
  dotnet build "$work/$sample/$sample.csproj" -c Release -warnaserror
done
