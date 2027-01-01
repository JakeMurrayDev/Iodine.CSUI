# Workaround audit

Purser is a personal finance app in the Windows skin, built from public API alone. No framework source was changed. This lists every place where it writes something the framework could have given it, every surprise, and every raw event it listens to.

**How it was checked.** On a Mac, in test windows set to Windows's conventions, by 30 tests ([PurserTests.cs](../../tests/Iodine.CSUI.Tests/Samples/PurserTests.cs)) and by looking at pictures in light, dark, a small window and text at 225 %. The app was also opened in a real window on macOS. It has **not** been run on Windows, or with a screen reader.

**Reasons** are the three asked for: `genuinely missing primitive`, `bug/unexpected behavior`, `unclear docs/API`.

## What to fix first

1. **[A hidden node keeps keyboard focus](#21-a-hidden-node-keeps-keyboard-focus).** After a change of page, what is typed still goes into a field nobody can see. Any app with tabs can lose or change data this way.
2. **[Controls inside a selectable row don't work](#14-a-check-box-in-a-selectable-row).** A press on one selects the row, and a text field there can't be clicked into. Every editable table meets this.
3. **[The Windows skin's fields and `Form` don't meet](#18-the-skins-fields-in-a-form).** They show no sign of an error, and a combo box's error never reaches assistive technology.
4. **The Windows skin has no [calendar or date picker](#11-calendar-and-date-range), no [toast](#110-toasts), and [no say over a table's header](#12-the-ledgers-table).**
5. **[A text box keeps a dark border after focus leaves](#29-a-text-box-keeps-a-dark-border).** It shows in every form.

No workaround was needed for stacking, focus going into and back from dialogs and flyouts, popups staying with their button in a scrolled pane, form validation itself, sorting, virtual rows, the toolbar's and lists' arrow keys, or keyboard shortcuts. There is no z-index, no remembered last-focused element, no timer or deferred focus, and no global listener in the app.

## 1. Custom helpers, wrappers and state sync

### 1.1 Calendar and date range

- **Where:** [Views/MonthGrid.cs:12](Views/MonthGrid.cs#L12), [Views/DateFields.cs:28](Views/DateFields.cs#L28)
- **What I wrote instead:** a month grid on `SelectableList`, with its own `IListLayout` so the arrows, Page Up and Page Down move by day, week and month. Over it, a single-day field and a range field with presets.
- **Why:** `genuinely missing primitive`. Only the iPhone skin has dates. [limitations.md](../../docs/limitations.md) says the Windows skin has no calendar.
- **Suggested fix:** a headless `Calendar` and `DateRange`, then `Win.CalendarDatePicker`. Until then, a ready `IListLayout` for a grid of a fixed number of columns.

### 1.2 The ledger's table

- **Where:** [Views/LedgerPage.cs:195](Views/LedgerPage.cs#L195), [Views/HoldingsPage.cs:26](Views/HoldingsPage.cs#L26)
- **What I wrote instead:** the ledger is the headless `Table` with its header, rows and look drawn by the app. Holdings uses `Win.Table`, where titles of number columns stand at the start and the numbers at the end, inside a sideways scroll view of the app's own.
- **Why:** `genuinely missing primitive`. [`WinColumn`](../../src/Iodine.CSUI.Skins.Windows/WinColumn.cs#L12) takes a title as text, and nothing for alignment or for hiding a column. So there is no "select all" box, no aligned numbers and no dropping of columns in a narrow window. Its columns grow with the person's text size, but the table neither scrolls nor shrinks, so the last columns are cut off.
- **Suggested fix:** give `WinColumn` and `WinRowColumn` a header that is a node, an `Align` and a `Hidden`, and let the table scroll sideways.

### 1.3 A check box that shows a computed value

- **Where:** [Views/Look.cs:25](Views/Look.cs#L25), used for rows, "select all" and tags
- **What I wrote instead:** a check box drawn by hand, with the role and checked state set by the app.
- **Why:** `genuinely missing primitive`. [`Win.CheckBox`](../../src/Iodine.CSUI.Skins.Windows/Win.Toggles.cs#L16) and [`HL.Checkbox`](../../src/Iodine.Headless.CSUI/Checkbox.cs#L38) hold a `Signal<bool>`. A box that mirrors a selection would need a second copy of it, kept in step.
- **Suggested fix:** an overload taking `Func<bool?>` and an `onChange`.

### 1.4 A check box in a selectable row

- **Where:** [Views/LedgerPage.cs:25](Views/LedgerPage.cs#L25), [Views/LedgerPage.cs:276](Views/LedgerPage.cs#L276)
- **What I wrote instead:** a flag set as the box is pressed, and an `OnChange` on the selection that refuses the row's own change while it is set.
- **Why:** `bug/unexpected behavior`. A press on a control inside a row also selects that row and drops the others ([`SelectableList`](../../src/Iodine.CSUI/Collections/SelectableList.cs#L621)), and nothing turns that off.
- **Suggested fix:** leave a press alone when a control inside the row takes it, or add `node.KeepsSelection()`. A `Table.SelectionBox(row)` part would remove 1.3 and 1.4 together.

### 1.5 Editing a cell in place

- **Where:** [Views/CellEditor.cs:25](Views/CellEditor.cs#L25)
- **What I wrote instead:** a `Popup` laid over the cell, holding a one-field `Form`. Enter keeps, Escape leaves, going elsewhere keeps what is valid.
- **Why:** `genuinely missing primitive`. A text field placed in the row can't be clicked into, since the row takes focus, and the list also hears the field's Enter and Escape.
- **Suggested fix:** an editable cell in `Table`: an editor node, a commit that can refuse, and F2, Enter and Escape. Failing that, a documented recipe.

### 1.6 Closing the editor when its row scrolls away

- **Where:** [Views/CellEditor.cs:81](Views/CellEditor.cs#L81)
- **What I wrote instead:** an `Effect` that saves and closes as `Placement.AnchorHidden` turns true.
- **Why:** `genuinely missing primitive`. Rows are reused, so a popup left open would soon stand on another transaction.
- **Suggested fix:** `Popup.ClosesWhenAnchorHidden`.

### 1.7 The selected rows that still show

- **Where:** [Views/LedgerPage.cs:44](Views/LedgerPage.cs#L44)
- **What I wrote instead:** a memo of the selected keys that are in the filtered list. The bar, its count and every bulk action read it.
- **Why:** `genuinely missing primitive`. `SelectionModel` keeps the keys of rows that were filtered out or deleted, so its own `Count` would offer to delete rows nobody sees.
- **Suggested fix:** `selection.In(collection)`, read as a signal, and a line in the docs about filtered rows.

### 1.8 The skin's fields in a form

- **Where:** [Views/Look.cs:58](Views/Look.cs#L58), [Views/Look.cs:51](Views/Look.cs#L51)
- **What I wrote instead:** a helper that finds the focusable field inside what the skin returns and gives that to `FormField.Control`, and a red outline for invalid fields.
- **Why:** `bug/unexpected behavior`. `Win.ComboBox`, `EditableComboBox` and `AutoSuggestBox` return a box around the field. Handed to a form, the box is marked invalid and tied to the error text, while the field that has focus says nothing to a screen reader. Also, none of the skin's fields draws an invalid state.
- **Suggested fix:** pass the form's states and description on to the inner field, and draw `NodeStates.Invalid` in the skin. A test over every `Win` field in a `FormField` would catch both.

### 1.9 The quick-entry dialog

- **Where:** [Views/QuickEntryDialog.cs:36](Views/QuickEntryDialog.cs#L36)
- **What I wrote instead:** the headless `Dialog` with a look drawn by the app.
- **Why:** `genuinely missing primitive`. Every button of [`Win.ContentDialog`](../../src/Iodine.CSUI.Skins.Windows/Win.Popups.cs#L81) closes it, so a form that fails validation would be gone. The skin's popup surface and opening motion are internal, so a dialog of the app's own can't match.
- **Suggested fix:** let `WinDialogButton` refuse to close, as WinUI's `args.Cancel` does, or take a `Form`. Make the popup surface public.

### 1.10 Toasts

- **Where:** [Views/Toaster.cs:10](Views/Toaster.cs#L10), [PurserApp.cs:201](PurserApp.cs#L201)
- **What I wrote instead:** a look for the headless `Toasts`. The action button is hidden by hand when there is no action, and the export returns a file name only so that it can be followed.
- **Why:** `genuinely missing primitive`. The skin has `InfoBar` but nothing that floats. Two smaller surprises: [`Toasts.Action`](../../src/Iodine.Headless.CSUI/Toast.cs#L1483) hides its own button without an action but not one the app gives it, and [`Toasts.Promise`](../../src/Iodine.Headless.CSUI/Toast.cs#L543) takes no plain `Task`.
- **Suggested fix:** `Win.Toasts(toasts)`, hide a given button too, and add a `Task` overload.

### 1.11 The pages' tabs

- **Where:** [PurserApp.cs:116](PurserApp.cs#L116)
- **What I wrote instead:** the headless `Tabs` with tabs drawn to look like the skin's.
- **Why:** `genuinely missing primitive`. [`Win.SelectorBar`](../../src/Iodine.CSUI.Skins.Windows/Win.Lists.cs#L33) with pages gives a page no height to fill, so a table can't scroll inside it, and leaves no room beside the tabs for a button.
- **Suggested fix:** let its pages fill, and return the bar and the page separately or take content for the bar's end.

### 1.12 Splitter between panes

- **Where:** [Views/Look.cs:76](Views/Look.cs#L76)
- **What I wrote instead:** a strip with `OnPan`, arrow keys and a slider's role. [Bridge](../Iodine.CSUI.Bridge/BridgeApp.cs) has nearly the same code.
- **Why:** `genuinely missing primitive`.
- **Suggested fix:** a headless `Splitter` that binds a width, with limits, keys, right-to-left and a hit area wider than it looks.

### 1.13 Undo and redo

- **Where:** [Model/Book.cs:67](Model/Book.cs#L67)
- **What I wrote instead:** two stacks of changes, reached by the framework's `Edit.Undo` and `Edit.Redo` actions.
- **Why:** `genuinely missing primitive`. Text fields undo their own typing. Nothing covers an app's data.
- **Suggested fix:** probably none beyond a recipe: the actions and keys fitted well, and the history itself is the app's.

### 1.14 A draft for the notes

- **Where:** [Views/Inspector.cs:53](Views/Inspector.cs#L53)
- **What I wrote instead:** a draft `Signal<string>`, an `Effect` that refills it, and a save as focus leaves.
- **Why:** `genuinely missing primitive`. `Win.TextBox` binds only a `Signal<string>`, and a transaction is an immutable record. This is the one duplicated state in the app.
- **Suggested fix:** `TextBox(Func<string> value, Action<string> commit)`, which keeps the draft itself and commits on blur or Enter.

### 1.15 A flyout that opens on a chosen item

- **Where:** [Views/DateFields.cs:62](Views/DateFields.cs#L62)
- **What I wrote instead:** a flyout on the headless `Popover`.
- **Why:** `genuinely missing primitive`. [`Win.Flyout`](../../src/Iodine.CSUI.Skins.Windows/Win.Popups.cs#L38) sets only the side, which is the top unless told otherwise. Focus went to "Previous month" rather than to today, and the flyout couldn't line up with its button's start.
- **Suggested fix:** `initialFocus` and `align` parameters.

### 1.16 Money

- **Where:** [Model/Money.cs:10](Model/Money.cs#L10)
- **What I wrote instead:** text fields with the app's own reading, checking and writing of amounts.
- **Why:** `genuinely missing primitive`. `NumberField` and `Win.NumberBox` hold a `double?`, which can't hold cents exactly.
- **Suggested fix:** a `decimal` number field.

### 1.17 Widths that follow the text size

- **Where:** [Views/Look.cs:69](Views/Look.cs#L69), [Views/LedgerPage.cs:214](Views/LedgerPage.cs#L214), [Views/FilterPane.cs:25](Views/FilterPane.cs#L25)
- **What I wrote instead:** a width multiplied by the person's text size, for every column, label and least width. The ledger also drops Memo and then Category as it narrows. One check box was renamed from "Without a category", which ran out of its pane.
- **Why:** `genuinely missing primitive`. That boxes don't grow, and that text in a row needs `MinW(0)` to wrap, is [documented](../../docs/limitations.md). But the label inside `Win.CheckBox` is out of the app's reach, so that one can't be put right.
- **Suggested fix:** a length in text units, such as `Length.Text(104)`, and `MinW(0)` on the labels inside the skin's check box.

### 1.18 At most eight payees suggested

- **Where:** [Views/QuickEntryDialog.cs:16](Views/QuickEntryDialog.cs#L16)
- **What I wrote instead:** the app filters the payees itself and offers the eight used most.
- **Why:** `bug/unexpected behavior`. The list under [`Win.AutoSuggestBox`](../../src/Iodine.CSUI.Skins.Windows/Win.Pickers.cs#L86) has no greatest height and doesn't scroll, so 24 payees ran past the window's edge. `EditableComboBox` is built by the same code.
- **Suggested fix:** cap the list at the room there is, and scroll.

### 1.19 Completing a category

- **Where:** [Model/Transaction.cs:73](Model/Transaction.cs#L73)
- **What I wrote instead:** the editor accepts the only category that starts with what was typed, so "Trans" and Enter gives Transport.
- **Why:** `bug/unexpected behavior`. `EditableComboBox` says of [`completes`](../../src/Iodine.CSUI.Skins.Windows/Win.Pickers.cs#L51) that "typing completes the text with the first item that starts with it". It doesn't: only moving to an item with the arrows does.
- **Suggested fix:** complete while typing, or correct the sentence.

## 2. Unclear names, missing examples and unexpected defaults

### 2.1 A hidden node keeps keyboard focus

- **Where:** [PurserApp.cs:102](PurserApp.cs#L102), [Views/Inspector.cs:135](Views/Inspector.cs#L135), [Views/Inspector.cs:170](Views/Inspector.cs#L170)
- **What I wrote instead:** focus is moved by hand to the new page's tab, and in the split editor to the first field and back to its button.
- **Why:** `bug/unexpected behavior`. With `.Hidden`, or `Tabs` with `keepMounted`, the focused field stays focused once it can't be seen. Typing goes on changing it, and it gets no blur, so "save as focus leaves" doesn't happen. The framework alone does the same, without this app.
- **Suggested fix:** when the focused node is hidden or removed, blur it and move focus to the nearest focusable place around it. A test should type after hiding.

### 2.2 Focus after a toolbar removes itself

- **Where:** [Views/LedgerPage.cs:170](Views/LedgerPage.cs#L170)
- **What I wrote instead:** after Delete or Clear, which take their own toolbar away, focus is given to the row in that place.
- **Why:** `unclear docs/API`. Otherwise focus falls to the page. It takes two calls: `FocusKey`, which despite its name moves the list's current row and not focus, then `RowOf(key).Focus()`. `RowOf` gives no node for a row scrolled out of sight, and focusing that throws. My first version crashed there.
- **Suggested fix:** rename `FocusKey` to `SetCurrent`, or add `list.Focus(key)`, which also waits for a virtual row.

### 2.3 Two pages in the layout for a frame

- **Where:** [PurserApp.cs:128](PurserApp.cs#L128)
- **What I wrote instead:** each page is also hidden by the app as the tab changes.
- **Why:** `bug/unexpected behavior`. `Tabs.Panel(keepMounted: true)` leaves the old page in the layout for one frame beside the new one, which was drawn below it and then jumped.
- **Suggested fix:** hide the old panel in the same batch that shows the new one, unless it has a closing transition.

### 2.4 When `SelectorBar` builds its pages

- **Where:** read while choosing 1.11
- **What I wrote instead:** nothing. The app builds its pages at once too.
- **Why:** `unclear docs/API`. [The remarks](../../src/Iodine.CSUI.Skins.Windows/Win.Lists.cs#L28) say "A page is built the first time it shows". All three of three were built at once.
- **Suggested fix:** build them lazily, or correct the remark.

### 2.5 Opening a popover over any node

- **Where:** [Views/CellEditor.cs:61](Views/CellEditor.cs#L61)
- **What I wrote instead:** the framework's `Popup`, with every cell registered by `AddTrigger` and opened by `Show(cell)`.
- **Why:** `unclear docs/API`. The headless `Popover.Show(node)` throws "Not a trigger of this popup" for a plain node, and making it a trigger opens the popover at a single click. That `Popup.AddTrigger` has no such click took reading the source.
- **Suggested fix:** `Popover.ShowAt(node)`, and an example of a popup opened by code.

### 2.6 A form's submit button answers Enter everywhere

- **Where:** [Views/Inspector.cs:154](Views/Inspector.cs#L154), [Views/RulesPage.cs:96](Views/RulesPage.cs#L96)
- **What I wrote instead:** plain buttons that call `RequestSubmit()`. `SubmitButton` is used only in the dialog.
- **Why:** `bug/unexpected behavior`. Outside a modal dialog, [`Form.SubmitButton`](../../src/Iodine.CSUI/Forms/Forms.cs#L325) makes its button the whole window's default: Enter in a field outside the form submitted it.
- **Suggested fix:** answer Enter only while focus is in the form.

### 2.7 Escape is used up by fields and lists

- **Where:** [PurserApp.cs:75](PurserApp.cs#L75), [PurserApp.cs:76](PurserApp.cs#L76)
- **What I wrote instead:** `escape` bound to an action in the cell editor and in the tags list, as bindings go before a control's own keys.
- **Why:** `bug/unexpected behavior`. A closed combo box clears its text on Escape, and a list of several clears its selection. In the cell editor that emptied the field, and in the tags flyout it dropped every tag picked and stayed open. In the quick-entry dialog, with text in Payee, closing takes three presses: that is left as it is.
- **Suggested fix:** inside a popup, let Escape close the popup first. `SelectableList.EscapeClears` exists, but neither `ListBox` nor `Win.ListView` passes it on.

### 2.8 Shift with a press after Ctrl

- **Where:** the ledger's rows
- **What I wrote instead:** nothing. It is left as the framework has it.
- **Why:** `bug/unexpected behavior`. Press row 1, Ctrl+press row 3, Shift+press row 5: rows 1, 3, 4 and 5 are selected. As I know File Explorer and WinUI, they select 3 to 5 alone there, and Ctrl+Shift adds. I had no PC to compare on.
- **Suggested fix:** compare on Windows, then make it part of the platform's conventions ([`SelectionModel.ExtendTo`](../../src/Iodine.CSUI/Collections/Selection.cs#L163)).

### 2.9 A text box keeps a dark border

- **Where:** every `Win.TextBox`
- **What I wrote instead:** nothing. It can be seen in the app.
- **Why:** `bug/unexpected behavior`. Once focus has come and gone, all four sides have the darker border meant for the bottom: its opacity goes from 6 % to 45 %. As focus changes, [`TextEditing`](../../src/Iodine.CSUI/Text/TextEditing.cs#L1399) writes its own border colour over the skin's.
- **Suggested fix:** don't write a border colour over one the app or skin has set. A test should compare a field before and after focus.

### 2.10 Names for combo boxes and switches

- **Where:** [Views/CellEditor.cs:113](Views/CellEditor.cs#L113), [Views/RulesPage.cs:36](Views/RulesPage.cs#L36)
- **What I wrote instead:** a visible header or a placeholder, and rule rows laid out around the switch's header.
- **Why:** `unclear docs/API`. `.Label("…")` on what `Win.ComboBox` or `Win.ToggleSwitch` returns names the box around the control, and the control stays nameless, with no warning.
- **Suggested fix:** a `label` parameter, or pass `.Label` on to the control. An analyzer could flag a control with neither.

### 2.11 `Length.Percent` takes a fraction

- **Where:** [Views/OverviewPage.cs:84](Views/OverviewPage.cs#L84)
- **What I wrote instead:** `0.7f`, and `WFull()` for the whole.
- **Why:** `unclear docs/API`. `Length.Percent(100)` compiles and is a hundred times the width.
- **Suggested fix:** rename it `Length.Fraction`, or an analyzer for constants over 1.

### 2.12 Tooltips

- **Where:** [Views/OverviewPage.cs:85](Views/OverviewPage.cs#L85), [PurserApp.cs:134](PurserApp.cs#L134)
- **What I wrote instead:** the chart makes a bar again when its amount changes, and gives the tooltip's wrapper its own `Flex1`. The shortcut "Ctrl+N" is written out.
- **Why:** `unclear docs/API`. [`Win.ToolTip`](../../src/Iodine.CSUI.Skins.Windows/Win.Popups.cs#L17) takes fixed text only, and puts the node in a new one, which drops its place in a flex row.
- **Suggested fix:** take `Func<string>`, add the tooltip without a wrapper, and add one that shows an action's shortcut from the keymap.

### 2.13 Binding an inset

- **Where:** [Views/OverviewPage.cs:72](Views/OverviewPage.cs#L72)
- **What I wrote instead:** a bound `Transform`, to move the chart's mark up as its text grows.
- **Why:** `unclear docs/API`. `W`, `H` and `MinW` take a function, and `Top` takes only a number.
- **Suggested fix:** the same overloads for the insets.

### 2.14 The currency symbol

- **Where:** [Views/FilterPane.cs:14](Views/FilterPane.cs#L14)
- **What I wrote instead:** `Currency = "$"` written out.
- **Why:** `unclear docs/API`. This repository builds with invariant globalization, where the symbol would be "¤".
- **Suggested fix:** an example in `NumberFormat`'s documentation.

### 2.15 Back to the cell after editing it

- **Where:** [Views/CellEditor.cs:47](Views/CellEditor.cs#L47)
- **What I wrote instead:** focus goes back to the row. Someone who reached the cell by the arrow keys has to go along the row again.
- **Why:** `unclear docs/API`. I found no way to ask `Table` for the cell that had focus, or to give it back.
- **Suggested fix:** `Table.FocusCell(key, column)`.

### 2.16 Checking contrast behind a dialog

- **Where:** [PurserTests.cs](../../tests/Iodine.CSUI.Tests/Samples/PurserTests.cs), the last test
- **What I wrote instead:** the test sets a filter first, so that no disabled button is behind the dialog.
- **Why:** `bug/unexpected behavior`. `CheckContrast` lets disabled controls off, but behind a modal dialog it no longer knows that they are disabled, and blames "window".
- **Suggested fix:** leave out what a modal dialog covers, or keep its states.

## 3. Platform code and raw events

No platform or native code, and no window-wide listener. These are the node events the app handles itself.

| File and line | Event | What for | Why not the framework | Suggested fix |
|---|---|---|---|---|
| [Views/LedgerPage.cs:277](Views/LedgerPage.cs#L277), [Views/LedgerPage.cs:200](Views/LedgerPage.cs#L200) | `OnMouseDown` | tell a press on a check box from one on its row | `bug/unexpected behavior` (1.4) | as 1.4 |
| [Views/LedgerPage.cs:297](Views/LedgerPage.cs#L297) | `OnClick` with `ClickCount` | edit a cell on a double click | `genuinely missing primitive`: a row has an action, a cell hasn't | as 1.5 |
| [Views/LedgerPage.cs:303](Views/LedgerPage.cs#L303), [Views/LedgerPage.cs:269](Views/LedgerPage.cs#L269) | `OnKeyDown` | F2 and Enter edit a cell | `genuinely missing primitive` | as 1.5 |
| [Views/CellEditor.cs:117](Views/CellEditor.cs#L117) | `OnKeyDown` | Enter keeps the cell | `bug/unexpected behavior` (2.6): a form without a submit button doesn't hear Enter | as 2.6 |
| [Views/Look.cs:84](Views/Look.cs#L84), [Views/Look.cs:92](Views/Look.cs#L92) | `OnPan`, `OnKeyDown` | drag and nudge the splitter | `genuinely missing primitive` (1.12) | as 1.12 |
| [Views/Inspector.cs:59](Views/Inspector.cs#L59) | `OnFocus` | save the notes as focus leaves | `genuinely missing primitive` (1.14) | as 1.14 |
