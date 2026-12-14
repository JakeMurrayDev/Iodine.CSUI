using Iodine.CSUI;
using Iodine.CSUI.Apps;
using Iodine.CSUI.Apps.Signals;
using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The signals window keeps its scene between frames: colour-only changes restyle quads in place and a
/// repaint skips subtrees that cannot show. Each test checks the kept scene against a fresh repaint.
/// </summary>
public class RetainedSceneTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());

    /// <summary>The scene's draw-ready contents: sorted primitives and batches.</summary>
    static (QuadPrim[], SpritePrim[], ShadowPrim[], PrimitiveBatch[]) Contents(Scene s) =>
        (s.SortedQuads[..s.QuadCount], s.SortedSprites[..s.SpriteCount], s.SortedShadows[..s.ShadowCount], [.. s.Batches]);

    /// <summary>Draw, then check the result against a full repaint of the same state.</summary>
    static void DrawAndCompareWithRepaint(SignalWindow window, string step)
    {
        window.Draw();
        var kept = Contents(window.Scene);
        window.InvalidatePaint();
        window.Draw();
        var fresh = Contents(window.Scene);
        kept.Item1.AsSpan().SequenceEqual(fresh.Item1).Should().BeTrue($"{step}: quads differ from a repaint");
        kept.Item2.AsSpan().SequenceEqual(fresh.Item2).Should().BeTrue($"{step}: sprites differ from a repaint");
        kept.Item3.AsSpan().SequenceEqual(fresh.Item3).Should().BeTrue($"{step}: shadows differ from a repaint");
        kept.Item4.Should().Equal(fresh.Item4);
    }

    [Fact]
    public void A_state_style_that_changes_a_rows_background_and_text_colour_restyles_it_in_place()
    {
        var picked = Signal(1);
        var w = SignalWindow.Mount(Host, () =>
        {
            var list = Div().SizeFull().FlexCol();
            for (int i = 0; i < 5; i++)
            {
                int row = i;
                list.Child(Div().H(24).Px(6).FlexRow().Gap(8).Bg(Rgba.White)
                    .State(NodeStates.Selected, () => picked.Value == row)
                    .When(NodeStates.Selected, static s => s.Bg(Rgba.Hex(0x0064E1)).TextColor(Rgba.White))
                    .Children(Text("Row " + row), Div().TextColor(Rgba.Hex(0xFF0000)).Child(Text("own"))));
            }

            return list;
        });
        DrawAndCompareWithRepaint(w, "mount");
        int version = w.Scene.Version;
        picked.Value = 3;
        w.Draw();
        w.Scene.Version.Should().Be(version);
        DrawAndCompareWithRepaint(w, "select");
        version = w.Scene.Version;
        picked.Value = 0;
        w.Draw();
        w.Scene.Version.Should().Be(version);
        DrawAndCompareWithRepaint(w, "select another");
    }

    [Fact]
    public void Incremental_table_frames_match_full_repaints_pixel_for_pixel()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        Bench.TableVerification.Run(gpu.Gpu, TextSystem.CreateDefault(), new Size(1280, 800), 1);
    }

    [Fact]
    public void Every_table_operation_leaves_the_same_scene_as_a_repaint()
    {
        using var app = new SignalsTableApp(Host);
        var w = app.Window;
        var steps = new (string, Action)[]
        {
            ("create", () => app.Create(1000)),
            ("select", () => app.Select(3)),
            ("hover", () => app.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(5))))),
            ("select hovered", () => app.Select(5)),
            ("hover off", () => app.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(8))))),
            ("click", () =>
            {
                var p = new Point(500, AppTheme.RowCenterY(2));
                app.Dispatch(new MouseDownEvent(p, MouseButton.Left));
                app.Dispatch(new MouseUpEvent(p, MouseButton.Left));
            }),
            ("update every 10th", app.UpdateEvery10th),
            ("swap", app.SwapRows),
            ("scroll", () => app.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, -300), Precise: true))),
            ("select after scroll", () => app.Select(12)),
            ("remove", () => app.Remove(4)),
            ("counter", app.IncrementCounter),
            ("clear", app.Clear),
        };
        foreach (var (name, step) in steps)
        {
            step();
            DrawAndCompareWithRepaint(w, name);
        }
    }

    [Fact]
    public void Grid_recolours_are_restyled_in_place()
    {
        using var grid = new SignalsGridApp(Host, 100, 100);
        grid.Draw();
        int version = grid.Scene.Version;
        grid.Recolor([0, 5000, 9999], 0.2f);
        DrawAndCompareWithRepaint(grid.Window, "recolor 3");
        grid.Recolor([.. Enumerable.Range(0, 10_000)], 0.1f);
        grid.Draw();
        grid.Scene.Version.Should().Be(version + 1);
        DrawAndCompareWithRepaint(grid.Window, "recolor all");
    }

    [Fact]
    public void Only_layout_scroll_and_new_quads_start_a_new_scene()
    {
        using var app = new SignalsTableApp(Host);
        app.Create(100);
        app.Draw();
        int Repaints(Action op) { int v = app.Scene.Version; op(); app.Draw(); return app.Scene.Version - v; }
        Repaints(() => app.Select(2)).Should().Be(0);
        Repaints(() => app.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(3))))).Should().Be(0);
        Repaints(app.IncrementCounter).Should().Be(1);
        Repaints(() => app.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, -40), Precise: true))).Should().Be(1);
    }

    [Fact]
    public void A_restyle_frame_uploads_only_the_quads_it_changed()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(1280, 800), 2f);
        using var grid = new SignalsGridApp(host, 100, 100);
        grid.Draw();
        long everything = grid.LastStats.UploadedBytes;
        (everything >= 10_000 * System.Runtime.CompilerServices.Unsafe.SizeOf<QuadPrim>()).Should().BeTrue();

        grid.Recolor([4321], 0.2f);
        grid.Draw();
        grid.LastStats.UploadedBytes.Should().Be(System.Runtime.CompilerServices.Unsafe.SizeOf<QuadPrim>());

        grid.Window.InvalidatePaint();
        grid.Draw();
        grid.LastStats.UploadedBytes.Should().Be(everything);
    }

    [Fact]
    public void A_box_that_drew_nothing_repaints_when_it_needs_a_quad()
    {
        Node box = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().Child(box = Div().W(40).H(40).Border(2)));
        w.Draw();
        int quads = w.Scene.QuadCount;
        int version = w.Scene.Version;
        box.SetBorderColor(Rgba.White);
        DrawAndCompareWithRepaint(w, "border appears");
        (w.Scene.Version > version).Should().BeTrue();
        w.Scene.QuadCount.Should().Be(quads + 1);
        w.Dispose();
    }

    [Fact]
    public void A_skipped_subtree_still_draws_what_overflows_into_view()
    {
        var w = SignalWindow.Mount(Host, () => Div().SizeFull()
            .Child(Div().Absolute().Left(-300).Top(10).W(100).H(20).Child(Text(new string('M', 60)).NoWrap()))
            .Child(Div().Absolute().Left(20).Top(-500).W(50).H(50)
                .Child(Div().Absolute().Left(0).Top(540).W(30).H(30).Bg(Rgba.White))));
        w.Draw();
        (w.Scene.SpriteCount > 0).Should().BeTrue("overflowing text was culled");
        w.Scene.QuadCount.Should().Be(1);
        w.Dispose();
    }

    /// <summary>
    /// A click needs its node under the pointer at both press and release. Bounds are worked out from
    /// layout and the painted scroll offset at each, so a scroll between the two moves the row away.
    /// </summary>
    [Fact]
    public void A_click_is_a_press_and_a_release_on_the_same_row()
    {
        using var app = new SignalsTableApp(Host);
        app.Create(100);
        app.Draw();
        var row2 = new Point(500, AppTheme.RowCenterY(2));
        var row6 = new Point(500, AppTheme.RowCenterY(6));

        app.Dispatch(new MouseDownEvent(row2, MouseButton.Left));
        app.Dispatch(new MouseUpEvent(row6, MouseButton.Left));
        app.Draw();
        app.SelectedId.Should().Be(-1);

        app.Dispatch(new MouseDownEvent(row6, MouseButton.Left));
        app.Dispatch(new MouseUpEvent(row6, MouseButton.Left));
        app.Draw();
        app.SelectedId.Should().Be(app.RowIdAt(6));

        app.Dispatch(new MouseDownEvent(row2, MouseButton.Left));
        app.Dispatch(new ScrollWheelEvent(row2, new Point(0, -3 * AppTheme.RowHeight), Precise: true));
        app.Draw();
        app.Dispatch(new MouseUpEvent(row2, MouseButton.Left));
        app.Draw();
        app.SelectedId.Should().Be(app.RowIdAt(6));

        app.Dispatch(new MouseDownEvent(row2, MouseButton.Left));
        app.Dispatch(new MouseUpEvent(row2, MouseButton.Left));
        app.Draw();
        app.SelectedId.Should().Be(app.RowIdAt(5));
    }

    /// <summary>Hit testing reads the hitboxes the last repaint left, so they must follow what changes.</summary>
    [Fact]
    public void A_node_on_screen_that_gains_a_handler_can_be_hit_and_a_removed_row_cannot()
    {
        int clicks = 0;
        Node box = default;
        var w = SignalWindow.Mount(Host, () => Div().ItemsStart().Child(box = Div().W(100).H(100).Bg(Rgba.White)));
        w.Draw();
        var p = new Point(50, 50);
        box.OnClick(_ => clicks++);
        w.Draw();
        w.Dispatch(new MouseDownEvent(p, MouseButton.Left));
        w.Dispatch(new MouseUpEvent(p, MouseButton.Left));
        clicks.Should().Be(1);
        w.Dispose();

        using var app = new SignalsTableApp(Host);
        app.Create(100);
        app.Draw();
        int third = app.RowIdAt(3);
        app.Remove(2);
        var row2 = new Point(500, AppTheme.RowCenterY(2));
        app.Dispatch(new MouseDownEvent(row2, MouseButton.Left));
        app.Dispatch(new MouseUpEvent(row2, MouseButton.Left));
        app.SelectedId.Should().Be(-1);
        app.Draw();
        app.Dispatch(new MouseDownEvent(row2, MouseButton.Left));
        app.Dispatch(new MouseUpEvent(row2, MouseButton.Left));
        app.SelectedId.Should().Be(third);
    }

    [Fact]
    public void Rows_scrolled_out_of_view_are_skipped_and_cannot_be_hit()
    {
        using var app = new SignalsTableApp(Host);
        app.Create(1000);
        app.Draw();
        app.Scene.QuadCount.Should().BeInRange(1, 100);
        app.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, -40 * AppTheme.RowHeight), Precise: true));
        app.Draw();
        app.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, 20 * AppTheme.RowHeight), Precise: true));
        app.Draw();
        var p = new Point(500, AppTheme.RowCenterY(9));
        app.Dispatch(new MouseDownEvent(p, MouseButton.Left));
        app.Dispatch(new MouseUpEvent(p, MouseButton.Left));
        app.Draw();
        app.SelectedId.Should().Be(app.RowIdAt(29));
    }

    [Fact]
    public void Restyles_of_one_window_survive_another_window_drawing()
    {
        Node a = default, b = default;
        var wa = SignalWindow.Mount(Host, () => Div().SizeFull().Child(a = Div().W(10).H(10).Bg(Rgba.Black)));
        var wb = SignalWindow.Mount(Host, () => Div().SizeFull().Child(b = Div().W(10).H(10).Bg(Rgba.Black)));
        wa.Draw();
        wb.Draw();
        a.SetBackground(Rgba.White);
        b.SetBackground(Rgba.White);
        wb.Draw().Should().BeTrue();
        wa.IsDirty.Should().BeTrue();
        wa.Draw().Should().BeTrue();
        wa.Scene.SortedQuads[..wa.Scene.QuadCount].Should().Contain(q => q.Background == Rgba.White);
        wa.Draw().Should().BeFalse();
        wa.Dispose();
        wb.Dispose();
    }
}
