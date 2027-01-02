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
    /// <summary>
    /// Runs the rows and writes the table. With <see cref="Options.AllocCheck"/> it also fails (false) when a row
    /// allocated more than its budget over all its timed calls: 0 B for every row but those that allocate by design
    /// (building nodes, a check-box group's new value array, typing's one string per edit), whose budget is the JIT
    /// figure. Run under Native AOT, this is the check the JIT-only allocation tests can't make.
    /// </summary>
    public static bool Run(Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, long Bytes, string Note)>();
        var over = new List<string>();
        void Add(string name, (double Us, long Bytes) t, string note = "", long budget = 0)
        {
            rows.Add((name, t.Us, t.Bytes, note));
            if (Micro.LastTotalBytes > budget * Micro.LastOps)
            {
                over.Add($"{name}: {Micro.LastTotalBytes} B over {Micro.LastOps} calls (budget {budget} B per call)");
            }
        }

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
            WarmFor(rebuild, TimeSpan.FromSeconds(3));
            Add($"build and remove a group of {Count} toggles (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "each toggle: a node, its handlers and a group item", budget: 146_000);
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
                "each radio: a node, its handlers, a group item and a selector key", budget: 159_000);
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
                "a new value array; one box and the parent restyled", budget: 28);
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
                for (int i = 0; i < Count; i++)
                {
                    list.Child(tabs.Tab(Div().W(40).H(24).Label($"Tab {i}"), i));
                }

                list.Child(tabs.Indicator(Div().Bottom(0).H(2).Bg(Rgba.Hex(0x3366FF))));
                var panels = tabs.Root(Div().Child(list));
                for (int i = 0; i < Count; i++)
                {
                    tabs.Panel(panels, i, () => Div().H(40).Bg(Rgba.Hex(0xEEEEEE)), PanelMount.Always);
                }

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
            var tabs = new Tabs<int>(0);
            using var w = new TestWindow(() =>
            {
                var list = tabs.List(Div().FlexRow());
                for (int i = 0; i < Count; i++)
                {
                    list.Child(tabs.Tab(Div().W(30 + 10 * (i % 3)).H(24).Label($"Tab {i}"), i));
                }

                list.Child(tabs.Indicator(Div().Bottom(0).H(2).Bg(Rgba.Hex(0x3366FF))));
                var panels = tabs.Root(Div().Child(list));
                for (int i = 0; i < Count; i++)
                {
                    tabs.Panel(panels, i, () => Div().H(40).Bg(Rgba.Hex(0xEEEEEE)), PanelMount.Always);
                }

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
                for (int i = 0; i < Count; i++)
                {
                    tools.Child(bar.Button(Div().W(24).H(24).Label($"Tool {i}").OnClick(_ => { })));
                }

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
            var input = new Input("") { OnChange = (text, ref details) => { if (text.Length > 1000) { details.Cancel(); } } };
            Node field = default;
            using var w = new TestWindow(() => Div().SizeFull().Child(field = input.Root(TextField().W(200).H(24))));
            w.Click(field);
            int k = 0;
            Action type = () =>
            {
                if (k++ % 2 == 0)
                {
                    w.Type("7");
                }
                else
                {
                    w.Key(Key.Backspace);
                }
            };
            WarmFor(type, TimeSpan.FromSeconds(1));
            Add("a character typed into an input, or erased", Micro.Time(type, 4000),
                "asked with the text it would leave (a string), the signal set with it, frame", budget: 24);
        });

        foreach (bool money in (ReadOnlySpan<bool>)[false, true])
        {
            TestWindow.Run(() =>
            {
                NumberFieldBase number = money
                    ? new DecimalField(50.25m) { Min = 0, Max = 1_000_000_000, Step = 0.01m, Format = new NumberFormat { Style = NumberStyle.Currency, Currency = "$" } }
                    : new NumberField(50.0) { Min = 0, Max = 1e9 };
                string field = money ? "field for money" : "number field";
                Node input = default, up = default;
                using var w = new TestWindow(() => Div().SizeFull().Child(number.Root(Div().FlexRow().Gap(4).Children(
                    number.Decrement(Div().W(24).H(24)),
                    input = number.Input(TextField().W(120).H(24)),
                    up = number.Increment(Div().W(24).H(24))))));
                w.Click(input);
                int k = 0;
                Action arrow = () => w.Key(k++ % 2 == 0 ? Key.Up : Key.Down);
                WarmFor(arrow, TimeSpan.FromSeconds(1));
                Add($"arrow key steps a {field}", Micro.Time(arrow, 4000), "asked, set, formatted into the field in place, committed, frame");
                Action type = () =>
                {
                    if (k++ % 2 == 0)
                    {
                        w.Type("7");
                    }
                    else
                    {
                        w.Key(Key.Backspace);
                    }
                };
                WarmFor(type, TimeSpan.FromSeconds(1));
                Add($"a digit typed into a {field}, or erased", Micro.Time(type, 4000), "edit filtered, the text read as a number, set, frame");
                w.Press(up);
                w.Advance(TimeSpan.FromMilliseconds(420));
                Action repeat = () => w.Advance(TimeSpan.FromMilliseconds(60));
                WarmFor(repeat, TimeSpan.FromSeconds(1));
                Add(money ? "a held stepper of money repeats (60 ms)" : "a held stepper repeats (60 ms)", Micro.Time(repeat, 2000), "one step and the frames of 60 ms: 4 at 1/60 s");
                w.Release();
            });
        }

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
            var splitter = new Splitter(200) { Min = 100, Max = 400, MinRest = 150 };
            Node handle = default;
            using var w = new TestWindow(() => splitter.Root(Div().SizeFull()).Children(
                splitter.Pane(Div().Child(Text("Folders"))), handle = splitter.Handle(Div().W(1)), splitter.Rest(Div().Child(Text("Messages")))));
            var at = handle.MiddleInWindow;
            w.Press(at);
            int k = 0;
            Action drag = () => w.Hover(new Point(at.X + 20 + (k++ % 16) * 5, at.Y));
            WarmFor(drag, TimeSpan.FromSeconds(1));
            Add("a splitter's divider dragged", Micro.Time(drag, 4000), "size asked and set, both panes laid out, frame");
            w.Release();
            handle.Focus();
            Action key = () => w.Key(k++ % 2 == 0 ? Key.Right : Key.Left);
            WarmFor(key, TimeSpan.FromSeconds(1));
            Add("arrow key moves a splitter's divider", Micro.Time(key, 4000), "");
        });

        TestWindow.Run(() =>
        {
            var otp = new OtpField(6, "12345");
            var slots = new Node[6];
            using var w = new TestWindow(() =>
            {
                var root = otp.Root(Div().FlexRow().Gap(4));
                for (int i = 0; i < slots.Length; i++)
                {
                    root.Child(slots[i] = otp.Input(TextField().W(30).H(30)));
                }

                return Div().SizeFull().Child(root);
            });
            w.Click(slots[5]);
            int k = 0;
            Action type = () =>
            {
                if (k++ % 2 == 0)
                {
                    w.Type("6");
                }
                else
                {
                    w.Key(Key.Delete);
                }
            };
            WarmFor(type, TimeSpan.FromSeconds(1));
            Add("a digit typed into an OTP slot, or deleted", Micro.Time(type, 4000),
                "filtered, the code set (a string), the slot's text, focus kept, frame", budget: 40);
            Action arrow = () => w.Key(k++ % 2 == 0 ? Key.Left : Key.Right);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add("arrow key to the next OTP slot", Micro.Time(arrow, 4000), "focus and the one Tab stop moved, the slot selected, frame");
        });

        TestWindow.Run(() =>
        {
            const int Rows = 200;
            var area = new ScrollArea();
            Node plain = default, view = default, thumb = default;
            static Node[] Lines() => Enumerable.Range(0, Rows).Select(i => Div().H(20).FlexNone().Child(Text($"Row {i}"))).ToArray();
            using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
                plain = Div().W(300).H(400).OverflowYScroll().Children(Lines()),
                area.Root(Div().W(300).H(400).Children(
                    view = area.Viewport(Div().SizeFull().OverflowYScroll().Child(area.Content(Div().Children(Lines())))),
                    area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10).P(2)
                        .When(NodeStates.Scrolling, s => s.Bg(Rgba.Hex(0xEEEEEE))))
                        .Child(thumb = area.Thumb(Div().W(6).Bg(Rgba.Hex(0x999999))))))));
            plain.ScrollOffset = view.ScrollOffset = new Point(0, 1000);
            w.Draw();
            int k = 0;
            Action wheelPlain = () => w.Wheel(plain, k++ % 2 == 0 ? 20 : -20);
            WarmFor(wheelPlain, TimeSpan.FromSeconds(1));
            Add($"the wheel scrolls a view of {Rows} rows (the window's bars)", Micro.Time(wheelPlain, 4000), "offset set, bars shown, frame");
            Action wheel = () => w.Wheel(view, k++ % 2 == 0 ? 20 : -20);
            WarmFor(wheel, TimeSpan.FromSeconds(1));
            Add($"the wheel scrolls a scroll area of {Rows} rows (its own bars)", Micro.Time(wheel, 4000),
                "as above, and the state watched: thumb translated, Scrolling held, frame");
            var moved = thumb.Store.EffectsRef(thumb.Id).Transform!.Value.Matrix.Translation;
            var at = thumb.WindowPosition + new Point(moved.X, moved.Y);
            w.Press(new Point(at.X + 3, at.Y + 4));
            Action drag = () => w.Hover(new Point(at.X + 3, at.Y + 4 + (k++ % 16) * 6));
            WarmFor(drag, TimeSpan.FromSeconds(1));
            Add("a scroll area's thumb dragged", Micro.Time(drag, 4000), "the view moved in proportion, thumb translated, frame");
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
            }, 200, warmup: 20), "12 frames of 1/60 s; the part built and removed", budget: 960);
        });

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            var tip = new Tooltip();
            var built = new Tooltip();
            var pop = new Popover();
            var fresh = new Popover();
            Node trigger = default, other = default, button = default, freshButton = default, view = default;
            using var w = new TestWindow(() => Div().SizeFull().P(200).FlexRow().Gap(40).ItemsStart().Children(
                trigger = tip.Trigger(Div().W(80).H(30).Label("Save")),
                tip.Portal(() => tip.Positioner(Div(), new() { SideOffset = 4 }).Child(tip.Popup(Div().W(120).H(40)
                    .Child(Text("Save the file")))), keepMounted: true),
                other = built.Trigger(Div().W(80).H(30).Label("Open")),
                built.Portal(() => built.Positioner(Div()).Child(built.Popup(Div().W(120).H(40).Child(Text("Open a file"))))),
                view = Div().W(200).H(300).OverflowYScroll().Child(Div().H(1000).Pt(100).Children(
                    button = pop.Trigger(Div().W(80).H(30).Label("Share")),
                    pop.Portal(() => pop.Positioner(Div()).Child(pop.Popup(Div().W(150).H(60).Children(
                        pop.Title(Text("Share")), Div().W(40).H(20).Label("Copy").OnClick(_ => { })))), keepMounted: true))),
                freshButton = fresh.Trigger(Div().W(80).H(30).Label("More")),
                fresh.Portal(() => fresh.Positioner(Div()).Child(fresh.Popup(Div().W(150).H(60).Children(
                    fresh.Title(Text("More")), Div().W(40).H(20).Label("Copy").OnClick(_ => { })))))));
            var c = ((Target)trigger).Point;
            float top = trigger.WindowPosition.Y;
            int k = 0;

            Action rest = () => w.Hover(new Point(c.X + (k++ % 2) * 4, c.Y));
            WarmFor(rest, TimeSpan.FromSeconds(1));
            Add("the pointer moves on a tooltip's trigger", Micro.Time(rest, 4000),
                "the window pointer handler, the rest timer started again, frame");
            w.Hover(new Point(5, 5));

            Action show = () => { tip.Show(trigger); w.Advance(frame); tip.Hide(); w.Advance(frame); };
            WarmFor(show, TimeSpan.FromSeconds(1));
            Add("a tooltip shown and hidden (kept mounted)", Micro.Time(show, 1000),
                "placed beside its trigger, states, frames; two frames");
            Action build = () => { built.Show(other); w.Advance(frame); built.Hide(); w.Advance(frame); w.Advance(frame); };
            WarmFor(build, TimeSpan.FromSeconds(2));
            Add("a tooltip built on show, removed once hidden", Micro.Time(build, 400, warmup: 20),
                "its positioner, popup and text built, placed, removed; three frames", budget: 2_500);

            w.Hover(c).Advance(TimeSpan.FromMilliseconds(650));
            w.Hover(new Point(c.X, top - 2));
            Action corridor = () =>
            {
                w.Hover(new Point(c.X + (k++ % 2) * 6, top - 2 - (k % 3) * 4));
                if (!tip.Open)
                {
                    throw new InvalidOperationException("the tooltip closed in its corridor");
                }
            };
            WarmFor(corridor, TimeSpan.FromSeconds(1));
            Add("the pointer crosses the corridor to an open tooltip", Micro.Time(corridor, 4000),
                "the safe polygon tested, the intent timer started again, frame");
            w.Hover(new Point(5, 5)).Advance(TimeSpan.FromMilliseconds(100));

            Action press = () => { w.Click(button); w.Key(Key.Escape); };
            WarmFor(press, TimeSpan.FromSeconds(1));
            Add("a popover pressed open, then closed with Escape (kept mounted)", Micro.Time(press, 2000),
                "placed, focus moved in and back, Instant on close, frames; two frames");

            w.Click(button);
            Action wheel = () => w.Wheel(view, k++ % 2 == 0 ? 30 : -30);
            WarmFor(wheel, TimeSpan.FromSeconds(1));
            Add("a view scrolls under the open popover it holds", Micro.Time(wheel, 4000),
                "the trigger's window bounds watched: placed again before paint, frame");
            w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(100));

            Action freshPress = () => { w.Click(freshButton); w.Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            WarmFor(freshPress, TimeSpan.FromSeconds(2));
            Add("a popover built on open, removed once closed", Micro.Time(freshPress, 400, warmup: 20),
                "its positioner, popup, title and button built, focus in and back; four frames", budget: 3_000);
        });

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            var dlg = new Dialog();
            var fresh = new Dialog();
            Node trigger = default, behind = default, freshTrigger = default;
            Node Body(Dialog d, string title) => d.Viewport(Div().ItemsCenter().JustifyCenter().Child(d.Popup(Div().W(300).P(10)
                .FlexCol().Gap(4).Children(
                    d.Title(Text(title)),
                    Div().W(60).H(20).Label("Name").OnClick(_ => { }),
                    Div().W(60).H(20).Label("Email").OnClick(_ => { }),
                    d.Close(Div().W(60).H(20).Label("Save"))))));
            using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
                trigger = dlg.Trigger(Div().W(80).H(30).Label("Edit")),
                behind = Div().W(80).H(30).Label("Behind").OnClick(_ => { }),
                freshTrigger = fresh.Trigger(Div().W(80).H(30).Label("New")),
                dlg.Portal(() => Div().Children(dlg.Backdrop(Div().Bg(Rgba.Hex(0x000000)).Opacity(0.4f)), Body(dlg, "Edit profile")),
                    keepMounted: true),
                fresh.Portal(() => Div().Children(fresh.Backdrop(Div().Bg(Rgba.Hex(0x000000)).Opacity(0.4f)), Body(fresh, "New profile")))));
            var c = ((Target)behind).Point;
            int k = 0;

            Action open = () => { w.Click(trigger); w.Advance(frame); w.Key(Key.Escape); w.Advance(frame); };
            WarmFor(open, TimeSpan.FromSeconds(1));
            Add("a modal dialog pressed open, then closed with Escape (kept mounted)", Micro.Time(open, 2000),
                "its modal layer set and cleared, focus in and back; two frames");

            w.Click(trigger).Advance(frame);
            Action tab = () => w.Tab(k++ % 3 == 0);
            WarmFor(tab, TimeSpan.FromSeconds(1));
            Add("Tab inside a modal dialog", Micro.Time(tab, 4000), "the next stop found from the layer's root, frame");

            Action blocked = () => w.Hover(new Point(c.X + (k++ % 2) * 4, c.Y));
            WarmFor(blocked, TimeSpan.FromSeconds(1));
            Add("the pointer moves behind a modal dialog", Micro.Time(blocked, 4000),
                "hit test kept to the layer: nothing behind hovered, frame");
            w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(100));

            Action build = () => { w.Click(freshTrigger); w.Advance(frame); w.Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            WarmFor(build, TimeSpan.FromSeconds(2));
            Add("a modal dialog built on open, removed once closed", Micro.Time(build, 400, warmup: 20),
                "backdrop, viewport, popup, title and buttons built, focus in and back; three frames", budget: 4_000);
        });

        TestWindow.Run(() =>
        {
            var sheet = new Drawer();
            var snaps = new Drawer { SnapPoints = [0.25f, 0.5f] };
            Node sheetTrigger = default, snapTrigger = default;
            using var w = new TestWindow(() => Div().SizeFull().P(20).FlexRow().Gap(10).ItemsStart().Children(
                sheetTrigger = sheet.Trigger(Div().W(80).H(30).Label("Filters")),
                sheet.Portal(() => Div().Children(
                    sheet.Backdrop(Div().Bg(Rgba.Hex(0x000000)).Opacity(() => 0.4f * sheet.Progress)),
                    sheet.Popup(Div().Fixed().Left(0).Top(500).W(1280).H(300).Bg(Rgba.Hex(0xFFFFFF)).P(16).FlexCol().Gap(8)
                        .Transition(StyleProps.Transform, 200, Easing.EaseOut).Children(
                            sheet.Title(Text("Filters")),
                            sheet.Close(Div().W(60).H(20).Label("Done"))))), keepMounted: true),
                snapTrigger = snaps.Trigger(Div().W(80).H(30).Label("Details")),
                snaps.Portal(() => snaps.Popup(Div().Fixed().Left(0).Top(200).W(1280).H(600).Bg(Rgba.Hex(0xFFFFFF)).P(16)
                    .Transition(StyleProps.Transform, 200, Easing.EaseOut).Child(snaps.Title(Text("Details")))), keepMounted: true)));

            void Swipe(Drawer d, Point from, Point to, int ms)
            {
                w.Window.Dispatch(new MouseDownEvent(from, MouseButton.Left));
                for (int i = 1; i <= 10; i++)
                {
                    w.Advance(TimeSpan.FromMilliseconds(ms));
                    w.Window.Dispatch(new MouseMoveEvent(new Point(from.X, from.Y + (to.Y - from.Y) * i / 10f)));
                }
                if (!d.Swiping)
                {
                    throw new InvalidOperationException("the drawer didn't follow the pointer");
                }

                w.Window.Dispatch(new MouseUpEvent(to, MouseButton.Left));
                w.Advance(TimeSpan.FromMilliseconds(250));
            }

            w.Click(sheetTrigger).Advance(TimeSpan.FromMilliseconds(250));
            Action swipe = () => Swipe(sheet, new Point(640, 520), new Point(640, 600), 30);
            WarmFor(swipe, TimeSpan.FromSeconds(2));
            Add("a drawer swiped 80 px and let spring back", Micro.Time(swipe, 200, warmup: 10),
                "the popup moved with the pointer (Dragging, Instant), the backdrop faded with it, the transition back; 35 frames");
            w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(250));

            w.Click(snapTrigger).Advance(TimeSpan.FromMilliseconds(250));
            int k = 0;
            Action snap = () =>
            {
                bool up = k++ % 2 == 0;
                if (up)
                {
                    Swipe(snaps, new Point(640, 620), new Point(640, 420), 50);
                }
                else
                {
                    Swipe(snaps, new Point(640, 420), new Point(640, 620), 50);
                }

                if (snaps.SnapPoint != (up ? 0.5f : 0.25f))
                {
                    throw new InvalidOperationException("the drawer didn't snap");
                }
            };
            WarmFor(snap, TimeSpan.FromSeconds(2));
            if (k % 2 != 0)
            {
                snap();
            }

            Add("a drawer swiped between two snap points", Micro.Time(snap, 200, warmup: 10),
                "the nearest point found, the snap change, the transition there; 45 frames");
        });

        TestWindow.Run(() =>
        {
            PlatformConventions.Current = PlatformConventions.IOS;
            var path = new ScreenPath<int>(0, 1);
            ScreenStack<int> stack = null!;
            using var w = new TestWindow(() => (stack = new ScreenStack<int>(path, screen => Div().SizeFull().FlexCol().Bg(Rgba.Hex(0xFFFFFF)).Children(
                Enumerable.Range(0, 20).Select(i => Div().H(38).Child(Text($"Screen {screen.Value}, row {i}"))).ToArray()))).Host(Div().SizeFull()));
            Action swipe = () =>
            {
                w.Window.Dispatch(new MouseDownEvent(new Point(5, 400), MouseButton.Left, Pointer: PointerKind.Touch));
                for (int i = 1; i <= 10; i++)
                {
                    w.Advance(TimeSpan.FromMilliseconds(16));
                    w.Window.Dispatch(new MouseMoveEvent(new Point(5 + 30 * i, 400), Pointer: PointerKind.Touch));
                }

                if (!stack.IsSwiping)
                {
                    throw new InvalidOperationException("the screen didn't follow the finger");
                }

                w.Window.Dispatch(new MouseUpEvent(new Point(305, 400), MouseButton.Left, Pointer: PointerKind.Touch) { IsCanceled = true });
                w.Advance(TimeSpan.FromMilliseconds(600));
                if (stack.IsMoving)
                {
                    throw new InvalidOperationException("the screen didn't come back");
                }
            };
            WarmFor(swipe, TimeSpan.FromSeconds(2));
            Add("a screen swiped 300 px off another and let spring back", Micro.Time(swipe, 200, warmup: 10),
                "the screen beneath put in the tree, both moved with the finger, the spring back, the one beneath taken out");
            Action push = () =>
            {
                path.Push(2);
                w.Advance(TimeSpan.FromMilliseconds(600));
                path.Pop();
                w.Advance(TimeSpan.FromMilliseconds(600));
                if (stack.IsMoving || stack.Front.Index != 1)
                {
                    throw new InvalidOperationException("the screen didn't go");
                }
            };
            WarmFor(push, TimeSpan.FromSeconds(2));
            Add("a screen of twenty rows pushed over another and gone back from", Micro.Time(push, 200, warmup: 10),
                "the screen built and laid out, both slid, the one beneath taken out and put back, the screen freed", budget: 40_000);
        });

        TestWindow.Run(() =>
        {
            const int Count = 1000;
            var items = Enumerable.Range(0, Count).Select(i => ((char)('a' + i % 26)).ToString() + "option " + i).ToArray();
            var options = new ListCollection<int, int>(() => Enumerable.Range(0, Count).ToArray(), static i => i, i => items[i]);
            var box = new ListBox<int>(options, new SelectionModel<int>(SelectionMode.Multiple));
            using var w = new TestWindow(() => Div().SizeFull().Children(
                box.Root(Div().H(400).OverflowYScroll().FlexCol().Label("Options")).Children(
                    Enumerable.Range(0, Count).Select(i => box.Item(Div().H(20).Child(Text(items[i]))
                        .When(NodeStates.Selected, static s => s.Bg(Rgba.Hex(0x3366FF))), i)).ToArray())));
            w.Tab();
            int i = 0;
            Action arrow = () => w.Key(i++ % 2 == 0 ? Key.Down : Key.Up);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add($"arrow key moves a list box of {Count} options, choosing", Micro.Time(arrow, 4000),
                "the selection replaced, two options restyled, focus moved, frame");
            int j = 0;
            Action extend = () => w.Key(j++ % 2 == 0 ? Key.Down : Key.Up, Modifiers.Shift);
            WarmFor(extend, TimeSpan.FromSeconds(1));
            Add("Shift and an arrow extend a list box's selection", Micro.Time(extend, 4000),
                "the range from the anchor replaced, two options restyled, frame");
            int k = 0;
            Action ends = () => w.Key(k++ % 2 == 0 ? Key.End : Key.Home);
            WarmFor(ends, TimeSpan.FromSeconds(1));
            Add($"Home and End across {Count} options", Micro.Time(ends, 400), "focus moved and scrolled into view, frame");
            Add("a letter typed in a list box jumps to an option", Micro.Time(() => { w.Type("q"); w.Advance(TimeSpan.FromSeconds(2)); }, 400),
                "the prefix search, the selection moved, frame; time advanced past the typeahead");
        });

        TestWindow.Run(() =>
        {
            const int Count = 100_000;
            var data = Enumerable.Range(0, Count).ToArray();
            var options = new ListCollection<int, int>(() => data, static i => i, static i => "Option " + i);
            var box = new ListBox<int>(options);
            using var w = new TestWindow(() =>
            {
                var view = VirtualList<int>(() => data, 20, row => box.Item(Div().H(20).Child(Text(row.Index)), row, static i => i));
                box.Layout = view;
                return Div().SizeFull().Child(box.Root(view.Node).H(400).Label("Many"));
            });
            w.Tab();
            int i = 0;
            Action page = () => w.Key(i++ % 2 == 0 ? Key.PageDown : Key.PageUp);
            WarmFor(page, TimeSpan.FromSeconds(1));
            Add($"Page Down in a virtual list box of {Count:N0} options", Micro.Time(page, 2000),
                "a page found by the layout, rows rebound, the selection replaced, frame");
            int k = 0;
            Action ends = () => w.Key(k++ % 2 == 0 ? Key.End : Key.Home);
            WarmFor(ends, TimeSpan.FromSeconds(1));
            Add($"End and Home across {Count:N0} options, rows made as they come", Micro.Time(ends, 400),
                "scrolled to an option with no row yet, rows rebound, frame");
        });

        TestWindow.Run(() =>
        {
            var roots = Enumerable.Range(0, 50).Select(f => new Folder($"/{f}", $"Folder {f}",
                Enumerable.Range(0, 20).Select(c => new Folder($"/{f}/{c}", $"File {c}", null)).ToArray())).ToArray();
            var folders = new TreeCollection<Folder, string>(() => roots, static f => f.Children, static f => f.Path, static f => f.Name);
            var tree = new Tree<Folder, string>(folders);
            using var w = new TestWindow(() => Div().SizeFull().Child(tree.Root(Div().H(400).OverflowYScroll().FlexCol().Label("Files"))
                .For(() => folders.Items, f => tree.Item(Div().H(20).Child(Text(f.Name)), f.Path))));
            w.Tab();
            int i = 0;
            Action toggle = () => w.Key(i++ % 2 == 0 ? Key.Right : Key.Left);
            WarmFor(toggle, TimeSpan.FromSeconds(1));
            Add("Right expands a tree row of 20 children, Left collapses it", Micro.Time(toggle, 1000),
                "the rows flattened again, 20 rows made or freed, frame", budget: 8_500);
        });

        TestWindow.Run(() =>
        {
            const int Count = 1000;
            var people = Enumerable.Range(0, Count).Select(i => new Person(i, "Person " + i, (i * 7919) % 1000)).ToArray();
            var sort = Signal<SortDescriptor?>(null);
            var byCommits = people.OrderBy(static p => p.Commits).ToArray();
            var byCommitsDown = people.OrderByDescending(static p => p.Commits).ToArray();
            var sorted = Memo<IReadOnlyList<Person>>(() => sort.Value switch
            {
                { Direction: SortDirection.Ascending } => byCommits,
                { Direction: SortDirection.Descending } => byCommitsDown,
                _ => people,
            });
            var table = new Table<int>(new ListCollection<Person, int>(() => sorted.Value, static p => p.Id, static p => p.Name), sort: sort);
            Node header = default;
            using var w = new TestWindow(() => Div().SizeFull().Child(table.Root(Div().H(400).OverflowYScroll().FlexCol().Label("People")).Children(
                table.Header(Div().FlexRow().Child(header = table.Column(Div().W(100).Child(Text("Commits")), "commits", sortable: true))),
                Div().FlexCol().For(() => sorted.Value, p => table.Row(Div().H(20).FlexRow().Children(
                    table.RowHeader(Div().W(120).Child(Text(p.Name))), table.Cell(Div().W(100).Child(Text(p.Commits)))), p.Id)))));
            Action press = () => w.Click(header);
            WarmFor(press, TimeSpan.FromSeconds(1));
            Add($"a table of {Count} rows sorted by a column, ascending then descending", Micro.Time(press, 200),
                "the descriptor changed, the app's sorted rows reordered by For, frame");
            w.Tab().Key(Key.Right);
            int c = 0;
            Action cells = () => w.Key(c++ % 8 < 4 ? Key.Down : Key.Up);
            WarmFor(cells, TimeSpan.FromSeconds(1));
            Add("the arrow keys move up and down a table's column of cells", Micro.Time(cells, 2000),
                "the row selected, its cell in the same column found and focused, frame");
        });

        TestWindow.Run(() =>
        {
            var labels = Enumerable.Range(0, 1000).Select(i => ((char)('a' + i % 26)).ToString() + "item " + i).ToArray();
            int current = 0;
            var t = new Typeahead(() => labels.Length, k => labels[k]) { Current = () => current, Matched = k => current = k };
            var letter = new TextInputEvent(new System.Text.Rune('q'));
            Add("typeahead: a letter matched in 1,000 labels", Micro.Time(() => { t.Text(letter); t.Clear(); }, 20_000), "the prefix search, no frame");
        });

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            string[] five = ["Cut", "Copy", "Paste", "Delete", "Select all"];
            string[] edits = ["Cut", "Copy", "Paste", "Delete", "Share"];
            var fiveItems = new ListCollection<string, string>(() => five, static n => n, static n => n);
            var menu = new Menu<string>(new ListCollection<string, string>(() => edits, static n => n, static n => n));
            var share = new Menu<string>(fiveItems) { Parent = menu };
            var fresh = new Menu<string>(fiveItems);
            var context = new ContextMenu<string>(fiveItems);
            var bar = new Menubar();
            Menu<string> file = new(fiveItems) { Bar = bar }, edit = new(fiveItems) { Bar = bar };
            Node trigger = default, freshTrigger = default, area = default, cut = default, paste = default, fileTrigger = default,
                editTrigger = default, shareItem = default;
            Node Item(MenuBase<string> m, string text) => m.Item(Div().W(140).H(24).Child(Text(text)), text);
            Node Items(MenuBase<string> m) => Div().W(160).P(8).FlexCol().Children(
                Item(m, "Cut"), Item(m, "Copy"), Item(m, "Paste"), Item(m, "Delete"), Item(m, "Select all"));
            PlatformConventions.Current = PlatformConventions.Current with { ContextMenuOnRelease = false };
            using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
                bar.Root(Div().FlexRow().Gap(4).Children(
                    fileTrigger = file.Trigger(Div().W(60).H(24).Label("File")),
                    file.Popover(() => Items(file), keepMounted: true),
                    editTrigger = edit.Trigger(Div().W(60).H(24).Label("Edit")),
                    edit.Popover(() => Items(edit), keepMounted: true))),
                Div().FlexRow().Gap(40).Children(
                    trigger = menu.Trigger(Div().W(80).H(30).Label("Edit")),
                    menu.Popover(() => Div().W(160).P(8).FlexCol().Children(
                        cut = Item(menu, "Cut"), Item(menu, "Copy"), paste = Item(menu, "Paste"), Item(menu, "Delete"),
                        shareItem = share.Trigger(menu.Item(Div().W(140).H(24).Child(Text("Share")), "Share")),
                        share.Popover(() => Items(share), keepMounted: true)), keepMounted: true),
                    freshTrigger = fresh.Trigger(Div().W(80).H(30).Label("More")),
                    fresh.Popover(() => Items(fresh))),
                context.Trigger(area = Div().W(400).H(200).Label("Canvas")),
                context.Popover(() => Items(context), keepMounted: true)));
            int k = 0;

            Action open = () => { w.Click(trigger); w.Advance(frame); w.Key(Key.Escape); w.Advance(frame); };
            WarmFor(open, TimeSpan.FromSeconds(1));
            Add("a menu pressed open, then closed with Escape (kept mounted)", Micro.Time(open, 2000),
                "its pointer layer set and cleared, focus in and back; two frames");

            trigger.Focus();
            w.Draw().Key(Key.Down);
            Action arrow = () => w.Key(k++ % 8 < 4 ? Key.Down : Key.Up);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add("the arrow keys move a menu's highlight", Micro.Time(arrow, 4000),
                "focus moved, the old and new item restyled, frame");

            Action hover = () => w.Hover(k++ % 2 == 0 ? cut : paste);
            WarmFor(hover, TimeSpan.FromSeconds(1));
            Add("the pointer moves between a menu's items", Micro.Time(hover, 4000),
                "the item under it found, focus and highlight moved, frame");

            shareItem.Focus();
            w.Draw();
            Action sub = () =>
            {
                w.Key(Key.Right);
                if (!share.Open)
                {
                    throw new InvalidOperationException("the submenu didn't open");
                }

                w.Key(Key.Left);
            };
            WarmFor(sub, TimeSpan.FromSeconds(1));
            Add("a submenu opened with Right, closed with Left (kept mounted)", Micro.Time(sub, 2000),
                "placed beside its item, focus in and back; two frames");

            var letters = new[] { new TextInputEvent(new System.Text.Rune('c')), new TextInputEvent(new System.Text.Rune('p')) };
            Action type = () => { w.Window.Dispatch(letters[k++ % 2]); w.Advance(TimeSpan.FromMilliseconds(600)); };
            WarmFor(type, TimeSpan.FromSeconds(1));
            Add("a letter typed in an open menu", Micro.Time(type, 2000),
                "matched against the collection's text, focus moved; frames");
            w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(100));

            w.Click(fileTrigger);
            Action switching = () => w.Hover(k++ % 2 == 0 ? editTrigger : fileTrigger);
            WarmFor(switching, TimeSpan.FromSeconds(1));
            Add("the pointer moves along a menubar, switching its menus", Micro.Time(switching, 2000),
                "one menu closed, the next opened and placed at once, frame");
            w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(100));

            var at = ((Target)area).Point;
            Action right = () =>
            {
                w.Click(new Point(at.X + k++ % 4, at.Y), MouseButton.Right);
                w.Advance(frame);
                w.Key(Key.Escape);
                w.Advance(frame);
            };
            WarmFor(right, TimeSpan.FromSeconds(1));
            Add("a context menu opened by a right press, closed with Escape (kept mounted)", Micro.Time(right, 2000),
                "placed at the pointer, the window held and let go, focus in and back; two frames");

            Action build = () => { w.Click(freshTrigger); w.Advance(frame); w.Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            WarmFor(build, TimeSpan.FromSeconds(2));
            Add("a menu built on open, removed once closed", Micro.Time(build, 400, warmup: 20),
                "its popover and five items built, focus in and back; three frames", budget: 6_000);
        });

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            var twenty = Enumerable.Range(1, 20).Select(static i => $"Option {i}").ToArray();
            var sixty = Enumerable.Range(1, 60).Select(static i => $"Option {i}").ToArray();
            static SelectionModel<string> Chosen(string key)
            {
                var model = new SelectionModel<string>();
                var d = new ChangeDetails(ChangeReason.None);
                model.Replace(key, ref d);
                return model;
            }
            var select = new Select<string>(new ListCollection<string, string>(() => twenty, static n => n, static n => n), Chosen("Option 10"));
            var tall = new Select<string>(new ListCollection<string, string>(() => sixty, static n => n, static n => n), Chosen("Option 30"));
            Node trigger = default, tallTrigger = default, tallList = default, first = default, third = default;
            var options = new Node[20];
            Node Option(Select<string> s, string v) => s.Item(Div().W(140).H(24).Child(Text(v)), v);
            using var w = new TestWindow(() => Div().SizeFull().P(20).Pt(360).FlexRow().Gap(200).ItemsStart().Children(
                trigger = select.Trigger(Div().W(160).H(30).Label("Size").Child(select.ValueText(Div()))),
                select.Popover(() => Div().W(180).P(4).Child(select.List(
                    Div().FlexCol().Children(Enumerable.Range(1, 20).Select(i => options[i - 1] = Option(select, $"Option {i}")).ToArray())))),
                tallTrigger = tall.Trigger(Div().W(160).H(30).Label("Long").Child(tall.ValueText(Div()))),
                tall.Popover(() => Div().W(180).P(4).Child(tallList = tall.List(
                    Div().FlexCol().Children(sixty.Select(n => Option(tall, n)).ToArray()))))));
            int k = 0;

            Action open = () => { w.Click(trigger); w.Advance(frame); w.Key(Key.Escape); w.Advance(frame); };
            WarmFor(open, TimeSpan.FromSeconds(1));
            Add("a select pressed open over its trigger, then closed with Escape (kept mounted)", Micro.Time(open, 2000),
                "placed with the chosen option on the value, its pointer layer set and cleared, focus in and back; two frames");

            w.Click(trigger).Advance(frame);
            first = options[0];
            third = options[2];
            Action arrow = () => w.Key(k++ % 8 < 4 ? Key.Down : Key.Up);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add("the arrow keys move a select's highlight", Micro.Time(arrow, 4000),
                "focus moved, the old and new option restyled, frame");

            Action hover = () => w.Hover(k++ % 2 == 0 ? first : third);
            WarmFor(hover, TimeSpan.FromSeconds(1));
            Add("the pointer moves between a select's options", Micro.Time(hover, 4000),
                "the option under it found, focus and highlight moved, frame");
            w.Key(Key.Escape).Advance(frame);

            Action choose = () =>
            {
                w.Click(trigger);
                w.Advance(frame);
                w.Click(k++ % 2 == 0 ? first : third);
                w.Advance(frame);
            };
            WarmFor(choose, TimeSpan.FromSeconds(1));
            Add("a select pressed open and an option clicked", Micro.Time(choose, 2000),
                "opened and placed, the value set and shown, closed, focus back; two frames");

            trigger.Focus();
            w.Draw();
            var letters = new[] { new TextInputEvent(new System.Text.Rune('o')), new TextInputEvent(new System.Text.Rune('p')) };
            Action type = () => { w.Window.Dispatch(letters[k++ % 2]); w.Advance(TimeSpan.FromMilliseconds(800)); };
            WarmFor(type, TimeSpan.FromSeconds(1));
            Add("a letter typed on a closed select's trigger, choosing", Micro.Time(type, 2000),
                "matched against the options' text, the value set and shown; frames");

            w.Click(tallTrigger).Advance(TimeSpan.FromMilliseconds(500));
            if (!tall.Aligned)
            {
                throw new InvalidOperationException("the long select isn't over its trigger");
            }

            Action wheel = () => w.Wheel(tallList, k++ % 4 < 2 ? 30 : -30);
            WarmFor(wheel, TimeSpan.FromSeconds(1));
            Add("the wheel over a select's list over its trigger (60 options)", Micro.Time(wheel, 4000),
                "the list grown or scrolled, placed and laid out again, frame");
        });

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            var start = new DateOnly(2027, 1, 13);
            Signal<DateOnly?> day = Signal<DateOnly?>(start);
            var days = Signal<DayRange?>(null);
            var nodes = new Node[42];
            static Node View(Calendar calendar, Node[]? nodes) => calendar.Root(Div()).Child(calendar.Days(Div().FlexCol(), d =>
            {
                var node = Div().Size(40).When(NodeStates.Checked, static s => s.Bg(Rgba.Hex(0xEEEEEE))).State(NodeStates.Checked, () => d.IsChosen || d.IsPreview).Child(Text(d.WriteNumber));
                return nodes is null ? node : nodes[d.Place] = node;
            }));
            var picker = new DatePicker(new Calendar(day) { Today = () => start });
            Node trigger = default;
            using var w = new TestWindow(() => Div().SizeFull().P(20).FlexRow().Gap(40).ItemsStart().Children(
                View(new Calendar(days) { Today = () => start }, nodes),
                trigger = picker.Trigger(Div().H(32).W(200)).Child(picker.ValueText(Div())),
                picker.Portal(() => picker.Popover.Positioner(Div()).Child(picker.Popup(Div()).Child(View(picker.Calendar, null))))), new Size(900, 700));
            int k = 0;
            w.Click(nodes[16]);
            Action hover = () => w.Hover(nodes[k++ % 2 == 0 ? 25 : 32]);
            WarmFor(hover, TimeSpan.FromSeconds(1));
            Add("the pointer moves over a calendar with a range half picked", Micro.Time(hover, 4000), "a week of days previewed or not, restyled, frame");
            w.Key(Key.Escape);
            Action arrow = () => w.Key(k++ % 2 == 0 ? Key.Right : Key.Left);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add("arrow key to the next day of a calendar", Micro.Time(arrow, 4000), "focus and the one Tab stop moved, frame");
            Action turn = () => w.Key(k++ % 2 == 0 ? Key.PageDown : Key.PageUp);
            WarmFor(turn, TimeSpan.FromSeconds(1));
            Add("Page Down turns a calendar to the next month", Micro.Time(turn, 4000), "42 days told their dates and written again, focus moved, frame");
            Action pick = () =>
            {
                w.Click(trigger);
                w.Advance(frame);
                w.Key(k++ % 2 == 0 ? Key.Right : Key.Left).Key(Key.Enter);
                w.Advance(frame);
                w.Advance(frame);
            };
            WarmFor(pick, TimeSpan.FromSeconds(1));
            Add("a date picker built on open, a day picked with Enter and removed (five frames)", Micro.Time(pick, 1000),
                "the popover, a calendar of 42 days and their removal, the day written", budget: 40_000);
        });

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            var names = Enumerable.Range(1, 60).Select(i => $"Option {i}").ToArray();
            var items = new ListCollection<string, string>(() => names, static n => n, static n => n);
            var combo = new Combobox<string>(items);
            var ac = new Autocomplete<string>(items) { Mode = AutocompleteMode.Both };
            var options = new Node[60];
            Node input = default, acInput = default;
            using var w = new TestWindow(() => Div().SizeFull().P(20).FlexRow().Gap(260).ItemsStart().Children(
                combo.InputGroup(Div().W(220).H(30).FlexRow().Child(input = combo.Input(TextField()).Flex1().H(24))),
                combo.Popover(() => Div().W(220).P(4).Child(combo.List(
                    Div().MaxH(400).FlexCol().Children(names.Select((n, i) => options[i] = combo.Item(Div().H(24).Child(Text(n)), n)).ToArray()))),
                    keepMounted: true),
                acInput = ac.Input(TextField()).W(220).H(24),
                ac.Popover(() => Div().W(220).P(4).Child(ac.List(
                    Div().MaxH(400).FlexCol().Children(names.Select(n => ac.Item(Div().H(24).Child(Text(n)), n)).ToArray()))),
                    keepMounted: true)));
            int k = 0;

            input.Focus();
            w.Draw();
            Action type = () =>
            {
                if (k++ % 2 == 0)
                {
                    w.Type("1");
                }
                else
                {
                    w.Key(Key.Backspace);
                }
            };
            WarmFor(type, TimeSpan.FromSeconds(1));
            Add("a digit typed into a combo box of 60 options, or erased", Micro.Time(type, 4000),
                "the text (a string), the collection filtered by key, each option hidden or shown, frame", budget: 24);

            while (combo.InputValue.Length > 0)
            {
                w.Key(Key.Backspace);
            }

            if (!combo.Open)
            {
                throw new InvalidOperationException("the combo box's list closed");
            }
            k = 0;
            Action arrow = () => w.Key(k++ % 8 < 4 ? Key.Down : Key.Up);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add("the arrow keys move a combo box's highlight", Micro.Time(arrow, 4000),
                "the old and new option restyled, the field's active descendant, focus kept, frame");

            Action hover = () => w.Hover(k++ % 2 == 0 ? options[0] : options[2]);
            WarmFor(hover, TimeSpan.FromSeconds(1));
            Add("the pointer moves between a combo box's options", Micro.Time(hover, 4000),
                "the old and new option restyled, frame");
            w.Key(Key.Escape).Advance(frame).Advance(frame);

            k = 0;
            Action choose = () =>
            {
                w.Key(Key.Down);
                w.Advance(frame);
                w.Key(k++ % 2 == 0 ? Key.Down : Key.Up).Key(Key.Enter);
                w.Advance(frame);
                w.Advance(frame);
            };
            WarmFor(choose, TimeSpan.FromSeconds(1));
            Add("a combo box opened by Down, an option chosen with Enter", Micro.Time(choose, 2000),
                "opened on the chosen option, the value and the text set, closed; three frames");

            acInput.Focus();
            w.Draw();
            w.Type("o").Key(Key.Down);
            k = 0;
            Action complete = () => w.Key(k++ % 8 < 4 ? Key.Down : Key.Up);
            WarmFor(complete, TimeSpan.FromSeconds(1));
            Add("the arrow keys complete an autocomplete's text with the highlighted option", Micro.Time(complete, 4000),
                "the highlight moved, the field's text the option's (kept from before), frame");
        });

        TestWindow.Run(() =>
        {
            var filter = new MenuFilter();
            string[] names = ["Copy", "Cut", "Paste", "Paste and match style", "Select all", "Delete", "Find", "Find next",
                "Find previous", "Replace", "Spelling", "Check spelling", "Uppercase", "Lowercase", "Capitalise", "Bold",
                "Italic", "Underline", "Strikethrough", "Clear formatting"];
            var menu = new Menu<string>(new ListCollection<string, string>(() => names, static n => n, static n => n)) { Filter = filter };
            Node trigger = default;
            using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().ItemsStart().Children(
                trigger = menu.Trigger(Div().W(80).H(30).Label("Commands")),
                menu.Popover(() => Div().W(220).P(4).FlexCol().Children(
                    menu.Input(TextField()).H(24),
                    menu.List(Div().FlexCol().Children(names.Select(n => menu.Item(Div().H(24).Child(Text(n)), n)).ToArray()))),
                    keepMounted: true)));
            int k = 0;
            w.Click(trigger).Advance(TimeSpan.FromMilliseconds(300));
            Action type = () =>
            {
                if (k++ % 2 == 0)
                {
                    w.Type("s");
                }
                else
                {
                    w.Key(Key.Backspace);
                }
            };
            WarmFor(type, TimeSpan.FromSeconds(1));
            Add("a letter typed into a menu's filter field (20 items), or erased", Micro.Time(type, 4000),
                "the query (a string), the collection filtered by key, each item hidden or shown, frame", budget: 24);

            while (filter.Value.Length > 0)
            {
                w.Key(Key.Backspace);
            }

            w.Type("e");
            k = 0;
            Action arrow = () => w.Key(k++ % 8 < 4 ? Key.Down : Key.Up);
            WarmFor(arrow, TimeSpan.FromSeconds(1));
            Add("the arrow keys move a filtered menu's highlight", Micro.Time(arrow, 4000),
                "the old and new item restyled, the field's active descendant, focus kept, frame");
        });

        {
            var f = TextFilter.Invariant;
            var labels = Enumerable.Range(0, 1000).Select(i => $"Café au lait n° {i}, déjà vu").ToArray();
            int k = 0;
            Action match = () =>
            {
                var q = k++ % 2 == 0 ? "cafe" : "DEJA VU";
                int n = 0;
                foreach (var label in labels)
                {
                    if (f.Contains(label, q))
                    {
                        n++;
                    }
                }

                if (n != 1000)
                {
                    throw new InvalidOperationException("the filter missed");
                }
            };
            Add("the text filter: a query matched in 1,000 options' text (no frame)", Micro.Time(match, 2000),
                "case, accents, spaces and punctuation folded away");
        }

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            var kept = new NavigationMenu();
            var fresh = new NavigationMenu();
            Node products = default, docs = default, freshTrigger = default;
            Node Link(NavigationMenu nav, string text) => nav.Link(Div().W(120).H(24).Child(Text(text)), _ => { });
            Node Panel(NavigationMenu nav, float w, float h, int links)
            {
                var panel = Div().W(w).H(h).P(8).FlexCol();
                for (int i = 0; i < links; i++)
                {
                    panel.Child(Link(nav, "Link " + i));
                }

                return panel;
            }
            Node Nav(NavigationMenu nav, bool keep, params (NavigationMenuItem Item, string Name, Action<Node> Made)[] items)
            {
                var list = nav.List(Div().FlexRow());
                foreach (var (item, name, made) in items)
                {
                    var trigger = item.Trigger(Div().W(100).H(30).Label(name));
                    made(trigger);
                    list.Child(item.Root(Div().Child(trigger)));
                }
                list.Child(nav.Item().Root(Div().Child(Link(nav, "Blog"))));
                return nav.Root(Div().FlexCol().Children(list,
                    nav.Portal(() => nav.Positioner(Div(), new() { SideOffset = 8 }).Child(nav.Popup(Div().Child(nav.Viewport(Div())))),
                        keepMounted: keep)));
            }
            var productsItem = kept.Item(() => Panel(kept, 320, 140, 4), keepMounted: true);
            var docsItem = kept.Item(() => Panel(kept, 220, 100, 3), keepMounted: true);
            var freshItem = fresh.Item(() => Panel(fresh, 320, 140, 4));
            using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(200).ItemsStart().Children(
                Nav(kept, true, (productsItem, "Products", n => products = n), (docsItem, "Docs", n => docs = n)),
                Nav(fresh, false, (freshItem, "More", n => freshTrigger = n))));
            int k = 0;

            w.Click(products);
            Action move = () => { w.Click(k++ % 2 == 0 ? docs : products); w.Advance(frame); w.Advance(frame); };
            WarmFor(move, TimeSpan.FromSeconds(1));
            Add("a navigation menu moved to another trigger's panel by a click (kept panels)", Micro.Time(move, 2000),
                "which way it moved, the popup measured, held, given the new size and freed; three frames");

            products.Focus();
            w.Draw().Key(Key.Enter);
            Action tab = () => w.Tab(backward: k++ % 4 >= 2);
            WarmFor(tab, TimeSpan.FromSeconds(1));
            Add("Tab into and through an open navigation menu's panel", Micro.Time(tab, 4000),
                "the walk taking the popup right after its trigger, focus moved; frame");
            w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(100));

            Action build = () => { w.Click(freshTrigger); w.Advance(frame); w.Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            WarmFor(build, TimeSpan.FromSeconds(2));
            Add("a navigation menu built on open, removed once closed", Micro.Time(build, 400, warmup: 20),
                "its positioner, popup and a panel of four links built; three frames", budget: 8_000);
        });

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            (TestWindow W, Node[] Triggers, Node[] Firsts) Nested(bool inline)
            {
                var nav = new NavigationMenu();
                var sub = new NavigationMenu { Parent = nav, Orientation = Orientation.Vertical };
                var triggers = new Node[2];
                var firsts = new Node[2];
                var items = new NavigationMenuItem[2];
                for (int i = 0; i < 2; i++)
                {
                    int at = i;
                    items[i] = sub.Item(() =>
                    {
                        var panel = Div().W(200).H(100).P(8).FlexCol();
                        for (int l = 0; l < 3; l++)
                        {
                            var link = sub.Link(Div().W(120).H(24).Child(Text("Link " + l)), _ => { });
                            if (l == 0)
                            {
                                firsts[at] = link;
                            }

                            panel.Child(link);
                        }
                        return panel;
                    }, keepMounted: true);
                }
                Node top = default;
                var products = nav.Item(() => sub.Root(Div().FlexRow().Children(
                    sub.List(Div().FlexCol().Children(
                        items[0].Root(Div().Child(triggers[0] = items[0].Trigger(Div().W(100).H(30).Label("Phones")))),
                        items[1].Root(Div().Child(triggers[1] = items[1].Trigger(Div().W(100).H(30).Label("Laptops")))))),
                    inline ? sub.Viewport(Div())
                        : sub.Portal(() => sub.Positioner(Div(), new() { Side = Side.InlineEnd }).Child(
                            sub.Popup(Div().Child(sub.Viewport(Div()))))))), keepMounted: true);
                var w = new TestWindow(() => Div().SizeFull().P(20).Child(nav.Root(Div().FlexCol().Children(
                    nav.List(Div().FlexRow().Child(products.Root(Div().Child(top = products.Trigger(Div().W(100).H(30).Label("Products")))))),
                    nav.Portal(() => nav.Positioner(Div(), new() { SideOffset = 8 }).Child(nav.Popup(Div().Child(nav.Viewport(Div())))),
                        keepMounted: true)))));
                w.Click(top).Click(triggers[0]);
                return (w, triggers, firsts);
            }
            foreach (var inline in new[] { true, false })
            {
                var (w, triggers, firsts) = Nested(inline);
                using (w)
                {
                    int k = 0;
                    Action move = () => { int i = k++ & 1; w.Hover(firsts[i]).Hover(triggers[1 - i]); w.Advance(frame); };
                    WarmFor(move, TimeSpan.FromSeconds(1));
                    Add(inline ? "an in-place nested navigation menu moved by the pointer to its other trigger (kept panels)"
                            : "a nested navigation menu's own popup moved the same way (kept panels)",
                        Micro.Time(move, 2000),
                        inline ? "the pointer from a panel's link onto the other trigger, the panels swapped; frame"
                            : "as in place, the nested popup placed against the new trigger; frame");
                }
            }
        });

        TestWindow.Run(() =>
        {
            var frame = TimeSpan.FromSeconds(1.0 / 60);
            var toasts = new Toasts { Timeout = TimeSpan.FromDays(365) };
            Node before = default;
            using var w = new TestWindow(() => Div().SizeFull().P(20).Children(
                before = Div().W(80).H(30).Label("Before").OnClick(_ => { }),
                toasts.Viewport(Div().Fixed().Left(900).Top(400).W(340).FlexCol().Gap(8), t =>
                    toasts.Root(t, Div().W(340).H(64).P(10).Rounded(8).Bg(th => th.SurfaceRaised).FlexRow()
                        .Transform(() => Transform.Translate(t.SwipeMovement.X, t.SwipeMovement.Y))
                        .Children(
                            Div().Flex1().FlexCol().Children(toasts.Title(t), toasts.Description(t)),
                            toasts.Close(t, Div().W(20).H(20).Label("Close")))))));
            for (int i = 0; i < 3; i++)
            {
                toasts.Add(new ToastOptions { Title = "Saved", Description = "Board " + i });
            }

            w.Advance(frame);
            var inside = new Point(960, 430);
            var outside = new Point(400, 200);
            int k = 0;

            Action hover = () => { w.Hover(k++ % 2 == 0 ? inside : outside); w.Advance(frame); };
            WarmFor(hover, TimeSpan.FromSeconds(1));
            Add("the pointer moves onto a stack of three toasts and off", Micro.Time(hover, 4000),
                "the stack opened and its timers paused, or closed and started again; frame");

            Action swipe = () =>
            {
                w.Window.Dispatch(new MouseMoveEvent(inside));
                w.Window.Dispatch(new MouseDownEvent(inside, MouseButton.Left));
                w.Window.Dispatch(new MouseMoveEvent(inside));
                for (int i = 1; i <= 10; i++)
                {
                    w.Window.Dispatch(new MouseMoveEvent(new Point(inside.X, inside.Y + 3 * i)));
                    w.Advance(frame);
                }
                w.Window.Dispatch(new MouseUpEvent(new Point(inside.X, inside.Y + 30), MouseButton.Left));
                w.Advance(frame);
            };
            WarmFor(swipe, TimeSpan.FromSeconds(1));
            Add("a toast swiped 30 px and let spring back (11 frames)", Micro.Time(swipe, 1000),
                "the drag measured, the toast moved by its transform, then back; no layout");
            w.Hover(outside).Advance(frame);

            Action keys = () => { w.Key(Key.F6); w.Tab(); w.Tab(); w.Tab(); w.Tab(); };
            w.Click(before);
            WarmFor(keys, TimeSpan.FromSeconds(1));
            Add("F6 to a stack of three toasts, Tab to the first, through it and out", Micro.Time(keys, 2000),
                "focus to the stack, which opens and waits, then through the toast and back to where it was; five frames");

            string id = toasts.List[0].Id;
            var changes = new[] { new ToastOptions { Description = "Board.txt is in Documents" }, new ToastOptions { Description = "Board.md is in Documents" } };
            Action update = () => { toasts.Update(id, changes[k++ & 1]); w.Draw(); };
            WarmFor(update, TimeSpan.FromSeconds(1));
            Add("a toast's description changed", Micro.Time(update, 4000),
                "the text written in place and read out (a string, as a screen reader takes one); frame", budget: 160);

            toasts.Close();
            w.Advance(frame).Advance(frame);
            var added = new ToastOptions { Title = "Saved", Description = "Board.txt is in Documents", Timeout = TimeSpan.FromSeconds(1) };
            Action add = () =>
            {
                toasts.Add(added);
                w.Advance(frame);
                w.Advance(TimeSpan.FromSeconds(1));
                w.Advance(frame);
            };
            WarmFor(add, TimeSpan.FromSeconds(2));
            Add("a toast added, read out, timing out after a second and leaving", Micro.Time(add, 200, warmup: 10),
                "its root, title, description and close built and removed; 62 frames", budget: 12_000);
        });

        static void WarmFor(Action op, TimeSpan time)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            while (System.Diagnostics.Stopwatch.GetElapsedTime(start) < time)
            {
                op();
            }
        }

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Components · .NET {Environment.Version}");
        md.AppendLine();
        md.AppendLine("| operation | median µs | allocated per op | note |");
        md.AppendLine("|---|---:|---:|---|");
        foreach (var r in rows)
        {
            md.AppendLine($"| {r.Name} | {r.Us:0.000} | {r.Bytes} B | {r.Note} |");
        }

        Console.WriteLine();
        Console.Write(md);
        Directory.CreateDirectory(o.OutDir);
        File.WriteAllText(Path.Combine(o.OutDir, "components.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "components.md")}");
        if (!o.AllocCheck)
        {
            return true;
        }

        foreach (var line in over)
        {
            Console.WriteLine("ALLOCATED " + line);
        }

        Console.WriteLine(over.Count == 0 ? $"alloc check: {rows.Count} rows within budget" : $"alloc check: {over.Count} rows over budget");
        return over.Count == 0;
    }
}

sealed record Folder(string Path, string Name, Folder[]? Children);

sealed record Person(int Id, string Name, int Commits);
