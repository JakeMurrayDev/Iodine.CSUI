# iPhone and iPad

What is different on iOS, and why. What an iPhone app needs altogether, and what comes next, is in [audit 5](../audits/5-iphone/README.md). How the libraries and `Info.plist` get into an app is in [packaging](ios-packaging.md).

Drawing, text, layout, signals and components are the same code as on the desktop: a Metal layer tagged sRGB, or [extended sRGB](colour.md) for wide colour and HDR, and CoreText for finding fonts. This page is about the parts that meet the system.

![Galley on an iPhone 18 Pro, clear of the camera, its stove leaning, with a bar at the foot that pulls up](../assets/iphone-galley.png)

## Starting

iOS starts an app itself, and only then may it open a window. So an iPhone app's `Main` is `Platform.Launch(Run)`: SDL starts the app through its own scene delegate, then calls `Run`, which opens a window and runs the loop as on the desktop. On the desktop `Launch` just calls `Run`, so one `Main` does for both.

- **The app's `Info.plist` names SDL's scene delegate.** An app built with the iOS 27 SDK that has no scene manifest crashes at launch.
- **`Run` is called once,** for the first scene. A further one is [a window](#several-windows) the app opened or is asked for. A second display is left to the system, which mirrors the device on it until the app has a window for it.
- **What is behind the drawing has the window's background.** An empty Metal layer is black, so half a second of black stood between the launch screen and the first frame. `SetBackground` paints the window, the controller's view and the Metal view, which also show at the edges while the phone turns.
- **The app ends when `Run` returns.** UIKit's loop never does, so an app that called `Platform.Quit` stayed on the screen, black, with no window. `Launch` ends the process, as returning from `Main` does on a desktop. Apple asks apps not to quit by themselves, so an iPhone app has no Quit.
- **Native libraries are frameworks.** .NET doesn't look inside an app's `Frameworks` folder, so `AppFrameworks` finds SDL and HarfBuzz there, and `GpuContext` gives Silk.NET the path of wgpu.
- **wgpu is built here,** by [eng/ios/build-wgpu.sh](../../eng/ios/build-wgpu.sh). Silk.NET's package has none for iOS, and the first iOS builds wgpu-native published have another API than its bindings. The script pins the commit the desktop library matches, which lies between releases: the tag `v0.19.4.1` has the same wgpu but older structs, and aborts at the first render pass.

### Older versions

Apps run on iOS 15 and later. A class or a method that a newer iOS added is asked for by name first (`ObjC.Responds`, `ObjC.ObjectsRespond`), and what it does is left out or done the older way. Sending a message that an object doesn't have ends the app, and no test on this year's simulator shows it. So [a script](../../eng/ios/check-availability.py) looks up every Objective-C name and system function in the code in the headers of Xcode's SDK, in two seconds, and fails for one that is newer than iOS 15 unless `eng/ios/newer-names.txt` says how its file does without. CI runs it.

> **The check: how it was decided.**
> - *Rejected: running on an older simulator.* It finds only what is called while it runs, and a pen's squeeze or a drag isn't called there. Each version is also a download of several gigabytes.
> - *Rejected: Apple's own bindings, whose analyzer warns of this.* The libraries are built for every platform at once and call the Objective-C runtime by name.
> - *What it doesn't see:* the values of enumerations, which are numbers here, and whether the code asks before the call, which the list only claims.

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
- **The phone locks by itself as it is set to,** with the app in front too, unless what it shows [asks for the screen to stay on](shell.md#when-the-screen-sleeps).
- **`Platform.MemoryLow`** comes when iOS is short of memory. The framework trims its arrays as [an idle app does](tools.md#tools-accessibility-testing-the-inspector-and-idle-memory), however full they are, lets go of every texture that blurs and glass are made in, and collects garbage after the handlers, as what they let go of isn't free until then.

## Links and documents

`Platform.Opened` has the URL of a link the app takes, or the path of a document. What the app was started with waits for the first handler. iOS gives it only once, as the scene connects, which is before the app has built anything.

Web links the app takes for its own (universal links) come the same way, at launch and while it runs.

- **The request says for which window:** the one whose scene the system passed it to. A scene that has no window yet keeps it until the app has opened one there.
- **A document can be read at once.** Only the URL object the system passes carries the leave to use a file outside the app's folder: SDL hands on a path, and even a URL made from that one has none. So the framework takes it from the scene itself and holds it as it does for [a picked file](#files-sharing-and-photos).

## Several windows

`new PlatformWindow(…)` opens a further window on an iPad as on a desktop. Each is a scene of the system's, which the person can move, tile, put away and close, and open from the system as well. `Platform.SupportsMultipleWindows` says beforehand whether it goes: on an iPhone a second window throws.

| What happens | What the app sees |
| --- | --- |
| The app opens a window | It is there at once, `Minimized` until its scene has come: about 0.1 s later in a simulator. One the system refuses closes, with a line in `Diagnostics` |
| The person asks the system for one | `Platform.WindowRequested`. The first window opened there is the one they see |
| The system brings back a window after the app has ended | The same, with the window's `RestoreKey`. The first window opened at the start has the key of whichever scene the system started the app in |
| The person puts a window away, or another takes its place | `State` is `Minimized`, and `StateChanged`. It draws nothing and its display link rests |
| The person closes a window | `Closed`. iOS asks nobody first, so there is no `CloseRequested` |
| The app closes a window | Its scene goes. The one used before comes forward, or the one the app has just asked for. If the scene hadn't come yet, it goes as it comes |
| The app quits with `Platform.Quit` | The system keeps its windows, and brings them all back at the next start |
| The last window closes | The app ends if it doesn't handle `WindowRequested`. If it does, `Run` goes on, and pressing its icon asks for a window. iOS itself ends an app once it keeps no window of its to reopen, as if the person had swiped it away; the icon then starts it afresh. `Background` comes first, so what is saved there is safe. On an iPhone the app ends either way |

- **Every window is SDL's own.** `UIKitScenes` answers the calls SDL's scene delegate gets, `SceneBook` keeps which window is in which scene, and `SceneDisplays` has SDL make a window in one. SDL allows one window for each display, so each further window gets a display that is a stand-in for the device's own. Touches, the keyboard, insets and the display link are each window's as they were.
- **`PlatformWindow.Scenes.cs` is where a window finds its native parts:** the `UIWindow`, SDL's view controller, its view and its Metal view. A window can be given another scene while it lives, so nothing holds on to one.
- **The window in front** is where dialogs, the share sheet and haptics go when no window is named, and where keys go. Every scene seen is active and has a key window, so neither says which is in use. The system draws one of them as active, and UIKit has that in a trait. Before iOS 17 there is no word of a change to it: a press or a scene coming forward tells. A window on another display takes no input and is never the one in front.
- **The keyboard is taken back from the app's own windows only.** Another `UIWindow` in the scene, such as a library's to sign in, keeps the keys UIKit gave it. As the app comes back, SDL gives the focus only to the window that had it before, which may have closed, so the framework gives it to the window in front.
- **VoiceOver's cursor is told to every window,** and the windows share one node store. Only the window that has the node acts.
- **A window counts as seen for about a second after another covers it,** as the system says it left the screen only once its animation is over. So when a window closes, the next is asked for whether or not it counts as seen. Before, a window opened and closed at once left the Home Screen. The scene is asked to go first and the next to come second: the other way round, the system kept a scene that lay over the next, and said nothing.
- **A sheet belongs to its window.** Its task completes as cancelled when the window closes under it.
- **`WindowOptions.ExternalDisplay`** opens a window for a connected display, on an iPhone too. It waits, minimized, until there is one. Once the last of them closes, the system shows the device's own screen there again.
- **The sizes a window may have** (`MinimumSize`, `MaximumSize`) and its title are passed on to the scene. A size that is cleared gives the scene back the one it came with.
- **`State` can be set to `FullScreen` or back while nobody sees the window,** and in its options. It shows once the window does.

### When a scene comes and goes

A scene belongs to a session, which has the identifier and the restore key and outlives it. iOS says that a session was discarded with `application:didDiscardSceneSessions:`, and that isn't always the end of a window. Seen on an iPhone and an iPad with iOS 27.3, in simulators:

| What happened | What UIKit says, in this order |
| --- | --- |
| The person closes a window they see | The scene leaves the screen, it disconnects, its session is discarded |
| An app is killed in front, having never been away, and is started again on an iPhone | The scene connects and shows. Then, on the fourth start after the app was installed and every second one after that, *its own* session is discarded: the same identifier and the same object, with the scene in it. It isn't among `openSessions` for the rest of that run |
| The same on an iPad with several windows | A window the person had used before connects and shows. Then the session of the one that was in front is discarded, which has no scene |
| The app was away before it was killed, quit by itself, or was installed over an older one while it ran | The scene connects and shows. Nothing is discarded |

- **So a session whose scene is there keeps its place.** A window closes once its session was discarded and its scene is gone, whichever is said first. What is said before the app has opened its window doesn't count: it is said of the last run. Before, the window of such a start had no title and no restore key, and didn't hear that it went away.
- **A scene that is there is asked for its session.** Only for one the system took away does the framework look among `openSessions`.
- **The system saves a restore key as its window goes away.** One set since then is lost when the app is killed in front, and the window comes back without it. In a run whose own session was discarded it saves none at all: the start after that one has no key, and the one after that has it again if the app was away before.
- **Not seen: a person swiping the app away,** which nothing but a finger does in a simulator. UIKit's header promises the word of it shortly after the next start, so it comes before or after the scene connects, and a place is kept in both.

An app that wants one window sets `IodineMultipleWindows` to `false` in its project, or writes the scene manifest in its own `Info.plist`.

## What the system covers

`PlatformWindow.Insets`: the safe area on each side, and how far up the keyboard reaches. A node keeps clear of them with [`SafeArea()`](layout.md), and the root does by itself.

![The Phone sample with the keyboard up: the list above it is shorter, and the text field has the caret](../assets/iphone-keyboard.png)

- **Every side is separate.** An iPhone Duo has 84 points at the right and none at the top, where the status bar stands on its side.
- **Presses on a bar.** One that keeps clear of an edge and is drawn as something, by a fill, a border, glass or a blur, keeps the presses on it; a clear one lets them through to what it lies over. Scrolling and drops go through both. The [layout document](layout.md) has the rule.
- **Corners.** iOS 26 says how much more a row along the top or bottom needs at its ends to clear the round corners, and a column at the side at its. They are `Insets.RowCorners` and `Insets.ColumnCorners`, and `SafeAreaEdges.RowCorners` and `ColumnCorners` for a node. The root keeps clear by the column's: on most devices that is the safe area itself, but an iPhone Duo's outer screen has no inset at the top and a round corner there, for which UIKit asks 17 points. On an iPad the row's differ from one start of the app to the next, 5.5 or 9.5 points on an iPad Air: UIKit says so.
- **The fold.** While an iPhone Duo is held partly folded, `Insets.Fold` is the strip to divide the window at, and null otherwise (iOS 27.1). `window.Fold` is the same as a signal. Popups stay on their anchor's side of it. Nothing else moves by itself: whether a screen becomes two panes is the app's to say.
- **A view nobody sees asks for both.** UIKit calls `layoutSubviews` again on a view that asked while it was laid out, so `UIKitRegions` notes them there and a frame only reads its notes.
- **They are read as a frame starts,** so a frame never has the insets of one place and the size of another for longer than UIKit does itself: an iPhone Duo reports one odd set as it unfolds.
- **The keyboard is followed, not predicted.** iOS announces the keyboard's last frame, a length and a curve that no document explains. A hidden view tied to UIKit's `keyboardLayoutGuide` is moved with the keyboard by UIKit, so where it is drawn is where the keyboard is, on each frame, also while the phone turns. The window goes on asking until it has stood still for 200 ms and ten frames. The slide begins once the pass that caused it is over, and UIKit takes 300 ms of that pass to load the first keyboard in a simulator: by time alone it would look at rest before it had set off.
- **SDL's own answer is off.** It pushes the whole window up, top bar and all, if the text area it was given would be covered. It is given one without height.
- **A keyboard the person puts away** takes the focus with it, so that a tap in the same field brings it back. One that goes because a hardware keyboard was connected doesn't.

## Fingers

SDL's mouse made from the first finger is off, as it turns a touch that iOS takes back into a click. Each finger comes with a number, the lowest free from 1. How presses, scrolling and pinching share them is in [text and input](text-input.md).

- **An event says when it happened.** Touches wait for the frame before them, some longer than others, so a fling measured from when they were handled would coast at the wrong speed. SDL's clock starts when it does, so the time is counted back from now.
- **Taps are counted here,** as iOS counts none for a window that takes raw touches: within 350 ms and 40 points of the last.
- **UIKit's pinch is a trackpad's only.** It sees one in two fingers on the glass as well, which the window has already made a pinch of.

## Text

UIKit edits our text itself. A view with nothing in it (`UIKitTextInput`) lies over the field that has the focus and speaks `UITextInput` for it: UIKit reads the text around the caret, asks where each character is drawn, and says what to replace. The keyboard, autocorrection, input methods, dictation, the space bar's caret, the handles, the loupe and the edit menu then work as on a text view of the system's. SDL's hidden field, which never saw the text, isn't used on iOS.

- **One interface.** The window gives its host an `ITextInputClient`: the text, the selection, what is being composed, where each place is, and the edits. A host whose `EditsText` is true follows it after each frame. Fields, areas, rich text, passwords and selectable text are all that one client, so nothing but [the view](../../src/Iodine.CSUI.Core/UIKitTextView.cs) knows UIKit, and the desktop's tests drive the same interface.
- **The view's coordinates are the text's.** Its bounds start where the field is scrolled to, so what UIKit drew stays at its characters while the field, or a list around it, scrolls. The view reaches 16 points above and below the field and 10 beside it, for the handles, except on a side where more words are hidden: there it cuts the highlight off at the field's edge.
- **UIKit draws the caret, the highlight and the handles; the framework draws the words** and the line under what is being composed. The window leaves its own caret and highlight out while the host edits.
- **UIKit is told only what it didn't do.** After an edit it asked for, it knows. A change by the app, an undo, or an edit a filter made something else of, it is told of. As it hears of one, it may try to put a correction it had in mind in place, at a selection that is no longer there: that isn't done. When the focus goes from one field to the next, it is, in the field that was left, however many the focus was in between.
- **UIKit asks where the caret is only when it hears that the selection changed.** So it hears that too when the text is the same and is drawn elsewhere: a password shows its characters, a word before the caret grows, a line wraps anew. `ITextInputClient.Layout` is a number for where the lines and the selection's ends are. A frame after typing finds it as the edit left it, as UIKit, told of a change in the middle of a syllable, would forget the syllable.
- **A place at a soft wrap is two places,** the end of one line and the start of the next, and UIKit's positions are one number. The view says which it means: the place it just gave for a finger or a line's end, or else the side the field's own caret is on.
- **A disabled field that keeps the focus** (`FocusableWhenDisabled`) isn't followed: no keyboard, no caret, and nothing is typed, corrected or pasted.
- **What only takes keys shows no bar.** A menu goes to the item typed, so it has the keyboard's text without an on-screen keyboard. An iPad would show its bar with dictation alone at the bottom then, so the view gives it no groups until text is edited again.
- **A hardware keyboard's keys** come twice: to SDL, and to the view. The view gives the framework every key first, except those the text would take, which stay UIKit's: it repeats them, and pastes without asking. `KeyEcho` counts each key once.
- **Enter** is a key first, with what is held with it, and then text, without; held down, only the text comes again, and after a quick press it comes when the key is up. `HeldEnter` keeps the two together, so Shift+Enter held down goes on starting lines and doesn't send the message.
- **Return** goes to the field and what is around it as Enter. If nobody wants it, a field whose key says Next passes the focus on, and another field of one line puts the keyboard away. Held down, it does that once.
- **What a field holds** is said with [`Traits`](text-input.md#on-screen-keyboards).
- **Text to read** gets handles and Copy too: a finger held on `Selectable()` text chooses the word under it. No keyboard comes.
- **Where no keyboard comes,** for text to read or a menu that letters jump in, an iPad would still show its microphone in a corner of the screen, over the app. The view gives it an empty `inputAssistantItem` there, and a field keeps what UIKit puts beside its keyboard.
- **A touch is the text's** if it is on the field that has the focus, or by a handle. Any other goes to the framework, as before, also when it begins a scroll of what is around the field.

![The Text page: a word chosen in text to read, with the system's handles and menu](../assets/iphone-text.png)

> **Decisions for text**
> - *Kept: `UITextInteraction`.* It brings the gestures, the loupe, the handles and the menu in one object, on every iOS from 13. The newer parts, `UITextSelectionDisplayInteraction` and `UIEditMenuInteraction`, leave the gestures to us. It makes the first of those itself from iOS 17, but turns it on only once a finger has chosen something, so a field that took the focus showed no caret: the view turns it on.
> - *Rejected: our own caret and highlight under UIKit's handles.* Two owners of one selection are a frame apart, and the highlight moves under the handle.
> - *Kept: UIKit's positions and ranges are AccessKit's classes.* VoiceOver edits through the same view, and AccessKit reads the positions it is given.
> - *Kept: one view for the window.* One for each field would let the system fill in a name and a password at once, but it would have to know of fields that aren't on the screen.
> - *Rejected: inline predictions.* The grey words after the caret would have to be drawn by us as text that isn't there. They are off; the bar above the keyboard has the same words.

## Pasting

iOS asks the person each time an app reads what another app copied, unless they pressed something of iOS's own. The edit menu's Paste is one such thing, and ⌘V while a field has the focus another. For a button in an app's layout, [`PasteButton`](text-input.md#on-screen-keyboards) makes a node one: from iOS 16 a `UIPasteControl` lies over it, in the node's background, text color and corners.

- **It is clipped as the node is,** and hidden while anything lies over the node, as a view of the system's shows through all that is drawn.
- **It is faint while there is nothing to paste** of the kinds it takes. UIKit asks its target, which has to answer `canPasteItemProviders:`; without that the button stayed faint for good.
- **The kinds are MIME types,** as on the rest of the clipboard. What was copied is loaded off the main thread, as it may come from another device.

## VoiceOver, Voice Control and Switch Control

They read the window through [AccessKit](tools.md)'s adapter for UIKit, as screen readers do on the desktop. What is different here:

- **The methods are on SDL's view, put there by us.** AccessKit can subclass the view itself, but a view that names its accessibility elements hides its subviews, and a native view among the drawing (the paste button, a map) would be silent ([AccessKit 883](https://github.com/AccessKit/accesskit/issues/883)). `WindowAccessibility.AddNativeView(view, first)` names one beside the drawn elements, and `RemoveNativeView` ends that. [Hosted views](glass.md#what-a-screen-reader-finds) are named so while they show.
- **A field that has the focus is read and edited through the text's view.** AccessKit points VoiceOver at it.
- **Scrolling by a page** with three fingers moves the innermost view that can go that way, and says so. A node offers it as `AccessAction.ScrollUp`, `ScrollDown`, `ScrollLeft` and `ScrollRight`.
- **The cursor brings what it reaches into view.** AccessKit's adapter names rows that are scrolled out of sight, but doesn't scroll to them.
- **The two-finger scrub is Escape,** which closes a dialog, a menu or a drawer.

## A trackpad and a mouse

`UIKitScroll`. SDL reads a mouse's wheel from the game controller framework and hears no trackpad at all. The window has two of UIKit's pan recognizers instead, one that hears only trackpads and one that hears only wheels.

- **A trackpad scrolls as a finger does.** UIKit says when the fingers move, when they lift and how fast they went, and adds no momentum of its own, where macOS goes on scrolling for them. So the view follows the fingers and coasts with [the fling and the spring it has for a finger](text-input.md#a-trackpads-fingers). Fingers laid on the trackpad stop a view that coasts.
- **A wheel steps,** each notch gliding as on the desktop, without coasting or stretching.
- **iPhone Mirroring** sends the same events by Apple's documentation, which hasn't been tried.

`UIKitPointer`. An iPad's pointer is a circle until something gives it another shape. UIKit asks for each place it comes to, and the node there answers.

- **`Cursor` gives it a shape:** the I-beam over text, as tall as the text's line, a cross, and arrows around the circle for resizing and moving. The system has no hand and no sign for what isn't allowed, so its circle stays there.
- **`PointerEffect` has it do something with the node:** become a highlight behind it, lift it, or grow it a little. `Automatic` is a highlight up to 160 by 60 points and grows what is larger. A node has none unless it asks, since rows of a list shouldn't. Off iOS it does nothing.
- **UIKit moves a view, and a node has none.** So one stands where the node is: a clear one for a highlight, which the node shows through, and a picture of the node for a lift or a hover. The picture is read back from the GPU as the pointer arrives, which holds the UI thread for some 3 ms in a simulator. It is made again as the node changes, such as while it is pressed or as a view's edge cuts it off, at most every 50 ms and only until the pointer leaves. A node that only moves, as in a list that scrolls, keeps its picture, and one that changes its size shows the last one until the next is due.
- **UIKit asks with every move.** It is given the same region again while the answer stays, or the highlight would leave the node and come back.

> **The pointer: how it was decided.**
> - *Chosen: a picture of the node, over a view that the node is drawn into.* A live view would need a Metal layer for each node with an effect. A picture costs a read of the node's pixels.
> - *Rejected: a clear view for a lift and a hover too.* The node is drawn under the view and doesn't rise or grow with it.
> - *Chosen: the effect before the cursor,* where a node has both. An effect that becomes the node has no shape left to give.

## The Pencil

`UIKitPen`. SDL passes on one sample of a Pencil for each frame, and neither the squeeze nor the double tap. A gesture recognizer that recognizes nothing hears the Pencil's touches beside SDL's view, with all samples between two frames and the ones UIKit predicts; another hears it hover; and a `UIPencilInteraction` hears its side. Before iOS 17.5 it hears only the double tap, and not where the Pencil was. What events have of it is the same for every pen: [pens](text-input.md#pens).

- **The Pencil presses as a finger does** (`PlatformConventions.PenTouches`): it scrolls what it drags, and a tap chooses as it lifts. A node that draws takes the drag with `.OnPan`, so it doesn't scroll there.
- **When the system takes a touch back** for a gesture of its own, the recognizer fails, and the press is canceled.
- **`PenSettings`** has two of the person's choices: whether only the Pencil draws, and whether to show a tool's effect under a Pencil that hovers.

> **The Pencil: how it was decided.**
> - *Chosen: a recognizer beside SDL's view, over replacing the view's own touch methods.* SDL's class changes with SDL, and a second change to the same methods, as an accessibility adapter makes, would depend on which came first.

## Drags between apps

`UIKitDrag`, behind the same [`Draggable`, `DragOut` and `OnDrop`](services.md) as on the desktop. UIKit sees one view, so each of its questions goes to the nodes: what is under the finger, what it looks like, and whether anything there takes what is dragged.

- **The system has the drag from its start,** not only once it leaves the window as [on the desktop](shell.md): a finger holds a node with a `DragOut`, UIKit lifts a picture of it, and moving on drags it. Further nodes tapped with another finger join the drag. An iPhone has all this too.
- **Nodes of the app get the payload itself,** as from any drag of its own. UIKit's item holds it (`localObject`), so a drag may also end in another window of the app, and what a lift gave goes with the item: UIKit doesn't say when a lift comes to nothing. A target that takes files or text from anywhere gets what `DragOut` gave for others.
- **What another app drags** is known by its kind while it hovers, also as more items are tapped into it, and fetched after the drop, on a thread of UIKit's. A file is moved to a folder of its own among the temporary files before the target hears of it, as UIKit deletes it at once. It is the app's to move or delete.
- **A promised file** (`DragData.Promise`) is written only as another app takes the drop, once, and [deleted a week later](shell.md#native-app-shell-windows-menus-dialogs-the-tray-notifications-and-drags-between-apps).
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
- **Photos.** `MediaPicker.Pick(MediaKinds.All, limit: 5)` shows the system's picker, which needs no permission: the app sees only what is picked. It returns items with nothing loaded yet. `LoadImage(maxSide)` decodes one off the UI thread straight to that size, upright, at most two at once, in sRGB or with [its own colours and light](colour.md#photos) if asked for; for a video it is the first frame. `Save(folder)` copies the original. On a desktop the same call opens a file dialog.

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
- *Chosen: two windows with the same string are two windows.* Each gets a scene, and both come back. Rejected: bringing the first forward in place of opening the second, as `new PlatformWindow` would then return a window that isn't the one seen. An app that wants one of each looks among its windows and calls `Activate`.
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

While a list coasts, frames come 16 to 17 ms apart, with a rare one of 26 to 66. Under Native AOT the app has 20 MB of memory of its own. Typing, selecting, scrolling a field that has the focus and moving the space bar's caret leave nothing for the garbage collector, UIKit's side included: the sample's `check-text` counts it in a Release build. The simulator draws at 60 Hz with the Mac's GPU, so a phone's own numbers are still to be measured.
