# Architecture

## From a signal to a frame

A window builds its tree of nodes once. A binding reads one or more signals and subscribes to their changes. Changing a signal reruns the bindings that read it. A colour change can update part of the retained scene in place. A change to the size of a box can require layout and a repaint. Both paths draw through WebGPU using wgpu-native.

![table](../assets/table-signals.png)

## Shared foundation

**What is public.** An app sees geometry, styles, input events, windows, the dispatcher, images, SVG documents and fonts. The engine underneath is internal: the `Scene` and its primitives, the `LayoutTree`, the style table and arenas, the atlases and image pages, the shaper and its glyph runs, the renderer and the WebGPU bindings.
- Silk.NET's types appear in no public signature, so a Silk.NET release can't break an app.
- Silk.NET's own loader isn't used. It looks for wgpu through the location of assemblies and the app's dependencies, which Native AOT warns of (IL3000, IL3002) in every app that has the code, and an app that treats warnings as errors couldn't be published. `WgpuLibrary` asks .NET for the library, so no app has the loader in it: no warning and no setting, and Playground is 0.6 MB smaller. The analyzer bans the loader.
- The framework, the tests, the testing package, the samples and the benchmarks reach the engine through `InternalsVisibleTo`.
- A host is a `PlatformWindow`, a `HeadlessHost` or the testing package's `TestHost`. Presenting a frame is internal, so no other type can be one. An app that draws into an engine or a window of its own uses a `HeadlessHost`: it draws when `SignalWindow.IsDirty`, and the host says which pointer to show (`Cursor`, `CursorChanged`) and where the focused field's line and caret are, for an input method (`TextInput`, `TextInputChanged`; null when no field has focus).
- Policy tests hold these lines; the `PublicAPI.Shipped.txt` files are the baseline later changes are reviewed against.
- Cost: an app can't draw into the scene itself or wrap the renderer. An extension surface for that comes when an app needs one.

**Rendering**

- Painting produces a `Scene`: flat lists of primitives in device pixels. There are six kinds:
  - quads: rounded rectangles with a border of its own width and colour on each side, rendered as an SDF in the fragment shader, filled with a colour or a gradient
  - shadows: blurred rounded rectangles, outside a box or inside it, using Evan Wallace's closed-form Gaussian approximation
  - glyph sprites: coverage sampled from an R8 atlas and tinted with the text colour (rasterized paths draw this way too)
  - colour glyph sprites (emoji): premultiplied colour sampled from an RGBA atlas
  - images: premultiplied texels sampled, with mipmaps, from image pages
  - backdrops: what was drawn under a rounded rectangle, blurred and drawn back inside it (see [Drawing](drawing.md#drawing-layers-clips-images-paths-and-scrolling))
- Four small tables sit beside the primitives: layers (a transform and an opacity), clips (rounded rectangles), gradients, and the colours of borders whose sides differ. A primitive names its layer and, if a quad, its gradient and its sides. See [Drawing](drawing.md#drawing-layers-clips-images-paths-and-scrolling).
- Primitives of each kind are sorted by draw order. The sorted lists are cut into the longest runs that don't interleave with another kind.
- Each run is one instanced draw of a 4-vertex strip. The vertex shader reads its instance from a storage buffer.
- Each kind's buffer doubles to fit a frame, but never past the largest buffer the device binds; the device is asked for the adapter's own limits, not WebGPU's 128 MiB default. After 120 frames in a row that needed a quarter of it or less, it shrinks to twice what they need. A frame with more of one kind than the largest buffer holds is not drawn, and `GpuContext.Error` says so (see [Tools](tools.md)). Before this, one frame over 128 MiB doubled a buffer past what the device would bind, and since buffers never shrank the window stayed blank.
- A primitive's draw order is one above the highest order of the earlier primitives it overlaps, found through a grid of 128-pixel cells that each keep their highest order. The search in a cell stops once it reaches that order, so primitives stacked on one spot cost the same each, not more as the stack grows.
- The result: the 1,000-row table takes 2 draw calls, and the 10,000-cell grid takes 1.
- Most pixels of a box or a glyph lie well inside its edges, its mask and its clips, where nothing but its fill can show. The vertex shader works that part out once a primitive, and the fragment shader returns the fill there without reading the primitive, its layer or its clips. It is worked out for boxes and sprites that aren't turned, without a gradient for a box, and stays a pixel away from every antialiased edge, so no pixel changes. A box carries it to its pixels as one rectangle of whole pixels packed in two numbers, which leaves out its corners: carrying two rectangles of four numbers each, which left out less, cost a graphics card more on small boxes than it saved. `Shaders.For` can leave the shortcuts out, and a test draws random scenes both ways ([Tests](tests.md)). A software rasterizer gains most: the 1,000-row table's frames take 27 to 41% of the time under llvmpipe. A graphics card kept busy draws the same table in 71% of the time, which a frame waited for on its own hardly shows ([A/B runs](../archive/ab-runs.md)).
- A box of 128 × 128 device pixels or more is drawn in two parts: a frame with its edges and corners, by the shader every box has, and that rectangle of plain pixels, by one that only gives a colour, or works out a gradient of up to four stops. A phone's GPU pays in every pixel for how long a shader is, whatever branch the pixel takes, so the shortcut alone saves it little ([Glass](glass.md#on-a-phone)). It takes two draw calls a large box, in order. A page of 19 of them went from 2 draw calls to 39, and from 0.117 to 0.084 ms of an M5 Pro's GPU, with no more time on the CPU.
- The context keeps the shader modules, the layouts and the pipelines of each target format, in `RenderPipelines`, and every renderer on the device draws with them, so a second window compiles nothing. They go when the device's handles do.
  - **Which there are.** A pipeline is made for one format, for sRGB's colours or [any](colour.md), and with [continuous corners](drawing.md) or without, so that no app pays in every pixel for what it doesn't show. A window draws into 8 bits, into 8 bits with a wide range on a screen of sRGB's colours, or into 16-bit floats. That is six sets at the most, all of them only in an app that has shown both corners in all three. An app makes one.
  - **When.** The first scene drawn has its set made, and nothing is made before it, so a window that is wide and has continuous corners makes the set for both and no other. A window that changes its range, or moves to a screen that does, makes the set for the new range with the corners it shows, in the frame that changes. Going back costs nothing. Those for a blur, glass or a wide image are made when one first draws.
  - **What a set costs.** About 7 ms on an M5 Pro (13 for the first in a process) and 1.1 to 1.6 MB. The first time ever on a machine, before the system has cached the shaders, it takes 0.3 to 1.1 s. The two for large boxes are 1 ms of it, and 0.11 s the first time ever.
  - **On Linux and Android,** pool threads make the set while the app builds its first window, whose theme says which it is; the tree says it again once built, in case its root has other corners. A renderer that needs a pipeline sooner makes it itself, so it never waits for a pool with no thread to spare. Making them on other threads hasn't been tried on macOS and Windows.
- On Linux a wgpu instance is never released: its OpenGL backend would shut down the EGL display the whole process shares, and the next adapter asked for would end the process. An instance has one context at a time all the same, because wgpu matches a queue to its device by numbers that go out of step when two contexts are made at once, when one is made while something drawn on the last one's device is left, or after a device was lost with [writes it never got to submit](tools.md); the next submission then ends the process. A disposed context's instance goes to the next context if it never lost a device and nothing made on it is left, and is given up otherwise, which costs about 13 MB.
- A finished scene can be edited. `RestyleQuad` changes a quad's colours, borders and corners in place, both in the list and in the sorted copy the GPU reads, as long as its bounds and clip stay the same. The renderer then uploads only the edited range, if its buffers already hold that scene.

**Text.** Shaped by HarfBuzz, with system font fallback, colour emoji, bidi and wrapping; [Text](text.md#text-shaping-fonts-and-paragraphs) has the details. The framework keeps characters, glyphs and line breaks in arenas, with no object per line (see [Signals](#signals)).

**Layout.**
- Flexbox supports row/column, grow/shrink/basis, gap, padding, margin, border, align/justify, absolute positioning, and scrolling overflow.
- Layout nodes are 92-byte records in one array inside a `LayoutTree`, addressed by integer id, with children as linked lists. The records hold no references, so a tree of any size is a handful of objects for the GC to look at. The extent of a scroll container's content, which only scroll containers need, is kept in a side table.
- A window keeps one long-lived tree, frees subtrees as they leave, and reuses their slots, lowest first. That keeps live nodes packed at the front of the arrays and puts a new subtree in ascending order, so walks read memory mostly forwards.
- Each node keeps its latest size answer and its latest full layout, and a box holding others up to seven earlier size answers, taken from a pool as it is asked under more constraints. A box asked its size with both sizes given answers at once. Boxes sized by what they hold, nested to any depth, lay out in time that grows with their number ([Layout](layout.md#layout-wrapping-grids-aspect-ratios-and-virtual-lists)). Invalidation walks up to the root.
- A tree can also keep each node's *ink*: everywhere its subtree can draw, which can reach outside its box. The framework uses it to skip subtrees that cannot be seen.

**Input.** Events are values: `MouseMoveEvent`, `KeyDownEvent`, `TextInputEvent` and the rest are `readonly record struct`s, and `InputEvent` is a union of them (see [Input events](text-input.md#input-events-a-union-that-does-not-box)). A mouse move arrives every frame while the pointer moves, so delivering one must not allocate. Every event carries the modifier keys held; key repeat and double- and triple-click counts come from the OS, at the user's own settings ([Platform](shell.md#platform-windows-and-the-event-loop)).

**Styling.** The fluent API sets properties directly, as in `Div().Flex().ItemsCenter().H(28).Px(16).BorderB(1).HoverBg(c)`.
- A node's style lives in a shared `StyleTable` and the node holds its id.
- The framework deduplicates styles when a node is attached, so every row of a table points at the same few entries.
- A bound background (`.Bg(() => …)`) is per-node state, so it lives on the node and overrides the style's. Selecting a row or recolouring every cell of a grid therefore never touches the style table. A text colour set with `SetTextColor` or bound to a theme token lives on the node in the same way.
- Any other change to a shared style gives that node its own copy first (copy-on-write). A copy changed through a setter such as `SetTextColor` rejoins the shared entry when it becomes identical again.

## Signals

- **`Signal<T>`** is a value cell. Reading `.Value` inside a computation subscribes that computation to it.
- **`Memo<T>`** is a cached, lazily evaluated derived value.
- **`Effect`** runs a side effect.
- **Propagation** is push-pull with three colours.
  - A write marks direct observers *dirty* and everything further downstream *check*.
  - Effects then pull. A *check* node first brings its sources up to date and re-runs only if one of them actually changed.
  - This is glitch-free: nothing sees a half-updated graph. It also stops at memos that recompute to the same value.
- **Ownership.** Every computation belongs to whatever was running when it was created. Re-running or disposing an owner first disposes everything it created, newest first, and then runs its `OnCleanup`s, newest first.
  - What a `Show`, a `For`, a virtual list or a screen stack holds goes in its turn too, at the place where it was made. So a field in a branch that saves as its window closes can still read what was computed before the branch was. Their contents once went as a cleanup of the owner around them, after every memo beside them, and a table cell that was being edited threw and lost what was typed.
  - An owner's own cleanup can't read a memo made beside it, which has gone by then. One that must is registered in an effect made after the memo: `Effect(() => OnCleanup(Save))`.
  - Each part belongs to its owner until it has gone, so a memo that runs again because a cleanup reads it still sees its context. Where a cleanup disposes the owner around it, what is left still sees it too.
  - It is one batch. What a cleanup writes takes effect once everything is gone, so nothing on its way out runs again, and an effect that disposes something doesn't follow what the cleanups read. Disposing something twice, or from one of its own cleanups, does nothing. A computation disposed as it runs takes the rest of what it makes with it, the same way.
  - Every error is told, after the rest has gone. Whoever holds several rows, branches or screens collects what they throw (`Thrown`), finishes, and then throws, so a list or a branch still shows what comes next. What the cleanups of an error boundary's content throw goes to the next boundary out.
  - Where a run goes on after disposing the owner it ran as, as a timer that closes its window and opens the next, what it makes from there on belongs to nothing, as in an event's handler. `Graph.Enter` and `Leave` see to it. The slot was once given to the next owner made, which then named itself as its maker, and the app hung.
  - A part that makes some of itself at its first use keeps its place from the start (`Graph.Reserve`, which `LateStart` uses): a branch built after the part, and the first to use it, can still read it as it goes. It costs an owner's record for each part.
  - An app may close its window, or have it built again, from wherever its code runs. Whoever builds a part takes the owner of it only once it is built (`UiStore.Discard` lets go of it where the place went meanwhile), and looks whether it is still there after each call into the app: a builder, a cleanup, a handler told that focus goes, a row's `OnLeave`.
  - A build that fails frees the nodes it made and put nowhere. Those of another window aren't among them, nor those of an effect that a write in the build set off: a boundary whose content failed once freed the root of a window that the content had opened.
  - `TeardownTests`, `TreeTeardownTests` and `ClosedMidwayTests` hold these, with 4,000 random graphs whose cleanups read, write, throw and dispose one another, and 1,800 random trees and windows, a third of them closed from anywhere an app's code runs. `PartsShownAgainTests` shows each headless part again, and in two windows.
  - A list row's owner and a branch's are *detached*: the list or branch disposes them itself, as rows come and go. Each still names the computation that made it, so a write that removes a row and changes the data it shows runs the list first. The row is gone before its bindings would run on data that no longer fits.
  - `Graph.CreateBranch()` makes such an owner, and throws when nothing is running, since what it held would see no context and no error boundary. Code a frame or an event calls builds through `RunAs(owner, …)`, with the owner that asked for the part. `Graph.CreateRoot()` is for a window's tree and a tray icon's menu. The public `Reactive.CreateOwner()` is banned inside the framework: a virtual list's rows and a drag's preview used it, and lost the theme and the error boundary around them.
  - A computation made outside every owner lives until it is disposed. The framework's own parts don't make one then. `Presence`, `Composite`, the collections, `Selector` and every headless family can be made in an app's constructor, before any window exists, and each starts what it follows late, through `LateStart`, at its first read inside a window. One made inside an owner waits for its first use too, because a constructor runs before the object's `init` properties are set: a toast's presence had opened before it was told to animate. What that one makes belongs to the owner it was made under. One made outside runs under that window's outermost owner, so it goes when the window does. The window's root is chosen over the nearest row or branch because a part made once and read from a recycled row would otherwise start again each time the row went. An event's handler runs with no owner, so what it reads first joins the window that last took input. It used to live on, and kept the whole model of a closed window in memory. What only a cleanup reads, as a window closes, goes once the cleanups have run. A part read in two windows runs under the first. When that closes, what read a collection's index in the other runs again and makes the index anew; the part's own effects start again the next time a node of it is built.
  - Handlers that listen to the whole window (pointer, keys, focus, activation) are kept in lists the node store sweeps of freed nodes when they reach twice what was live at the last sweep, when a window is disposed, and on `UI.TrimExcess()`. A list was once pruned only while an event of its kind was dispatched, so a closed window's handlers, and everything they captured, stayed until the next such event.
- **Batching.** `Batch`/`BatchScope` group writes so that effects run once at the end.
  - A computation's run is a batch too: what it writes takes effect when the run ends. A computation that writes something it read runs again then, never inside its own run.
  - Effects that keep changing what they read stop after 100,000 rounds of one write, with an error that says so.
- **Exceptions.**
  - A memo that throws keeps the exception as its value. Every read throws it again, to whatever is reading, until one of its sources changes and it runs again. Its readers are marked dirty, so an effect reading a chain of memos gets the error, and runs again once the chain recovers.
  - A computation that throws depends on what it read before throwing, and nothing after.
  - An effect's exception goes to the nearest error boundary above it. With none, it comes out of the write or batch that ran the effect, but only after every other queued effect has run. Several come out as one `AggregateException`, so one failure never strands the rest of the queue.
  - A computation can dispose itself or its owner while it runs. It finishes its run, and its record is freed when that run returns. Disposing something already disposed, from its own cleanup or anywhere else, does nothing.
  - A cleanup that throws stops nothing. The rest of the teardown runs, and then the error comes out of the dispose, or an `AggregateException` if several threw. One that throws before a computation runs again counts as that run's error: it goes to the boundary, or out of the write, and the computation runs on the next change.
  - A builder that throws takes back what it made. A list's map, a branch, a boundary's content, a suspense's content, `Root` and a window's root function all build in one step (`UiStore.Build`): what they made is disposed and freed, and the error goes on. A list keeps the rows it had, and a branch shows nothing until its condition changes again.
- **Threads.** A signal belongs to the thread whose computations first read it. Writing it on another thread, or reading it in a computation there, throws: post the write with `Dispatcher.Post`. Reading it outside a computation works anywhere, and makes no graph on that thread. An owner, effect or memo used on a thread with no UI throws too. A pool thread an `await` resumed on is the usual way to get there.
- **From `UI`.** What a component uses is on `UI` as well as `Reactive` (`Signal`, `Memo`, `Effect`, `Batch`, `BatchScope`, `Untrack`, `OnCleanup`, `Root`), so a file with `using static Iodine.CSUI.UI` needs nothing else.
- **`Selector<TKey>`** is Solid's `createSelector`. `IsSelected(id)` subscribes to a single key, so changing the selection re-runs 2 row effects instead of 1,000. **`SetSelector<TKey>`** does the same for a set of keys (an `ImmutableArray<TKey>`): `Contains(id)` subscribes to one key, and a new set re-runs the effects of the keys that came or went.
- **`For(each, map)`** reconciles a keyed list:
  - It skips the common prefix and suffix and matches the middle by key.
  - It moves existing nodes instead of rebuilding them.
  - It disposes the owner of each removed row.
  - Its diff works in scratch buffers shared by every list of that item type on the thread, then copies the result into the list's own storage. A reorder or removal allocates nothing beyond the list the app hands it, even in a window that has never reordered before.
- **`Show(when, then)`** renders content conditionally. **`Show(value, then)`** builds it from a value: again for one that differs, by its type's own equality, and not for an equal one. An overload of its own unwraps a nullable struct, so the builder gets the `int` of an `int?`; it has the higher priority (`OverloadResolutionPriority`), as C# finds the two alike when the builder would compile with either. **`ShowFollowing(value, then)`** builds its child once while there is a value and gives it a memo to read: a pane that stays as its subject changes. The memo keeps the last value while the child leaves, since what it holds can be worked out once more before it is disposed.
- **Freed nodes are announced, not polled.**
  - What holds on to a node it doesn't own watches it (`UiStore.Watch`): a window's focus, each modal layer, and each popup's surface.
  - `FreeSubtree` frees the subtree, then drops the watches on nodes it freed and tells their watchers, so a watcher sees the whole subtree gone.
    - The focus manager lets go of the node at the next frame or input. What removes a part of a tree tells it before, so that [the node hears that it lost focus](text-input.md#keyboard-focus-text-fields-and-text-areas) while it is whole.
    - A modal layer is taken off.
    - A popup group whose open popup's surface went cools down, as if that popup had closed.
  - Checking is per freed subtree and costs the number of watches, a handful, not the number of nodes.
  - Before, focus checked at every frame that its node was alive and in the window, modal layers skipped dead entries as they read them, and a popup group stayed warm until its next popup opened.
- **A rebuilt child list leaves no stale links.**
  - `RemoveAllChildren` clears each child's parent link as it empties the list. A child linked again names its parent again; one kept aside names none, so walking up from it never takes it for being in the window.
    - Examples of children kept aside: a virtual list's spare row, or a loading boundary's content behind its fallback.
  - Whether a relinked child is new to its parent, which the accessibility tree needs to place it, is read from a stamp `RemoveAllChildren` leaves on each child it held. The stamp is left only while move marks are kept.
  - Before, the links were left. A virtual list cleared its spares' links by hand. A loading boundary whose content went back to its fallback left the content naming its parent:
    - the checker failed;
    - the content was not freed when the boundary closed;
    - focus inside it stayed on a node no one saw.

    That boundary now also tells focus its content is leaving.

**The graph is stored as data, not objects** (`Graph` in `Reactivity/Graph.cs`):
- `Memo<T>`, `Effect` and `Owner` are `readonly struct` handles (an index and a generation) into per-thread arrays. Disposing frees the slot and bumps its generation, so a stale handle is detected rather than silently pointing at whatever reused the slot.
- Each dependency edge is a record in a `Link[]` array, on two intrusive doubly-linked lists: the subscriber's dependencies and the source's subscribers. Subscribing and unsubscribing are O(1).
- While a computation runs, a cursor walks last run's dependency list (the scheme alien-signals uses). A read that matches the next link just advances the cursor, so a computation that reads the same things in the same order touches no allocator; links left after the cursor are dropped.
- Memo values live in typed arrays, one per value type, so a `Memo<float>` never boxes.
- `Graph.Validate()` checks the records against each other: every list is doubly linked both ways, no freed record is still linked, every dirty effect is queued, side-table marks match their tables, and the live counts add up. `UiStore.Validate()` does the same for the layout tree (every node's parent lists it), for parked virtual-list rows, and for watches: no node a watch or a modal layer names was freed without its watcher being told. `SignalWindow.CheckInvariants()` runs both and checks that focus is on a live node inside the window; it runs after every `Draw` in Debug builds, and `TestWindow` runs it after every step.
- Owner trees, cleanup lists and the effect queue are integer-linked too. Creating or disposing a computation allocates no object of its own, and the collector sees a few large arrays instead of thousands of small objects.
- A graph record is 72 bytes. What few nodes have lives in side tables: cleanups, which only the owners of a `For` or `Show` register, and the apply function of a binding to an object (a list, a branch, a selector). A binding to a UI node keeps its apply function in the record's target field, which it does not otherwise use.
- `Signal<T>` is the one exception: it stays a small GC object. Data-model signals, such as a row's label, outlive any UI scope, and a pure handle would leak unless something freed it. A signal joins the graph only while something observes it and leaves with its last observer.

The UI function runs once and builds retained nodes. **The nodes are stored as data too** (`UiStore` in `Nodes/UiStore.cs`):
- `Node` is a `readonly struct` handle into the thread's node store, like `Effect`, and it carries the store, so its methods reach it without a thread-static lookup. The framework's own lists of nodes (the restyle queue, list items, the window's pointer paths) keep only the index and generation. A node's links, style id and layout results are a record in the shared `LayoutTree`. What only signals needs sits in arrays indexed by the same id: a 16-byte record (flags, the repaint that last drew the node, and its quad in that repaint's scene), and click handlers in their own array. Data few nodes have lives in side tables: bound backgrounds, scroll offsets, mouse-down and hover handlers, and the child plans of nodes that host `For` or `Show`.
- No node keeps its bounds. A repaint leaves a hitbox, the node and its bounds clipped as drawn, for each interactive node it draws, and input is tested against those. Rows scrolled out of view leave none, so a hit test reads only what is on screen. A click needs its node under the pointer at both press and release.
- Creating a row allocates no node objects. The store fills 7 records, and the row's styles are the shared ones.
- `For` frees a removed item's subtree, `Show` frees the branch it replaces, and disposing the window frees the rest. A handle to a freed node reports `IsAlive` as false and throws if used. A binding whose node has been freed stops applying.
- A node made and put nowhere goes with what made it. An app can make a search box ahead of its page, for a shortcut to focus, and close the window before the page opens: the window, the branch or the row that made it frees it, unless it has a parent by then. Each build already lists the nodes it makes, in case it fails, and looks through that list as it ends. One made outside every build, such as in an event handler, stays until it is put somewhere.
- The arrays belong to the thread. They grow by half when full and keep their size when a window closes, so the next window on the thread reuses them. `UI.TrimExcess()` gives back what lies above the highest live slot in each, all of it once the thread's windows are closed, and `UI.ReservedBytes` reports what the thread holds. [Per-row memory](../archive/optimizations.md#per-row-memory-smaller-records-less-headroom-explicit-trim) explains why closing a window does not trim.

**Text is stored as data too** (`TextArena`, and the text part of `UiStore`):
- A text node's characters, its shaped glyphs and, once it wraps, its lines sit in three large arrays (`SlotArena<char>`, `SlotArena<ShapedGlyph>`, `SlotArena<TextLine>`). There is no string and no shaped-line object per node.
- Each node owns one run in each array it uses. Its capacity comes from size classes, two per power of two (4, 6, 8, 12, 16, 24 and so on), so no run is more than a third empty. Freed runs wait on a free list for their size. Text that changes length keeps its run, or trades it for a freed one of the new size; it moves only when it outgrows the run or shrinks to a quarter of it. The arrays grow by half, and once every run is freed the arena starts again from the front.
- A glyph is 16 bytes: pen position, the character it came from, offsets in 1/64 px, glyph id, font slot and bidi level. A text that fits on one line keeps no line records. A text node's layout payload indexes a record with the three runs, and once shaped its font size, line height, ascent, width, widest line and the width it was wrapped at.
- Setting text compares the new characters with the stored ones, and identical text changes nothing. Different text is copied in and marked unshaped. Layout shapes it once, straight into the arena, and paint reads the glyphs from there.
- `Text(t => t.Append($"Clicks: {count.Value}"))` writes through a C# interpolated-string handler into a buffer on the store. Values format through `ISpanFormattable`, so numbers never become strings, and a change of count allocates nothing. `Text(row.Id)` formats a value straight into its node.
- `node.Text` still reads and writes strings. Reading makes one, for tests and tools; `node.SetText(span)` writes from any span.

A binding such as `.Bg(() => …)` or `Text(() => …)` is an effect that calls a setter on its node.
- `Reactive.Bind(node, compute, static (node, value) => …)` keeps the node handle in the effect's own record, so a binding costs only the caller's `compute` lambda.
- `Reactive.Bind(node, state, static (node, state) => …)` hands its lambda an object the caller already has, such as the record of a list's row, so the bindings that share it need no closure at all.
- `Text(signal)`, `Bg(signal)` and `For(signal, map)` bind a signal directly, with no closure at all.
- **A value styles, a function binds.** A style method given a value sets the style once: `.Bg(red)`, `.Hidden(true)`. Its twin given a function or a signal binds it: `.Bg(() => …)`, `.Hidden(() => …)`, `.Bg(t => t.Surface)` for a theme token. The twins work on any styled node, a `VirtualList` included (`IStyledNode`).
- **A control's say stands beside the app's.** A control that takes the app's node as a part hides it with `PartHidden` and describes it with `PartDescription`. Neither replaces the app's `Hidden` or `Description`, nor is replaced by it, in either order: the node shows when neither hides it, and the app's description is read first, then the control's. A policy test keeps controls from calling `Hidden`, or `Description` with words of their own.
- **The last declaration of a property wins.** A property method declares what it sets. A later one on the same node replaces it, value or binding, and a replaced binding is disposed: a recipe's `.Bg(() => …)` followed by `.Bg(red)` is red and stays red. This holds for every property with a bound form.
  - *Overlap.* A declaration takes only what it sets. `.P(() => pad.Value).Px(4)` fixes the left and right, and the binding goes on with the top and bottom. A binding left with nothing to set is disposed.
  - *Layers.* A state style is a layer over the declaration, not a second one, so `.Hover(s => s.Bg(blue))` replaces nothing. [State styles](services.md) says which of several wins.
  - *What only writes.* `SetBackground`, `SetTextColor`, `StyleRef` and the function given to a general `Bind` can write anything, so they declare nothing. A property method called in that function declares when the binding is made, and only writes when it runs again: otherwise an earlier binding would take the property back from a later declaration.
  - *How it is kept.* A node has a list of the bindings it declared, each with a mask of the properties it still sets (`Declaration`, 20 B, in one array). A plain value needs no entry. The list starts in the field that holds the slot of the node's own background, or beside that slot, so a node without bindings is no larger.
  - *How a plain setter says so.* The setters are in `Iodine.CSUI.Core`, which knows nothing of bindings. They get the style to write through an internal member of `IStyled`, `Declare`, which says what they are about to set. On a node with no bindings that is one test.

A setter marks the window dirty in one of three ways:
- *Layout dirty*, for text, size or visibility changes. Layout caches are invalidated from the node up to the root.
- *Paint dirty*, for a text colour that an editor or content under the node draws with (an SVG can fill with it).
- *Restyle*, for a box's background or border colour, for hover, and for a text colour that only text under the node draws with. The node, or those text nodes, is queued for its window. A text colour nothing under the node draws with costs no frame at all.

Each frame re-runs layout only when it is dirty. If layout or paint is dirty, the frame repaints: it walks the retained tree, skips subtrees that cannot reach the visible area, and builds a new scene. Otherwise it applies the restyle queue to last frame's scene in place. No tree is allocated per frame, and a window where nothing changed skips the frame.

```csharp
Node RowNode(Row r) =>
    Div().Flex().ItemsCenter().H(28).Px(16).HoverBg(Theme.RowHover)
        .Bg(() => _isSelected.IsSelected(r.Id) ? Theme.Selected : Rgba.Transparent)
        .OnClick(_ => _selected.Value = r.Id)
        .Child(Div().W(72).Child(Text(r.Id)))                // an int, formatted into the node
        .Child(Div().Flex1().Child(Text(r.Label)));          // Signal<string>: bound directly

Div().Flex1().FlexCol().OverflowYScroll().For(_rows, RowNode)
```
