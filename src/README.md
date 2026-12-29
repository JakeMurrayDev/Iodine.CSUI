# Iodine.CSUI

Build a desktop UI in C# with signals, GPU rendering and Native AOT. Use the .NET 11 SDK for apps targeting .NET 10 or 11. Keep the Iodine.CSUI packages on the same version.

| Package | Use |
| --- | --- |
| Iodine.CSUI.Templates | Create an app and an optional test project with `dotnet new iodine-app`. |
| Iodine.CSUI | Build a window, compose nodes, bind signals and style controls. |
| Iodine.CSUI.Core | Provides the engine and native assets used by Iodine.CSUI. |
| Iodine.Headless.CSUI | Add controls with keyboard, focus and accessibility behaviour. Supply your own styles. |
| Iodine.CSUI.Skins.Mac | Apply the Mac skin to headless controls. |
| Iodine.CSUI.Skins.Windows | Apply the Windows 11 skin to headless controls. |
| Iodine.CSUI.Skins.Linux | Apply the Linux skin, GNOME's look, to headless controls. |
| Iodine.CSUI.Testing | Exercise the app with simulated input and inspect its accessibility tree. |
| Iodine.Validation.CSUI | Connect Iodine.Validation validators to forms. |

## Start

Install the template, make an app and run it:

```sh
dotnet new install Iodine.CSUI.Templates
dotnet new iodine-app -n Counter
dotnet run --project Counter/src/Counter -c Release
```

This is an early preview, and until 1.0 any version can change the API. It runs on macOS, has been gone through by hand on one Windows PC, and has been tested on a real Linux machine, where it works. The [limitations](https://github.com/JakeMurrayDev/Iodine.CSUI/blob/main/docs/limitations.md) list what doesn't work.

See [Getting started](https://github.com/JakeMurrayDev/Iodine.CSUI/blob/main/site/content/getting-started.html) and the [samples](https://github.com/JakeMurrayDev/Iodine.CSUI/tree/main/samples) for the next steps. The AccessKit adapter ships for macOS and Windows on x64 and Arm64, and for Linux on x64. Linux Arm64 has no adapter in this release.
