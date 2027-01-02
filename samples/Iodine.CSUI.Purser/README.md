# Purser

A household's money in the Windows skin, made to find what an app still had to build for itself: a ledger of two years to search, sort, edit in place and change many of at once, with its details beside it.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Purser
```

`--dark` opens it in dark mode. The transactions are made up as it starts, and nothing is saved but what you export.

## Try

- **Ctrl+1** to **Ctrl+4** go to a page, which is as you left it. **Ctrl+F** searches the ledger from any of them. On a Mac the keys are ⌘.
- **Ctrl+N** enters a transaction from anywhere, and focus goes back to where it was.
- **Double-click a category, a memo or an amount**, or press **F2**, to edit it in the table. **Tab** goes on to the next.
- **Choose several rows** by their boxes, or with Ctrl and Shift, to categorize, export or delete them together.
- **Ctrl+Z** and **Ctrl+Y** (⇧⌘Z on a Mac) undo and redo any of it, as the message in the corner does.
- **Split it**, beside the table, parts a transaction between categories.

[Every key and flag](../../docs/running.md#purser).

## The code

| Where | What |
| --- | --- |
| [Model](Model) | The transactions and their undo history, the rules, and what filters and sorts them |
| [Views](Views) | The four pages, the details beside the ledger, and the form for a new transaction |
| [PurserApp.cs](PurserApp.cs) | The window: its pages, shortcuts and messages |

[The workaround audit](WORKAROUND_AUDIT.md) lists the 35 things the first version had to work around, and what in the framework now does each. Its tests are in [PurserTests](../../tests/Iodine.CSUI.Tests/Samples/PurserTests.cs).
