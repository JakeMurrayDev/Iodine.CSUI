# Iodine.CSUI

Build a desktop UI in C# with signals, GPU rendering and Native AOT. Use the .NET 11 SDK for apps targeting .NET 10 or 11. Keep the Iodine.CSUI packages on the same version.

| Package | Use |
| --- | --- |
| Iodine.CSUI.Templates | Create an app and an optional test project with `dotnet new iodine-app`. |
| Iodine.CSUI | Build a window, compose nodes, bind signals and style controls. |
| Iodine.CSUI.Core | Provides the engine and native assets used by Iodine.CSUI. |
| Iodine.CSUI.iOS | Run an app on iPhone and iPad: the native libraries for iOS, and the Info.plist and privacy manifest entries every app needs. |
| Iodine.CSUI.Android | Run an app on Android: the activity an app starts from, and the native libraries for Android. |
| Iodine.Headless.CSUI | Add controls with keyboard, focus and accessibility behaviour. Supply your own styles. |
| Iodine.CSUI.Skins.Mac | Apply the Mac skin to headless controls. |
| Iodine.CSUI.Skins.Windows | Apply the Windows 11 skin to headless controls. |
| Iodine.CSUI.Skins.Linux | Apply the Linux skin, GNOME's look, to headless controls. |
| Iodine.CSUI.Skins.iOS | Apply the iPhone and iPad skin to headless controls. |
| Iodine.CSUI.Testing | Exercise the app with simulated input and inspect its accessibility tree. |
| Iodine.Validation.CSUI | Connect Iodine.Validation validators to forms. |

## Start

Install the template, make an app and run it:

```sh
dotnet new install Iodine.CSUI.Templates
dotnet new iodine-app -n Counter
dotnet run --project Counter/src/Counter -c Release
```

This is an early preview, and until 1.0 any version can change the API. It runs on macOS, has been gone through by hand on one Windows PC, and has been tested on a real Linux machine, where it works. iOS and Android apps have run in the simulator and emulator alone. The [limitations](https://github.com/JakeMurrayDev/Iodine.CSUI/blob/main/docs/limitations.md) list what doesn't work.

## iPhone and iPad

An app for iOS targets .NET 11 and adds `Iodine.CSUI.iOS` beside `Iodine.CSUI`. It needs a Mac with Xcode, and `dotnet workload install ios`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0-ios</TargetFramework>
    <SupportedOSPlatformVersion>15.0</SupportedOSPlatformVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <PublishAot>true</PublishAot>
    <ApplicationId>com.example.counter</ApplicationId>
    <ApplicationTitle>Counter</ApplicationTitle>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Iodine.CSUI" Version="VERSION" />
    <PackageReference Include="Iodine.CSUI.iOS" Version="VERSION" />
  </ItemGroup>
</Project>
```

Its `Main` is `Platform.Launch(Run)`, where `Run` opens the window. An `Info.plist` beside the project is optional: an entry in it replaces the package's. An iPad opens several windows of the app, each with `new PlatformWindow`; `<IodineMultipleWindows>false</IodineMultipleWindows>` in the project keeps it to one.

## Android

An app for Android targets .NET 11 and adds `Iodine.CSUI.Android` beside `Iodine.CSUI`. It needs a JDK 21, Google's Android SDK, and `dotnet workload install android`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0-android37.0</TargetFramework>
    <SupportedOSPlatformVersion>26</SupportedOSPlatformVersion>
    <RuntimeIdentifiers>android-arm64;android-x64</RuntimeIdentifiers>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <PublishAot>true</PublishAot>
    <ApplicationId>com.example.counter</ApplicationId>
    <ApplicationTitle>Counter</ApplicationTitle>
    <ApplicationVersion>1</ApplicationVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Iodine.CSUI" Version="VERSION" />
    <PackageReference Include="Iodine.CSUI.Android" Version="VERSION" />
  </ItemGroup>
</Project>
```

It has no `Main`. Android starts it from an activity, whose `Run` opens the window:

```csharp
[Activity(Label = "Counter", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = IodineActivity.Changes)]
public sealed class MainActivity : IodineActivity
{
    protected override void Run() => Counter.Run();
}
```

It runs on Android 8 and later, on phones with a 64-bit processor and Vulkan.

See [Getting started](https://github.com/JakeMurrayDev/Iodine.CSUI/blob/main/site/content/getting-started.html) and the [samples](https://github.com/JakeMurrayDev/Iodine.CSUI/tree/main/samples) for the next steps. The AccessKit adapter ships for macOS and Windows on x64 and Arm64, for iPhone and iPad, for Android, and for Linux on x64. Linux Arm64 has no adapter in this release.
