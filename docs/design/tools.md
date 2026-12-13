# Tools: accessibility, testing, the inspector and idle memory

**Accessibility tree.** `window.Accessibility()` describes the window as a screen reader would see it: a tree of `AccessNode`s, each with a role, a name, a value, states, bounds and children. Most of it comes from what nodes already are, so an app writes little:

- **Roles from node kinds.** A text field is a textbox, a text area a multi-line one, a text a label, a node with a click handler a button, a scroll container a scroll view. A focusable or labelled box is a group. Every other box is left out, and its children join its parent, so the dozens of layout boxes in a card collapse to the card's text.
- **Names from content.** A button, link, tab, checkbox, menu item, heading, list item, cell, column header or tooltip with no label is named by the text inside it, with whitespace collapsed (`Div().OnClick(…).Child(Text("Save"))` is a button "Save"). Their plain text is their name and never a node of its own, labelled or not, so `Div().Role(Role.ListItem).Label(title).Child(Text(title))` reads once. A button and the other controls are leaves: everything in them is part of them. A list item, cell, heading or tooltip keeps as children what has a role of its own, such as a button in a list row. What names itself (a button, a link, a field, an image) stays out of its name, while text inside a plain group still counts.
- **What an app adds** is what nodes cannot say: `.Role(Role.List)`, `.Label("Close")` for an icon button, `.Heading(1)`, `.Checked(() => on)`, `.Expanded`, `.Selected`, `.Range(() => v, 0, 10)` for a slider (NaN for "no value now"), `.AccessOrientation(…)`, `.Description`, `.AccessValue`, `.LabelledBy(label)` to be named by another node's text and follow it, and `.AccessibilityHidden()` for decoration. Each takes a function where the value changes, bound like any other value, so a change marks the node for the tree.
- **States** come from the store where it knows them (focused, focusable, disabled from `.Disabled`, multi-line for a text area) and from the app for the rest (checked, expanded, selected).
- **Actions.** `window.DoAccessAction(node, action, value)` does what an assistive tool asks. Click runs the click handler (or focuses the node), Focus focuses, ScrollIntoView scrolls, SetValue replaces a text field's text as one undo step, and `.OnAccessAction(AccessAction.Increment, …)` handles the rest. A disabled node refuses, and a handler that throws goes to its error boundary.
- **Live regions.** A node marked `.Live()` (polite) or `.Live(LiveRegion.Assertive)` raises `window.Announced` with its new name when the tree, brought up to date, finds it changed. `tree.ChangedSince(previous)` lists the nodes whose role, name, value, states or bounds differ.
- **Kept once asked for.** Nothing is made until something asks: a test, or a screen reader connecting. From then the window keeps the tree as records, one per accessible node, with its role, states, bounds, the strings for its name and value, and its children as a span of one shared array. Asking again brings the records up to date by following the marks the store leaves on a node, and on each node above it, when its text, children, visibility, layout, focus, `.Disabled` or anything an app said about it changes. A frame that changed nothing a screen reader sees visits no node. Positions follow move marks of their own: layout marks a node whose box it changed or that joined a new parent, scrolling marks the container whose offset changed, and each mark leaves a mark on the nodes above that one is below. Positions are summed again only down those paths, so a repaint that moved nothing sums none. Layout compares old and new boxes only once a tree is kept, so a window nobody reads costs what it did. `Accessibility()` makes `AccessNode` objects from the records, and an idle trim lets the records go unless a screen reader is connected. Each node of the store carries an `Access` flag only if the app said something about it, so an app that never asks pays one table it never fills.

**The platform adapter.** On a window on screen, the tree reaches screen readers through [AccessKit](https://github.com/AccessKit/accesskit-c) (accesskit-c 0.24, MIT or Apache-2.0): VoiceOver through NSAccessibility on macOS, Narrator and NVDA through UI Automation on Windows, Orca through AT-SPI on Linux.

- **Made with the window.** `PlatformWindow` makes the adapter before the window first shows, as Windows requires. A `SignalWindow` on it describes itself; anything else drawn there shows as an empty window with its title.
- **Nothing until a screen reader asks.** No tree is built and nothing crosses to AccessKit while none is running. When one connects, the whole tree goes across once. After that, each drawn frame (and a focus move or an announcement that draws nothing) sends only the nodes whose role, name, value, states, bounds or children changed, and the focus. Each record notes the update that last changed it, so nothing is compared against an older tree, and once its arrays have grown an update allocates only the strings for names and values with new text. A node's AccessKit id is its handle, slot and generation, so a slot reused later is a new node to the screen reader.
- **Coordinates** are logical px, with the window's scale as the root's transform: AccessKit works in physical pixels.
- **Requests** (press, focus, set value, increment, expand, scroll into view) run `DoAccessAction` on the UI thread. They are posted, because AT-SPI calls from a thread of its own, and an adapter must not be updated from inside its own callback.
- **Announcements.** `Announce` becomes a live label under the window, which is how AccessKit has the screen reader speak it.
- **Text in fields.** A field's or area's text goes across as text runs, one per visual line and at most 255 graphemes each, with each grapheme's UTF-8 length, position and width and where its words start, and the field says where its selection's ends fall in them. That is what lets a screen reader read by character, word and line and follow the caret. A screen reader selecting text selects it in the field. The runs are kept beside the field's record: an edit lays out again only the lines it touched and carries the rest over shifted, except lines holding right-to-left text in the paragraph it touched, whose spaces and digits take their direction from text that may be on another line; a scroll moves them, a caret move only finds the selection again, and only runs that changed are sent. A single-line field's value is its runs. A password field's runs are its mask.
- **Checked from end to end on macOS.** `--access-check` opens the services page and reads it back through AppKit's accessibility API, in process, as VoiceOver would: buttons titled by their text, the three lists with their cards, static text and the heading. It then presses Light (or Dark) and Add a card through the same API, and sees the theme switch and the new card appear (one element: a card is named by its title, with no text nodes of its own). The Windows and Linux adapters are written but untried, and Linux's library isn't shipped yet (see [Limitations](../limitations.md)).

```csharp
var tree = window.Accessibility();
tree.Get(Role.List, "To do").QueryAll(Role.ListItem)    // the cards of a column, by role and name
tree.Focus?.Name                                         // what has focus, as a screen reader would read it
Console.Write(tree.Dump());                              // one line per node: role "name" value states
```

**The testing package.** `Iodine.CSUI.Testing` drives a real `SignalWindow` on a host with no GPU and no OS window. Real text is shaped and laid out; input goes through the same hit testing, focus and keymaps as in an app, and time is manual. Tests find nodes the way a user does, by role and name, so they keep passing when the layout changes:

```csharp
[Fact]
public void A_card_dragged_by_role_lands_in_the_next_column() => TestWindow.Run(() =>
{
    using var w = new TestWindow(() => Board());
    var card = w.Get(Role.List, "To do").QueryAll(Role.ListItem)[0];
    w.Drag(card, w.Get(Role.List, "Doing"));
    Assert.Equal(card.Name, w.Get(Role.List, "Doing").QueryAll(Role.ListItem)[^1].Name);
    w.Key("secondary-n");                       // ⌘N on macOS, Ctrl+N elsewhere
    w.Click(w.Get(Role.TextField)).Type("Write the README").Key("enter");
    w.Advance(TimeSpan.FromMilliseconds(300));  // animations finish, timers fire, one frame per 1/60 s
});
```

- **`TestWindow.Run`** runs the test on a fresh thread of its own, on manual time, so tests start from an empty store and run in parallel. A text system serves one thread at a time, so each window borrows one from a pool and gives it back when it closes. Given a function, it returns what the test returns: plain values, since nodes and signals belong to the test's thread.
- **Finding.** `Get` (exactly one, else an error listing what is there), `Query` (one or none), `QueryAll`, `GetByText`, scoped to any node with the same calls. A role and a name, exact or by substring.
- **Input.** `Hover`, `Click` (with a button, modifiers and a count), `DoubleClick`, `Press`/`Release`, `Drag` in steps, `Wheel`, `DropFile`, `Key` with keystroke text as keymaps take it (`"secondary-k secondary-t"` is a sequence), `Type` (one text event per character), `Tab`. Each draws a frame afterwards, as the loop would.
- **Targets** are accessible nodes, framework nodes or points.
- **`Snapshot()`** prints the tree, for a test that pins a whole screen's structure. `Do(node, action)` performs an accessibility action and fails if nothing took it.
- **`TestWindow.Attach`** mounts an app that builds its own `SignalWindow`, such as the sample pages.

**The inspector.** **⌥⌘I** (Ctrl+Alt+I elsewhere) opens it in any `SignalWindow`; the shortcut is `window.InspectorShortcut`, and `null` turns it off. Point at anything, plain boxes and text included, to outline its margin, border, padding and content, with its kind and size above it. A side panel shows its path from the window, text, position and size, the style properties that differ from the defaults, its states (hovered, focused, disabled, the state styles in force, scroll offset) and what it handles (click, keys, drag, drop, actions, key context, role), with the last frame's times and counts. A click keeps the node; the arrow keys walk to its parent, first child and siblings; Enter or Esc stops picking. Once a node is kept, the app has its input back, and the panel follows the node's values live; ⌥⌘I picks again, and again closes.

![inspector](../inspector-signals.png)

It draws straight into the window's scene, after overlays and the drag preview, and makes no nodes: the app's tree, hit testing, accessibility tree and live counts are what they were. The same is true while it is closed: its only cost is one keystroke compare per event.

**DevTools.** On a window on screen, the inspector's shortcut opens DevTools instead: a second window, built from the framework's own nodes, `VirtualList` and text fields, on the same thread and in the same store as the window it looks at. It picks in that window as the inspector does, outlining what the pointer is over; a click shows the node in DevTools and leaves the app its input. `window.OpenDevTools()` opens it from code, and `window.OpenDevTools(host)` opens it on any host, such as a test's.

- **The tree.** The window's nodes, one row each, by kind (`div`, `text`, `textfield`, `image`, …), with a text node's text, or how a box lays out and what it answers to (`row · scroll · click`). Rows open and close with a click on the triangle or a double click, and the arrow keys walk them: Up and Down to the next row, Right to open a row or go into it, Left to close it or go to its parent. Hovering a row outlines its node in the window. Picking or selecting a node opens the rows above it and scrolls to it. The tree follows the window: when the window draws, DevTools catches up within `RefreshInterval` (100 ms), so it keeps up without slowing an animation.
- **Elements.** The selected node's kind and slot, its path from the window, its position and size, its states (hovered, focused, disabled, the state styles in force, scroll offset), what it handles, and its style: 29 properties, from width to cursor, each a text field showing what the node draws with now, bound colours included. A property's name is grey while it is at its default.
- **Editing.** A value typed and entered, or left by Tab or a click elsewhere, is written to the live node, and the window lays out and paints again. Lengths take `auto`, `120` or `50%`; padding, margin, border and radius take one to four numbers as in CSS (`8 12`); colours take `#rgb`, `#rrggbb`, `#rrggbbaa` or `transparent`; choices take their name (`row`, `space-between`, `semibold`). ↑ and ↓ step a number by 1, Shift by 10, Alt by 0.1; a length in percent steps by percent, and `auto` starts from the node's laid-out size. Dragging a property's name sideways steps it too, one step every 2 px. A value that doesn't parse is refused, and the pane says why. Edited properties are marked with a dot; Revert puts them back.
- **Copy as code** puts on the clipboard the builder calls that make the edited properties, one per line (`.W(200)`, `.Px(8).Py(4)`, `.Bg(Rgba.Hex(0xFF0000))`), or, with nothing edited, those for every property not at its default.
- **Graph.** What writes to the selected node, from right to left: the node, the bindings that write to it, what they read, and on back to the signals at the start, as boxes in columns joined by paths. Each box gives what it is (signal, memo, binding, effect), its name or where it was made (`Board.cs:42`), its value with its type for a signal (`3 : int`) or a memo's last value, how many times it has run, and how many other computations read it. One that runs again flashes, and its paths light up.
- **Names and sites.** `.Named("query")` names a signal, memo or effect for the graph, at any time. Where each was made comes from `[CallerFilePath]` and `[CallerLineNumber]` on `Signal`, `Memo` and `Effect`, and run counts from the graph's update loop. Both are kept only while a graph records: while a DevTools window is open on its thread, or from the start with `IODINE_DEVTOOLS=1`. Otherwise the only cost is a test of a field on each run and of a static on each signal made; the table benchmark measured the same before and after, under the JIT and Native AOT.
- **Values** are shown through their own `ToString`, called without boxing a struct, with strings quoted, `true` and `false` as C# writes them, collections as a count, and line breaks as ⏎, cut to 60 characters. A computation with neither a name nor a site shows as *unnamed, made before recording*.

![DevTools: the tree of the services page with a card's text picked, and its style as text fields](../devtools-signals.png)

![DevTools' graph: the signal "chart broken", false, read by a binding that writes the throughput text](../devtools-graph-signals.png)

```csharp
var query = Signal("").Named("query");
var results = Memo(() => Search(query.Value)).Named("results");
Effect(() => status.Value = $"{results.Value.Count} found").Named("status line");

var tools = window.OpenDevTools();   // or ⌥⌘I; OpenDevTools(host) for a host of your own
tools.Select(row);                   // show a node; tools.Pick() picks one in the window
```

**Hot reload.** With `dotnet watch` or an IDE applying edits to a running app, each signal window builds its tree again from its root function once new code is in. `Iodine.CSUI` declares a `MetadataUpdateHandler`; the runtime calls it from whatever thread applied the edit, and it posts the rebuild to every UI thread's dispatcher, so each window rebuilds on its own thread at its next pass. The rebuild disposes what the root function made, as closing the window does (nodes, bindings, effects, timers and key bindings made inside it), frees the old tree, and runs the root function again. State the app keeps outside the root function, such as signals in its model, keeps its values; focus, hover, scroll offsets and what the root made start again. A screen reader is sent the whole new tree. Under Native AOT nothing is reloaded, and the handler is never called.

```csharp
var model = new BoardModel();                         // outside the root function: kept across edits
SignalWindow.Mount(host, () => Board(model));         // the root function: run again after each edit
```

Key bindings made while a component is built now belong to it: `keymap.Bind` inside an owner (a root function, a `Show` branch, a `For` row) removes the binding when that owner is disposed, so a rebuild doesn't bind them twice and a closed panel's shortcuts go with it. Bindings made outside any owner stay until removed.

**Errors and messages.** `Diagnostics` in `Iodine.CSUI.Core` is where what the app's own code does not catch goes.
- **`Diagnostics.UnhandledError`** is raised, on the UI thread, for an exception from a handler, a posted action, a timer, a frame or a hot-reload rebuild that nothing else caught. Setting `Handled` keeps the loop running; otherwise the exception goes on up and out of `Run`, as before. A rebuild whose root function throws shows a red view naming the error in place of the window's content and raises the event even when no handler takes it, since a hot reload should not end the app.
- **`Diagnostics.Message`** gets what the framework has to say about things outside the app: wgpu's validation errors, a missing or failing accessibility adapter, an image file that could not be read. Each says where it came from (`DiagnosticOrigin.Gpu`, `Accessibility`, `Platform`, `Image`). With no handler, a message goes to `System.Diagnostics.Trace`, never to stderr: a library has no console of its own, and the banned-API list holds `System.Console` out of every package.
- A handler that throws is caught and traced, so a broken logger cannot end the loop.

**Idle trim.** [An explicit trim](../history/optimizations.md#per-row-memory-smaller-records-less-headroom-explicit-trim) gives memory back when the app calls `UI.TrimExcess()`. A UI thread now also does it by itself once it has been quiet: no frames, no input and no windows opening or closing for `IdleTrim.Delay` (30 s by default).

- **Only when it is worth it.** It trims if the thread holds at least `IdleTrim.MinBytes` (4 MB) and its arrays are mostly empty: more than twice the live nodes or graph records, plus a margin. A thread showing a large window it still uses holds what it needs, and is left alone.
- **When it runs.** One timer, re-armed by activity rather than made anew: `Draw`, `Dispatch` and closing a window note the time, and the timer, when it fires, either sleeps again until the quiet period ends or trims. It trims after the dispatcher's batch has finished, never inside an effect or a build.
- **Watching.** `IdleTrim.Count` and the `IdleTrim.Trimmed` event (bytes before and after) report it. `IdleTrim.Delay = Timeout.InfiniteTimeSpan` turns it off.

**Continuous integration.** `.github/workflows/ci.yml` builds and tests on macOS, Linux and Windows, on .NET 10 and .NET 11, and publishes the demo with Native AOT on each, failing unless the warnings are exactly the six from Silk.NET's native library loader. Each OS restores only its own HarfBuzz native library; `-p:IodineAllNatives=true` restores all three, as a build for other machines needs. GPU tests skip without an adapter, unless `IODINE_GPU_TESTS=on` says there is one: then they fail, and CI sets it on macOS and Linux, which gets Mesa's software Vulkan so they run there. A policy test keeps every GPU test skipping through that one switch. A build that isn't published keeps wgpu's native library under `runtimes/<rid>/native`, which Silk.NET looks for through the dependency context; that failed on the Linux runner, so the GPU context also looks there directly. Windows runners have only WARP, Direct3D 12's software adapter, on which wgpu crashes creating a render pipeline, so CI turns the GPU tests off there (`IODINE_GPU_TESTS=off`). `bench gpu` prints the adapter wgpu chose. AccessKit's Linux library isn't in the repository yet, so the Linux job downloads accesskit-c's release, checks its hash, strips the library and runs the adapter's tests against it, then uploads the stripped library as an artifact. Pixel `verify` and the windowed smoke run need a real GPU and stay local steps. On macOS the test job also runs `bench shell lifecycle`, which opens real windows: a closed window frees its renderer and secure entry, `Closed` and `Frame` handlers dispose other windows, and the close button and quitting ask the windows first. Linux runners have no display, and Windows' only adapter can't draw. Tests run through the xunit executable, which prints each test's start and finish, so a crashed test process names the tests that never finished. Linux also runs the policy tests, and a job of its own builds the guide into an empty `site/public`, so a page can't rely on an image only a stale copy provides. Every job installs the SDK `global.json` names.

The first run built everything on all three. macOS passed. On Linux, Chinese text found no fallback font (the runner had none installed), one width differed from a fresh shaping by rounding, and wgpu's library did not load, so the GPU tests skipped. On Windows the test process crashed partway through. The workflow now installs a CJK font and prints the library loader's own error.

**What it costs**, measured by `bench tools` on one thread after warm-up (Apple M5 Pro, .NET 10), on a host with no GPU:

| operation | median µs | allocated | note |
|---|---:|---:|---|
| accessibility tree of the 1,000-row table | 22 | 166 KB | 1,012 accessible nodes of 7,030, as objects made from the kept records |
| which nodes changed after relabelling 100 rows | 9.7 | 2.2 KB | diff of two trees; 100 changed |
| adapter: the whole table sent as a screen reader connects | 171 | 0 B | every node walked, and 1,012 described and pushed |
| adapter: what changed sent, after a frame selecting a row | 0 | 0 B | nothing a screen reader sees changed |
| adapter: what changed sent, after a frame that repaints and moves nothing | 0 | 0 B | no position summed again; 7 µs before move marks |
| adapter: what changed sent, after a frame changing the header's count | 15 | 48 B | the header's label and the positions after it; 22 µs before |
| adapter: what changed sent, after a frame scrolling the rows | 105 | 0 B | every row moved |
| adapter: what changed sent, after a frame swapping two rows | 25 | 0 B | 3 nodes pushed; the frame itself takes 85 µs |
| adapter: a 200-paragraph text area sent as a screen reader connects | 405–407 | 0 B | 98,599 characters, every visual line a text run |
| adapter: what changed sent, after a caret move in the area | 30 | 0 B | the selection only: the runs are kept |
| adapter: what changed sent, after a keystroke in the area | 55 | 197 KB | the line typed in pushed; the area's value, its whole text, one string |
| accessibility tree of the services page | 0.5 | 5.3 KB | 28 accessible nodes of 61 |
| test step: find a button by role and name, click it, draw | 1.3 | 5.5 KB | the find makes the tree's objects |
| test step: click a node already found, draw | 0.9 | 0 B |  |
| idle trim, 30 s after closing a 10,000-row window | 3,583 | 0 B | once, cold; 28.2 MB held, 0.08 MB after |
| frame: pointer moves over the table, inspector closed | 0.17 | 0 B | 1 px a frame: a restyle when it crosses into a row |
| frame: pointer moves over the table, inspector picking | 87 | 3.8 KB | a repaint with the panel |
| 1,000 effects run again, DevTools closed | 14.5 | 0 B | nothing recorded |
| 1,000 effects run again, DevTools open (recording) | 17.2 | 0 B | each run counted: about 3 ns a run |
| frame relabelling 100 rows, DevTools closed | 97 | 0 B | |
| frame relabelling 100 rows, DevTools open (recording) | 91 | 0 B | the same, within noise |
| DevTools catching up with the table (Elements) | 81 | 48 KB | a row's label selected: the 1,000 rows above it open, flattened again, its style read again |
| DevTools catching up with the table (Graph) | 67 | 50 KB | the same label: 3 boxes, its binding found by a scan of the graph |

- **The tree a window keeps** is records, not objects. `Accessibility()` turns them into `AccessNode`s for a reader that asks now and then, such as a test after a step: about 0.02 µs and 0.17 KB per accessible node, its rarer fields (a description, a placeholder, a level, a range, an active descendant) in an object made only for a node that has one. The strings are the records' own, made when a name's text changes, so asking twice makes no new ones.
- **With a screen reader running**, a frame of the 1,000-row table that selects a row costs nothing more, since it changes nothing accessible. One that swaps two rows costs about 25 µs more and allocates nothing: the list's 1,000 children are gathered again (about 10 µs), the two rows' positions are summed again, and three nodes are described and pushed. Without one, a frame costs what it did.
- **Closing the inspector** puts frames back on the restyle path. While it picks, each move repaints the window and formats the panel's text, which a developer tool can afford.
- **DevTools while closed** costs a field test per computation run and a static test per signal made. The 1,000-row table benchmark measured the same with it as before it, at every row and allocation count: under the JIT, interleaved runs of create 1,000, update every 10th, swap and create 10,000 rows were equal, and under Native AOT, runs at three sizes of environment padding were within noise. Open, recording adds about 3 ns to each run and allocates nothing once a computation's count is kept. DevTools catches up at most every 100 ms, and then it allocates: about 80 µs and 50 KB for a tree of 1,000 open rows, which a tool a person reads can afford.

> **Decisions for the caret, accessible positions and buttons (phase 7)**
> - *Kept: a caret move moves its quad in place.* The quad takes its draw order when the field is painted, as if it covered the field's whole inside, so it can go anywhere there without being ordered again. Up or Down a line in the 200-paragraph area went from 46 to 0.30 µs under the JIT, and from 67 to 0.32 under Native AOT. A move that selects, composes or scrolls the field repaints, as before.
>   - *Not built: the field painted again into a range the scene keeps for it.* Only one quad changes, so a range would be machinery for nothing.
> - *Kept: move marks in the layout tree, kept only while something reads positions.* Each node's layout record had a spare byte of padding, so the marks cost no memory: one for a box that layout changed or a node that joined a new parent, one for a scroll offset that changed, and one for a mark below. The kept accessibility tree follows them. A frame that repaints and moves nothing went from 6.7–7.2 µs to 0 (7.6 to 0 under AOT), and one that changes the header's count from 22 to 15 (19.6 to 12.5).
>   - *Changed after measuring: "below" means strictly below.* With the mark also on the node itself, clearing a scrolled list's marks visited all 1,000 rows, 4–5% on the scroll row.
>   - *Changed after measuring: boxes compared, and new children marked, only while a tree is kept.* Comparing on every box write cost layout 2.5–4%, and marking in the layout tree's `AppendChild` cost 8–11% on mounting 100 boundaries, with no screen reader watching either. Both now wait for the first tree.
>   - *Measured, left: the scroll row is 2% slower under AOT* (120.5 against 118.7 µs, medians of eight pairs), as is the whole table sent on connecting, whose code did not change. A build without the test's counter of summed positions was no faster.
> - *Kept: a click handler makes a node a button that Tab reaches.* The accessibility tree already called it a button, and Enter and Space already clicked it once focused, but only `.Focusable()` let it be focused. `.Focusable(false)` opts out.
> - *Kept: ring quads only while a ring shows in the window.* With every clickable node focusable, each table row reserved a clear ring quad: the table's 61 quads became 118, creating 1,000 rows took 9% longer, removing one 18% and scrolling 11%. Now the table draws its 61 quads and takes its old times. The Tab that shows the first ring repaints, as does the click that hides the last; between them, Tab restyles in place as before.
>   - *Rejected: one window-wide flag in the store.* Two windows on one thread share a store, and a ring shown in one would put quads in the other.
>   - *Rejected: a ring quad for the focused node only.* A Tab restyle would then leave a scene a repaint would not make, which the scene-equality test catches.

> **Decisions for DevTools and hot reload (phase 6)**
> - *Kept: DevTools is a second window in the same store, on the same thread, made of the framework's own nodes.* It reads the app's records directly, with no protocol, copies or locks, and its tree is a `VirtualList`, its fields `TextField`s. Two windows sharing a store already worked, each with its own restyles, focus and hover; picking and the stats leave DevTools' own root out.
>   - *Rejected: a separate process talking to the app.* It would need a serialised copy of the tree and graph, sent on every change, to show what the app holds in memory already.
>   - *Rejected: the panel drawn into the app's own window.* The inspector does that, read-only. Text fields, scrolling and a graph view need their own nodes and focus, which would then be in the app's tree, its hit testing and its accessibility tree.
> - *Kept: recording per graph, as a field.* Each thread's graph has a `Records` field, tested in its update loop and its memo and effect factories; a static test filters signals made, which have no graph at hand. The JIT and AOT table runs measured the same as before.
>   - *Rejected: one process-wide switch.* Tests run windows on many threads at once, and one opening DevTools would have made every other thread record, breaking their allocation checks.
> - *Kept: sites from `[CallerFilePath]` and `[CallerLineNumber]`.* The compiler writes them in at each call, so a site costs two arguments and no stack walk, and works under Native AOT. Signals keep theirs in a `ConditionalWeakTable`, so a signal holds no field for them.
> - *Kept: values as text through constrained `ToString`.* A struct's `ToString` is called on it in place, never boxed; references are read as objects as they are. The boxing test checks the formatter.
> - *Kept: a list of 29 style properties, each read and written by a `switch`.* No reflection, so it works the same under Native AOT, and each property parses what a person would type (`8 12`, `#336699`, `space-between`) and writes the builder call that makes it.
> - *Kept: DevTools catches up with the app at most every 100 ms.* It reads the whole tree again when it does (about 80 µs for 1,000 open rows), so following an animation at 60 frames a second would cost the app's frame time for a view a person reads.
> - *Kept: hot reload rebuilds each window from its root function.* The runtime has replaced the methods; running the root function again is the one way every edited builder runs. State outside it is kept because the app holds it. Updating only the nodes an edit touched would need to know which builder made each node, which the framework doesn't record.
> - *Fixed while building it: rows a virtual list gives other items during a frame got their state styles a frame late.* The window resolved state styles before the lists made their rows, so a row whose bound colour changed with its item, and which had a hover style, showed its old colour for a frame and, with no other change, until the next event. The window now resolves again after the lists update, and a test scrolls a row with both into view and checks its colour after one draw.
