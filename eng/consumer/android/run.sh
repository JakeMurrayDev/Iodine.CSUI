#!/usr/bin/env bash
# Builds an Android app from the packages alone, as someone outside the repository would, and starts it on a device:
# eng/consumer/android/run.sh <feed folder> [device|none] [extra source]
#
# Like eng/consumer/run.sh: the app is copied out of the repository, restores from the feed (and its dependencies from
# nuget.org, or the extra source) into a folder of its own, and is built with Native AOT for both processors. check-apk.py
# looks inside it. Then it must start, say that it drew a frame, let the screen turn off by itself, hear that it goes away and
# comes back, open a link, turn without starting again, and stay alive behind the home screen when the person goes back.
# The device is what `adb devices` calls it: a phone, or an emulator that runs already. Without one it is the only one there
# is. "none" stops after the build. It needs the .NET Android workload, a JDK and the Android SDK, whose adb is on the path
# or in ANDROID_HOME.
set -euo pipefail
export LC_ALL=C
usage="usage: run.sh <feed> [device|none] [extra source]"
feed="$(cd "${1:?$usage}" && pwd)"
device="${2:-}"
extra="${3:-https://api.nuget.org/v3/index.json}"
here="$(cd "$(dirname "$0")" && pwd)"
id=dev.iodine.csui.consumer
version="$(ls "$feed" | sed -nE 's/^Iodine\.CSUI\.Android\.([0-9].*)\.nupkg$/\1/p' | head -1)"
test -n "$version" || { echo "no Iodine.CSUI.Android package in $feed"; exit 1; }
tool="$(command -v adb || echo "${ANDROID_HOME:-}/platform-tools/adb")"
[ -z "$device" ] || export ANDROID_SERIAL="$device"

work="$(mktemp -d)"
installed=
limited() { perl -e 'alarm shift; exec @ARGV' "$1" "$tool" "${@:2}"; } # seconds, then what to ask adb
finish() {
  [ -z "$installed" ] || limited 30 uninstall "$id" > /dev/null 2>&1 || true
  rm -rf "$work"
}
trap finish EXIT
export NUGET_PACKAGES="$work/packages"
mkdir "$work/app"
sed "s/@VERSION@/$version/" "$here/Consumer.csproj.in" > "$work/app/Consumer.csproj"
cp "$here/Program.cs" "$work/app/"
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
echo "Iodine.CSUI.Android $version"
dotnet build "$work/app/Consumer.csproj" -c Release --disable-build-servers
app="$work/app/bin/Release/net11.0-android37.0/$id-Signed.apk"
python3 -I "$here/check-apk.py" "$app"
echo "ok    its libraries are the framework's and its own"
[ "$device" != none ] || exit 0

failures=0
ours='^[A-Z]/(NativeAot|Iodine|AndroidRuntime|DEBUG|vulkan)|^F/' # what the app and the system say of it
check() { # what, then a command
  if "${@:2}" > /dev/null; then echo "ok    $1"; else echo "FAIL  $1"; failures=$((failures + 1)); fi
}
log() { limited 30 logcat -d -v brief; }
said() { # the seconds to wait at most, then what the app is to say
  local until=$((SECONDS + $1))
  while [ "$SECONDS" -lt "$until" ]; do
    if grep -qF "$2" <<< "$(log)"; then return 0; fi
    sleep 1
  done
  return 1
}
process() { limited 30 shell pidof "$id" | tr -d '\r'; }
start() { limited 60 shell am start -n "$id/.MainActivity" "$@" > /dev/null; }

limited 300 install -r "$app" > /dev/null
installed=yes
limited 30 logcat -c
start
check "it draws a frame" said 120 "consumer drew a frame"
grep -F "consumer drew a frame" <<< "$(log)" || { log | grep -E "$ours" | tail -40; }
check "it has no JIT" said 1 "dynamic code False"
found_accesskit() { ! grep -F "No accessibility adapter" <<< "$(log)"; }
check "a screen reader can read the window" found_accesskit
lets_sleep() { local held; held="$(limited 30 shell dumpsys window | grep -F mHoldScreenWindow=)" && ! grep -F "$id" <<< "$held"; }
check "the screen may turn off by itself" lets_sleep
began="$(process)"
limited 30 shell input keyevent HOME
check "it hears that it goes away" said 60 "consumer is Background"
start -a android.intent.action.VIEW -d consumer://back
check "it hears that it comes back" said 60 "consumer is Active"
check "it opens a link" said 60 "consumer opened consumer://back"
for turn in 1 0; do
  limited 30 shell "settings put system accelerometer_rotation 0; settings put system user_rotation $turn"
  sleep 2
done
limited 30 shell input keyevent BACK
sleep 3
same() { [ -n "$began" ] && [ "$(process)" = "$began" ]; }
check "it is still the same process, turned twice and left" same
[ "$failures" -eq 0 ] || { log | grep -E "$ours" | tail -60; echo "Android consumer failed: $failures check(s)"; exit 1; }
echo "Android consumer passed"
