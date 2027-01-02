# Fathom

A Git client in the Mac skin, made to find the framework's limits: histories of any length, diffs of any length, and a working copy that changes while you look.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Fathom -- --demo
```

`--demo` opens a repository of 20,000 commits, making it the first time. Give a folder instead to open a repository of yours. Fathom needs `git` 2.31 or later on the path.

It stages, commits and throws changes away. It doesn't push, pull, merge or rebase.

## Try

- **⌘2** shows the history with its graph, and **⌘F** searches it.
- **⌘1** shows what is staged and what isn't. Double-click a file to move it to the other list.
- **Drag over lines of a diff** to stage those alone with **⌘⇧L**, or to copy them with **⌘C**.
- **⌘⏎** commits what is staged. **⌘⌫** throws a file's changes away, after asking.

[Every key and flag](../../docs/running.md#fathom), with `--make`, `--measure`, `--smoke` and `--soak`.

## The code

| Where | What |
| --- | --- |
| [Git](Git) | Running git and reading what it writes: the commits, the graph's lanes, diffs and their colouring |
| [Model](Model) | What a window holds: the history and its search, the diff shown, the changes, and the folder's watcher |
| [Views](Views) | The history, the changes, the diff and the welcome window |
| [App.cs](App.cs) | The windows, and the repositories opened lately |
| [Measure.cs](Measure.cs), [Checks.cs](Checks.cs), [Soak.cs](Soak.cs) | `--measure`, `--smoke` and `--soak` |

The commits and diffs are read on background threads, and show from the first ones while the rest are read.

[What it measured](../../docs/performance/fathom.md) has the limits set beforehand and which of them held. [The workaround audit](WORKAROUND_AUDIT.md) has what its first version worked around, and what the framework does instead now. Its tests check [the window](../../tests/Iodine.CSUI.Tests/Samples/FathomTests.cs) and [the reading of git](../../tests/Iodine.CSUI.Tests/Samples/FathomGitTests.cs).
