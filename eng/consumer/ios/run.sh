#!/usr/bin/env bash
# Builds an iPhone app from the packages alone, as someone outside the repository would, and starts it in a simulator:
# eng/consumer/ios/run.sh <feed folder> [simulator] [extra source]
#
# Like eng/consumer/run.sh: the app is copied out of the repository, restores from the feed (and its dependencies from
# nuget.org, or the extra source) into a folder of its own, and is built with Native AOT. Its bundle must hold the three
# native libraries and nothing of the desktop's, a privacy manifest for each that needs one, and the Info.plist entries
# the package adds beside the app's own. Then it must start, say that it drew a frame, and end when it quits.
# The simulator is a name or an identifier; without one, the first iPhone there is. One that isn't running is started,
# and shut down again at the end. It needs a Mac with Xcode and the .NET iOS workload.
set -euo pipefail
export LC_ALL=C
usage="usage: run.sh <feed> [simulator] [extra source]"
feed="$(cd "${1:?$usage}" && pwd)"
simulator="${2:-}"
extra="${3:-https://api.nuget.org/v3/index.json}"
here="$(cd "$(dirname "$0")" && pwd)"
id=dev.iodine.csui.consumer
version="$(ls "$feed" | sed -nE 's/^Iodine\.CSUI\.iOS\.([0-9].*)\.nupkg$/\1/p' | head -1)"
test -n "$version" || { echo "no Iodine.CSUI.iOS package in $feed"; exit 1; }
devices="$(xcrun simctl list devices available | grep -E 'iPhone.*\([0-9A-F-]{36}\)')"
[ -z "$simulator" ] || devices="$(grep -F -- "$simulator" <<< "$devices")" || { echo "no iPhone simulator $simulator"; exit 1; }
udid="$(head -1 <<< "$devices" | grep -oE '[0-9A-F-]{36}')"

work="$(mktemp -d)"
started=
finish() {
  xcrun simctl terminate "$udid" "$id" > /dev/null 2>&1 || true
  xcrun simctl uninstall "$udid" "$id" > /dev/null 2>&1 || true
  [ -z "$started" ] || xcrun simctl shutdown "$udid" || true
  rm -rf "$work"
}
trap finish EXIT
export NUGET_PACKAGES="$work/packages"
mkdir "$work/app"
sed "s/@VERSION@/$version/" "$here/Consumer.csproj.in" > "$work/app/Consumer.csproj"
cp "$here/Program.cs" "$here/Info.plist" "$work/app/"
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
    </packageSource>
    <packageSource key="dependencies">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
XML
echo "Iodine.CSUI.iOS $version in $(head -1 <<< "$devices" | sed 's/^ *//')"
# dotnet publish refuses simulators; _IsPublishing is the iOS SDK's way to build one with Native AOT all the same.
dotnet build "$work/app/Consumer.csproj" -c Release -r iossimulator-arm64 -p:_IsPublishing=true
app="$work/app/bin/Release/net11.0-ios/iossimulator-arm64/Consumer.app"

failures=0
check() { # what, then a command
  if "${@:2}" > /dev/null; then echo "ok    $1"; else echo "FAIL  $1"; failures=$((failures + 1)); fi
}
plist() { test "$(plutil -extract "$1" raw -o - "$app/Info.plist")" = "$2"; }
check "the app's libraries are its frameworks alone" test "$(ls "$app/Frameworks" | xargs)" = "SDL3.framework libHarfBuzzSharp.framework libwgpu_native.framework"
check "no library of the desktop's is in the app" test -z "$(find "$app" -name '*.dylib' -o -name '*.so' -o -name '*.dll')"
for manifest in "$app" "$app/Frameworks/SDL3.framework" "$app/Frameworks/libwgpu_native.framework"; do
  check "$(basename "$manifest") says which listed functions it calls" plutil -lint "$manifest/PrivacyInfo.xcprivacy"
done
check "the signature covers them" codesign --verify --deep --strict "$app"
check "the package adds SDL's scene delegate" plist UIApplicationSceneManifest.UISceneConfigurations.UIWindowSceneSessionRoleApplication.0.UISceneDelegateClassName SDLUIKitSceneDelegate
check "the package adds a launch screen" plutil -extract UILaunchScreen xml1 -o - "$app/Info.plist"
check "the app's own devices win" plist UIDeviceFamily 1
check "the app's own frame rate wins" plist CADisableMinimumFrameDurationOnPhone false

if ! xcrun simctl list devices booted | grep -qF "$udid"; then
  started=yes
  xcrun simctl boot "$udid"
fi
xcrun simctl bootstatus "$udid" > /dev/null
xcrun simctl install "$udid" "$app"
xcrun simctl launch --console --terminate-running-process "$udid" "$id" > "$work/app.log" 2>&1 &
console=$!
for _ in $(seq 120); do
  grep -q "consumer drew a frame" "$work/app.log" && break
  sleep 1
done
for _ in $(seq 20); do
  kill -0 "$console" 2> /dev/null || break
  sleep 1
done
cat "$work/app.log"
check "the app started and drew a frame" grep "consumer drew a frame" "$work/app.log"
check "the app has no JIT" grep "dynamic code False" "$work/app.log"
left() { ! xcrun simctl spawn "$udid" launchctl list | grep -F "$id"; }
check "the app ends when it quits" left
[ "$failures" -eq 0 ] || { echo "iPhone consumer failed: $failures check(s)"; exit 1; }
echo "iPhone consumer passed"
