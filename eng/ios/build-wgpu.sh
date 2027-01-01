#!/usr/bin/env bash
# Builds wgpu-native for iOS into out/ios, as libwgpu_native.xcframework and wgpu-licenses.txt, which src/Iodine.CSUI.iOS
# packs and the iPhone samples link: eng/ios/build-wgpu.sh [wgpu-native checkout], or eng/ios/build-wgpu.sh --check to
# compare the one already there with the desktop's, which Linux can do too.
#
# Silk.NET's package carries wgpu for the desktop only, and wgpu-native has published iOS builds only since a version
# whose API Silk.NET's bindings don't match. This builds the commit the desktop package was built from: between
# releases, with wgpu 0.19.4 and a newer webgpu.h than the tag v0.19.4.1, whose structs have other layouts. Silk.NET
# doesn't record the commit, so it was found by the header's structs and the functions the library exports, and this
# script ends by comparing those functions with the desktop package's.
# It needs Xcode, Python, a Rust with the targets aarch64-apple-ios and aarch64-apple-ios-sim, and a restored solution.
set -euo pipefail
commit=a1ede115d0d669b88b34447e58752335cb882e61
version=0.19.4.1
root="$(cd "$(dirname "$0")/../.." && pwd)"
out="$root/out/ios"

exports() { # nm, library: none at all means it couldn't be read, and two of those would compare as equal
  "$1" -gU "$2" | grep -oE 'wgpu[A-Z][A-Za-z0-9]*' | sort -u || { echo "$1 found no wgpu functions in $2" >&2; return 1; }
}
check() {
  local silk desktop nm=nm theirs ours
  if [ "$(uname)" != Darwin ]; then # where nm can't read a Mac's libraries and LLVM's can, as llvm-nm or llvm-nm-21
    nm="$(compgen -c llvm-nm | sort -V | tail -1 || true)"
    [ -n "$nm" ] || { echo "Comparing needs LLVM's nm, and there is no llvm-nm here." >&2; exit 1; }
  fi
  silk="$(sed -n 's/.*"Silk.NET.WebGPU.Native.WGPU" Version="\([^"]*\)".*/\1/p' "$root/Directory.Packages.props")"
  desktop="${NUGET_PACKAGES:-$HOME/.nuget/packages}/silk.net.webgpu.native.wgpu/$silk/runtimes/osx-arm64/native/libwgpu_native.dylib"
  [ -f "$desktop" ] || { echo "Restore the solution first: $desktop isn't there to compare with." >&2; exit 1; }
  theirs="$(exports "$nm" "$desktop")"
  ours="$(exports "$nm" "$out/libwgpu_native.xcframework/ios-arm64/libwgpu_native.framework/libwgpu_native")"
  diff <(echo "$theirs") <(echo "$ours") \
    || { echo "The iOS library exports other functions than the desktop one: find the commit Silk.NET $silk was built from." >&2; exit 1; }
  echo "wgpu for iOS exports what Silk.NET $silk's desktop library does."
}
if [ "${1:-}" = "--check" ]; then
  check
  exit
fi

source="${1:-$out/wgpu-native}"
# A phone downloads this, so the crates are optimized as one and the readers of GLSL and SPIR-V stay out: the framework's
# shaders are WGSL. That is a third off, 3.9 MB to 2.5 in an app.
export CARGO_PROFILE_RELEASE_LTO=fat CARGO_PROFILE_RELEASE_CODEGEN_UNITS=1
features=wgsl,metal
export DEVELOPER_DIR="${DEVELOPER_DIR:-/Applications/Xcode.app/Contents/Developer}"
export IPHONEOS_DEPLOYMENT_TARGET=15.0
[ -d "$source" ] || git clone https://github.com/gfx-rs/wgpu-native "$source"
git -C "$source" checkout -q "$commit"
git -C "$source" submodule update -q --init
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
frameworks=()

framework() { # rust target, SDK, clang target, platform name
  local sdk; sdk="$(xcrun --sdk "$2" --show-sdk-path)"
  (cd "$source" && env "BINDGEN_EXTRA_CLANG_ARGS_${1//-/_}=--target=$3 -isysroot $sdk" cargo build --release --locked --target "$1" --no-default-features --features "$features")
  local f="$work/$2/libwgpu_native.framework"
  mkdir -p "$f"
  cp "$source/target/$1/release/libwgpu_native.dylib" "$f/libwgpu_native"
  install_name_tool -id @rpath/libwgpu_native.framework/libwgpu_native "$f/libwgpu_native"
  cat > "$f/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>libwgpu_native</string>
<key>CFBundleIdentifier</key><string>dev.iodine.wgpu-native</string>
<key>CFBundleName</key><string>wgpu-native</string>
<key>CFBundlePackageType</key><string>FMWK</string>
<key>CFBundleShortVersionString</key><string>$version</string>
<key>CFBundleVersion</key><string>1</string>
<key>CFBundleSupportedPlatforms</key><array><string>$4</string></array>
<key>MinimumOSVersion</key><string>$IPHONEOS_DEPLOYMENT_TARGET</string>
</dict></plist>
PLIST
  cp "$root/src/Iodine.CSUI.iOS/privacy/wgpu_native.xcprivacy" "$f/PrivacyInfo.xcprivacy"
  codesign --force --sign - "$f"
  frameworks+=(-framework "$f")
}

framework aarch64-apple-ios iphoneos arm64-apple-ios15.0 iPhoneOS
framework aarch64-apple-ios-sim iphonesimulator arm64-apple-ios15.0-simulator iPhoneSimulator
rm -rf "$out/libwgpu_native.xcframework"
mkdir -p "$out"
xcodebuild -create-xcframework "${frameworks[@]}" -output "$out/libwgpu_native.xcframework"
python3 -I "$root/eng/ios/crate-licenses.py" "$source" aarch64-apple-ios "$features" "$out/wgpu-licenses.txt"
check
