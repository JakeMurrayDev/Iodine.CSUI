#!/usr/bin/env bash
# Runs a command beside an Android emulator of its own: eng/android/with-emulator.sh <command> [arguments]
# --system prints the name of the system it runs, for sdkmanager.
#
# The emulator has no window and draws on the processor, so it needs no graphics card. It lives in a folder that goes with
# it, and the command finds it by ANDROID_SERIAL. It needs the SDK in ANDROID_HOME with that system, and on Linux /dev/kvm.
set -euo pipefail
api="${IODINE_ANDROID_API:-37.0}"
port="${IODINE_ANDROID_PORT:-5584}"
gpu="${IODINE_ANDROID_GPU:-swiftshader}"
case "$(uname -m)" in arm64 | aarch64) abi=arm64-v8a cpu=arm64 ;; *) abi=x86_64 cpu=x86_64 ;; esac
if [ "${1:?usage: with-emulator.sh <command> [arguments], or --system}" = --system ]; then
  echo "system-images;android-$api;default;$abi"
  exit
fi
sdk="${ANDROID_HOME:?Set ANDROID_HOME to the folder of the Android SDK.}"
export PATH="$sdk/platform-tools:$PATH"
export ANDROID_SERIAL="emulator-$port"

work="$(mktemp -d)"
emulator=
finish() {
  [ -z "$emulator" ] || { kill "$emulator" 2> /dev/null; wait "$emulator" 2> /dev/null; } || true
  rm -rf "$work"
}
trap finish EXIT
export ANDROID_AVD_HOME="$work/avd"
mkdir -p "$ANDROID_AVD_HOME/phone.avd"
printf 'avd.ini.encoding=UTF-8\npath=%s\ntarget=android-%s\n' "$ANDROID_AVD_HOME/phone.avd" "$api" > "$ANDROID_AVD_HOME/phone.ini"
cat > "$ANDROID_AVD_HOME/phone.avd/config.ini" <<INI
AvdId=phone
abi.type=$abi
hw.cpu.arch=$cpu
hw.cpu.ncore=4
hw.ramSize=2048
disk.dataPartition.size=4G
image.sysdir.1=system-images/android-$api/default/$abi/
tag.id=default
hw.lcd.width=720
hw.lcd.height=1600
hw.lcd.density=280
hw.gpu.enabled=yes
hw.keyboard=yes
hw.mainKeys=no
INI
"$sdk/emulator/emulator" -avd phone -port "$port" -no-window -no-audio -no-boot-anim -no-snapshot -no-metrics \
  -gpu "$gpu" -feature Vulkan,GLDirectMem > "$work/emulator.log" 2>&1 &
emulator=$!
until [ "$(adb shell getprop sys.boot_completed 2> /dev/null | tr -d '\r')" = 1 ]; do
  if [ "$SECONDS" -gt 420 ] || ! kill -0 "$emulator" 2> /dev/null; then
    echo "The emulator didn't start:" >&2
    tail -40 "$work/emulator.log" >&2
    exit 1
  fi
  sleep 2
done
echo "Android $api started after $SECONDS s."
"$@"
