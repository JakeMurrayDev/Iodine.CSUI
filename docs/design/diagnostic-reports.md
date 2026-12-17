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

Accessibility is opt-in. It may invoke label providers and allocate. Changed counts include additions, removals have a separate count. The reporter reads the tree without trying another draw. An observation failure is flagged separately from a failing action. Attempt and draw counts cover the test thread. Keep one test window on that thread. Frame fields describe the last draw inside a step and are null when no frame was drawn. Timing starts at the first checkpoint on the manual clock.
