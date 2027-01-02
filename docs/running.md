# Running the samples, checks and benchmarks

Run Playground without arguments to browse every feature and control. Use a flag to open one example in its own window. Tracker is the standalone reference app. It and the other sample apps build for .NET 10 and .NET 11, so their commands say which to run with `-f`.

## Standalone examples

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --table
```

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --grid
```

In the table and grid, **G** switches between the table and a 100×100 animated grid, **Space** pauses the grid, and **Esc** quits. The title bar shows smoothed CPU frame time, drawn fps, primitive counts and draw calls. Buttons, row selection, the remove (×) buttons, hover and scrolling all work.

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --form
```

`--form` opens a small contact form built with the framework's text fields. The name field has focus from the start. **Tab** and **Shift+Tab** move between fields, **Enter** adds the contact, and **Esc** quits once no field wants it. The note field counts its characters as you type without making a string. The About box is a text area: it wraps, scrolls, and starts a new line on **Enter**.

![form](assets/form-signals.png)

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --gallery
```

`--gallery` shows the drawing features: gradient cards that fade and turn while hovered, SVG icons tinted by their text colour, images clipped round, a canvas chart, a menu drawn as an overlay above a clipped panel, and a list that scrolls by wheel, by its scrollbar, or by dragging and flinging.

![gallery](assets/gallery-signals.png)

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --layout
```

`--layout` shows the layout features: tags that wrap onto new lines and toggle when clicked, a grid of 16:9 cards with as many columns as fit (resize the window), a table grid whose label column is as wide as its widest label, and a virtual list of 20,000 messages whose rows differ in height, with buttons that jump to its top, middle and end.

![layout](assets/layout-signals.png)

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --services
```

`--access-check` opens the services page and reads it back through the OS's accessibility API, as a screen reader would, then presses buttons through it and checks the app saw the presses (macOS; see [the platform adapter](design/tools.md#tools-accessibility-testing-the-inspector-and-idle-memory)).

`--services` shows the framework services: a board whose cards drag between columns, with a preview under the pointer and the column beneath lit up; colours from theme tokens that follow the OS, or the System, Light and Dark buttons; buttons styled by hover, press and keyboard focus; shortcuts from a keymap (**⌘N** adds a card, **⌘K** then **⌘T** switches the theme); a Clear done button disabled while Done is empty; and a panel inside an error boundary that can be broken and retried. **Esc** cancels a drag, and otherwise quits. Its [menus](design/shell.md#native-app-shell-windows-menus-dialogs-the-tray-notifications-and-drags-between-apps) dispatch the same actions, with File > Export Board… saving the board through the OS's save dialog. Text or files dragged in from other apps become cards, and a card dragged out of the window carries its title to any app that takes text.

![services](assets/services-signals.png)

On the sample pages and table, **⌥⌘I** (Ctrl+Alt+I elsewhere) opens [DevTools](design/tools.md#tools-accessibility-testing-the-inspector-and-idle-memory) in a window of its own and picks a node in the page; **Esc** stops picking before it quits. Run Playground with `IODINE_DEVTOOLS=1` to have the reactive graph keep where each signal was made and how often each computation runs from the start, not only from when DevTools opens. Run it with `dotnet watch run --project samples/Iodine.CSUI.Playground -- --services` to have each saved edit rebuild the page in place ([hot reload](design/tools.md#tools-accessibility-testing-the-inspector-and-idle-memory)).

## Playground

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground
```

The playground is a window of its own for trying everything by hand: each feature of the framework, and every headless family, on 28 pages with controls that change what they show (signals, text, editing, drawing, layout, lists, drag and drop, collections, forms, motion, services, the native shell, accessibility and tools; then buttons, choices, displays, disclosure, inputs, popups, menus, pickers and toasts; then the [Mac, Windows, Linux and iPhone skins](design/skins.md), every control in light and dark side by side). **⌥1** to **⌥9** jump between pages, **F6** takes focus to the toasts, and **⌥⌘I** opens DevTools on whatever is showing. `--check` visits every page with the pointer and Tab, prints anything that threw and quits, with exit code 1 if anything did (or if the window closed first), and `--check-fails` makes one error on purpose to show the check fails; `--shots DIR` draws every page off screen, whole, into PNGs (`--light` for the light theme, `--text-size 225` for text at 225 %, `--contrast` for more contrast, and `--contrast-theme` for the colours of Windows's Night sky). A macOS publish (`dotnet publish samples/Iodine.CSUI.Playground -c Release -r osx-arm64 -p:PublishAot=true -o out/playground`) also makes `Iodine Playground.app`, from which notifications show.

The iPhone skin is drawn beside UIKit's own controls with two commands, on a Mac with Xcode and a simulator that is booted:

```bash
bash eng/ios/uikit/measure.sh UDID out/uikit build
bash eng/ios/uikit/measure.sh UDID out/uikit buttons -dark 1
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Playground -- --beside-uikit out/uikit --only buttons
```

The first command compiles a small app of UIKit's controls and installs it. The second shows one page of it, takes its picture and writes down each view's frame, radius, font and colours. The third draws the skin's controls of the same names at the same places, says how far apart the two are, and puts UIKit's, ours and the difference side by side in `out/uikit/buttons-dark-L-beside.png`. The script's header lists what else a page can be shown with (text sizes, more contrast, right to left) and how motion is written down.

Playground also publishes as a Native AOT executable (about 8.5 MB on macOS arm64, plus `libSDL3`, `libwgpu_native`, `libHarfBuzzSharp` and `libaccesskit`). On macOS the publish also makes `Iodine Playground.app`, which notifications need; `--notify-check`, run from inside it (`"out/aot/Iodine Playground.app/Contents/MacOS/Iodine.CSUI.Playground" --notify-check`), shows, replaces and removes notifications. The publish gives no trim or AOT warnings.

Three Playground flags measure the event loop: `--exit-after N` sits idle and reports the CPU used from second 1 to second N; `--latency N` has another thread post a pointer move every 50 ms and reports the time to wake and to present; `--smoke N` drives the table and grid in a real window, then the gallery, the layout page and the services page, and exits.

```bash
dotnet publish samples/Iodine.CSUI.Playground -c Release -r osx-arm64 -p:PublishAot=true -o out/aot
```

## Tracker

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Tracker
```

The tracker is the reference app: an issue tracker over 100,000 issues, built the way an app outside this repository would be.
- **The inbox** sorts and filters every issue and picks them by keys or pointer: **Shift** and **⌘** pick several, **F2** renames a row in place, **⌘C** and **⌘V** copy issues out as text and HTML and paste each line in as a new one, and **⌘⌫** deletes after asking.
- **An issue's editor** has its title, status, priority, labels from a combobox, and a description with formats.
  - Every change is a draft until saved (**⌘S**). A draft outlives sorting, filtering and scrolling, and Revert puts it back.
  - A save takes the store's simulated latency, 300 ms, and can be cancelled while under way.
  - **⌘⇧O** opens the issue in a window of its own. Its draft is the same one, edited there until that window closes.
- **⌘2** shows a board of the cycle, where cards drag between columns and before one another.
- **⌘N** opens a new issue, whose title is checked against the store as it is typed.
- **Closing over unsaved drafts** asks first: save them, discard them, or cancel and keep working.

What was saved is kept as a journal of changes over a seeded store, in the user's local app data under `Iodine Tracker`.
- `--data DIR` keeps it elsewhere.
- `--issues N` and `--seed N` choose the store a new journal starts from.
- `--smoke` drives the app in a real window through the same input a person gives, checks what it should and quits with 0 if everything held. On macOS it also checks what VoiceOver is given.
- `--soak MINUTES` opens, uses and closes it offscreen until the time is up, and fails unless managed memory, the live counts of graph records and nodes, and GPU memory stay flat.

## Fathom

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Fathom -- --demo
```

Fathom is a Git client in the Mac skin, made to find the framework's limits: histories of any length, diffs of any length, and a working copy that changes while you look. It needs `git` 2.31 or later on the path.
- **A folder** given in place of `--demo` opens the repository it is in. Without either, the one opened last opens, or a window to choose one from. **⌘O** opens another in a window of its own, and so does a folder dropped on a window.
- **`--demo`** opens a repository of 20,000 commits made for trying it out, making it the first time in the user's local app data under `Iodine Fathom`. `--commits N` and `--seed N` choose another. `--make DIR` makes one in a folder of your own, of 300,000 commits unless told otherwise, and quits.
- **History** (**⌘2**) lists the commits with their graph from the first ones git writes, and shows the chosen one's message, files and diffs. **⌘F** searches subjects, authors and the start of a hash. A branch or tag in the sidebar leads to its commit.
- **Changes** (**⌘1**) lists what isn't staged and what is, and follows the folder by itself. Double-click a file, or press **Return** on it, to move it to the other list. A hunk has a button of its own, and lines you drag over, or choose with **⇧↓**, can be staged without the rest by their button or **⌘⇧L**.
- **⌘⏎** commits what is staged. **⌘⌫** throws a file's changes away after asking. It never offers that for a file git doesn't know, which couldn't be put back.
- **Text dragged over in a diff** is selected across lines, and **⌘C** copies it as the file has it, tabs included.
- **Files dragged out** of the lists go to the Finder or another app.
- `--smoke` drives the app in real windows, in repositories it makes for this and deletes, and quits with 0 if everything held.
- `--measure FOLDER` says how long a repository takes to show from the start of the process, and then scrolls its history and its newest diff and gives input, for `--seconds N` each (10 unless told otherwise, 0 for the launch alone): frames missed, bytes allocated and how soon an input shows. On macOS it also gives the time the app itself spent on each late frame. Publish with Native AOT for the times a user would see.
- `--soak MINUTES` uses the app offscreen until the time is up, in a repository it makes for this and deletes, and quits with 0 if memory and the counts of live nodes stayed flat.

It doesn't push, pull, merge or rebase. Looking at a repository runs nothing that repository names: no hooks, filters, diff tools or file watchers of its own. Staging and committing do run its filters and hooks, as they do from the command line.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs) check what the window shows and does against what git says of the same repository, and that scrolling the history and a diff allocates nothing. [What it measured](performance/fathom.md) has the limits, the comparison with other apps and the defects it found. [The workaround audit](../samples/Iodine.CSUI.Fathom/WORKAROUND_AUDIT.md) lists what its first version had to work around, and what in the framework now does each.

## Flotilla

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Flotilla
```

Flotilla is a community chat made to find the framework's limits in what changes while nobody touches it: messages, people, reactions, moving emoji and calls. Its server is a second process it starts by itself, over a WebSocket on this machine. Everybody and everything in it is made up from a seed, and nothing goes to the internet.
- **Events a second**, at the end of the strip along the bottom, sets how much happens: **Calm**, **100**, **1,000** or **5,000**. The strip shows the last 240 frames, what a frame costs, how long an event takes to reach the screen, and memory. **⌘⇧E** or **Engine** hides it.
- **⌥↓** and **⌥↑** go to the next channel and the one before. **⌘⇧P** or **People** hides the people, who show in a window at least 940 points wide.
- **Return** sends a message and **⇧Return** starts a line. The buttons that appear at a message the pointer is on put a reaction on it.
- **A channel under Calls** is joined by a click: up to nine cameras, drawn by the app, each 30 pictures a second.
- `--seed N` chooses another world, and `--storm N` how much happens from the start.
- `--measure PART` measures one thing in a real window and quits: `launch`, `channels`, `storm`, `calm`, `call`, `memory` or `rest`, for `--seconds N` where it goes on for a while. `--offscreen` does it without a window. Publish with Native AOT for the times a user would see. [What it measured](performance/flotilla.md).
- `--soak MINUTES` uses the app offscreen for that many minutes' worth of a storm of 1,000 events a second, at thirty times the speed, and quits with 0 if memory and the counts of live nodes stayed flat.
- `--shots DIR` saves pictures of the app.

## Purser

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Purser
```

Purser keeps a household's money in the Windows skin: an overview, a ledger of two years' transactions, what is held, and rules that give transactions a category. Everything in it is made up from a seed, and nothing is kept when it closes.
- **Transactions** (**Ctrl+2**, ⌘2 on a Mac) is a table to search, filter by dates, tags and amounts, and sort. Press rows with Ctrl or Shift, or their check boxes, and the bar over the table categorizes, exports or deletes them.
- **Double-click** a category, a memo or an amount to change it where it is, or press **F2** on a row. **Enter** keeps it and **Escape** leaves it as it was. What can't be read is refused with the reason.
- **The details** beside the table show the transaction selected, split it between categories and hold its notes. Drag the strip between them to size them.
- **Ctrl+N** opens the form for a new transaction, and focus goes back where it was as it closes. **Ctrl+F** goes to the search.
- **Ctrl+Z** and **Ctrl+Y** (⇧⌘Z on a Mac) undo and redo changes to the accounts, as does the button in the message after each one.
- `--dark` shows the dark theme, whatever the system's is.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/PurserTests.cs) use it by the pointer and the keyboard, with Windows's conventions on every platform. [The workaround audit](../samples/Iodine.CSUI.Purser/WORKAROUND_AUDIT.md) lists what its first version had to work around, and what in the framework now does each.

## Bridge

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Bridge
```

Bridge is a dense workspace from public API alone: a table of 10,000 ships to filter, sort and pick from, the one picked beside it, and every command by name.
- **Three looks**, Desk, Night and Deck, come from one set of recipes and a token type of the app's own. Pick one in the commands.
- **⌘K** (Ctrl+K elsewhere) opens the commands, and **⌘F** goes to the filter.
- **The panes** are sized by dragging the strips between them, or with the arrow keys on a strip, and stack below 760 px.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/BridgeTests.cs) are where features meet: each look, width, direction and setting with the others. What they check, and what they found, is in [the visual suite](audits/2-ui-fundamentals/visual-suite.md).

## Charter

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Charter
```

Charter books a boat with one long form in five sections, from public API alone.
- **Fields hang on others.** Harbour needs no second harbour, a crew needs berths, and an expedition needs a certificate, a life raft and a satellite phone.
- **Book** with something missing lists what is left to put right. Each line goes to its field and opens its section.
- **What you fill in is kept** as a draft in the user's local app data, under `Iodine Charter`, and is there the next time. `--data DIR` keeps it elsewhere.
- **The office** is made up: it takes a moment to answer, and refuses the Kittiwake in August.
- **Two looks:** day, and a red one that keeps eyes used to the dark.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/CharterTests.cs) and what they found are in [the visual suite](audits/2-ui-fundamentals/visual-suite.md#what-charter-found).

## Channel 16

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Channel16
```

Channel 16 is a chat between boats and a harbour, from public API alone. The other boats are made up, and write now and then.
- **It opens at the latest message** and stays there as more come. Scroll up and it stays where you are reading, with a button that counts what has come since.
- **Earlier messages and pictures** are fetched as you get near them, and go above what you are reading.
- **Enter** sends and **Shift+Enter** starts a new line. Each channel keeps what you were writing.
- **Two looks:** a handset, and a wheelhouse at night.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/Channel16Tests.cs) and what they found are in [the visual suite](audits/2-ui-fundamentals/visual-suite.md#what-channel-16-found).

## Tide board

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.TideBoard
```

Tide board shows a made-up harbour at a glance, from public API alone. A minute passes there each second, in ten steps.
- **The plots** show the last 1, 6 or 24 hours, with the limits that each gauge is held to. Point at one, or use the arrow keys (Shift for bigger steps, Home, End), to read any minute; Escape goes back to now.
- **Limits** that are crossed are named above the plots, and said once to a screen reader.
- **Figures** writes the readings out as a table. **Pause** stops the time.
- **Two looks:** an office, and a wall to be read from across the room, which fits 1920 × 1080 without scrolling.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/TideBoardTests.cs) and what they found are in [the visual suite](audits/2-ui-fundamentals/visual-suite.md#what-tide-board-found).

## Chandlery

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Chandlery
```

Chandlery is a shop with 5,000 photos, from public API alone. Only the cards in view are made, and the photos seen last are kept.

- The filters stand beside the cards, or in a popup in a window under 720 px.
- Press a card, or Enter on it, for its photo over the whole window. The left and right arrows go on from there, and Escape goes back to the card of the last one.
- The button at the end of the header switches between its two looks, Daylight and Lamplight.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/ChandleryTests.cs) and what they found are in [the visual suite](audits/2-ui-fundamentals/visual-suite.md#what-chandlery-found).

## Phone

[Phone](../samples/Iodine.CSUI.Phone) shows what works on iPhone and iPad, a page for each part, chosen at the top. [What is different there](design/ios.md).
- **Basics** has words in several scripts, a card that grows as two fingers spread on it, a text field for the on-screen keyboard, a button, another that keeps the screen on until it is pressed again, and a list to fling.
- **Scroll** has a list down with lists in it, one across, and a box that takes the wheel, and says what the last scroll was.
- **Pointer** has a button for each effect of an iPad's pointer, and a box for each of its shapes.
- **Draw** has a sheet to draw on. Strokes follow a pen's pressure, and the lines under it say how the pen is held.
- **Drag** has cards to drag to the boxes below them or to another app, one of them a file written only once it is wanted, and boxes that take people, files or text.
- **Text** has a field of each kind, text to select and two paste buttons.
- **VoiceOver** has a slider, a switch, buttons, a dialog and a long list for a screen reader.
- **Menu** has the system's menu on two boxes, one of which can be dragged as well, a menu the app draws, and a long press of its own.
- **Glass** has the framework's glass above the system's, the same shapes over the same picture, with switches for dark, clear, tinted and flowing together.
- **NativeViews** has a map, a web page, a switch and a field of UIKit's among what the framework draws, with a bar of glass over them and a field of the framework's beside. Under the web page the same rounded box is drawn twice, by the framework and by UIKit.
- **Colour** has red in sRGB and in Display P3, a gradient and a photo in both, a photo of yours, a patch brighter than white, and what the screen can show now.
- **Services** has touch feedback, files, the share sheet, photos, power, and what the corners and the fold leave.
- **Windows** opens, closes and brings forward windows on an iPad, and lists them with their size and whether each is seen.

It needs a Mac with Xcode 27.3, the .NET workload (`dotnet workload install ios`) and, for wgpu, a Rust with the targets `aarch64-apple-ios` and `aarch64-apple-ios-sim`, so it isn't in the solution. Build wgpu for iOS once:

```bash
bash eng/ios/build-wgpu.sh
```

Then the app, any of these ways, in any order:

| Build | Command |
|---|---|
| Debug, for the simulator | `dotnet build samples/Iodine.CSUI.Phone` |
| Release on the ordinary runtime, for the simulator | `dotnet build samples/Iodine.CSUI.Phone -c Release` |
| Release with Native AOT, for the simulator | `dotnet build samples/Iodine.CSUI.Phone -c Release -r iossimulator-arm64 -p:_IsPublishing=true` |
| Release with Native AOT, for an iPhone, unsigned | `dotnet publish samples/Iodine.CSUI.Phone -c Release -p:EnableCodeSigning=false` |

`dotnet publish` compiles with Native AOT and refuses the simulator. `_IsPublishing` is how the iOS SDK does the same there; without the `-r` it builds for an iPhone. Leave out `EnableCodeSigning` once Xcode has an Apple account and a certificate to sign with.

Install and start what a build left, in a simulator that is running:

```bash
xcrun simctl install booted out/bin/Iodine.CSUI.Phone/Release/net11.0-ios/iossimulator-arm64/Iodine.CSUI.Phone.app
```

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone
```

The app's arguments come after the identifier. .NET hands an iOS app's `Main` none of them, so the sample asks iOS:

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone Draw --pen
```

| Argument | What it does |
|---|---|
| A page's name | Starts the app on that page |
| `--events` | Prints each input event as it comes, with its time in milliseconds |
| `--pen` | On **Draw**, has a made-up pen write a wave as the app starts |
| `"tap=Options"` | On **Skin**, taps the control of that name and leaves the app so, for a picture. Several are tapped one after another, and `"tap=hold Hold here"` holds a finger down |
| `post=letter` | On **Post**, brings the app to a state and leaves it so, for a picture: `scrolled`, `letter`, `menu`, `back`, `swiped`, `pulled`, `fetching`, `boxes`, `editing`, `archive`, `settings`, `search`, `write`, `discard`, `filter`, `filter-large` or `tour` |
| `"press=Share a text"` | On **Services**, presses that button by itself after a second and a half. The page writes what came of it to the console |
| `"press=Open a window"` | On **Windows**, the same. Of several, the first is pressed after two seconds and the rest three seconds apart. Every two seconds the page writes which windows there are and how many frames each drew |
| `readback` | On **Colour**, draws the patches off screen as well, writes their pixels to the console, and has the window ask for each range of colours in turn |
| `photo=/path/to/a.heic` | On **Colour**, shows that photo as one picked there, and says how bright it is |
| `high` | Has every window ask for all the colours its screen has, whichever page it shows |
| `--second` | On an iPad, opens a second window on the same page, where a check then looks |

Seven more words check the app from inside, as what UIKit and VoiceOver ask of a window can only be asked there. Each prints a line for every thing it looked at and ends the app, with 0 if all was right:

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone Text check-text
```

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone VoiceOver check-voiceover
```

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone NativeViews check-native-views
```

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone Screens check-screens
```

`Screens show 40` holds a swipe back at 40 %, for a screenshot; `Screens show field` holds one over a field that was being typed in, `Screens show map` one with a map of UIKit's on it, and `Screens show overmap` one over that map. With `fill` before `show` the screens reach the window's edges, as in an app.

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone Skin check-skin
```

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone Post check-post
```

```bash
xcrun simctl launch --console booted dev.iodine.csui.phone Colour check-colour
```

With `--second` on an iPad `check-native-views` and `check-colour` look at the second window, and at what happens in the first meanwhile and as it closes.

`Text show selection` leaves a field as a person would see it, for a screenshot. Instead of `selection` it takes `caret`, `composing`, `line`, `middle`, `floating`, `reading`, `pasting` or `all`.

[What an app for iOS takes from its package](design/ios-packaging.md) says what the build adds to it.

[Galley](#galley) has a project for the phone too, with the same sources: build `samples/Iodine.CSUI.Galley.Phone` the same way. What the two projects share is in [Phone.props](../samples/Phone.props).

### Android

[Phone for Android](../samples/Iodine.CSUI.Phone.Android) is the same app where both systems have what a page shows: **Basics**, **Text**, **Reader** (the VoiceOver page), **Scroll**, **Pointer**, **Draw**, **Drag**, **Menu** and **Glass**. [What is different there](design/android.md).

It needs a JDK 21, Google's Android SDK in `ANDROID_HOME`, a Rust with the targets `aarch64-linux-android` and `x86_64-linux-android`, and the .NET workload, so it isn't in the solution. Get the rest and build wgpu for Android once:

```bash
bash eng/android/get-tools.sh
```

```bash
bash eng/android/build-wgpu.sh
```

Then the app, with Native AOT for both processors, and onto the phone or emulator that `adb devices` lists:

```bash
dotnet build samples/Iodine.CSUI.Phone.Android -c Release
```

```bash
adb install -r out/bin/Iodine.CSUI.Phone.Android/Release/net11.0-android37.0/dev.iodine.csui.phone-Signed.apk
```

```bash
adb shell am start -n dev.iodine.csui.phone/.MainActivity --es page Text --ez events true
```

`--es page` starts it on a page, and `--ez events true` prints each input event as it comes. `-p:IodineAndroidRids=android-arm64` builds for one processor, in a third of the time. What the app prints is in the phone's log, and what ended it under the tag `Iodine`:

```bash
adb logcat -s NativeAotFromAndroid Iodine
```

An emulator draws with the computer's graphics card if it is started with `-gpu host -feature Vulkan,GLDirectMem`, and without one with `-gpu swiftshader`.

## Galley

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Galley
```

Galley is a ship's cook's tablet, made to be worked by a finger, from public API alone. A mouse drags as a finger does. It also [runs on an iPhone or an iPad](#phone), where several fingers can turn as many knobs at once.

- The stove hangs as a ship's does, so its knobs are scaled and lean. "Hang free" holds it straight.
- Push a row of the store aside: one way uses one up, the other puts it on the list to buy. The buttons do the same.
- Pull the bar at the foot up for the recipe, or press "Recipe". It stops half way and all the way.
- The three "A" buttons change the size of the words, up to twice. The button beside them switches between its two looks, Enamel and Iron.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/GalleyTests.cs) and what they found are in [the visual suite](audits/2-ui-fundamentals/visual-suite.md#what-galley-found).

## Logbook

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Logbook
```

Logbook is a document editor, from public API alone: ten days at sea in one long text.

- Select some words and the tools come up beside them: bold, italic, underline, strikethrough, a heading, or a comment. Alt+F10 goes to them from the text, and Escape puts them away.
- The comments stand level with their words, and stay with them as you type. Press one's quote to go to its words, or "Resolve" when it is dealt with.
- The outline says which heading you are under, and goes to the one you press.
- In a window under 1,120 px the outline is in a popup, and under 800 px the comments are too.
- The button at the end of the header switches between its two looks, Fair copy and Night watch.

[Its tests](../tests/Iodine.CSUI.Tests/Samples/LogbookTests.cs) and what they found are in [the visual suite](audits/2-ui-fundamentals/visual-suite.md#what-logbook-found).

## Checks and benchmarks

```bash
dotnet test --project tests/Iodine.CSUI.Tests -c Release
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- run
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- verify
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- screenshot --out docs/assets
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- text
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- timing
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- drawing
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- color
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- layout
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- services
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- tools
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- components
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- skins
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- shell
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- app --launches 10 --seconds 60 --minutes 30
```

The default output folder is `out/bench/`. For a comparison across commits, pass a distinct `--out` folder for each run and use the same hardware, runtime, scale and iteration count. Match rows in `results.json` by `Scenario`.

- `run` executes the full benchmark and writes `out/bench/results.{md,json}`. It accepts `--iterations N --warmup N --filter text --out dir`.
- `verify` runs 13 table steps in two windows. One updates incrementally and the other repaints every frame. It checks the full GPU readbacks, including the header, against each other, checks that each interaction changes the image, and verifies row counts, row order and selection. A mismatch exits with code 1 and writes `verify-retained.png` and `verify-repaint.png` in the output folder.
- `screenshot` renders the table and grid to PNG.
- `text` times the text system on its own (shaping, wrapping, caret queries, paint) and editing through a window, and writes `out/bench/text.md`.
- `timing` times timers, posted work and animation, and writes `out/bench/timing.md`.
- `drawing` times paths, SVG, images, fades, transforms, clips and scrolling, writes `out/bench/drawing.md`, and renders the gallery to `out/bench/gallery.png`.
- `color` draws the same scenes into 8 bits a channel and into the 16-bit floats of a window that shows [wide colour](design/colour.md), prints the time for both and how far their pixels differ, and writes `out/bench/color.md`.
- `layout` times wrapping, grids and virtual lists, writes `out/bench/layout.md`, and renders the layout page to `out/bench/layout.png`.
- `services` times contexts, error and loading boundaries, state styles, transitions, Tab with focus rings, key bindings, a drag and a theme switch, writes `out/bench/services.md`, and renders the services page mid-drag in both themes to `out/bench/services-{light,dark}.png`.
- `shell` opens a real window and checks the native shell through the OS: the menu bar as AppKit holds it, items chosen by AppKit's own calls and by a ⌘N posted as the OS would, save and open sheets, the clipboard holding text, HTML and a type of the app's own at once (as AppKit holds them, or as other apps read them on Windows, then put back as it was), a tray's entries clicked through SDL and following signals, what a drag out of the app hands AppKit, and windows opened with options: placed, held to their limits, moved, maximized and restored, a hidden title bar with its buttons and drag region, a transparent window, the material, a backdrop blur's surface, two windows drawing again after their device is lost, and a window of [wide colour](design/colour.md) moved between screens. `shell windows` runs only the windows, `shell clipboard` only the clipboard (on Windows through a hidden window, so it needs no GPU), `shell desktop` only what Windows does with the app (its menu bar taking the keyboard for Alt and F10, animation effects switched for a moment and put back, a title bar staying as light or dark as the app chose, and a few notifications shown and removed; it needs no GPU either), `shell colors` only the window of wide colour (on macOS: its surface and its layer as it is moved to a lesser screen and back, light above white asked for, noticed and let go, and, with the window still, every change of range, screen, power and the system's limit from every state), `shell dialogs` only the save and open sheets and a dialog with no owner, `shell openings` only submenus made as they open, in a tray and in the macOS bar, `shell views` only AppKit's own views in a window (a press on one closing a popup, the keyboard going to one and coming back, and a window with a map in it closing; macOS), and `shell lifecycle` only a wake asked for from another thread, the screen left to the system's setting and kept on while a node that asks for it can be seen, a real window's frames allocating nothing with input posted from another thread, windows activated, windows closing and the app quitting: a closed window frees its renderer and secure keyboard entry with no `Dispose`, `Closed` and `Frame` handlers dispose other windows, and the last window's close button and a quit ask the windows first (or the app's `QuitRequested` handler), with `Platform.Run` still running a second later. It runs before the bench's headless GPU starts.
- `tools` times the accessibility tree and its diff, test steps, an idle trim, the inspector and DevTools, writes `out/bench/tools.md`, and renders the inspector over the services page to `out/bench/inspector.png` and DevTools on it to `out/bench/devtools.png` and `devtools-graph.png`.
- `components` times the headless primitives (building toggle and radio groups, the arrow keys, presses of toggles, switches and check boxes, a parent check box, a moving progress bar and meter, a part opening and closing, typeahead), each with the frame it causes, and writes `out/bench/components.md`.
- `app` measures what a person using an app would notice and writes `out/bench/app.md` (`app-aot.md` when published with Native AOT): cold start to the first frame over `--launches` new processes, input-to-present latency and missed frames over `--seconds` in a real window, and a soak that opens, uses and closes windows offscreen for `--minutes` (or `--cycles` times) and fails unless memory, GPU memory and the live counts stay flat. `--soak-only` skips the two that open windows, for a machine with no display. See [the app metrics](design/performance.md#app-metrics).
- `skins` times the Mac, Windows, Linux and iPhone skins' controls, each beside the same interaction on the bare headless control under it, so the difference is what the look costs, and writes `out/bench/skins.md`. Like `components`, it takes `--alloc-check`, which fails if a row allocates more than its budget: what building or typing allocates by design, and nothing for every other row. CI runs both checks under JIT on macOS.
- `dotnet test -c Release` runs the reactive-core tests, the zero-allocation gate and the leak checks (see [Tests](design/tests.md#tests)). The gate needs Release: a Debug build turns off the JIT optimizations it measures, and steady frames that change text then allocate.
