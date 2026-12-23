# Skins: `Iodine.CSUI.Skins.Mac`

A skin draws the headless controls as one platform draws its own. Each platform's skin is a library of its own, with no skin API shared between them: a Mac push button and a Windows one differ in more than colour (sizes, which keys press them, where a dialog puts its default button), and a shared API would have to be the least they have in common. The Mac skin is the first.

```csharp
using Iodine.CSUI.Skins.Mac;

Mac.UseThemes();                                                   // the app's light and dark themes are AppKit's
SignalWindow.Mount(host, () => Mac.Root(Div().FlexCol().Gap(12).P(20).Children(
    Mac.TextField(name, "Name"),
    Mac.Checkbox("Remember me", remember),
    Mac.Segmented(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
    Div().FlexRow().Gap(8).Children(
        Mac.Button("Cancel", MacButtonRole.Cancel).OnClick(_ => Close()),
        Mac.Button("Save", MacButtonRole.Default).OnClick(_ => Save())))));
```

![The Mac skin's push buttons, check boxes, radio buttons and switches, in light and dark](../assets/mac-skin.png)

- **What it is made of.** Each method takes what the app holds (a signal, a title, a collection), makes the headless control, styles its parts, and returns the node, which the app styles further or chains handlers on as on any node. Behaviour, keys, roles and states are the headless family's; the skin adds only the look and what AppKit does differently.
- **The controls.** Push buttons (default, cancel, destructive, borderless, at AppKit's four sizes), check boxes, radio groups, switches, text fields and areas, search fields, number fields with a stepper, sliders with tick marks, progress bars and spinners, segmented controls, tab views, disclosures, lists and tables on the [building blocks](building-blocks.md#building-blocks-platform-conventions-collections-selection-and-forms), tooltips, popovers and alerts. Pop-up buttons, pull-down buttons, context menus and combo boxes, on the keyed `Select`, `Menu`, `ContextMenu` and `Autocomplete`, with menu items that show their shortcuts in AppKit's glyphs, check boxes and radio groups in a menu, separators, sections and submenus.
- **Measured from AppKit.** Sizes, corner radii, paddings and colours come from AppKit's own controls, drawn off screen at 2× on macOS 27 and read pixel by pixel: a regular push button is 24 points high with a radius of 6, a check box 16, a switch 54 × 24 with a 32 × 20 knob; fills are black (white in dark mode) at 10, 8, 5 and 3 per cent. `Mac.Light` and `Mac.Dark` are themes of AppKit's system colours, and `Mac.UseThemes()` makes them the app's, so they follow the OS's mode like any theme.
- **As AppKit behaves.** Space presses a focused button and Return never does, so Return always reaches the default button; Escape in an alert is its cancel button, and an alert without one stays open. A list's selected rows, every one of them, are in the accent colour while the list has focus in the active window, and grey otherwise. The focus ring is AppKit's, 3 points against the control's edge, through the theme's ring size, so every control and every headless part gets it without a style of its own. A pop-up button's menu opens over the button, the chosen item's title on the button's, and a press held and let go over an item chooses it, as in AppKit.
- **Lists and tables of any length.** `Mac.List` and `Mac.Table` make rows only for those in view, whatever they hold. The short forms, over a `SelectionModel` and titles, are for lists an app writes in a line; the ones that take a headless `ListBox` or `Table` give each row's content, a height of its own, sorting and actions. A `MacRowColumn` draws one column's cell from the row's item, and the one that `Fills` takes the room left over.
- **A window's parts.** `Mac.SplitView` puts two panes side by side or one over the other, with a one-point divider that a drag anywhere within 3 points of it moves; a signal holds the size, so the app can keep it. `Mac.Sidebar` draws a headless `Tree` as AppKit's source list: roots with children are headings with a chevron, and rows are made only for those in view, so 20,000 tags cost what 20 do. `Mac.Toolbar` is the 52-point bar that drags the window, and `Mac.ToolbarButton` an icon with its name in a tooltip.
- **What the person asks for.** Controls keep AppKit's sizes whatever the text size, as macOS has none for every app; text areas, and the app's own text, follow it. With more contrast, the faint shades (secondary and disabled labels, the borders of fields, the tracks of switches and sliders) give way to the theme's own, and under a Windows contrast theme so do the surfaces and the chosen segment.
- **Right to left.** Where the tree reads from right to left every control is the mirror image of itself, as AppKit's are: a switch's knob moves left, a menu's check marks are at the right and its submenus open to the left, and a slider fills from the right. A shortcut keeps its order, modifiers first.
- **Menus.** A menu is AppKit's: 13-point text, 24-point rows, 5 points above and below the items, a check mark 13 points in, titles at 30, shortcuts ending 18 points from the right with their modifiers before a column for the key (⌃⌥⇧⌘, then the key: `Mac.MenuItem(menu, "paste", "secondary-alt-shift-v")` shows ⌥⇧⌘V on a Mac), separators 11 points high, section headings in 11-point semibold, and a chevron for a submenu. The highlighted item is the accent colour with white text.
- **The accent.** `Mac.UseThemes()` follows the accent chosen in System Settings, read through `Platform.AccentColor` and followed through `Platform.AccentColorChanged`, and each accent brings AppKit's own shades of it: the focus ring, the selected row and the text selection, which AppKit doesn't derive by one rule. `Mac.UseThemes(MacAccent.Green)` fixes one, and `Mac.ThemeFor(accent, dark)` gives the theme for a part of the window, `ProvideTheme`'s way.

```csharp
var edit = new Menu<string>(new ListCollection<string, string>(() => ["Cut", "Copy", "Bold", "Share"], s => s, s => s));
var share = new Menu<string>(new ListCollection<string, string>(() => ["Mail", "Messages"], s => s, s => s)) { Parent = edit };
Div().FlexRow().Gap(8).Children(
    Mac.PullDownButton("Edit", edit, () => [
        Mac.MenuItem(edit, "Cut", "secondary-x"),                    // ⌘X
        Mac.MenuItem(edit, "Copy", "secondary-c"),
        Mac.MenuSeparator(edit),
        Mac.MenuCheckboxItem(edit, "Bold", bold, "secondary-b"),
        Mac.Submenu(edit, "Share", share, () => [Mac.MenuItem(share, "Mail"), Mac.MenuItem(share, "Messages")])]),
    Mac.PopUpButton(sizes, chosenSize),                              // a collection and a selection
    Mac.ComboBox(cities, city, "City"));                             // a collection and a Signal<string>
```

![A Mac pull-down menu with shortcuts, a check mark, a section and an open submenu, beside a pop-up button and a combo box, in light and dark](../assets/mac-menus.png)

> **Decisions for the Mac skin**
> - *Chosen: a library per platform, a static class of methods.* `Mac.Button(…)` returns the headless button's node, styled. A shared skin interface would make every control take the options of every platform; methods named for AppKit's controls take AppKit's options and no others.
> - *Chosen: AppKit's look measured, not remembered.* A small Swift program drew each control in light and dark off screen, and the skin was compared with it by eye at the same scale, light and dark, until they matched.
> - *Changed, in the framework: the focus ring's size is the theme's.* The skin first gave each control a focus-visible style with an outline of its own. A node with an outline of its own repaints when it gains it, where the default ring is restyled in place, so each arrow key in a segmented control repainted the window: 3.07 µs against 0.56 for the bare radio group. With the size in the theme the skin draws the default ring: 0.69 µs. A theme switch to a ring of another size repaints the rings showing.
> - *Changed, in the framework: a state style that changes the text colour as well as box colours restyles in place.* It repainted, so each arrow key in a Mac list of 1,000 rows, whose selected row turns blue with white text, repainted the list: 17.2 µs against 0.56 for the bare list box. The window now restyles the row's quad and recolours the text under it where it lies, as it does for a bound text colour: 0.72 µs. A test checks the scene against a repaint.
> - *Chosen: each accent's shades measured, not worked out.* The Swift program drew a selected row, a focus ring and selected text under each of AppKit's eight accents, in light and dark, each process given its accent with `-AppleAccentColor`, which changes only that process's. AppKit darkens each accent by its own amount for a selected row (purple's is 7D2A7E against 953D96, green's 4DA033 against 62BA46), and graphite's focus ring is opaque where the others' are at half, so the skin keeps a table. An accent the OS reports that isn't in it, a future one, is read as the nearest.
> - *Chosen: the accent read from AppKit, through Core.* `NSColor.controlAccentColor`, converted to sRGB, and `NSSystemColorsDidChangeNotification`, heard by an observer class of our own with an `[UnmanagedCallersOnly]` method, as the menus' target is. On Windows and Linux `AccentColor` is null for now, and the skin keeps AppKit's blue.
> - *Chosen, in the framework: `NodeStates.Emphasized` for every selected row while its list holds focus.* AppKit draws all of a list's selected rows in the accent while the list is the window's focus, which needs both the selection and where focus is. The skin first styled `Selected` and `Focused` together, and only the row with focus turned blue. Now the list sets `Emphasized` on its selected rows while focus is in it, or in the field it serves, and the window is active, in the binding that already sets `Selected`, so a row that isn't selected reads nothing more. Bits 26 to 30 of `NodeStates` were free.
> - *Chosen: menus drawn flat, in the colours AppKit uses where it draws no glass.* A menu on macOS 27 is glass over what is behind it, which the renderer doesn't draw. The menu takes the background AppKit falls back to (#FBFBFB light, #1C1C1C dark), a 13-point radius and a hairline border.
> - *Chosen: the highlight 8 points round, 5 points in.* AppKit's highlight couldn't be photographed: drawing a menu's window off screen draws only its glass, and highlighting an item through AppKit's private call or a posted event didn't. Inset 5 points in a menu 13 points round, the highlight is concentric at 8.
> - *Chosen: the skin writes shortcuts in Mac glyphs itself, once per shortcut.* `Keystroke.ToString` writes the running platform's style, so a Mac skin tested on Linux would print Ctrl+C. The glyphs for a shortcut's text are kept per thread: a menu is built on each open, and parsing every shortcut again cost 640 B an open of five items.
> - *Fixed, in the headless library: an autocomplete whose mode doesn't narrow, made with text in its field, hid every option.* Its constructor started an effect that read the query, and C# runs a constructor before the object initializer that sets `Mode`, so the query was worked out as the default mode's, the text itself, and nothing told it to change. The effect now waits for the popup to be mounted before it reads anything an initializer sets. A Mac combo box with text in it found it, and a headless test makes one in each mode that doesn't narrow.
> - *Measured: a Mac pull-down of five built on open allocates 7,944 B, a plainly styled headless menu 4,336.* Each row has state styles, for its highlight and for being disabled, and a node with state styles keeps a copy of its style to apply them over, about 500 B; a row's shortcut adds four nodes. Push buttons pay the same for their state styles.
> - *Deferred:* a menu item's shortcut told to assistive technology (AccessKit has a keyboard-shortcut property, which would grow every kept record); menus fading in and out; glass.

**What it costs**, measured by `bench skins` on one thread after warm-up (Apple M5 Pro, .NET 10; JIT / Native AOT), on the test host, which lays out and builds the scene but draws no pixels. Every row includes the frame it causes, and each Mac row follows the same interaction on the bare headless control. The latest run's own output is committed, [under JIT](../performance/skins.md) and [under Native AOT](../performance/skins-aot.md):

| operation | JIT µs | AOT µs | allocated per op (JIT / AOT) |
|---|---:|---:|---:|
| build and remove 20 headless buttons, plainly styled (two frames) | 5.17–5.27 | 6.42–7.42 | 1,114 B |
| build and remove 20 Mac push buttons (two frames) | 8.18–8.40 | 9.31–9.57 | 6,604 / 6,764 B |
| Space flips a headless check box | 0.13 | 0.16–0.17 | 0 B |
| Space flips a headless switch | 0.16–0.17 | 0.21 | 0 B |
| Space flips a Mac check box | 0.32–0.33 | 0.43 | 0 B |
| Space flips a Mac switch | 0.33–0.36 | 0.44–0.45 | 0 B |
| a Mac switch flipped and its knob moved (11 frames) | 2.66–2.71 | 3.29–3.33 | 0 B |
| arrow key through a headless radio group of 3 | 0.54–0.56 | 0.67–0.70 | 0 B |
| arrow key through a Mac segmented control of 3 | 0.68 | 0.87–0.88 | 0 B |
| arrow key steps a headless slider | 2.31–2.53 | 2.67–2.69 | 0 B |
| arrow key steps a Mac slider | 2.41–2.50 | 2.76–2.78 | 0 B |
| a frame of a sweeping Mac progress bar, with a spinner turning | 0.17 | 0.21 | 0 B |
| arrow key moves a headless list box of 1,000, plainly styled | 0.54–0.55 | 0.78 | 0 B |
| arrow key moves a Mac list of 1,000 | 0.70–0.71 | 0.94–0.95 | 0 B |
| a Mac popover built on open, closed with Escape and removed (four frames) | 9.23–9.25 | 10.8 | 4,016 / 3,616 B |
| a Mac alert built on show, answered with Return and removed (four frames) | 15.6–16.6 | 17.8 | 5,584 / 5,152 B |
| a headless select of 5 pressed open and closed with Escape (four frames) | 10.5–10.6 | 13.0–13.3 | 0 B |
| a Mac pop-up button of 5 pressed open and closed with Escape (four frames) | 11.6–12.1 | 14.0–14.1 | 0 B |
| a headless menu of 5 built on open, closed with Escape and removed (four frames) | 13.0 | 16.0–16.4 | 4,320 / 3,968 B |
| a Mac pull-down of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 21.4–21.6 | 26.1–26.9 | 8,408 / 7,832 B |
| arrow key moves a headless menu's highlight | 0.63–0.65 | 0.83–0.89 | 0 B |
| arrow key moves a Mac menu's highlight | 0.95 | 1.18–1.20 | 0 B |
| a Mac context menu of 4 built on a right press, closed with Escape and removed (four frames) | 17.2–17.8 | 20.6–21.1 | 7,544 / 7,000 B |
| a letter typed into a headless autocomplete of 8, or erased | 4.63–4.64 | 5.63–5.68 | 12 B |
| a letter typed into a Mac combo box of 8, or erased | 7.08–7.13 | 8.70–9.24 | 12 B |

- **The look costs little per interaction.** A Mac control's key press costs 0.1–0.2 µs more than the bare control's under JIT, and 0.15–0.35 under AOT: its state styles worked out, its quads restyled in place, and for a check box its mark's layer faded in or out. A slider steps within 0.2 µs of the bare one, as its indicator lays out either way.
- **Building costs what styling costs.** A Mac push button allocates about 270 B more than a plainly styled headless one: three theme bindings and its state styles. A popover and an alert, built on each open, allocate what their headless parts do and the Mac buttons in them.
- **Animation stays off the main path.** The switch's knob and the progress bar's sweep (a fade, where the person asks for less motion) move their layers in place, and the spinner turns on a timer every 125 ms rather than every frame.
- **Menus cost their rows' state styles.** A Mac pull-down of five built on open allocates 8.4 KB against 4.3 KB for a plainly styled headless menu, and takes 8.5 µs longer under JIT: each row has state styles, and a node with state styles keeps a copy of its style (see the decisions), and each shortcut is four nodes, under a reading direction provided left to right (128 B with its function) so that its glyphs keep their order in a mirrored menu. Moving the highlight costs 0.3 µs more: two rows restyled to and from the accent, their text recoloured in place. A pop-up button opens over its trigger in 1.1–1.5 µs more than a plainly styled select, and a combo box takes 2.5 µs more a keystroke than a plain autocomplete, as its list opens and its rows are drawn.

A/B runs against earlier commits are in [docs/archive/ab-runs.md](../archive/ab-runs.md).
