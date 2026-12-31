#!/usr/bin/env bash
# Adds what building for Android needs to a machine that has .NET, a JDK and Google's command line tools, as GitHub's
# runners do: eng/android/get-tools.sh [--emulator]
#
# It installs the .NET Android workload, and into the SDK in ANDROID_HOME the platform the library is built for, the build
# tools, adb and the NDK. --emulator adds the emulator and the system it runs, for this machine's processor.
# Google's licence is the machine owner's to accept: where it isn't, sdkmanager asks, and this script answers nothing.
# In a GitHub job the later steps find the JDK and the NDK by JAVA_HOME and ANDROID_NDK_HOME.
set -euo pipefail
ndk=27.2.12479018
sdk="${ANDROID_HOME:?Set ANDROID_HOME to the folder of the Android SDK.}"
# The workload's tools want this JDK, and the runners' own is older.
jdk="${JAVA_HOME_21_X64:-${JAVA_HOME:?Set JAVA_HOME to a JDK 21.}}"
export JAVA_HOME="$jdk"
manager="$(command -v sdkmanager || ls "$sdk"/cmdline-tools/*/bin/sdkmanager 2> /dev/null | sort -V | tail -1)"
[ -n "$manager" ] || { echo "No sdkmanager: install Google's command line tools into $sdk." >&2; exit 1; }

wanted=("platforms;android-37.0" "build-tools;37.0.0" platform-tools "ndk;$ndk")
if [ "${1:-}" = --emulator ]; then
  wanted+=(emulator "$("$(dirname "$0")/with-emulator.sh" --system)")
fi
missing=()
for package in "${wanted[@]}"; do
  [ -d "$sdk/${package//;//}" ] || missing+=("$package")
done
[ "${#missing[@]}" -eq 0 ] || "$manager" --sdk_root="$sdk" "${missing[@]}" < /dev/null
for package in "${wanted[@]}"; do
  [ -d "$sdk/${package//;//}" ] || { echo "$package didn't get into $sdk." >&2; exit 1; }
done
dotnet workload install android --version 11.0.101.2
if [ -n "${GITHUB_ENV:-}" ]; then
  { echo "JAVA_HOME=$jdk"; echo "ANDROID_NDK_HOME=$sdk/ndk/$ndk"; } >> "$GITHUB_ENV"
fi
