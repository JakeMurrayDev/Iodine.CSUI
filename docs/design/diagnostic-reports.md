# Test scenario reports

A scenario runs a fixed sequence on a fresh test thread with manual time. It writes the report through your callback after closing the window, then rethrows the first failure with its stack. The caller chooses where to store it. A throwing factory, disposal failure or failing output callback is outside the step recorder.

```csharp
var scenario = new TestScenario("save") { IncludeAccessibility = true }
    .Step("press", w => w.Press(new Point(24, 16)))
    .Step("release", w => w.Release())
    .Step("verify", w => w.Get(Role.Button, "Saved"));
scenario.Run(Open, json => File.WriteAllText("actual.json", json));
```

Supply a factory `TestWindow Open()` that creates fresh app state each time. Keep the fixture, input coordinates, seed and external data under test control. Rerun through the failed step after a fix with `scenario.Replay(Open, File.ReadAllText("actual.json"), json => File.WriteAllText("fixed.json", json))`. Only registered delegates run. Replay checks the scenario, step names and indices, viewport and scale. It cannot recreate external I/O or async scheduling. Use unique versioned names if the actions change. Only replay trusted tests.

```sh
python3 -I eng/csui-report.py compare control.json actual.json
python3 -I eng/csui-report.py inspect actual.json --step 0
```

The offline reader returns the first changed step with control and actual values, ignoring nondeterministic costs. Exit 0 means the compared observations match, 1 means a difference and 2 indicates an input error. The default inspection shows the last step. Reports are data. The reader never launches the app.

Schema 1 records up to 1,024 steps. Only use non-sensitive scenario and step identifiers. Each step keeps its first 32 pointer and focus observations and 16 same-thread diagnostic origins with separate loss counts. A missing event after overflow proves nothing. Raw slot and generation identify a handle within one run only. A pointer target is the reported hit, without a history of rejected candidates. No text, diagnostic payloads, clipboard, labels, stack traces or images are exported. Counts and coordinates can still be sensitive.

Accessibility is opt-in. It may invoke label providers and allocate. Changed counts include additions. Removals have a separate count. The reporter reads the tree without trying another draw. An observation failure is flagged separately from a failing action. Attempt counts and reactive effect runs cover the test thread. The draw count and last frame describe only the scenario window. The last frame is null when that window drew nothing. Timing starts at the first checkpoint on the manual clock.

## Inspect an overlapping target

```sh
dotnet build eng/diagnostics -c Release
app=out/bin/Scenario.Example/Release/net10.0/Scenario.Example.dll
dotnet "$app" control out/healthy.json
dotnet "$app" fault out/broken.json
python3 -I eng/csui-report.py compare out/healthy.json out/broken.json
python3 -I eng/csui-report.py inspect out/broken.json --step 0 --role Button --limit 1
python3 -I eng/csui-report.py inspect out/broken.json --step 0 --alias cover --depth 1
dotnet "$app" control out/fixed.json out/broken.json
python3 -I eng/csui-report.py compare out/healthy.json out/fixed.json
```

The fault and first comparison each intentionally exit 1. The press went to `cover` instead of `save` before the assertion failed. Both buttons have the same label. The first page reports two matches, ambiguity and a remaining page. Use `--offset 1` for the next result. Running the corrected fixture through the same sequence produces a matching report.

Register a node as `scenario.WatchNode("row", () => rowNode, depth: 2, itemKey: () => currentId)`. These callbacks run outside reactive tracking after each step. Keep them pure. Use a non-sensitive logical item key when a live node can change items. The alias identifies the logical slot across runs. An empty path denotes an absent or detached node. Unregistered targets compare only by presence. Each path starts at the selected node, then its parents. It includes transformed window bounds, effective clip, arranged sizes, final style dimensions and states. Opt into accessibility to include role, accessible bounds and states. Final style values cannot identify the original writer.

Select at most 32 aliases, zero to eight parents per alias and 1,024 boxes per report. Missing selections also consume one slot. Check `moreAncestors` and `droppedWatches` before concluding the capture is complete. The reader pages only captured selections and rejects files over 16 MiB. Use smaller scenarios for large flows.

`allocatedBytes` covers managed allocation on the test thread during the action, including any assertion, exception or snapshot it requests. Automatic inspection and serialization follow the measurement. Use `compare --allocations` on equivalent warmed runs and confirm a suspected regression with `CheckAllocations`. The live counts before opening, after each step and after disposal describe UI and graph records. Compare equivalent checkpoints. A positive delta alone cannot prove a leak.

## Explain an unexpected repaint

Set `IncludeFrames = true` to attach the [frame profiler](frame-profiling.md) to the scenario window. The step's `frames` array contains up to the last 16 attempts, including skips. An empty array means there are no retained attempts in the step. A null array means profiling was off. Each report holds at most 1,024 attempts. Check `droppedFrames` on the step and `droppedSources` on each attempt before inferring that a cause was absent.

With the same example executable, compare two hovers that paint the same color.

```sh
dotnet "$app" restyle out/restyle.json
dotnet "$app" repaint out/repaint.json
python3 -I eng/csui-report.py compare out/restyle.json out/repaint.json
python3 -I eng/csui-report.py inspect out/repaint.json --step 0 --alias target
```

Both examples exit 0. The comparison exits 1 at step zero. The control updates the background in the retained scene. The second run also reports `NodePaint` for `target` and a full paint pass. The next idle draw has no current frame statistics. The reader matches sources by watched alias and ignores raw computation IDs, elapsed durations and GPU timings. Inspect the original step to see those details. Thread-local allocation counts are included in comparisons only with `--allocations`.

The [example check](../../eng/diagnostics/check.py) runs both investigations against a built DLL or native executable. It also runs the warmed hover allocation gate with profiling disabled and enabled. Use a Release build.

```sh
python3 -I eng/diagnostics/check.py "$app"
```
