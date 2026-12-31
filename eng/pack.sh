#!/usr/bin/env bash
# Packs every package eng/packages.txt lists into a folder: eng/pack.sh <feed folder> [--this-os].
#
# A package carries every platform's native libraries, so the pack restores HarfBuzz for all three OSes
# (IodineAllNatives=true). --this-os packs only the build machine's, for a quick local check of the chain;
# such packages are not for anyone else.
# Iodine.CSUI.iOS carries wgpu for iOS, which only a Mac can build: run eng/ios/build-wgpu.sh first, or copy out/ios from
# a Mac that did, as CI does. Without it the pack stops; --this-os leaves the package out and says so.
# Iodine.CSUI.Android is a library only the .NET Android workload can build, with wgpu from eng/android/build-wgpu.sh. A
# package of it in out/android/package, which CI's own job for it leaves, is taken as it is. Otherwise it is packed here, and
# --this-os leaves it out if out/android has no wgpu.
set -euo pipefail
feed="${1:?usage: eng/pack.sh <feed folder> [--this-os]}"
natives=(-p:IodineAllNatives=true)
if [ "${2:-}" = "--this-os" ]; then
  natives=(-p:IodinePackThisOS=true)
fi
root="$(cd "$(dirname "$0")/.." && pwd)"
mkdir -p "$feed"
for package in $(cat "$root/eng/packages.txt"); do
  if [ "$package" = Iodine.CSUI.iOS ] && [ "${2:-}" = "--this-os" ] && [ ! -d "$root/out/ios/libwgpu_native.xcframework" ]; then
    echo "Left out $package: out/ios has no wgpu for iOS."
    continue
  fi
  if [ "$package" = Iodine.CSUI.Android ]; then
    if compgen -G "$root/out/android/package/$package.*.nupkg" > /dev/null; then
      cp "$root/out/android/package/$package."* "$feed"
      continue
    elif [ "${2:-}" = "--this-os" ] && [ ! -d "$root/out/android/arm64-v8a" ]; then
      echo "Left out $package: out/android has no wgpu for Android."
      continue
    fi
  fi
  project="$root/src/$package"
  [ -d "$project" ] || project="$root/templates/$package"
  dotnet pack "$project" -c Release -o "$feed" "${natives[@]}"
done
ls -la "$feed"
