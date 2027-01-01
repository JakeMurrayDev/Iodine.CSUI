# Phone

What works on iPhone and iPad, a page for each part, chosen at the top.

## Build

It needs a Mac with:

- Xcode 27.3
- the .NET workload for iOS: `dotnet workload install ios`
- Rust with the targets `aarch64-apple-ios` and `aarch64-apple-ios-sim`, to build wgpu

So it isn't in the solution. Build wgpu for iOS once:

```bash
bash eng/ios/build-wgpu.sh
```

Then build the app for the simulator, and install and start it in one that is running:

```bash
dotnet build samples/Iodine.CSUI.Phone -c Release
```

```bash
xcrun simctl install booted out/bin/Iodine.CSUI.Phone/Release/net11.0-ios/iossimulator-arm64/Iodine.CSUI.Phone.app
```

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone
```

Add a page's name to the last command to start on that page. [The other builds and arguments](../../docs/running.md#phone) include Native AOT, a device, and the checks the app runs on itself.

## Pages

| Page | What it shows |
| --- | --- |
| Basics | Words in several scripts, a card that grows as two fingers spread on it, a text field and a list to fling |
| Text | A field of each kind, text to select, and paste buttons |
| VoiceOver | What a screen reader works: a slider, a switch, buttons, a dialog and a long list |
| Scroll | Lists within lists, and what the last scroll was |
| Screens | Screens pushed over each other and swiped away |
| Pointer | The effects and shapes of an iPad's pointer |
| Draw | A sheet that follows a pen's pressure |
| Drag | Cards to drag within the app and to others, and boxes that take people, files or text |
| Menu | The system's menu, one the app draws, and a long press |
| Glass | The framework's glass above the system's |
| Skin | The iPhone skin's controls |
| Post | A made-up app for letters, in the iPhone skin. "Leave Post" in its Settings goes back |
| NativeViews | A map, a web page and UIKit's own controls among what the framework draws |
| Services | Touch feedback, files, the share sheet, photos and power |
| Colour | Display P3, and light brighter than white |
| Windows | Several windows on an iPad |

## The code

| Where | What |
| --- | --- |
| [Program.cs](Program.cs) | The list of pages, the windows and the arguments |
| [Pages](Pages) | A file for each page |
| [Checks](Checks) | What the app checks on itself, as UIKit and VoiceOver ask some things only of a running app |
| [Playground/Phone](../Iodine.CSUI.Playground/Phone) | The skin's controls and Post, which Playground shows too |

[What is different on iOS](../../docs/design/ios.md) and [what an app takes from the iOS package](../../docs/design/ios-packaging.md). [Post's tests](../../tests/Iodine.CSUI.Tests/Samples/PostTests.cs) run without a phone. [Phone for Android](../Iodine.CSUI.Phone.Android) has the pages that ask nothing of iOS itself.
