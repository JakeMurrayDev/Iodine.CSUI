#!/usr/bin/env bash
# Builds an iPhone app from the packages alone, as someone outside the repository would, and starts it in a simulator:
# eng/consumer/ios/run.sh <feed folder> [simulator] [extra source]
#
# Like eng/consumer/run.sh: the app is copied out of the repository, restores from the feed (and its dependencies from
# nuget.org, or the extra source) into a folder of its own, and is built with Native AOT. Its bundle must hold the four
# native libraries and nothing of the desktop's, a privacy manifest for each that needs one, and the Info.plist entries
# the package adds beside the app's own. Then it must start, say that it drew a frame, leave the keyboard to a UIWindow of
# the app's own, and end when it quits.
# The simulator is a name or an identifier; without one, the first iPhone of the newest iOS there is. One that isn't
# running is started, and shut down again at the end. Each thing asked of it has a time limit, since one that hangs takes
# the log with it on GitHub's machines. It needs a Mac with Xcode and the .NET iOS workload.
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
# The newest iOS first: GitHub's image of 2026-12-16 has iOS 27.0 simulators that hang the whole machine as they start
# (github.com/actions/runner-images/issues/15553). An iPhone Duo, with its two screens, only when there is no other.
found="$(xcrun simctl list -j devices available | python3 -I -c '
import json, re, sys
phones = [(tuple(-int(n) for n in re.findall(r"\d+", runtime)), "Duo" in d["name"], i, d["udid"], d["name"], runtime.split(".")[-1])
          for runtime, devices in json.load(sys.stdin)["devices"].items() for i, d in enumerate(devices)
          if d["name"].startswith("iPhone") and sys.argv[1] in (d["udid"], d["name"], "")]
print(*min(phones)[3:] if phones else "")' "$simulator")"
test -n "$found" || { echo "no iPhone simulator $simulator"; exit 1; }
udid="${found%% *}"

work="$(mktemp -d)"
started=
console=
limited() { perl -e 'alarm shift; exec @ARGV' "$1" xcrun simctl "${@:2}"; } # seconds, then what to ask simctl
step() { # what it does, seconds, then what to ask simctl
  local from=$SECONDS status=0
  limited "${@:2}" > /dev/null || status=$?
  echo "$1: $((SECONDS - from)) s, load $(sysctl -n vm.loadavg)"
  [ "$status" -eq 0 ] || { echo "FAIL  $1: status $status, limit $2 s"; exit 1; }
}
finish() {
  [ -z "$console" ] || kill "$console" 2> /dev/null || true
  limited 60 terminate "$udid" "$id" > /dev/null 2>&1 || true
  limited 60 uninstall "$udid" "$id" > /dev/null 2>&1 || true
  [ -z "$started" ] || limited 60 shutdown "$udid" || true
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
echo "Iodine.CSUI.iOS $version in ${found#* }"
# dotnet publish refuses simulators; _IsPublishing is the iOS SDK's way to build one with Native AOT all the same.
# No build servers: they would keep the memory the simulator is about to need.
dotnet build "$work/app/Consumer.csproj" -c Release -r iossimulator-arm64 -p:_IsPublishing=true --disable-build-servers
app="$work/app/bin/Release/net11.0-ios/iossimulator-arm64/Consumer.app"

failures=0
check() { # what, then a command
  if "${@:2}" > /dev/null; then echo "ok    $1"; else echo "FAIL  $1"; failures=$((failures + 1)); fi
}
plist() { test "$(plutil -extract "$1" raw -o - "$app/Info.plist")" = "$2"; }
check "the app's libraries are its frameworks alone" test "$(ls "$app/Frameworks" | xargs)" = "SDL3.framework libHarfBuzzSharp.framework libaccesskit.framework libwgpu_native.framework"
check "no library of the desktop's is in the app" test -z "$(find "$app" -name '*.dylib' -o -name '*.so' -o -name '*.dll')"
for manifest in "$app" "$app/Frameworks/SDL3.framework" "$app/Frameworks/libaccesskit.framework" "$app/Frameworks/libwgpu_native.framework"; do
  check "$(basename "$manifest") says which listed functions it calls" plutil -lint "$manifest/PrivacyInfo.xcprivacy"
done
check "the signature covers them" codesign --verify --deep --strict "$app"
check "the package adds SDL's scene delegate" plist UIApplicationSceneManifest.UISceneConfigurations.UIWindowSceneSessionRoleApplication.0.UISceneDelegateClassName SDLUIKitSceneDelegate
check "an iPad opens several windows of the app" plist UIApplicationSceneManifest.UIApplicationSupportsMultipleScenes true
check "the package adds a launch screen" plutil -extract UILaunchScreen xml1 -o - "$app/Info.plist"
check "the app's own devices win" plist UIDeviceFamily 1
check "the app's own frame rate wins" plist CADisableMinimumFrameDurationOnPhone false

if ! xcrun simctl list devices booted | grep -qF "$udid"; then
  started=yes
  step "started the simulator" 120 boot "$udid"
fi
step "it is ready" 600 bootstatus "$udid"
step "installed the app" 300 install "$udid" "$app"
xcrun simctl launch --console --terminate-running-process "$udid" "$id" > "$work/app.log" 2>&1 &
console=$!
for _ in $(seq 600); do
  grep -q "consumer drew a frame" "$work/app.log" && break
  kill -0 "$console" 2> /dev/null || break
  sleep 1
done
for _ in $(seq 120); do
  kill -0 "$console" 2> /dev/null || break
  sleep 1
done
cat "$work/app.log"
check "the app started and drew a frame" grep "consumer drew a frame" "$work/app.log"
found_accesskit() { ! grep "No accessibility adapter" "$work/app.log"; }
check "a screen reader can read the window" found_accesskit
check "the app has no JIT" grep "dynamic code False" "$work/app.log"
check "a window of the app's own keeps the keyboard" grep "own window has the keyboard: True" "$work/app.log"
left() { local running; running="$(limited 120 spawn "$udid" launchctl list)" && ! grep -F "$id" <<< "$running"; }
check "the app ends when it quits" left
[ "$failures" -eq 0 ] || { echo "iPhone consumer failed: $failures check(s)"; exit 1; }
echo "iPhone consumer passed"
