# Phone for Android

The pages of [Phone](../Iodine.CSUI.Phone) that ask nothing of iOS itself: Basics, Text, Reader (the VoiceOver page), Scroll, Pointer, Draw, Drag, Menu and Glass.

## Build

It needs:

- a JDK 21
- Google's Android SDK, with its folder in `ANDROID_HOME`
- Rust with the targets `aarch64-linux-android` and `x86_64-linux-android`, to build wgpu

So it isn't in the solution. Get the rest, the .NET workload for Android included, and build wgpu once:

```bash
bash eng/android/get-tools.sh
```

```bash
bash eng/android/build-wgpu.sh
```

Then build the app, and install and start it on the phone or emulator that `adb devices` lists:

```bash
dotnet build samples/Iodine.CSUI.Phone.Android -c Release
```

```bash
adb install -r out/bin/Iodine.CSUI.Phone.Android/Release/net11.0-android37.0/dev.iodine.csui.phone-Signed.apk
```

```bash
adb shell am start -n dev.iodine.csui.phone/.MainActivity --es page Text
```

`--es page` names the page to start on. Add `-p:IodineAndroidRids=android-arm64` to the build for a phone's processor alone, which takes a third of the time. [Reading its log, and starting an emulator](../../docs/running.md#android).

## The code

[Program.cs](Program.cs) has the activity that Android starts and the list of pages. The pages themselves are compiled from [Phone's](../Iodine.CSUI.Phone/Pages). [Android.props](../Android.props) holds what any sample for Android needs.

[What is different on Android](../../docs/design/android.md).
