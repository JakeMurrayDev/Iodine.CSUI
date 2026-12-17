using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class ToolsPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Tools",
        "DevTools in a window of its own, the inspector drawn over the page, live frame figures, what the thread " +
        "allocates, and the memory it holds. Use the stress test below to give the frame figures something to show.",
        Frames(app), Inspecting(app), Memory(app), Stress());

    static Node Frames(PlaygroundApp app)
    {
        var chart = Canvas(() => app.StatsVersion.Value, (c, _) =>
        {
            var s = c.Size;
            c.FillRect(new Bounds(0, 0, s.Width, s.Height), Themes.Current.Background, Corners.All(8));
            int n = app.HistoryCount;
            if (n == 0)
            {
                return;
            }

            float max = 0.5f;
            for (int i = 0; i < n; i++)
            {
                max = MathF.Max(max, app.HistoryAt(i));
            }

            float barW = s.Width / PlaygroundApp.HistoryLength;
            for (int i = 0; i < n; i++)
            {
                float v = app.HistoryAt(i), h = MathF.Max(1, v / max * (s.Height - 16));
                float x = s.Width - (i + 1) * barW;
                var color = v > 8.3f ? Themes.Current.Danger : v > 4 ? Themes.Current.Warning : Themes.Current.Accent;
                c.FillRect(new Bounds(x, s.Height - h, MathF.Max(1, barW - 1), h), color);
            }
            var guide = s.Height - 8.33f / max * (s.Height - 16);
            if (guide > 0)
            {
                c.FillRect(new Bounds(0, guide, s.Width, 1), Themes.Current.Danger.WithAlpha(0.5f));
            }
        }).H(140).WFull();

        return Kit.Section("Frames",
            "CPU time of the last 180 frames drawn (layout and paint; the GPU's own time is apart), newest on the " +
            "right; the red line is 8.3 ms, a frame at 120 Hz. A window where nothing changes draws nothing, so the " +
            "bars stop when you stop: the figures are copied into the page twice a second, and that copy is the only " +
            "frame an idle window draws.",
            chart,
            Kit.Row(
                Kit.Stat("CPU a frame (ms)", t => t.Append(app.CpuMs.Value, "0.000")),
                Kit.Stat("frames a second", t => t.Append(app.Fps.Value, "0")),
                Kit.Stat("layout (ms)", t => t.Append(app.LastFrame.Value.LayoutMs, "0.000")),
                Kit.Stat("paint (ms)", t => t.Append(app.LastFrame.Value.PaintMs, "0.000")),
                Kit.Stat("quads", t => t.Append(app.LastFrame.Value.Quads)),
                Kit.Stat("glyphs and images", t => t.Append(app.LastFrame.Value.Sprites)),
                Kit.Stat("draw calls", t => t.Append(app.LastFrame.Value.DrawCalls)),
                Kit.Stat("uploaded (B)", t => t.Append(app.LastFrame.Value.UploadedBytes, "N0"))));
    }

    static Node Inspecting(PlaygroundApp app)
    {
        var query = Signal("").Named("query");
        var results = Memo(() => Words.Where(w => w.Contains(query.Value, StringComparison.OrdinalIgnoreCase)).ToArray()).Named("results");
        Node target = default;
        target = Div().P(14).Rounded(8).Border(1).BorderColor(static t => t.Accent).FlexCol().Gap(8).Children(
            Kit.Field(TextField(query, "Filter the words")).W(260).Label("Filter the words"),
            Text(t => t.Append($"{results.Value.Length} of {Words.Length} words match")).TextSm().SemiBold(),
            Text(() => string.Join(", ", results.Value)).TextSm().TextColor(static t => t.TextMuted));

        return Kit.Section("DevTools and the inspector",
            $"DevTools ({Kit.Keys("secondary-alt-i")}) shows the window's tree, the picked node's style as fields you can edit and copy as code, " +
            "and the graph of signals, memos and bindings that write to it. Pick the line of matches below, open the " +
            "Graph tab, and type in the field: the boxes for query and results flash as they run. The inspector " +
            "draws the same box model over the page itself.",
            Kit.Split(target,
                Kit.Column(
                    Kit.Primary("Open DevTools", () => app.Window.OpenDevTools()),
                    Kit.Button("Show this box in DevTools", () => app.Window.OpenDevTools().Select(target)),
                    Kit.Button("Inspect this box", () => app.Window.Inspect(target)),
                    Kit.Button("Inspector on / off", () => app.Window.InspectorOpen = !app.Window.InspectorOpen),
                    Kit.Note("Esc stops the inspector picking; the arrow keys walk the tree from the node it keeps."))));
    }

    static readonly string[] Words =
        ["signal", "memo", "effect", "binding", "owner", "batch", "selector", "layout", "paint", "restyle", "glyph", "atlas",
         "quad", "shadow", "gradient", "layer", "clip", "overlay", "focus", "keymap", "action", "theme", "token", "toast"];

    static Node Memory(PlaygroundApp app)
    {
        var allocated = Signal(0L);
        var gen0 = Signal(0);
        var gen1 = Signal(0);
        var gen2 = Signal(0);
        var heavy = Signal(false);
        var trims = Signal(0);
        long last = GC.GetAllocatedBytesForCurrentThread();
        Every(TimeSpan.FromSeconds(1), () =>
        {
            long now = GC.GetAllocatedBytesForCurrentThread();
            using var _ = BatchScope();
            allocated.Value = now - last;
            gen0.Value = GC.CollectionCount(0);
            gen1.Value = GC.CollectionCount(1);
            gen2.Value = GC.CollectionCount(2);
            trims.Value = IdleTrim.Count;
            last = GC.GetAllocatedBytesForCurrentThread();
        });

        return Kit.Section("Memory",
            "Nodes, bindings and text live in arrays the UI thread keeps. Building 10,000 rows grows them; removing the " +
            "rows keeps the room for the next window, and a trim gives it back, by hand or by itself after 30 s quiet. " +
            "The first figure is what this thread allocated in the last second: hover, scroll and type, and watch it stay low.",
            Kit.Split(
                Div().FlexCol().Gap(10).Children(
                    Kit.Row(
                        Kit.Stat("allocated in the last second", t => t.Append(allocated.Value, "N0").Append(" B")),
                        Kit.Stat("reserved by the thread", t => t.Append(app.Reserved.Value / 1048576.0, "0.0").Append(" MB")),
                        Kit.Stat("collections 0 / 1 / 2", t => t.Append($"{gen0.Value} / {gen1.Value} / {gen2.Value}")),
                        Kit.Stat("idle trims", t => t.Append(trims.Value))),
                    Div().H(160).OverflowYScroll().Rounded(6).Border(1).BorderColor(static t => t.Border)
                        .Show(() => heavy.Value, () =>
                        {
                            var rows = Div().FlexCol();
                            for (int i = 0; i < 10_000; i++)
                            {
                                rows.Child(Div().MinH(22).Px(8).Flex().ItemsCenter().Gap(8).Children(
                                    Text(i + 1).TextXs().FontMono().W(48), Text("A row with a label").TextXs()));
                            }

                            return rows;
                        }, () => Div().P(10).Child(Kit.Note("No rows built.")))),
                Kit.Column(
                    Kit.Switch("Build 10,000 rows", heavy),
                    Kit.Button("Trim now", () => UI.TrimExcess()),
                    Kit.Button("Collect garbage", () => { GC.Collect(); GC.WaitForPendingFinalizers(); }),
                    Kit.Note("A trim gives back only what lies above the highest slot still in use."))));
    }

    static Node Stress()
    {
        var on = Signal(false);
        var share = Signal(10.0);
        const int Cells = 2500;
        var colors = new Signal<Rgba>[Cells];
        var rng = new Random(3);
        for (int i = 0; i < Cells; i++)
        {
            colors[i] = Signal(Rgba.Hsl(rng.NextSingle(), 0.6f, 0.5f));
        }

        var frames = EveryFrame(_ =>
        {
            int n = (int)(Cells * share.Peek() / 100);
            for (int i = 0; i < n; i++)
            {
                colors[rng.Next(Cells)].Value = Rgba.Hsl(rng.NextSingle(), 0.6f, 0.5f);
            }
        });
        // A frame callback keeps frames coming while it runs, so it is paused while the switch is off.
        Effect(() =>
        {
            if (on.Value)
            {
                frames.Resume();
            }
            else
            {
                frames.Pause();
            }
        });
        var grid = Div().GridCols(50).Gap(1).W(500);
        for (int i = 0; i < Cells; i++)
        {
            grid.Child(Div().H(9).Bg(colors[i]));
        }

        return Kit.Section("Stress",
            "2,500 cells, a share of them recoloured every frame. A colour change restyles the cell's quad in place: no " +
            "layout, no repaint. Watch the Frames chart above, then the status bar.",
            Kit.Split(grid, Kit.Column(Kit.Switch("Recolour every frame", on), Kit.Slider("Share a frame (%)", share, 1, 100))));
    }
}
