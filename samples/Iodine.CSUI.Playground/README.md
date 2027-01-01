# Playground

Every feature of the framework, every headless component and every skin in one window, to try by hand. Each page has controls that change what it shows.

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground
```

Use `dotnet watch run` to have each saved edit rebuild the open page in place:

```bash
dotnet watch run --project samples/Iodine.CSUI.Playground
```

## Try

- **⌥1** to **⌥9** jump between pages, and **F6** takes focus to the toasts.
- **⌥⌘I** (Ctrl+Alt+I elsewhere) opens DevTools on the page that shows.
- `--table`, `--grid`, `--form`, `--gallery`, `--layout` and `--services` each open one example in a window of its own.
- `--check` visits every page with the pointer and Tab, and exits with 1 if anything threw.
- `--shots DIR` draws every page off screen into PNGs.

[The other flags](../../docs/running.md#playground) measure the event loop, change the text size and contrast, and compare the iPhone skin with UIKit.

## The code

| Where | What |
| --- | --- |
| [PlaygroundApp.cs](PlaygroundApp.cs) | The window, and the list of pages |
| [Pages](Pages) | The pages, most of them one file each |
| [Examples](Examples) | The examples that open on their own. The [benchmark](../../bench/Iodine.CSUI.Bench) compiles them too |
| [Kit.cs](Kit.cs) | The cards, buttons and controls the pages are made with |
| [Toaster.cs](Toaster.cs) | The stack of toasts |
| [Phone](Phone) | The iPhone skin's controls and Post, a made-up app for letters. [Phone](../Iodine.CSUI.Phone) compiles them too |
| [Standalone.cs](Standalone.cs) | The flags that open an example or measure something |

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/PlaygroundTests.cs) build it without a GPU.
