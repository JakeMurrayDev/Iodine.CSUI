using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

public static class WorkspaceProbes
{
    static (string State, bool Same) Cross(Workspace app, TestWindow w)
    {
        app.Field.Focus();
        w.Draw();
        app.Field.Select(3, 7);
        w.Type("X").Draw();
        app.Field.Select(2, 9);
        var view = app.Log;
        view.ScrollOffset = new Point(0, 120);
        ChangeDetails d = default;
        app.Selection.Replace(3, ref d);
        w.Draw();
        var (field, log) = (app.Field, app.Log);
        string before = Read();
        app.InspectorWidth.Value = 520;
        w.Window.Draw();
        string wide = Read();
        w.Window.Draw();
        app.InspectorWidth.Value = 320;
        w.Window.Draw();
        string back = Read();
        return ($"narrow [{before}] wide [{wide}] back [{back}]", before == wide && wide == back && field == app.Field && log == app.Log);

        string Read() => app.Field.IsAlive
            ? $"focused={app.Field.IsFocused} selection={app.Field.Selection} note={app.Note.Peek()} scroll={app.Log.ScrollOffset.Y:0} picked={app.Selection.ToImmutableArray()[0]}"
            : "field gone";
    }

    public static void Register()
    {
        Runner.Add("workspace.adapt.style", Outcome.Holds, "A panel restyled at its own breakpoint keeps focus, edit selection, text, scroll and selection both ways", () =>
        {
            var app = new Workspace();
            return Kit.Window(app.Build, w =>
            {
                int columnsNarrow = Columns(app);
                var (state, same) = Cross(app, w);
                app.InspectorWidth.Value = 520;
                w.Draw();
                return new(same && columnsNarrow == 1 && Columns(app) == 2, $"columns {columnsNarrow} then {Columns(app)}, window fixed at 1000; {state}");
            });
        });

        Runner.Add("workspace.adapt.show", Outcome.Fails, "The same panel swapped with Show keeps them", () =>
        {
            var app = new Workspace { Rebuilds = true };
            return Kit.Window(app.Build, w =>
            {
                var (state, same) = Cross(app, w);
                return new(same, state);
            });
        });

        Runner.Add("workspace.adapt.freed-focus", Outcome.Holds, "Swapping content at a breakpoint while focus is inside leaves the window consistent", () =>
        {
            var width = Signal(100f);
            Node field = default;
            return Kit.Bare(() =>
            {
                var panel = Div().H(50).Bind(() => width.Value, static (n, v) => n.W(v));
                return Div().Flex().Child(panel.Show(() => panel.BoundsIn(panel).Width >= 200, static () => Div().Size(10), () => field = Div().Size(10).Focusable()));
            }, w =>
            {
                field.Focus();
                w.Draw();
                width.Value = 300;
                w.Window.Draw();
                try
                {
                    w.Window.CheckInvariants();
                    return new(true, "consistent");
                }
                catch (InvalidOperationException e)
                {
                    bool dirty = w.Window.IsDirty;
                    return new(false, $"CheckInvariants: \"{e.Message}\", dirty={dirty}. A Debug build checks after every frame, so this throws out of Draw");
                }
            });
        });

        Runner.Add("workspace.adapt.same-frame", Outcome.Holds, "The panel is laid out for its new width in the frame that crosses the breakpoint", () =>
        {
            var app = new Workspace();
            return Kit.Window(app.Build, w =>
            {
                app.InspectorWidth.Value = 520;
                w.Window.Draw();
                float column = app.Field.Parent.Layout.Width;
                return new(column < 270 && !w.Window.IsDirty, $"after one Draw a column is {column:0} px of a 520 px panel, dirty={w.Window.IsDirty}");
            });
        });

        Runner.Add("workspace.drag", Outcome.Holds, "Dragging a consumer-made splitter past the breakpoint resizes, follows outside the handle and stops on release", () =>
        {
            var app = new Workspace();
            return Kit.Window(app.Build, w =>
            {
                Target from = app.Handle;
                w.Drag(from, new Point(from.Point.X - 200, from.Point.Y + 90));
                float dragged = app.InspectorWidth.Peek();
                w.Hover(new Point(from.Point.X, from.Point.Y));
                return new(MathF.Abs(dragged - 520) < 1 && app.InspectorWidth.Peek() == dragged && Columns(app) == 2, $"320 → {dragged:0}, after release and a move {app.InspectorWidth.Peek():0}");
            });
        });

        Runner.Add("workspace.adapt.oscillates", Outcome.Holds, "A rule whose result undoes its own condition is reported, since it can't settle", () => Kit.Bare(() =>
        {
            s_undoes = Signal(false);
            var panel = Div().Flex().Label("loop");
            var inner = Div().H(20);
            panel.Child(inner);
            inner.Bind(() => !s_undoes.Value ? 50f : panel.BoundsIn(panel).Width >= 200 ? 100f : 300f, static (n, v) => n.W(v));
            panel.Bind(() => { s_runs++; return panel.BoundsIn(panel).Width; }, static (_, v) => s_seen = v);
            s_panel = panel;
            return Div().Flex().ItemsStart().Child(panel);
        }, w =>
        {
            s_runs = 0;
            s_undoes.Value = true;
            w.Window.Draw();
            float shown = s_panel.Layout.Width, seen = s_seen;
            bool reported = w.Window.LayoutProblem is { } said && said.Contains("\"loop\"");
            bool idle = !w.Window.IsDirty;
            s_undoes.Value = false;
            w.Draw();
            return new(reported && idle && w.Window.LayoutProblem is null, $"laid out {shown:0}, the rule last saw {seen:0}, after {s_runs} runs; reported={reported}, idle={idle}; no problem once the rule settles");
        }));

        Runner.Add("workspace.adapt.allocates", Outcome.Holds, "Crossing the breakpoint allocates nothing once warm (Release)", () =>
        {
            var app = new Workspace();
            return Kit.Window(app.Build, w =>
            {
                long Pass(int n, float a, float b)
                {
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < n; i++)
                    {
                        app.InspectorWidth.Value = i % 2 == 0 ? a : b;
                        w.Window.Draw();
                    }

                    return (GC.GetAllocatedBytesForCurrentThread() - start) / n;
                }

                Pass(400, 520, 320);
                Pass(400, 330, 320);
                long crossing = Pass(200, 520, 320), beside = Pass(200, 330, 320);
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++)
                {
                    app.Grid.GridCols(1 + i % 2);
                }

                long columns = (GC.GetAllocatedBytesForCurrentThread() - start) / 200;
                return new(crossing == 0, $"{crossing} B a crossing, {beside} B a resize that does not cross; GridCols(int) alone allocates {columns} B a call");
            });
        });
    }

    static int s_runs;
    static float s_seen;
    static Signal<bool> s_undoes = null!;
    static Node s_panel;

    static int Columns(Workspace app) => app.Log.Layout.Local.X > 100 ? 2 : 1;
}
