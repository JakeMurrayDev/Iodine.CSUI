# Workaround audit

Where Fathom works around the framework, repeats it, or does by hand what it should do. The audit changed no code.

**How it was checked.** Fathom and the framework were read at `b2950004`, which has the fixes of [PR 104](https://github.com/JakeMurrayDev/Iodine.CSUI/pull/104). Findings marked *Tested* were also tried in throwaway test windows, without a GPU, on a Mac with .NET 10. Nothing was tried in a real window or with a screen reader.

## 1. Executive summary

| Classification | Findings |
| --- | ---: |
| `already supported — discoverability gap` | 18 |
| `already supported — bug/unexpected behavior` | 2 |
| `genuinely missing primitive` | 16 |
| **Total** | **36** |

Fathom was written on 2026-12-23 and has had only mechanical edits since. For 8 of the 18 discoverability gaps (1.1, 1.3, 2.1, 2.3, 3.6, 3.7, 4.1 and 4.11) the framework's answer came later, most of it in PR 104. The other 10 could have been avoided on the day.

**The three changes that would help most:**

1. **Put the newer API in the user guide, by task.** Half the findings are things the framework already does. Much of that is described only in `docs/design` or in XML comments, and some of it nowhere ([section 3](#3-doc-and-skill-gaps)).
2. **Give lists and tables a context menu of their own.** It would act on the row pressed and build its items from actions, with each title, shortcut and enabled state coming from the action. This settles 1.4 and 2.1 to 2.4, which every desktop app with a list will meet.
3. **Let an alert take the value it is about.** `Mac.Alert(Signal<T?> about, …)` would open while there is a value, keep the last one while it closes, and clear it when dismissed. This settles 2.5 and 2.6.

## 2. Findings

### Focus and keyboard

#### 1.1 The search field is focused a tick late
- **Where:** [RepositoryView.cs:166-170](Views/RepositoryView.cs#L166-L170)
- **What the app wrote:** `After(TimeSpan.Zero, () => _search.FocusFirst())`, after showing the page the field is on.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** `_search.Focus()` in the same handler. A node focused while hidden keeps focus if it is about to show, and a skin's field passes focus to the control inside it ([`StandsFor`](../../src/Iodine.CSUI/Nodes/NodeExtensions.StandsFor.cs#L26)). *Tested.*
- **Suggested fix:** Document it in the guide's focus section. Tracker defers focus the same way ([Inbox.cs:145](../Iodine.CSUI.Tracker/Inbox.cs#L145)).

#### 1.2 ⌘C is bound by hand
- **Where:** [RepositoryView.cs:61](Views/RepositoryView.cs#L61)
- **What the app wrote:** `.Bind("secondary-c", new Edit.Copy())`, so that a diff can be copied.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** None needed. [`LineSelection`](../../src/Iodine.CSUI/Text/LineSelection.cs#L54) and `.Selectable()` text take ⌘C themselves. *Tested with a keymap that doesn't bind it.*
- **Suggested fix:** Say in `LineSelection`'s summary which keys it takes, and put it in the guide.

#### 1.3 Whether a command can run is written several times
- **Where:** [App.cs:134](App.cs#L134), [App.cs:152-158](App.cs#L152-L158), [ChangesView.cs:17-20](Views/ChangesView.cs#L17-L20), [Changes.cs:119-126](Model/Changes.cs#L119-L126), [Changes.cs:143-148](Model/Changes.cs#L143-L148)
- **What the app wrote:** The same condition as `.Enabled(…)` on the menu bar's item, as `Enabled` on the context menu's, and as a guard in the command.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** [`OnAction<T>(handler, when)`](../../src/Iodine.CSUI/Input/Actions.cs#L617). `NativeMenuItem.For` is off while no handler takes the action. *Tested with `CanDispatch`.*
- **Suggested fix:** Show `when` in the guide's menu section, and say there that `.Enabled` is for items without an action.

#### 1.4 Shortcuts are typed again for the context menus
- **Where:** [ChangesView.cs:17-20](Views/ChangesView.cs#L17-L20), [HistoryView.cs:48](Views/HistoryView.cs#L48), repeating [RepositoryView.cs:57-60](Views/RepositoryView.cs#L57-L60)
- **What the app wrote:** `"secondary-shift-s"` and others, once in the keymap and once as the menu item's text. Nothing keeps the two in step.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None in the Mac skin. [`Mac.MenuItem`](../../src/Iodine.CSUI.Skins.Mac/Mac.Menus.cs#L56) takes a string that is only shown. `Keymap.BindingFor(action)` finds the binding, and [`Win.ToolTip`](../../src/Iodine.CSUI.Skins.Windows/Win.Popups.cs#L35) already takes an action.
- **Suggested fix:** Add `Mac.MenuItem(menu, title, action)`, which shows the binding, dispatches the action and follows its enabled state. Do the same for `Mac.Tooltip`.

### Overlays, alerts and context menus

#### 2.1 The row under the pointer is worked out from geometry
- **Where:** [Look.cs:108-125](Views/Look.cs#L108-L125), used at [ChangesView.cs:39](Views/ChangesView.cs#L39), [HistoryView.cs:47](Views/HistoryView.cs#L47) and [HistoryView.cs:174](Views/HistoryView.cs#L174)
- **What the app wrote:** `PointsAtRows`, which turns the pointer's position into a row using the skin's padding (6) and row height (24) as constants, and a cast to `VirtualList<T>`.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** [`SelectableList.TryGetPressed(out key, out node)`](../../src/Iodine.CSUI/Collections/SelectableList.cs#L858) in the same handler gives the row's key, for any button. *Tested on `Mac.List` and `Mac.Table`.* [`NativeContextMenu`](../../src/Iodine.CSUI/Input/ContextMenus.cs#L30) on a row's content also builds its menu for that row. *Tested.*
- **Suggested fix:** Its XML comment mentions only a double press. Add the secondary press, and document it with lists.

#### 2.2 A secondary press selects the row by hand
- **Where:** [FileList.cs:45-53](Model/FileList.cs#L45-L53), [History.cs:203-211](Model/History.cs#L203-L211)
- **What the app wrote:** Two `PointAt` methods that select the pressed row unless it is already selected, so that the menu acts on it.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None. A selectable list ignores every button but the left, and a context menu knows nothing of rows.
- **Suggested fix:** Add a menu to lists and tables, such as `menu: key => items`. It would select or mark the row pressed, and open on the focused row from the keyboard.

#### 2.3 A small menu system over `ContextMenu`
- **Where:** [Look.cs:8-13](Views/Look.cs#L8-L13), [Look.cs:96-106](Views/Look.cs#L96-L106)
- **What the app wrote:** `MenuAction` and `Look.Menu`: a collection keyed by title, a dispatcher that looks the title up again, and `null` for a separator.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** `NativeContextMenu(() => new NativeMenu("", NativeMenuItem.For(…), NativeMenuItem.Run(…), NativeMenuItem.Separator()))`. It is drawn by the system, leaves shortcuts out, and does nothing on Linux.
- **Suggested fix:** Point to it from the guide's context menu section and the Mac skin's page. Let the skins' drawn menus take the same list of items.

#### 2.4 `Mac.ContextMenu` puts its area in a box
- **Where:** [Look.cs:104-105](Views/Look.cs#L104-L105)
- **What the app wrote:** A wrapper around the area with `.Flex1().MinH(0).FlexCol()`, and `.Flex1().MinH(0)` again on what comes back, so that a list still fills its pane.
- **Classification:** `already supported — bug/unexpected behavior`
- **Native alternative:** [`Mac.ContextMenu`](../../src/Iodine.CSUI.Skins.Mac/Mac.Menus.cs#L43), once it returns the area itself. *Tested:* in a column with 190 points to fill, an area with `Flex1()` comes out 0 high. In `Mac.Popover` it is 190.
- **Suggested fix:** Return the area with [`FollowedBy`](../../src/Iodine.CSUI/Popups/NodeExtensions.Popups.cs#L26), as PR 104 did for `Mac.Tooltip` and `Mac.Popover`. The Windows, Linux and iOS skins box the area in the same way.

#### 2.5 An alert's message is kept in a second signal while it closes
- **Where:** [RepositoryView.cs:74-85](Views/RepositoryView.cs#L74-L85), [RepositoryView.cs:114](Views/RepositoryView.cs#L114)
- **What the app wrote:** A `said` signal and an effect that copies the problem into it, so the alert doesn't go blank as it fades.
- **Classification:** `already supported — bug/unexpected behavior`
- **Native alternative:** [`Mac.Alert(open, title, () => message, …)`](../../src/Iodine.CSUI.Skins.Mac/Mac.Popups.cs#L71), whose summary says the message "is worked out as it opens". *Tested:* it is read again while the alert closes.
- **Suggested fix:** Hold the message from the moment the alert starts to close, as `ShowFollowing` does with its value.

#### 2.6 Alerts run on flags beside the value they are about
- **Where:** [RepositoryView.cs:86-92](Views/RepositoryView.cs#L86-L92), [RepositoryView.cs:115-119](Views/RepositoryView.cs#L115-L119), [Changes.cs:34-38](Model/Changes.cs#L34-L38), [Changes.cs:118-141](Model/Changes.cs#L118-L141)
- **What the app wrote:** An effect that clears the problem once its flag goes off. For discarding, an `Asking` flag beside a plain `Discarding` list.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None. An alert opens from a `Signal<bool>` only.
- **Suggested fix:** Add `Mac.Alert(Signal<T?> about, title, message: T => …, buttons)`. A confirmation that can be awaited would serve commands as well.

### Scrolling, layout and diff panes

#### 3.1 The width of the longest line is guessed
- **Where:** [DiffView.cs:23-25](Views/DiffView.cs#L23-L25), [DiffView.cs:130](Views/DiffView.cs#L130)
- **What the app wrote:** `CodeSize * 0.62f` as the width of a character, for the `MinW` of every row.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None for a width known ahead. A list with `.OverflowScroll()` is as wide as the widest row laid out so far, which is enough where a scrollbar that changes as you scroll is acceptable. *Tested:* a character is 7.225 points wide and the guess is 7.44, so 1,000 columns come out 215 points too wide.
- **Suggested fix:** Add a length counted in characters of the node's own font, as CSS has `ch`. It is worked out at layout, so it can't go stale, which is why [the design notes](../../docs/design/layout.md) reject a public way to measure a string. Those notes now give Fathom's guess as the example to follow.

#### 3.2 The diff goes back to the top through an event
- **Where:** [DiffModel.cs:41-42](Model/DiffModel.cs#L41-L42), [DiffModel.cs:101](Model/DiffModel.cs#L101), [DiffView.cs:28-31](Views/DiffView.cs#L28-L31)
- **What the app wrote:** `event Action? Replaced`, with a handler that sets `ScrollOffset` and an `OnCleanup` to take it off again.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** An effect that reads the document's signal and calls [`ScrollToIndex(0, ScrollAlign.Start)`](../../src/Iodine.CSUI/Collections/VirtualList.cs#L728). *Tested:* more rows of the same document leave the place alone.
- **Suggested fix:** Document that a list keeps its offset even when every item is another one (*tested*). Consider `.StartsOverWith(() => document)`.

#### 3.3 The list is scrolled a tick late
- **Where:** [History.cs:277-283](Model/History.cs#L277-L283)
- **What the app wrote:** `After(TimeSpan.Zero, () => Table.Layout?.ScrollToIndex(…))`, once the search is cleared and all rows are back.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** The same call directly. `ScrollToIndex` is carried out in the next frame, with the rows that frame has. *Tested with rows set in the same handler.*
- **Suggested fix:** The guide promises this for `ScrollToEnd` only. Say it of `ScrollToIndex` too.

#### 3.4 `Mac.List` and `Mac.Table` are stripped to fill a pane
- **Where:** [ChangesView.cs:38](Views/ChangesView.cs#L38), [HistoryView.cs:46](Views/HistoryView.cs#L46), [HistoryView.cs:173](Views/HistoryView.cs#L173), [WelcomeView.cs:21](Views/WelcomeView.cs#L21)
- **What the app wrote:** `.Flex1().W(Length.Auto).H(Length.Auto).MinH(0).Rounded(0).Border(0)`, in whole or in part, on each.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None. [`Mac.List`](../../src/Iodine.CSUI.Skins.Mac/Mac.Lists.cs#L177) is always 220 × 200 with a border and round corners.
- **Suggested fix:** Add a style for a list that is its pane, as AppKit has with and without a bezel: no size, border or corners of its own.

#### 3.5 Each list has its own "nothing here"
- **Where:** [Look.cs:88-90](Views/Look.cs#L88-L90), [ChangesView.cs:46](Views/ChangesView.cs#L46), [HistoryView.cs:50](Views/HistoryView.cs#L50), [DiffView.cs:36](Views/DiffView.cs#L36)
- **What the app wrote:** An absolute overlay centred over the list, hidden by hand while there are rows.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None in the skin. The headless [`ListBox.Empty(node)`](../../src/Iodine.Headless.CSUI/ListBox.cs#L167) hides the node by itself, but the headless `Table` has no such part, and `Mac.List` and `Mac.Table` have no place for one.
- **Suggested fix:** Add `empty: Func<Node>` to both, and `Empty` to the headless table.

#### 3.6 Text is told three ways to end in "…"
- **Where:** [Look.cs:86](Views/Look.cs#L86), [RepositoryView.cs:133](Views/RepositoryView.cs#L133), [HistoryView.cs:83](Views/HistoryView.cs#L83), [HistoryView.cs:109](Views/HistoryView.cs#L109)
- **What the app wrote:** `.NoWrap().Truncate().MinW(0)`, or part of it.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** [`Truncate()`](../../src/Iodine.CSUI.Core/Styled.cs#L1222) alone. *Tested: the same box.*
- **Suggested fix:** None to the API. An analyzer could flag `NoWrap()` and `MinW(0)` beside `Truncate()`.

#### 3.7 A split view's limit of 2,000 stands for "none"
- **Where:** [ChangesView.cs:21](Views/ChangesView.cs#L21), [HistoryView.cs:26](Views/HistoryView.cs#L26)
- **What the app wrote:** `most: 2000`. The pane can then be dragged until the other one has no room.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** `leastOther` of [`Mac.SplitView`](../../src/Iodine.CSUI.Skins.Mac/Mac.Windows.cs#L26), the least the other pane keeps.
- **Suggested fix:** Make `most` optional, and give `leastOther` a default above 0.

#### 3.8 Room for the title bar is a number
- **Where:** [RepositoryView.cs:110](Views/RepositoryView.cs#L110), [WelcomeView.cs:16](Views/WelcomeView.cs#L16)
- **What the app wrote:** An empty `Div().H(52).WindowDrag()` over the sidebar to match the toolbar, and `Pt(46)` on the welcome window.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None in the Mac skin. [`WindowControls`](../../src/Iodine.CSUI.Core/PlatformWindow.Options.cs#L296) says where the window's buttons are, and Windows has `Win.TitleBar`.
- **Suggested fix:** Add `Mac.TitleBar(window, …)`, or a sidebar that leaves room for the window's buttons and drags the window there.

#### 3.9 A layout is cast to ask which rows show
- **Where:** [History.cs:147](Model/History.cs#L147)
- **What the app wrote:** `Table.Layout is VirtualList<int> list ? list.Rendered.End : 0`
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None on [`IListLayout`](../../src/Iodine.CSUI/Collections/VirtualList.cs#L324), which is what `Table.Layout` returns. Only `VirtualList<T>` has `Rendered`.
- **Suggested fix:** Add `Rendered` to `IListLayout`.

### State and selection

#### 4.1 The chosen files are filtered out by hand
- **Where:** [FileList.cs:42-43](Model/FileList.cs#L42-L43), [FileList.cs:64](Model/FileList.cs#L64)
- **What the app wrote:** `_files.Value.Where(f => Selection.IsSelected(f.Path))`
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** [`ListCollection.Selected(selection)`](../../src/Iodine.CSUI/Collections/Collections.cs#L131): the selected items that are there, in the list's order, with a count.
- **Suggested fix:** Add it to the guide's page on collections and selection.

#### 4.2 The selection is repaired when its items go
- **Where:** [FileList.cs:55-72](Model/FileList.cs#L55-L72), [Changes.cs:54-64](Model/Changes.cs#L54-L64)
- **What the app wrote:** `Take`, which notes the place of the first file chosen, drops those that went, and chooses the one now in its place.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None for the selection. Focus does move to the neighbour, but the selection keeps the keys that went. *Tested.*
- **Suggested fix:** Add an option to the selectable list to select the item focus moves to, as a mail or file list does after a delete.

#### 4.3 A flag marks the app's own changes to a selection
- **Where:** [History.cs:27](Model/History.cs#L27), [History.cs:181-201](Model/History.cs#L181-L201), [History.cs:213-220](Model/History.cs#L213-L220). `ChangeReason.None` means the same at [FileList.cs:19-25](Model/FileList.cs#L19-L25) and [RepositoryView.cs:209-214](Views/RepositoryView.cs#L209-L214)
- **What the app wrote:** `_moving`, set around each change in `History`. The other two check for `None` instead.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** Make the change with `ChangeReason.ImperativeAction` and check `details.Reason` in `OnChange`, for all three.
- **Suggested fix:** [`None`](../../src/Iodine.CSUI/Popups/ChangeDetails.cs#L7) is documented as both a control's own press and the app's change. Keep it for one of them. Add `Replace(key)`, `Set(keys)` and `Clear()` without `ref ChangeDetails`, with `ImperativeAction` as the reason.

#### 4.4 The page is kept twice
- **Where:** [RepositoryView.cs:69-73](Views/RepositoryView.cs#L69-L73), [RepositoryView.cs:208-239](Views/RepositoryView.cs#L208-L239)
- **What the app wrote:** A `Page` signal and the sidebar's selection, with `Go` and `Mark` copying each to the other.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** Keep the selection alone, and read the page from it: `Selection.IsSelected("changes")` is tracked. Commands then select in the sidebar.
- **Suggested fix:** Add a sidebar example to the guide in which the selection is the page.

#### 4.5 Two lists clear each other's selection
- **Where:** [Changes.cs:14-15](Model/Changes.cs#L14-L15), [FileList.cs:12-26](Model/FileList.cs#L12-L26)
- **What the app wrote:** A callback in each list that empties the other when the person chooses.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** One `SelectionModel` for both lists, with keys such as `(staged, path)`. A press or ⌘A in one list clears the other. *Tested.* A ⌘-press adds across the two, which Fathom doesn't allow today.
- **Suggested fix:** Document that lists can share a selection.

#### 4.6 Each effect that follows a signal untracks its own body
- **Where:** [RepositoryView.cs:69-73](Views/RepositoryView.cs#L69-L73), [Changes.cs:46-52](Model/Changes.cs#L46-L52), [History.cs:86-103](Model/History.cs#L86-L103)
- **What the app wrote:** `Effect(() => { var x = source.Value; Untrack(() => Act(x)); })`, five times.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None. `Reactive.Bind(target, compute, apply)` has the right shape, but what `apply` reads is tracked too. *Tested.*
- **Suggested fix:** Add `Watch(source, action)` to `UI`, which tracks only the source.

#### 4.7 Signals are read only to be depended on
- **Where:** [HistoryView.cs:63-70](Views/HistoryView.cs#L63-L70) with [History.cs:80](Model/History.cs#L80), [DiffView.cs:80-92](Views/DiffView.cs#L80-L92)
- **What the app wrote:** `_ = workspace.State.Value`, because `Names` is a plain property, and a `++version` in a memo's value so that it always counts as changed.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** `Names` as a `Memo` of the state. For a buffer changed in place, a signal with `Mutate` or `Notify`.
- **Suggested fix:** Add "don't touch a signal to depend on it" to the guide's page on signals, with both cases.

#### 4.8 `Untrack` in event handlers
- **Where:** [DiffView.cs:60](Views/DiffView.cs#L60), [DiffView.cs:127](Views/DiffView.cs#L127), [RepositoryView.cs:106](Views/RepositoryView.cs#L106), [HistoryView.cs:47](Views/HistoryView.cs#L47), and the commands at [Changes.cs:66-72](Model/Changes.cs#L66-L72)
- **What the app wrote:** `Untrack(() => …)` around reads in clicks, actions and what they call.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** Read `.Value`. The guide says handlers don't track.
- **Suggested fix:** An analyzer that flags `Untrack` directly in a handler's lambda.

#### 4.9 Loading the chosen commit cancels and waits by hand
- **Where:** [History.cs:243-268](Model/History.cs#L243-L268)
- **What the app wrote:** A `TaskHandle` to cancel, a delay of 40 ms, a check for the same commit, and a signal for the result.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** [`Resource(source, fetch)`](../../src/Iodine.CSUI/Reactivity/Timing.cs#L864). A newer load cancels the last, so a delay at the start of `fetch` makes a held arrow key read one commit. *Tested.*
- **Suggested fix:** Add that delay to the guide's section on resources. The word "debounce" is nowhere in it.

#### 4.10 Progress from a background thread is thinned by hand
- **Where:** [Progress.cs:3-31](Model/Progress.cs#L3-L31), used at [DiffModel.cs:66-72](Model/DiffModel.cs#L66-L72), [History.cs:127-133](Model/History.cs#L127-L133) and [History.cs:296-302](Model/History.cs#L296-L302)
- **What the app wrote:** A class with interlocked fields that keeps one message under way and tells only the newest number. Each use checks for cancellation itself.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None. `Dispatcher.Post` queues every call, and a `Resource` has no partial results.
- **Suggested fix:** Add `AsyncContext.Progress<T>(Action<T>)`, which tells the newest value at most once a pass and nothing after a cancel.

#### 4.11 Null is checked in every binding of a pane
- **Where:** [HistoryView.cs:155-163](Views/HistoryView.cs#L155-L163), [HistoryView.cs:178-183](Views/HistoryView.cs#L178-L183), [WelcomeView.cs:20](Views/WelcomeView.cs#L20)
- **What the app wrote:** `.Hidden(() => x is null)` with `x?.…` and `x is { } d ? … : ""` inside.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** [`Show(() => x, x => …)`](../../src/Iodine.CSUI/Nodes/NodeExtensions.cs#L261), or [`ShowFollowing`](../../src/Iodine.CSUI/Nodes/NodeExtensions.cs#L297), which builds the pane once.
- **Suggested fix:** Show both in the guide beside `Show(when, …)`.

#### 4.12 Five icons in each sidebar row, four of them hidden
- **Where:** [RepositoryView.cs:194-201](Views/RepositoryView.cs#L194-L201)
- **What the app wrote:** One `Svg` for each kind of place, with `.Hidden(() => row.Item.Kind != kind)`.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None. [`Svg`](../../src/Iodine.CSUI/Nodes/Drawing.cs#L979) takes a fixed drawing, while `Image` takes a function. The Windows skin works around this as well, with [a list of one item](../../src/Iodine.CSUI.Skins.Windows/Win.Windows.cs#L84).
- **Suggested fix:** Add `Svg(Func<SvgDocument?>)`, and `icon:` to `Mac.Sidebar`, as `Win.NavigationPane` has.

#### 4.13 Every line of code has 24 text parts
- **Where:** [DiffView.cs:93-106](Views/DiffView.cs#L93-L106), [DiffModel.cs:157-158](Model/DiffModel.cs#L157-L158)
- **What the app wrote:** 24 `Text` nodes in each row, each bound to one run of colour or to nothing. Any more colours on a line share the last one.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None for text that is only read. `TextFormatting` has coloured runs, but for rich text editors.
- **Suggested fix:** Let `TextBuilder` take a colour with what is appended, such as `b.Append(span, color)`, so one bound text has any number of runs.

### Accessibility and the platform

#### 5.1 "Show in Finder" starts a process
- **Where:** [App.cs:166-176](App.cs#L166-L176), called at [App.cs:81](App.cs#L81) and [ChangesView.cs:44](Views/ChangesView.cs#L44)
- **What the app wrote:** `Process.Start("/usr/bin/open", "-R", path)`, on macOS alone.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None.
- **Suggested fix:** Add `Platform.Reveal(path)` and `Platform.OpenUrl(uri)`, on every platform.

#### 5.2 Windows are wired up and tracked by hand
- **Where:** [App.cs:75-102](App.cs#L75-L102), [App.cs:16](App.cs#L16), [App.cs:114](App.cs#L114)
- **What the app wrote:** Handlers that pass `Input` to `Dispatch` and `Frame` to `Draw`, a list of open windows, a search for the active one, and a `Dispose` posted on closing.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None for the wiring or the list. The template and the Purser, Flotilla and Tracker samples repeat the wiring, and the last two the posted `Dispose`. That `Dispose` isn't needed: a closed window lets go of what it holds ([design notes](../../docs/design/shell.md)).
- **Suggested fix:** Add `SignalWindow.Open(options, app)`, which wires a window and disposes of its content as it closes, and `Platform.Windows` and `Platform.ActiveWindow`.

#### 5.3 "Open Recent" is fixed when a window opens
- **Where:** [App.cs:128-133](App.cs#L128-L133)
- **What the app wrote:** A submenu made once from the folders known then. A window already open doesn't list what is opened after it.
- **Classification:** `genuinely missing primitive`
- **Native alternative:** None for the submenu. Setting `SignalWindow.MenuBar` again from an effect would bring it up to date.
- **Suggested fix:** Add `NativeMenuItem.Of(Func<NativeMenu>)`, made as it opens, as `NativeContextMenu` already takes.

#### 5.4 The diff's role is set by hand
- **Where:** [DiffView.cs:35](Views/DiffView.cs#L35)
- **What the app wrote:** `.Role(Role.Group)` beside `.Label("Diff")`.
- **Classification:** `already supported — discoverability gap`
- **Native alternative:** `.Label("Diff")` alone. The view is then a focusable group of that name. *Tested.*
- **Suggested fix:** Say which role it has in `LineSelection.Root`'s documentation.

## 3. Doc and skill gaps

The places where someone, or an LLM, with only the public docs would miss the framework's answer again. "The guide" is `site/content`.

| Looking for | What the docs say now | What to add |
| --- | --- | --- |
| A context menu on a row (2.1 to 2.4) | `TryGetPressed` is in no doc but its XML comment. The guide's "Context menus" doesn't mention rows or `NativeContextMenu`, which is on another page | A recipe under both lists and context menus |
| Mac window parts (3.4, 3.7, 3.8) | The Mac skin's page leaves `SplitView`, `Sidebar` and `Toolbar` out of its table. They are only in `docs/design/skins.md` | A section on a window's parts, as the Linux skin's page has |
| Selecting across lines, for a diff or a log (1.2, 5.4) | `LineSelection` is only in `docs/design/text.md` | A section on the guide's text page, with its keys and role |
| Focusing what is about to show (1.1) | The guide says a node that is hidden loses focus. That one about to show can take it is only in `docs/design/text-input.md` | One sentence beside the first |
| Scrolling in the handler that changes the rows (3.2, 3.3) | `lists.html` promises it for `ScrollToEnd` only | The same for `ScrollToIndex`, and that new items keep the old offset |
| Long lines (3.1) | `docs/design/layout.md` offers Fathom's diff, and so its guessed width, as the model | Take the reference out until there is a better way |
| The selected items (4.1) | `ListCollection.Selected` is only in `docs/design/building-blocks.md` | An example on the guide's page on building blocks |
| Who changed a selection (4.3) | The guide names `Reason` but lists no reasons. `ImperativeAction` is in no doc but its XML comment | A short table: the person, the app, the first value |
| A value that may be null (4.11) | `ShowFollowing` is only in `docs/design/architecture.md` | An example beside `Show` |
| Debounce, and only the latest result (4.9) | The section on resources covers overtaken loads, but not waiting first | The word "debounce" and a five-line example |
| A command's enabled state (1.3) | `when` is on the page on text and input. The menu section doesn't link to it | The link, and an example with a menu item |

**One page would cover most of this:** "If you are about to write…", a list of the workaround on one side and the API on the other. `After(TimeSpan.Zero, …)`, `Untrack` in a handler, an `event Action` on a model and `.Hidden(() => x is null)` are its first rows. An LLM finds its own first idea there, where it wouldn't know which API to search for.

## 4. Noticed on the way

Not workarounds, and not counted above.

- **⌃-click may not open context menus on a Mac.** In a test window with macOS conventions, a left press with Control opens neither the drawn menu nor the native one. The framework also never sets SDL's option to treat it as a right click. It needs a try in a real window.
- **Hunks and lines can't be staged from the keyboard with a shortcut.** "Stage Hunk" and "Stage Selected Lines" have no action, key or menu item, and every hunk's button has the same name ([DiffView.cs:53-65](Views/DiffView.cs#L53-L65), [DiffView.cs:122-128](Views/DiffView.cs#L122-L128)). That is Fathom's to fix.

**`justified app-level logic`**, where it was a close call:

- `RowKeys` and `RowList` key 300,000 rows by number, through the interface meant for it.
- Headings in the sidebar are refused in `OnChange`. Disabling them instead would stop them from opening (*tested*).
- `FolderWatcher`, re-finding a commit in a new log, tabs drawn as spaces, and the graph's drawing are about git, not the framework.
- The pages are kept with `Hidden` so that they keep their place, as the guide advises.
- The P/Invokes in `Measure.cs` serve only `--measure`.
