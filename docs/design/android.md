# Android

What is different on Android, and why. What an Android app needs altogether, and what comes next, is in [audit 6](../audits/6-android/README.md).

Drawing, text, layout, signals and components are the same code as on the desktop: Vulkan through wgpu, and the phone's own fonts found by its list of them. This page is about the parts that meet the system.

<img src="../assets/android-keyboard.png" width="270" alt="The Phone sample on Android 17 with the keyboard up: the field says Ahoy ther, with ther underlined and three words suggested"> <img src="../assets/android-glass.png" width="270" alt="The Glass page in dark mode: cards and buttons of glass over stripes and text">

## Two libraries, and a line between them

What only Java reaches is in a package of its own, `Iodine.CSUI.Android`, written in C# over .NET's own bindings. The framework's core knows it as `AndroidShell`, an internal class of a few methods, so an app for a desktop or an iPhone carries nothing of it. What C reaches, such as the display's refreshes, stays in the core.

> **How it was decided.**
> - *Rejected: calling Java by name from the core*, as the iPhone's code calls UIKit. Every class, method and signature would be a string that nothing checks, and Android's listeners need Java classes, which would have to be compiled with another tool. .NET's bindings are typed, its analyzer knows which Android has what, and R8 keeps what is used.
> - *Rejected: a `net11.0-android` build of the core.* Every package above it would need one too, and everyone who builds the repository the Android workload.

## Starting

Android starts an app from an activity, so an app derives its own from `IodineActivity` and opens its window in `Run`. SDL makes the thread that `Run` is on. It is the framework's UI thread; the activity's own methods are called on the process's main thread, and reach the app through `Platform.Post`.

- **What `Run` throws is a crash.** An exception isn't carried from a .NET thread to Java on every Android: the app closed as if it had ended well, and said nothing. `IodineActivity` writes it to the phone's log under "Iodine" and ends the process as a crash, so the store's reports have it.
- **The start screen stays until the first frame**, three seconds at most. Android takes it away with the first drawing of the activity's views, and a surface isn't one, so an empty window showed in between.
- **The activity outlives every change.** A turned screen, dark mode, a larger text or another language would end it and start it again. `IodineActivity.Changes` names them all for the app's `[Activity]`, and the framework follows them.
- **The process ends with the activity.** Android keeps a process for the next start, but SDL and the statics of a .NET app are made once.
- **A link or a document** arrives in `Platform.Opened`, at the start and later. Another app's document is a `content://` address, not a path. The app's activity needs an `[IntentFilter]`, and `LaunchMode.SingleTask`, or each link starts another copy.

## Drawing, and when not to

Android takes a window's surface whenever the app is put away, on its main thread, and the old one is dead as soon as that thread goes on. wgpu ends the process if it is given a dead one. So `AndroidSurface` is a gate: Android's thread waits in `SurfaceDestroyed` until the app's has let go of what it made on the surface, two seconds at most, and nothing is made on a surface that is about to go.

- **Vulkan only.** The framework asks wgpu for Vulkan alone, so OpenGL ES is left out of the library. Android demands Vulkan of nearly every 64-bit phone that came with Android 10 or later. The library's manifest says that an app needs it, and Google Play then offers the app to no other phone.
- **A driver that names no conformance test is taken.** wgpu hides such drivers, and an emulator's up to Android 11 is one. A phone has one driver, and an app that may draw wrong is better than one that can't start. It is a flag of wgpu's that wgpu-native doesn't pass on, so [the build script](../../eng/android/build-wgpu.sh) sets it.
- **If no driver will do, the exception says why**, on every OS, in wgpu's own words.

### Frames start with the display

`AndroidDisplayLink`. The choreographer tells of a refresh once each time it is asked, on a thread that sleeps in a looper. The app's thread sleeps in SDL's wait, which no looper ends, so a small thread of its own hears the refreshes and wakes the app's. It sleeps for good while no frame is asked for. What is shared with [the iPhone's](ios.md#frames-start-with-the-display) is when a frame waits and when the asking stops.

## Active, inactive, background

`Platform.AppState`, as on [the iPhone](ios.md#active-inactive-background): `Active` between `onResume` and `onPause`, `Background` from `onStop`, `Inactive` between. A window beside another app's is `Inactive` while the person uses the other, and goes on drawing.

- **`onStop` waits for the app's handlers**, four seconds at most, since Android may end the app any time after. An app saves there.
- **`Platform.MemoryLow`** comes for the levels that mean the app may be ended for what it holds. Android also calls each time the app is merely hidden, which is left out.

## What covers the window

The window lies under both of the system's bars, which have no colour of their own. Their icons are light or dark by the window's background. `PlatformWindow.Insets` has the bars and the camera's cutout, the keyboard, and from Android 12 how round the screen's corners are.

- **The keyboard is followed frame by frame** from Android 11, which tells how far it has come. Before that it is there or not.
- **Before Android 11 the keyboard and the bar under it are one number.** The bar's own is in the root's insets only. A view's come without it, and the bar was taken for a keyboard of its height.

## Typing

Android's keyboards read and edit a field's text on the process's main thread and want an answer at once, while the field belongs to the app's thread. So a keyboard edits a copy of the text, `TextMirror`, and its edits follow to the field in their order. Neither thread waits for the other to do work: the lock is held to read or change the copy, never while the app's code runs.

- **The app's text counts.** Once the edits are made, the field and the copy are compared, and what a filter, a limit or the app itself made different goes back into the copy. The keyboard hears of a moved caret, or begins anew if the word it was working on was rewritten.
- **An edit that comes too late keeps what it adds**, and leaves alone what the app has changed since.
- **An edit in several parts** is held until its end, half a second at most, so a correction is one step to undo.
- **The word being typed is real text with a line under it.** Android's keyboards work on every word that way, so filters, limits, undo and handlers see ordinary typing. On a desktop an input method's text [isn't the field's yet](text-input.md).
- **A key pressed in a long text allocates nothing.** The copy has its gap where the caret is. The whole text is still compared once for each change, and a keyboard gets 100,000 characters at once at most, as what goes between two processes is limited.
- **`Traits` choose the keyboard and its return key.** A password, a code or a card asks it to learn nothing.
- **A hardware keyboard's keys go through the same queue**, so they keep their order among what the other types.
- **Back closes the keyboard first**, and the field keeps the focus. A tap on it opens the keyboard again.
- **SDL isn't told that a keyboard shows.** It takes any for its own, and brought it up again for a hidden field of its own when the phone was turned, on Android 11. A policy test keeps it so.

What decides is in the core, without a type of Android's, and [its tests](../../tests/Iodine.CSUI.Tests/Text/AndroidTextTests.cs) run everywhere: a keyboard played by random edits, and one on a second thread. The Android library passes the calls on.

> **How it was decided.**
> - *Rejected: SDL's own text input.* It hands over finished text and has no copy of what is around the caret, so a keyboard can't correct, suggest or select.
> - *Rejected: the main thread waiting for the app's.* A slow frame would hold up the keyboard, which other apps use too, and Android offers to close an app whose main thread stands still for some seconds.

## Back

The person goes back with a button or from the screen's edge. It is Escape to the app: the top popup closes, or the top screen goes. If nothing takes it, the app is left as Android leaves its own: one the person started stays as it is behind the home screen, and one that another app opened gives way to that app.

## The package

`Iodine.CSUI.Android` carries wgpu and AccessKit for `arm64-v8a` and `x86_64` inside its library, and brings HarfBuzz and SDL as packages. An app needs a reference to it and an activity, nothing else.

- **Both libraries are laid out for memory pages of 16 KB**, which newer phones have and Google Play demands. AccessKit's own aren't, so [a script](../../eng/android/get-accesskit.sh) links its static library again. A test looks at them, and CI at every library in a finished app.
- **What SDL's library has for a debugger is left out** of a release build, 13 MB of it. An app that wants it sets `AndroidStripNativeLibraries` to `false`.
- **R8 keeps SDL's classes**, whose methods are called from C by name.
- **It works with the very version of `Iodine.CSUI` it was built with**, as it calls what the core keeps to itself.
- **It isn't in the solution.** Building it takes the Android workload, a JDK and Google's SDK. CI packs it in a job of its own, and builds and runs an app made from the packages in an emulator.
