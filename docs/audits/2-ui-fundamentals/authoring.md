# The authoring test

[Audit 2](README.md) · **Authoring** · [Capabilities](capabilities.md) · [Measurements](measurements.md) · [Hosts](hosts.md) · [Visual suite](visual-suite.md)

Harbor is a small design system made for this audit. It sees the packages as any app does: no `InternalsVisibleTo`, no Mac skin. It has one set of recipes and three token sets: **Desk** (compact, 28 px rows), **Desk night**, and **Deck** (touch, 64 px rows). The library is [545 lines](../../../eng/audit-2/Harbor), and [91 probes](../../../eng/audit-2/Probes) drive it. Each probe states a claim and records whether it held at the audited revision: 46 hold, 45 fail, the same on .NET 10 and 11. A probe whose defect has been fixed since records that it holds.

| Desk | Deck |
|---|---|
| ![Harbor's controls in the compact treatment](../../assets/audit-2-controls-desk.png) | ![The same controls in the touch treatment](../../assets/audit-2-controls-deck.png) |

Both pictures come from the same calls. `fails` below means the claim failed, so the probe documents a defect or a gap. Run one with:

```bash
dotnet run --project eng/audit-2/Probes -c Release -f net10.0 -- check motion.reduced
```

## What the consumer writes

A token set is an ordinary record. A recipe is an extension method. A variant is an argument.

```csharp
public static Node PanelBox(this Node node) => node
    .Bg(static t => t.Surface).BorderColor(static t => t.Border).Border()
    .Set(static t => t.Radius, static (n, r) => n.Rounded(r))
    .Set(static t => t.Raised, static (n, s) => n.StyleRef.Shadow = s)
    .Set(static t => t.Unit, static (n, u) => n.P(u * 3).Gap(u * 2));
```

`Bg(t => …)` is the framework's. `Set` is Harbor's, and reads its own record from whichever theme is provided ([Tokens.cs](../../../eng/audit-2/Harbor/Tokens.cs)). At the audited revision `Theme` couldn't carry an app's tokens, so Harbor kept a `ConditionalWeakTable<Theme, Tokens>`, a bridge of about 30 lines. Since `theme.With(tokens)` was built, it doesn't. Either way it works for nested providers, state styles and a switch while hovered (`tokens.by-theme`). No parser, selector engine or DSL was needed at any point.

## The five situations

### 1. Resizable workspace

The inspector reads its own width and changes its columns. The window stays at 1,000 px.

```csharp
var wide = Memo(() => panel.BoundsIn(panel).Width >= Tokens.Current.SplitAt);
return panel.Child(Details(1).Bind(() => wide.Value ? 2 : 1, static (n, columns) => n.GridCols(columns)));
```

| Claim | Result |
|---|---|
| Restyling at the breakpoint keeps focus, edit selection (2, 9), text, scroll (120) and selection, both ways | holds, `workspace.adapt.style` |
| The new layout shows in the frame that crosses | holds, `workspace.adapt.same-frame` |
| A consumer-made splitter drags past its edge and stops on release | holds, `workspace.drag` |
| Swapping content with `Show` at the breakpoint keeps them | **fails**: focus, edit selection and scroll are lost; the selection model survives, `workspace.adapt.show` |
| Swapping content while focus is inside leaves the window consistent | holds since it was [fixed](#2-focus-can-rest-on-a-freed-node), `workspace.adapt.freed-focus` |
| A rule that undoes its own condition settles | it can't: it stops after 4 runs, laid out at 100 when the rule last saw 300. It said nothing at the audit; now the window reports it and a test fails, `workspace.adapt.oscillates` |
| Crossing allocates nothing | holds since it was [fixed](#8-every-distinct-track-list-is-kept-for-the-life-of-the-process), `workspace.adapt.allocates`. Before, `GridCols(int)` took 344 B |

Losing state in a `Show` swap is what replacing nodes means, in any framework. It is a documentation gap: the guide should say *restyle at a breakpoint; don't swap*.

### 2. Searchable collection with avatars

One `Selection` and one `ListCollection` back a virtual list and a card grid.

| Claim | Result |
|---|---|
| Selection is shared; arrows, typing and End reach unbuilt rows; reordering keeps focus and selection on their keys | holds, `people.selection.shared`, `people.keys.list`, `people.reorder` |
| A load landing after its row was recycled isn't shown on the new row | holds, `people.image.delayed` |
| A missing file shows the fallback | holds, `people.image.failed` |
| A virtual list's rows read the theme provided around the list | holds since it was [fixed](#1-nodes-built-during-a-frame-lose-their-place-in-the-tree), `context.virtual-rows` (pictured before) |
| A recycled row's picture is named for the person it shows | holds since it was [fixed](#7-a-recycled-avatar-keeps-the-last-persons-name), `people.alt.recycled`. Before, 25 of 29 rows named two people, such as "Keeper 24 Keeper 116 Dock 0" |
| Down in the grid moves to the card below | holds since item 11, `people.keys.grid`; it moved one card along |
| A grid of 5,000 cards builds only what shows | holds since item 11: 187 nodes as a list, 306 as a grid, `people.grid.virtual`; the grid had 35,009 |
| Avatar takes an image in memory or an app's loader | holds since it was built, `people.image.source`. At the audited revision, a path only |
| Loading never blocks the caller | holds since files are opened on the thread pool, `image.load.open`. Before, it blocked while the file opened, which a network or cloud folder can draw out |

![The touch treatment's list: the header is Deck's, but the rows use the framework's own blue, its small text and 28 px rows](../../assets/audit-2-people-list-deck.png)

The search field and button above follow Deck. The rows, inside the same provider, don't: they are Desk's 28 px high and the framework's blue.

### 3. Form with a composite field and popup

A draught field and a unit picker share one border. `FocusWithin` lights the border, and a signal lights the label beside it.

| Claim | Result |
|---|---|
| Border and label follow focus and invalidity; an invalid submit focuses the first bad field and names every error | holds, `booking.focus-within`, `booking.invalid` |
| The popup takes focus; Escape returns it; an outside press closes; a 380×230 window contains it | holds, `booking.popup.focus`, `.outside`, `booking.viewport` |
| Composed text stays out of the signal until it is committed | holds, `booking.ime.*` (five probes, through composition events, not a real input method) |
| Setting a composing field to the text being composed reaches accessibility | holds since it was [fixed](#6-accessibility-keeps-an-old-value-after-a-composing-field-is-set-issue-27), `booking.ime.signal.same`. This was [issue 27](https://github.com/JakeMurrayDev/Iodine.CSUI/issues/27) |
| Under a scaled ancestor the popup opens beside the trigger as drawn | holds since it was [fixed](#4-pointer-positions-ignore-transforms), `booking.popup.scaled`. It opened 9 px inside it, as in the picture |
| A form-wide error summary or group part exists | holds since it was built, `booking.field.error-summary`. The audit found neither |

![A booking form at 120%, with its unit popup overlapping the trigger it belongs to](../../assets/audit-2-booking-scaled-deck.png)

### 4. Themed, animated control

| Claim | Result |
|---|---|
| Tokens switched while hovered reach bindings and state styles | holds, `tokens.by-theme` |
| A token change mid-transition continues from the colour shown, without a jump | holds: (8, 104, 99) before and after, then on to the new target, `motion.token-change` |
| An interrupted transition turns back from where it was | holds, `motion.interrupt` |
| Disabled beats hover, press and component states, and hears no clicks | holds, `cascade.disabled` |
| A consumer can zero its own transitions through a token | holds, `motion.reduced.composed` |
| The framework reports reduced motion, contrast and transparency, and its own motion obeys the first | holds since it was built, `motion.reduced`, on macOS, Windows and Linux. Text size is read on Windows and GNOME, which have one |
| Text with no colour set is readable in light mode | holds since it was [fixed](#3-default-text-is-unreadable-in-a-light-window), `theme.default-text` |

Rendered at 1×, 1.25× and 2×, and the form also under a 120% transform. Nothing looked wrong at fractional scale; that was checked by eye, not by a reference image.

### 5. Invented control

[WindPad](../../../eng/audit-2/Harbor/TonePad.cs) picks a bearing and a force together, with preset chips. It took 88 lines.

| Where the consumer had to… | Result |
|---|---|
| …duplicate input handling | No, since events hold a [`LocalPosition`](#4-pointer-positions-ignore-transforms), `pad.scaled`. Before, once: turning a window position into its own, and the obvious way was wrong under a transform (158° instead of 90°) |
| …bypass accessibility | Partly: a range holds one number, so force is only in the value's text, `pad.keys` |
| …reach into internals | No |
| …draw ordinary controls by hand | No: chips reuse `Composite` for their one Tab stop and arrows, `pad.presets`. A canvas draws the dial, which is the custom part |
| …arbitrate gestures | `OnPan` since item 14: the pad moves and the view doesn't, `pad.touch-scroll`; both moved |

## One theme change, traced

Two panels sit under two providers. Each has a bound background and a held hover style. One provider's signal changes.

| Step | What happens | Evidence |
|---|---|---|
| API | `ProvideTheme(() => tokens().Theme, …)` reads a signal, so its memo is marked | `theme.trace` |
| Dependency tracking | Only bindings under that provider re-run: 1× there, 0× under the other | `theme.trace`, `tokens.by-theme` |
| Style resolution | Every node *holding a state* is queued again, under any provider on the thread: the other panel's state style runs once too | [`Theme.Changed`](../../../src/Iodine.CSUI/Styling/Theme.cs#L350), [`RequeueStates`](../../../src/Iodine.CSUI/Styling/StateStyles.cs#L603) |
| Invalidation | Colours write in place and repaint; spacing and type mark layout | [architecture](../../design/architecture.md#from-a-signal-to-a-frame) |
| Layout | Runs once, and again only if a layout watch changed (at most 3 times) | [`SignalWindow.Frame.cs`](../../../src/Iodine.CSUI/Windows/SignalWindow.Frame.cs#L139) |
| Drawing | The pixel under the hovered node goes from (11, 122, 117) to the new treatment's colour, through its transition | `motion.token-change` |
| Hit testing, semantics | The button grows from 52×26 to 90×48. A press outside its old box and inside its new one lands, and it is still the button named Dock | `theme.trace.input` |

The wider style queue costs 0.03 ms for 100 rows, 0.09 ms with 1,000 more selected rows elsewhere, and allocates nothing. It is worth knowing, not fixing.

## What wins: the precedence table

Derived from the `cascade.*`, `state.*` and `tokens.*` probes. Painted pixels were checked, not only the stored style.

| When these meet | The winner | Probe | As expected? |
|---|---|---|---|
| Two plain setters | The later call | `cascade.last-setter` | yes |
| Two recipes | The later one, where they clash; both still run | `cascade.recipe-twice` | yes |
| A plain setter and a binding, most properties | Was whichever wrote last, so the binding returned when its signal changed. Now the later declaration | `cascade.replaced` | fixed |
| A plain setter and a bound **background**, no state style on the node | Was the binding, always. Now the later declaration | `cascade.setter-over-binding` | fixed |
| The same, once the node has any state style | Was whichever wrote last, so adding `.Hover(…)` changed who won. Now the later declaration | `cascade.setter-later.hover` | fixed |
| Two bindings to one property | Was whichever ran last. Now the later declaration | `cascade.two-bindings`, `cascade.replaced` | fixed |
| A general `Bind` and a later setter | Whichever wrote last: what its function writes isn't known | `cascade.setter-over-binding.width` | documented in [limitations](../../limitations.md) |
| Base and an active state | The state. A base written meanwhile shows when the state ends | `cascade.base-under-state` | yes |
| Two active states | The higher bit in `NodeStates`, whatever order they were written in | `cascade.state-order` | yes, in the guide since |
| Two styles for one state | Merged, the later winning | `cascade.same-state` | yes |
| `When(A \| B, …)` | Needs both; ranks by its highest state | `cascade.combined` | yes |
| `When(NodeStates.None, …)` | Over every base and binding, under every state | `cascade.override-by-none` | yes: a usable override layer, in the guide since |
| Inherited text and a local value | Local; clearing it through `StyleRef` inherits again | `cascade.inherit-reset` | yes |
| A signal read inside a state style | Was stale until the state changed. Now followed while the state holds | `state.signal-read` | fixed |
| A context read inside a state style | Was the context's default. Now the value provided | `tokens.context-in-state` | fixed |

Resetting or removing a state style isn't possible; a later one merges over it. There is no "while not hovered" (`cascade.negated`); the off style goes in the base.

## Confirmed defects

Each had a failing probe at the audited revision, and a named permanent guard. The audit changed no product code; all but the carried one have been fixed since.

### 1. Nodes built during a frame lose their place in the tree

**Fixed after the audit.** How it works: [architecture](../../design/architecture.md).

- **Problem.** A virtual list's rows, and a drag's preview, don't see the context, theme, error boundary or loading boundary around them. A row that throws goes out of the window's frame, past the app's boundary.
- **Cause.** [`VirtualList.cs:831`](../../../src/Iodine.CSUI/Collections/VirtualList.cs#L831) and [`DragDrop.cs:377`](../../../src/Iodine.CSUI/Input/DragDrop.cs#L377) make an owner with no parent.
- **Probes.** `context.virtual-rows`, `context.virtual-rows.errors`, `context.drag-preview`.
- **Guard.** `VirtualListTests.A_row_reads_the_contexts_and_boundaries_around_its_list`, a row in the coverage list in [tests.md](../../design/tests.md), and a ban on the parentless `Reactive.CreateOwner()` in `src/BannedSymbols.Shared.txt`, with an internal, explicitly named way to make a root for windows and the tray. The ban is what would have caught both.

### 2. Focus can rest on a freed node

**Fixed after the audit.** The same work found that a virtual list whose view grew, or that a breakpoint swapped in, could stay short of rows until the next change; it is now filled in the same frame.

- **Problem.** If a container breakpoint removes the focused node, the window keeps focus on it. A Debug build throws out of `Draw`.
- **Cause.** Focus settles before layout ([`SignalWindow.Frame.cs:113`](../../../src/Iodine.CSUI/Windows/SignalWindow.Frame.cs#L113)); layout watches run after it (line 139) and can free nodes.
- **Probe.** `workspace.adapt.freed-focus`. **Guard.** `FocusRestoreTests.Focus_moves_on_when_a_layout_watch_removes_its_node`, and layout watches added to `SegmentFuzzTests`, whose `TestWindow` checks invariants on every draw.

### 3. Default text is unreadable in a light window

**Fixed after the audit.** The window's own background was fixed with it: it was dark in every theme, so dark default text alone would have been lost on it. How it works: [themes](../../design/services.md).

- **Problem.** A `TextField` with no colour set draws #E6E6E6 on white, 1.2:1. WCAG 2.2 asks for 4.5:1 ([1.4.3](https://www.w3.org/TR/WCAG22/#contrast-minimum)). The [guide](../../../site/content/services.html) says text fields use the provided theme.
- **Cause.** [`TextStyle.Default`](../../../src/Iodine.CSUI.Core/Style.cs#L577) is a constant, and `TextFieldColors.FromTheme` has no text colour.
- **Probe.** `theme.default-text`. **Guard.** `ThemeDefaultsTests`: over both built-in themes and every built-in field, contrast of default text on its own background is at least 4.5:1.

### 4. Pointer positions ignore transforms

**Fixed after the audit.** Every pointer event also holds its position in the node that hears it, and the framework's own controls use it. How it works: [positions go through transforms](../../design/drawing.md).

- **Problem.** Under a half-size parent, pressing three quarters along the headless `Slider` gives 0, not 75. Popups open in the wrong place. Any pad, colour picker or splitter an app writes has the same bug.
- **Cause.** Events carry a window position only, and the natural conversion (`WindowPosition`, `BoundsIn`) gives layout boxes. [Hit testing](../../../src/Iodine.CSUI/Windows/SignalWindow.Paint.cs#L686) already turns the point into the node's coordinates, then keeps only whether it was inside.
- **Probes.** `slider.scaled`, `pad.scaled`, `booking.popup.scaled`.
- **Compare.** Flutter's [`PointerEvent.localPosition`](https://api.flutter.dev/flutter/gestures/PointerEvent-class.html) is the position in the receiver's own coordinates.
- **Guard.** `TransformedInputTests` runs every pointer-driven part under nine transforms, and `Node.WindowPosition` is a banned symbol in every library.

### 5. Who wins depends on an unrelated hover style

**Fixed after the audit**, but for reading a bound background back through `node.Style`. How it works: [architecture](../../design/architecture.md).

- **Problem.** `node.Bg(red)` over a bound blue paints blue. Add any state style to the node and it paints red. `node.Style` reads back no background at all in the first case.
- **Cause.** A bound background is kept beside the style, unless the node has state styles ([`UiStore.Style.cs:87`](../../../src/Iodine.CSUI/Nodes/UiStore.Style.cs#L87)).
- **Probes.** `cascade.setter-over-binding`, `cascade.setter-later.hover`, `cascade.style-reads`, `cascade.replaced`.
- **Guard.** A theory: every property × {plain, bound} × {with, without a state style} gives one answer, before and after the binding's signal changes: [the later declaration](README.md#decided-the-last-declaration-wins).

### 6. Accessibility keeps an old value after a composing field is set (issue 27)

**Fixed after the audit.**

- **Cause.** The accessible value leaves out composed text ([`UiStore.Accessibility.cs:40`](../../../src/Iodine.CSUI/Accessibility/UiStore.Accessibility.cs#L40)). Setting the field to the same characters changes nothing visible, so nothing marks the value changed. Committing by typing is fine.
- **Probes.** `booking.ime.signal.same`; `booking.ime.password-manager` finds it in 60 of 4,000 random steps.
- **Guard.** It exists: the nightly `TextEditingFuzzTests` found this and stayed red until it was fixed. The two-step case is `TextInputTests.Setting_a_field_to_just_what_is_being_composed_tells_assistive_technology`.

### 7. A recycled avatar keeps the last person's name

**Fixed after the audit.** The alternative text is a function, like the path. A fixed string no longer compiles.

- **Cause.** [`Avatar.Image`](../../../src/Iodine.Headless.CSUI/Avatar.cs#L63) takes the path as a function and the alternative text as a fixed string.
- **Probe.** `people.alt.recycled`. **Workaround.** Pass `alt: null` and let the row's text name it. **Guard.** `An_avatar_loads_through_the_app_and_its_name_follows_the_person`, and the parameter's type.

### 8. Every distinct track list is kept for the life of the process

**Fixed after the audit.** A list is found by its tracks rather than by a string made from them, and one that only nodes use goes once none does. How it works: [grids](../../design/layout.md).

- **Problem.** A column dragged through `GridCols(Px(width), Fr(1))` allocates 37 KB a frame at first and 373 KB a frame after 20,000 widths, and keeps 8.5 MB. `GridCols(int)` allocates 344 B a call.
- **Cause.** [`GridTracks.Intern`](../../../src/Iodine.CSUI.Core/Grid.cs#L286) builds a string key each call and copies a table that never shrinks. CSUI [rejected the same design for gradients](../../archive/optimizations.md) for the same reason.
- **Probes.** `workspace.adapt.allocates`, `layout.tracks.animated`, `measure tracks`. **Workaround.** Bind `W` on the column: 0 B. **Guard.** `layout grid dragged` and `layout grid columns` in `AllocationTests`, and `GridTrackListTests`.

### Carried from Audit 1

The Mac skin's `NumberField` still leaves its inner field without an accessible name, as [PR 24](https://github.com/JakeMurrayDev/Iodine.CSUI/pull/24) recorded. [The method](../../../src/Iodine.CSUI.Skins.Mac/Mac.Fields.cs#L84) returns the root, takes no label and gives no way to reach the field. Read from source, not run. Fixing it changes the skin's public API.

## Working as an agent

I wrote Harbor from the public API with no prior example. What slowed that down:

- **Names that don't exist, guessed from neighbours:** `Col()` (it is `FlexCol`), `Radius` (`RadiusMd`), `Size(w, h)` (`W().H()`), `CursorStyle.ResizeHorizontal` (`ResizeEW`), `VectorPath.MoveTo` (a `PathBuilder`), `Form.Submit` (`SubmitAsync`), `FlexDirection.RowReverse` (nothing), `new Rgba(r, g, b)` (alpha is required). The compiler caught each at once. That is the strongest argument for typed C# over a class-string DSL.
- **Failures the compiler can't catch,** which cost far more: virtual rows with the wrong theme, invisible field text, the silent oscillation, and the setter that a binding overrides. Each *looked* like my mistake.
- **Two things I could only learn from source:** that any `StyleRef` access requeues a node's states (`state.signal-poked`), and that `When(NodeStates.None, …)` is an override layer.
- **Inspection works.** `TestWindow`, the access tree and `HeadlessHost.ReadPixels` were enough to check state, semantics and pixels without a screen. The gap is that `node.Style` can't report a bound background.
