# Tracker

The reference app: an issue tracker over 100,000 issues, built the way an app outside this repository would be. It has an inbox, drafts, a board and issues in windows of their own.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Tracker
```

What you save is kept in your local app data, under `Iodine Tracker`. `--data DIR` keeps it elsewhere.

## Try

- **Pick several issues** with **Shift** and **⌘**, rename one in place with **F2**, and copy them out with **⌘C**.
- **Change an issue, then sort or filter.** The change is a draft and stays until you save it with **⌘S** or put it back.
- **⌘⇧O** opens an issue in its own window, on the same draft.
- **⌘2** shows the board, whose cards drag between columns.
- **⌘N** opens a new issue, whose title is checked against the store as you type.

[Every key and flag](../../docs/running.md#tracker), with the app's own checks `--smoke` and `--soak`.

## The code

| Where | What |
| --- | --- |
| [IssueStore.cs](IssueStore.cs) | The issues: made from a seed, then every saved change replayed from a journal |
| [Drafts.cs](Drafts.cs) | What has been changed and not saved, kept apart from whatever shows it |
| [TrackerApp.cs](TrackerApp.cs) | The window, its actions and keys |
| [Inbox.cs](Inbox.cs), [Board.cs](Board.cs), [IssueEditor.cs](IssueEditor.cs), [NewIssue.cs](NewIssue.cs) | The views |
| [Look.cs](Look.cs) | The parts every view is built with |
| [Checks.cs](Checks.cs) | `--smoke` and `--soak` |

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/TrackerTests.cs) drive it with simulated input.
