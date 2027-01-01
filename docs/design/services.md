# Framework services: context, error and loading boundaries, state styles, transitions, focus rings, actions, drag and drop, themes

**Context.** A `Context<T>` names a value that one part of the tree provides and anything built inside it can read, without passing it through every function in between:

```csharp
static readonly Context<Signal<User>> CurrentUser = new(Guest);

UI.Provide(CurrentUser, signedIn, () => Shell())       // everything Shell builds can read signedIn
Text(() => CurrentUser.Value.Value.Name)                // the nearest value provided above, or the default
```

- **How it is found.** Each owner points at the chain of values provided above where it was made, set once when it is created: a provider adds a link, and every other owner shares its parent's chain. A read walks up from the running code to the nearest owner, then along that chain. So the branches of `Show`, the rows of `For` and `VirtualList`, a drag's payload and preview, bindings and effects all see what was provided above where they were made, even when they run much later. What a frame or an event builds later (a virtual list's rows, a drag's preview) is built as the owner that made the list or the source, through `Graph.RunAs`.
- **Change.** The value itself is fixed for the subtree. Provide a signal, or a `Func<T>`, when it should change; bindings that read through it follow it.
- **Cost.** The link stores its typed value directly. Providing a reference takes one link and an owner slot. A lookup walks links without allocating. The [component tests](tests.md) measure construction separately from interaction frames.

**Error boundaries.** `.ErrorBoundary(content, (error, retry) => fallback)` builds `content`, and shows the fallback in its place if anything in it throws:

```csharp
Div().ErrorBoundary(
    () => Chart(data),
    (error, retry) => Div().Children(Text(error.Message), Button("Retry", retry)))
```

- **What it catches.** An exception while the content is built; one from a binding or effect inside it when that runs later; one from an event handler (click, key, action, drop) on a node inside it; one from a timer or frame callback made inside it, which runs later with no node of its own; and one from a `VirtualList` row or a drag's payload or preview, built long after the content. A failed `Resource` load is caught where its `Value` is read. An exception in a memo goes to whatever read it, so it is caught where it is used, and to everything that reads it until its sources change.
- **Nothing leaks.** When the content fails part way through being built, everything it had made is freed: nodes, bindings and owners. The tests count them.
- **Several at once.** When bindings inside it throw in the same write, the boundary shows its fallback once, for the first, and keeps the rest from going further out.
- **Retrying.** `retry` builds the content again from scratch. An exception in the fallback itself goes to the next boundary out, so a broken fallback cannot loop.
- **Without one.** An exception with no boundary above it comes out of `Dispatch` or `Draw`, or out of the dispatcher for a timer. The effects queued after the one that threw still run first; several exceptions come out together as an `AggregateException`.

**Loading boundaries.** `.Suspense(content, fallback)` shows the fallback until every resource the content reads has loaded for the first time:

```csharp
var user = UI.Resource(() => userId.Value, (id, ct) => LoadUser(id, ct));
Div().ErrorBoundary(
    () => Div().Suspense(() => Profile(user), () => Spinner()),   // Profile reads user.Value
    (error, retry) => Text("Could not load: " + error.Message))
```

- **What holds it up.** Reading a resource's `Value` while it is `Pending` (loading, with nothing loaded yet) holds up the nearest boundary above where it is read, once per resource, until that load ends: it lands, fails, is replaced by `Mutate`, or the resource goes. The boundary provides itself as a context value, so the read finds it the way a binding finds a provided value. Reads in the fallback hold up the next boundary out, not their own.
- **The content keeps running.** It is built at once and kept while it waits, out of the tree: its bindings run and its loads go on, so it shows the moment the last one lands, with nothing left to build. Detached rather than hidden in place, it takes no layout, paint, hit test, Tab stop or accessibility node, and none of those paths needs a check to skip it.
- **What does not.** Loading again with a value in hand (`Refreshing`) keeps the content, so a list being refreshed does not flash a spinner; read `Loading` to show that. A resource with no source yet (`Unresolved`) holds nothing up: nothing is loading, and a detail pane with nothing selected would otherwise show its spinner for ever. A failed load lets the content show, and its `Value` throws to the nearest error boundary, so an `ErrorBoundary` around the `Suspense` puts the error where the spinner was.
- **Later reads.** Something built inside later, a `Show` branch or a list row, that reads a resource still on its first load brings the fallback back until it lands.
- **Cost.** A boundary costs about 0.19 µs to mount and close, close to an error boundary's 0.2 µs; landing one load under 100 boundaries, each swapping its fallback for its row, is part of the 101 µs row below.

**State styles.** A node can change its style while it is hovered, pressed, focused, dragged over or disabled:

```csharp
Div().Bg(t => t.Surface).Border().Focusable()
    .Hover(s => s.Bg(t => t.SurfaceRaised))
    .Active(s => s.Bg(t => t.Border))
    .FocusVisible(s => s.BorderColor(t => t.Focus))
    .Disabled(() => done.Value.Count == 0, s => s.TextColor(t => t.TextMuted))
```

- **States.** `Hover`; `Active`, pressed with the left button until it is let go anywhere, or with Space while focused; `Focused`; `FocusVisible`, focused from the keyboard rather than by a click; `FocusWithin`, it or something inside it focused; `DragOver`, a drag it would take is over it; and `Disabled`. `.When(states, style)` styles a combination.
- **Component states.** What a control holds or shows: `Highlighted`, `Open`, `Checked`, `Indeterminate`, `Selected`, `Starting` and `Ending` (a transition's first frame and its exit), `ReadOnly`, `Required`, `Filled`, `Dirty`, `Touched`, `Valid`, `Invalid`, `Complete` (a progress bar at its maximum) and `Emphasized` (a selected row while its list holds focus in the active window). A control sets them with `.State(NodeStates.Open, () => open.Value)`, several at once with `.State(mask, () => states)`, or through the accessibility setters that mean the same: `.Checked(…)` sets `Checked` or `Indeterminate`, `.Expanded(…)` sets `Open`, `.Selected(…)` sets `Selected`. `ReadOnly`, `Required` and `Invalid` also reach assistive technology. `node.States` reads what holds now.
- **Which wins.** When several states hold, their styles apply in a fixed order: Hover, FocusWithin, Focused, FocusVisible, Active, DragOver, then the component states in the order above, then Disabled. So a pressed button looks pressed while hovered, a checked one looks checked while pressed, a closing popup takes its exit style whatever else holds, and a disabled control looks disabled. Styles for one state apply in the order written.
- **Base and effective style.** What the node is given directly, by the fluent API or a binding, is its base. Before layout, the window works out the effective style of only those nodes whose state changed. A change to box colours alone restyles the quad in place, and one that also changes the text colour restyles the quad and recolours the text under the node where it lies, as a bound text colour does. Anything else, such as padding, size or border width, lays out again.
- **What a node keeps.** A node with state styles or component states has an object of 496 B: its base, a whole style of 452 B, its states, and what its styles read. Its variants are entries in one array its store keeps, so they allocate nothing once the array has room, and a node that only keeps states has none. That object is most of what building such a node allocates.
- **Disabled.** A disabled node and everything in it take no pointer, key, action or drop events, lose focus if they had it, and are skipped by Tab.
- **Opacity and transforms.** `s.Opacity(…)`, `s.Scale(…)` and `s.Transform(…)` draw the node through its layer while the state lasts: `.Hover(s => s.Opacity(0.8f)).Active(s => s.Scale(0.96f))` fades a button on hover and shrinks it while pressed. The node's own opacity and transform, set or bound, are kept as its base and show again when the state ends; one written while a state holds its value waits until then. With a transition they move in place, as a bound opacity or transform does: the layer's opacity or matrix rewritten, nothing repainted. Fading and scaling 40 buttons under the pointer is in the zero-allocation gate.
- **Always on.** `.When(NodeStates.None, style)` holds whatever the node's states are. It stands over everything written to the node itself, what a general `Bind` writes included, and under every state's style: the place for an override of a look whose insides the caller doesn't know.
- **When the functions run.** A style function runs in its node's place in the tree each time the node's style is worked out, and follows what it read: a signal, a context, a theme. While its states hold, a change to one of those works out that node's style again, before the next layout. Out of those states it follows nothing, so a signal read by the hover style of 1,000 rows wakes the one under the pointer.
  - *Themes.* `s.Bg(t => …)`, `s.TextColor(t => …)` and `s.BorderColor(t => …)` read the node's own theme, the one provided to its subtree or else the app's, as does `Themes.Current`. A switch of a provided theme works out the styles under it and no others.
  - *What it costs.* A node whose state styles read nothing has no computation for them. One that reads something has one while it does, lent from a spare that every style runs with first, so moving a hover along nodes whose styles read a signal allocates nothing. Keeping the reads takes about 0.02 µs of a 0.35 µs hover step ([A/B runs](../archive/ab-runs.md#framework)).
  - *Writing a signal* in one is allowed, as in a binding, and takes effect once it returns. Styles that go on changing what they read throw, as effects that never settle do.

**Transitions.** `.Transition(props, duration, easing, delay)` makes the listed style properties move to a new value instead of jumping, whatever gives the value: a state style, a binding, a theme switch or a setter:

```csharp
Div().Bg(t => t.Surface).P(8)
    .Hover(s => s.Bg(t => t.SurfaceRaised).P(10))
    .Transition(StyleProps.Colors, 120)                                         // ms, on CSS's ease
    .Transition(StyleProps.Padding, TimeSpan.FromMilliseconds(200), Easing.EaseOut, delay: TimeSpan.FromMilliseconds(50))
```

- **Properties.** Colours (`Background`, `BorderColor`, `TextColor`; `Colors` for the three), `Opacity`, `Transform`, `CornerRadii`, `Shadow` and `BorderWidths` move without layout. `BorderColor` is every side's colour, each moving on its own, and `Shadow` every shadow, each to the one in its place: one with nothing in its place fades. A gradient changes at once. Colours, opacity and transforms move by the in-place paths (a quad restyled, a layer's opacity or matrix rewritten), corners by a restyle too unless the node clips or holds text, and shadows by a repaint. `Width`, `Height`, `Padding`, `Margin` and `Gap` lay out again each frame. Calls add up, and a property given two timings takes the last.
- **As in CSS.** A move starts from what shows, so a new value mid-way turns from where the property is. Going back to where it came from before it arrives takes as long as it has come (CSS's reversing shortening), so a pointer that only crosses a button gets a quick fade back. Nothing moves before the node is first drawn, and a value that goes back during the delay never starts moving.
- **How things move.** Colours move premultiplied, as animated values do. A transform moves taken apart into translation, scale, turn and skew, so a turning card keeps its size half way, where moving the matrix would shrink it, and a turn goes the short way round. A size moves between two lengths of one kind, pixels or percent; auto, or a change of kind, jumps, as do auto margins and a text colour inherited at either end.
- **What the app reads.** The style holds where a property is going, not where it is: `node.Style.Background` mid-way reads the target, and a write sets a new one.
- **Asked for again**, by a binding that takes a duration from the theme, say, a transition takes the place of the one before for the properties they share. Both used to be kept, so each switch of the look left a record behind.
- **The frame.** Setters mark a transitioned property as written before their own "unchanged" check, since a value equal to what a moving property shows is still a new target. After state styles are worked out and before layout, the window takes up new targets, then moves everything running, so a move never writes over a value just given. A value given on the frame a transition ends starts the next one (the test fails if the two steps swap).

> **Decision: one table per thread over a tween per property.** Each transitioned node has an entry in its store's table, from a pool: per property where it started, where it is going and where it is now (eight floats each), and its timing. One driver keeps frames coming while any run. The other candidate gave each property an `Animated` value bound to the style, as an app writes by hand today. Measured by `bench services` (Apple M5 Pro, .NET 10; JIT / Native AOT):
>
> | | transition table | a tween per button |
> |---|---:|---:|
> | frame: 40 hover colours moving together | 1.41–1.47 / 1.83 µs | 1.74 / 2.20–2.33 µs |
> | frame: the pointer on each button for 4 frames | 0.28 / 0.33 µs | 0.24 / 0.31 µs |
> | mount and close 40 buttons | 22.2–22.3 / 26.7–27.5 µs | 23.8–24.0 / 28.6–28.9 µs |
> | allocated by that mount (JIT) | 160,472 B | 164,632 B |
>
> The table takes about a fifth less time with every button moving, allocates nothing per frame either way, and its mount allocates what 40 buttons whose hover colour jumps do, for 1.8 µs more. The tween wins the dwell row, which mostly times a hover handler against a state style. Only the table follows state styles, themes and layout properties without the app's help, and only it can shorten a reversal, since it keeps where each move began.

**Focus rings.** Every focusable node draws a ring while focus on it is visible, that is, from the keyboard and not a click: as wide, and as far outside its box, as its theme says (`FocusRingWidth` and `FocusRingOffset`, 2 px and 2 px unless changed: `FocusRing.Width` and `FocusRing.Offset`), its corners following the box's, in the theme's `Focus` colour, the theme provided to its subtree or else the app's.

```csharp
Div().Rounded(6).Focusable()                                        // the default ring
Div().Rounded(6).Focusable().FocusRing(false)                       // none: it shows focus some other way
Div().Rounded(6).Focusable().FocusVisible(s => s.Outline(3, 1, t => t.Accent))   // its own
Div().Outline(1, 4, Rgba.Hex(0x3D8BFD))                             // an outline on any box
```

- **Outline** is a style of its own on any box, as in CSS: it takes no room in layout, draws over the node's children, and is clipped by the node's ancestors but not by its own clip. A colour change restyles it in place; a new width or offset repaints.
- **A node's own ring.** A node whose focus styles set an outline draws that instead of the default; this is found once, the first time its states are worked out. Text fields and areas draw none: their border shows focus.
- **Tab restyles.** While a ring shows in a window, each focusable node there keeps its ring's quad in the scene, clear until shown, so Tab rewrites two quads with no repaint: 0.48 µs (JIT) / 0.51 µs (AOT) among 40 buttons. A theme switch recolours the rings showing; one to a theme whose ring is another size repaints them.
- **No ring quads until one shows.** A window used with the pointer alone draws none, so clickable rows, buttons all, cost no more than plain boxes. The Tab that shows the first ring repaints to add them, and the click that hides the last one repaints to drop them.
- **A fix on the way.** Tab used to repaint the whole window, ring or not, because scrolling the focused node into view asked for a repaint even when it was in view: the same row read 9.3 / 11.7 µs before phase 5c. A scroll request now just asks for a frame.

**Actions and keymaps.** A shortcut names an action, and the nearest node on the path from the focused node to the root that handles that action carries it out:

```csharp
sealed record Save;
sealed record GoToLine(int Line);

window.Keymap = new Keymap()
    .Bind("secondary-s", new Save())                         // ⌘S on macOS and iOS, Ctrl+S elsewhere
    .Bind("ctrl-g", new GoToLine(1), context: "Editor")
    .Bind("secondary-k secondary-s", new ShowShortcuts());   // a sequence of two keystrokes

Div().KeyContext("Editor").OnAction<Save>(_ => document.Save())
```

- **Actions** are plain classes. A binding holds an instance, which can carry data, and handlers are found by its type.
- **Keystrokes.** Modifiers are `cmd`, `ctrl`, `alt`, `shift`, and `secondary` (or `mod`) for the platform's main modifier. Keys are letters, digits, punctuation, `f1`–`f12` and named keys; `ctrl--` is Ctrl and minus. A keystroke prints in the platform's own style (⇧⌘P, Ctrl+Shift+P), and `keymap.BindingsFor<Save>()` lists an action's shortcuts. `node.BindingFor(action)` is the one to show beside a command, as menus and tooltips do: the newest that applies everywhere, else the newest with a context. Read in a computation, it follows the keymap as bindings come and go, the window taking another keymap, and the node coming into a window: a part built while the window shows reads `Keymap.Default` as it is built, and its window's keymap in the frame that first shows it.
- **Contexts.** `.KeyContext("Editor")` gives a node a name; a node can have several, and values too: `.KeyContext("mode", "insert")`, or `.KeyContext("mode", () => mode.Value)` to follow a signal. A binding's context is an expression over the focus path, and the binding applies only while it holds:
  - `Editor` holds where a node on the path has that name, and `mode == insert` or `mode != insert` where one has that value;
  - `!`, `&&`, `||` and parentheses combine them on one node;
  - `Workspace > Editor` holds where an `Editor` is inside a `Workspace`. It binds looser than `&&`, so `Pane > Editor && mode == insert` is an editor in insert mode inside a pane.

  A binding whose context holds deeper on the path, nearer the focused node, beats one that holds further out or has none, and among equals the newest wins. If the winning binding's action has no handler on the path, the next binding for those keys is tried, so an Escape bound for a dialog falls through to the window's Escape when nothing in the dialog closes it. A malformed expression throws from `Bind`, saying where.
- **Speed.** Expressions are parsed once, when bound, into a flat list of terms over interned names. A key press checks only the bindings for that key against the path, with nothing allocated: 0.28 µs against 101 bindings with expressions, 0.23 µs with plain names. Matching the keys before the contexts also took the plain case under Native AOT from 0.38 to 0.28 µs.
- **Sequences.** A keystroke that begins a longer binding waits for the next (`PendingKeystrokes` shows what is waiting). After a second (`SequenceTimeout`) the sequence lapses, and a key that breaks one is tried on its own.
- **Order.** A focused text field or selectable text takes keys first, so typing never fires a one-letter binding. Then come bindings, then `OnKeyDown` handlers bubbling up, then the window's defaults: Enter and Space click a focused node with a click handler, and Tab moves focus.
- **From code.** `window.DispatchAction(new Save())` runs an action from a menu or a button by the same path, and `CanDispatch<Save>()` says whether anything would handle it now.
- **Handlers that are off.** `OnAction<Save>(_ => Save(), () => edited.Value)` handles the action only while the function says so. While it is off the action goes on outward, and `CanDispatch` answers without it, so a menu's item is off too.

**An app's own undo.** A text field undoes its typing. What a person does to the app's data goes in a `ChangeHistory`, each change with what makes it and what takes it back:

```csharp
var history = new ChangeHistory();
history.Do("Delete note", () => notes.RemoveAt(at), () => notes.Insert(at, note));   // makes it and keeps it

root.Undoes(history);                                                                // ⌘Z and ⇧⌘Z, Ctrl+Z and Ctrl+Y
Win.Button("Undo", disabled: () => !history.CanUndo).OnClick(_ => history.Undo());
Text(() => history.NextUndo is { } name ? "Undo: " + name : "Nothing to undo");

if (history.LastChange is { } made)                                                  // a message about one change
{
    toasts.Add(new ToastOptions { Title = made.Name, Action = new ToastAction("Undo", () => history.Undo(made)) });
}
```

- **Keeping changes.** `Do` makes a change and keeps it. `Add` keeps one that is already made, such as where a drag ended. `using (history.Group("Import")) { … }` makes one step of all those kept inside it. A change that another one makes is part of it, so undoing can call the same methods the app calls. So is a change that undoing sets off in the same batch, such as the draft a field commits as its row goes, so what was undone can still be made again. The newest 200 steps are kept (`Limit`), and `Clear` forgets them all.
- **What the app shows.** `CanUndo`, `CanRedo`, `NextUndo`, `NextRedo` and `LastChange` are read as signals. `OnUndo` and `OnRedo` hear the name of each change undone or made again, by a key, a menu or a button, to say so in a toast. A step is one batch, so bindings hear of it once.
- **A message's own change.** `LastChange` is the change `Undo()` would take back, and `Undo(change)` takes it back only while it is still the last. A message keeps the one it is about, so its button never takes back something newer. Pressing it while a field holds a draft commits the draft first, which is then the newer change, and it stays.
- **The keys and the menu.** `.Undoes(history)` on a node answers `Edit.Undo`, `Edit.Redo` and a text field's keys for them, with no keymap. With nothing to undo it takes no key and `NativeMenuBar.Edit()` shows Undo as off. An app may have several histories, one for each document: the nearest to the focus that has something to undo answers.
- **Beside a text field.** The field keeps the keys and the actions while it has steps of its own, undone ones included. One with none lets them go on to the app.
- **If a change throws** as it is made, it isn't kept. If it throws as it is undone or made again, it stays where it was in the history.

> **Decision: a change is two functions and a name.** The other shape was a type of the app's for its changes and one function that applies it either way. Then a group had no name of its own, and each app with changes of more than one kind needed a union for them. Functions let a change call what the app already has.
>
> **Decision: a field with steps keeps undo to itself, even at their end.** macOS goes on from a field's typing to what was done before it. A person who holds the key to clear a field would then undo work somewhere else, perhaps out of sight. Before, a field took the keys whether or not it had anything to undo, so Undo in an empty search field did nothing while the menu said it would.

**Keymap files.** Users can rebind keys in a JSON file, which layers over the bindings made in code:

```csharp
Keymap.Register("file::Save", () => new Save());                                   // names a file may use
Keymap.Register("editor::GoToLine", (double line) => new GoToLine((int)line));
using var watch = window.Keymap.Watch("keymap.json", errors => ShowProblems(errors));
```

```jsonc
[
  { "bindings": { "secondary-s": "file::Save" } },
  {
    "context": "Editor && mode == normal",
    "bindings": { "ctrl-g": ["editor::GoToLine", 1], "secondary-s": null },   // null: no binding here
  }
]
```

- **Actions** are named app-wide with `Keymap.Register`, taking nothing, a string, a number, or true or false; the file gives the argument as `["name", argument]`.
- **Layering.** A file's bindings count as newer than those made before it loads, so they win among equals. `null` takes the keys away where its section applies, so they go on to `OnKeyDown`. Loading again replaces what the last load bound and leaves the code's bindings alone.
- **Mistakes.** `Load(json)` returns each problem as a `KeymapError` with its line and column: an unknown action, a wrong argument, a bad keystroke or context. Only the binding or section at fault is left out. A file that is not JSON at all changes nothing, so a half-saved edit keeps the keys working.
- **Watching.** `Watch(path)` loads now and again when the file changes, on the UI thread, once the file has gone 100 ms without a change, so the burst of writes an editor makes when saving loads once. Trouble the system reports while watching, such as more changes than it could follow, loads the file again and is reported at line 0 with what that load found. On Linux, .NET 11 tells a `FileSystemWatcher` of a change from the thread pool (.NET 10 did it from the watcher's own thread), so a change is heard only once a pool thread is free.
- **No reflection.** The file is read with `Utf8JsonReader`, with comments and trailing commas allowed, so it works under Native AOT.

**Drag and drop.**

```csharp
CardView(card).Draggable(() => card, c => Div().W(220).Bg(t => t.Accent).Child(Text(c.Title)))

Column(n).OnDrop<Card>((card, at) => Move(card, n), accept: card => card.Column != n)
         .DragOver(s => s.BorderColor(t => t.Accent))

Div().OnDrop<DroppedFile>((file, at) => Import(file.Path))     // files dropped from the system
```

- **Starting.** A press on a draggable node that then moves 4 px picks up its payload. The press is then not a click, and not a drag-scroll of the list it began in. One thing is carried at a time: another finger can't pick up a second. A finger in a view that scrolls by dragging picks it up by a long press (500 ms) instead, since its drag scrolls. A mouse's press on a text field or selectable text inside the node selects; a finger's goes through to the node.
- **Targets.** While dragging, the drop target is the innermost node under the pointer that takes the payload's type and accepts it. It is in the `DragOver` state, and letting go drops there. Escape, or the window losing focus, cancels.
- **If making the payload or the preview throws,** there is no drag, and the error goes to the boundary around the source.
- **The preview** is a node built for the drag, laid out at its own size and drawn under the pointer where it was grabbed, above everything, at 85 % opacity (`SignalWindow.DragPreviewOpacity`). It is never hit, and it is freed when the drag ends.
- **Files** dropped from the system arrive as `DroppedFile`, through the same `OnDrop`.
- **On iOS** a node with a `DragOut` is dragged by the system from the start: a finger holds it to lift it, other nodes can be tapped into the drag, and it goes to other apps and windows ([how](ios.md#drags-between-apps)). Its targets are the same nodes, with the same `OnDrop` and `DragOver`.

**Themes.** A `Theme` is a record of tokens named for what they are for: `Background`, `Surface`, `SurfaceRaised`, `Overlay`, `Text`, `TextMuted`, `TextDisabled`, `TextOnAccent`, `Border`, `BorderStrong`, `Accent`, `AccentHover`, `AccentPressed`, `Focus`, `Selection`, `Danger`, `Warning`, `Success`, three radii, how [corners turn](drawing.md), and the focus ring's width and offset. `Theme.Light` and `Theme.Dark` are built in; derive others with `with`. Text on the accent is white in the light theme and near-black in the dark one, whose accent is lighter, so a theme given another `Accent` needs a `TextOnAccent` that reads on it. In both, text on each shade of the accent, and accent-coloured text on each surface, has a contrast of at least 4.5:1, as WCAG 2.2 asks. So have `Danger`, `Warning` and `Success` as text on each surface, and over a tint of themselves up to 15 %. On a fill of one, write in `Background`: it reads there wherever the colour reads as text.

```csharp
Div().Bg(t => t.Surface).TextColor(t => t.Text).BorderColor(t => t.Border)

Themes.Mode = ThemeMode.System;                              // follow the OS (the default), or Light or Dark
Themes.DarkTheme = Theme.Dark with { Accent = Rgba.Hex(0xA78BFA) };
UI.ProvideTheme(() => Theme.Dark, () => Sidebar())           // a dark sidebar in a light app
UI.OnAccent(() => row.IsSelected, () => Title())             // what lies on the accent while it is filled with it
```

- **Bindings.** `.Bg(t => …)`, `.TextColor(t => …)` and `.BorderColor(t => …)` are bindings, on any styled node: when the theme changes, they and the state styles that read it run again, and nothing else. `Themes.Current` reads the theme inside any other binding.
- **Provided themes.** Inside `ProvideTheme`, token bindings, state styles and text fields read the provided theme, and follow it when the function given returns another (`ProvideTheme(() => dark.Value ? Theme.Dark : Theme.Light, …)`). `Themes.App` is always the app's theme, wherever it is read.
- **Where nothing sets a colour.** Text takes its theme's `Text`, and an opaque window shows its theme's `Background`. So an app that sets no colours is readable in light and dark.
  - The root of a window, and the node `ProvideTheme` returns, are given the theme's text colour as if they had declared it first. One they declare themselves wins, whichever comes first. Paint looks nothing up.
  - They are given its `CornerCurve` the same way. A switch to a theme with the other one repaints. The app's theme is best given one before a window opens, which then gets ready to draw those corners ([Drawing](drawing.md)).
  - Crossing into a provided theme starts text afresh: a muted colour outside doesn't reach in. `ProvideTheme` paints nothing itself, so give the content a background.
  - A text field has its own surface, so it sets its own text colour from the theme. `TextFieldColors` given without `Text` take the colour around the field.
  - The window's background is the colour the renderer clears to. A theme change presents the same scene again over the new one. Transparent and material windows ignore it.
  - A token a theme leaves unset falls back to the built-in theme of the same kind, for these two only.
- **On the accent.** `OnAccent(filled, content)` gives content the theme for a fill of the accent (`Theme.OnAccent()`) while `filled` says it lies on one, and the theme around it otherwise. There muted text, a status colour and a link all take `TextOnAccent`, so what an app wrote for the usual background reads on a selected row too. The Windows skin gives it to what an app puts in a row, for contrast themes.
- **An app's own tokens.** `theme.With(new Brand(…))` adds a value of any class, one of each type, and `t.Get<Brand>()` reads it wherever a token can be read: `.Bg(t => t.Get<Brand>().Canvas)`, in state styles too. They go with the theme, so `ProvideTheme` scopes them and a switch follows them. Reading a type the theme doesn't have throws, and says how to add it; `TryGet` asks first. `with` keeps them.
- **Following the OS.** A window on the platform reads the OS's mode when it opens and listens for it to change. Headless hosts and tests set `Themes.System` themselves.
- **One dependency.** The app's theme is a single memo of the mode, the OS's mode and the two themes, so each token binding depends on that one value. A switch under 1,000 rows went from 1.58 to 1.24 ms when bindings stopped depending on all four.

**What the person asks for.** `Preferences` holds four settings people make for every app in the OS's accessibility settings, as signals: `ReduceMotion`, `IncreaseContrast`, `ReduceTransparency` and `TextScale` (1 for the usual size, and 1 on macOS and KDE, which have no such setting for every app). They follow the OS from when the first window opens ([where each is read](shell.md#what-the-person-asks-for)). A binding or a state style that reads one follows it.

```csharp
Div().MinH(32).Child(Text("Grows with the text size"))                // MinH, not H: the box grows with its text
Text(date).W(Length.Text(104))                                        // a width that grows as text does
Text("✓").FixedTextSize()                                             // a mark in a box that doesn't grow
Themes.MoreContrast = t => t.WithMoreContrast().With(Brand.Strong)    // the app's own tokens, with more contrast
Div().Bg(t => Preferences.ReduceTransparency ? t.Surface : t.Surface.WithAlpha(0.85f))
```

- **What the framework does with them.** Its own motion obeys `ReduceMotion` ([Less motion](animation.md)). All text follows `TextScale`, and every theme has more contrast while `IncreaseContrast` is on. `ReduceTransparency` makes [glass](glass.md) a plain surface, and changes nothing else by itself: which other surface is see-through is the app's to say.
- **Text size.** A size given in the style is the usual one, and text is drawn larger by the scale. The first 20 px of a size grow by all of it and the rest stays, so at 225 % text of 14 px is drawn at 31.5 and a title of 32 px at 57, not 72. Text fields grow too. `FixedTextSize()` keeps the size given, for that node and what is inside it: marks such as a ✓, and the Mac skin's controls, which are as large as AppKit's. The Windows and Linux skins' grow, as WinUI's and GNOME's do. Boxes grow only if they may, so give what holds text `MinH` rather than `H`, a width that fits some words as `Length.Text(104)` ([lengths](layout.md)), and let rows of controls wrap. `Preferences.TextSizeOf(px)` gives the size drawn, for what an app works out itself.
- **Text size on an iPhone** goes further than on a desktop, from 0.82 to 3.12. The scale is that of the system's body text, so 17 px is always the system's size. Other sizes come close to UIKit's own table, measured at all twelve steps: 15 to 17 px within 5 %, titles of 20 to 34 px within 4 % up to the largest ordinary step and up to 27 % larger at the largest accessibility step (76 px where UIKit has 60), and captions of 11 to 13 px up to 14 % smaller when enlarged. At 3.12 a line holds a third of the letters, so a screen has to scroll, its text has to wrap, and what sits beside text may have to go below it.
- **More contrast.** `Themes.MoreContrast` turns each theme the app shows, those of `ProvideTheme` too, into the one drawn. Where the person picked a contrast theme, on Windows, it takes their colours (`Theme.WithContrastColors`). Elsewhere it moves the theme's own (`Theme.WithMoreContrast`): text goes to black or white, muted text, the accent and the status colours move that way until each reads on every surface at 7:1, a field's border shows at 4.5:1 and the others at 3:1. Colours the app writes itself, and its own tokens, stay as they are, unless it sets `Themes.MoreContrast`.
- **A theme of the other kind.** Under a dark contrast theme a light theme given to part of the window takes the person's dark colours as well. One with tokens of its own (`With`) stays light, with more contrast, as those tokens were picked to go with it.
- **Following the OS.** As with the theme's mode, a window on the platform reads them when it opens and listens for changes; headless hosts and tests set them.
- **Power** is beside them: `Power.LowPower`, `Power.Heat` and `Power.IsScarce` are signals of the same kind, on [iOS and macOS](ios.md#heat-and-low-power-mode).
- **An app's own setting.** An app may set one, from a switch in its own settings say. A change in the OS writes only the setting that changed, so turning up contrast there doesn't undo a choice about motion made here.

> **Decision: text and themes follow by themselves.** Both were first left to the app, and then nothing in an app changed but the lines that read the setting. The person has asked every app at once, so an app that does nothing should do as they asked, and one that knows better can say so in one place (`FixedTextSize`, `Themes.MoreContrast`). Large text grows less because it is readable already and would push the rest out of the window. Windows does the same.

> **Decision: the framework's motion obeys, and colours still fade.** The other choices were to report the setting and leave every app to act on it, which no app could do for a wheel's glide or a skin's drawer, or to stop every transition. Less motion is asked for by people whom movement makes ill, and a fade moves nothing. So what jumps is what moves or resizes something, worked out in the one place each kind of motion starts (a transition taking up a target, and a glide), and a control or a skin has nothing to remember. A test opens, flips, pages and swipes each kind of moving thing both ways, and checks that each moves without the setting and is in its place two frames later with it.

**What it costs**, measured by `bench services` on one thread after warm-up (Apple M5 Pro, .NET 10). Frames run through a window with real text on a host with no GPU, except the last:

| operation | median µs | allocated | note |
|---|---:|---:|---|
| re-run a binding that reads a context ten owners up | 0.020 | 0 B | the same reading none |
| mount and close 100 error boundaries around a row each | 26–27 | 41 KB | 6 µs for the 100 rows alone |
| a binding throws: show the fallback, then retry | 3.5–3.6 | 392 B | two frames and an exception |
| mount and close 100 loading boundaries around a row each, its data loaded | 29–30 | 43 KB | 11 µs for the 100 rows alone |
| mount 100 loading boundaries waiting on one load, land it, draw, close | 101 | 163 KB | each boundary swaps its fallback for its row |
| frame: the pointer moves to the next of 40 buttons with a hover style | 0.31 | 0 B | two quads restyled, no repaint; 0.17 µs with `HoverBg` |
| frame: as above, the hover style padding the button | 10.0–10.3 | 0 B | layout and repaint |
| frame: 40 hover colours moving together (transitions) | 1.41–1.47 | 0 B | restyled in place |
| frame: Tab moves focus to the next of 40 buttons | 0.48 | 0 B | two focus rings restyled, no repaint |
| a key press matched against 101 bindings, handled 11 nodes up | 0.22–0.24 | 0 B | no frame |
| the same with context expressions, five contexts on the path | 0.28–0.29 | 0 B | no frame |
| frame: a card dragged with a preview over 30 drop targets | 2.3–2.5 | 0 B | a repaint: the preview moves |
| frame: light ↔ dark under 1,000 rows binding a background token | 40–41 | 0 B | backgrounds restyle in place |
| frame: as above, the rows also binding a text colour | 68–69 | 0 B | nothing under the rows draws text, so nothing repaints |
| frame: as above, each row also holding a label | 87–88 | 0 B | the labels on screen take the new colour in place |
| GPU frame: the services page, hovered, dragged and re-themed | 1,762–1,870 | 0 B | p95 1.9–4.7 ms; most of it the GPU's |

An error boundary costs about 0.2 µs and 0.3 KB to mount: an owner, a segment and its bookkeeping. A theme switch costs what its bindings do. A bound text colour is kept beside the style, as a bound background is, so it never copies a style: rows that draw no text under it don't repaint, and text under it takes the new colour where it lies in the scene. That puts text colours at about twice what backgrounds alone cost. Hover, actions, drags and theme switches are all in the zero-allocation gate, and so are transitions and Tab with focus rings.

The hover rows were wrong until now. They pointed at fixed spots, but the buttons' wrapped lines stretch to fill the window, so 32 of every 40 frames hovered nothing. They now point at each button where it lies, and read 0.31 and 10 µs where they read 0.15 and 2.4. Outlines made `Style` 24 bytes larger, and a hovered button's restyle, which compares up to three styles field by field to tell how much changed, went from 0.35–0.36 to 0.38–0.41 µs. It now compares their bytes, as the style table does, and reads 0.31 µs (AOT: 0.46 at the last commit, 0.38–0.40 now).
