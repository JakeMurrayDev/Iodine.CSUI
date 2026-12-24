# Iodine.CSUI

A C# UI framework for desktop apps: drawn on the GPU, updated through fine-grained signals, compiled with Native AOT, and allocating nothing on the frames of steady interaction, such as hovering, scrolling and typing.

[![CI](https://github.com/JakeMurrayDev/Iodine.CSUI/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/JakeMurrayDev/Iodine.CSUI/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![.NET 10 and 11](https://img.shields.io/badge/.NET-10%20%7C%2011-512BD4)

> **Early and unreleased.** It runs on macOS, and has been gone through by hand once on a Windows PC. Its Linux code builds and passes its tests in CI but hasn't run on a real machine yet. Nothing is on nuget.org, and any commit can change the API.

![A board app in the dark theme, with a card being dragged between columns](docs/assets/services-signals.png)

## A counter

<!-- region: counter -->
```csharp
static Node Counter()
{
    var count = Signal(0);

    return Div().SizeFull().Flex().ItemsCenter().JustifyCenter().Gap(12)
        .Bg(t => t.Background).TextColor(t => t.Text).TextLg()
        .Child(Text(t => t.Append($"Clicked {count.Value} times")))
        .Child(Div().Px(14).Py(6).Rounded(6).Cursor(CursorStyle.Pointer)
            .Bg(t => t.Accent).TextColor(t => t.TextOnAccent)
            .Hover(s => s.Bg(t => t.AccentHover))
            .OnClick(_ => count.Value++)
            .Child(Text("Add one")));
}
```

`Counter` runs once and returns a tree of nodes. The text reads `count.Value`, so it follows the signal: a click rewrites those characters, nothing else is rebuilt or laid out, and nothing is allocated. The colours come from the theme and follow the system's light or dark mode.

This opens it in a window. With both in a `static class Program` and the usings first, it is the whole `Program.cs`. `[STAThread]` is for Windows, where drag and drop between apps and input methods need the UI thread in a single-threaded apartment, which statements at the top of a file can't ask for:

<!-- region: main -->
```csharp
[STAThread]
static void Main()
{
    var text = TextSystem.CreateDefault();
    using var window = new PlatformWindow("Counter", 480, 320, text);
    using var ui = SignalWindow.Mount(window, Counter);

    window.Input += e =>
    {
        // Esc quits, unless something in the UI took it.
        if (!ui.Dispatch(e) && e is KeyDownEvent { Key: Key.Escape })
        {
            window.Close();
        }
    };
    window.Frame += () => ui.Draw();
    window.Run();
}
```

## Install

You need the .NET 11 SDK and a Mac. Apps target `net10.0` or `net11.0`; the newer compiler is what matches input events with patterns, as above.

The packages aren't on nuget.org yet, so pack them from a clone into a folder, with the project template beside them (`--this-os` packs this Mac's native libraries alone):

```bash
git clone https://github.com/JakeMurrayDev/Iodine.CSUI.git
```

```bash
bash Iodine.CSUI/eng/pack.sh ~/iodine-packages --this-os
```

```bash
dotnet new install ~/iodine-packages/Iodine.CSUI.Templates.0.1.0-preview.1.nupkg
```

Then make an app from the template. It holds the counter above, a test that clicks it without a GPU, and a `NuGet.config` that lists the folder:

```bash
dotnet new iodine-app -n Counter --feed ~/iodine-packages
```

```bash
dotnet run -c Release --project Counter/src/Counter
```

The native libraries (SDL3, wgpu-native, HarfBuzz and AccessKit) come inside the packages. The app is set up for Native AOT, so publishing makes one executable:

```bash
dotnet publish Counter/src/Counter -c Release -r osx-arm64 -o out
```

An app can also reference `src/Iodine.CSUI/Iodine.CSUI.csproj` in the clone instead of the package, to pick up changes to the framework without packing. The guide's getting-started page (`site/content/getting-started.html`) goes through the template step by step.

## What's in it

- **Updates touch only what changed.** The UI is built once and patched in place. A changed signal re-runs only the bindings that read it, and a colour change edits last frame's GPU scene directly: selecting a row in a 1,000-row table takes under 0.01 ms of CPU, and the whole frame, with the GPU redrawing the window, about 1.4 ms ([the committed run](docs/performance/results.md)).
- **No garbage on steady interaction frames.** Hovering, scrolling, typing into a field, animating, dragging and switching themes allocate nothing: about 60 such frames are tests that fail on a single byte, on the CPU path and the GPU path, and a check in a real window with input posted from another thread holds the event loop and presenting to the same. Other frames do allocate. A field bound to a `Signal<string>` makes a string per edit, a popup or menu builds its content as it opens, a screen reader's update makes strings for the text it sends, text growing longer than anything it has been grows the stores it lives in, and building or removing UI allocates, a fraction of what a per-frame tree does ([what each costs](docs/design/components-costs.md)).
- **Native AOT.** No reflection and no code generated at run time. Playground publishes to an 8.5 MB executable on macOS arm64 plus four native libraries, and an idle window uses no CPU.
- **Layout.** Flexbox with wrapping, grids with named areas and subgrids, sticky boxes, and virtual lists of 100,000 rows.
- **Text.** HarfBuzz shaping, system font fallback, colour emoji, bidirectional text and Unicode 17 line breaking; text fields, text areas and rich text, with undo and input methods.
- **Drawing.** Gradients, rounded clips, shadows, images with colour profiles and animated GIFs, SVG, a canvas and backdrop blur.
- **Controls.** `Iodine.Headless.CSUI` has behaviour without a look, ported from Base UI: buttons, check boxes, tabs, sliders, menus, selects, combo boxes, dialogs, toasts, list boxes, trees and tables. `Iodine.CSUI.Skins.Mac` draws them as AppKit draws its own, and `Iodine.CSUI.Skins.Windows` as WinUI 3 does.
- **The OS around the window.** Native menus, file dialogs, the tray, notifications, the clipboard in several formats, drags to and from other apps, and windows with hidden title bars and materials.
- **Accessibility and tools.** Screen readers through AccessKit; a testing package that finds nodes by role and name; an inspector, DevTools and hot reload.

Not yet:

- Linux on a real machine, and most of what a screen reader does on Windows. Mobile is further off.
- Packages on nuget.org, releases and a stable API. The libraries and the `dotnet new` template pack as 0.1.0 previews (`eng/pack.sh`), and CI builds apps from those packages on each OS, but nothing is published.
- VoiceOver by hand: the macOS adapter is checked through AppKit's accessibility API.

[docs/limitations.md](docs/limitations.md) lists everything known not to work.

## Recipes

### A list that filters as you type

<!-- region: readme-list -->
```csharp
record Issue(int Id, string Title);

static Node IssueList(Signal<ImmutableArray<Issue>> issues)
{
    var query = Signal("");
    var shown = Memo(() => issues.Value.Where(i => i.Title.Contains(query.Value, StringComparison.OrdinalIgnoreCase)).ToArray());

    return Div().FlexCol().Gap(8).P(12).Children(
        TextField(query, "Filter issues"),
        Div().FlexCol().Role(Role.List).Label("Issues")
            .For(() => shown.Value, issue => Div().Role(Role.ListItem).Child(Text(issue.Title))));
}
```

`Memo` works the filtered array out again only when `issues` or `query` changes. `For` keeps one row per issue and moves rows rather than rebuilding them. The roles and the label are what a screen reader, and the test below, see.

### Loading, and failing well

<!-- region: readme-loading -->
```csharp
static Node IssuePage(Func<CancellationToken, Task<Issue[]>> load)
{
    var issues = Resource(load);

    return Div().P(12).ErrorBoundary(
        () => Div().Suspense(
            () => Div().FlexCol().For(() => issues.Value ?? [], issue => Text(issue.Title)),
            () => Text("Loading issues…")),
        (error, retry) => Div().FlexCol().Gap(8).Children(
            Text($"Could not load issues: {error.Message}"),
            Div().OnClick(_ => { issues.Refetch(); retry(); }).Child(Text("Try again"))));
}
```

While the load runs, the page shows "Loading issues…". If it throws, reading `issues.Value` throws too, and the boundary shows the message with a button that loads again. An exception from a binding, a click handler or a timer inside the boundary goes to it the same way; with no boundary, it comes out of `Dispatch` or `Draw`.

### Testing it

<!-- region: readme-test -->
```csharp
[Fact]
public void Filtering_hides_the_issues_that_do_not_match() => TestWindow.Run(() =>
{
    var issues = Signal(ImmutableArray.Create(new Issue(1, "Crash when saving"), new Issue(2, "Slow startup")));
    using var w = new TestWindow(() => IssueList(issues));

    w.Click(w.Get(Role.TextField)).Type("crash");

    w.Get(Role.List, "Issues").QueryAll(Role.ListItem)
        .Should().ContainSingle().Which.Name.Should().Be("Crash when saving");
});
```

`Iodine.CSUI.Testing` runs a real window on a host with no GPU. Input goes through the same hit testing, focus and key handling as in an app, and time only moves when the test moves it. These recipes are tests in [ReadmeTests.cs](tests/Iodine.CSUI.Tests/Samples/ReadmeTests.cs), and a policy test fails if a C# block here stops matching the code it quotes.

## Samples

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground
```

The playground has a page for every feature and control: **⌥1** to **⌥9** move between pages, and **⌥⌘I** opens DevTools on the one showing. Use a flag to open a single example, such as `--table`, `--grid`, `--services` (the board above), `--gallery`, `--layout` and `--form`.

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --services
```

[docs/running.md](docs/running.md) has every flag, the checks and the benchmarks.

## Documentation

- **The guide**, a page per area from getting started to the skins, is in [site/content](site/content). `python3 -I site/build.py` builds it into `site/public`.
- [The repository map](docs/README.md) links the source, design notes, decisions and benchmark results.
- **Performance**: [docs/design/performance.md](docs/design/performance.md) describes the table and grid benchmarks, their method and the recorded results.
- **Terms**: [docs/CONTEXT.md](docs/CONTEXT.md).

## Contributing

[CONTRIBUTING.md](CONTRIBUTING.md) covers building, the tests and checks every change passes, the repository's rules and its layout.

## Versioning and license

Nothing is released yet, and until 1.0 any commit may change the public API. Each project's `PublicAPI.Shipped.txt` holds the API as of December 2026, the baseline later changes are measured against: an addition goes in `PublicAPI.Unshipped.txt`, a removal is marked there with `*REMOVED*`, and the build fails on a change that isn't recorded, or on a second overload with optional parameters.

Iodine.CSUI is under the [MIT license](LICENSE). [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) has the notices of the code it ports and the libraries it ships.
