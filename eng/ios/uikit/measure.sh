#!/bin/bash
# Shows a page of UIKit's own controls in a simulator, takes its picture at 3 pixels a point and writes what it is made of.
#
#   eng/ios/uikit/measure.sh UDID OUT build                              compiles and installs the app
#   eng/ios/uikit/measure.sh UDID OUT buttons [-dark 1] [-size XXXL]     OUT/buttons-light-L.png and .txt
#   eng/ios/uikit/measure.sh UDID OUT toggle -motion toggle              only the .txt, which says what moved
#
# The arguments after the page: -dark 1, -size XS…XXXL or AX1…AX5, -contrast 1, -elevated 1, -rtl 1, -landscape 1, -on grouped or
# picture, -only NAME, -motion NAME (tokens for the colours and text styles), -wait SECONDS.
# Then draw the skin's specimens beside it:
#   dotnet run --project samples/Iodine.CSUI.Playground -- --beside-uikit OUT
set -euo pipefail
device="${1:?a simulator}"; out="${2:?a folder}"; page="${3:?a page}"; shift 3
here="$(cd "$(dirname "$0")" && pwd)"; id=dev.iodine.uikit-specimens
mkdir -p "$out"
if [ "$page" = build ]; then
  app="$out/UIKitSpecimens.app"; mkdir -p "$app"
  xcrun -sdk iphonesimulator clang -target arm64-apple-ios26.0-simulator -fobjc-arc -O1 -Wno-unguarded-availability-new \
    -framework UIKit -framework QuartzCore -framework CoreText -framework CoreGraphics -framework Foundation "$here"/*.m -o "$app/UIKitSpecimens"
  cp "$here/Info.plist" "$app/"
  codesign -s - -f "$app" 2>/dev/null
  xcrun simctl install "$device" "$app"
  exit
fi
look=light; size=L; more=""; motion=""; args=("$@")
while [ $# -gt 0 ]; do
  case "$1" in
    -dark) [ "$2" = 1 ] && look=dark ;; -size) size="$2" ;; -motion) motion="$2" ;;
    -contrast|-elevated|-rtl|-landscape) [ "$2" = 1 ] && more="$more-${1#-}" ;; -on) more="$more-$2" ;;
  esac; shift 2
done
name="$page-$look-$size$more${motion:+-$motion}"
files="$(xcrun simctl get_app_container "$device" $id data)/Documents"; rm -f "$files/done" "$files/said.txt"
xcrun simctl terminate "$device" $id >/dev/null 2>&1 || true
xcrun simctl launch "$device" $id -page "$page" ${args[@]+"${args[@]}"} >/dev/null
for _ in $(seq 1 150); do [ -f "$files/done" ] && break; sleep 0.1; done
cp "$files/said.txt" "$out/$name.txt"
if [ -z "$motion" ]; then xcrun simctl io "$device" screenshot --type=png "$out/$name.png" >/dev/null 2>&1; fi
echo "$name"
