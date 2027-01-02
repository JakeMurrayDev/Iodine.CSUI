# Working in CSUI

Start with [a signal update through one frame](design/architecture.md#from-a-signal-to-a-frame).
For an application, follow the [guide](../site/content) or [run Playground and Tracker](running.md).
[Contributing](../CONTRIBUTING.md) covers the build, checks and package commands.

## Projects

| Project | Responsibilities |
| --- | --- |
| [Iodine.CSUI.Core](../src/Iodine.CSUI.Core) | [Layout](design/layout.md), [text shaping](design/text.md), rendering, platform bindings, the [desktop shell](design/shell.md), [the iPhone](design/ios.md) and [Android](design/android.md) |
| [Iodine.CSUI](../src/Iodine.CSUI) | Reactive state, retained nodes, windows, input and the services below |
| [Iodine.CSUI.iOS](../src/Iodine.CSUI.iOS) | [What an app for iPhone and iPad needs beside the framework](design/ios-packaging.md): native libraries, Info.plist entries and privacy manifests. No assembly |
| [Iodine.CSUI.Android](../src/Iodine.CSUI.Android) | [What an app for Android needs beside the framework](design/android.md): the activity it starts from and native libraries. Built with the Android workload, outside the solution |
| [Iodine.Headless.CSUI](../src/Iodine.Headless.CSUI) | [Component behavior](design/components.md), focus and accessibility |
| [Iodine.CSUI.Skins.Mac](../src/Iodine.CSUI.Skins.Mac) | [Mac appearance](design/skins.md#the-mac-skin-iodinecsuiskinsmac) over the headless components |
| [Iodine.CSUI.Skins.Windows](../src/Iodine.CSUI.Skins.Windows) | [Windows 11 appearance](design/skins.md#the-windows-skin-iodinecsuiskinswindows) over the headless components |
| [Iodine.CSUI.Skins.Linux](../src/Iodine.CSUI.Skins.Linux) | [GNOME's appearance](design/skins.md#the-linux-skin-iodinecsuiskinslinux) over the headless components |
| [Iodine.CSUI.Skins.iOS](../src/Iodine.CSUI.Skins.iOS) | [iPhone and iPad appearance](design/skins.md#the-iphone-and-ipad-skin-iodinecsuiskinsios) over the headless components |
| [Iodine.Validation.CSUI](../src/Iodine.Validation.CSUI) | Forms adapter. Once CSUI has a public preview, move the adapter and its tests to Iodine.Validation and reference CSUI as a package. |
| [Iodine.CSUI.Testing](../src/Iodine.CSUI.Testing) | [TestWindow](design/tools.md) and simulated input for application tests |

[Package names and namespaces](decisions/namespaces.md) explain the assembly boundaries.
The [shared union polyfill](../src/Shared/UnionPolyfill.cs) supports .NET 10.

## Finding framework code

The [framework](../src/Iodine.CSUI) and [its tests](../tests/Iodine.CSUI.Tests) use feature folders.
The public namespace stays `Iodine.CSUI` across those folders.

| Area | Entry point | Further reading |
| --- | --- | --- |
| State and updates | [Reactivity/Graph.cs](../src/Iodine.CSUI/Reactivity/Graph.cs) | [Signals](design/architecture.md#signals), [timers and resources](design/animation.md) |
| Tree and painting | [Nodes/UiStore.cs](../src/Iodine.CSUI/Nodes/UiStore.cs), [Windows/SignalWindow.Frame.cs](../src/Iodine.CSUI/Windows/SignalWindow.Frame.cs) | [Drawing and scrolling](design/drawing.md) |
| Wide colour and HDR | [ScreenColors.cs](../src/Iodine.CSUI.Core/ScreenColors.cs), [PlatformWindow.Colors.cs](../src/Iodine.CSUI.Core/PlatformWindow.Colors.cs) | [Wide colour and light above white](design/colour.md) |
| Glass, and the system's own views | [Nodes/Glass.cs](../src/Iodine.CSUI/Nodes/Glass.cs), [Nodes/NativeViews.cs](../src/Iodine.CSUI/Nodes/NativeViews.cs) | [Glass and native views](design/glass.md) |
| Input and editing | [Input/FocusManager.cs](../src/Iodine.CSUI/Input/FocusManager.cs), [Text/TextEditing.cs](../src/Iodine.CSUI/Text/TextEditing.cs) | [Keyboard and text input](design/text-input.md) |
| Appearance | [Styling/StateStyles.cs](../src/Iodine.CSUI/Styling/StateStyles.cs) | [State styles, themes and transitions](design/services.md) |
| Controls | [Popups/Popup.cs](../src/Iodine.CSUI/Popups/Popup.cs), [Collections/Selection.cs](../src/Iodine.CSUI/Collections/Selection.cs), [Forms/Forms.cs](../src/Iodine.CSUI/Forms/Forms.cs) | [Popup behavior](design/behavior.md), [building blocks](design/building-blocks.md), [component decisions](decisions/components.md) |
| Accessibility and inspection | [Accessibility/AccessTree.cs](../src/Iodine.CSUI/Accessibility/AccessTree.cs), [Diagnostics/DevTools.cs](../src/Iodine.CSUI/Diagnostics/DevTools.cs) | [Accessibility, inspection and hot reload](design/tools.md) |

## Examples and verification

- [Playground examples](../samples/Iodine.CSUI.Playground/Examples) also compile into the [benchmark](../bench/Iodine.CSUI.Bench). The benchmark and tests share [fixtures](../bench/Fixtures).
- [Tracker](../samples/Iodine.CSUI.Tracker) shows how an application uses the packages, [Fathom](../samples/Iodine.CSUI.Fathom) is a Git client in the Mac skin for histories and diffs of any length ([what it measured](performance/fathom.md)), [Flotilla](../samples/Iodine.CSUI.Flotilla) is a community chat with a server that sends 1,000 events a second, moving emoji and calls ([what it measured](performance/flotilla.md)), [Purser](../samples/Iodine.CSUI.Purser) keeps a household's accounts in the Windows skin ([what it once worked around](../samples/Iodine.CSUI.Purser/WORKAROUND_AUDIT.md)), and [Bridge](../samples/Iodine.CSUI.Bridge), [Charter](../samples/Iodine.CSUI.Charter), [Channel 16](../samples/Iodine.CSUI.Channel16), [Tide board](../samples/Iodine.CSUI.TideBoard), [Chandlery](../samples/Iodine.CSUI.Chandlery), [Galley](../samples/Iodine.CSUI.Galley) and [Logbook](../samples/Iodine.CSUI.Logbook) how one builds its own design system, in a dense workspace, a long form, a chat, a dashboard, a photo catalogue, an app worked by touch and a document editor. The [project template](../templates/Iodine.CSUI.Templates) starts a new app.
- [Test coverage and allocation gates](design/tests.md) complement the [repository policy checks](../tests/Iodine.CSUI.Policy.Tests). The [engineering scripts](../eng) handle packaging, consumer checks and Unicode generation.
- [Benchmark methodology](design/performance.md) and [component costs](design/components-costs.md) refer to [reviewed measurements](performance). Local runs go to `out/bench`.
- [Audit 2](audits/2-ui-fundamentals/README.md) tests whether an app can build its own design system from public API, with [its probes](../eng/audit-2/README.md).
- [Audit 4](audits/4-authoring/README.md) follows a package consumer from the template to a responsive app and compares scoped pickers in Bridge and Charter, with [runnable probes](../eng/audit-4/README.md).
- [Audit 5](audits/5-iphone/README.md) lists what an app needs to use an iPhone fully: what the foundation has, what comes next and what stays with the app.
- [Audit 6](audits/6-android/README.md) is the same for Android.
- [Optimization history](archive/optimizations.md) and [comparisons with earlier commits](archive/ab-runs.md) record earlier experiments. See [limitations](limitations.md) for current gaps and the [glossary](CONTEXT.md) for terminology.
