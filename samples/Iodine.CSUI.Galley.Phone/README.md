# Galley for iPhone and iPad

[Galley](../Iodine.CSUI.Galley), the cook's tablet, on iPhone and iPad, where several fingers can turn as many knobs at once. This folder has only the project file, which compiles the desktop app's sources.

It needs a Mac with Xcode and the .NET workload for iOS, and wgpu built for iOS once. [Phone's README](../Iodine.CSUI.Phone#build) says how.

Build it for the simulator, then install and start it in one that is running:

```bash
dotnet build samples/Iodine.CSUI.Galley.Phone -c Release
```

```bash
xcrun simctl install booted out/bin/Iodine.CSUI.Galley.Phone/Release/net11.0-ios/iossimulator-arm64/Iodine.CSUI.Galley.Phone.app
```

```bash
xcrun simctl launch --console booted dev.iodine.csui.galley
```

[Phone.props](../Phone.props) holds what this project shares with Phone. [The other ways to build](../../docs/running.md#phone), with Native AOT and for a device, are the same for both.
