#!/usr/bin/env bash
# Makes src/Iodine.CSUI.Core/native/accesskit/LICENSES.txt, the notices of every crate in the AccessKit libraries the
# packages carry: eng/accesskit-licenses.sh.
#
# The result is committed, as the libraries are, so nobody runs this before a new release of accesskit-c. A policy test fails
# when a library has a crate in it that the file doesn't name. It builds nothing: cargo gets the sources the release's own
# lock file names, for each system the packages carry a library for. It needs the network and Rust.
set -euo pipefail
version=0.24.0
sha256=1baceb14b3f99f06f6212e8138d96af1f5e1c1a0baf862cb074a76efcc8c03c8
targets=x86_64-unknown-linux-gnu,aarch64-apple-darwin,x86_64-apple-darwin,x86_64-pc-windows-msvc,aarch64-pc-windows-msvc
targets+=,aarch64-apple-ios,aarch64-apple-ios-sim,aarch64-linux-android,x86_64-linux-android
root="$(cd "$(dirname "$0")/.." && pwd)"
sums() { if command -v shasum > /dev/null; then shasum -a 256 "$@"; else sha256sum "$@"; fi; }

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
curl -fsSL -o "$work/accesskit-c.tar.gz" "https://github.com/AccessKit/accesskit-c/archive/refs/tags/$version.tar.gz"
echo "$sha256  $work/accesskit-c.tar.gz" | sums -c -
tar -xzf "$work/accesskit-c.tar.gz" -C "$work"
rm "$work/accesskit-c-$version/COPYING.LIB" # Its README: this covers the Meson files that can build it, not the library.
python3 -I "$root/eng/ios/crate-licenses.py" "$work/accesskit-c-$version" "$targets" "" \
  "$root/src/Iodine.CSUI.Core/native/accesskit/LICENSES.txt" accesskit-c libaccesskit
