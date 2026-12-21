# Audit 4 · Developer experience and design system authoring

**Recommendation — fix keyboard focus before the first preview.** A package consumer can already build a responsive app with its own typography, colours, spacing, controls and validation. An ordinary sequence of keys can leave its picker open with focus on the trigger. A change in row height can leave focus on a choice the person cannot see. Both problems survive extraction into reusable components.

[Run the audit](../../../eng/audit-4/README.md) · [Dispatch source](../../../eng/audit-4/Dispatch.cs) · [Shared picker](../../../eng/audit-4/Picker.cs) · [Bridge and Charter changes](../../../eng/audit-4/scoped.patch)

| Scope | Evidence |
| --- | --- |
| Baseline | `5cc6e2df0b9067f7c9c0f0029a0f40b073945d67`, 21 December 2026, after [#59](https://github.com/JakeMurrayDev/Iodine.CSUI/pull/59) |
| Platform | macOS arm64, SDK 11.0.100, Release on .NET 10 and 11, Native AOT on .NET 10, offscreen Metal at 1× |
| Consumers | Generated projects outside the checkout with a fresh cache and private template hive. Packages at `0.1.0-preview.1`. No friend assembly access, reflection, project references to CSUI or Mac skin |
| Method | One agent built and evaluated the examples. The agent had prior repository knowledge. Public guide, package XML and public types informed the app. Existing samples supplied the comparison, and framework source and a temporary trace build informed diagnosis. This measures concrete friction, not time to learn for a new developer. |

The existing Release suite passed 3,140 tests per runtime, with three skips each. All 26 policy checks passed. The separate audit runner reproduced the known gaps below on all three builds. Its exit code tracks changes to those observations. A successful run still reports the defects.

## What to do next

| Order | Change | Acceptance test |
| --- | --- | --- |
| 1 | Give a reopened picker focus when its popup becomes visible, even if its bounds stay the same. | Down → Escape → Down → End → Enter selects the last key and returns focus. No extra key or resize. Repeat with a prior selection, ordinary and virtual lists, aligned and unaligned. |
| 2 | Keep the keyboard highlight in view when the open picker's layout changes. | Grow a row from 28 to 48 px and switch Bridge from Desk to Deck with the last option focused. Its whole row stays visible. Preserve explicit scrolling and the existing zero-byte navigation gate. |
| 3 | Ship one verified package set for the platforms advertised. | A full pack from a clean checkout includes the Linux x64 adapter. Smoke-test the same package files across supported hosts. Keep Linux arm64's missing adapter explicit. |
| 4 | Make the package guide executable end to end. | Install the template, add Headless from the feed, compile the scoped examples, assert the list's name and show a reset that restores application values. |
| 5 | Keep the shared picker as an example until another app needs the same contract. | Reuse the recipe in another screen without taking a dependency on either sample's token type. Measure the resulting call sites and construction before adding a framework helper. |

These are proposed priorities. The audit changes no shipped API, sample implementation, package or workflow.

## Two keyboard failures

### 1. A second open leaves the trigger focused

In [Dispatch](../../../eng/audit-4/DispatchChecks.cs), submit an empty form, enter the duty officer, Tab to Destination and press Down. End reaches Pier 1000. Escape closes the list and returns focus to the trigger. Press Down again and wait half a second. The list is expanded and visible. Focus stays on the combo box. End does nothing there. Enter in the original attempt left the placeholder in place. A second Down before End lets the assignment complete.

[The smaller case](../../../eng/audit-4/DispatchChecks.cs) has no form, styling library or application state beyond the picker. Focus the trigger, press Down, Escape and Down with 500 ms of manual time after each. The first open focuses option 1. On the second, changing only the popup width from 160 to 164 px moves focus to option 1 without any new keyboard input.

| 48 options | Reopen at the same size | Widen by 4 px | Grow focused rows in a separate run | Up, then End |
| --- | --- | --- | --- | --- |
| Ordinary, aligned | Trigger | Option 1 | Option 48 outside list | In view |
| Ordinary, unaligned | Trigger | Option 1 | Option 48 outside list | In view |
| Virtual, aligned | Trigger | Option 1 | Option 48 outside list | In view |
| Virtual, unaligned | Trigger | Option 1 | Option 48 outside list | In view |

**Why the retry matters.** [Select keeps its popup mounted](../../../src/Iodine.Headless.CSUI/Select.cs#L773) once the trigger has focus. On open, [Popup records a pending focus request](../../../src/Iodine.CSUI/Popups/Popup.cs#L716) when [the holder is still hidden](../../../src/Iodine.CSUI/Popups/Popup.Interaction.cs#L551). The [retry is tied to the surface's bounds](../../../src/Iodine.CSUI/Popups/Popup.Parts.cs#L425). In a temporary .NET 10 build, tracing those two sites showed the hidden holder on each open. The first open ran a pending retry when visible. The second had no retry until the width changed. Adding the mounted flag to the bounds tuple alone also left the trigger focused in the four cases. Test the point at which the holder is actually focusable. Guard against a stale retry after dismissal or a deliberate focus change.

The [existing keyboard test](../../../tests/Iodine.CSUI.Tests/Headless/HeadlessSelectTests.cs#L252) reopens immediately after a selection. Add a separate case after the closed state has settled, with no selection and fixed geometry. The audit's successful replay includes the extra Down as a workaround.

### 2. Focus survives a density change offscreen

Select ship 4 in Bridge, open Berth, press End, switch Desk → Night → Deck with the list open. The colour-only switch keeps option 48 in view. Deck increases the row minimum from 28 to 48 px. The list spans y = 17–743, while the highlighted option spans y = 1,410–1,458. The picture shows 19 through 33. **Enter commits 48** and returns focus. The original instance-based sample and the scoped copy give the same result.

![The Deck picker shows berths 19 through 33 while 48 has keyboard focus](../../assets/audit-4-berth.png)

The smaller case changes only the row minimum. Every combination above loses visibility. Up and End restore it. [SelectableList](../../../src/Iodine.CSUI/Collections/SelectableList.cs#L1140) asks for a reveal when focus moves. [Select](../../../src/Iodine.Headless.CSUI/Select.cs#L614) also reveals on focus movement. The focused key survives a resize, so test the geometry change independently of a key change. Start in the picker before changing general virtual-list anchoring. Ordinary rows fail too.

## Building from the packages

The [getting-started path](../../../site/content/getting-started.html) got as far as a working counter. The unmodified template's test passed, and its app published for macOS arm64. [The package consumer](../../../eng/consumer/run.sh) loaded SDL3, wgpu, HarfBuzz and AccessKit, clicked and read back the counter, found a GPU and built all seven design-system examples.

### Three points where a consumer needs help

1. **Adding the first headless control.** The [headless guide](../../../site/content/components.html#L5) gives a sibling project reference. In an isolated template-derived library with the guide's own [scoped snippets](../../../site/snippets/ScopedComponents.cs), that produced MSB9008 and CS0234. Changing just the reference to the package made the same file compile. [Repeat the comparison](../../../eng/audit-4/guide.py). The template's feed mapping already covers Headless. Put the following beside the existing CSUI reference, using the same version.

   ```xml
   <PackageReference Include="Iodine.Headless.CSUI" Version="0.1.0-preview.1" />
   ```

2. **Naming all parts.** In both samples the trigger and popup group have names, but the explicit list box has an empty name. In the snapshot, the combo box says `controls=""`. The relation exists. [Select.List](../../../src/Iodine.Headless.CSUI/Select.cs#L370) looks for its own label. A trigger label or a form-field label alone leaves the list unnamed here. Dispatch composes the two label parts on one node. The test gets the list by role and name, then compares its node with the trigger's `Controls`. These are accessibility-tree results. Native screen-reader speech remains unverified.

   ```csharp
   C.FormField.Label(Parts.Select<string>.Label(Text("Destination")))
   ```

3. **Resetting a form.** The [guide](../../../site/content/building-blocks.html#L93) says reset puts the fields back. Starting with an empty bound text field, typing Ada and calling `Reset()` left Ada in the signal and made the field clean. [Reset](../../../src/Iodine.CSUI/Forms/Forms.cs#L507) clears validation, calls the app's reset handler and rebases. The app owns the values. Dispatch passes `onReset: Clear` and explicitly resets both the text signal and selection. The last saved assignment stays on the manifest.

### What the new app exercised

![Dispatch in its daytime treatment, with the ship manifest beside the assignment form](../../assets/audit-4-dispatch.png)

The [same tree at 320 px in Night watch](../../assets/audit-4-dispatch-narrow.png) stacks the manifest over the form. Each theme carries a typed record for radius and spacing. Semantic colours, invalid styles and the selected treatment follow the theme. A binding over the available width changes the grid column count in place. The field and its selection survive all 109 resize steps from 860 to 320 and back in 10 px steps.

- The [eight-step journey](../../../eng/audit-4/DispatchChecks.cs) checks errors and focus, tabbing, 1,000 keyed options with fewer than 50 option nodes at the end, cancellation, the workaround on reopen, commit, a status update and reset. Replaying it on fresh state produced no reported difference on each runtime. Replay covers the observations recorded by [TestScenario](../../design/diagnostic-reports.md). Explicit assertions check names and values that the report omits.
- Day, night, narrow and a 360 px right-to-left error form with 2× text, increased contrast and reduced motion passed the testing package's default contrast check. The large-text case checks horizontal bounds and names of the interactive controls, plus validation focus. It uses English labels and a tall viewport. It does not establish translation quality, motion timing or complete accessibility.
- The shared [picker](../../../eng/audit-4/Picker.cs) uses aliases for the static families. Read the row item in a binding as the slot is reused. Set `Select.Current!.Layout` when constructing the virtual popup so keys reach items that have no node yet. Capture `C.Form.Current` while building for use in a click callback. Those three details merit one complete guide example.

## What the extraction bought

[The patch](../../../eng/audit-4/scoped.patch) replaces the Bridge berth picker and Charter's boat and conditional certificate fields in disposable copies. The samples retain their own token types and control shapes. Bridge uses virtual rows. Charter supplies its secondary text and available-height rule. Switching ships disposes the old trigger, and changing skipper removes the certificate field and registers a fresh one on return.

The five open-popup images and their accessibility snapshots matched byte for byte between original and scoped within each runtime. The images cover Bridge Desk, Night and Deck, plus Charter Chart and Watch. The match also preserves the offscreen highlight and the missing list names. Independent assertions are essential.

| Edited code | Before | After | Change |
| --- | ---: | ---: | ---: |
| BridgeApp | 260 | 255 | −5 |
| CharterApp | 394 | 384 | −10 |
| Charter recipes | 92 | 98 | +6 |
| Shared picker | 0 | 28 | +28 |
| **Total** | **746** | **765** | **+19** |

[The counter](../../../eng/audit-4/prepare.py) excludes blank lines and full-line comments, includes imports and braces, and counts the three edited files plus the shared recipe once. Savings at the app boundary were nine lines. The real gain was one place to wire the delayed popup and reusable rows. The recipe still takes the items twice, carries an explicit layout assignment and uses nullable `Current` inside known scopes. A direct instance remains convenient where one method already owns all the parts.

### Allocation measurements

Bytes per complete operation, original → scoped. [The driver](../../../eng/audit-4/Samples.cs) warms 100 operations and reads the current thread's allocated bytes for three batches of 100. Each of the three batch means agreed within a run. Bridge alternates ships 4 and 5 and draws. Charter removes and restores the skipper's certificate section, drawing after each change. These totals include app work and the changes to the recipes, so they cannot isolate the cost of one context link.

| Operation | .NET 10 JIT | .NET 11 JIT | .NET 10 Native AOT |
| --- | ---: | ---: | ---: |
| Bridge details | 21,356 → 21,548 (+192) | 20,500 → 20,684 (+184) | 19,644 → 19,820 (+176) |
| Charter certificate section | 23,112 → 23,520 (+408) | 22,032 → 22,408 (+376) | 20,952 → 21,296 (+344) |

The [Release allocation check](../../../src/Iodine.CSUI.Testing/TestWindow.cs#L394) held at **0 B** over 200 measured steps for Bridge crossing its breakpoint and Charter switching themes in both versions, plus Dispatch crossing its breakpoint and alternating Up and Down in an open list. Focus was checked after every arrow. The check warms for at least 400 ms and may repeat a measurement. Opening, remounting, saving and arbitrary text edits are outside this claim.

## Distribution and limits

The full pack produced seven packages. The four used by the probes contained assemblies and XML docs for both targets. The pack log reported missing package readmes for all seven packages. The ordinary full pack lacked `runtimes/linux-x64/native/libaccesskit.so`. The [Linux action](../../../.github/actions/accesskit-linux/action.yml) downloads, verifies and strips that library into the build tree, so a package checked in that job can differ from one packed elsewhere. The [native inventory](../../../src/Iodine.CSUI.Core/native/accesskit/README.md) also records the lack of a Linux arm64 binary. The [strict archive check](../../../eng/audit-4/README.md#reading-results) rejected the local feed as expected.

The three probe executables published and ran as Native AOT on macOS arm64. Each publish emitted the six known IL3000/IL3002 loader and dependency-model warnings. This audit exercised generated input, offscreen rendering and the in-process accessibility tree. No physical keyboard or touch session, VoiceOver, Narrator, Orca, Windows or Linux desktop was tested. No packages were published.
