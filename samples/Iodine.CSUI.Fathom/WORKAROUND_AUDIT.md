# Workaround audit

Fathom is a Git client in the Mac skin, built from public API alone. An audit on 2027-01-02, at `b2950004`, found 36 places where it worked around the framework, repeated it, or did by hand what it should do. **Each is settled**: 18 were missing from the framework or wrong in it and have been added or fixed, and the other 18 it could do already, and the guide now says so. Fathom has none of them left. This says what each one was, what does the job now, and which test keeps it that way.

**How it was checked.** On a Mac, in test windows without a screen, by [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs) and the tests named below. Nobody has looked at the new version in a window for long, no screen reader has read it, and nothing here has been tried on Windows or Linux.

**What it was called** is in the audit's own words: `missing` for a genuinely missing primitive, `bug` for something supported that behaved unexpectedly, and `hard to find` for what the framework already did.

## 1. Findings

### Focus and keyboard

| # | What Fathom wrote | Why | What does it now | Kept by |
| --- | --- | --- | --- | --- |
| 1.1 | `After(TimeSpan.Zero, …)` to focus the search field once its page shows | `hard to find` | `Focus()` in the same handler. Used in [Views/RepositoryView.cs](Views/RepositoryView.cs#L148) | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L37) |
| 1.2 | ⌘C bound by hand, to copy from a diff | `hard to find` | [LineSelection](../../src/Iodine.CSUI/Text/LineSelection.cs#L59) and selectable text take it themselves | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L53) |
| 1.3 | Whether a command can run, written for the menu bar, the context menu and the command | `hard to find` | Once, as the condition of [OnAction](../../src/Iodine.CSUI/Input/Actions.cs#L617). Every menu reads it. Used in [Views/RepositoryView.cs](Views/RepositoryView.cs#L80) | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L84) |
| 1.4 | Shortcuts typed again for the context menus | `missing` | The items are made from the actions. The system's menus show no keys, and a menu the skin draws shows the keymap's: [Mac.MenuActionItem](../../src/Iodine.CSUI.Skins.Mac/Mac.Menus.cs#L125) and [Mac.Tooltip](../../src/Iodine.CSUI.Skins.Mac/Mac.Popups.cs#L28) | [SkinMenuTests](../../tests/Iodine.CSUI.Tests/Skins/SkinMenuTests.cs) |

### Overlays, alerts and context menus

| # | What Fathom wrote | Why | What does it now | Kept by |
| --- | --- | --- | --- | --- |
| 2.1 | The row under the pointer, worked out from the skin's padding and row height | `hard to find` | A list's [RowMenu](../../src/Iodine.CSUI/Collections/SelectableList.cs#L254) is given the row's key. Used in [Views/ChangesView.cs](Views/ChangesView.cs#L47) | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L490), [RowMenuTests](../../tests/Iodine.CSUI.Tests/Collections/RowMenuTests.cs) |
| 2.2 | Two methods that select the row a secondary press is on | `missing` | `RowMenu` selects it first, unless it is selected, and opens from the keyboard too | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L507), [RowMenuTests](../../tests/Iodine.CSUI.Tests/Collections/RowMenuTests.cs) |
| 2.3 | A record of menu actions, and a menu that looked them up by title | `hard to find` | A `NativeMenu`, which the system draws for `RowMenu` and the skins draw for [Mac.ContextMenu](../../src/Iodine.CSUI.Skins.Mac/Mac.Menus.cs#L85) | [SkinNativeMenuTests](../../tests/Iodine.CSUI.Tests/Skins/SkinNativeMenuTests.cs) |
| 2.4 | A box with a size around each context menu's area | `bug` | `ContextMenu` returns the area itself, in every skin | [SkinMenuTests](../../tests/Iodine.CSUI.Tests/Skins/SkinMenuTests.cs) |
| 2.5 | A second signal that kept an alert's message while it closed | `bug` | An alert keeps the words it had until it is gone | [SkinAlertTests](../../tests/Iodine.CSUI.Tests/Skins/SkinAlertTests.cs) |
| 2.6 | Flags beside the values the alerts were about, and effects that kept both in step | `missing` | [Mac.Alert](../../src/Iodine.CSUI.Skins.Mac/Mac.Popups.cs#L123) opens from the value, gives it to the button and clears it. Used in [Views/RepositoryView.cs](Views/RepositoryView.cs#L93) | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L449), [PopupSubjectTests](../../tests/Iodine.CSUI.Tests/Popups/PopupSubjectTests.cs) |

### Scrolling, layout and diff panes

| # | What Fathom wrote | Why | What does it now | Kept by |
| --- | --- | --- | --- | --- |
| 3.1 | A guess of 0.62 of the font size for the width of a character | `missing` | [Length.Characters](../../src/Iodine.CSUI.Core/Style.cs#L191), worked out from the font in use. Used in [Views/DiffView.cs](Views/DiffView.cs#L23) | [CharacterLengthTests](../../tests/Iodine.CSUI.Tests/Layout/CharacterLengthTests.cs) |
| 3.2 | An event on the model, by which the view went back to the top | `hard to find` | [StartsOverWith](../../src/Iodine.CSUI/Collections/VirtualList.cs#L827) says what the list shows. Used in [Views/DiffView.cs](Views/DiffView.cs#L24) | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L631), [StartOverTests](../../tests/Iodine.CSUI.Tests/Collections/StartOverTests.cs) |
| 3.3 | `After(TimeSpan.Zero, …)` to scroll to a row that was coming back | `hard to find` | `ScrollToIndex` in the same handler. Used in [Model/History.cs](Model/History.cs#L233) | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L110) |
| 3.4 | A list's size, border and corners taken off again, so that it fills its pane | `missing` | `Fills` in [MacListOptions](../../src/Iodine.CSUI.Skins.Mac/MacListOptions.cs#L26) | [SkinListTests](../../tests/Iodine.CSUI.Tests/Skins/SkinListTests.cs) |
| 3.5 | A text laid over each list, hidden by hand while it had rows | `missing` | `Empty` in the same options, and [Table.Empty](../../src/Iodine.Headless.CSUI/Table.cs#L247). The diff is no skin's list, and still hides its own | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L645), [SkinListTests](../../tests/Iodine.CSUI.Tests/Skins/SkinListTests.cs) |
| 3.6 | Three ways to cut text short with "…" | `hard to find` | `Truncate()` alone | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L414) |
| 3.7 | A greatest height of 2,000 that stood for none | `hard to find` | `null`, and [Mac.SplitView](../../src/Iodine.CSUI.Skins.Mac/Mac.Windows.cs#L29) keeps room for the other part unless told otherwise | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L702), [SplitterTests](../../tests/Iodine.CSUI.Tests/Skins/SplitterTests.cs) |
| 3.8 | Empty boxes where the window's buttons are | `missing` | [Mac.TitleBar](../../src/Iodine.CSUI.Skins.Mac/Mac.Windows.cs#L104). Used in [Views/RepositoryView.cs](Views/RepositoryView.cs#L89). The welcome window has no bar, and keeps its own space at the top | [WindowPartsTests](../../tests/Iodine.CSUI.Tests/Skins/WindowPartsTests.cs) |
| 3.9 | A cast, to ask a table's layout which rows show | `missing` | [Rendered](../../src/Iodine.CSUI/Collections/VirtualList.cs#L361) is on every list's layout. Used in [Model/History.cs](Model/History.cs#L147) | [StartOverTests](../../tests/Iodine.CSUI.Tests/Collections/StartOverTests.cs) |

### State and selection

| # | What Fathom wrote | Why | What does it now | Kept by |
| --- | --- | --- | --- | --- |
| 4.1 | The chosen files filtered out of all of them | `hard to find` | [ListCollection.Selected](../../src/Iodine.CSUI/Collections/Collections.cs#L131). Used in [Model/FileList.cs](Model/FileList.cs#L20) | [SelectedItemsTests](../../tests/Iodine.CSUI.Tests/Collections/SelectedItemsTests.cs) |
| 4.2 | The selection repaired as its files went | `missing` | [SelectOnRemoval](../../src/Iodine.CSUI/Collections/SelectableList.cs#L193). The app chooses only when a list is left empty, or has nothing chosen yet. Used in [Views/ChangesView.cs](Views/ChangesView.cs#L45) | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L524), [SelectOnRemovalTests](../../tests/Iodine.CSUI.Tests/Collections/SelectOnRemovalTests.cs), [RemovalPlaceTests](../../tests/Iodine.CSUI.Tests/Collections/RemovalPlaceTests.cs) |
| 4.3 | A flag around the app's own changes to a selection | `hard to find` | [Replace(key)](../../src/Iodine.CSUI/Collections/Selection.cs#L128) and the like say `ImperativeAction`, and `None` never stands for the app. Used in [Model/History.cs](Model/History.cs#L187) | [SelectionByAppTests](../../tests/Iodine.CSUI.Tests/Collections/SelectionByAppTests.cs) |
| 4.4 | The page kept in a signal and in the sidebar's selection | `hard to find` | In the selection alone. Used in [Model/Workspace.cs](Model/Workspace.cs#L56) | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L314) |
| 4.5 | A callback in each of two lists that emptied the other | `hard to find` | One `SelectionModel` for both. ⌘ with a press now adds files across the two lists, and a command takes those of its own. Used in [Model/Changes.cs](Model/Changes.cs#L31) | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L524), [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L262) |
| 4.6 | Effects that untracked their own bodies | `missing` | [Watch](../../src/Iodine.CSUI/Nodes/UI.cs#L114) follows its source alone. Used in [Model/History.cs](Model/History.cs#L104) | [WatchTests](../../tests/Iodine.CSUI.Tests/Reactivity/WatchTests.cs) |
| 4.7 | Signals read only to be depended on, and a version counted up in a memo | `hard to find` | A memo of the names, and a memo that gives the document with the line | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L722) |
| 4.8 | `Untrack` in event handlers | `hard to find` | Nothing: a handler tracks nothing | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L427) |
| 4.9 | The chosen commit loaded with a handle to cancel, a delay and a signal | `hard to find` | [Resource](../../src/Iodine.CSUI/Reactivity/Timing.cs#L1035) with a delay. Used in [Model/History.cs](Model/History.cs#L90) | [ResourceLoadTests](../../tests/Iodine.CSUI.Tests/Reactivity/ResourceLoadTests.cs) |
| 4.10 | A class that thinned out the progress of background work | `missing` | [Progress](../../src/Iodine.CSUI/Reactivity/AsyncContext.cs#L307), which tells the newest once a frame and nothing after a cancel. Used in [Model/DiffModel.cs](Model/DiffModel.cs#L63) | [ProgressTests](../../tests/Iodine.CSUI.Tests/Reactivity/ProgressTests.cs) |
| 4.11 | Null checked in every binding of a pane | `hard to find` | `ShowFollowing`. Used in [Views/HistoryView.cs](Views/HistoryView.cs#L172) | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L156) |
| 4.12 | Five icons in each row of the sidebar, four of them hidden | `missing` | `icon:` of `Mac.Sidebar`, over [Svg(() => …)](../../src/Iodine.CSUI/Nodes/Drawing.cs#L1013) | [BoundSvgTests](../../tests/Iodine.CSUI.Tests/Nodes/BoundSvgTests.cs) |
| 4.13 | 24 texts in each line of code | `missing` | One text, with a colour given to [Append](../../src/Iodine.CSUI/Text/TextBuilder.cs#L81). Used in [Views/DiffView.cs](Views/DiffView.cs#L88) | [ColoredTextTests](../../tests/Iodine.CSUI.Tests/Text/ColoredTextTests.cs), [CodeLinesTests](../../tests/Iodine.CSUI.Tests/Performance/CodeLinesTests.cs) |

### Accessibility and the platform

| # | What Fathom wrote | Why | What does it now | Kept by |
| --- | --- | --- | --- | --- |
| 5.1 | A process started to show a file in the Finder | `missing` | [Platform.Reveal](../../src/Iodine.CSUI.Core/Platform.Open.cs#L48), and `Platform.OpenUrl` for links. Used in [Views/ChangesView.cs](Views/ChangesView.cs#L52) | [PlatformOpenTests](../../tests/Iodine.CSUI.Tests/Windows/PlatformOpenTests.cs) |
| 5.2 | Each window wired up, listed and disposed of by hand | `missing` | [SignalWindow.Open](../../src/Iodine.CSUI/Windows/SignalWindow.cs#L557), `Platform.Windows` and `Platform.ActiveWindow`. Fathom still lists its own windows, to know which repository each shows. Used in [App.cs](App.cs#L77) | [OpenedWindowTests](../../tests/Iodine.CSUI.Tests/Windows/OpenedWindowTests.cs) |
| 5.3 | "Open Recent" fixed as a window opened | `missing` | [NativeMenuItem.Of](../../src/Iodine.CSUI/Popups/Menus.cs#L107) with a function, made each time it opens. Used in [App.cs](App.cs#L127) | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L658), [OpeningMenuTests](../../tests/Iodine.CSUI.Tests/Windows/OpeningMenuTests.cs) |
| 5.4 | The diff's role set by hand | `hard to find` | A named view that scrolls is a scroll view from the start. The audit was wrong to call it a group: it was one only until it was first laid out, and that is fixed | [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs#L53) |

## 2. Where the docs fell short

The audit listed eleven things that someone with only the public docs would have missed. The guide has each of them now, and [If you are about to write…](../../site/content/if-you-are-about-to-write.html) lists the workaround on one side and the API on the other. [GuideTests](../../tests/Iodine.CSUI.Tests/Samples/GuideTests.cs) runs its examples.

## 3. Found while taking them out

| # | What | What happens now | Kept by |
| --- | --- | --- | --- |
| 3.1 | In a window at its smallest, the sidebar could push the diff past the window's edge | The sidebar leaves the page what its panes need | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L702) |
| 3.2 | An index made by hand could name a file outside the repository, which "Show in Finder" and a drag would have followed. On Windows that could send the person's sign-in to another computer | Such a name is listed, but is neither shown in the Finder nor dragged out | [FathomGitTests](../../tests/Iodine.CSUI.Tests/Samples/FathomGitTests.cs#L101) |
| 3.3 | "Copy Path" over one of several files chosen copied the first one's | It copies the path of the file the menu is opened over | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L507) |
| 3.4 | Selected lines couldn't be staged from the keyboard, and every hunk's button had the same name | ⌘⇧L stages or unstages them, and is in the Repository menu. A hunk's button says its line | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L267) |
| 3.5 | A click with Control opened no context menu on a Mac | It is a right click there | [ControlClickTests](../../tests/Iodine.CSUI.Tests/Input/ControlClickTests.cs) |
| 3.6 | ⌘⇧S, ⌘⇧U and ⌘⌫ acted on the files chosen on the Changes page while the history was showing | They need that page to show, and are disabled in the menu until it does | [FathomTests](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs#L345) |

## 4. What it costs

Medians over 40 to 400 steps in a test window without a GPU, over the same repository of 3,000 commits, before and after:

| | Before | Now |
| --- | ---: | ---: |
| A frame at rest, under the pointer or scrolled | 0 B | 0 B |
| An arrow key held in the history | 1,920 B | 104 B |
| Shift with an arrow key, over several files | 6,200 B | 0 B |
| An arrow key held over the files, each press cancelling the diff being read for the one before | 9,566 B | 9,662 B |
| To the changes and back | 360 B | 288 B |
| A window's first frame | 746 KB | 701 KB |
| A click on a commit, until its diff shows | 1,023 KB | 1,021 KB |
| A letter typed in the search | 22,096 B | 22,184 B |

## 5. Left as it is

Close calls that are the app's own business:

- `RowKeys` and `RowList` key 300,000 rows by number, through the interface meant for it.
- Headings in the sidebar are refused in `OnChange`. Disabling them instead would stop them from opening.
- `FolderWatcher`, finding a commit again in a new log, tabs drawn as spaces, and the graph's drawing are about git, not the framework.
- The pages are kept with `Hidden` so that they keep their place, as the guide advises.
- The P/Invokes in `Measure.cs` serve only `--measure`.
