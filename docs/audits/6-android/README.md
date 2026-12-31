# Audit 6 · What an Android app needs

**The iPhone settled what a phone asks of the framework. Android asks the same, in other words and on another thread.** The window, the loop, frames, insets, app states, typing and what TalkBack is told are built. What the system shows in its own sheets comes next.

[How it works](../../design/android.md) · [The sample](../../../samples/Iodine.CSUI.Phone.Android) · [Running it](../../running.md#android) · [Limitations](../../limitations.md) · [The iPhone's](../5-iphone/README.md)

| Scope | Evidence |
| --- | --- |
| Baseline | 31 December 2026, after the iPhone's features |
| Tools | .NET SDK 11.0.100 with the Android workload 37.2.65, Android's SDK 37.0, NDK 27.2, SDL as ppy.SDL3-CS 2026.1217.0 ships it |
| Tried on | The emulators of Android 11, 12, 13 and 17 on a Mac, drawing with its graphics card. On Android 10 the emulator's driver can't make a device, so only the bars and the cutout were tried there. One real phone, a Galaxy A73 5G with Android 16 and an Adreno 642L, at 60 Hz: [what more only one can settle](#what-only-a-real-phone-can-settle) |
| Oldest | Android 8 (API 26). Nothing older than Android 11 has drawn yet |

## 1. The foundation

| Capability | What it took | Beside the iPhone's |
| --- | --- | --- |
| **Starting** | An activity to derive from. The start screen stays until the first frame | An iPhone's `Main` calls `Launch`; here Android makes the activity |
| **The surface comes and goes** | A gate that has Android wait until wgpu has let go | An iPhone keeps its layer |
| **Frames with the display** | The choreographer, on a thread of its own | A display link on the main thread |
| **Active, inactive, background** | `Platform.AppState`; Android waits for the app's handlers | The same event |
| **Memory** | `Platform.MemoryLow`, for the levels that matter | The same event |
| **Bars, cutouts, corners** | `PlatformWindow.Insets`, the window under both bars, icons that read on it | The same insets. No fold yet |
| **Keyboard** | Its height frame by frame, from Android 11 | The same inset |
| **Typing** | A copy of the text for the keyboard, since it asks on another thread | UIKit edits the field itself, on the same thread |
| **Back** | Escape, and leaving the app as Android does | A swipe that belongs to the stack |
| **TalkBack** | AccessKit's adapter, with what it leaves out told beside it: lists, errors, panes, actions by name | AccessKit's adapter with less to add. TalkBack itself is still to be run |
| **Links and documents** | `Platform.Opened`, at the start and later | The same event |
| **Settings** | Text size, reduced motion, contrast, dark mode and language, live | No setting for opaque surfaces |
| **Fonts** | The phone's own list, with a fallback for each script and emoji | CoreText finds them |
| **Libraries in a package** | One library with wgpu and AccessKit for both processors, for pages of 16 KB | Frameworks and `Info.plist` |

## 2. What comes next

In the order to build them. The iPhone has each already, so the app's side is there.

| Capability | Today | What it needs |
| --- | --- | --- |
| **Touch feedback** | None | `View.performHapticFeedback` behind the framework's own presses |
| **Selected text** | A word by touch, with no handles and no menu | Android's floating toolbar over the framework's selection, and handles to drag, which the framework would draw |
| **Autofill** | None | `ViewStructure` for the fields, from the `Traits` they have |
| **Share sheet, photo picker, and files that can be read** | `Dialogs` opens Android's own picker, and gives the `content://` address of what was chosen, not a path | A stream or a copy behind that address, and the two other activities |
| **Back that shows where it leads** | Back goes at once | Android 14 tells how far the finger has come: the stack of screens and popups can follow it, as they do the iPhone's swipe |
| **Power** | Nothing asked | Battery saver and heat, from `PowerManager` |
| **The fold** | Not told apart | Jetpack's WindowManager, the only one that knows it, and a dependency to weigh |
| **Native views inside a screen** | Not possible | A second surface over the first, as on the iPhone: maps, web pages, video |
| **Several windows** | One | An activity for each, and SDL's one window |
| **Wide colour and HDR** | sRGB | A surface in Display P3, and what Android 14 says of the room above white |
| **Trackpad, mouse and pen** | Clicks, hover, and what SDL passes on | Pointer shapes, scrolling with phases, and the samples between frames |
| **Drags between apps, long-press menus** | Inside the app only | `startDragAndDrop`, and a menu drawn by the framework |
| **A Material look** | Components without one | A skin of its own, as for the Mac, Windows, Linux and the iPhone |

## 3. What stays with the app

Notifications, work in the background, camera, location, purchases, widgets and the store page. .NET's own bindings reach each from the app's activity. What the screen was showing when Android ended the app is the app's to save on `AppState.Background`.

## What only a real phone can settle

- **Drivers.** An emulator has the computer's graphics card. Adreno, Mali and PowerVR have drivers of their own, and the oldest are the worst. This comes first. One Adreno, a 642L, draws the sample since the shaders [went around a fault of its](../../design/android.md#drawing-and-when-not-to).
- **90 and 120 Hz**, and whether the display slows down when nothing moves.
- **Battery, heat, memory and the time to start.**
- **Makers' own Android**: their fonts, their bars, how soon they end an app in the background.
- **Keyboards.** Gboard, Samsung's and the Chinese and Japanese ones each talk to a text field in their own way. The emulator has Android's plain one.
- **TalkBack.** It isn't in the plain emulators. What it says, and whether it is pleasant to use, takes a phone.
- **Touch as it feels**, palms, and the back gesture beside a list that scrolls sideways.
- **Android 8 to 10**, on which nothing has been drawn.
- **Google Play's own checks**, which run on an upload.
