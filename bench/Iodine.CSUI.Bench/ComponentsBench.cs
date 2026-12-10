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
