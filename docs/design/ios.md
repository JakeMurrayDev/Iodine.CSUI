# iPhone and iPad

What is different on iOS, and why. What an iPhone app needs altogether, and what comes next, is in [audit 5](../audits/5-iphone/README.md). How the libraries and `Info.plist` get into an app is in [packaging](ios-packaging.md).

Drawing, text, layout, signals and components are the same code as on the desktop: a Metal layer tagged sRGB, and CoreText for finding fonts. This page is about the parts that meet the system.

![Galley on an iPhone 18 Pro, clear of the camera, its stove leaning, with a bar at the foot that pulls up](../assets/iphone-galley.png)

## Starting

iOS starts an app itself, and only then may it open a window. So an iPhone app's `Main` is `Platform.Launch(Run)`: SDL starts the app through its own scene delegate, then calls `Run`, which opens a window and runs the loop as on the desktop. On the desktop `Launch` just calls `Run`, so one `Main` does for both.

- **The app's `Info.plist` names SDL's scene delegate.** An app built with the iOS 27 SDK that has no scene manifest crashes at launch.
- **`Run` is called once,** for the first scene. SDL leaves a second display to the system, which mirrors the phone on it.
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
- **120 Hz for three seconds after a touch**, about as long as a flung list coasts. Otherwise the system chooses the rate. The app's `Info.plist` must have `CADisableMinimumFrameDurationOnPhone`, or an iPhone stays at 60.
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
- **SDL says everything twice**, from the scene and from a notification. Only a change of state is passed on.
- **`Platform.MemoryLow`** comes when iOS is short of memory. The framework trims its arrays as [an idle app does](tools.md#tools-accessibility-testing-the-inspector-and-idle-memory), however full they are, and collects garbage after the handlers, as what they let go of isn't free until then.

## Links and documents

`Platform.Opened` has the URL of a link the app takes, or the path of a document. What the app was started with waits for the first handler. iOS gives it only once, as the scene connects, which is before the app has built anything.

Web links the app takes for its own (universal links) come the same way, at launch and while it runs.

## What the system covers

`PlatformWindow.Insets`: the safe area on each side, and how far up the keyboard reaches. A node keeps clear of them with [`SafeArea()`](layout.md), and the root does by itself.

![The Phone sample with the keyboard up: the list above it is shorter, and the text field has the caret](../assets/iphone-keyboard.png)

- **Every side is separate.** An iPhone Duo has 84 points at the right and none at the top, where the status bar stands on its side.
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

## A trackpad and a mouse

`UIKitScroll`. SDL reads a mouse's wheel from the game controller framework and hears no trackpad at all. The window has two of UIKit's pan recognizers instead, one that hears only trackpads and one that hears only wheels.

- **A trackpad scrolls as a finger does.** UIKit says when the fingers move, when they lift and how fast they went, and adds no momentum of its own, where macOS goes on scrolling for them. So the view follows the fingers and coasts with [the fling and the spring it has for a finger](text-input.md#a-trackpads-fingers). Fingers laid on the trackpad stop a view that coasts.
- **A wheel steps,** each notch gliding as on the desktop, without coasting or stretching.
- **iPhone Mirroring** sends the same events by Apple's documentation, which hasn't been tried.

`UIKitPointer`. An iPad's pointer is a circle until something gives it another shape. UIKit asks for each place it comes to, and the node there answers.

- **`Cursor` gives it a shape:** the I-beam over text, as tall as the text's line, a cross, and arrows around the circle for resizing and moving. The system has no hand and no sign for what isn't allowed, so its circle stays there.
- **`PointerEffect` has it do something with the node:** become a highlight behind it, lift it, or grow it a little. `Automatic` is a highlight up to 160 by 60 points and grows what is larger. A node has none unless it asks, since rows of a list shouldn't. Off iOS it does nothing.
- **UIKit moves a view, and a node has none.** So one stands where the node is: a clear one for a highlight, which the node shows through, and a picture of the node for a lift or a hover. The picture is read back from the GPU and made again as the node changes, such as while it is pressed, at most every 50 ms.
- **UIKit asks with every move.** It is given the same region again while the answer stays, or the highlight would leave the node and come back.

> **The pointer: how it was decided.**
> - *Chosen: a picture of the node, over a view that the node is drawn into.* A live view would need a Metal layer for each node with an effect. The picture costs one read of the node's pixels as the pointer arrives.
> - *Rejected: a clear view for a lift and a hover too.* The node is drawn under the view and doesn't rise or grow with it.
> - *Chosen: the effect before the cursor,* where a node has both. An effect that becomes the node has no shape left to give.

## The Pencil

`UIKitPen`. SDL passes on one sample of a Pencil for each frame, and neither the squeeze nor the double tap. A gesture recognizer that recognizes nothing hears the Pencil's touches beside SDL's view, with all samples between two frames and the ones UIKit predicts; another hears it hover; and a `UIPencilInteraction` hears its side. What events have of it is the same for every pen: [pens](text-input.md#pens).

- **The Pencil presses as a finger does** (`PlatformConventions.PenTouches`): it scrolls what it drags, and a tap chooses as it lifts. A node that draws takes the drag with `.OnPan`, so it doesn't scroll there.
- **When the system takes a touch back** for a gesture of its own, the recognizer fails, and the press is canceled.
- **`PenSettings`** has two of the person's choices: whether only the Pencil draws, and whether to show a tool's effect under a Pencil that hovers.

> **The Pencil: how it was decided.**
> - *Chosen: a recognizer beside SDL's view, over replacing the view's own touch methods.* SDL's class changes with SDL, and a second change to the same methods, as an accessibility adapter makes, would depend on which came first.

## Drags between apps

`UIKitDrag`, behind the same [`Draggable`, `DragOut` and `OnDrop`](services.md) as on the desktop. UIKit sees one view, so each of its questions goes to the nodes: what is under the finger, what it looks like, and whether anything there takes what is dragged.

- **The system has the drag from its start,** not only once it leaves the window as [on the desktop](shell.md): a finger holds a node with a `DragOut`, UIKit lifts a picture of it, and moving on drags it. Further nodes tapped with another finger join the drag. An iPhone has all this too.
- **Nodes of the app get the payload itself,** as from any drag of its own. UIKit's items carry only a number, by which it is found again, so a drag may also end in another window of the app. A target that takes files or text from anywhere gets what `DragOut` gave for others.
- **What another app drags** is known by its kind while it hovers, and fetched after the drop, on a thread of UIKit's. A file is moved to a folder of its own before the target hears of it, as UIKit deletes it at once. It is the app's to keep or delete.
- **A promised file** (`DragData.Promise`) is written only as another app takes the drop.
- **The other app names its files,** so [the name is made safe](shell.md) before it becomes a path.
- **A drag of the app alone,** `.Draggable` without `DragOut`, stays the framework's own, with its preview.

> **Drags between apps: how they were decided.**
> - *Chosen: the system's drag from the start, over the app's own until it leaves the window.* UIKit has no call that hands it a drag midway: it starts one from a touch it has followed itself. So `DragOut` is asked as the node is lifted, and the app's `preview` isn't used.
> - *Chosen: where the drop goes is settled at the drop.* The data comes later, and by then the list under it may have moved.

## Long-press menus

`UIKitMenu`. [`NativeContextMenu`](shell.md) on a node is the system's own menu there: a long press lifts a picture of the node and opens it, with a title, symbols, submenus, and items that are checked, disabled or destructive. A secondary click with a mouse or a trackpad opens it too.

- **An app chooses by what it puts on the node.** `NativeContextMenu` is the system's; the headless `ContextMenu` is drawn by the app and opens by a long press as well.
- **One hold has one meaning.** The innermost node under the finger that does something with a hold decides, whether it is a native menu, an `.OnLongPress` or a drag. What is outside it doesn't hear of it, and text keeps the hold for selecting.
- **On one node, a menu and a `DragOut` go together,** as in the system's own apps: the hold opens the menu, and moving on closes it and drags. A node's own `.OnLongPress` wins over both.
- **Once the system has the finger,** the press is canceled: no click, no scrolling. A press that already scrolls or drags opens nothing.

> **Long-press menus: how they were decided.**
> - *Chosen: two methods on the node, over a setting that swaps every context menu for the system's.* A drawn menu can hold anything a node can, such as a row of colors, which a native one can't show. Whoever writes the menu knows which it is.
> - *Chosen: the innermost node wins.* If the system's menu came first anywhere, a card with a native menu would swallow the long press of a control inside it.

## The status bar

Its text is light or dark by the window's background. SDL owns the view controller that UIKit asks, so the window adds the method to SDL's class.

## What it costs

Measured over 10 seconds in the simulator on an M-series Mac, with the Phone sample.

| | Processor | Woken |
| --- | --- | --- |
| Nothing changes | none measurable | about once a second |
| A clock redraws once a second, Native AOT | 0.5 % of a core | |
| The same on the ordinary runtime | 1 %; 8 % before the loop slept in the system's | |

While a list coasts, frames come 16 to 17 ms apart, with a rare one of 26 to 66. Under Native AOT the app has 20 MB of memory of its own. The simulator draws at 60 Hz with the Mac's GPU, so a phone's own numbers are still to be measured.
