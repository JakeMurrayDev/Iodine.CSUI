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

AccessKit is licensed under MIT or Apache-2.0, with parts derived from Chromium (`LICENSE.chromium`).
