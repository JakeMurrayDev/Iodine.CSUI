# Platform and the native app shell

## Platform: windows and the event loop

Windows, input, the clipboard and cursors come from SDL3, through ppy's SDL3-CS bindings. These are the raw C API: blittable pointers and structs, no marshalling stubs, so they compile under Native AOT without warnings. SDL3 replaced GLFW (through Silk.NET.Windowing and Silk.NET.Input). Rendering still uses Silk.NET's WebGPU bindings. From SDL the framework takes:
- key events that carry their modifiers and the OS's own key repeat, and click counts from the system's double-click time and distance, so the window no longer emulates any of them;
- typed text as UTF-8, decoded into whole code points (a typed 😀 is one `TextInputEvent`), and an input method's text in progress as `CompositionEvent`, its selection converted from code points to UTF-16 offsets;
- system cursors, the clipboard, files and text dragged in from other apps, window focus, the pointer leaving the window, scale changes when a window moves between displays, and light or dark mode (`Platform.Theme`, `Platform.ThemeChanged`);
- trackpad pinches (`PinchEvent`), and, from AppKit as SDL queues each scroll on macOS, whether it is the fingers or the momentum after them and whether its deltas are precise, which SDL's wheel event doesn't carry;
- and, from AppKit itself on macOS, the accent colour chosen in System Settings (`Platform.AccentColor`, `Platform.AccentColorChanged`); on Windows it comes from the palette Windows keeps in the registry, with the lighter and darker shades Windows makes of it (`Platform.AccentShades`), and on Linux from the [desktop portal](#what-the-person-asks-for), null where the desktop gives none;
- from each OS itself, what the person asks of every app in its accessibility settings (`Platform.Preferences`, `Platform.PreferencesChanged`; see [below](#what-the-person-asks-for)). Apps read it as signals, through `Preferences`. On macOS that is less motion, more contrast and opaque surfaces from `NSWorkspace`, which posts a notification when one changes. The text size stays 1 there: macOS has none for every app, and the nearest thing, the size of the font AppKit gives for body text, can't be asked for. `NSFont` ends the process if CoreText made fonts before AppKit was loaded, which an app that makes its text system before its window does;
- the native handle for the WebGPU surface: a CAMetalLayer on macOS, the HWND on Windows, and the X11 window or Wayland surface on Linux.

**The loop sleeps.** Silk.NET's loop polled for events and called the app on every pass; measured idle, it kept a whole core busy while drawing nothing. `Platform.Run()` waits in `SDL_WaitEventTimeout` until one of these arrives:
- input from the OS;
- an action posted from any thread (`Platform.Post`, or the thread's `Dispatcher`);
- a timer falling due, or a wake asked for at a time (`Platform.WakeAt`, `Platform.WakeAfter`);
- a frame asked for (`window.RequestFrame()`, for animation).

It then delivers the input and raises `Frame` on each visible window, where the app draws if anything changed (`SignalWindow.Draw` returns at once when nothing did). A window that asked for a frame and presented one doesn't sleep at all on macOS and Windows: its present waits for the display (`Fifo`), which paces animation to the refresh rate. On Linux the loop [paces it](#frame-pacing-on-linux). One that asked but drew nothing waits a refresh interval, so a stray request cannot spin the loop. Hidden, minimized and fully covered windows don't draw, because on macOS presenting to a covered window can block for up to a second. While the user drags a window's edge, macOS and Windows run a loop of their own; SDL sends a live-resize expose for each step, and an event watch draws it, so the content follows the edge. On macOS each pass has an autorelease pool of its own, as nothing else empties what AppKit leaves in one while the loop runs.

**Text input follows focus.** A signal window turns text input on only while what has focus takes text: a text field, or a node in the focus path with `.OnTextInput`. Elsewhere keys arrive as keys alone, so an input method doesn't open over shortcuts such as Playground's **M**. The input method's candidate window opens under the caret's line, at the caret.

**Cursors.** `.Cursor(CursorStyle.Pointer)` sets the pointer's shape over a node and what it holds, unless something inside sets its own. Text fields show an I-beam. While a press is held, the node that took it keeps its cursor, so dragging a selection out of a field keeps the I-beam until release.

**Window events.** The pointer leaving the window ends hover. A window that stops being the active one ends any drag in progress, since the release will go elsewhere. `SignalWindow.IsWindowFocused` reports which.

Several windows can be open at once; they share one loop and one GPU device (the first window's). Each window keeps its own surface and renderer.

**Opening a window.** `SignalWindow.Open` makes a window with the app's content in it, and keeps the two together:

```csharp
var page = SignalWindow.Open(new WindowOptions { Title = "Notes", Size = new Size(900, 600) }, window => Notes(window));
page.Keymap = Keys;
Platform.Run();
```

- **What it does.** The window's input goes to the content, the content draws as the window's frames come, and it is disposed as the window closes, before the `Closed` handlers the app adds. `page.PlatformWindow` is the window. A second one shares the fonts of the one used last unless it is given others. The system's own are read once and kept, so an app on macOS that opens a window after its last has closed doesn't read them again.
- **Either end closes both.** `window.Close()`, the window's own button and `page.Dispose()` come to the same. Each may be called from the content's own handlers, builders, effects and cleanups: the window goes at the end of the pass. A builder may even dispose the window at once. A builder that throws closes the window again, and its error goes on.
- **After `Platform.Quit()`,** the windows opened this way that are still open close as `Platform.Run` returns, the newest first, so their cleanups run and their `Closed` is raised: a placement saved there is saved however the app ends. They aren't asked through `CloseRequested`, as quitting asks no one. A `PlatformWindow` the app made stays its own, for its `using` to dispose. An error in one keeps none of the others open and comes out of `Run` at the end.
- **Which are open.** `Platform.Windows` lists them in the order they opened, the window of [DevTools](tools.md#tools-accessibility-testing-the-inspector-and-idle-memory) among them, which is opened this way too. `Platform.ActiveWindow` is the one the keyboard goes to or, while another app has it, the one it went to last: the owner for a dialog, or where a command of the app's menu acts.
- **By hand,** make a `PlatformWindow`, `SignalWindow.Mount` the content in it, and pass its `Input` and `Frame` on, as an app does that draws in the window itself.
- **Checked** by `OpenedWindowTests`, which closes a stand-in for the window in three ways from six places and as the loop ends, and compares what is alive before and after. In real windows on macOS it was tried by hand, off the screen.

**Closing and quitting.** A window's close button raises its `CloseRequested`: without a handler the window closes, and with one the handler decides, so an unsaved-changes prompt can keep it open. That holds for the last window too: SDL's quit when the last window closes is turned off, and `Platform.Run` returns once no window is left.
- **Quitting asks.** The user's ways to quit raise `Platform.QuitRequested`: ⌘Q and the app menu's Quit, the Dock's Quit, the tray's Quit, the Exit item on Windows, and logging out. Without a handler, every window is asked as its close button would ask it, and the app ends when the last one has closed. With one, the handler decides, and `Platform.Quit()` ends the app at once, asking no one.
- **A closed window lets go.** At the end of the pass in which it closes, a window releases everything it holds: text input and macOS's secure keyboard entry, its renderer, its surface and its native window, whether or not the app disposes it. Before, each closed window kept its renderer, about 33 MB with a large image drawn, and one closed with a password field focused left secure entry on for the whole process.
- **Handlers can open and close windows.** The loop runs `Frame` and closes windows over a copy of the window list, kept between passes, so a `Closed` or `Frame` handler can dispose another window (an owner closing its palettes) without the loop skipping a window or running past the list.

- **A wake from another thread.** `Platform.WakeAt` and `WakeAfter` may be called from any thread: from another, the wake goes through `Post`, which wakes the loop to take it. Before, it went into the loop's queue directly. The queue isn't safe across threads, and a loop already asleep slept on: in the check, 2.5 s past the wake, until something else woke it.

`bench shell lifecycle` checks each of these in real windows, and CI runs it on macOS.

Measured on an Apple M5 Pro with a 120 Hz display, with `--exit-after 6` and `--latency 10`:

| | GLFW loop (Silk.NET) | SDL3 loop | SDL3 loop, Native AOT |
|---|---|---|---|
| CPU while idle (form or table, nothing changing) | 100.4% of a core | 0.0% (2 ms over 5 s) | 0.0% (2 ms over 5 s) |
| Animated grid (10,000 cells, 1% recoloured per frame) | not measured | 120 fps, 12.5% of a core | 120 fps, 13.7% of a core |
| Posted from another thread → loop awake | not measured | median 0.17 ms, p95 0.25 ms | median 0.15 ms, p95 0.23 ms |
| Posted → frame presented (hover restyle, 1,000 rows) | not measured | median 0.52 ms, p95 0.74 ms | median 0.41 ms, p95 0.59 ms |

The old loop was replaced before its animation and latency were measured. It used a whole core even idle, so its animation could cost no less. Rendering is unchanged: `verify` still finds identical frames across the models.

### Frame pacing on Linux

A window that has just presented begins its next frame a refresh after the last one began (`FramePacer`). The loop sleeps until then, reads the input that came meanwhile and only then draws, so a frame shows input from a fraction of a millisecond before it. A frame after a pause begins at once.

> **Decisions**
> - *Kept: the loop waits, not the driver.* A frame that began as soon as the last was presented read its input and then waited in `SurfaceGetCurrentTexture` for a surface. wgpu 0.19 takes a surface with a fence and waits for it on the CPU. If the compositor's GPU work on that surface isn't done at that moment, NVIDIA's driver sleeps 10 ms (`poll` with no files) before it looks again. The work was done 0.02 ms into that sleep at the median on Wayland and 0.2 ms on X11, 2.7 ms at most. At 180 Hz the sleep is nearly two refreshes: two frames came together, then none for two or three refreshes, and what they showed was that old.
> - *Kept: a grid.* The next time is a refresh after the last time, not after the frame's own start, so the timer's lateness doesn't add up to a missed refresh every few dozen frames.
> - *Kept: a wait moves the grid.* A frame that had to wait asked about when the compositor lets a surface go, so the next begins a quarter of a refresh past a later release. Over Wayland and X11 together, frames ran into the sleep 25 times in 9 runs of 6 s with that step, 46 in 9 with half a refresh, 35 in 9 with 0.62 of one and 36 in 8 with none.
> - *Kept: Linux only, and only where SDL knows the refresh rate.* macOS and Windows weren't measured, and a guessed rate would hold a faster display back. The rate is read again when the window changes display or the display its mode.
> - *Rejected: a lower maximum frame latency.* At 1 rather than wgpu's 2, with frames beginning at once, Wayland presented 625 frames in 720 refreshes in the one run made, with a 95th percentile of 21 ms.
> - *Rejected: a higher one.* Paced frames ran into the sleep no less often at 3 or 4. In a trace the driver took a surface just let go while another had been free for longer.
> - *Left: a few sleeps.* Between one frame in 400 and one in 1,200 still asks at the wrong moment and comes two refreshes late. Later versions of wgpu may wait for the surface on the GPU instead; Silk.NET 2.23 has 0.19.

Measured against the loop before it in [A/B runs](../archive/ab-runs.md#framework).

### When the screen sleeps

The screen dims, turns off and locks as the system is set to, on every platform. SDL is made for games and keeps it on from `SDL_Init` until the app ends. Up to December 2026 nothing said otherwise: a Mac's display stayed on while any app of the framework's was open, and an iPhone 17 Pro Max with the Phone sample in front hadn't locked after 15 minutes. A hint set before `SDL_Init` turns that off (`Platform.SetHints`).

What people look at for long without touching anything asks for the screen to stay on:

```csharp
Recipe().KeepScreenOn()                       // while it shows
Film().KeepScreenOn(() => playing.Value)      // while it shows and plays
```

- **It holds while the person can see the node.** It ends by itself once the node is gone or hidden or on a screen under another, and while its window is closed, minimized or wholly covered or the app is in the background. On a window's root it holds for the window. Scrolled out of view still counts.
- **SDL has one switch for the process,** so no window turns it. After each pass of the loop, and as a window goes or the app does, `Platform.SyncScreen` asks each window whether it is seen and shows such a node, and turns the switch if the answer changed. With no such node that is one test for each window.
- **What SDL does with it:**

| | Kept on by |
|---|---|
| macOS | a power assertion, `PreventUserIdleDisplaySleep`, which `pmset -g assertions` lists by app |
| Windows | `SetThreadExecutionState` with `ES_DISPLAY_REQUIRED` |
| Linux | the desktop's inhibitor over D-Bus, or Wayland's idle inhibitor, or `XScreenSaverSuspend` |
| iOS | `UIApplication.idleTimerDisabled` |
| Android | `FLAG_KEEP_SCREEN_ON` on the activity's window, through SDL's own activity |

- **An app that shows frames itself** reads `HeadlessHost.KeepsScreenOn`, and a test `TestHost.KeepsScreenOn`.
- **Checked** by `KeepScreenOnTests`, which fails if the hint goes, by `bench shell lifecycle` in real windows, which on macOS reads the system's own list, and by the apps CI makes from the packages, which ask a simulator's UIKit and an emulator's window manager. In an emulator of Android 17 whose screen turns off after 5 seconds, it was still on after 15 while a node asked, and off once none did.

> **Decisions**
> - *Chosen: a node says so.* What needs the screen is something shown, and the framework knows when that shows. Nothing has to be given back, so nothing can be forgotten.
> - *Rejected: a switch on `Platform`,* as SDL and UIKit have. Two parts of an app that both use it undo each other, and one that forgets keeps the screen on for good.
> - *Rejected: a lock to take and dispose,* as the web's. It needs an owner, and code for each way out of sight.
> - *Rejected: a property of the window as well.* The window's root does the same.

### What the person asks for

`SystemPreferences` holds less motion, more contrast, opaque surfaces and the text size. Each OS keeps them in its own places and has its own way to say one changed:

| | Less motion | More contrast | Opaque surfaces | Text size | Told by |
|---|---|---|---|---|---|
| macOS | Reduce motion | Increase contrast | Reduce transparency | none for every app | `NSWorkspace`'s notification |
| Windows | Animation effects off (`SPI_GETCLIENTAREAANIMATION`) | a contrast theme (`SPI_GETHIGHCONTRAST`) | Transparency effects off (registry) | Text size, 1 to 2.25 (registry) | `WM_SETTINGCHANGE`, and a watch on each registry key |
| Linux | `reduced-motion`, GNOME's animations off, KDE's animation speed at instant | `contrast`, GNOME's high contrast | no such setting | GNOME's text scaling factor | the portal's `SettingChanged` |
| iOS | Reduce Motion | Increase Contrast | Reduce Transparency | Text Size and Larger Text, 0.82 to 3.12 | a UIKit notification for each |

- **Windows sends `WM_SETTINGCHANGE` to top-level windows** rather than posting it, so SDL's message hook never sees it. A hidden window of our own listens, on the UI thread. The two registry values have no message of their own that is documented, so their keys are watched (`RegNotifyChangeKeyValue`), which calls back on a pool thread; the settings are then read on the UI thread. The text size may have no key until it is first changed, so until then the key above it is watched for it.
- **Linux asks the desktop portal** (`org.freedesktop.portal.Settings`) over D-Bus, through the system's `libdbus-1`, which SDL uses too. It answers in a sandbox, and for GNOME and KDE alike. The first read waits up to 0.3 seconds for it. Then a thread of its own waits for changes, so a slow portal never holds a frame. With no session bus, library or portal, everything keeps its default.
- **The accent colour comes in the same answer** on Linux: `accent-color` in the shared settings (`org.freedesktop.appearance`), three numbers from 0 to 1 in sRGB, where numbers out of that range say none is picked. The thread that waits for the settings waits for it too, and `Platform.AccentColorChanged` is raised when the portal first gives a colour and when it gives another. All nine of GNOME's have been picked while an app ran, and KDE's portal answers in the same form.
- **A contrast theme's colours** are read with `GetSysColor`: window and its text, disabled text, highlight and its text, buttons and links (`SystemPreferences.ContrastColors`). macOS and the portal say only that more contrast is wanted.
- **iOS has a text size, not a factor**: twelve steps, each with a table of sizes for UIKit's text styles. The factor is the size UIKit draws body text at (`UIFontTextStyleBody`) over the 17 points it has at the usual step, so text of 17 px is as large as the system's at every step. It is asked of UIKit, not looked up in a table of ours, so a step Apple adds or changes is followed. [What that does to other sizes](services.md#framework-services-context-error-and-loading-boundaries-state-styles-transitions-focus-rings-actions-drag-and-drop-themes).
- **iOS tells a suspended app nothing** until it is in front again. Three settings and the appearance changed behind a suspended app came as one `PreferencesChanged` and one `ThemeChanged` when it came back. The notifications arrive on the main thread, but perhaps outside a turn of the loop, so the settings are read and the event raised in the next turn.
- **The event is raised only for a change in one of the four, or in those colours.** Windows and the portal tell of settings of every kind.

### On an iPhone

iOS starts the app, sleeps in its own loop, says when a frame may begin and when the app is put away. An iPad opens [several windows](ios.md#several-windows) and brings them back later. All of it is in [iPhone and iPad](ios.md).

### A click with Control on a Mac

On a Mac a click with Control held is a right click: it opens the context menu, and selects and presses nothing. The platform's conventions decide (`PlatformConventions.Current`), so an app that takes Windows's has Ctrl+click for adding to a selection, on a Mac too, from the moment it takes them.

- **In a Mac's window** SDL turns the mouse's press into a right one (`SDL_HINT_MAC_CTRL_CLICK_EMULATE_RIGHT_CLICK`), by the keys AppKit gives with the click itself. That is right for a click that brings an app forward too, when no window heard Control go down. SDL looks the hint up at each click, so it is set again as the conventions change.
- **For a pen, and in every other host,** such as a test's or an iPad's window, `SignalWindow` does it. The button stays a right one until it comes up, whether or not Control is still held.
- **Never both.** An event comes with the keys held as it is handled. Judged by those a second time, a click with ⌃A pressed right after it became a right click.
- **A finger and a pen on glass** press as they always do.
- **Checked** by `ControlClickTests`, and by hand in a real window off the screen, with clicks and keys posted to AppKit, and the conventions changed between them.

### What the system covers

A phone draws its bars over the app's window, and its keyboard slides over it. `WindowInsets` says how much: `SafeArea`, how far the bars, the notch and the round corners reach in from each edge, and `Keyboard`, how far up from the bottom edge a docked keyboard reaches. `RowCorners` and `ColumnCorners` are the safe area with what the round corners add, and `Fold` is where a folding phone bends ([on an iPhone](ios.md#what-the-system-covers)). `PlatformWindow.Insets` holds it, all 0 on a desktop.

- **The host changes it and asks for a frame.** The window compares it with what it last followed at the start of each frame, as it does the window's size, so a keyboard sliding in is one change a frame.
- **The keyboard overlaps the bottom bar.** Both are measured from the window's edge, so what stands above the two takes the larger.
- **An app reads it as signals:** `window.SafeArea` and `window.KeyboardInset`, or `node.WindowBounds().Insets` in a component that has no window at hand.
- **What follows it by itself** is in [Layout](layout.md) (padding, scrolling, the caret) and [Behaviour](behavior.md) (popups, dialogs, toasts, drawers).

## Native app shell: windows, menus, dialogs, the tray, notifications and drags between apps

What an app does with the OS around its windows. Windows, menus, dialogs, the tray and notifications go through the OS's own controls, so they look and behave as the platform's do. On macOS all of it is checked in a real window by `bench shell` and Playground's `--notify-check`; on Windows `bench shell` passes, the clipboard checked as other apps read it, and the rest has been used by hand; Linux has been tested on a real machine and works, with no record of which of these parts were gone through (see [Limitations](../limitations.md)).

**Windows.** A `WindowOptions` record says how a window opens, and `WindowPlacement` is what to save to open it there again:

```csharp
SignalWindow.Open(new WindowOptions
{
    Title = "Notes", Size = new Size(900, 600), MinimumSize = new Size(480, 320),
    TitleBar = TitleBarStyle.Hidden, Background = WindowBackground.Material,
}.At(saved), window =>                                       // saved: a WindowPlacement from last time
{
    window.Closed += () => Save(window.Placement);
    return Div().SizeFull().FlexCol().Children(Mac.TitleBar(window, Text("Notes")), …);
});
```

- **Size and place.** A size, a minimum and a maximum, a position or centred on the screen, resizable or not, above other apps' windows or not, and the state it opens in (normal, minimized, maximized, full screen). Each can be changed later through the window's properties; `Moved`, `Resized` and `StateChanged` say when the OS changed them. `Placement` is the position and size the window last had while normal, with its state now.
- **Bringing a window forward.** `Activate()` brings a window in front of the app's other windows and gives it the keyboard, showing it again first if it is minimized; `IsActive` says whether it has the keyboard, and its input gets a `WindowFocusEvent` when that changes. It is SDL's raise, after a restore when minimized: on macOS SDL's raise leaves a minimized window where it is. Between an app's own windows it always works. Whether an app in the background may take the keyboard from the one in front is the OS's call: macOS makes the app active, Windows allows it only to the app in front (otherwise the taskbar button flashes), and a Wayland compositor may only mark the window as wanting attention. `bench shell lifecycle` activates one of two windows from the background, then the other, then a minimized one, and checks each as AppKit holds it: the key window, the order of the app's windows, and the focus events each window hears. When macOS keeps another app in front, as it may while someone is using it, no window of the app can have the keyboard: the check says so and checks the window order and the minimized window's return alone.
- **Title bars.** `Standard` is the OS's own. `Hidden` runs the content under it: on macOS the window's own buttons stay, over the content's top-left corner, and `WindowControls` says where, so the content's title bar can leave room, as `Mac.TitleBar`, `Win.TitleBar` and `Adw.HeaderBar` do; elsewhere the window has no title bar and resizes from its edges. `None` is a window with no frame.
- **Light or dark.** What the OS draws of a window (the title bar, the window's own buttons, its material) follows `Themes.Mode`, or the person's contrast theme while one is on, with nothing asked of the app; `ThemeMode.System` hands the choice back. A new window has the look before it shows.
  - **macOS:** the `NSWindow` gets an appearance (`NSAppearanceNameAqua` or `NSAppearanceNameDarkAqua`), or none for the system's. It is the window's and not `NSApp`'s because SDL reads the system's mode from the app's appearance: with that set, `Platform.Theme` gave the app's own choice back.
  - **Windows:** `DwmSetWindowAttribute` with `DWMWA_USE_IMMERSIVE_DARK_MODE`. SDL sets each window's look by the system's mode whenever Windows says a colour changed, the accent too, so a window whose app chose has a window procedure over SDL's that sets ours again right after. An app that leaves the choice to the system pays nothing.
  - **Linux:** the desktop's setting decides, whatever the app chose. On X11, GNOME's Mutter draws every title bar by that setting (its source no longer reads the `_GTK_THEME_VARIANT` older versions did). KDE takes a colour scheme for one window, on X11 as a property (`_KDE_NET_WM_COLOR_SCHEME`) and on Wayland through a protocol of its own, but as the name or path of a scheme file on that machine, not as light or dark. Wayland's protocol for title bars (`xdg-decoration`) says only who draws them.
  - `bench shell windows` opens windows in both modes with both kinds of title bar, and reads the look back from AppKit. `bench shell desktop` does so on Windows, through the Desktop Window Manager, and again after Windows says its colours changed.
- **Backgrounds.** `Opaque`; `Transparent`, where what is behind the window shows wherever the content draws nothing or draws translucently; and `Material`, the OS's blurred window material behind the content (vibrancy on macOS, Mica on Windows 11), transparent where there is none.
- **Drag regions.** `.WindowDrag()` makes a node a place a press drags the window from, as a title bar is. The window answers the OS's hit test from the hitboxes its last frame drew, so a button or a field in the title bar, or an overlay over it, keeps its presses. A double click there does what one on a title bar does: on macOS the choice in System Settings (Fill and Zoom both zoom the window to fill the screen, or it minimizes, or nothing), on Windows maximize or restore.

**Menus.** A `NativeMenu` is a title and a list of `NativeMenuItem`s, and a window's `NativeMenuBar` is a list of menus. These are the OS's own menus; menus drawn in the window are the headless `Menu`, `ContextMenu` and `Menubar` ([below](components.md#headless-primitives-iodineheadlesscsui)).

```csharp
window.MenuBar = new NativeMenuBar(
    NativeMenuBar.App("Board"),                                   // About, Services, Hide, Quit…
    new NativeMenu("File", NativeMenuItem.For("New Card", new NewCard()), NativeMenuItem.Separator(), NativeMenuItem.For("Export…", new Export())),
    NativeMenuBar.Edit(),                                         // Undo, Redo, Cut, Copy, Paste, Select All
    new NativeMenu("View", NativeMenuItem.For("Dark", new UseTheme(ThemeMode.Dark)).Checked(() => Themes.Mode == ThemeMode.Dark)),
    NativeMenuBar.Window());                                      // Minimize, Zoom, Full Screen
```

- `NativeMenuItem.For(label, action)` dispatches a typed [action](services.md#framework-services-context-error-and-loading-boundaries-state-styles-transitions-focus-rings-actions-drag-and-drop-themes) from the focused node, as its key binding would. It shows the keymap's binding for an equal action, so the menu always says what the keys do, and it is enabled while the action would find a handler.
- `NativeMenuItem.Press(label, "secondary-c")` presses keys in the window: the Edit menu works this way, so Copy does whatever ⌘C does where focus is.
- `NativeMenuItem.Run(label, () => …)` runs a function, for what belongs to no window.
- `.Enabled(…)`, `.Checked(…)` and `.Label(…)` are read as the menu opens. `NativeMenuItem.Standard(role)` is an item the OS provides, left out where it has none.
- **A submenu made as it opens.** `NativeMenuItem.Of("Open Recent", () => new NativeMenu("", …))` calls its function when the submenu is about to show: at `menuNeedsUpdate:` on macOS and `WM_INITMENUPOPUP` on Windows. What the last opening made is let go, and its item numbers are used again (`MenuNumbers`, which both bars share). `null` gives an empty submenu.
  - **Keys in it.** Before its first opening nothing in it has been made, so a key set inside with `.Shortcut` does nothing. An action's keys are the keymap's and work regardless.
  - **On macOS** the menu answers `menuHasKeyEquivalent:…` itself, or AppKit could fill it at a key press to look for one. AppKit searches the items of the last opening even so, so the answer takes their keys away first, unless the menu is showing.
  - **On Windows** a submenu with nothing in it keeps one greyed, empty item, as Windows need not open a menu that has none.
- **macOS** builds an `NSMenu`, whose items call one target object of a class of our own (`objc_allocateClassPair`, with `[UnmanagedCallersOnly]` methods). The bar shown is the active window's; the Window menu lists the app's windows, and Services is filled by the system. A key equivalent that fires reaches the window as the key press it is, so the keymap acts on it once. If SDL already queued the same press, the menu stands aside.
- **Windows** gives each window an `HMENU`, its window procedure wrapped so that `WM_INITMENUPOPUP` (the menu opening) and `WM_COMMAND` (an item chosen) reach the model. Shortcuts show after a tab; the keys themselves still go through SDL to the keymap, with no accelerator table. Labels are shown as they are written: an ampersand, which Windows would take for an underline under the next letter, is doubled on the way.
  - **Alt and F10 enter the bar.** Windows gives the menu bar the keyboard when Alt or F10 is pressed alone, but SDL answers every key message itself, so Windows never hears of them, and SDL drops the command they would become. So the window decides: a key down that nothing took arms it, its own repeats while it is held leave it armed, anything else in between (another key, a press, the wheel, the window losing the keyboard) disarms it, and the key coming up posts `WM_SYSCOMMAND` with `SC_KEYMENU` to the window, whose wrapped procedure hands it to Windows past SDL if the window is still the active one. It may not be: as Alt+Tab leaves a window, SDL says Alt came up before it says the keyboard went. An app whose keymap or handler takes F10 keeps it. Only the left Alt does this: the right one is AltGr on many keyboards, and SDL reports both the same. SDL has a hint that lets Alt with a letter reach Windows, which would open a menu by its underlined letter, but Windows then beeps at every Alt shortcut that isn't a menu's.
- **Linux** keeps the bar but shows none: draw one in the window, with the headless `Menubar` or [the Linux skin's](skins.md#the-linux-skin-iodinecsuiskinslinux) `Adw.MenuBar`.

**Context menus.** `NativeContextMenu` gives a node a menu that the system draws, or a skin where the system has none, from the same items:

```csharp
PhotoView(photo).NativeContextMenu(() => new NativeMenu(photo.Name,
    NativeMenuItem.For("Share…", new Share(photo)).Symbol("square.and.arrow.up"),
    NativeMenuItem.Run("Favorite", photo.Toggle).Checked(() => photo.IsFavorite),
    NativeMenuItem.Separator(),
    NativeMenuItem.For("Delete", new Delete(photo)).Symbol("trash").Destructive()))
```

- **What opens it:** a right click on macOS (as the button goes down; [a click with Control held](#a-click-with-control-on-a-mac) is one) and Windows (as it comes up), the menu key or Shift+F10 on Windows for the focused node, and [a long press or a secondary click on iOS](ios.md#long-press-menus). On Linux a right click opens it as the button goes down, and so do both keys. A menu given as a function is made as it opens, and `null` opens none. A submenu given as a function is made with it, as the system is handed the whole menu at once. A right click has nothing to do with a hold, so an `.OnLongPress` or a drag on the node doesn't stop it; a node further in that has both a long press and an `.OnMouseDown` does, as it draws a menu of its own. For the rows of a list, set [`RowMenu`](building-blocks.md) on the list and not a menu on each row: it selects the row first.
- **Actions go from the node,** not from the focused one: a menu is about what it was opened on. If the node goes while its menu is open, an item does nothing. An item is enabled while the action finds a handler from there. `NativeMenuItem.Press` still presses its keys in the window.
- **`.Symbol(name)`** is one of Apple's SF Symbols, shown beside the label on iOS and macOS. **`.Destructive()`** is drawn in red on iOS. Elsewhere, and in the menu bar and a tray, both do nothing.
- **Left out:** items of the menu bar's own (`NativeMenuItem.Standard`), shortcuts (a drawn menu shows them), and lines with nothing on one side.
- **macOS** pops up an `NSMenu`, and **Windows** a menu with `TrackPopupMenuEx`. Both run a loop of their own until the menu closes, so it is shown once the click has been handled.
- **Linux has no such menus,** so they are drawn in the window. `IWindowHost.ShowMenu` returns false there, and the window hands what it was to show to the nearest node around the menu's that `DrawsMenus`. The `Root` of every skin does, with the skin's own context menu, so an app with a skin has nothing to do; without one, none opens, unless the app gives a node a `DrawsMenus` of its own.
  - **What it is given** is a `DrawnMenu`: the items as `NativeMenuItems`, the place, and whether a pointer or a key asked. By then the menu is made and a list's row is selected, as it is for the system's, and an item does what the system's would (`SystemMenuItem.Run`): to the node, or for a list's row to [the item](building-blocks.md), whichever row shows that by then.
  - **Where it goes.** The menu's portal goes into the node that draws, or into the popup or dialog that holds the menu's node, so that the menu doesn't close that one. It isn't put beside the node, as a list takes its rows for other items and frees them while the menu is open.
  - **What it costs.** One owner and one watch for each `Root`, and nothing for a node or a row. Each opening makes the menu anew, and all of it goes once the menu has closed.
  - **Closing.** Escape closes it, and so does a press outside, which does nothing else: a right click elsewhere closes the open menu and opens none, as in GTK. Focus goes back to what had it, or to the item's row now.
  - **One menu for each press.** Where an app also has a context menu of its own around the node, the inner opens: a drawn `ContextMenu` asks `OpensNativeMenu` whether the press or the key is for a native menu of something in its area, on every platform, and gives way if so. On one node that has both, the app's own opens. A press that opened a drawn context menu in any other way opens no native one after it.
  - **Android** has no such menus either, and there a skin draws them for a mouse's right click and the keys. A finger's hold opens none yet, on Android or Linux. On iOS nothing is ever drawn, as the system asks for the menus itself.

> - *Chosen: a node that draws the menus, over a property of the window.* A skin sees the window's content and not the window, and two parts of a window may have two skins. It is looked for only as a menu opens.
> - *Chosen: the skins draw, over a menu of the framework's own.* The framework has no look, and the skins draw the same `NativeMenu` already.

**File dialogs.** `Dialogs.OpenFile`, `SaveFile` and `OpenFolder` show the OS's dialogs and return a task: the paths chosen, or null if cancelled.

```csharp
var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
var path = await Dialogs.SaveFile([new FileFilter("Text", "txt")], Path.Combine(documents, "Board.txt"), owner: platformWindow);
if (path != null) await File.WriteAllLinesAsync(path, lines);
```

With an owner, the dialog belongs to the window (a sheet on macOS), and the call returns at once. Without one, macOS shows it app-modal (SDL runs `runModal`): the call returns once it closes, and meanwhile the loop doesn't run, so windows don't draw and timers and posted work wait. `bench shell dialogs` measures this, ending the modal loop from another thread after a second and a half. The task completes on the UI thread, so code after `await` can touch the UI. Where the OS calls back on a thread of its own (Windows), the paths are copied there and sent over with `Platform.Post`. A filter lists extensions without dots (`"png;jpg"`), or `"*"`. A location is a full path: a folder to start in, or for Save a file whose folder opens with its name offered.

On iOS they show [the Files screen](ios.md#files-sharing-and-photos). To open a file again at the next start, save what `PickedFiles.Keep(path)` gives, not the path, on every platform.

**Sharing and photos.** `node.Share(…)` and `MediaPicker.Pick(…)` are [written for a phone](ios.md#files-sharing-and-photos). On a Mac the first shows the system's sharing menu at the node, and `ShareSheet.IsSupported` is false on Windows and Linux. The second opens a file dialog for pictures and videos on every desktop, and gives them in the same form.

**Links and files.** `Platform.OpenUrl(url)` opens a web page in the person's browser, or a letter in their mail app. `Platform.Reveal(path)` shows a file chosen in Finder, Explorer or the desktop's file manager.

- **No shell.** Both hand the system one value through its own API, so nothing in a path or an address can be taken for a command or an option.
- **Which schemes.** `http`, `https` and `mailto`. An address out of a message, a page or a repository can be given to it as it came: another scheme can start any app there is, so it returns `false`, as it does for what can't be read as an address at all. An app that means another one names it: `Platform.OpenUrl("ms-settings:privacy", "ms-settings")`. `file` can't be named, as opening a file can run it. Addresses go out escaped and in ASCII, a host's other letters as Punycode.
- **Which paths.** `Reveal` is for what the app itself opened or saved. On Windows a path can name a server (`\\server\share\report.txt`), and looking there signs in to it with the person's name and a proof of their password, so a path out of someone else's text can have been put there to get them. Files on a share are shown all the same. Device paths (`\\?\`, `\\.\`) are refused.
- **Nothing is waited for.** Whether something is at the path is looked up on a thread of its own, on every platform, since a server or a sleeping disk may take its time. So is the path written out there: on Windows `Path.GetFullPath` asks for the long name of a part with a `~` in it. So `Reveal` returns `true` once it is asked, and shows nothing if nothing is there.
- **macOS** opens through `NSWorkspace`: SDL's `SDL_OpenURL`, and `activateFileViewerSelectingURLs:`. **Windows** opens with `ShellExecute`, by way of SDL, and shows a file with `SHOpenFolderAndSelectItems`, on that other thread too, as Explorer may take seconds. **Linux** has SDL start `xdg-open` with the address as its one argument, and asks the file manager over D-Bus (`org.freedesktop.FileManager1.ShowItems`), on that thread as well; where none answers, the folder opens.
- **iOS and Android** open addresses. An app there can't ask for a file to be shown, and `Reveal` returns `false`.
- **Tests open nothing:** before `Platform.Run` or the first window both return `false`, so a test that presses a link leaves the browser alone. That the platform has started isn't enough, as reading `Platform.Theme` starts it.
- **Checked** by `PlatformOpenTests`, which looks at what would be handed over and hands over nothing. Neither has been tried for real on Windows or Linux.

**Clipboard.** Besides text, the clipboard holds data by MIME type, several kinds of one thing at once, so an app pasting takes the kind it reads best:

```csharp
window.Clipboard.Set(ClipboardItem.Text(card.Title), ClipboardItem.Html(card.Html), new ClipboardItem("application/x-board-card", card.Bytes));
if (window.Clipboard.Get("application/x-board-card") is { } bytes) Paste(Card.Read(bytes));
else if (window.Clipboard.GetText() is { } text) Paste(new Card(text));
```

`ClipboardItem` makes text, HTML, a PNG and a list of files (a `text/uri-list` of `file://` URLs); `Formats` lists the kinds there now. The items are copied into one native block that the OS reads from only as another app pastes, and frees when the clipboard changes. On macOS text, HTML and PNG reach other apps as AppKit's own types for them, and a type of the app's own as one of AppKit's dynamic types, which another app reading the same MIME type finds. Files go both ways as the file URLs Finder copies and pastes, and are read as `text/uri-list`. On Windows text, a PNG and HTML reach other apps, HTML as the registered format "HTML Format", and HTML another app copied is read back from it; an app's own types stay in the app, as SDL keeps them there. SDL takes every type that starts with `text` for plain text on Windows, so an app's own type should start with something else. On Linux text is also offered under the names X11 apps ask for. A clipboard that keeps only text (`IClipboard` with `GetText` and `SetText`) takes the text of what is set.

**Tray.** `Tray.Create(icon, tooltip, menu, target)` puts an icon in the menu bar's status area or the taskbar's notification area, with a menu of the same items. A tray's menu opens without telling the app, so its items' `.Enabled`, `.Checked` and `.Label` functions run in effects that update each entry when a signal they read changes. `Tooltip` and `SetIcon` change it, and disposing it takes it away. A submenu given as a function is made at once, in an effect: it is made again when a signal the function read changes, since a tray says nothing as it opens.

**Notifications.**

```csharp
uint id = Notifications.Show("Export finished", "Board.txt is in Documents", [new("open", "Open")], image: icon);
Notifications.Responded += r => { if (r.Notification == id && r.Action == "open") Open(path); };
```

They go to Notification Center on macOS, toasts on Windows 10 and later, and the freedesktop service on Linux. `replaces` updates one in place, `Remove` takes it away, and `RequestPermission` asks the person on macOS. Pressing an action, or the notification itself (`"default"`), arrives as `Responded` on the UI thread. macOS shows notifications only from an app bundle, so a macOS publish of Playground also makes `Iodine Playground.app`: the executable and its libraries under `Contents/MacOS`, an `Info.plist`, signed ad hoc. These functions are newer than the rest of SDL's API used here, and the C# bindings lack them, so they are imported directly and `Notifications.Supported` checks the library has them.

`Show` returns 0 when the OS didn't show it, and `Notifications.LastError` says why. On Windows SDL leaves three things to its caller, found by trying each on a Windows machine:
- **Texts go into the toast's XML as they are.** An ampersand or a quote in a button's label, `]]>` or a control character in the text, or no message at all made a toast Windows refused, with no error. The texts are escaped first, a missing message is an empty one, and a button's label and id over 440 bytes together, past which SDL writes beyond its buffer, are refused with a reason.
- **A picture is written to the temporary folder, whose path goes into the XML too.** With an ampersand in the path Windows refused the toast. With a folder named in Cyrillic, as a person's name may make it, SDL corrupted the heap and the process ended; where in SDL wasn't found. One accented letter got through, which may have been luck. So where the path isn't plain ASCII, or has an ampersand, the toast goes without its picture.
- **SDL says a toast was shown when the person's settings turn it off.** So after each, Windows is asked (`IToastNotifier.Setting`): turned off for the app, for every app or by a policy is a 0 with that reason, and the app can say what it had to say in its own window. Do Not Disturb isn't a refusal: the toast waits in the notification centre.

**Drags from other apps.** A file or text held over the window puts the innermost node that takes `DroppedFile` or `DroppedText` in `DragOver`. A drop delivers it there as `OnDrop<DroppedFile>` or `OnDrop<DroppedText>`. The OS says what a drag holds only as it drops, so while it hovers, a node taking either kind lights up, whatever its `accept` function would say. Playground's board columns take both, as new cards.

**Drags to other apps.** `DragOut` lets an in-app drag leave the app:

```csharp
Div().Draggable(() => card, preview).DragOut((Card c) => DragData.Text(c.Title))
```

Inside the window it is the app's own drag, with its preview and typed drops. When the pointer leaves the window with the button held, it passes to the OS carrying the files (`DragData.Files(paths)`) or text, and any app that takes them can be dropped on. On macOS it is a dragging session with a source class of our own, shown as the system's icon for the file or for text. On Windows it is OLE's `DoDragDrop` with a data object (`CF_HDROP`, `CF_UNICODETEXT`) and a drop source, COM objects made by source-generated `ComWrappers`, which needs no reflection. Once the pointer is back over the window's content there, the OS's drag ends and the app's goes on, with its preview and the payload itself, and passes to the OS again if the pointer leaves again. Linux has no drag out yet. Drag a card from Playground's board into TextEdit to see its title arrive. On iOS [the system has the drag from its start](ios.md#drags-between-apps).

**Files still to be written.** `DragData.Promise(name, write)` carries a file the app makes only when it is wanted, such as an export. On iOS `write` runs as another app takes the drop, on a thread of its own. On macOS and Windows it runs on the UI thread as the drag first leaves the window, and the drag carries the finished file, also when it comes back and leaves again.

- **The framework deletes it, a week later.** The app that took the drop may read the file at any time and never says that it is done. So each time a promised file is written, off the UI thread, those that nothing wrote to for a week are deleted.
- **Only its own.** They are in one folder among the temporary files, each in a folder named by a number of ours. Anything else in there stays, and so does a link.
- **A file dropped into the app on iOS** is a copy among the temporary files as well. It is the app's: move it to keep it, or delete it.

**A name from outside stays a name.** A promised file is often named after a document or by a server, and what is dropped on iOS is named by the other app. Joined to a folder as it is, `C:notes.txt` lands in another folder on Windows, and `notes.txt:stream` isn't a file of its own there. So the name is changed first, by the same rules on every platform: each of `/ \ : * ? " < > |` and control characters becomes `_`, dots and spaces at the end go, and Windows's device names get a `_` in front. Each file has a folder of its own, and before anything is written the full path is checked to be in it.

**Every window on the UI thread.** AppKit, and SDL's windows and event pump, work on one thread, and on macOS it must be the main thread. Opening a window anywhere else now fails with an error that says so. On Windows that thread must be in a single-threaded COM apartment: OLE, which drag and drop between apps go through both ways, won't start in a multithreaded one, and SDL then falls back to `WM_DROPFILES`, which takes files alone and says nothing of where the pointer is until the drop. .NET runs a `Main` without `[STAThread]` in a multithreaded apartment, statements at the top of a file included, and can't change it once it runs, so every program here declares `[STAThread] Main` (a policy test holds the samples, the bench and the template to it), and the platform reports through `Diagnostics` when it starts on Windows outside one. Work that would hold the UI goes to another thread, and its result comes back with `Platform.Post`, or with `await`, whose continuation the loop's synchronization context runs on the UI thread:

```csharp
var rows = await Task.Run(() => LoadRows(path));   // read on the thread pool
table.Rows.Value = rows;                           // back on the UI thread
```

> **Decisions for the native app shell (phase 3)**
> - *Kept: one menu model for the bar and the tray, with items that carry the framework's actions.* A menu item and a key binding for the same action dispatch the same way, from focus, so the menu's shortcut text comes from the keymap and its enabled state from whether a handler would take the action.
> - *Kept: a key equivalent is delivered as a key press.* On macOS the same ⌘N reaches both SDL and the menu. Choosing a side once (the keymap, with its contexts and sequences) keeps one behaviour for one press. The menu stands aside when SDL has the press queued, and sends it to the window itself when SDL won't see it. A shortcut set on an item by hand is the menu's own, so the menu runs that item. `bench shell` posts ⌘N as the OS does and counts one card added.
>   - *Rejected: Windows accelerator tables.* They would act on keys SDL also delivers, which is the double firing this avoids.
> - *Kept: menu state read as the menu opens* (`validateMenuItem:` on macOS, `WM_INITMENUPOPUP` on Windows), so nothing runs while menus are closed. A tray menu opens without telling the app, so its state follows signals through effects instead.
> - *Kept: SDL's dialogs, tray and notifications, imported where the bindings stop.* The calls take function pointers and plain handles, so they need no delegates and work under Native AOT.
> - *Worked around: SDL's macOS tray changes enabled only on checkbox entries* (`SDL_SetTrayEntryEnabled` returns early otherwise). An entry whose enabled state changes is made again in its place, through SDL's own remove and insert. Other platforms use the setter. SDL's Windows tray sets the state right but reads it back wrong (`SDL_GetTrayEntryEnabled` tests for `MFS_ENABLED`, which is 0), so the shell check reads what it last set.
> - *Kept: `[STAThread] Main` over statements at the top of a file.* Top-level statements can't carry the attribute, and nothing else moves a running thread out of the multithreaded apartment .NET starts it in, which leaves Windows without drag and drop or input methods.
> - *Chosen: a window opens with its content in one call, on `SignalWindow`.* Every app wrote the same four lines, and the ones that forgot to dispose the content kept it. The function that builds the content is given the window, for its title bar, its dialogs and to close it.
>   - *Rejected: a window class of the app's own that holds both.* A third type to learn, whose members would all pass on to the other two.
>   - *Rejected: `Mount` doing it for every `PlatformWindow`.* An app that passes the events on itself would have every press twice.
>   - *Rejected: an event for input nothing took.* `.OnWindowKeyDown` on the root hears the keys nothing else took, which is what the template's Esc needs.
> - *Chosen: `ActiveWindow` is still a window while another app is in front.* Work that ends then shows its dialog over the window it began in. `IsActive` says whether the keyboard goes to it.
> - *Chosen: the list of windows follows them, over a copy each time.* It allocates nothing to read. A window told to close stays in it until the pass ends, so a loop that closes them all is safe.
> - *Chosen: Control and click is a right click by SDL's hint in windows, and by our own code elsewhere.*
>   - *Rejected: the hint alone.* Test windows and other hosts would not do what windows do.
>   - *Rejected: our own code alone.* SDL tells of a click without the keys held, and what it says of the keyboard as the click is handled can be newer than the click, or miss a key pressed while another app was in front.
>   - *Fixed: both in one window.* Our code judged a Mac's clicks again after SDL, by the newer keys.
>   - *Rejected: comparing the conventions at each pass of the loop.* Setting them is what changes the hint, so an app that never does pays nothing.
> - *Chosen: three schemes, and others by name at each call.* *Rejected: any scheme the system knows,* as a link in someone else's text could then start any app. *Rejected: a list set once for the app,* which would open them for links that come from outside too.
>   - *Rejected: an error for a scheme that isn't allowed.* The address is often someone else's text, and a press on a bad link shouldn't end an app.
> - *Chosen: a file on a server is shown, and the docs say what a path can do.* A repository or a project on a share is an everyday case at work, and an app that shows such a file has read it, and so signed in there, already. Refusing would fail only at those people's desks, with nothing to see. It wouldn't be a fence either: a mapped drive leads to a server under a plain letter.
>   - *Rejected: naming it at the call, as for a scheme.* A scheme is the app's to know. Where a person keeps their files isn't.
>   - *Chosen: whether the file is there isn't said.* *Rejected: looking before returning,* which waits for the server on the UI thread, for as long as Windows tries. An app that wants to say that a file is gone asks for it with its other work on files.
> - *Chosen: what is still open closes as `Run` returns, for windows opened with their content.* Nobody else holds them, so nobody else would close them. *Rejected: closing every window,* as an app that made one itself disposes it in its own order, often with things around it that it still uses. *Rejected: closing them when `Run` throws,* where cleanups that fail in turn would hide the first error.
> - *Chosen: files shown over the system's API.* *Rejected: `open -R` and `explorer /select,`.* The second reads its one argument as a list with commas of its own, and a path may have a comma in it.
> - *Chosen: context menus from the menu bar's items.* One model has labels, checks, submenus and actions for the bar, the tray and a node, so an app writes a command once.
> - *Chosen: a promised file's name is cleaned, over refusing it.* "Q3: what next?" is a fine title on a Mac or a phone. Refusing it would throw while someone drags, in an app whose author never tried such a title. Browsers clean the names of downloads the same way. Only a name with nothing left in it is refused.
>   - *Rejected: the runtime's `Path.GetInvalidFileNameChars`.* It differs by platform, so a name that passed on a phone would go wrong once the file reached a PC.
> - *Chosen: a promised file is deleted after a week.* Rejected: as the drag ends, when a mail program may not have read it yet; and leaving it to the system, as Windows empties its temporary folder only when asked.
> - *Changed after checking: a Save location that is a folder gets a trailing separator.* SDL reads a location without one as a file to offer: the check's first Save offered the folder's own name, with `.txt` added.
> - *Kept: the OS's own icon as a dragged item's image.* It is what Finder and Explorer show, and rendering the in-app preview to an image would need a GPU readback for each drag.
> - *Chosen: on Windows the OS's drag is cancelled as the pointer comes back, and the app's own goes on.* The drop source's `QueryContinueDrag` asks whether the pointer is over the window the drag left, with no other window in front, and the app never ended its drag while `DoDragDrop` ran. A release back inside is therefore the app's typed drop, not text or a file from outside.
>   - *Rejected: following the OS's drag inside the window.* SDL reports where it is, but the app's events wait until `DoDragDrop` returns, so the preview couldn't move before the drop.
>   - *Not checked automatically: a real drag session.* It follows the real pointer and drops wherever that is, maybe into another app. `bench shell` checks what AppKit is given (the items, their URL or string, the icons, the source's methods) and stops there.
> - *Chosen: HTML added to Windows's clipboard while SDL has it open.* SDL asks for the first text type with the clipboard open and emptied, and takes the sequence number after it, so what is added then is part of SDL's own change. Plain text is put first for it, or HTML set before the text would be pasted as its source.
>   - *Rejected: adding it after SDL is done.* SDL sees another app's change the next time the window gets focus and lets go of everything it holds, the app's own types included, and a clipboard manager may have the clipboard open by then.
>   - *Guarded: it leans on when SDL asks.* `bench shell clipboard` reads the clipboard as another app does, and CI runs it on Windows, so a later SDL that asks at another time fails it.
> - *Kept: dialog paths copied on the OS's thread and posted.* The list is SDL's only until the callback returns, and posting brings the result to the UI thread on every platform.
> - *Chosen: quitting asks, as closing does.* `Platform.QuitRequested` follows `CloseRequested`'s rule (no handler, the default; a handler, its call), and its default asks each window, so an app that handles only `CloseRequested` keeps its unsaved work through ⌘Q too. `Platform.Quit()` stays the way for code to end the app.
>   - *Rejected: asking the windows with no app-level event.* An app couldn't show one prompt for all its windows, or hold the quit until background work finishes.
>   - *Rejected: an event with no default.* ⌘Q would still end an app at once unless it handled one more event.
>   - *Kept: a framework item's Quit asks, and no public method to ask.* As a window has no public way to raise its own `CloseRequested`, code that wants to ask runs its own handler.
> - *Kept: a rich text area's HTML written into a pooled buffer and encoded once.* Copying the text section's 98,599 characters in 1,200 runs takes 157–160 µs under the JIT and 287–288 under Native AOT, and allocates 420 KB: the copied string, its UTF-8 and the HTML's.
>   - *Rejected: the HTML built in a `StringBuilder`, made a string and then encoded:* 168 µs and 338–342 under AOT, and 1.08 MB.
