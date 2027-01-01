# AccessKit native libraries

The shared libraries of [accesskit-c](https://github.com/AccessKit/accesskit-c) 0.24.0, from its release asset
`accesskit-c-0.24.0.zip` (published 2026-12-06, SHA-256
`648da01c966ad94aef91d15b3af3ffb1f988c137368608b441e3ca4e949cc186`). The macOS and Windows files are unchanged.

| folder | file in the release |
|---|---|
| `osx-arm64` | `lib/macos/arm64/shared/libaccesskit.dylib` |
| `osx-x64` | `lib/macos/x86_64/shared/libaccesskit.dylib` |
| `win-x64` | `lib/windows/x86_64/msvc/shared/accesskit.dll` |
| `win-arm64` | `lib/windows/arm64/msvc/shared/accesskit.dll` |
| `linux-x64` | `lib/linux/x86_64/shared/libaccesskit.so` |

The Linux library is stripped of debug information using GNU binutils 2.47
(`strip --strip-unneeded -o linux-x64/libaccesskit.so lib/linux/x86_64/shared/libaccesskit.so`).
The stripped file has SHA-256 `414fd98f1c489a207c96702fffcfeee8dcc784c6cb52f5bf81f4392406b4d45b`.
Every checkout includes the same file. The release has no Linux Arm64 build, so
`linux-arm64` runs without an adapter.

The package puts each folder's library in `runtimes/<folder>/native/`, and these licence files in `licenses/accesskit/`.

The libraries for iPhone and iPad come from the same archive, `lib/ios/arm64` and `lib/ios-simulator/arm64`, but not
into this folder: an iOS app takes frameworks, and the package `Iodine.CSUI.iOS` carries them. They are in
`src/Iodine.CSUI.iOS/native/libaccesskit.xcframework`, made by `eng/ios/get-accesskit.sh`, which checks the archive
against the SHA-256 above, sets the minimum iOS to 15.0 and strips the local symbols.

The libraries for Android come from the same archive too, and aren't in this folder either. They are in
`src/Iodine.CSUI.Android/native`, made by `eng/android/get-accesskit.sh`:

| file | linked from, in the release | SHA-256 |
|---|---|---|
| `arm64-v8a/libaccesskit.so` | `lib/android/arm64-v8a/static/libaccesskit.a` | `2bcb4018a38dc4bae6c7e90e38a08246fb861d46a8fa87252dfd2f9f3e68d10f` |
| `x86_64/libaccesskit.so` | `lib/android/x86_64/static/libaccesskit.a` | `8b1f8c55776992e95643fbba978861b4df3392e33599a534702920f09b85df48` |

The release's own shared libraries for Android have segments aligned to 4 KB, and
[Google Play wants 16 KB](https://developer.android.com/guide/practices/page-sizes). The script checks the archive
against the SHA-256 above and links the static libraries again with NDK 27.2.12479018, for Android 8 (API 26) and
later, without their local symbols. It then checks that each one is aligned, needs only `libc.so` and `libdl.so`, and
exports the 451 functions the release's own does. Exporting only the 58 that the framework needs would save 0.1 MB of
0.6, or 38 KB compressed, and every new call would mean linking again.

Linking adds LLVM's libunwind from the NDK, under Apache-2.0 with the LLVM exception.

AccessKit is licensed under MIT or Apache-2.0, with parts derived from Chromium (`LICENSE.chromium`). Each library also
holds other Rust crates, and some are under MIT alone, which wants its notice passed on: zbus on Linux, objc2 on macOS and
iOS, combine on Android. `LICENSES.txt` has the licences of every crate in any of these libraries. `eng/accesskit-licenses.sh`
makes it from the release's own source, and a policy test fails when a library names a crate the file doesn't. So run the
script, with the new version and SHA-256 in it, whenever the libraries change.

The release's source also has the LGPL's text, `COPYING.LIB`. It covers the Meson files that can build AccessKit, not the
library, so it isn't here.
