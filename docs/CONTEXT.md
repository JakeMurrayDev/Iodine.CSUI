# Iodine.CSUI — Context

The terms this repository uses, each with what it means here. Family-wide terms (product, adapter, headless) are in FAMILY.md §7.

## Reactive core

**Signal:** a value cell (`Signal<T>`). Reading `.Value` inside a computation subscribes the computation to it. The one part of the graph that is a GC object, so data-model signals can outlive any UI scope.
**Memo:** a cached, lazily evaluated derived value.
**Effect:** a computation run for what it does, not for a value.
**Binding:** an effect that writes one property of one node (`.Bg(() => …)`, `Text(() => …)`).
**Owner:** what a computation belongs to: whatever was running when it was made. Disposing an owner disposes what it made and runs its cleanups.
**Graph:** the thread's computations, links and owners, held as records in arrays and addressed by handles (an index and a generation).
**Selector:** a value whose readers subscribe to one key each (`Selector<T>`, `SetSelector<T>`), so a change re-runs only the readers of the keys that changed.

## Nodes and frames

**Node:** a handle to a record in the thread's node store (`UiStore`): a box, a text, an image, a field. Built once, then patched in place.
**Store:** the thread's arrays of node records, text runs and side tables. Its windows share it; `UI.TrimExcess` gives back what lies above the highest live slot.
**Text part:** a text node, or a drawing (an image, an SVG drawing or a canvas), inside a text node: it wraps and is selected with the text around it, and is otherwise a node.
**Restyle:** a frame that only changes colours, rewriting quads or glyphs in the kept scene.
**Repaint:** a frame that walks the tree again and builds a new scene, skipping subtrees whose ink can't reach the visible area.
**Ink:** everywhere a node's subtree can draw, which can reach outside its box.
**Hitbox:** a node and its clipped bounds as last drawn; input is tested against these, not against layout.
**Live layer:** a node whose transform changed after it was drawn, moved since in place in the GPU's tables.
**Overlay:** a node drawn after everything else in its window, outside its ancestors' clips.
**Glass:** a node drawn as a lens over what is under it, by the framework (rendered) or by the system (native).
**Continuous corner:** a rounded corner whose curve grows into it, as Apple draws them; a circular one is part of a circle.
**Hosted view:** a view of the system's own, a `UIView` or an `NSView`, that a node shows.
**Level:** how many hosted views lie under a primitive, one over the other. Level 0 is the window's own surface; the drawing of each other level has a see-through layer above its views.
**Range:** which colours a window shows: sRGB's (standard), Display P3's too (wide), or light above white as well (high).
**Headroom:** how many times as bright as the interface's white the screen can go now.
**Fixed box:** a node placed and laid out against the window whatever holds or scrolls it.
**Insets:** how far what the system draws over a window reaches in from its edges: a phone's bars and corners (the safe area) and its on-screen keyboard.

## Styling and behaviour

**State style:** a style applied while the node is in a state (`Hover`, `FocusVisible`, `Disabled`…).
**Component state:** a state a control sets on its node for styles to read (`Checked`, `Open`, `Selected`, `Invalid`…).
**Standing for a control:** a box an app is given in place of the control inside it, such as a field under its header; what the app does with the box reaches the control (`StandsFor`).
**Transition:** a style property that moves to a new value instead of jumping.
**Presence:** keeping a part in the tree while it animates in and out, with `Starting` and `Ending`.
**Popup:** the behaviour of something opened beside a trigger or over the window: open state with a veto, hover rest, dismissal, focus in and back, placing, holding the window.
**Path:** the screens the person went through, the root first, as values of the app's (`ScreenPath`).
**Stack of screens:** what shows a path's last screen, keeps those under it, and moves between them (`ScreenStack`).
**Cover:** how far the screen in front covers the one behind while a stack moves, from 0 to 1.
**Change history:** the changes a person made to an app's data, each with what makes it and what takes it back (`ChangeHistory`). A text field's undo is its own.
**Composite:** a group the arrow keys move through, one Tab stop.
**Virtual focus:** a highlight moved through a list while real focus stays elsewhere, named as the focused node's active descendant.

## Building blocks

**Platform conventions:** one immutable record per platform (macOS, Windows, Linux, iOS, Android) saying how controls behave there: which controls Tab reaches, dialog button order, when a context menu opens, access keys, the modifier that adds to a selection, delays.
**Keyboard reach:** whether Tab reaches every control, or only text fields and lists (macOS without Full Keyboard Access).
**Collection:** keyed items over the app's data (`ListCollection`, `TreeCollection`), with each item's text and whether it is disabled.
**Key set:** a set of keys whose readers subscribe to one key each.
**Selection model:** the selected keys of a collection: none, one or several; replacing or toggling; an anchor to extend from; a veto.
**Selectable list:** the behaviour that wires a collection and a selection to a container and its rows: keys, pointer with each platform's modifiers, typeahead, paging by layout, real or virtual focus.
**Form, field:** the host side of validation: what each field holds (dirty, touched, filled), messages from validators, when they show, submit and reset.
**Draft:** what a field holds that isn't the app's yet: typed, and not committed (`Commits`).
**Validator:** anything that answers a form's request with messages (`IFormValidator`); `Iodine.Validation.CSUI` adapts a model's validator to it.

## Headless

**Family:** one headless control (`Tabs`, `Menu`, `ListBox`…): a class made where it is built, whose methods take the app's nodes.
**Part:** one of a family's nodes (`Root`, `Trigger`, `Item`…). The node stays the app's to style.
**Splitter:** two panes with a divider between them that sizes one, while the other takes the room left.
**Wheel:** a column of rows that turns and stops with the chosen one in the middle.
**Skin:** a look for the headless families, one library for each platform: `Iodine.CSUI.Skins.Mac`, `Iodine.CSUI.Skins.Windows`, `Iodine.CSUI.Skins.Linux`, whose look is GNOME's, and `Iodine.CSUI.Skins.iOS`.

## Working

**Gate:** a check every commit passes: the tests on .NET 10 and 11, the zero-allocation gate, the boxing watchlist, Native AOT without warnings, pixel `verify`, the smoke and access checks, the playground check, the policy tests.
**Zero-allocation gate:** tests that drive interactions for hundreds of frames and fail on a single allocated byte.
**Boxing watchlist:** a test that lists every `box` instruction in the framework's IL against an allow-list.
**A/B:** the benchmarks run on a commit and on the commit before it, under the JIT and Native AOT, to show what changed.
