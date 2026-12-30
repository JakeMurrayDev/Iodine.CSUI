# Skins

A skin draws the headless controls as one platform draws its own. Each platform's skin is a library of its own, with no skin API shared between them: a Mac push button and a Windows one differ in more than colour (sizes, which keys press them, where a dialog puts its default button), and a shared API would have to be the least they have in common. There are three so far, for the Mac, for Windows and for Linux. Each runs on every platform, so either can be tried and tested on any machine.

## The Mac skin: `Iodine.CSUI.Skins.Mac`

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

![A Mac popover above, below, left and right of its button, its arrow pointing at it, in light and dark](../assets/mac-popover.png)

> **Decisions for the Mac skin**
> - *Chosen: a library per platform, a static class of methods.* `Mac.Button(…)` returns the headless button's node, styled. A shared skin interface would make every control take the options of every platform; methods named for AppKit's controls take AppKit's options and no others.
> - *Chosen: AppKit's look measured, not remembered.* A small Swift program drew each control in light and dark off screen, and the skin was compared with it by eye at the same scale, light and dark, until they matched.
> - *Changed, in the framework: the focus ring's size is the theme's.* The skin first gave each control a focus-visible style with an outline of its own. A node with an outline of its own repaints when it gains it, where the default ring is restyled in place, so each arrow key in a segmented control repainted the window: 3.07 µs against 0.56 for the bare radio group. With the size in the theme the skin draws the default ring: 0.69 µs. A theme switch to a ring of another size repaints the rings showing.
> - *Changed, in the framework: a state style that changes the text colour as well as box colours restyles in place.* It repainted, so each arrow key in a Mac list of 1,000 rows, whose selected row turns blue with white text, repainted the list: 17.2 µs against 0.56 for the bare list box. The window now restyles the row's quad and recolours the text under it where it lies, as it does for a bound text colour: 0.72 µs. A test checks the scene against a repaint.
> - *Chosen: each accent's shades measured, not worked out.* The Swift program drew a selected row, a focus ring and selected text under each of AppKit's eight accents, in light and dark, each process given its accent with `-AppleAccentColor`, which changes only that process's. AppKit darkens each accent by its own amount for a selected row (purple's is 7D2A7E against 953D96, green's 4DA033 against 62BA46), and graphite's focus ring is opaque where the others' are at half, so the skin keeps a table. An accent the OS reports that isn't in it, a future one, is read as the nearest.
> - *Chosen: the accent read from AppKit, through Core.* `NSColor.controlAccentColor`, converted to sRGB, and `NSSystemColorsDidChangeNotification`, heard by an observer class of our own with an `[UnmanagedCallersOnly]` method, as the menus' target is. On Windows `AccentColor` is the accent picked in Settings, and on Linux the one the desktop portal gives; this skin reads either as the nearest of AppKit's. Where the portal gives none it is null, and the skin keeps AppKit's blue.
> - *Chosen, in the framework: `NodeStates.Emphasized` for every selected row while its list holds focus.* AppKit draws all of a list's selected rows in the accent while the list is the window's focus, which needs both the selection and where focus is. The skin first styled `Selected` and `Focused` together, and only the row with focus turned blue. Now the list sets `Emphasized` on its selected rows while focus is in it, or in the field it serves, and the window is active, in the binding that already sets `Selected`, so a row that isn't selected reads nothing more. Bits 26 to 30 of `NodeStates` were free.
> - *Chosen: menus drawn flat, in the colours AppKit uses where it draws no glass.* A menu on macOS 27 is glass over what is behind it, which the renderer doesn't draw. The menu takes the background AppKit falls back to (#FBFBFB light, #1C1C1C dark), a 13-point radius and a hairline border.
> - *Chosen: the highlight 8 points round, 5 points in.* AppKit's highlight couldn't be photographed: drawing a menu's window off screen draws only its glass, and highlighting an item through AppKit's private call or a posted event didn't. Inset 5 points in a menu 13 points round, the highlight is concentric at 8.
> - *Fixed: a popover's arrow didn't show.* `Popup.Arrow` places an arrow along the popup's edge and leaves where it goes across it to the skin, which never said, so the arrow lay inside the panel in the panel's own colour. It is a 12-point square turned by 45°, now half out of the edge facing the trigger, 8.5 of the 10 points between them. Its two outer sides have the panel's border, and its fill covers the border under it, so the edge runs around the arrow without a line across. It follows `Placement.PhysicalSide`, so it changes edges with a popover that flips, and beside a small trigger at the window's edge it stops short of the panel's rounded corner.
> - *Chosen: the skin writes shortcuts in Mac glyphs itself, once per shortcut.* `Keystroke.ToString` writes the running platform's style, so a Mac skin tested on Linux would print Ctrl+C. The glyphs for a shortcut's text are kept per thread: a menu is built on each open, and parsing every shortcut again cost 640 B an open of five items.
> - *Fixed, in the headless library: an autocomplete whose mode doesn't narrow, made with text in its field, hid every option.* Its constructor started an effect that read the query, and C# runs a constructor before the object initializer that sets `Mode`, so the query was worked out as the default mode's, the text itself, and nothing told it to change. The effect now waits for the popup to be mounted before it reads anything an initializer sets. A Mac combo box with text in it found it, and a headless test makes one in each mode that doesn't narrow.
> - *Measured: a Mac pull-down of five built on open allocates 7,944 B, a plainly styled headless menu 4,336.* Each row has state styles, for its highlight and for being disabled, and a node with state styles keeps a copy of its style to apply them over, about 500 B; a row's shortcut adds four nodes. Push buttons pay the same for their state styles.
> - *Deferred:* a menu item's shortcut told to assistive technology (AccessKit has a keyboard-shortcut property, which would grow every kept record); menus fading in and out; glass.

## The Windows skin: `Iodine.CSUI.Skins.Windows`

```csharp
using Iodine.CSUI.Skins.Windows;

Win.UseThemes();                                                   // Windows 11's light and dark, and the person's accent
SignalWindow.Mount(host, () => Win.Root(Div().FlexCol().Gap(12).P(24).Children(
    Win.TextBox(name, header: "Name"),
    Win.CheckBox("Remember me", remember),
    Win.SelectorBar(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
    Div().FlexRow().Gap(8).Children(
        Win.Button("Save", WinButtonStyle.Accent).OnClick(_ => Save()),
        Win.Button("Cancel").OnClick(_ => Close())))));
```

![The Windows skin's buttons, check boxes, radio buttons, toggle switches, slider, text box and number box, in light and dark](../assets/win-skin.png)

- **What it is made of.** The same as the Mac skin: each method takes what the app holds, makes the headless control, styles its parts and returns the node. The methods are named for WinUI's controls and take their options.
- **The controls.** `Button` (standard, accent, subtle), `ToggleButton`, `HyperlinkButton`, `CheckBox`, `RadioButtons`, `ToggleSwitch`, `TextBox`, `SearchBox`, `NumberBox`, `Slider`, `ProgressBar` and `ProgressRing`; `ComboBox`, `EditableComboBox` and `AutoSuggestBox`; `DropDownButton`, `ContextMenu` and `MenuBar` with their items; `SelectorBar`, `Expander`, `ListView` and `Table`; `ToolTip`, `Flyout`, `ContentDialog` and `InfoBar`; `TextBlock` in the type ramp's sizes. A window's parts are `TitleBar`, `NavigationView` with its `NavigationPane`, and `CommandBar`.
- **Sizes and colours from WinUI's source.** WinUI 3 is open source (MIT; its notice is in `THIRD-PARTY-NOTICES.md`), so colours, sizes, spacings and durations are those of its theme resources: a button is 32 pixels high with corners of 4, a check box 20, a toggle switch 40 × 20 with a 12-pixel knob, a menu's corners 8. Most of its colours are black or white at a few per cent, so controls take on what is behind them.
- **As WinUI behaves.** Space and Enter both press the focused button. A content dialog's default button has focus as it opens, so Enter presses it, and Escape does what the last button does. A text box's bottom line is the accent colour while it has focus, from a click too, and it draws no ring. A combo box's list opens over the box, the chosen item on the box's own text. A selected row has a short line in the accent colour at its start, whether or not the list has focus. Expanders, dialogs and flyouts open with WinUI's durations and curve, and only fade where the person asks for less motion.
- **The gap between rows takes the pointer.** Rows are drawn 4 pixels apart, and a click between two chooses one, through [`HitOutset`](drawing.md). Menu items do the same, so the highlight doesn't go out on the way from one to the next.
- **Text size.** Controls grow with the text size the person asks for, as WinUI's do: their heights are least heights, and a table's columns widen with the text.
- **More contrast.** The faint shades give way to the theme's own, disabled controls get an outline where they had only a faint fill, and under a contrast theme everything is in the person's own colours, a selected row in the highlight colour, as in Windows.
- **The accent.** `Win.UseThemes()` follows the accent picked in Settings, with the seven shades Windows makes of it: controls are filled with a darker one in light mode and a lighter one in dark. They come through `Platform.AccentShades`, which reads what Windows keeps. `Win.UseThemes(color)` takes a colour of the app's and works out shades that text reads on at 4.5:1 or more, and `Win.ThemeFor(shades, dark)` gives the theme for a part of the window. On macOS and Linux the accent is the blue Windows 11 starts with.
- **The title bar.** `Win.TitleBar` is for a window made with `TitleBarStyle.Hidden`: an icon, a title, what the app puts beside them, and buttons to minimise, maximise and close, the last red under the pointer. A window that can't be resized has no button to maximise it. On macOS, where the window keeps its own buttons, the bar leaves them room and draws none.

```csharp
string[] parts = ["Cut", "Copy", "Bold", "Share"];
var edit = new Menu<string>(new ListCollection<string, string>(() => parts, s => s, s => s));
var share = new Menu<string>(new ListCollection<string, string>(() => ["Mail", "Chat"], s => s, s => s)) { Parent = edit };
Div().FlexRow().Gap(8).Children(
    Win.DropDownButton("Edit", edit, () => [
        Win.MenuFlyoutItem(edit, "Cut", "secondary-x"),              // Ctrl+X
        Win.MenuFlyoutItem(edit, "Copy", "secondary-c"),
        Win.MenuFlyoutSeparator(edit),
        Win.ToggleMenuFlyoutItem(edit, "Bold", bold, "secondary-b"),
        Win.MenuFlyoutSubItem(edit, "Share", share, () => [Win.MenuFlyoutItem(share, "Mail"), Win.MenuFlyoutItem(share, "Chat")])]),
    Win.ComboBox(sizes, chosenSize),                                 // a collection and a selection
    Win.EditableComboBox(cities, city, "City"));                     // a collection and a Signal<string>
```

![A Windows drop-down menu with shortcuts, a check mark and an open submenu, beside a combo box and an editable one, in light and dark](../assets/win-menus.png)

Both pictures were drawn on a Mac, so their letters are its system font's and not Segoe UI's.

> **Decisions for the Windows skin**
> - *Chosen: a class called `Win`.* `Windows` would clash with the `Windows.*` namespaces an app has once it uses a Windows API.
> - *Chosen: WinUI's source over measuring.* AppKit's numbers had to be read from pixels. WinUI's are written down, in the theme resources and templates of its public repository.
> - *Chosen: the accent's shades read from Windows, not worked out.* Windows makes them by no rule it publishes. It keeps them in the registry, eight colours in `AccentPalette`, which `Platform.AccentShades` reads and whose key it watches, so a change in Settings is heard. That value isn't documented either, so where it is missing or too short there are no shades, and the skin takes the default blue's.
> - *Chosen: the link shades beside the theme, not on it.* A theme with tokens of its own keeps to light or dark under a contrast theme (see [services](services.md)). With WinUI's link colours as such a token, the light half of a window stayed light under a black contrast theme. Now the skin finds them from the theme's accent.
> - *Added, in the framework: `Node.HitOutset`.* A press reaches the nodes whose own boxes are under the pointer, so a row drawn 4 pixels from the next one left a gap where a click did nothing. The row could have been a clear box around a drawn one, but then its hover, selection and ring would each sit on the wrong one of the two.
> - *Fixed, in the framework: a node disabled before its first state style never showed its `Disabled` style.* State styles took up whether the node was hovered or had focus as they were added, but not whether it was disabled.
> - *Changed: a selected row's line fades and doesn't hide.* Hiding it laid out the whole list on each arrow key: 29.8 µs in a list of 1,000, against 0.98 now. A line coloured only while its row is selected had no quad until then, so each row's first selection repainted the list, which a benchmark that goes back and forth over two rows didn't show. A test now selects a row for the first time and checks that nothing is laid out or repainted.
> - *Chosen: icons drawn for the skin.* Segoe Fluent Icons comes with Windows 11 and may not be shipped with an app, so the skin draws its few glyphs (chevrons, a check, a cross) as SVG.
> - *Chosen: menus and flyouts flat, in the colours WinUI falls back to without acrylic.* The renderer draws no acrylic.
> - *Chosen: a shortcut in the running platform's keys.* `secondary-x` shows as Ctrl+X on Windows and Cmd+X on a Mac, where Ctrl+X would do nothing.
> - *Chosen: a table, which WinUI doesn't have.* It is WinUI's list with columns and a header.
> - *Left out for now:* the 83 ms fade of a button under the pointer, the white line inside WinUI's focus ring, the slide of a navigation pane that folds, a tooltip with a place's name while the pane shows icons alone, a password box, and Windows 11's snap layouts on resting over the maximise button.

## The Linux skin: `Iodine.CSUI.Skins.Linux`

```csharp
using Iodine.CSUI.Skins.Linux;

Adw.UseThemes();                                                   // GNOME's light and dark, and the person's accent
SignalWindow.Mount(host, () => Adw.Root(Div().FlexCol().Gap(12).P(24).Children(
    Adw.PreferencesGroup("Account", null,
        Adw.EntryRow("Name", name),
        Adw.SwitchRow("Remember me", remember)),
    Adw.ToggleGroup(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
    Div().FlexRow().Gap(8).Children(
        Adw.Button("Cancel").OnClick(_ => Close()),
        Adw.Button("Save", AdwButtonStyle.Suggested).OnClick(_ => Save())))));
```

![The Linux skin's buttons, check buttons, switches, radio buttons, scale, spinner, entries, spin button and boxed list, in light and dark](../assets/adw-skin.png)

- **What it is made of.** The same as the other two: each method takes what the app holds, makes the headless control, styles its parts and returns the node. The methods are named for libadwaita's and GTK's controls and take their options.
- **The controls.** `Button` (standard, suggested, destructive, flat), `ToggleButton`, `LinkButton`, `CheckButton`, `RadioButtons` and `Switch`; `Entry`, `TextView`, `SearchEntry`, `SpinButton`, `Scale`, `ProgressBar` and `Spinner`; `DropDown` and `SuggestionEntry`; `MenuButton`, `ContextMenu` and `MenuBar` with their items; `ToggleGroup`, `ViewSwitcher`, `ListView` and `ColumnView`; `Tooltip`, `Popover`, `AlertDialog` and `Banner`; `Label` in libadwaita's text styles. A page of settings is a `PreferencesGroup` or a `BoxedList` of `ActionRow`, `SwitchRow`, `EntryRow` and `ExpanderRow`. A window's parts are `HeaderBar`, `NavigationSplitView` with its `Sidebar`, and `Toolbar`.
- **Sizes and colours from libadwaita's stylesheet,** as version 1.10.0 gives them: a button is 34 pixels high with corners of 9, a check button 20, a switch 46 × 26 with a 20-pixel knob, a scale's trough 4, a boxed list's corners 12, a menu's and a popover's 15. Text is GNOME's 11 points. Most of its shades are the text's own colour at a few per cent, so controls take on what is behind them.
- **As libadwaita behaves.** Space and Enter both press the focused button. An entry has a ring in the accent colour inside its edge while it has focus, from a click too. A drop-down's list opens under its button with a check mark by the chosen item. The whole of a switch's row is the switch, and an entry's row takes a click anywhere; its title fills the row while it is empty and moves over the text as the row takes focus or once there is some, and a pencil at its end shows until the row is typed in. A selected row is tinted with the accent, whether or not the list has focus. An alert dialog's default response has focus as it opens, so Enter gives it; Escape gives the first response, and a click outside does nothing. Its buttons share a row where their titles have room, and otherwise stand one over the other with the last at the top.
- **Titles belong to rows.** GNOME puts a control's title in the row that holds it, so a `label` here names the control to assistive technology and isn't drawn.
- **Motion.** Buttons, switches and boxed lists' rows change colour over 200 ms, as in libadwaita; menu items and the rows of lists change at once, as they do there too. A dialog opens a little past its size and settles. Where the person asks for less motion the dialog only fades, and the progress bar and the spinner fade in and out in place.
- **Text size.** Controls grow with the text size the person asks for, as GNOME's do: their heights are least heights, a column view's columns widen with the text, and a banner's button goes under its title where the two have no room beside each other.
- **More contrast.** Controls get an edge where they had only a faint fill, as libadwaita gives them, the faint shades give way to stronger ones, and under a Windows contrast theme everything is in the person's own colours.
- **The accent.** `Adw.UseThemes()` follows the accent picked in the desktop's settings, one of the nine GNOME offers. `Adw.UseThemes(AdwAccent.Green)` fixes one, and `Adw.ThemeFor(accent, dark)` gives the theme for a part of the window. Links and focus rings take a shade of it that reads on the page: the same hue, darker on a light page and lighter on a dark one. A colour that isn't one of the nine, from KDE, macOS or Windows, becomes the one of them its hue is nearest, by the hues libadwaita goes by.
- **The header bar.** `Adw.HeaderBar` is for a window made with `TitleBarStyle.Hidden`: a title in the middle, what the app puts on either side of it, and buttons to minimise, maximise and close. Given no window it has no buttons, for the half over a sidebar. A window that can't be resized has no button to maximise it. On macOS, where the window keeps its own buttons, the bar leaves them room and draws none.

```csharp
string[] parts = ["Cut", "Copy", "Bold", "Share"];
var edit = new Menu<string>(new ListCollection<string, string>(() => parts, s => s, s => s));
var share = new Menu<string>(new ListCollection<string, string>(() => ["Mail", "Chat"], s => s, s => s)) { Parent = edit };
Div().FlexRow().Gap(8).Children(
    Adw.MenuButton("Edit", edit, () => [
        Adw.MenuItem(edit, "Cut", "secondary-x"),                    // Ctrl+X
        Adw.MenuItem(edit, "Copy", "secondary-c"),
        Adw.MenuSeparator(edit),
        Adw.MenuCheckItem(edit, "Bold", bold, "secondary-b"),
        Adw.MenuSubmenu(edit, "Share", share, () => [Adw.MenuItem(share, "Mail"), Adw.MenuItem(share, "Chat")])]),
    Adw.DropDown(sizes, chosenSize),                                 // a collection and a selection
    Adw.SuggestionEntry(cities, city, "City", arrow: true));         // a collection and a Signal<string>
```

![A Linux menu with shortcuts, a check mark and an open submenu, beside a drop-down and an entry with suggestions, in light and dark](../assets/adw-menus.png)

The skin was made on a Mac, from the stylesheet's values. In December 2026 its buttons, marks, switches, fields, scales, rows and menus were compared with libadwaita 1.9.1's own on Ubuntu, and what differed was put right: the trough of a scale, a radio button's dot, a mixed check button's dash, what is disabled, the focus ring at a boxed list's corners, and an entry row's pencil and title. `AdwPictureTests` holds the sizes and shades measured then. The first picture was drawn on that machine and the second on the Mac, so their letters are those machines' fonts', not GNOME's.

> **Decisions for the Linux skin**
> - *Chosen: GNOME's look for Linux.* Linux has no one look: KDE has its own. libadwaita writes GNOME's down in one stylesheet, and its apps look the same on every desktop, so an app with this skin does too.
> - *Chosen: a class called `Adw`.* It is the prefix libadwaita gives its own controls. `Linux` would promise the look of every desktop, and `Gnome` is the desktop's name, not the library's.
> - *Chosen: values, and nothing else, from libadwaita.* It is under the LGPL, so the skin holds measurements: colours, sizes, spacings, durations and the hues that tell its accents apart. No stylesheet, source or icon is copied. The code that mixes the shades is written for the skin, and its few glyphs are drawn for it as SVG.
> - *Chosen: the accent from the desktop portal, through Core.* `org.freedesktop.appearance` holds `accent-color` beside the settings for motion and contrast, which `Platform.Preferences` already asks for, so one answer and one listening thread serve both (see [What the person asks for](shell.md#what-the-person-asks-for)). Every desktop that has an accent can answer it, where GNOME's own setting would serve GNOME alone. `Platform.AccentColor` had been null on Linux; the Mac skin follows it there now too.
> - *Chosen: the written shades beside the theme, not on it,* for the reason the Windows skin's link shades are: a theme with tokens of its own keeps to light or dark under a contrast theme.
> - *Chosen: three window buttons.* GNOME shows only the one that closes and maximises on a double click of the bar. A double click on a drag region does nothing on Linux here (see [Limitations](../limitations.md)), so a bar with a close button alone would leave no way to maximise the window.
> - *Chosen: the first response is the one Escape gives.* libadwaita has an app name its close response. Its guidelines put the one that leaves things as they are first, so the order says it, and a dialog can't be made without one.
> - *Chosen: a fixed curve for a dialog's spring.* libadwaita opens a dialog from 0.8 of its size on a spring. A curve that goes a little past its end over 300 ms is about its time and reach, and a transition can take it.
> - *Chosen: a dialog's buttons side by side or stacked by the length of their titles.* The skin decides as the dialog is built, before anything is laid out, taking each letter as about as wide as a bold one.
> - *Chosen: an entry's edge drawn as a line inside it.* A text field sets its border's colours itself as focus comes and goes, so an edge drawn as a border would have turned grey after the first blur. The skin gives fields no border and draws the edge as an inset shadow.
> - *Chosen: focus rings 2 pixels wide, inside the control's edge,* through the theme's ring size, as for the Mac skin. What is filled with a colour of its own (a switch, a check mark, a suggested button) has it a pixel outside, where it shows.
> - *Chosen: the pointer and the keyboard light a check button's box alone.* GTK lights and rings the box and its title together. A state style belongs to one node, so the skin's are on the box; a press on the title still flips it.
> - *Chosen: one entry with suggestions.* libadwaita has no combo box to type in. `SuggestionEntry` is an entry with a list under it, and with `arrow: true` it has a button that opens the whole list.
> - *Chosen: a menu bar, which GNOME's apps don't have.* They have one menu button in the header bar, which `MenuButton` around an icon draws. An app that also runs elsewhere may want its menus in a bar, and a native one doesn't show on Linux.
> - *Chosen: a shortcut in the running platform's keys,* as in the Windows skin: `secondary-shift-v` shows as Shift+Ctrl+V on Linux and Shift+Cmd+V on a Mac.
> - *Chosen: what is disabled fades in colours where its fill is strong.* libadwaita draws a disabled control and then fades it as one picture, so a button's title stays clear of its fill. `Opacity` here fades each part by itself ([Layers](drawing.md)), and the accent showed through half-faded titles, check marks and knobs. A suggested button's title had a contrast of 1.4:1 in light mode where libadwaita's has 1.85:1, and in dark mode it stood out more than libadwaita's, 3.3:1 against 2.5:1. So a fill as strong as the accent is given at half its strength, and what lies on it in the colour it would have over the page, solid. That comes within a level or two of libadwaita's in light and dark. It takes the window's background for the page, so on a card in dark mode a knob is a few levels darker than it would be there; and a picture in a suggested button, which has colours of its own, doesn't fade. Faint fills show through too little to see, so the rest still fades by opacity.
> - *Chosen: a boxed list gives its first and last rows its corners.* The card clips its rows, which cut a square focus ring off at the corners. A row takes the corners its place gives it, an expander's header and the last row under it as they open and close, and a node an app rounded itself keeps its own.
> - *From memory, not checked:* the 24 × 12 arrow of a popover.
> - *Left out for now:* rows that are a button, a number or a choice; vertical toggle groups and toolbars; round and pill buttons and those drawn over a picture; split buttons; the spinner's arc growing and shrinking as it turns; a split view that shows one side at a time in a narrow window; and the rounded corners and shadow around the window itself.

## What they cost

Measured by `bench skins` on one thread after warm-up (Apple M5 Pro, .NET 10; JIT / Native AOT), on the test host, which lays out and builds the scene but draws no pixels. Every row includes the frame it causes, and the rows of the bare headless control are there to compare with. Other programs kept the machine busy, so each time is the fastest of five runs, and differences of a few tenths of a microsecond mean little. What is allocated was the same in every run. The selector bar's times are from the three runs made after it was given room to wrap. The Linux skin's rows were measured later, on a busier machine: in the same runs the rows above them, whose code had not changed, came out 8 % slower than they stand here under JIT and 4 % under Native AOT (the median). The quietest of those runs' own output, with every row, is committed, [under JIT](../performance/skins.md) and [under Native AOT](../performance/skins-aot.md):

| operation | JIT µs | AOT µs | allocated per op (JIT / AOT) |
|---|---:|---:|---:|
| build and remove 20 headless buttons, plainly styled (two frames) | 12.7 | 16.1 | 640 B |
| build and remove 20 Mac push buttons (two frames) | 20.5 | 24.7 | 1,760 / 2,080 B |
| Space flips a headless check box | 0.17 | 0.22 | 0 B |
| Space flips a headless switch | 0.22 | 0.28 | 0 B |
| Space flips a Mac check box | 0.45 | 0.57 | 0 B |
| Space flips a Mac switch | 0.45 | 0.60 | 0 B |
| a Mac switch flipped and its knob moved (11 frames) | 3.25 | 4.04 | 0 B |
| arrow key through a headless radio group of 3 | 0.68 | 0.87 | 0 B |
| arrow key through a Mac segmented control of 3 | 0.97 | 1.17 | 0 B |
| arrow key steps a headless slider | 2.64 | 2.89 | 0 B |
| arrow key steps a Mac slider | 2.70 | 3.05 | 0 B |
| a frame of a sweeping Mac progress bar, with a spinner turning | 0.40 | 0.36 | 0 B |
| arrow key moves a headless list box of 1,000, plainly styled | 0.64 | 0.87 | 0 B |
| arrow key moves a Mac list of 1,000 | 0.99 | 1.14 | 0 B |
| a Mac popover built on open, closed with Escape and removed (four frames) | 14.1 | 13.1 | 512 / 416 B |
| a Mac alert built on show, answered with Return and removed (four frames) | 20.1 | 22.3 | 864 / 784 B |
| a headless select of 5 pressed open and closed with Escape (four frames) | 13.1 | 16.0 | 0 B |
| a Mac pop-up button of 5 pressed open and closed with Escape (four frames) | 14.7 | 18.6 | 0 B |
| a headless menu of 5 built on open, closed with Escape and removed (four frames) | 15.2 | 18.2 | 864 / 832 B |
| a Mac pull-down of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 25.6 | 31.0 | 2,000 / 1,744 B |
| arrow key moves a headless menu's highlight | 0.67 | 0.82 | 0 B |
| arrow key moves a Mac menu's highlight | 1.00 | 1.25 | 0 B |
| a Mac context menu of 4 built on a right press, closed with Escape and removed (four frames) | 21.0 | 24.2 | 1,768 / 1,544 B |
| a letter typed into a headless autocomplete of 8, or erased | 5.10 | 6.20 | 12 B |
| a letter typed into a Mac combo box of 8, or erased | 7.88 | 9.85 | 12 B |
| build and remove 20 Windows buttons (two frames) | 31.0 | 37.0 | 7,680 / 6,400 B |
| Space flips a Windows check box | 0.46 | 0.60 | 0 B |
| Space flips a Windows toggle switch | 3.37 | 3.99 | 0 B |
| a Windows toggle switch flipped and its knob moved (11 frames) | 5.97 | 7.26 | 0 B |
| arrow key through a Windows selector bar of 3 | 1.23 | 1.46 | 0 B |
| arrow key steps a Windows slider | 3.29 | 3.99 | 0 B |
| a frame of a sweeping Windows progress bar, with a ring turning | 0.34 | 0.42 | 0 B |
| arrow key moves a Windows list view of 1,000 | 0.98 | 1.33 | 0 B |
| a Windows flyout built on open, closed with Escape and removed (four frames) | 11.4 | 19.0 | 424 / 344 B |
| a Windows content dialog built on show, answered with Enter and removed (four frames) | 22.2 | 35.2 | 1,544 / 1,288 B |
| a Windows combo box of 5 pressed open and closed with Escape (four frames) | 13.9 | 24.5 | 0 B |
| a Windows menu of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 23.2 | 36.6 | 2,488 / 2,168 B |
| arrow key moves a Windows menu's highlight | 0.86 | 1.39 | 0 B |
| a letter typed into a Windows editable combo box of 8, or erased | 5.58 | 10.8 | 12 B |
| build and remove 20 Linux buttons (two frames) | 35.0 | 36.2 | 4,160 / 3,520 B |
| the pointer moved from one Linux button to another, and their fades drawn (14 frames) | 3.62 | 4.22 | 0 B |
| a Linux button pressed and let go, and its fades drawn (28 frames) | 4.68 | 6.41 | 0 B |
| Space flips a Linux check button | 0.62 | 0.66 | 0 B |
| Space flips a Linux switch | 0.57 | 0.73 | 0 B |
| a Linux switch flipped and its knob moved (11 frames) | 3.18 | 4.26 | 0 B |
| arrow key through a Linux toggle group of 3 | 4.46 | 5.28 | 0 B |
| arrow key steps a Linux scale | 3.88 | 4.47 | 0 B |
| a frame of a Linux progress bar moving to and fro, with a spinner turning | 0.35 | 0.44 | 0 B |
| arrow key moves a Linux list view of 1,000 | 0.85 | 1.22 | 0 B |
| a Linux popover built on open, closed with Escape and removed (four frames) | 13.7 | 18.0 | 480 / 416 B |
| a Linux alert dialog built on show, answered with Enter and removed (four frames) | 22.9 | 29.8 | 1,032 / 872 B |
| a Linux drop-down of 5 pressed open and closed with Escape (four frames) | 13.8 | 17.8 | 0 B |
| a Linux menu of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 25.8 | 33.9 | 1,784 / 1,608 B |
| arrow key moves a Linux menu's highlight | 0.89 | 1.20 | 0 B |
| a letter typed into a Linux suggestion entry of 8, or erased | 6.00 | 8.55 | 12 B |

- **The look costs little per interaction.** A key press on a skinned control costs a few tenths of a microsecond more than on the bare one: its state styles worked out, its quads restyled in place, and for a check box its mark's layer faded in or out. Moving a menu's highlight restyles two rows to and from the accent, their text recoloured in place.
- **A Windows toggle switch costs more to flip than the Mac's,** by about 3 µs, as the word beside it changes from Off to On and is laid out. One made with neither word has none to lay out.
- **A Linux toggle group costs more to step through than the other two skins' controls like it,** by about 3 µs: the lines between its toggles fade out beside the chosen one and back in where it was. A pointer moving between two buttons costs 0.3 µs a frame while their backgrounds fade, which the other skins' don't.
- **Building costs what styling costs.** A colour bound to the theme allocates 88 B under JIT. A plainly styled headless button allocates 32 B, a Mac push button 88, a Linux one 208 and a Windows one 384: its fill and its border's sides, top and bottom are four such colours. Building happens as a part appears, not on each frame.
- **What opens is built on each open.** A popover, a flyout, an alert and a dialog allocate what their headless parts do and the buttons in them. A menu of five with shortcuts allocates 1,784 B in the Linux skin, 2,000 in the Mac one and 2,488 in the Windows one, against 864 for a plainly styled headless menu. A select, a pop-up button, a combo box and a drop-down are built once and then only shown, so opening one allocates nothing.
- **Animation stays off the main path.** The switches' knobs and the progress bars' sweeps (a fade, where the person asks for less motion) move their layers in place. The Mac spinner turns on a timer every 125 ms, the Linux one on every frame.

A/B runs against earlier commits are in [docs/archive/ab-runs.md](../archive/ab-runs.md).
