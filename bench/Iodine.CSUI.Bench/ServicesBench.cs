using Iodine.CSUI;
using Iodine.CSUI.Apps.Signals;
using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

/// <summary>
/// Framework services: reading a context, catching an error in a boundary, state styles, key bindings, a drag
/// with a preview, and switching the theme. Frames run through a window with text on a host with no GPU. Medians
/// of many runs on one thread; allocation is managed bytes per operation.
/// </summary>
static class ServicesBench
{
    sealed record Next;
    sealed record Unused;

    public static void Run(GpuContext gpu, TextSystem text, Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, long Bytes, string Note)>();
        var d = Dispatcher.Current;
        d.UseManualTime();
        var host = new Micro.CpuHost(text);
        var grey = Rgba.Hex(0x333333);
        var blue = Rgba.Hex(0x4C8DFF);

        // ---- context: read under ten owners, from a binding as it runs again
        {
            var ctx = new Context<string>("none");
            var tick = UI.Signal(0);
            int reads = 0;
            var window = SignalWindow.Mount(host, () =>
            {
                Func<Node> inner = () => Div().Bind(() => tick.Value, (n, _) => { if (ctx.Value.Length > 0) { reads++; } });
                for (int i = 0; i < 10; i++)
                {
                    var next = inner;
                    inner = i == 9 ? () => Provide(ctx, "app", next) : () => Div().Show(() => true, next);
                }
                return Div().SizeFull().Child(inner());
            });
            Add("re-run a binding that reads a context ten owners up", Micro.Time(() => tick.Value++, 200_000), "the walk and the frame lookup");
            var plain = UI.Signal(0);
            var w2 = SignalWindow.Mount(host, () => Div().SizeFull().Child(Div().Bind(() => plain.Value, (n, v) => { if (v >= 0) { reads++; } })));
            Add("re-run the same binding without the context", Micro.Time(() => plain.Value++, 200_000), "for comparison");
            window.Dispose();
            w2.Dispose();
        }

        // ---- error boundaries
        {
            var fail = UI.Signal(false);
            var boundaries = Micro.Time(() =>
            {
                var w = SignalWindow.Mount(host, () =>
                {
                    var root = Div().SizeFull();
                    for (int i = 0; i < 100; i++)
                    {
                        root.ErrorBoundary(() => Div().H(4).Child(Text("ok")), static (e, _) => Text("failed"));
                    }

                    return root;
                });
                w.Dispose();
            }, 400, warmup: 20);
            var plain = Micro.Time(() =>
            {
                var w = SignalWindow.Mount(host, () =>
                {
                    var root = Div().SizeFull();
                    for (int i = 0; i < 100; i++)
                    {
                        root.Child(Div().H(4).Child(Text("ok")));
                    }

                    return root;
                });
                w.Dispose();
            }, 400, warmup: 20);
            Add("mount and close 100 boundaries around a row each", boundaries, $"{plain.Us:0} µs for the 100 rows alone");
            Node box = default;
            var window = SignalWindow.Mount(host, () => box = Div().SizeFull().ErrorBoundary(
                () => Div().Child(Text(() => fail.Value ? throw new InvalidOperationException("broken") : "fine")),
                (e, retry) => Div().OnClick(_ => { fail.Value = false; retry(); }).Child(Text("failed"))));
            window.Draw();
            Add("a binding throws: catch it and show the fallback, then retry", Micro.Time(() =>
            {
                fail.Value = true;
                window.Draw();
                fail.Value = false;
                window.Dispatch(new MouseDownEvent(new Point(10, 10), MouseButton.Left));
                window.Dispatch(new MouseUpEvent(new Point(10, 10), MouseButton.Left));
                window.Draw();
            }, 2000, warmup: 50), "two frames and an exception");
            window.Dispose();
        }

        // ---- loading boundaries
        {
            var ready = Reactive.Root(_ => Resource(static _ => Task.FromResult("ok")));
            var boundaries = Micro.Time(() =>
            {
                var w = SignalWindow.Mount(host, () =>
                {
                    var root = Div().SizeFull();
                    for (int i = 0; i < 100; i++)
                    {
                        root.Suspense(() => Div().H(4).Child(Text(() => ready.Value!)), static () => Text("loading"));
                    }

                    return root;
                });
                w.Dispose();
            }, 400, warmup: 20);
            var plain = Micro.Time(() =>
            {
                var w = SignalWindow.Mount(host, () =>
                {
                    var root = Div().SizeFull();
                    for (int i = 0; i < 100; i++)
                    {
                        root.Child(Div().H(4).Child(Text(() => ready.Value!)));
                    }

                    return root;
                });
                w.Dispose();
            }, 400, warmup: 20);
            Add("mount and close 100 loading boundaries around a row each, its data loaded", boundaries, $"{plain.Us:0} µs for the 100 rows alone");
            Add("mount 100 loading boundaries waiting on one load, land it, draw, close", Micro.Time(() =>
            {
                var load = new TaskCompletionSource<string>();
                var w = SignalWindow.Mount(host, () =>
                {
                    var r = Resource(_ => load.Task);
                    var root = Div().SizeFull();
                    for (int i = 0; i < 100; i++)
                    {
                        root.Suspense(() => Div().H(4).Child(Text(() => r.Value ?? "")), static () => Text("loading"));
                    }

                    return root;
                });
                w.Draw();
                load.SetResult("ok");
                d.RunDue();
                w.Draw();
                w.Dispose();
            }, 400, warmup: 20), "each boundary swaps its fallback for its row");
        }

        // ---- state styles
        foreach (bool layout in (ReadOnlySpan<bool>)[false, true])
        {
            var window = SignalWindow.Mount(host, () =>
            {
                var root = Div().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                for (int i = 0; i < 40; i++)
                {
                    var b = Div().W(80).H(30).Bg(grey).Child(Text("Button"));
                    if (layout)
                    {
                        b.Hover(s => s.Bg(blue).Px(6));
                    }
                    else
                    {
                        b.Hover(s => s.Bg(blue));
                    }

                    root.Child(b);
                }
                return root;
            });
            window.Draw();
            var spots = Spots(window);
            int k = 0;
            Add(layout ? "frame: the pointer moves to the next of 40 buttons, whose hover style pads it"
                       : "frame: the pointer moves to the next of 40 buttons with a hover style",
                Micro.Time(() =>
                {
                    window.Dispatch(new MouseMoveEvent(spots[k++ % 40]));
                    window.Draw();
                }, 4000), layout ? "layout and repaint" : "two quads restyled, no repaint");
            window.Dispose();
        }
        {
            var window = SignalWindow.Mount(host, () =>
            {
                var root = Div().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                for (int i = 0; i < 40; i++)
                {
                    root.Child(Div().W(80).H(30).Bg(grey).HoverBg(blue).Child(Text("Button")));
                }

                return root;
            });
            window.Draw();
            var spots = Spots(window);
            int k = 0;
            Add("frame: the same, with HoverBg (decided at paint)", Micro.Time(() =>
            {
                window.Dispatch(new MouseMoveEvent(spots[k++ % 40]));
                window.Draw();
            }, 4000), "for comparison");
            window.Dispose();
        }

        // ---- transitions: colours that move over 120 ms, 16 ms a frame. Each design two ways: the built-in
        // transition table, and a tween per button bound to its background (what an app would write by hand).
        {
            long frame = System.Diagnostics.Stopwatch.Frequency / 1000 * 16;
            var length = TimeSpan.FromMilliseconds(120);
            var on = UI.Signal(false);
            Node Buttons(bool table, bool hover)
            {
                var root = Div().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                for (int i = 0; i < 40; i++)
                {
                    var b = Div().W(80).H(30).Child(Text("Button"));
                    if (table)
                    {
                        if (hover)
                        {
                            b.Bg(grey).Hover(s => s.Bg(blue));
                        }
                        else
                        {
                            b.Bg(() => on.Value ? blue : grey);
                        }

                        b.Transition(StyleProps.Background, length);
                    }
                    else
                    {
                        var hovered = UI.Signal(false);
                        var bg = hover ? UI.Tween(() => hovered.Value ? blue : grey, length) : UI.Tween(() => on.Value ? blue : grey, length);
                        b.Bg(() => bg.Value);
                        if (hover)
                        {
                            b.OnHover(h => hovered.Value = h);
                        }
                    }
                    root.Child(b);
                }
                return root;
            }
            Add("mount and close 40 buttons with a hover colour that jumps", Micro.Time(() =>
            {
                var w = SignalWindow.Mount(host, () =>
                {
                    var root = Div().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                    for (int i = 0; i < 40; i++)
                    {
                        root.Child(Div().W(80).H(30).Bg(grey).Hover(s => s.Bg(blue)).Child(Text("Button")));
                    }

                    return root;
                });
                w.Draw();
                w.Dispose();
            }, 400, warmup: 20), "for comparison");
            foreach (bool table in (ReadOnlySpan<bool>)[true, false])
            {
                string name = table ? "transition table" : "a tween per button";
                Add($"mount and close 40 buttons whose hover colour moves: {name}", Micro.Time(() =>
                {
                    var w = SignalWindow.Mount(host, () => Buttons(table, hover: true));
                    w.Draw();
                    w.Dispose();
                }, 400, warmup: 20), table ? "one table entry per button" : "a signal, a tween, an effect and a binding per button");

                var window = SignalWindow.Mount(host, () => Buttons(table, hover: false));
                window.Draw();
                int k = 0;
                Add($"frame: 40 colours moving together: {name}", Micro.Time(() =>
                {
                    d.UseManualTime(d.Now + frame);
                    if (k++ % 8 == 0)
                    {
                        on.Value = !on.Value;   // a new target every 128 ms: moving 7 frames of 8
                    }

                    window.Draw();
                }, 4000), table ? "restyled in place" : "40 bindings re-run, restyled in place");
                window.Dispose();

                window = SignalWindow.Mount(host, () => Buttons(table, hover: true));
                window.Draw();
                var spots = Spots(window);
                k = 0;
                Add($"frame: the pointer on each button for 4 frames: {name}", Micro.Time(() =>
                {
                    d.UseManualTime(d.Now + frame);
                    if (k++ % 4 == 0)
                    {
                        window.Dispatch(new MouseMoveEvent(spots[k / 4 % 40]));
                    }

                    window.Draw();
                }, 4000), table ? "the one left turns back as quickly as it came" : "the one left turns back over the whole time");
                window.Dispose();
            }
        }

        // ---- focus: Tab walks 40 focusable buttons, each showing a focus ring while focused from the keyboard
        {
            var window = SignalWindow.Mount(host, () =>
            {
                var root = Div().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                for (int i = 0; i < 40; i++)
                {
                    root.Child(Div().W(80).H(30).Bg(grey).Rounded(6).Focusable().Child(Text("Button")));
                }

                return root;
            });
            window.Draw();
            Add("frame: Tab moves focus to the next of 40 buttons", Micro.Time(() =>
            {
                window.Dispatch(new KeyDownEvent(Key.Tab));
                window.Draw();
            }, 4000), "the rings restyled in place");
            window.Dispose();
        }

        // ---- key bindings
        {
            var keymap = new Keymap();
            for (int i = 0; i < 100; i++)
            {
                keymap.Bind($"ctrl-shift-{(char)('a' + i % 26)}", new Unused(), i % 2 == 0 ? "Other" : null);
            }

            keymap.Bind("down", new Next(), "List");
            int count = 0;
            Node field = default;
            var window = SignalWindow.Mount(host, () =>
            {
                Node inner = field = Div().W(100).H(40).Focusable();
                for (int i = 0; i < 10; i++)
                {
                    inner = Div().Child(inner);
                }

                return Div().SizeFull().KeyContext("List").OnAction<Next>(_ => count++).Child(inner);
            });
            window.Keymap = keymap;
            window.Draw();
            field.Focus();
            Add("a key press matched against 101 bindings, its action handled 11 nodes up", Micro.Time(() => window.Dispatch(new KeyDownEvent(Key.Down)), 200_000),
                "no frame");
            window.Dispose();
        }
        {
            // The same, with context expressions: names, values and what holds what, five contexts on the path.
            var keymap = new Keymap();
            for (int i = 0; i < 100; i++)
            {
                keymap.Bind($"ctrl-shift-{(char)('a' + i % 26)}", new Unused(), i % 2 == 0 ? "Other && mode == insert" : "Workspace > Pane");
            }

            keymap.Bind("down", new Next(), "Workspace > List && (mode == normal || mode == visual) && !Editor");
            int count = 0;
            Node field = default;
            var window = SignalWindow.Mount(host, () =>
            {
                Node inner = field = Div().W(100).H(40).Focusable();
                for (int i = 0; i < 10; i++)
                {
                    inner = i % 3 == 0 ? Div().KeyContext("Pane").Child(inner) : Div().Child(inner);
                }

                return Div().SizeFull().KeyContext("Workspace").Child(
                    Div().KeyContext("List").KeyContext("mode", "normal").OnAction<Next>(_ => count++).Child(inner));
            });
            window.Keymap = keymap;
            window.Draw();
            field.Focus();
            Add("the same with context expressions, five contexts on the path", Micro.Time(() => window.Dispatch(new KeyDownEvent(Key.Down)), 200_000),
                "no frame");
            window.Dispose();
        }

        // ---- drag and drop
        {
            Node source = default;
            var window = SignalWindow.Mount(host, () =>
            {
                var root = Div().SizeFull().Flex().FlexWrap().Gap(8).P(8);
                root.Child(source = Div().W(80).H(40).Bg(grey).Draggable(() => "card", c => Div().W(80).H(40).Bg(blue).Rounded(6).Child(Text(c))));
                for (int t = 0; t < 30; t++)
                {
                    root.Child(Div().W(100).H(100).Bg(grey).OnDrop<string>((_, _) => { }).DragOver(s => s.Bg(blue)));
                }

                return root;
            });
            window.Draw();
            var start = new Point(source.WindowPosition.X + 10, source.WindowPosition.Y + 10);
            window.Dispatch(new MouseDownEvent(start, MouseButton.Left));
            window.Dispatch(new MouseMoveEvent(new Point(start.X + 40, start.Y)));
            window.Draw();
            int k = 0;
            Add("frame: a card dragged with a preview over 30 drop targets", Micro.Time(() =>
            {
                window.Dispatch(new MouseMoveEvent(new Point(140 + k++ * 7 % 1000, 60 + k / 40 % 3 * 108)));
                window.Draw();
            }, 4000), "a repaint: the preview moves");
            window.Dispose();
        }

        // ---- themes
        foreach (var (withText, labelled) in (ReadOnlySpan<(bool, bool)>)[(false, false), (true, false), (true, true)])
        {
            var window = SignalWindow.Mount(host, () =>
            {
                var root = Div().SizeFull().Bg(t => t.Background).P(8);
                for (int r = 0; r < 1000; r++)
                {
                    var row = Div().H(1).Bg(t => t.Surface);
                    if (withText)
                    {
                        row.TextColor(t => t.Text);
                    }

                    if (labelled)
                    {
                        row.H(16).Child(Text("Row"));
                    }

                    root.Child(row);
                }
                return root;
            });
            window.Draw();
            Add(labelled ? "frame: as above, each row holding a label"
                : withText ? "frame: light ↔ dark under 1,000 rows that bind a background and a text colour"
                : "frame: light ↔ dark under 1,000 rows that bind a background token", Micro.Time(() =>
            {
                Themes.Mode = Themes.Mode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
                window.Draw();
            }, 400, warmup: 20), labelled ? "the labels on screen take the colour in place" : withText ? "2,001 bindings; nothing under the rows draws text, so no repaint" : "1,001 bindings; backgrounds restyle in place");
            window.Dispose();
            Themes.Mode = ThemeMode.System;
        }
        d.UseRealTime();

        // The services page on the GPU: hovered, cards dragged between columns, the theme switched by its shortcut.
        using (var gpuHost = new HeadlessHost(gpu, text, new Size(1280, 800), 2f))
        using (var page = new SignalsServicesApp(gpuHost))
        {
            page.Draw();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int tick = 0;
            var frameTimes = new List<double>();
            while (sw.ElapsedMilliseconds < 3000)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                page.Poke(tick++);
                if (page.Draw())
                {
                    frameTimes.Add(System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                }
            }
            frameTimes.Sort();
            rows.Add(("GPU frame: the services page, hovered, dragged and re-themed", frameTimes[frameTimes.Count / 2] * 1000, 0,
                $"p95 {frameTimes[frameTimes.Count * 95 / 100]:0.00} ms, max {frameTimes[^1]:0.00} ms, over the {frameTimes.Count:N0} of {tick:N0} ticks that drew"));
            if (page.Window.IsDragging)
            {
                page.Window.CancelDrag();
            }

            Directory.CreateDirectory(o.OutDir);
            foreach (var mode in (ReadOnlySpan<ThemeMode>)[ThemeMode.Light, ThemeMode.Dark])
            {
                Themes.Mode = mode;
                // A card picked up from the first column and held over the second.
                var from = page.ColumnNode(0).WindowPosition;
                var to = page.ColumnNode(1).WindowPosition;
                page.Dispatch(new MouseDownEvent(new Point(from.X + 40, from.Y + 52), MouseButton.Left));
                page.Dispatch(new MouseMoveEvent(new Point(to.X + 60, to.Y + 140)));
                page.Dispatch(new MouseMoveEvent(new Point(to.X + 70, to.Y + 150)));
                page.Draw();
                var shot = Path.Combine(o.OutDir, $"services-{mode.ToString().ToLowerInvariant()}.png");
                gpuHost.SavePng(shot);
                Console.WriteLine($"Wrote {shot}");
                page.Window.CancelDrag();
                page.Dispatch(new MouseUpEvent(new Point(to.X + 70, to.Y + 150), MouseButton.Left));
            }
            Themes.Mode = ThemeMode.System;
        }

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Services · .NET {Environment.Version}");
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
        File.WriteAllText(Path.Combine(o.OutDir, "services.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "services.md")}");

        void Add(string name, (double Us, long Bytes) t, string note = "") => rows.Add((name, t.Us, t.Bytes, note));

        // A point inside each of the root's children, wherever layout put them (wrapped lines stretch to the height).
        static Point[] Spots(SignalWindow w)
        {
            var spots = new List<Point>();
            foreach (var c in w.Root.ChildNodes)
            {
                spots.Add(c.WindowPosition + new Point(10, 10));
            }

            return [.. spots];
        }
    }
}
