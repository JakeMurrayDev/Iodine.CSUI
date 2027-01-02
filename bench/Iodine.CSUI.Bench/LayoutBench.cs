using Iodine.CSUI;
using Iodine.CSUI.Examples;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Bench;

/// <summary>
/// Layout beyond single-line flex. The algorithms alone, on a bare layout tree whose leaves have fixed sizes:
/// a column of rows (single-line flex, for comparison), a wrapping row, grids with fr, auto-fill and
/// content-sized columns. Then frames through a window with text (no GPU): tags rewrapping and cards
/// regridding as their width changes, and virtual lists (mounting, scrolling, jumping) against a list that
/// makes every row. Medians of many runs on one thread; allocation is managed bytes per operation. Also
/// writes a render of the layout page, scrolled partway down its message list.
/// </summary>
static class LayoutBench
{
    sealed class FixedLeaves : ILeafMeasure
    {
        public Size Measure(LayoutTree tree, int node, int payload, float availableWidth)
        {
            int perLine = float.IsFinite(availableWidth) ? Math.Max(1, (int)((availableWidth + 4) / 44)) : payload;
            perLine = Math.Min(perLine, payload);
            return new Size(perLine * 44 - 4, (payload + perLine - 1) / perLine * 16);
        }
    }

    public static void Run(GpuContext gpu, TextSystem text, Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, long Bytes, string Note)>();
        var d = Dispatcher.Current;

        {
            var t = new LayoutTree { Measurer = new FixedLeaves() };
            int Node(Style s, int words = 0)
            {
                int id = t.Alloc();
                t.SetStyle(id, s);
                if (words > 0)
                {
                    t.SetLeaf(id, words);
                }

                return id;
            }
            int Tree(Style root, int count, Func<int, int> child)
            {
                int r = Node(root);
                for (int i = 0; i < count; i++)
                {
                    t.AppendChild(r, child(i));
                }

                return r;
            }
            (double, long) Full(int root, float w, float h) => Micro.Time(() =>
            {
                t.MarkDirty(root);
                MarkAll(t, root);
                FlexLayout.Compute(t, root, new Size(w, h));
            }, 400, warmup: 40);

            int column = Tree(new Style(), 1000, _ =>
            {
                int row = Node(new Style { Direction = FlexDirection.Row, Height = 28, AlignItems = Align.Center, ColumnGap = 8, Padding = Edges.All(4) });
                for (int c = 0; c < 4; c++)
                {
                    t.AppendChild(row, Node(new Style { FlexGrow = c == 1 ? 1 : 0 }, words: 1 + c % 2));
                }

                t.AppendChild(row, Node(new Style { Width = 16, Height = 16 }));
                return row;
            });
            Add("lay out a column of 1,000 rows of 5 (single-line flex)", Full(column, 1200, 800), "6,001 nodes");

            int marker = Node(new Style { Position = Position.Absolute, Width = 20, Height = 20, Inset = Edges.All(0) });
            int page = Tree(new Style { Direction = FlexDirection.Row, AlignItems = Align.Start }, 1, _ => Tree(new Style(), 2, i => i == 0 ? Tree(new Style(), 1000, _ => Node(new Style { Height = 28 }, words: 1)) : marker));
            Add("a box out of the flow moves beside 1,000 rows", Micro.Time(() =>
            {
                ref var at = ref t.MutableStyle(marker);
                at.Inset = at.Inset with { Top = at.Inset.Top + 1 };
                t.MarkDirty(marker);
                FlexLayout.Compute(t, page, new Size(1200, 800));
            }, 4000, warmup: 400), "the rows are kept as they are laid out");

            int nested = Node(new Style { AlignItems = Align.Start });
            {
                int inner = Node(new Style(), words: 6);
                for (int i = 0; i < 16; i++)
                {
                    int box = Node(new Style { Direction = i % 2 == 0 ? FlexDirection.Row : FlexDirection.Column, Padding = Edges.All(2) });
                    t.AppendChild(box, inner);
                    inner = box;
                }
                t.AppendChild(nested, inner);
            }
            Add("lay out 16 boxes nested in each other, each sized by what it holds", Full(nested, 1200, 800), "18 nodes");

            int wrap = Tree(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, RowGap = 6, ColumnGap = 6 }, 1000,
                i => Node(new Style { Padding = new Edges(8, 4, 8, 4) }, words: 1 + i % 3));
            Add("lay out a wrapping row of 1,000 tags", Full(wrap, 1200, 800), "about 30 lines");

            int frGrid = Tree(new Style { Display = Display.Grid, Columns = GridTracks.Repeat(6, GridTrack.Fr()), RowGap = 8, ColumnGap = 8 }, 1000,
                i => Node(new Style { Padding = Edges.All(8) }, words: 1 + i % 4));
            Add("lay out a grid of 1,000 cards in 6 fr columns", Full(frGrid, 1200, 800), "rows sized by content");

            int fillGrid = Tree(new Style { Display = Display.Grid, Columns = GridTracks.Fill(160), RowGap = 8, ColumnGap = 8 }, 1000,
                _ => Node(new Style { AspectRatio = 1 }));
            Add("lay out a grid of 1,000 square cards, columns to fill", Full(fillGrid, 1200, 800), "7 columns");

            int autoGrid = Tree(new Style
            {
                Display = Display.Grid,
                ColumnGap = 12,
                Columns = GridTracks.Of(GridTrack.Auto, GridTrack.Fr(), GridTrack.Auto, GridTrack.Auto),
            }, 1000, i => Node(new Style(), words: 1 + (i * 7) % 5));
            Add("lay out a 250 × 4 table grid, 3 columns sized by content", Full(autoGrid, 1200, 800), "each cell measured narrowest and widest");

            int flatTable = Tree(new Style { Display = Display.Grid, ColumnGap = 12, RowGap = 4, Columns = GridTracks.Of(GridTrack.Auto, GridTrack.Fr()) }, 1000,
                i => Node(new Style(), words: 1 + (i * 7) % 4));
            Add("lay out a 500 × 2 label and value grid, cells in the grid", Full(flatTable, 1200, 800), "the label column sized by content");
            int subTable = Tree(new Style { Display = Display.Grid, ColumnGap = 12, RowGap = 4, Columns = GridTracks.Of(GridTrack.Auto, GridTrack.Fr()) }, 500, i =>
            {
                int row = Node(new Style { Display = Display.Grid, Columns = GridTracks.Subgrid, GridColumn = new(0, 2) });
                t.AppendChild(row, Node(new Style(), words: 1 + (i * 14) % 4));
                t.AppendChild(row, Node(new Style(), words: 1 + (i * 14 + 7) % 4));
                return row;
            });
            Add("lay out the same, each row a subgrid of its two cells", Full(subTable, 1200, 800), "rows line up with the grid's columns");
            int nestTable = Tree(new Style { Display = Display.Grid, ColumnGap = 12, RowGap = 4, Columns = GridTracks.Of(GridTrack.Fr()) }, 500, i =>
            {
                int row = Node(new Style { Display = Display.Grid, ColumnGap = 12, Columns = GridTracks.Of(GridTrack.Auto, GridTrack.Fr()) });
                t.AppendChild(row, Node(new Style(), words: 1 + (i * 14) % 4));
                t.AppendChild(row, Node(new Style(), words: 1 + (i * 14 + 7) % 4));
                return row;
            });
            Add("lay out the same, each row a grid of its own two columns", Full(nestTable, 1200, 800), "rows do not line up");

            GridPlacement Spans(int i) => new(0, (short)(i % 7 == 0 ? 3 : i % 3 == 0 ? 2 : 1));
            int sparse = Tree(new Style { Display = Display.Grid, Columns = GridTracks.Repeat(6, GridTrack.Fr()), RowGap = 8, ColumnGap = 8 }, 1000,
                i => Node(new Style { GridColumn = Spans(i), Height = 40 }));
            Add("lay out 1,000 cards of mixed spans in 6 columns, in order", Full(sparse, 1200, 800), "holes left where a wide card does not fit");
            int dense = Tree(new Style { Display = Display.Grid, Columns = GridTracks.Repeat(6, GridTrack.Fr()), AutoFlow = GridAutoFlow.RowDense, RowGap = 8, ColumnGap = 8 }, 1000,
                i => Node(new Style { GridColumn = Spans(i), Height = 40 }));
            Add("lay out the same, packed densely", Full(dense, 1200, 800), "each card searches from the top");

            var named = GridTracks.Named("a", GridTrack.Fr(), "b", GridTrack.Fr(), "c", GridTrack.Fr(), "d", GridTrack.Fr(), "e");
            string[] lines = ["a", "b", "c", "d", "e"];
            int byName = Tree(new Style { Display = Display.Grid, Columns = named, ColumnGap = 8 }, 1000,
                i => Node(new Style { GridColumn = GridPlacement.Lines(lines[i % 4], lines[i % 4 + 1]), Height = 20 }));
            Add("lay out 1,000 items in 4 columns, placed by named lines", Full(byName, 1200, 800), "names found per item");
            int byNumber = Tree(new Style { Display = Display.Grid, Columns = GridTracks.Repeat(4, GridTrack.Fr()), ColumnGap = 8 }, 1000,
                i => Node(new Style { GridColumn = new((short)(i % 4 + 1), 1), Height = 20 }));
            Add("lay out the same, placed by number", Full(byNumber, 1200, 800), "");
        }

        d.UseManualTime();
        long frame = Dispatcher.Ticks(TimeSpan.FromSeconds(1 / 60.0));
        var host = new Micro.CpuHost(text);
        var blue = Rgba.Hex(0x4C8DFF);
        {
            var width = UI.Signal(900f);
            var window = SignalWindow.Mount(host, () =>
            {
                var tags = UI.Div().Flex().FlexWrap().Gap(6).P(8);
                Reactive.Bind(tags, () => width.Value, static (n, w) => n.StyleRef.Width = w);
                for (int i = 0; i < 200; i++)
                {
                    tags.Child(UI.Div().Px(8).Py(4).Bg(blue).Rounded(10).Child(UI.Text(i % 3 == 0 ? "tag" : i % 3 == 1 ? "a longer tag" : "#42")));
                }

                return UI.Div().SizeFull().ItemsStart().Child(tags);
            });
            window.Draw();
            int k = 0;
            Add("frame: 200 tags rewrap as their width changes", Micro.Time(() =>
            {
                width.Value = 600 + (k++ % 20) * 20;
                window.Draw();
            }, 2000), "layout and repaint");
            window.Dispose();
        }
        {
            var width = UI.Signal(900f);
            var window = SignalWindow.Mount(host, () =>
            {
                var grid = UI.Div().GridColsFill(140).Gap(8).P(8);
                Reactive.Bind(grid, () => width.Value, static (n, w) => n.StyleRef.Width = w);
                for (int i = 0; i < 120; i++)
                {
                    grid.Child(UI.Div().AspectVideo().Bg(blue).Rounded(6).P(8).Child(UI.Text("Card " + i)));
                }

                return UI.Div().SizeFull().ItemsStart().Child(grid);
            });
            window.Draw();
            int k = 0;
            Add("frame: 120 cards regrid as their width changes", Micro.Time(() =>
            {
                width.Value = 600 + (k++ % 20) * 30;
                window.Draw();
            }, 2000), "columns to fill, 16:9 cards");
            window.Dispose();
        }

        foreach (var (how, move) in (ReadOnlySpan<(string, Func<Node, Func<float>, Node>)>)
        [
            ("a bound Top", static (n, at) => n.Top(at)),
            ("a bound transform", static (n, at) => n.Top(0).Transform(() => Transform.Translate(0, at()))),
        ])
        {
            var down = UI.Signal(0f);
            var window = SignalWindow.Mount(host, () =>
            {
                var page = UI.Div().SizeFull().FlexRow().ItemsStart();
                for (int i = 0; i < 10; i++)
                {
                    page.Child(Rows(20));
                }

                return page.Child(move(Rows(20).Absolute().Left(0).Bg(blue), () => down.Value));
            });
            window.Draw();
            int k = 0;
            Add($"frame: a card of 20 rows over 200 moves by {how}", Micro.Time(() =>
            {
                down.Value = k++ % 200;
                window.Draw();
            }, 4000, warmup: 400), "the card is out of the flow");
            window.Dispose();

            static Node Rows(int count)
            {
                var rows = UI.Div().FlexCol().Gap(4);
                for (int i = 0; i < count; i++)
                {
                    rows.Child(UI.Div().Flex().Gap(8).Children(UI.Text("Row " + i), UI.Div().Flex1(), UI.Text("12")));
                }

                return rows;
            }
        }

        var labels = new string[100_000];
        for (int i = 0; i < labels.Length; i++)
        {
            labels[i] = "Row " + i;
        }

        Node Row(Func<string> label) => UI.Div().H(24).Px(8).Flex().ItemsCenter().Child(UI.Text(label));
        {
            Add("mount and draw a 100,000-row virtual list", Micro.Time(() =>
            {
                var w = SignalWindow.Mount(host, () => UI.Div().SizeFull().Child(
                    UI.VirtualList<string>(() => labels, 24, r => Row(() => r.Item)).W(400).H(600)));
                w.Draw();
                w.Dispose();
            }, 200, warmup: 10), $"{CountNodes(() => UI.VirtualList<string>(() => labels, 24, r => Row(() => r.Item)).W(400).H(600), host)} nodes");
            var few = labels.AsSpan(0, 10_000).ToArray();
            Add("mount and draw 10,000 rows made with For", Micro.Time(() =>
            {
                var w = SignalWindow.Mount(host, () => UI.Div().SizeFull().Child(
                    UI.Div().W(400).H(600).OverflowYScroll().For(() => few, s => Row(() => s))));
                w.Draw();
                w.Dispose();
            }, 10, warmup: 2), $"{CountNodes(() => UI.Div().W(400).H(600).OverflowYScroll().For(() => few, s => Row(() => s)), host)} nodes");
        }
        foreach (bool mixed in (ReadOnlySpan<bool>)[false, true])
        {
            VirtualList<string> list = null!;
            var window = SignalWindow.Mount(host, () => UI.Div().SizeFull().Child(
                list = UI.VirtualList<string>(() => labels, 24, r =>
                {
                    var row = Row(() => r.Item);
                    if (mixed)
                    {
                        Reactive.Bind(row, () => 24f + r.Index % 3 * 12, static (n, h) => n.StyleRef.Height = h);
                    }

                    return row;
                }).W(400).H(600)));
            window.Draw();
            var at = new Point(100, 300);
            int k = 0;
            var scroll = Micro.Time(() =>
            {
                window.Dispatch(new ScrollWheelEvent(at, new Point(0, k++ % 2000 < 1000 ? -7 : 7), Precise: true));
                window.Draw();
            }, 4000, warmup: 400);
            Add(mixed ? "frame: virtual list of three row heights scrolls 7 px" : "frame: virtual list scrolls 7 px",
                scroll, "rows reused every 3 or 4 frames");
            if (!mixed)
            {
                var rng = new Random(7);
                Add("frame: virtual list jumps to an index (ScrollToIndex)", Micro.Time(() =>
                {
                    list.ScrollToIndex(rng.Next(labels.Length), ScrollAlign.Start);
                    window.Draw();
                }, 2000), "every row rebound");
            }
            window.Dispose();
        }
        {
            var open = UI.RowState(false, (string s) => s);
            for (int i = 0; i < labels.Length; i += 10)
            {
                open[labels[i]] = true;
            }

            var window = SignalWindow.Mount(host, () => UI.Div().SizeFull().Child(
                UI.VirtualList<string>(() => labels, 24, r =>
                {
                    var row = Row(() => r.Item);
                    var on = open.For(r);
                    Reactive.Bind(row, () => on.Value, static (n, v) => n.StyleRef.Background = v ? Rgba.Hex(0xE8F0FF) : default);
                    return row;
                }).W(400).H(600)));
            window.Draw();
            var at = new Point(100, 300);
            int k = 0;
            Add("frame: the same, each row keeping a value per item (RowState)", Micro.Time(() =>
            {
                window.Dispatch(new ScrollWheelEvent(at, new Point(0, k++ % 2000 < 1000 ? -7 : 7), Precise: true));
                window.Draw();
            }, 4000, warmup: 400), "saved and loaded as rows are reused");
            window.Dispose();
        }
        {
            var window = SignalWindow.Mount(host, () => UI.Div().SizeFull().Child(
                UI.VirtualList<string>(() => labels, 80, r => UI.Div().W(80).Px(8).Flex().ItemsCenter().Child(UI.Text(() => r.Item)),
                    orientation: Orientation.Horizontal).W(600).H(100)));
            window.Draw();
            var at = new Point(300, 50);
            int k = 0;
            Add("frame: horizontal virtual list scrolls 7 px", Micro.Time(() =>
            {
                window.Dispatch(new ScrollWheelEvent(at, new Point(k++ % 2000 < 1000 ? -7 : 7, 0), Precise: true));
                window.Draw();
            }, 4000, warmup: 400), "items 80 px wide, reused every 11 or 12 frames");
            window.Dispose();
        }
        {
            var width = UI.Signal(600f);
            var window = SignalWindow.Mount(host, () => UI.Div().SizeFull().ItemsStart().Child(
                UI.VirtualList<string>(() => labels, 60, r => UI.Div().H(60).P(8).Child(UI.Text(() => r.Item)))
                    .Node.GridColsFill(120).Gap(8).H(600).Bind(() => width.Value, static (n, w) => n.StyleRef.Width = w)));
            window.Draw();
            var at = new Point(300, 300);
            int k = 0;
            Add("frame: virtual grid of 100,000 cards scrolls 7 px", Micro.Time(() =>
            {
                window.Dispatch(new ScrollWheelEvent(at, new Point(0, k++ % 2000 < 1000 ? -7 : 7), Precise: true));
                window.Draw();
            }, 4000, warmup: 400), "4 cards a line, a line reused every 9 or 10 frames");
            Add("frame: the same, its width crossing a column", Micro.Time(() =>
            {
                width.Value = k++ % 2 == 0 ? 500 : 600;
                window.Draw();
            }, 1000, warmup: 100), "from 4 columns to 3 and back");
            window.Dispose();
        }
        {
            var few = labels.AsSpan(0, 10_000).ToArray();
            var window = SignalWindow.Mount(host, () => UI.Div().SizeFull().Child(
                UI.Div().W(400).H(600).OverflowYScroll().For(() => few, s => Row(() => s))));
            window.Draw();
            var at = new Point(100, 300);
            int k = 0;
            Add("frame: 10,000 rows made with For scroll 7 px", Micro.Time(() =>
            {
                window.Dispatch(new ScrollWheelEvent(at, new Point(0, k++ % 2000 < 1000 ? -7 : 7), Precise: true));
                window.Draw();
            }, 4000, warmup: 400), "a repaint, no layout");
            window.Dispose();
        }
        foreach (bool sticky in (ReadOnlySpan<bool>)[false, true])
        {
            var window = SignalWindow.Mount(host, () =>
            {
                var list = UI.Div().W(400).H(600).OverflowYScroll();
                for (int s = 0; s < 50; s++)
                {
                    var heading = UI.Div().H(28).FlexNone().Bg(Rgba.Hex(0xDDE3EA)).Child(UI.Text("Section"));
                    var section = UI.Div().FlexNone().FlexCol().Child(sticky ? heading.Sticky(top: 0) : heading);
                    for (int i = 0; i < 20; i++)
                    {
                        section.Child(Row(() => "row"));
                    }

                    list.Child(section);
                }

                return UI.Div().SizeFull().Child(list);
            });
            window.Draw();
            var at = new Point(100, 300);
            int k = 0;
            Add($"frame: 1,000 rows in 50 sections scroll 7 px, headings {(sticky ? "sticky" : "not sticky")}", Micro.Time(() =>
            {
                window.Dispatch(new ScrollWheelEvent(at, new Point(0, k++ % 2000 < 1000 ? -7 : 7), Precise: true));
                window.Draw();
            }, 4000, warmup: 400), sticky ? "the heading in view moved as it paints" : "for comparison");
            window.Dispose();
        }
        {
            var conventions = PlatformConventions.Current;
            PlatformConventions.Current = conventions with { ElasticScroll = true };
            var window = SignalWindow.Mount(host, () =>
            {
                var list = UI.Div().W(400).H(600).OverflowYScroll();
                for (int i = 0; i < 60; i++)
                {
                    list.Child(Row(() => "row"));
                }

                return UI.Div().SizeFull().Child(list);
            });
            window.Draw();
            var at = new Point(100, 300);
            window.Dispatch(new ScrollWheelEvent(at, new Point(0, 40), Precise: true) { Phase = ScrollPhase.Changed });
            window.Draw();
            int k = 0;
            Add("frame: a list pulled past its top stretches further and back", Micro.Time(() =>
            {
                window.Dispatch(new ScrollWheelEvent(at, new Point(0, k++ % 20 < 10 ? 7 : -7), Precise: true) { Phase = ScrollPhase.Changed });
                window.Draw();
            }, 4000, warmup: 400), "a repaint, no layout");
            window.Dispose();
            PlatformConventions.Current = conventions;
        }
        {
            var zoom = UI.Signal(1f);
            var window = SignalWindow.Mount(host, () =>
            {
                var map = UI.Div().W(600).H(400).Flex().FlexWrap().Transform(() => Transform.Scale(zoom.Value))
                    .OnPinch(p =>
                    {
                        zoom.Value = Math.Clamp(zoom.Value * p.Scale, 0.5f, 2f);
                        return true;
                    });
                for (int i = 0; i < 100; i++)
                {
                    map.Child(UI.Div().W(50).H(30).Bg(Rgba.Hex(0x4C8DFF)));
                }

                return UI.Div().SizeFull().Child(map);
            });
            window.Draw();
            var at = new Point(300, 200);
            window.Dispatch(new PinchEvent(at, 1, PinchPhase.Began));
            int k = 0;
            Add("frame: a pinch scales a map of 100 boxes", Micro.Time(() =>
            {
                window.Dispatch(new PinchEvent(at, k++ % 40 < 20 ? 1.01f : 0.99f, PinchPhase.Changed));
                window.Draw();
            }, 4000, warmup: 400), "its layer moved in place");
            window.Dispose();
        }
        d.UseRealTime();

        using (var gpuHost = new HeadlessHost(gpu, text, new Size(1280, 800), 2f))
        using (var page = new SignalsLayoutApp(gpuHost))
        {
            page.Draw();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int tick = 0;
            var frameTimes = new List<double>();
            while (sw.ElapsedMilliseconds < 3000)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                page.Poke(tick++);
                page.Draw();
                frameTimes.Add(System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            }
            frameTimes.Sort();
            rows.Add(("GPU frame: the layout page, its message list wheeled and jumping", frameTimes[frameTimes.Count / 2] * 1000, 0,
                $"p95 {frameTimes[frameTimes.Count * 95 / 100]:0.00} ms, max {frameTimes[^1]:0.00} ms, over {tick:N0} frames"));
            page.List.ScrollToIndex(1234, ScrollAlign.Start);
            page.Draw();
            Directory.CreateDirectory(o.OutDir);
            var shot = Path.Combine(o.OutDir, "layout.png");
            gpuHost.SavePng(shot);
            Console.WriteLine($"Wrote {shot}");
        }

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Layout · .NET {Environment.Version}");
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
        File.WriteAllText(Path.Combine(o.OutDir, "layout.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "layout.md")}");

        void Add(string name, (double Us, long Bytes) t, string note = "") => rows.Add((name, t.Us, t.Bytes, note));
    }

    /// <summary>Invalidate every node's cached layout, so a run lays out the whole tree.</summary>
    static void MarkAll(LayoutTree t, int id)
    {
        for (int c = t.FirstChild(id); c != 0; c = t.NextSibling(c))
        {
            t.MarkDirty(c);
            MarkAll(t, c);
        }
    }

    /// <summary>Nodes alive while a window shows <paramref name="build"/>.</summary>
    static int CountNodes(Func<Node> build, IRenderHost host)
    {
        int before = UI.LiveCounts.Nodes;
        var w = SignalWindow.Mount(host, () => UI.Div().SizeFull().Child(build()));
        w.Draw();
        int nodes = UI.LiveCounts.Nodes - before;
        w.Dispose();
        return nodes;
    }
}
