using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

/// <summary>
/// The headless primitives: building a group, moving through it with the keys, pressing toggles, a part opening and
/// closing, typeahead. Each operation includes the frame it causes, drawn by the test host (layout and the scene,
/// no GPU). Medians of many runs on one thread; allocation is managed bytes per operation.
/// </summary>
static class ComponentsBench
{
    public static void Run(Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, long Bytes, string Note)>();
        void Add(string name, (double Us, long Bytes) t, string note = "") => rows.Add((name, t.Us, t.Bytes, note));

        TestWindow.Run(() =>
        {
            const int Count = 100;
            var shown = Signal(true);
            var group = new ToggleGroup<int>();
            var alone = new Toggle();
            using var w = new TestWindow(() => Div().SizeFull().Children(
                Div().Show(() => shown.Value, () => group.Root(Div().FlexRow().FlexWrap().Children(
                    Enumerable.Range(0, Count).Select(i => group.Toggle(i).Root(Div().W(30).H(24).Label($"T{i}")
                        .Bg(Rgba.Hex(0xEEEEEE)).When(NodeStates.Checked, s => s.Bg(Rgba.Hex(0x3366FF))))).ToArray()))),
                alone.Root(Div().W(30).H(24).Label("Alone").Bg(Rgba.Hex(0xEEEEEE)).When(NodeStates.Checked, s => s.Bg(Rgba.Hex(0x3366FF))))));

            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            // The first row of a process: under dynamic PGO a method goes through an instrumented stage before its
            // optimized code is ready, and half a second of warm-up left this row at six times its settled cost.
            WarmFor(rebuild, TimeSpan.FromSeconds(3));
            Add($"build and remove a group of {Count} toggles (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "each toggle: a node, its handlers and a group item");
            w.Tab();
            int i = 0;
            Add($"arrow key to the next of {Count} toggles", Micro.Time(() => w.Key(i++ % 2 == 0 ? Key.Right : Key.Left), 4000),
                "Tab stop moved, focus moved, frame");
            Add("Enter presses a grouped toggle", Micro.Time(() => w.Key(Key.Enter), 4000), "value set, two toggles restyled, frame");
            Add("Space presses a grouped toggle (on key down)", Micro.Time(() => w.Key(Key.Space), 4000), "");
            w.Tab();
            Add("Space presses a toggle on its own", Micro.Time(() => w.Key(Key.Space), 4000), "on key up, as a native button");
        });

        TestWindow.Run(() =>
        {
            const int Count = 100;
            var shown = Signal(true);
            var sizes = new RadioGroup<int>(0);
            var apples = new CheckboxGroup<int> { AllValues = [.. Enumerable.Range(0, Count)] };
            var all = apples.Parent();
            var terms = new Checkbox();
            var wifi = new Switch();
            static Node Cell(string label) => Div().W(30).H(24).Label(label).Bg(Rgba.Hex(0xEEEEEE))
                .When(NodeStates.Checked, s => s.Bg(Rgba.Hex(0x3366FF)));
            using var w = new TestWindow(() => Div().SizeFull().Children(
                Div().Show(() => shown.Value, () => sizes.Root(Div().FlexRow().FlexWrap().Children(
                    Enumerable.Range(0, Count).Select(i => sizes.Radio(i).Root(Cell($"R{i}"))).ToArray()))),
                terms.Root(Cell("Terms")),
                wifi.Root(Cell("Wi-Fi")),
                apples.Root(Div().FlexRow().FlexWrap().Children([all.Root(Cell("All")),
                    .. Enumerable.Range(0, Count).Select(i => apples.Checkbox(i).Root(Cell($"C{i}")))]))));

            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            WarmFor(rebuild, TimeSpan.FromSeconds(1));
            Add($"build and remove a group of {Count} radios (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "each radio: a node, its handlers, a group item and a selector key");
            w.Tab();
            int i = 0;
            Action arrow = () => w.Key(i++ % 2 == 0 ? Key.Right : Key.Left);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add($"arrow key to the next of {Count} radios, choosing it", Micro.Time(arrow, 4000),
                "value set, two radios restyled, Tab stop and focus moved, frame");
            w.Tab();
            Add("Space checks a check box (on key up)", Micro.Time(() => w.Key(Key.Space), 4000), "");
            w.Tab();
            Add("Enter flips a switch", Micro.Time(() => w.Key(Key.Enter), 4000), "");
            w.Tab().Tab();
            Add($"Space checks one of {Count} grouped check boxes", Micro.Time(() => w.Key(Key.Space), 4000),
                "a new value array; one box and the parent restyled");
            w.Tab(backward: true);
            Add($"the parent box checks all {Count}, then none", Micro.Time(() => w.Key(Key.Space), 400),
                "the value becomes AllValues or empty; every box restyled");
        });

        TestWindow.Run(() =>
        {
            var sent = Signal(0.0);
            var upload = new Progress(() => sent.Value);
            var level = new Meter(() => sent.Value);
            using var w = new TestWindow(() => Div().SizeFull().Children(
                upload.Root(Div().W(200).Children(upload.Track(Div().W(200).H(4).Child(upload.Indicator(Div().H(4)))), upload.Value())),
                level.Root(Div().W(200).Children(level.Indicator(Div().H(4)), level.Value()))));
            int v = 0;
            Action move = () => { sent.Value = v++ % 101; w.Draw(); };
            WarmFor(move, TimeSpan.FromSeconds(1));
            Add("a progress bar and a meter move", Micro.Time(move, 4000), "two widths, two ranges, two texts from a table, frame");
        });

        TestWindow.Run(() =>
        {
            var open = Signal(false);
            using var w = new TestWindow(() =>
            {
                var presence = new Presence(() => open.Value);
                return Div().SizeFull().Show(() => presence.Mounted, () => presence.Part(Div().W(200).H(120).Bg(Rgba.Hex(0xFFFFFF))
                    .When(NodeStates.Starting, s => s.Bg(Rgba.Hex(0xEEEEEE))).When(NodeStates.Ending, s => s.Bg(Rgba.Hex(0xEEEEEE)))
                    .Transition(StyleProps.Background, 50, Easing.Linear)));
            });
            var frame = TimeSpan.FromMilliseconds(100);
            Add("a part opens, animates in, closes and animates out", Micro.Time(() =>
            {
                open.Value = true;
                w.Advance(frame);
                open.Value = false;
                w.Advance(frame);
            }, 200, warmup: 20), "12 frames of 1/60 s; the part built and removed");
        });

        TestWindow.Run(() =>
        {
            var labels = Enumerable.Range(0, 1000).Select(i => ((char)('a' + i % 26)).ToString() + "item " + i).ToArray();
            int current = 0;
            var t = new Typeahead(() => labels.Length, k => labels[k]) { Current = () => current, Matched = k => current = k };
            var letter = new TextInputEvent(new System.Text.Rune('q'));
            Add("typeahead: a letter matched in 1,000 labels", Micro.Time(() => { t.Text(letter); t.Clear(); }, 20_000), "the prefix search, no frame");
        });

        static void WarmFor(Action op, TimeSpan time)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            while (System.Diagnostics.Stopwatch.GetElapsedTime(start) < time) op();
        }

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Components · .NET {Environment.Version}");
        md.AppendLine();
        md.AppendLine("| operation | median µs | allocated per op | note |");
        md.AppendLine("|---|---:|---:|---|");
        foreach (var r in rows) md.AppendLine($"| {r.Name} | {r.Us:0.000} | {r.Bytes} B | {r.Note} |");
        Console.WriteLine();
        Console.Write(md);
        Directory.CreateDirectory(o.OutDir);
        File.WriteAllText(Path.Combine(o.OutDir, "components.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "components.md")}");
    }
}
