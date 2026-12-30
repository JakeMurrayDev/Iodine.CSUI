# iPhone and iPad

What is different on iOS, and why. What an iPhone app needs altogether, and what comes next, is in [audit 5](../audits/5-iphone/README.md). How the libraries and `Info.plist` get into an app is in [packaging](ios-packaging.md).

Drawing, text, layout, signals and components are the same code as on the desktop: a Metal layer tagged sRGB, and CoreText for finding fonts. This page is about the parts that meet the system.

![Galley on an iPhone 18 Pro, clear of the camera, its stove leaning, with a bar at the foot that pulls up](../assets/iphone-galley.png)

## Starting

iOS starts an app itself, and only then may it open a window. So an iPhone app's `Main` is `Platform.Launch(Run)`: SDL starts the app through its own scene delegate, then calls `Run`, which opens a window and runs the loop as on the desktop. On the desktop `Launch` just calls `Run`, so one `Main` does for both.

- **The app's `Info.plist` names SDL's scene delegate.** An app built with the iOS 27 SDK that has no scene manifest crashes at launch.
- **`Run` is called once,** for the first scene. A further one is [a window](#several-windows) the app opened or is asked for. A second display is left to the system, which mirrors the device on it until the app has a window for it.
- **What is behind the drawing has the window's background.** An empty Metal layer is black, so half a second of black stood between the launch screen and the first frame. `SetBackground` paints the window, the controller's view and the Metal view, which also show at the edges while the phone turns.
- **The app ends when `Run` returns.** UIKit's loop never does, so an app that called `Platform.Quit` stayed on the screen, black, with no window. `Launch` ends the process, as returning from `Main` does on a desktop. Apple asks apps not to quit by themselves, so an iPhone app has no Quit.
- **Native libraries are frameworks.** .NET doesn't look inside an app's `Frameworks` folder, so `AppFrameworks` finds SDL and HarfBuzz there, and `GpuContext` gives Silk.NET the path of wgpu.
- **wgpu is built here,** by [eng/ios/build-wgpu.sh](../../eng/ios/build-wgpu.sh). Silk.NET's package has none for iOS, and the first iOS builds wgpu-native published have another API than its bindings. The script pins the commit the desktop library matches, which lies between releases: the tag `v0.19.4.1` has the same wgpu but older structs, and aborts at the first render pass.

## The loop sleeps in the system's own

SDL's wait on iOS looks for events a thousand times a second. An app that did nothing used 8 % of a core. `MainRunLoop` sleeps in the main thread's `CFRunLoop` instead, and SDL is asked for events only after something woke it.

- **Three things wake it:** a source of the system's, such as a touch; the time of the next timer or frame; and `Platform.Wake` from any thread, through a source of ours. That source stays signalled until the loop runs, so a wake between looking for work and falling asleep isn't lost. It queues no event, as elsewhere: SDL holds a lock while it says that the app goes to the background, and queuing takes the same lock. A save on another thread that posted to the UI thread while that waited for it never ended.
- **SDL's event watch wakes it too.** Hardware keyboards and mice queue their events on another thread, which the run loop knows nothing of. SDL calls the watch just before the event is in the queue, so for 20 ms after one from another thread the loop only naps, 2 ms at a time.
- **Each pass has an autorelease pool.** `Run` never returns to UIKit, so nothing else would empty it.
- **`Run` still blocks.** UIKit could own the loop, with the app's `Main` returning after it opened a window. Then `using var window` would close it, and a phone's `Main` would be written unlike a desktop's. The rest is the same either way.

## Frames start with the display

`DisplayLink` and `RefreshPacer`. A frame asked for while nothing moves is drawn at once. The next waits for the refresh after it, so its input is as late as it can be and the main thread doesn't wait for a surface.

- **The link belongs to the window's scene** on iOS 27, which follows the window to another display. Before that it is the main display's.
- **It stops** three refreshes after the last frame, so an idle app isn't woken by it. SDL starts a link of its own on fast displays and never stops it; the window stops that one.
- **120 Hz for three seconds after a touch**, about as long as a flung list coasts. Otherwise the system chooses the rate, and always while [power is scarce](#heat-and-low-power-mode). The app's `Info.plist` must have `CADisableMinimumFrameDurationOnPhone`, or an iPhone stays at 60.
- **A refresh that doesn't come** holds a frame for 100 ms at most.

## Active, inactive, background

`Platform.AppState` and `AppStateChanged`. On a desktop it is always `Active`.

| State | When | What the framework does |
| --- | --- | --- |
| `Active` | In front | Everything |
| `Inactive` | Under Control Center, a call, the app switcher, a system prompt | Goes on drawing |
| `Background` | Not seen | Starts no frame, stops the display link, and waits for the GPU before the event |

- **Handlers run before the system goes on,** inside SDL's event watch: SDL never puts these events in its queue. iOS gives an app about five seconds, then suspends it, and may end it later without a word. So an app saves in `AppStateChanged`, not at the end of `Main`.
- **Inactive isn't background.** SDL calls it "will enter background" and marks the window minimized. Stopping there would freeze the app under Control Center.
- **The state is the app's, whichever of its windows are seen.** SDL took each scene's coming and going for the app's: with two windows, putting one away stopped the other. What SDL's scene delegate said of it is left out, and UIKit's notifications, which come once for the app, remain. Each window stops by itself when nobody sees it.
- **`Platform.MemoryLow`** comes when iOS is short of memory. The framework trims its arrays as [an idle app does](tools.md#tools-accessibility-testing-the-inspector-and-idle-memory), however full they are, and collects garbage after the handlers, as what they let go of isn't free until then.

## Links and documents

`Platform.Opened` has the URL of a link the app takes, or the path of a document. What the app was started with waits for the first handler. iOS gives it only once, as the scene connects, which is before the app has built anything.

Web links the app takes for its own (universal links) come the same way, at launch and while it runs.

- **The request says for which window:** the one whose scene the system passed it to. A scene that has no window yet keeps it until the app has opened one there.
- **A document can be read at once.** Only the URL the system passes carries the leave to use a file outside the app's folder, and SDL hands on a path. So the framework takes it from the scene itself and holds the leave as it does for [a picked file](#files-sharing-and-photos).

## Several windows

`new PlatformWindow(…)` opens a further window on an iPad as on a desktop. Each is a scene of the system's, which the person can move, tile, put away and close, and open from the system as well. `Platform.SupportsMultipleWindows` says beforehand whether it goes: on an iPhone a second window throws.

| What happens | What the app sees |
| --- | --- |
| The app opens a window | It is there at once, `Minimized` until its scene has come: about 0.1 s later in a simulator. One the system refuses closes, with a line in `Diagnostics` |
| The person asks the system for one | `Platform.WindowRequested`. The first window opened there is the one they see |
| The system brings back a window after the app has ended | The same, with the window's `RestoreKey`. The first window opened at the start has the key of whichever scene the system started the app in |
| The person puts a window away, or another takes its place | `State` is `Minimized`, and `StateChanged`. It draws nothing and its display link rests |
| The person closes a window | `Closed`. iOS asks nobody first, so there is no `CloseRequested` |
| The app closes a window | Its scene goes. If the person sees no other of the app's, the one used before comes forward |
| The last window closes | The app ends if it doesn't handle `WindowRequested`. If it does, `Run` goes on, and pressing its icon asks for a window. iOS itself ends an app once it keeps no window of its to reopen, as if the person had swiped it away; the icon then starts it afresh. `Background` comes first, so what is saved there is safe. On an iPhone the app ends either way |

- **Every window is SDL's own.** `UIKitScenes` answers the calls SDL's scene delegate gets, `SceneBook` keeps which window is in which scene, and `SceneDisplays` has SDL make a window in one. SDL allows one window for each display, so each further window gets a display that is a stand-in for the device's own. Touches, the keyboard, insets and the display link are each window's as they were.
- **`PlatformWindow.Scenes.cs` is where a window finds its native parts:** the `UIWindow`, SDL's view controller, its view and its Metal view. A window can be given another scene while it lives, so nothing holds on to one.
- **The window in front** is where dialogs, the share sheet and haptics go when no window is named, and where keys go. Every scene seen is active and has a key window, so neither says which is in use, and SDL gives each window the keyboard in turn as the app comes to the front. The system draws one of them as active, and UIKit has that in a trait. Before iOS 17 there is no word of a change to it: a press or a scene coming forward tells.
- **A sheet belongs to its window.** Its task completes as cancelled when the window closes under it.
- **`WindowOptions.ExternalDisplay`** opens a window for a connected display, on an iPhone too. It waits, minimized, until there is one.
- **The sizes a window may have** (`MinimumSize`, `MaximumSize`) and its title are passed on to the scene.

An app that wants one window sets `IodineMultipleWindows` to `false` in its project, or writes the scene manifest in its own `Info.plist`.

## What the system covers

`PlatformWindow.Insets`: the safe area on each side, and how far up the keyboard reaches. A node keeps clear of them with [`SafeArea()`](layout.md), and the root does by itself.

![The Phone sample with the keyboard up: the list above it is shorter, and the text field has the caret](../assets/iphone-keyboard.png)

- **Every side is separate.** An iPhone Duo has 84 points at the right and none at the top, where the status bar stands on its side.
- **Corners.** iOS 26 says how much more a row along the top or bottom needs at its ends to clear the round corners, and a column at the side at its. They are `Insets.RowCorners` and `Insets.ColumnCorners`, and `SafeAreaEdges.RowCorners` and `ColumnCorners` for a node. The root keeps clear by the column's: on most devices that is the safe area itself, but an iPhone Duo's outer screen has no inset at the top and a round corner there, for which UIKit asks 17 points. On an iPad the row's differ from one start of the app to the next, 5.5 or 9.5 points on an iPad Air: UIKit says so.
- **The fold.** While an iPhone Duo is held partly folded, `Insets.Fold` is the strip to divide the window at, and null otherwise (iOS 27.1). `window.Fold` is the same as a signal. Popups stay on their anchor's side of it. Nothing else moves by itself: whether a screen becomes two panes is the app's to say.
- **A view nobody sees asks for both.** UIKit calls `layoutSubviews` again on a view that asked while it was laid out, so `UIKitRegions` notes them there and a frame only reads its notes.
- **They are read as a frame starts,** so a frame never has the insets of one place and the size of another for longer than UIKit does itself: an iPhone Duo reports one odd set as it unfolds.
- **The keyboard is followed, not predicted.** iOS announces the keyboard's last frame, a length and a curve that no document explains. A hidden view tied to UIKit's `keyboardLayoutGuide` is moved with the keyboard by UIKit, so where it is drawn is where the keyboard is, on each frame, also while the phone turns. The window goes on asking until it has stood still for 200 ms and ten frames. The slide begins once the pass that caused it is over, and UIKit takes 300 ms of that pass to load the first keyboard in a simulator: by time alone it would look at rest before it had set off.
- **SDL's own answer is off.** It pushes the whole window up, top bar and all, if the text area it was given would be covered. It is given one without height.
- **A keyboard the person puts away** takes the focus with it, so that a tap in the same field brings it back. One that goes because a hardware keyboard was connected doesn't.
- **What is typed goes through a hidden field of SDL's,** which it fills with 64 spaces so that there is always something to delete. The field had an undo of its own: ⌘Z on a hardware keyboard brought the spaces back and typed them into the app's field. It has none now, so ⌘Z is the app's field's alone. The next step for [text editing](../audits/5-iphone/README.md) replaces the field.

## Fingers

SDL's mouse made from the first finger is off, as it turns a touch that iOS takes back into a click. Each finger comes with a number, the lowest free from 1. How presses, scrolling and pinching share them is in [text and input](text-input.md).

- **An event says when it happened.** Touches wait for the frame before them, some longer than others, so a fling measured from when they were handled would coast at the wrong speed. SDL's clock starts when it does, so the time is counted back from now.
- **Taps are counted here,** as iOS counts none for a window that takes raw touches: within 350 ms and 40 points of the last.
- **UIKit's pinch is a trackpad's only.** It sees one in two fingers on the glass as well, which the window has already made a pinch of.

## Touch feedback

`Haptics.Play(Haptic.Success)` plays one of nine: a selection, five impacts and three outcomes. On iOS they are UIKit's generators. A Mac's trackpad has three patterns, and each of the nine plays the nearest. Windows and Linux are silent.

- **The framework's own controls play by themselves,** under a finger only: a switch as it flips; a slider at an end, and at each step where steps are at least 24 px apart; a number field while it is scrubbed, at most once in 12 px; a long press that a handler takes, and one that picks up a drag; a drawer that settles somewhere else than it was. A mouse, a pen and a key never cause any. They call `Haptics.Answer(pointer, …)`, which a component of an app's own can call too.
- **To turn it off,** set `PlatformConventions.Default` to one with `TouchFeedback = false`. What the app plays itself stays.
- **It isn't late.** Waking the hardware takes a moment, so `Haptics.Prepare` does that ahead. The controls do it as the finger comes down. One generator of each kind is kept, and playing allocates nothing.
- **A long press the app answers with feedback of its own** plays only that one.

## Files, sharing and photos

The system's sheets come up over SDL's view controller while our loop runs on. The app goes on drawing and stays `Active` under one, and sleeps as before: a clock that ticks once a second takes 0.4 to 0.5 % of a core with or without a sheet. Every task completes on the UI thread. UIKit refuses a sheet while the last one still slides away, so `UIKitSheet` waits for that.

- **Files** are behind [`Dialogs`](shell.md#native-app-shell-windows-menus-dialogs-the-tray-notifications-and-drags-between-apps): open one or several, folders, and save. A filter's extensions become the system's types.
  - **A picked path is an ordinary one.** iOS lets an app use a file outside its folder only between two calls. The framework makes the first as `Dialogs` returns, and holds on until the app ends, so any .NET API can read and write the path. `PickedFiles.LetGo` ends it sooner, for an app that opens files by the hundred.
  - **To keep a file for the next start,** save `PickedFiles.Keep(path)` and hand it to `PickedFiles.Find`. It is a bookmark of the system's, some 1,600 characters long. The path itself isn't good for that: even one in the app's own folder is another after an update. On Windows and Linux it is the path, so the same code does.
  - **A file in the cloud** is fetched before the task completes, off the UI thread.
  - **Saving makes an empty file at once,** and the app writes over it. UIKit moves only a file that is there already.
- **Sharing.** `node.Share(ShareItem.Link(uri))` opens the system's sheet, on an iPad with its arrow at the node; `ShareSheet.Show` takes a rectangle. The result says whether it was completed and with which service. macOS has a menu of its own for this, and its result says that a service was chosen. `ShareSheet.IsSupported` is false on Windows and Linux, where `Show` throws.
  - **Saving a picture to Photos** needs a sentence in `Info.plist` (`NSPhotoLibraryAddUsageDescription`), and iOS ends an app that has none. The sheet leaves that service out of such an app.
- **Photos.** `MediaPicker.Pick(MediaKinds.All, limit: 5)` shows the system's picker, which needs no permission: the app sees only what is picked. It returns items with nothing loaded yet. `LoadImage(maxSide)` decodes one off the UI thread straight to that size, upright and in sRGB, at most two at once; for a video it is the first frame. `Save(folder)` copies the original. On a desktop the same call opens a file dialog.

## Heat and Low Power Mode

`Platform.Power` has both, and `Platform.PowerChanged` says when they change, on iOS and macOS. `Power.LowPower`, `Power.Heat` and `Power.IsScarce` are signals. `IsScarce` is Low Power Mode, or heat that iOS calls serious. Windows and Linux always say normal.

- **The framework then leaves the frame rate to the system** after a touch too, instead of asking for 120 Hz. That is all it does by itself. Blur and shadows are part of a design, so an app takes them away where it can: `Power.IsScarce ? … : …` in a binding.

### Decisions

- *Chosen: all of it is in the framework, no optional package.* Classes are found by name when they are first used, so nothing more is linked, and PhotosUI and AVFoundation are loaded with the first picker. The Phone sample built for an iPhone with Native AOT grew by 16 KB (5,454 to 5,470 KB) without using any of it, and links the same libraries. Rejected: a package for sharing and photos, as [the audit](../audits/5-iphone/README.md) suggested. It would have saved those 16 KB and needed the framework's insides for its sheets.
- *Chosen: a picked file stays open to the app until it ends.* Rejected: a stream, or an object to dispose. Either is another API than the desktop's, and the mistake it invites, reading the path later, shows only on a real phone: a simulator doesn't enforce the rule.
- *Chosen: files are opened where they are.* Rejected: copies, which need no such care, but an app could then not save to what it opened.
- *Chosen: feedback goes by the pointer that caused it,* and is part of `PlatformConventions`. Rejected: having the skin play it, as each skin and each app's own controls would have to know which pointer it was.
- *Chosen: the fold is one strip.* Rejected: a list of every region UIKit reserves. The others are the camera and the status bar, which the safe area already covers.

### Decisions on windows

- *Chosen: SDL makes each window, on a display of its own.* Tried first with two scenes in a simulator. SDL takes a scene when it makes a window, and one check stands in the way, in the SDL this ships with and in the newest. Rejected: a `UIWindow`, a view and a Metal layer of our own for every further scene. A bare one opened, but touches, the pencil, the pointer, keys, text and sizes would have needed a second path beside SDL's, and so would every feature after them. Rejected: an SDL built here without the check. It runs the same code and adds a build to every update.
- *Kept safe as SDL changes:* the binary is pinned. If its scene delegate goes, one window works as before. If its way of adding a display goes, opening a second window fails and says so. Once SDL drops the check, `SceneDisplays` can go.
- *Chosen: an app says what a window shows with one string.* Rejected: a dictionary the system would keep, as `NSUserActivity` has. An app has its own store for the rest, and the string finds it.
- *Chosen: a window that isn't seen is `Minimized`.* Rejected: a state of its own, which every app would have to treat the same way.
- *Chosen: without a handler for `WindowRequested`, a scene the person opens goes again and the app's window comes forward.* Rejected: showing it empty, or opening a copy of the first window, which the app didn't write for.
- *Chosen: a second window on an iPhone throws.* Rejected: showing it in place of the first, which hides a window the app believes is seen.

## The status bar

Its text is light or dark by the window's background. SDL owns the view controller that UIKit asks, so the window adds the method to SDL's class. Each window answers for its own.

## What it costs

Measured over 10 seconds in the simulator on an M-series Mac, with the Phone sample.

| | Processor | Woken |
| --- | --- | --- |
| Nothing changes | none measurable | about once a second |
| A clock redraws once a second, Native AOT | 0.5 % of a core | |
| The same on the ordinary runtime | 1 %; 8 % before the loop slept in the system's | |

While a list coasts, frames come 16 to 17 ms apart, with a rare one of 26 to 66. Under Native AOT the app has 20 MB of memory of its own. The simulator draws at 60 Hz with the Mac's GPU, so a phone's own numbers are still to be measured.
