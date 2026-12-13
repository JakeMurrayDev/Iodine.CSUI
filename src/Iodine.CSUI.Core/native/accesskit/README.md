# AccessKit native libraries

The shared libraries of [accesskit-c](https://github.com/AccessKit/accesskit-c) 0.24.0, from its release asset
`accesskit-c-0.24.0.zip` (published 2026-12-06, SHA-256
`648da01c966ad94aef91d15b3af3ffb1f988c137368608b441e3ca4e949cc186`), unchanged:

| folder | file in the release |
|---|---|
| `osx-arm64` | `lib/macos/arm64/shared/libaccesskit.dylib` |
| `osx-x64` | `lib/macos/x86_64/shared/libaccesskit.dylib` |
| `win-x64` | `lib/windows/x86_64/msvc/shared/accesskit.dll` |
| `win-arm64` | `lib/windows/arm64/msvc/shared/accesskit.dll` |

Linux is not here yet: the release's `libaccesskit.so` is built with debug information (23.6 MB) and needs
stripping on a Linux machine first. Without it a window runs with no accessibility adapter. CI's Linux job downloads
the same release, checks the hash above, strips `lib/linux/x86_64/shared/libaccesskit.so` with `strip --strip-unneeded`
into `linux-x64` here for its own run, and uploads it as the `accesskit-linux` artifact, which is what would be
committed. CI's AOT job does the same before it packs, so the package it checks carries Linux's library; a package
packed anywhere else has none until the stripped library is committed. The release has no 64-bit Arm build for Linux,
so `linux-arm64` stays without an adapter.

The package puts each folder's library in `runtimes/<folder>/native/`, and these licence files in `licenses/accesskit/`.

AccessKit is licensed under MIT or Apache-2.0, with parts derived from Chromium (`LICENSE.chromium`).
