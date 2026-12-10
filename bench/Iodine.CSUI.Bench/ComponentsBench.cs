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

        // Each family in a window of its own: a frame that lays out repaints the whole window, and a slide's frames
        // would otherwise measure its neighbours (see the progress bar's row).
        const int Count = 20;
        static Node Slides(Node panel) => panel.OverflowHidden().Children(Div().H(24), Div().H(24), Div().H(24))
            .When(NodeStates.Starting, s => s.H(0)).When(NodeStates.Ending, s => s.H(0))
            .Transition(StyleProps.Height, 100, Easing.Linear);
        var slide = TimeSpan.FromMilliseconds(150);

        TestWindow.Run(() =>
        {
            var details = new Collapsible();
            using var w = new TestWindow(() => Div().SizeFull().Child(
                details.Root(Div().W(300).Children(details.Trigger(Div().H(24).Label("Details")),
                    details.Panel(Div(), () => Slides(Div()), keepMounted: true)))));
            Action toggle = () => { details.Toggle(); w.Advance(slide); details.Toggle(); w.Advance(slide); };
            WarmFor(toggle, TimeSpan.FromSeconds(1));
            Add("a collapsible slides open, then shut (kept panel)", Micro.Time(toggle, 200, warmup: 20),
                "measured, held, 18 frames of 1/60 s, auto again");
        });

        TestWindow.Run(() =>
        {
            var faq = new Accordion<int>(0) { KeepMounted = true };
            using var w = new TestWindow(() =>
            {
                var sections = faq.Root(Div().W(300));
                for (int i = 0; i < Count; i++)
                {
                    var item = faq.Item(i);
                    sections.Child(item.Root(Div().Children(
                        item.Header(Div().Child(item.Trigger(Div().H(24).Label($"Item {i}")))),
                        item.Panel(Div(), () => Slides(Div())))));
                }
                return Div().SizeFull().Child(sections);
            });
            System.Collections.Immutable.ImmutableArray<int> one = [1], zero = [0];
            Action swap = () => { faq.Value.Value = faq.Value.Peek()[0] == 0 ? one : zero; w.Advance(slide); };
            WarmFor(swap, TimeSpan.FromSeconds(1));
            Add($"an accordion of {Count} opens another item", Micro.Time(swap, 200, warmup: 20),
                "one panel slides shut as one slides open; 9 frames");
        });

        TestWindow.Run(() =>
        {
            var tabs = new Tabs<int>(0);
            using var w = new TestWindow(() =>
            {
                var list = tabs.List(Div().FlexRow());
                for (int i = 0; i < Count; i++) list.Child(tabs.Tab(Div().W(40).H(24).Label($"Tab {i}"), i));
                list.Child(tabs.Indicator(Div().Bottom(0).H(2).Bg(Rgba.Hex(0x3366FF))));
                var panels = tabs.Root(Div().Child(list));
                for (int i = 0; i < Count; i++) tabs.Panel(panels, i, () => Div().H(40).Bg(Rgba.Hex(0xEEEEEE)), keepMounted: true);
                return Div().SizeFull().Child(panels);
            });
            w.Click(w.Get(Role.Tab, "Tab 0"));
            int k = 0;
            Action arrow = () => w.Key(k++ % 2 == 0 ? Key.Right : Key.Left);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add($"arrow key to the next of {Count} tabs", Micro.Time(arrow, 4000), "Tab stop and focus moved, frame; nothing selected");
            Action select = () => w.Key(k++ % 2 == 0 ? Key.Right : Key.Left).Key(Key.Enter);
            WarmFor(select, TimeSpan.FromSeconds(1));
            Add($"arrow and Enter select the next of {Count} tabs", Micro.Time(select, 4000),
                "two frames; two tabs restyled, panels swapped, indicator moved in the frame");
        });

        TestWindow.Run(() =>
        {
            // Tabs of three widths: the indicator is resized as well as moved, which lays the window out a second time
            // in the frame (its width read from the tab's box, then laid out).
            var tabs = new Tabs<int>(0);
            using var w = new TestWindow(() =>
            {
                var list = tabs.List(Div().FlexRow());
                for (int i = 0; i < Count; i++) list.Child(tabs.Tab(Div().W(30 + 10 * (i % 3)).H(24).Label($"Tab {i}"), i));
                list.Child(tabs.Indicator(Div().Bottom(0).H(2).Bg(Rgba.Hex(0x3366FF))));
                var panels = tabs.Root(Div().Child(list));
                for (int i = 0; i < Count; i++) tabs.Panel(panels, i, () => Div().H(40).Bg(Rgba.Hex(0xEEEEEE)), keepMounted: true);
                return Div().SizeFull().Child(panels);
            });
            w.Click(w.Get(Role.Tab, "Tab 0"));
            int k = 0;
            Action select = () => w.Key(k++ % 2 == 0 ? Key.Right : Key.Left).Key(Key.Enter);
            WarmFor(select, TimeSpan.FromSeconds(1));
            Add($"the same, {Count} tabs of three widths", Micro.Time(select, 4000),
                "the indicator resized too: a second layout pass in the frame");
        });

        TestWindow.Run(() =>
        {
            var bar = new Toolbar();
            using var w = new TestWindow(() =>
            {
                var tools = bar.Root(Div().FlexRow());
                for (int i = 0; i < Count; i++) tools.Child(bar.Button(Div().W(24).H(24).Label($"Tool {i}").OnClick(_ => { })));
                return Div().SizeFull().Child(tools);
            });
            w.Click(w.Get(Role.Button, "Tool 0"));
            int k = 0;
            Action arrow = () => w.Key(k++ % 2 == 0 ? Key.Right : Key.Left);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add($"arrow key to the next of {Count} toolbar buttons", Micro.Time(arrow, 4000), "Tab stop and focus moved, frame");
        });

        TestWindow.Run(() =>
        {
            var input = new Input("") { OnChange = (text, ref details) => { if (text.Length > 1000) details.Cancel(); } };
            Node field = default;
            using var w = new TestWindow(() => Div().SizeFull().Child(field = input.Root(TextField().W(200).H(24))));
            w.Click(field);
            int k = 0;
            Action type = () => { if (k++ % 2 == 0) w.Type("7"); else w.Key(Key.Backspace); };
            WarmFor(type, TimeSpan.FromSeconds(1));
            Add("a character typed into an input, or erased", Micro.Time(type, 4000),
                "asked with the text it would leave (a string), the signal set with it, frame");
        });

        TestWindow.Run(() =>
        {
            var number = new NumberField(50.0) { Min = 0, Max = 1e9 };
            Node input = default, up = default;
            using var w = new TestWindow(() => Div().SizeFull().Child(number.Root(Div().FlexRow().Gap(4).Children(
                number.Decrement(Div().W(24).H(24)),
                input = number.Input(TextField().W(120).H(24)),
                up = number.Increment(Div().W(24).H(24))))));
            w.Click(input);
            int k = 0;
            Action arrow = () => w.Key(k++ % 2 == 0 ? Key.Up : Key.Down);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add("arrow key steps a number field", Micro.Time(arrow, 4000), "asked, set, formatted into the field in place, committed, frame");
            Action type = () => { if (k++ % 2 == 0) w.Type("7"); else w.Key(Key.Backspace); };
            WarmFor(type, TimeSpan.FromSeconds(1));
            Add("a digit typed into a number field, or erased", Micro.Time(type, 4000), "edit filtered, the text read as a number, set, frame");
            w.Press(up);
            w.Advance(TimeSpan.FromMilliseconds(420));
            Action repeat = () => w.Advance(TimeSpan.FromMilliseconds(60));
            WarmFor(repeat, TimeSpan.FromSeconds(1));
            Add("a held stepper repeats (60 ms)", Micro.Time(repeat, 2000), "one step and the frames of 60 ms: 4 at 1/60 s");
            w.Release();
        });

        TestWindow.Run(() =>
        {
            var one = new Slider(50);
            var range = new Slider(20, 40);
            Node control = default, rangeControl = default, thumb = default;
            Node Track(Slider s, out Node made, params Node[] thumbs)
            {
                Node c = default;
                var root = s.Root(Div().P(10).Child(c = s.Control(Div().W(200).H(20).Child(
                    s.Track(Div().W(200).H(20).Children([s.Indicator(Div().H(4)), .. thumbs]))))));
                made = c;
                return root;
            }
            using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
                Track(one, out control, thumb = one.Thumb(Div().W(20).H(20))),
                Track(range, out rangeControl, range.Thumb(Div().W(20).H(20)), range.Thumb(Div().W(20).H(20)))));
            var at = control.WindowPosition;
            w.Press(new Point(at.X + 100, at.Y + 10));
            int k = 0;
            Action drag = () => w.Hover(new Point(at.X + 20 + (k++ % 16) * 10, at.Y + 10));
            WarmFor(drag, TimeSpan.FromSeconds(1));
            Add("a slider's thumb dragged", Micro.Time(drag, 4000), "asked, set, thumb translated, indicator resized (a layout), frame");
            w.Release();
            thumb.Focus();
            Action key = () => w.Key(k++ % 2 == 0 ? Key.Right : Key.Left);
            WarmFor(key, TimeSpan.FromSeconds(1));
            Add("arrow key steps a slider", Micro.Time(key, 4000), "");
            var from = rangeControl.WindowPosition;
            w.Press(new Point(from.X + 40, from.Y + 10));
            Action push = () => w.Hover(new Point(from.X + 40 + (k++ % 16) * 8, from.Y + 10));
            WarmFor(push, TimeSpan.FromSeconds(1));
            Add("a range slider's thumb dragged, pushing the other", Micro.Time(push, 4000), "two values set in one batch");
            w.Release();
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
