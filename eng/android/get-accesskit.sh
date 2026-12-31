#!/usr/bin/env bash
# Makes src/Iodine.CSUI.Android/native/<abi>/libaccesskit.so from AccessKit's own release: eng/android/get-accesskit.sh.
#
# The result is committed, as the desktop's libraries are in src/Iodine.CSUI.Core/native/accesskit, so nobody runs this
# before a new release of accesskit-c. The archive whose checksum is below, the one the desktop's came from, has shared
# libraries for Android, but their segments are aligned to 4 KB: a phone with 16 KB pages runs them in a compatibility
# mode if at all, and Google Play wants 16 KB. So this links the release's static libraries again, for the oldest Android
# an app may run on, without their local symbols, and checks what came out before it replaces what is there.
# It needs the network and the NDK below, in $ANDROID_NDK_HOME or under $ANDROID_HOME, on macOS or Linux.
set -euo pipefail
version=0.24.0
sha256=648da01c966ad94aef91d15b3af3ffb1f988c137368608b441e3ca4e949cc186
ndk_version=27.2.12479018
api=26
page=16384
root="$(cd "$(dirname "$0")/../.." && pwd)"
out="$root/src/Iodine.CSUI.Android/native"

fail() { echo "$1" >&2; exit 1; }
sums() { if command -v shasum > /dev/null; then shasum -a 256 "$@"; else sha256sum "$@"; fi; }

case "$(uname -s)" in
  Darwin) host=darwin-x86_64 ;; # The tools in it are universal.
  Linux) host=linux-x86_64 ;;
  *) fail "This runs on macOS and Linux." ;;
esac
ndk="${ANDROID_NDK_HOME:-${ANDROID_HOME:-}/ndk/$ndk_version}"
grep -qxF "Pkg.Revision = $ndk_version" "$ndk/source.properties" 2> /dev/null \
  || fail "NDK $ndk_version isn't in $ndk. Install it, and set ANDROID_HOME or ANDROID_NDK_HOME."
tools="$ndk/toolchains/llvm/prebuilt/$host/bin"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
curl -fsSL -o "$work/accesskit-c.zip" "https://github.com/AccessKit/accesskit-c/releases/download/$version/accesskit-c-$version.zip"
echo "$sha256  $work/accesskit-c.zip" | sums -c -
unzip -q "$work/accesskit-c.zip" "accesskit-c-$version/lib/android/*" -d "$work"
printf '{ global: accesskit_*; local: *; };\n' > "$work/exports.map"

exports() { "$tools/llvm-readelf" --dyn-syms -W "$1" | awk '$7 != "UND" && $8 != "" && $8 != "Name" { sub(/@.*/, "", $8); print $8 }' | sort; }

check() { # library, the release's own, machine
  local headers dynamic needed aligns start size load_start load_size end load_end covered=
  headers="$("$tools/llvm-readelf" -hlSW "$1")"
  dynamic="$("$tools/llvm-readelf" -dW "$1")"
  grep -q "Machine: *$3\$" <<< "$headers" || fail "$1 isn't for $3."
  grep -q 'Library soname: \[libaccesskit.so\]' <<< "$dynamic" || fail "$1 isn't named libaccesskit.so."
  needed="$(sed -n 's/.*(NEEDED).*\[\(.*\)\]/\1/p' <<< "$dynamic" | sort | xargs)"
  [ "$needed" = "libc.so libdl.so" ] || fail "$1 needs $needed, and only libc.so and libdl.so are on every phone and expected."
  ! grep -q ' \.symtab ' <<< "$headers" || fail "$1 still has its local symbols."
  diff <(exports "$2" | grep '^accesskit_') <(exports "$1") > "$work/exports.diff" \
    || fail "$1 doesn't export what the release's own library does: $(cat "$work/exports.diff")"

  # Every segment starts on a page of its own, and what is made read-only once loaded ends with a page or with its segment:
  # https://developer.android.com/guide/practices/page-sizes
  aligns="$(awk '$1 == "LOAD" { print $NF }' <<< "$headers" | sort -u | xargs)"
  [ "$aligns" = "$(printf '0x%x' "$page")" ] || fail "$1 has segments aligned to $aligns, not to $page."
  read -r start size <<< "$(awk '$1 == "GNU_RELRO" { print $3, $6 }' <<< "$headers")"
  [ -n "$start" ] || fail "$1 leaves its relocations writable."
  end=$((start + size))
  while read -r load_start load_size; do
    load_end=$((load_start + load_size))
    if [ $((load_start)) -le $((start)) ] && [ "$end" -eq "$load_end" ]; then covered=yes; fi
  done <<< "$(awk '$1 == "LOAD" { print $3, $6 }' <<< "$headers")"
  [ -n "$covered" ] || [ $((end % page)) -eq 0 ] || fail "$1 has writable data on the page where its read-only relocations end."
}

library() { # folder in the release and in the app, clang's target, machine
  local release="$work/accesskit-c-$version/lib/android/$1" made="$work/made/$1/libaccesskit.so"
  mkdir -p "$(dirname "$made")"
  "$tools/$2-linux-android$api-clang" -shared -o "$made" \
    -Wl,-soname,libaccesskit.so -Wl,-z,max-page-size=$page -Wl,-z,common-page-size=$page \
    -Wl,--version-script="$work/exports.map" -Wl,--no-undefined -Wl,--gc-sections -Wl,--strip-all -Wl,--build-id=sha1 \
    -Wl,--whole-archive "$release/static/libaccesskit.a" -Wl,--no-whole-archive
  check "$made" "$release/shared/libaccesskit.so" "$3"
  echo "$1: $(exports "$made" | wc -l | xargs) functions, $(wc -c < "$made" | xargs) bytes, aligned to $page, checked."
}

library arm64-v8a aarch64 AArch64
library x86_64 x86_64 'Advanced Micro Devices X86-64'
for abi in arm64-v8a x86_64; do
  mkdir -p "$out/$abi"
  install -m 644 "$work/made/$abi/libaccesskit.so" "$out/$abi/libaccesskit.so"
done
(cd "$out" && sums arm64-v8a/libaccesskit.so x86_64/libaccesskit.so)
