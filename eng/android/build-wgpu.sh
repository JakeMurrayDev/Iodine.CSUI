#!/usr/bin/env bash
# Builds wgpu-native for Android into out/android, as arm64-v8a/libwgpu_native.so, x86_64/libwgpu_native.so (for the
# emulator on a PC) and wgpu-licenses.txt: eng/android/build-wgpu.sh [wgpu-native checkout], or
# eng/android/build-wgpu.sh --check to look over the ones already there.
#
# The commit is the one the iOS library is built from, for the reason eng/ios/build-wgpu.sh gives. The check at the end
# compares the functions with the desktop package's, and looks at what Android asks of a library: 16 KB pages, which
# Google Play demands, a name of its own, and nothing linked that a phone doesn't have.
# It runs on macOS and Linux and needs the NDK, Python, a Rust with the targets aarch64-linux-android and
# x86_64-linux-android, a restored solution, and libclang, which the Mac's NDK leaves out: Xcode's or its command line
# tools' is found on a Mac, and the package libclang1-18 to -21 has it on Linux.
set -euo pipefail
commit=a1ede115d0d669b88b34447e58752335cb882e61
api=26
root="$(cd "$(dirname "$0")/../.." && pwd)"
out="$root/out/android"

ndk="${ANDROID_NDK_HOME:-}"
if [ -z "$ndk" ] && [ -d "${ANDROID_HOME:-}/ndk" ]; then
  ndk="$ANDROID_HOME/ndk/$(ls "$ANDROID_HOME/ndk" | sort -V | tail -1)"
fi
# Google names the Mac's tools x86_64, but they are for Apple silicon as well.
case "$(uname -s)" in Darwin) host=darwin-x86_64 ;; *) host=linux-x86_64 ;; esac
tools="$ndk/toolchains/llvm/prebuilt/$host"
[ -x "$tools/bin/llvm-nm" ] || { echo "Set ANDROID_NDK_HOME to an NDK, or ANDROID_HOME to an SDK that has one: no $tools." >&2; exit 1; }

exports() { # none at all means the library couldn't be read, and two of those would compare as equal
  "$tools/bin/llvm-nm" -D --defined-only "$1" | grep -oE 'wgpu[A-Z][A-Za-z0-9]*' | sort -u || { echo "llvm-nm found no wgpu functions in $1" >&2; return 1; }
}
check() {
  local silk desktop abi library elf theirs ours
  silk="$(sed -n 's/.*"Silk.NET.WebGPU.Native.WGPU" Version="\([^"]*\)".*/\1/p' "$root/Directory.Packages.props")"
  desktop="${NUGET_PACKAGES:-$HOME/.nuget/packages}/silk.net.webgpu.native.wgpu/$silk/runtimes/linux-x64/native/libwgpu_native.so"
  [ -f "$desktop" ] || { echo "Restore the solution first: $desktop isn't there to compare with." >&2; exit 1; }
  for abi in arm64-v8a x86_64; do
    library="$out/$abi/libwgpu_native.so"
    [ -f "$library" ] || { echo "Build it first: $library isn't there." >&2; exit 1; }
    theirs="$(exports "$desktop")"
    ours="$(exports "$library")"
    diff <(echo "$theirs") <(echo "$ours") \
      || { echo "The $abi library exports other functions than the desktop one: find the commit Silk.NET $silk was built from." >&2; exit 1; }
    elf="$("$tools/bin/llvm-readelf" --program-headers --dynamic --wide "$library")"
    awk '$1 == "LOAD" { n++; if ($NF != "0x4000") bad = 1 } END { exit bad || !n }' <<< "$elf" \
      || { echo "The $abi library isn't laid out for 16 KB pages." >&2; exit 1; }
    grep -qF 'soname: [libwgpu_native.so]' <<< "$elf" || { echo "The $abi library has no SONAME, or another." >&2; exit 1; }
    ! grep NEEDED <<< "$elf" | grep -vE '\[lib(c|dl|m|log|android)\.so\]' \
      || { echo "The $abi library needs the libraries above, which Android doesn't have or doesn't let an app use." >&2; exit 1; }
  done
  echo "wgpu for Android exports what Silk.NET $silk's desktop library does, for 16 KB pages."
}
if [ "${1:-}" = "--check" ]; then
  check
  exit
fi

# wgpu-native's old bindgen gets empty structs from the newest libclang, so of those installed one it knows is taken.
if [ "$(uname -s)" != Darwin ] && [ -z "${LIBCLANG_PATH:-}" ]; then
  for version in 21 20 19 18; do
    if compgen -G "/usr/lib/llvm-$version/lib/libclang*.so*" > /dev/null; then
      export LIBCLANG_PATH="/usr/lib/llvm-$version/lib"
      break
    fi
  done
  [ -n "${LIBCLANG_PATH:-}" ] || { echo "Install libclang1-21, or an older one down to 18." >&2; exit 1; }
fi

source="${1:-$out/wgpu-native}"
# As on iOS: a phone downloads this.
export CARGO_PROFILE_RELEASE_LTO=fat CARGO_PROFILE_RELEASE_CODEGEN_UNITS=1
features=wgsl
[ -d "$source" ] || git clone https://github.com/gfx-rs/wgpu-native "$source"
git -C "$source" checkout -q "$commit"
git -C "$source" submodule update -q --init ffi/webgpu-headers
# wgpu-native has no feature that leaves OpenGL ES out: its manifest turns it on for every Unix but Apple's, beside
# Vulkan, and its build script says so to the code. The framework asks for Vulkan alone, so both are changed for the
# build and put back after it. So is what an instance is made with by default: wgpu hides a driver that names no
# conformance test it passed, as the emulator's do up to Android 11, and has a flag against it that wgpu-native
# doesn't offer. A phone has one driver, and an app that may draw wrong is better than one that can't start.
# wgpu itself is as it was.
restore() { git -C "$source" checkout -q "$commit" -- Cargo.toml build.rs src/conv.rs; }
restore
trap restore EXIT
git -C "$source" apply - <<'PATCH'
--- a/Cargo.toml
+++ b/Cargo.toml
@@ -115,4 +115,4 @@
 # We want the wgpu-core GLES backend on Unix (but not macOS, iOS).
-[target.'cfg(all(unix, not(target_os = "ios"), not(target_os = "macos")))'.dependencies.wgc]
+[target.'cfg(all(unix, not(target_os = "ios"), not(target_os = "macos"), not(target_os = "android")))'.dependencies.wgc]
 workspace = true
 features = ["gles"]
--- a/build.rs
+++ b/build.rs
@@ -14,3 +14,3 @@
         vulkan: { any(windows, unix_wo_apple, feature = "vulkan-portability") },
-        gles: { any(windows, unix_wo_apple, feature = "angle") },
+        gles: { any(windows, all(unix_wo_apple, not(target_os = "android")), feature = "angle") },
     }
--- a/src/conv.rs
+++ b/src/conv.rs
@@ -299,3 +299,6 @@
     } else {
-        wgt::InstanceDescriptor::default()
+        wgt::InstanceDescriptor {
+            flags: wgt::InstanceFlags::default() | wgt::InstanceFlags::ALLOW_UNDERLYING_NONCOMPLIANT_ADAPTER,
+            ..Default::default()
+        }
     }
PATCH

library() { # rust target, Android's name for it
  local linker="CARGO_TARGET_$(tr a-z- A-Z_ <<< "$1")_LINKER"
  (cd "$source" && env "$linker=$tools/bin/$1$api-clang" \
    RUSTFLAGS="-Clink-arg=-Wl,-soname,libwgpu_native.so -Clink-arg=-Wl,-z,max-page-size=16384" \
    CLANG_PATH="$tools/bin/clang" "BINDGEN_EXTRA_CLANG_ARGS_${1//-/_}=--target=$1$api --sysroot=$tools/sysroot" \
    cargo rustc --release --locked --lib --crate-type cdylib --target "$1" --no-default-features --features "$features")
  mkdir -p "$out/$2"
  # The one in the checkout keeps its symbols, to read a crash with.
  "$tools/bin/llvm-strip" --strip-unneeded -o "$out/$2/libwgpu_native.so" "$source/target/$1/release/libwgpu_native.so"
}

library aarch64-linux-android arm64-v8a
library x86_64-linux-android x86_64
python3 -I "$root/eng/ios/crate-licenses.py" "$source" aarch64-linux-android "$features" "$out/wgpu-licenses.txt"
check
