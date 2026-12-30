#!/usr/bin/env bash
# Makes src/Iodine.CSUI.iOS/native/libaccesskit.xcframework from AccessKit's own release: eng/ios/get-accesskit.sh.
#
# The result is committed, as the desktop's libraries are in src/Iodine.CSUI.Core/native/accesskit, so nobody runs this
# before a new release of accesskit-c. It takes the libraries for the iPhone and the simulator out of the archive whose
# checksum is below, the archive the desktop's came from, and makes them what an app can carry: frameworks with an
# identifier, a privacy manifest and one minimum iOS, without their local symbols, which halves them. The device's
# library says iOS 10 and the App Store wants the library and the Info.plist to name the same version.
# It needs Xcode and the network.
set -euo pipefail
version=0.24.0
sha256=648da01c966ad94aef91d15b3af3ffb1f988c137368608b441e3ca4e949cc186
minimum=15.0
root="$(cd "$(dirname "$0")/../.." && pwd)"
out="$root/src/Iodine.CSUI.iOS/native/libaccesskit.xcframework"
export DEVELOPER_DIR="${DEVELOPER_DIR:-/Applications/Xcode.app/Contents/Developer}"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
curl -fsSL -o "$work/accesskit-c.zip" "https://github.com/AccessKit/accesskit-c/releases/download/$version/accesskit-c-$version.zip"
echo "$sha256  $work/accesskit-c.zip" | shasum -a 256 -c -
unzip -q "$work/accesskit-c.zip" "accesskit-c-$version/lib/ios*" -d "$work"
frameworks=()

framework() { # folder in the release, SDK, vtool's platform, platform name
  local f="$work/$2/libaccesskit.framework" sdk
  sdk="$(xcrun --sdk "$2" --show-sdk-version)"
  mkdir -p "$f"
  xcrun vtool -set-build-version "$3" "$minimum" "$sdk" -replace -output "$f/libaccesskit" "$work/accesskit-c-$version/lib/$1/arm64/shared/libaccesskit.dylib"
  xcrun strip -x "$f/libaccesskit"
  xcrun install_name_tool -id @rpath/libaccesskit.framework/libaccesskit "$f/libaccesskit"
  cat > "$f/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>libaccesskit</string>
<key>CFBundleIdentifier</key><string>dev.iodine.accesskit</string>
<key>CFBundleName</key><string>AccessKit</string>
<key>CFBundlePackageType</key><string>FMWK</string>
<key>CFBundleShortVersionString</key><string>$version</string>
<key>CFBundleVersion</key><string>1</string>
<key>CFBundleSupportedPlatforms</key><array><string>$4</string></array>
<key>MinimumOSVersion</key><string>$minimum</string>
</dict></plist>
PLIST
  cp "$root/src/Iodine.CSUI.iOS/privacy/accesskit.xcprivacy" "$f/PrivacyInfo.xcprivacy"
  codesign --force --sign - "$f"
  frameworks+=(-framework "$f")
}

framework ios iphoneos ios iPhoneOS
framework ios-simulator iphonesimulator iossim iPhoneSimulator
rm -rf "$out"
mkdir -p "$(dirname "$out")"
xcodebuild -create-xcframework "${frameworks[@]}" -output "$out"
find "$out" -name libaccesskit -exec shasum -a 256 {} +
