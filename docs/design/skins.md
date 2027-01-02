# Skins

A skin draws the headless controls as one platform draws its own. Each platform's skin is a library of its own, with no skin API shared between them: a Mac push button and a Windows one differ in more than colour (sizes, which keys press them, where a dialog puts its default button), and a shared API would have to be the least they have in common. There are four so far, for the Mac, for Windows, for Linux, and for iPhone and iPad. Each runs on every platform, so all can be tried and tested on any machine.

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
- **Lists and tables of any length.** `Mac.List` and `Mac.Table` make rows only for those in view, whatever they hold. The short forms, over a `SelectionModel` and titles, are for lists an app writes in a line; the ones that take a headless `ListBox` or `Table` give each row's content, a height of its own, sorting and actions. A `MacRowColumn` draws one column's cell from the row's item, and the one that `Fills` takes the room left over. `MacListOptions` has a name, a row's height, `Fills` for a list that is its pane, without a size, a border or round corners, and `Empty` for what shows in the middle while there are no rows. The Windows and Linux skins have the same in `WinListOptions`, `WinTableOptions` and `AdwListOptions`, whose lists never had a border.
- **A window's parts.** `Mac.SplitView` puts two panes side by side or one over the other, with the headless [splitter's](components.md#behaviour) divider between them, one point wide and taken within 3 points of it; a signal holds the size, so the app can keep it, and a double click takes it back. Each pane fills its side. `least` and `leastOther` are what each keeps, `leastOther` as much as `least` unless it is given, and a `most` of `null` lets the sized one have all the rest. Where a pane holds another split view, its least has to cover the leasts of both panes in that one and the divider: the outer one doesn't look inside, and with less the inner panes run out of the window. `Mac.Sidebar` draws a headless `Tree` as AppKit's source list: roots with children are headings with a chevron, and rows are made only for those in view, so 20,000 tags cost what 20 do. Its `icon` gives an item's drawing, in the row's text colour. `Mac.Toolbar` is the 52-point bar that drags the window, and `Mac.ToolbarButton` an icon with its name in a tooltip.
- **The title bar.** `Mac.TitleBar` is for a window made with `TitleBarStyle.Hidden`: a bar as high as the toolbar, which drags the window and keeps what it holds clear of the window's own buttons. Over a sidebar it holds nothing; a toolbar that reaches the corner goes in it: `Mac.TitleBar(window, Mac.Toolbar(bar, …).Flex1().Px(0))`. In full screen, where macOS takes the buttons away, what it holds moves into their place. On Windows and Linux, where such a window has no buttons, the bar draws the three as AppKit does.
- **What the person asks for.** Controls keep AppKit's sizes whatever the text size, as macOS has none for every app; text areas, and the app's own text, follow it. With more contrast, the faint shades (secondary and disabled labels, the borders of fields, the tracks of switches and sliders) give way to the theme's own, and under a Windows contrast theme so do the surfaces and the chosen segment.
- **Right to left.** Where the tree reads from right to left every control is the mirror image of itself, as AppKit's are: a switch's knob moves left, a menu's check marks are at the right and its submenus open to the left, and a slider fills from the right. A shortcut keeps its order, modifiers first.
- **Menus.** A menu is AppKit's: 13-point text, 24-point rows, 5 points above and below the items, a check mark 13 points in, titles at 30, shortcuts ending 18 points from the right with their modifiers before a column for the key (⌃⌥⇧⌘, then the key: `Mac.MenuItem(menu, "paste", "secondary-alt-shift-v")` shows ⌥⇧⌘V on a Mac), separators 11 points high, section headings in 11-point semibold, and a chevron for a submenu. The highlighted item is the accent colour with white text. `Mac.MenuActionItem(menu, "save", new Save())` shows the keys the window has for an action, dispatches it and is disabled while nothing handles it. `Mac.ContextMenu(area, menu)` and `Mac.PullDownButton("Actions", menu)` take a `NativeMenu`, or a function that makes one as the menu opens, and draw its items, [as the system's menus would](components.md#behaviour); `Mac.MenuItems(menu)` is their rows, for a button with options of its own. `Mac.Tooltip(button, "New card", new NewCard())` ends with the keys bound to the action.
- **A question about something.** An alert also opens from the value it is about: `Mac.Alert(error, e => e.Title, e => e.Message, [new MacAlertButton<Error>("OK", MacButtonRole.Default)])` is open while the signal holds an error, gives it to the button pressed and clears the signal just before that button runs. An error that comes back the same after Try Again keeps it open. Its words stay as they were while it fades.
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
> - *Chosen: a record of options, and overloads that take a headless list.* The short forms have seven or eight parameters already, five or six of them optional, and every new option would be one more on each. A style as an enum says one thing where there are two. The overload over a `ListCollection` with options takes a `ListBox` or a `Table`, as only those have a row menu.
> - *Chosen: a title bar that holds what the app gives it, with no title of its own.* On a Mac the bar's start is over a sidebar more often than not, where AppKit shows no title. One in a window without a sidebar is a `Text`.
>   - *Chosen: the window's buttons at the left whichever way the app reads,* as the ones macOS draws are placed by the system's language, not the app's.
>   - *Not done: the buttons in the middle of the bar.* AppKit puts them there for a window with an `NSToolbar`. Ours has none, so they stay where a plain title bar has them, about 12 points above the middle.
> - *Changed: a divider's pane needs no most, and the other keeps as much as its least.* Apps made up a most of 2,000, and without one the other pane could be dragged away to nothing.
>   - *Left to the app: an outer pane's least covers the dividers inside it.* A splitter that looked for others in its panes would have to follow them as they come and go, and a pane is often built somewhere else.
>   - *Rejected: a fixed least for the other pane.* No number suits both a list and a strip of two lines.
>   - *Rejected: `most` as an argument that can be left out.* It stands before the label, so every call there is would have had to change.
> - *Chosen: a sidebar's icon in the row's text colour.* AppKit tints a source list's icons with the accent, and turns them white in a chosen row with focus. In the text's colour they turn with the title, and nothing more is bound for each row.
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
- **The controls.** `Button` (standard, accent, subtle), `ToggleButton`, `HyperlinkButton`, `CheckBox`, `RadioButtons`, `ToggleSwitch`, `TextBox`, `SearchBox`, `NumberBox`, `Slider`, `ProgressBar` and `ProgressRing`; `ComboBox`, `EditableComboBox` and `AutoSuggestBox`; `CalendarView` and `CalendarDatePicker`; `DropDownButton`, `ContextMenu` and `MenuBar` with their items; `SelectorBar`, `Expander`, `ListView` and `Table`; `ToolTip`, `Flyout`, `ContentDialog`, `InfoBar` and `Toasts`; `TextBlock` in the type ramp's sizes. A window's parts are `TitleBar`, `NavigationView` with its `NavigationPane`, `Splitter` and `CommandBar`.
- **Sizes and colours from WinUI's source.** WinUI 3 is open source (MIT; its notice is in `THIRD-PARTY-NOTICES.md`), so colours, sizes, spacings and durations are those of its theme resources: a button is 32 pixels high with corners of 4, a check box 20, a toggle switch 40 × 20 with a 12-pixel knob, a menu's corners 8. Most of its colours are black or white at a few per cent, so controls take on what is behind them.
- **As WinUI behaves.** Space and Enter both press the focused button. A content dialog's default button has focus as it opens, so Enter presses it, and Escape does what the last button does. A text box's bottom line is the accent colour while it has focus, from a click too, and it draws no ring. A combo box's list opens over the box, the chosen item on the box's own text, and is at most 504 pixels tall; an auto-suggest box's at most 374. An editable combo box completes what is typed with the first item that starts with it, in the item's own spelling, with what it added selected. A selected row has a short line in the accent colour at its start, whether or not the list has focus. Expanders, dialogs and flyouts open with WinUI's durations and curve, and only fade where the person asks for less motion.
- **In a form.** What a method returns can be given to a [form's field](building-blocks.md), named, focused and disabled as it is, whether it is the control or a box around it. In every skin the box [stands for the control](building-blocks.md). `Disabled` on a slider's box disables it without fading its track: for that, give the method its `disabled`.
- **An error.** A control that holds `Invalid` has its whole edge in the theme's `Danger`, as thick as before, and a text box its second line at the bottom too while it has focus. Radio buttons' titles take the colour, and their rings stay.
- **Other state, and drafts.** `CheckBox(title, () => all, Choose)` shows what the app works out, mixed included, and keeps nothing. Without a title a check box is its box alone, for a row or a table's header, named with `.Label(…)`. `TextBox(() => payment.Value.Notes, Save)` holds a draft and [commits it](text-input.md#keyboard-focus-text-fields-and-text-areas).
- **Long titles wrap.** Check boxes, radio buttons and toggle switches keep to the width they are given, a radio button's ring beside its first line and a check box in the middle, as in WinUI.
- **Pages.** `SelectorBar` over pages builds a page the first time it shows and keeps it. Given room (`Flex1().MinH(0)`), its page fills what the bar leaves, so a table in it scrolls by itself. The app can lay out the bar, to put a button at its end: `Win.SelectorBar(page, pages, "Pages", titles => Div().FlexRow().Children(titles.Flex1(), add))`. The Mac skin's `TabView` and the Linux skin's `ViewSwitcher` fill and build the same way.
- **Splitters.** `Win.Splitter` puts two panes side by side or one over the other, with an 8-pixel strip between them that sizes one: `Win.Splitter(table, details, width, 260, 520, "Details' width", sizesSecond: true, leastOther: 440)`. It takes the same options as the Mac skin's `SplitView`, with the same defaults: a most of `null` is none, and the other pane keeps as much as the sized one's least. An outer pane's least has to cover the dividers inside it here too.
- **Tooltips and flyouts leave their node alone.** `Win.ToolTip` and `Win.Flyout` return the node they are given, so its width and its place in a layout stay its own. A tooltip's text may be a function, and `Win.ToolTip(button, "New", new NewFile())` ends with the keys bound to the action, as "New (Ctrl+N)", and follows the keymap. A flyout opens above its trigger and centred, as WinUI's `FlyoutBase.Placement` says; `side`, `align` and `initialFocus` change that and where focus goes.
- **Menus.** `Win.ActionMenuFlyoutItem(menu, "save", new Save())` shows the keys the window has for an action, dispatches it and is disabled while nothing handles it. `Win.ContextMenu(area, menu)` and `Win.DropDownButton("Actions", menu)` take a `NativeMenu`, or a function that makes one as the menu opens, and draw its items, [as the system's menus would](components.md#behaviour); `Win.MenuFlyoutItems(menu)` is their rows, for a button with options of its own. `Win.MenuBar(bar)` draws a `NativeMenuBar` in the window.
- **A question about something.** An alert also opens from the value it is about: `Win.ContentDialog(error, e => e.Title, e => e.Message, [new WinDialogButton<Error>("OK", IsDefault: true)])` is open while the signal holds an error, gives it to the button pressed and clears the signal just before that button runs. An error that comes back the same after Try Again keeps it open. Its words stay as they were while it fades.
- **A dialog with a form.** `Win.ContentDialog` takes the app's own content and a width. Its default button, and Enter, submit a [form](building-blocks.md) in the content: the dialog stays while a field is wrong or the submit runs, and closes once it is done. A `WinDialogButton` with a `Closing` may refuse to close the dialog or wait first, as WinUI's `args.Cancel` and deferral do. Escape does what the last button does, its `Closing` included; where that is the default button of a dialog with a form, Escape only closes the dialog. Focus goes back to the button the dialog was opened from, or to what had it when a key opened it.
- **Toasts.** `Win.Toasts(toasts)` shows a headless `Toasts` in the window's bottom corner, drawn after a Windows 11 notification, with an info bar's mark for its type: `"success"`, `"warning"`, `"error"`, a ring for `"loading"`. The newest is at the bottom. They slide in from the edge, and a drag toward it closes one.
- **The popup surface.** `Win.PopupSurface(status)` is the panel flyouts and menus are drawn on, with their opening motion when it is given the popup's status, so an app's own popup looks as the skin's do: `popover.Popup(Win.PopupSurface(() => popover.Status).P(12).Child(…))`.
- **The gap between rows takes the pointer.** Rows are drawn 4 pixels apart, and a click between two chooses one, through [`HitOutset`](drawing.md). Menu items do the same, so the highlight doesn't go out on the way from one to the next.
- **Text size.** Controls grow with the text size the person asks for, as WinUI's do: their heights are least heights, and a table's columns widen with the text.
- **Check boxes in a list.** `ListView(…, selectionBoxes: true)` draws the list WinUI draws when several items are chosen: a box at each row's start in place of the accent's line. A press on it turns its row over and leaves the others. Assistive technology hears of the row alone, which says it is selected.
- **Tables.** WinUI has no table, so `Win.Table` is its list with columns. A `WinColumn`, or a `WinRowColumn` for a table of any length, has a title or a header built as a node, a width, and `Align` for numbers. It hides by a function (`Hidden`) or while the table is narrower than `ShowsFrom`, in pixels at the usual text size. Where the widths don't fit, the header and the rows scroll sideways together. `WinTableOptions` has the rest: the check boxes, a name for each row, and what shows while there are none. With check boxes a selected row has no line in the accent color, as in WinUI. An `Editor` on a column makes its cells [editable in place](components.md).
- **More contrast.** The faint shades give way to the theme's own, disabled controls get an outline where they had only a faint fill, and under a contrast theme everything is in the person's own colours, a selected row in the highlight colour, as in Windows. What an app puts in the row is built with `OnAccent`, so its muted text and status colours take the highlight's text colour there.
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

- **Dates.** `CalendarView` and `CalendarDatePicker` take a headless [`Calendar`](components.md#behaviour), so a day, a range, its bounds and the way dates are written are given once, there. Days are circles of 40 pixels, 42 apart. Today is filled with the accent colour, a chosen day has a ring, and a day that can't be picked is struck through. A range has a band behind its days, half as strong until its second end is picked. The name over the month goes out to the months and the years. `beside` puts what the app likes next to the month in the picker, ranges by name say, and is given the popover so that its buttons can close it. Days grow with the person's text size. In a window too narrow for them they get narrower and what is beside them goes above, and in one too short the calendar scrolls.

```csharp
var arrival = Signal<DateOnly?>(null);
var stay = Signal<DayRange?>(null);
Div().FlexRow().Gap(8).Children(
    Win.CalendarDatePicker(new Calendar(arrival) { Min = () => today }, header: "Arrival"),
    Win.CalendarDatePicker(new Calendar(stay), "Any dates", "Stay", beside: popover =>
        popover.Close(Win.Button("Any dates", WinButtonStyle.Subtle)).OnClick(_ => stay.Value = null)));
```

![A Windows calendar with a range from 7 to 20 January, beside a date picker open on 20 January with its Sundays struck through, in light and dark](../assets/win-dates.png)

The pictures were drawn on a Mac, so their letters are its system font's and not Segoe UI's.

> **Decisions for the Windows skin**
> - *Chosen: a class called `Win`.* `Windows` would clash with the `Windows.*` namespaces an app has once it uses a Windows API.
> - *Chosen: WinUI's source over measuring.* AppKit's numbers had to be read from pixels. WinUI's are written down, in the theme resources and templates of its public repository.
> - *Chosen: the accent's shades read from Windows, not worked out.* Windows makes them by no rule it publishes. It keeps them in the registry, eight colours in `AccentPalette`, which `Platform.AccentShades` reads and whose key it watches, so a change in Settings is heard. That value isn't documented either, so where it is missing or too short there are no shades, and the skin takes the default blue's.
> - *Chosen: an error's look from WinUI's colours, as it has no such state.* WinUI's text box, check box and combo box have no state for an error in their templates. The colour is the one it keeps for critical things, `SystemFillColorCritical`, which is the theme's `Danger`.
> - *Chosen: the link shades beside the theme, not on it.* A theme with tokens of its own keeps to light or dark under a contrast theme (see [services](services.md)). With WinUI's link colours as such a token, the light half of a window stayed light under a black contrast theme. Now the skin finds them from the theme's accent.
> - *Added, in the framework: `Node.HitOutset`.* A press reaches the nodes whose own boxes are under the pointer, so a row drawn 4 pixels from the next one left a gap where a click did nothing. The row could have been a clear box around a drawn one, but then its hover, selection and ring would each sit on the wrong one of the two.
> - *Fixed, in the framework: a node disabled before its first state style never showed its `Disabled` style.* State styles took up whether the node was hovered or had focus as they were added, but not whether it was disabled.
> - *Fixed, in the framework: a text box kept a dark border once it had been left.* Focus wrote the field's own colours over the skin's, and as it left, the field's own again. It now gives back the colour there was.
> - *Changed: a selected row's line fades and doesn't hide.* Hiding it laid out the whole list on each arrow key: 29.8 µs in a list of 1,000, against 0.98 now. A line coloured only while its row is selected had no quad until then, so each row's first selection repainted the list, which a benchmark that goes back and forth over two rows didn't show. A test now selects a row for the first time and checks that nothing is laid out or repainted.
> - *Chosen: icons drawn for the skin.* Segoe Fluent Icons comes with Windows 11 and may not be shipped with an app, so the skin draws its few glyphs (chevrons, a check, a cross) as SVG.
> - *Chosen: menus and flyouts flat, in the colours WinUI falls back to without acrylic.* The renderer draws no acrylic.
> - *Chosen: a shortcut in the running platform's keys.* `secondary-x` shows as Ctrl+X on Windows and Cmd+X on a Mac, where Ctrl+X would do nothing.
> - *Chosen: the default button submits the form, not a setting.* A dialog holds one form at the most, and the button that says what the dialog is for is the one that sends it. Without a form the button does what it did.
> - *Chosen: toasts, which WinUI doesn't have.* Windows shows an app's notifications outside its window, for when the person is elsewhere. These are for what just happened in the window. The panel is the skin's popup surface and the marks are the info bar's.
> - *From memory, not checked:* a toast's width of 364 pixels, its margins and how long it slides, which are meant to be those of a Windows 11 notification.
> - *Chosen: a tooltip's keys in parentheses after its text,* as Microsoft's guidelines for keyboard accelerators write them.
> - *Chosen: a list as tall as its greatest height allows, not fifteen items.* WinUI also stops a combo box's list at fifteen items, seven to each side of the chosen one. With items 36 pixels tall, 504 pixels come to about fourteen, so the count would change little.
> - *Chosen: Enter leaves the caret at the end of an editable combo box's text.* WinUI selects it all. Here typing on after Enter adds to the text, as in every other field.
> - *Chosen: a table, which WinUI doesn't have.* It is WinUI's list with columns and a header.
> - *Chosen: a calendar of a range, which WinUI doesn't have either.* Its ends are chosen days as WinUI draws one, a ring, and the days between lie on a tint of the accent. The band is one node a week, so the days touch without a seam. In a contrast theme it has the highlight colour, and the ends and today are cut out of it or ringed.
> - *Chosen: a calendar that turns by its buttons and keys.* WinUI's scrolls from month to month. That needs the days of three months or more, and a wheel over a calendar would take the scroll from the page it is on.
> - *Chosen: a splitter, which WinUI doesn't have either,* with the sizes, the step and the fills of the Windows Community Toolkit's, which Windows apps use. WinUI's `SplitView` is a pane that opens over its content, so ours has another name.
> - *Chosen: the header in a scroll view of its own, kept beside the rows'.* One scroll view around both would have put the vertical scroll bar at the end of the last column, out of sight. Each follows the other's offset, so Tab to a title and a finger on the header move the rows too.
> - *Chosen: the least width of a column that fills doesn't grow with the text.* Large text makes that column narrower before the table has to scroll.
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
- **Menus.** `Adw.MenuActionItem(menu, "save", new Save())` shows the keys the window has for an action, dispatches it and is disabled while nothing handles it. `Adw.ContextMenu(area, menu)` and `Adw.MenuButton("Actions", menu)` take a `NativeMenu`, or a function that makes one as the menu opens, and draw its items, [as the system's menus would](components.md#behaviour); `Adw.MenuItems(menu)` is their rows, for a button with options of its own. `Adw.MenuBar(bar)` draws a `NativeMenuBar` in the window, so an app gives Linux the bar it gives the others. `Adw.Root` also draws the native menus of the nodes and the lists' rows in it, [as Linux has none](shell.md).
- **A question about something.** An alert also opens from the value it is about: `Adw.AlertDialog(error, e => e.Title, e => e.Message, [new AdwResponse<Error>("OK", IsDefault: true)])` is open while the signal holds an error, gives it to the button pressed and clears the signal just before that button runs. An error that comes back the same after Try Again keeps it open. Its words stay as they were while it fades.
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
> - *Chosen: lists at most 400 pixels tall,* as GTK's drop-down has them.
> - *Chosen: a menu bar, which GNOME's apps don't have.* They have one menu button in the header bar, which `MenuButton` around an icon draws. An app that also runs elsewhere may want its menus in a bar, and a native one doesn't show on Linux.
> - *Chosen: a shortcut in the running platform's keys,* as in the Windows skin: `secondary-shift-v` shows as Shift+Ctrl+V on Linux and Shift+Cmd+V on a Mac.
> - *Chosen: what is disabled fades in colours where its fill is strong.* libadwaita draws a disabled control and then fades it as one picture, so a button's title stays clear of its fill. `Opacity` here fades each part by itself ([Layers](drawing.md)), and the accent showed through half-faded titles, check marks and knobs. A suggested button's title had a contrast of 1.4:1 in light mode where libadwaita's has 1.85:1, and in dark mode it stood out more than libadwaita's, 3.3:1 against 2.5:1. So a fill as strong as the accent is given at half its strength, and what lies on it in the colour it would have over the page, solid. That comes within a level or two of libadwaita's in light and dark. It takes the window's background for the page, so on a card in dark mode a knob is a few levels darker than it would be there; and a picture in a suggested button, which has colours of its own, doesn't fade. Faint fills show through too little to see, so the rest still fades by opacity.
> - *Chosen: a boxed list gives its first and last rows its corners.* The card clips its rows, which cut a square focus ring off at the corners. A row takes the corners its place gives it, an expander's header and the last row under it as they open and close, and a node an app rounded itself keeps its own.
> - *From memory, not checked:* the 24 × 12 arrow of a popover.
> - *Left out for now:* rows that are a button, a number or a choice; vertical toggle groups and toolbars; round and pill buttons and those drawn over a picture; split buttons; the spinner's arc growing and shrinking as it turns; a split view that shows one side at a time in a narrow window; and the rounded corners and shadow around the window itself.

## What they cost

Measured by `bench skins` on one thread after warm-up (Apple M5 Pro, .NET 10; JIT / Native AOT), on the test host, which lays out and builds the scene but draws no pixels. Every row includes the frame it causes, and the rows of the bare headless control are there to compare with. Other programs kept the machine busy, so each time is the fastest of five runs, and differences of a few tenths of a microsecond mean little. What is allocated was the same in every run. The selector bar's times are from the three runs made after it was given room to wrap. The Linux skin's rows were measured later, on a busier machine: in the same runs the rows above them, whose code had not changed, came out 8 % slower than they stand here under JIT and 4 % under Native AOT (the median). The iPhone rows were measured on a busier day, when the bare headless rows took from a tenth longer to twice as long as they do here. Those of its pages, tabs and sheets were added later, on a day as busy, and aren't in the output committed below. The Windows table's are the faster of two later runs, and aren't in it either. The quietest runs' own output is committed, [under JIT](../performance/skins.md) and [under Native AOT](../performance/skins-aot.md):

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
| arrow key moves a Windows table of 10,000 | 16.4 | 19.8 | 0 B |
| the pointer moves over a Windows table of 10,000 | 0.64 | 0.82 | 0 B |
| a Windows table of 10,000 scrolled by 97 px | 18.0 | 21.8 | 0 B |
| every row of a Windows table of 10,000 selected, and none (two frames) | 349 | 562 | 0 B |
| arrow key moves the same table with check boxes, hiding columns and editing | 19.5 | 23.2 | 0 B |
| the pointer moves over it | 0.67 | 0.88 | 0 B |
| it is scrolled by 97 px | 20.8 | 24.9 | 0 B |
| every row of it selected, and none (two frames) | 386 | 636 | 0 B |
| a cell of it edited with Enter and left with Escape | 36.8 | 44.3 | 768 / 656 B |
| a Windows flyout built on open, closed with Escape and removed (four frames) | 11.4 | 19.0 | 424 / 344 B |
| a Windows content dialog built on show, answered with Enter and removed (four frames) | 22.2 | 35.2 | 1,544 / 1,288 B |
| a Windows combo box of 5 pressed open and closed with Escape (four frames) | 13.9 | 24.5 | 0 B |
| the pointer moves over a Windows calendar with a range half picked | 26.9 | 31.4 | 0 B |
| arrow key to the next day of a Windows calendar | 1.01 | 0.97 | 0 B |
| Page Down turns a Windows calendar to the next month | 59.2 | 72.7 | 0 B |
| a Windows date picker's calendar built on open, a day picked with Enter and removed (five frames) | 296 | 295 | 31,920 / 26,096 B |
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
| a Linux popover built on open, closed with Escape and removed (four frames) | 13.7 | 18.0 | 496 / 432 B |
| a Linux alert dialog built on show, answered with Enter and removed (four frames) | 22.9 | 29.8 | 1,032 / 872 B |
| a Linux drop-down of 5 pressed open and closed with Escape (four frames) | 13.8 | 17.8 | 0 B |
| a Linux menu of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 25.8 | 33.9 | 1,800 / 1,624 B |
| arrow key moves a Linux menu's highlight | 0.89 | 1.20 | 0 B |
| a letter typed into a Linux suggestion entry of 8, or erased | 6.00 | 8.55 | 12 B |
| build and remove 20 iPhone buttons (two frames) | 45.0 | 38.0 | 10,240 / 9,280 B |
| an iPhone button pressed and let go (two frames) | 0.72 | 1.01 | 0 B |
| an iPhone switch flipped and its knob moved (11 frames) | 5.15 | 6.01 | 0 B |
| arrow key through an iPhone segmented control of 3, its thumb moved (11 frames) | 15.2 | 19.0 | 0 B |
| arrow key steps an iPhone slider | 6.78 | 11.0 | 0 B |
| an iPhone wheel turned by a row (21 frames) | 26.4 | 31.9 | 0 B |
| build and remove an iPhone calendar (two frames) | 139.6 | 156.6 | 49,200 / 39,952 B |
| an iPhone pull-down of 5 built on open, closed with Escape and removed (four frames) | 23.6 | 35.1 | 2,968 / 2,616 B |
| an iPhone alert built on show, answered with Return and removed (four frames) | 34.2 | 44.4 | 1,720 / 1,512 B |
| arrow key moves an iPhone menu's highlight | 0.86 | 1.67 | 0 B |
| build and remove an iPhone page with a list of 30 rows (two frames) | 342 | 343 | 101,232 / 86,776 B |
| an iPhone page scrolled by a finger, its large title going under the bar | 28.0 | 32.2 | 0 B |
| an iPhone row swiped aside by a finger | 34.8 | 39.9 | 0 B |
| another tab of an iPhone app chosen (21 frames) | 116 | 129 | 0 B |
| an iPhone sheet with a list of 30 rows built on open, closed and removed, without motion | 957 | 986 | 104,840 / 89,832 B |
| an iPhone sheet dragged by a finger | 113 | 178 | 0 B |

- **The look costs little per interaction.** A key press on a skinned control costs a few tenths of a microsecond more than on the bare one: its state styles worked out, its quads restyled in place, and for a check box its mark's layer faded in or out. Moving a menu's highlight restyles two rows to and from the accent, their text recoloured in place.
- **A Windows toggle switch costs more to flip than the Mac's,** by about 3 µs, as the word beside it changes from Off to On and is laid out. One made with neither word has none to lay out.
- **A Windows calendar's range costs a layout.** The band behind a week's days is one node whose width follows the pointer, so a move with a range half picked lays the window out, 24 µs more than the headless calendar's restyled days.
- **A Linux toggle group costs more to step through than the Mac's and Windows's controls like it,** by about 3 µs: the lines between its toggles fade out beside the chosen one and back in where it was. A pointer moving between two buttons costs 0.3 µs a frame while their backgrounds fade, which the Mac's and Windows's don't.
- **Building costs what styling costs.** A colour bound to the theme allocates 88 B under JIT. A plainly styled headless button allocates 32 B, a Mac push button 88, a Linux one 208 and a Windows one 384: its fill and its border's sides, top and bottom are four such colours. Building happens as a part appears, not on each frame.
- **What opens is built on each open.** A popover, a flyout, an alert and a dialog allocate what their headless parts do and the buttons in them. A menu of five with shortcuts allocates 1,800 B in the Linux skin, 2,000 in the Mac one and 2,488 in the Windows one, against 864 for a plainly styled headless menu. Two things are newer than the table and measured under JIT only: a Windows content dialog allocates 1,672 B since its buttons can wait, 128 more, and a Windows toast 5.3 KB as it shows, for its panel, mark, two texts and two buttons. A select, a pop-up button, a combo box and a drop-down are built once and then only shown, so opening one allocates nothing. A Mac context menu of four allocates 1,912 B with its shortcuts typed by hand, 2,240 from actions and 2,760 over a `NativeMenu`, and an alert 904 B, opened by a flag or by a value ([more](components-costs.md)).
- **An iPhone's controls bind more.** Their colours, their text size and their paddings follow the theme and the person's text size, so an iPhone button allocates 512 B as it is built, and a calendar of 42 days 49 KB. The segments and the wheel cost what they do because each row of the table is 11 or 21 frames of motion: a wheel's frame, with nine rows moved, turned and faded, takes about 1.3 µs.
- **An iPhone's page costs what its rows do.** Each of the 30 has an icon, a title, a value, a chevron and two swipe actions, and takes about 11 µs and 3 KB to build and remove, its share of the bar and the groups included. Moving it by a finger lays nothing out and allocates nothing. A sheet's frame costs the most, as two such pages are on the screen: 0.18 ms under Native AOT, of the 8.3 ms that a frame has at 120 Hz.
- **Animation stays off the main path.** The switches' knobs and the progress bars' sweeps (a fade, where the person asks for less motion) move their layers in place. The Mac spinner turns on a timer every 125 ms, the Linux one on every frame.

A/B runs against earlier commits are in [docs/archive/ab-runs.md](../archive/ab-runs.md).

## The iPhone and iPad skin: `Iodine.CSUI.Skins.iOS`

```csharp
using Iodine.CSUI.Skins.iOS;

Ios.UseThemes();                                                   // the app's light and dark themes are UIKit's
SignalWindow.Mount(host, () => Ios.Root(Div().FlexCol().Gap(12).P(20).Children(
    Ios.Label("Trip", IosTextStyle.LargeTitle),
    Ios.TextField(name, "Name"),
    Ios.Segmented(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
    Ios.DatePicker(starts, IosDatePickerMode.DateAndTime),
    Ios.Button("Continue", IosButtonStyle.Filled, IosButtonRole.Primary, IosControlSize.Large).OnClick(_ => Next()))));
```

![The iPhone skin in the simulator, in light and in dark: buttons, switches, a slider, a stepper and segments, then progress, fields and a wheel](../assets/ios-skin.png)

- **What it is made of.** As in the other skins, each method takes what the app holds, makes the headless control, styles its parts and returns the node. Behaviour, keys, roles and states are the headless family's. The skin adds UIKit's look and what a finger needs: every control answers within 44 points whatever its height, shows a press as it happens, and plays UIKit's haptics, for a finger only.
- **The controls.** Buttons (plain, gray, tinted, filled, glass and prominent glass, at UIKit's three heights, with an icon, a busy state, and primary, cancel and destructive roles), switches, sliders, steppers, segmented controls, page controls, text fields, password fields, text areas, search fields, progress bars, activity indicators, badges, wheel pickers, dates and times (compact, on wheels, and as a calendar), pull-down and pop-up buttons, context menus, submenus, alerts, action sheets, popovers and tooltips.
- **Measured from UIKit.** Sizes, radii, fonts and colours come from UIKit's own controls on iOS 27.3, read by a small app that shows them in a simulator (`eng/ios/uikit`), and the skin's are drawn at the same places and compared with them pixel by pixel ([how to run it](../running.md#playground)). [What was measured](#what-was-measured) and [what differs](#what-differs-from-uikit) are below.
- **Text sizes.** `IosTextStyle` has UIKit's eleven text styles. Each grows in its own steps with the text size the person picks, from a table of UIKit's: a large title goes from 31 points to 60 while a caption goes from 11 to 40. What UIKit keeps small stays small: a segment's 13 points, a calendar past the sixth step. A button's title takes a second line, and a compact time goes under its date, where one line has no room. At the five accessibility sizes a menu is 370 points wide and shows no pictures, and an alert whose words need more than the screen scrolls them and its answers apart, as UIKit's do.
- **Colours.** `IosColors` has UIKit's system colours under their own names, each a function of the theme. `Ios.UseThemes(IosColors.SystemGreen)` gives the app another tint. On what lies over the screen, `Ios.Elevated(theme)` gives dark mode's lighter backgrounds.
- **Corners.** The skin's themes have UIKit's [continuous corners](drawing.md), and so have its controls in a theme of the app's own. Buttons, segments and search fields are capsules, whose ends are half circles; the corners of panels and text fields turn little by little, as UIKit's do.
- **Glass.** Glass buttons, the search field, menus, popovers and alerts are [the framework's glass](glass.md), which draws the same on iOS 15 as on 27, and in an app on a desktop. A panel of glass holds no glass: the buttons in an alert are filled. Under a finger a glass button swells a little and its highlight follows the finger, and the knobs of switches, sliders and segments turn to a lens.
- **Dates.** `DatePicker` binds a `Signal<DateTime>` in three styles. Compact shows a date and a time in capsules, which open a calendar and wheels. The picker writes dates by the `DateTimeFormatInfo` it is given, or the current culture's: the order of day, month and year, the first day of the week, 12 or 24 hours. The calendar is the Gregorian one, in the culture's words, whatever the culture's own is. A date keeps its `Kind`, and the pickers stop at the first and the last day there is. In a window too narrow for UIKit's 320 points the calendar gives up its margins, then width. An app published with `InvariantGlobalization` has English ones only, and gives its own.
- **Wheels.** `Ios.Picker` is a wheel of titles, and `Ios.Wheels` puts several over one band. They are the headless [`Wheel`](components.md#behaviour), with its rows laid on a drum. The value changes as the wheel comes to rest, and VoiceOver moves it a row at a time. A wheel keeps turning whatever else changes, unless the app sets it.
- **Menus under one finger.** A finger can tap a menu's button, then an item, or do it in one touch, as in UIKit: rest on the button until the menu opens, slide to an item and lift. Each item it reaches ticks. A context menu's finger can slide on too.
- **Menus of actions.** `Ios.MenuActionItem(menu, "save", new Save())` shows the keys the window has for an action, dispatches it and is disabled while nothing handles it. `Ios.ContextMenu(area, menu)` and `Ios.PullDownButton("Actions", menu)` take a `NativeMenu`, or a function that makes one as the menu opens, and draw its items, [as the system's menus would](components.md#behaviour); `Ios.MenuItems(menu)` is their rows, for a button with options of its own. No keys are shown, and a destructive item is red.
- **A question about something.** An alert also opens from the value it is about: `Ios.Alert(error, e => e.Title, e => e.Message, [new IosAlertButton<Error>("OK")])` is open while the signal holds an error, gives it to the button pressed and clears the signal just before that button runs. An error that comes back the same after Try Again keeps it open. Its words stay as they were while it fades.
- **What the person asks for.** With Reduce Motion, popups and alerts fade in at their size and nothing swells under a finger. With Reduce Transparency, glass is a solid surface. With Increase Contrast, the skin takes UIKit's stronger colours and goes further where theirs can't be read. The framework doesn't read Button Shapes or Bold Text.
- **Right to left.** Every control is the mirror image of itself, as UIKit's are, and a test lays each out both ways.
- **For VoiceOver.** A field is named by its placeholder, as a phone's fields seldom have a label beside them, and `.Label(…)` on a slider, a switch or a pop-up button's `label` names those. A badge isn't read by itself: say it in the label of what it is on.

```csharp
var menu = new Menu<string>(new ListCollection<string, string>(() => ["Copy", "Move", "Delete"], s => s, s => s)) { OnAction = (key, _) => Do(key) };
Div().FlexCol().Gap(12).Children(
    Ios.PullDownButton("Options", menu, () => [
        Ios.MenuItem(menu, "Copy", copyIcon),
        Ios.MenuItem(menu, "Move"),
        Ios.MenuSeparator(menu),
        Ios.MenuItem(menu, "Delete", role: IosButtonRole.Destructive)]),
    Ios.PopUpButton(repeats, chosenRepeat, label: "Repeat"),         // a collection and a selection
    Ios.Alert(asking, "Delete “Holiday”?", "This can’t be undone.", [
        new("Cancel", IosButtonRole.Cancel),
        new("Delete", IosButtonRole.Destructive, Delete)]));
```

![The iPhone skin's pull-down menu and calendar over a page in light, and an alert and the menu in dark](../assets/ios-menus.png)

### What was measured

At the usual text size, in points. Colours are light / dark.

| Control | UIKit on iOS 27.3 |
|---|---|
| Button | 28, 34⅓ and 50⅓ high; with an icon alone 40⅓ × 28, 47 × 34⅓, 63 × 50⅓, and a circle in glass |
| Switch | 63 × 28, knob 37 × 24, 2 in from the edge; the knob crosses on a spring in about 350 ms |
| Slider | 34 high, track 6, knob 37 × 24 |
| Stepper | 93 × 32, a line 1 × 24 between the halves |
| Segmented control | 32 high, text of 13 at every text size |
| Page control | 25⅔ high, dots 7⅔ wide every 17⅔ |
| Progress bar, activity indicator | 4 high; 20 and 37 wide, 16 pictures in 0.8 s |
| Text field, search field | 34 high with a radius of 5; 44 high, a capsule of glass |
| Badge | 18⅓ high, text of 12 |
| Wheel | 216 high, rows of 32, the band 34 high and 9 in from the sides; the chosen row 23.5, the others 21 at 45 % |
| Compact date and time | capsules 34⅓ and 36 high, 4 apart |
| Calendar | 330 × 393, a day's circle 44; a month of five weeks spreads over the height of six |
| Opened calendar | 320 × 332, radius 28, over its capsule by 11 |
| Menu | 250 wide, rows of 42, radius 34, a separator every 21, titles 28 in, or 43 beside check marks and 64 beside icons |
| Alert | 320 wide, radius 34, buttons 48 high and 8 apart; it shrinks from 1.2 to 1 as it fades in, in about 350 ms; black at 20 % / 48 % behind it. Where it doesn't fit, what it asks scrolls and its answers scroll by themselves. The answers keep about what they take at the usual text size, and no more than half of it. On a phone on its side with the keyboard up it is 170 high, 4 from the edge and from the keyboard, with less space around its text, and the field with the focus is scrolled into view |

### What differs from UIKit

The last column is the mean difference between UIKit's picture and ours over the control, out of 255, in light at the usual text size. Text alone, drawn by another rasterizer, makes 1 to 3 of it.

| Control | How it differs, and why | Difference |
|---|---|---:|
| Buttons | A destructive button is red outside a menu too. Glass has a slightly darker outline in light mode | 0.4 to 6.7; 10.8 for a small glass one |
| Switch, slider, stepper | None seen at rest | 0.2 to 1.9 |
| Segmented control, page control | Segments aren't rounded to whole points | 0 to 2.4; 7 with five segments |
| Progress bar, activity indicator | None seen; the ring is caught at another turn | 0.2 to 0.6; 6.7 to 8.6 for the ring |
| Text fields | The placeholder is darker, so that it can be read. A password shows the framework's dots | 1 to 4.6 |
| Text area | A placeholder, which UIKit's has none of | 6.7 |
| Search field | None seen | 1 to 7.4 |
| Wheels | It stops within 2 s, where UIKit's creeps along its last row | 0.8 to 3.4 |
| Dates | The date is written by .NET's cultures, not Apple's. No empty space under an inline calendar with a time. The names of the days shrink together where the widest would come nearer than 3 points to the next; UIKit's touch at the largest text | 1 to 6.1 |
| Menus | A submenu opens over its item with a row to go back, as a finger lifts and not as it rests there. In a menu that is open already, a finger that comes down on one item and slides to another chooses neither. No lift of the view under a context menu | 0.2 to 1.4 |
| Alert | A destructive title is a red that can be read on glass | 3 to 7; 23 with a field, for the keyboard in UIKit's picture |
| Action sheet by its button | It opens under the button, without an arrow, and the button isn't dimmed. UIKit's opens beside it | 4.1 |

**Corners.** With the text around them, corners hardly move these numbers, so the corners alone were compared too, in squares as wide as their radius. A text field's went from 0.96, when they were parts of circles, to 0.57; an opened calendar's from 3.9 to 3.2, and from 2.5 to 2.3 in dark; an alert's, moved to where UIKit's stands, from 3.0 to 2.1, and from 1.8 to 1.6. A menu's and a popover's stay at 2 to 8, which is the glass, its shadow and the words near by. Capsules draw the same pixels either way.

The numbers are for the ordinary text sizes. At the accessibility sizes menus were 4 to 9 and an alert 8 to 27, by where each line falls: UIKit hyphenates a word too long for its line and gives a button wider sides, and the skin does neither.

An alert's number is mostly its place: the comparison runs on a desktop, which has no safe area, so ours stands a little lower than on a phone. A calendar's is its many numbers, each a fraction of a point off. A lens under a finger, an open submenu, a menu's highlight, a context menu's preview and a tooltip can't be shown by public API without a touch, so the skin's were drawn from what the system looks like in use, and not compared.

> **Decisions for the iPhone and iPad skin**
> - *Chosen: letters spaced as San Francisco's own table says.* The framework doesn't read a font's tracking table (`trak`), so "Button" at 17 points was 2.6 points wider than UIKit's. The skin sets the spacing with the size, from what Core Text adds at each size, on Apple's systems only.
> - *Chosen: more contrast than UIKit's where its own can't be read.* With Increase Contrast, UIKit leaves white on a light blue in dark mode (2.2:1) and a tinted button's title at 3.5:1. The skin takes UIKit's stronger colours, then makes the title black, or moves it on towards the text's colour, until it reads at 4.5:1. A badge's number and an alert's red title do the same.
> - *Chosen: a destructive button is red.* `UIButton`'s destructive role changes nothing one can see outside a menu or an alert. An app that says a button destroys something means it to look so.
> - *Chosen: no SF Symbols.* Apple's licence allows them in apps for Apple's systems only, and the skin runs everywhere the framework does. It draws the few signs its controls need, a chevron, a check mark, a magnifying glass, as strokes of its own, and an app gives its icons as an `SvgDocument`. An app for the iPhone alone can still show a symbol: it is a picture that UIKit makes.
> - *Chosen: disabled controls mix their colours.* `Opacity` fades each box by itself, so a half-faded knob showed the track through it. A disabled control's colours are worked out against what is under them.
> - *Chosen: a wheel that comes to rest sooner than UIKit's.* A scroll view of UIKit's slows exponentially. A wheel that did so crept along its last row for two seconds before its value changed, which UIKit hides by reporting early. Ours slows by the fourth power of the time left, goes as far, and is still at 2 seconds.
> - *Chosen: the value of a wheel changes at rest.* A signal that changed with each row passed would run an app's work dozens of times in a flick, and a month's length would change the days while they turn.
> - *Chosen: a slider takes a press on its track.* UIKit's moves only by its knob. The headless slider moves to where the finger lifts, unless the page scrolled, and the skin keeps it.
> - *Chosen: a context menu opens by the finger.* UIKit lifts a picture of the view and lays the menu beside it. The skin has the menu alone, with the same impact under the finger. An app on an iPhone can have UIKit's own with [`NativeContextMenu`](ios.md#long-press-menus).
> - *Chosen: no arrow on a popover.* UIKit's glass flows into its arrow in one shape, which a panel and a triangle don't make.
> - *Chosen: a list without `Fills` and `Empty` options.* `Ios.List` has no box and no size of its own, and takes `list.Empty(…)` as a child.
> - *Chosen: a pop-up button is a button to VoiceOver.* The headless select's trigger is a combo box, for which AccessKit gives iOS no trait, so nothing said it could be pressed.
> - *Fixed, in the framework: a window with a select in it had no accessibility tree.* The adapter asked a node's role whether it edits text. A select's trigger has a combo box's role and no text, so building the tree threw, on every platform. It asks the node now, and the mirror tests give each control of this skin to the adapter.
> - *Left out:* a colour well, whose sheet of colours is a screen of its own.

### Screens: lists, bars, tabs, sheets

What an iPhone app is made of around its controls. [Post](../running.md#phone), a mail app with nothing real in it, has all of it in one place, on a phone and in the Playground.

```csharp
Ios.Tabs(new(chosen, [
    new(() => "Inbox", inbox, () => Ios.NavigationStack(new ScreenStack<Place>(path, screen => screen.Value is Reading r ? Read(r.Letter) : Inbox()))) { Badge = () => $"{unread.Value}" },
    new(() => "Settings", gears, Settings),
]) { Search = new(query, Results), Sidebar = true });

Node Inbox() => Div().SizeFull().Children(
    Ios.Page(new() { Title = () => "Inbox", Large = true, Refresh = Fetch, Trailing = () => [Ios.BarButton("New", () => writing.Value = true, pencil)] },
        () => Ios.List(IosListStyle.Plain, () => Ios.Section(() => letters.Value, letter => Ios.SwipeActions(
            Ios.Row(letter.From, letter.Subject, accessory: IosAccessory.Chevron).OnClick(_ => path.Push(new Reading(letter))),
            () => [new("Delete", () => Delete(letter)) { Destructive = true }])))),
    Ios.Sheet(writing, Write, new() { Detents = [IosDetent.Medium, IosDetent.Large] }));
```

- **Lists.** `Ios.List` takes sections in UIKit's four styles: inset grouped, grouped, plain and sidebar. `Ios.Section` has a header, a footer and rows, fixed or from a list the app holds. `Ios.Row` has a title, a second line, a value, an icon or a picture, a control, a chevron or a check mark, and an information button. At the accessibility sizes a value goes under its title. For any length, `Ios.List` takes a headless `ListBox` and one height for all its rows, and makes those in view.
- **Swipes.** `Ios.SwipeActions` puts actions at a row's end, at its start, or both. A finger opens them with UIKit's resistance, and all the way does the first, with a tap under the finger as it gets there. A press anywhere else closes them. VoiceOver has them as the row's actions, and a right click or a long press as a menu. A mouse doesn't drag rows.
- **Editing.** A section with `editing` shows a minus and lines to drag by. The minus opens the row's own actions, as UIKit's does. A dragged row stays under the finger while the list around it changes, and held near the edge of its page it scrolls it. With VoiceOver a row moves up and down by two actions.
- **A page and its bar.** `Ios.Page` is content that scrolls under the bars. `IosBar` says what the bar has: a title, small or large, a second line, buttons at both ends, a search field under the title or at the bottom, a toolbar, and what fetches. In `Ios.NavigationStack` one bar stays while the screens move, and what is in it goes from the one page's to the other's with the finger. Buttons stand on glass, each on its own or several in a `BarGroup`. `BarDone` is the main one, in the app's tint, and `BarClose` leaves the page.
- **Keys.** ⌘Return presses `BarDone`; Return alone ends a field and sends nothing. ⌘R fetches. Escape is for what lies in front. In a search it clears the words, and in an empty one it ends the search and nothing else. Otherwise it closes a menu or a sidebar, goes back a page, and in a sheet's or a cover's first page presses `BarClose`. Without one it closes the sheet, and never a cover. Tab and a screen reader meet a page's bar before the page, though the bar is drawn over it. From a search Tab passes by its Cancel button where that goes with the focus.
- **Buttons that come and go.** A bar's button can be pressed, and is read, once more than half of it is seen. Until then its place keeps the press, so nothing under the bar takes it. One that takes another's place, as Done does Edit's, takes its focus too.
- **Tabs.** `Ios.Tabs` floats at the bottom of a phone. A finger slides over it and chooses where it lets go. Search stands apart and turns the bar into a field. As a page scrolls on, the bar shrinks to the chosen tab. In a window of 600 × 500 points or more it is at the top, in the navigation bar's row, and may open as a sidebar: over the page, or beside it from 1,000 points. A sidebar over the page takes the focus along, and nothing under it can be reached. What the page opens all the same, an alert or a sheet, lies over both and works, and the sidebar is still there after it. One beside the page closes as an iPad is turned upright, so that it doesn't come to lie over what a person is at, and is back when the iPad is turned back. UIKit does both. An iPad's search field stands in the same row, beside the first page's buttons, and leaves the row to a page that is pushed. A tab is built when it is first chosen and keeps its place and its path. Pressing it again goes to its first page, and then to the top.
- **Sheets.** `Ios.Sheet` is a [`Drawer`](components.md#behaviour) with UIKit's detents, sizes and springs. `Locked` keeps one with unsaved work open: it gives way under the finger, comes back and calls `OnLocked`, where the app asks. On an iPad it is a form in the middle. `Ios.FullScreenCover` leaves only by its own buttons. When Tab, a screen reader or the app comes to something under the edge of a sheet that isn't whole, the sheet rises to the detent that shows it. A sheet's spring is the skin's own, so it [says where it goes](tools.md): its buttons are outlined for a screen reader where they will be from its first frame. A tap beside a sheet closes it only once it has come up, as before that it may be meant for a button on its way.
- **Pull to refresh.** `IosBar.Refresh` is a function that ends when the new content is there. ⌘R and an action of VoiceOver's on the title call it too.
- **Nothing is laid out while things move.** A page's scrolling, a large title that gives way to the small one, a swipe back, a row's swipe, a sheet between its detents and a bar that shrinks are transforms, opacities and clips. A sheet's content is laid out once, at the largest size it has. The tests hold each to no layout and no allocation.

![Post on the iPhone skin: the inbox, a row swiped aside, a letter's menu, a sheet at half its height, and the tabs shrunk in dark](../assets/ios-screens.png)

#### What was measured of screens

On an iPhone of 402 × 874 points at the usual text size. Colours and an iPad's sizes are in the source.

| Piece | UIKit on iOS 27.3 |
|---|---|
| Row | 52 high, 68⅓ with a second line. Text 20 in from its group, 44 after an icon. A separator from the text to 20 before the end |
| Group | 16 from the sides, 20 in a page of 600 points or more; continuous corners of about 26 |
| Swipe actions | 10 apart. In a row of 60 or more a circle of 50 with the word under it, 60 × the room left where that is less; in a lower one a capsule with the word beside the picture, 4 in from the row and at most 50 high. The words are 13 at every text size up to the first accessibility one, then 15. They open on a spring that never overshoots, ω ≈ 14 |
| Editing | The minus sign and the lines grow with the text up to XXXL, then by about 0.6 of it: 1.92 times at AX5 |
| Navigation bar | 54 high, glass 44 high and 16 from the sides, 12 between groups. It grows with the text up to 21 points, no further. A press between its buttons does nothing; one beside the glass of a toolbar or a tab bar goes to the page |
| Large title | 34 bold in a zone of 52, or 71⅓ with a second line. It goes with the page; at the zone's end the small one rises 15 and fades in |
| Edge under the bar | The page blurred under a veil of its own colour, and a line of ⅓ |
| Toolbar, search at the bottom | 48 high, 28 from the bottom and the sides |
| Tab bar | 62 high, 21 from the bottom and sides, a tab 94 × 54. Search is a circle of 62 beside it. Text doesn't grow |
| Sheet | Below the largest detent it stands 8 from the sides and the bottom, its content scaled by 0.96. Medium is 451 high. Corners 38 above and 54 below, continuous |
| Form on an iPad | 580 × 660 in the middle; 20 from the bottom with smaller detents |
| Refresh | A zone of 60, the spinner 30 wide in eight spokes. It fades in from 10 points of pull to 100 |

#### Where screens differ from UIKit

Mean differences as [above](#what-differs-from-uikit), light and dark at the usual size.

| Piece | How it differs, and why | Difference |
|---|---|---:|
| Rows | Icons are ours, not SF Symbols. A sidebar's row with a value is 44 high, not 52 | 1.1 to 5 |
| Rows swiped aside | UIKit's picture was taken while its spring still moved. From the second accessibility size on UIKit has capsules up to 92 wide; ours stay circles | 3.1 to 3.3; 9.3 at AX3 |
| Navigation bar | Large titles don't shrink or stretch in either. A disabled word in the bar can still be read; UIKit's nearly can't | 0.2 to 2.6 |
| Toolbar, search | None seen | 0.4 to 0.6; 1.6 at AX3 |
| Tab bar | Icons | 0.5 to 1.1 |
| Sheets | At partial detents UIKit's is glass; ours is a blur under a veil, as the controls in it may be glass. UIKit's also has a faint shadow and a rim of a hair's breadth | 0.1 to 0.9; 1.8 to 3.2 in dark |
| Refresh | None seen | 0.4 to 0.5 |

What only a finger shows wasn't compared: how far a pull has to go before it fetches (100 points here) and the haptic with it, a tab bar's shrinking (after 20 points on, back after 8), and a finger that slides over tabs.

> **Decisions for screens**
> - *Chosen: what UIKit was seen to do over what was asked for.* On iOS 27.3 a large title neither shrinks nor stretches with the page, and the page behind a sheet is neither scaled nor moved, only dimmed. So neither happens here.
> - *Chosen: one bar over the stack.* Each page registers what it has, and the bar shows the front's and the one's behind, weighed by `Cover`. *Rejected: a bar in each page*, which would slide with it.
> - *Chosen: a sheet is laid out once, at its largest.* Laying it out at each height would run the page's layout on every frame of a drag. So a page in a sheet scrolls only at the largest detent, and what is at its bottom is out of sight below that.
> - *Chosen: a destructive action runs once its row is out.* The list would otherwise close the gap under a row still moving. An action that keeps its row runs at once.
> - *Chosen: a list that changes under a dragged row leaves the row where the finger has it.* Rows that come or go move the place it would land, not the row. *Rejected: moving it with its neighbours*, which takes it from under the finger.
> - *Chosen: a row that stands open takes the first tap*, wherever it lands, to close. One pushed shut by a finger is shut, and takes none.
> - *Chosen: with Increase Contrast the chosen tab's word stands out from its pill by 4.5 to 1.* The pill is as UIKit's: 0.6 of black on dark glass, 0.09 on light. In light mode UIKit's blue has 4 to 1 there, so ours is a little darker.
> - *Chosen: a tab that is chosen for the first time is built then.* UIKit does so too. The others keep their nodes, hidden.
> - *Chosen: words of its own.* VoiceOver's names for what the skin adds (“Back”, “Move Up”) are in `IosStrings`, for an app to translate.
> - *Left out:* a split view, whose three columns collapse into one stack. `ScreenStack` shows one path in one place, so columns need a path cut in three and screens that move between stacks alive. Also the menu of screens that holding the back button opens, a tap on the status bar that scrolls to the top, sections in a list of any length, and swiping a row with a trackpad's two fingers.
