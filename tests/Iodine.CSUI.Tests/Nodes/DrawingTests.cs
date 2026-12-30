using System.Numerics;
using System.Runtime.ExceptionServices;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Drawing beyond boxes and text: opacity, transforms, overlays, clipping, gradients, images, paths and SVG,
/// scrollbars and scrolling. The CPU tests check the kept scene and input; the GPU tests check pixels.
/// Each CPU test runs on a thread of its own with manual time.
/// </summary>
public class DrawingTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly TimeSpan Ms = TimeSpan.FromMilliseconds(1);
    static readonly Rgba Red = new(1, 0, 0, 1), Green = new(0, 1, 0, 1), Blue = new(0, 0, 1, 1), White = new(1, 1, 1, 1);

    static void Run(Action<Dispatcher> body)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var d = Dispatcher.Current;
                d.UseManualTime();
                Themes.Mode = ThemeMode.Dark;
                body(d);
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
    }

    static WindowHostTests.RecordingHost NewHost() => new(TextSystem.CreateDefault());

    /// <summary>
    /// A binding on whether a node shows runs when that changes and not when it only moves: hidden, in something hidden,
    /// scrolled away, moved out of the window or taken out of it.
    /// </summary>
    [Fact]
    public void A_binding_is_told_when_a_node_shows_and_when_it_doesnt() => Run(d =>
    {
        var (hidden, around, x, there) = (Signal(false), Signal(false), Signal(0f), Signal(true));
        var told = new List<bool>();
        Node view = default, box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().FlexCol().Child(
            view = Div().H(100).OverflowYScroll().Children(
                Div().FlexNone().Hidden(around).Show(() => there.Value, () =>
                {
                    box = Div().Size(20).Hidden(hidden).Transform(() => Transform.Translate(x.Value, 0));
                    var mine = box;
                    Effect(() => told.Add(mine.IsShowing()));
                    return box;
                }),
                Div().FlexNone().H(1000))));
        w.Draw();
        told.Should().Equal([false, true], "nothing shows before the first layout");

        void Then(bool? now, Action change)
        {
            told.Clear();
            change();
            w.Draw();
            told.Should().Equal(now is { } n ? [n] : []);
            box.IsShowing().Should().Be(now ?? true);
        }

        Then(false, () => hidden.Value = true);
        Then(true, () => hidden.Value = false);
        Then(false, () => around.Value = true);
        Then(true, () => around.Value = false);
        Then(null, () => x.Value = 50);
        Then(false, () => x.Value = 5000);
        Then(true, () => x.Value = 10);
        Then(null, () => w.SetScroll(view.Id, new Point(0, 10), byUser: false));
        Then(false, () => w.SetScroll(view.Id, new Point(0, 500), byUser: false));
        Then(true, () => w.SetScroll(view.Id, default, byUser: false));
        told.Clear();
        there.Value = false;
        w.Draw();
        told.Should().BeEmpty("its binding went with it");
        w.CheckInvariants();
    });

    /// <summary>Moving, fading or recolouring what is hidden draws no frame, and it shows as it was last set.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void What_is_hidden_changes_without_drawing_a_frame(bool around) => Run(d =>
    {
        var hidden = Signal(true);
        var step = Signal(0);
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().Hidden(() => around && hidden.Value).Child(
                box = Div().Size(20).Hidden(() => !around && hidden.Value).Bg(() => step.Value == 0 ? Red : Green)
                    .Opacity(() => 1 - step.Value * 0.1f).Transform(() => Transform.Translate(step.Value * 10, 0)))));
        w.Draw();
        long drawn = UI.FramesDrawn;
        for (int i = 1; i <= 5; i++)
        {
            step.Value = i;
            w.Draw();
        }

        (UI.FramesDrawn - drawn).Should().Be(0);
        hidden.Value = false;
        w.Draw();
        (UI.FramesDrawn - drawn).Should().Be(1);
        box.WindowBounds().Box.X.Should().Be(50);
        box.Store.EffectsRef(box.Id).Opacity.Should().Be(0.5f);
        w.Scene.SortedQuads[..w.Scene.QuadCount].Should().Contain(static q => q.Background.G > 0 && q.Background.R == 0);
        step.Value = 6;
        w.Draw();
        (UI.FramesDrawn - drawn).Should().Be(2, "it shows now");
    });

    static void Click(SignalWindow w, Point p)
    {
        w.Dispatch(new MouseDownEvent(p, MouseButton.Left));
        w.Dispatch(new MouseUpEvent(p, MouseButton.Left));
    }

    [Fact]
    public void A_bound_opacity_fades_by_rewriting_its_layer_without_a_repaint() => Run(d =>
    {
        var opacity = Signal(1f);
        Node card = default, label = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            card = Div().W(200).H(100).Bg(White).Opacity(() => opacity.Value)
                .Child(label = Div().W(50).H(20).Bg(Red))));
        w.Draw();
        int version = w.Scene.Version;
        (w.Scene.LayerCount > 1).Should().BeTrue();
        int layer = (int)w.Scene.Quad(w.Scene.QuadCount - 1).Layer;
        (layer > 0).Should().BeTrue();

        opacity.Value = 0.25f;
        w.IsDirty.Should().BeTrue();
        w.Draw();
        w.Scene.Version.Should().Be(version);
        w.Scene.LayerOpacity(layer).Should().Be(0.25f);
        w.Scene.Layers[layer].Opacity.Should().Be(0.25f);

        w.InvalidatePaint();
        w.Draw();
        w.Scene.LayerOpacity((int)w.Scene.Quad(w.Scene.QuadCount - 1).Layer).Should().Be(0.25f);
    });

    [Fact]
    public void A_fixed_opacity_change_repaints_once_to_add_its_layer() => Run(d =>
    {
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(box = Div().W(100).H(100).Bg(Red)));
        w.Draw();
        w.Scene.LayerCount.Should().Be(1);
        box.Opacity(0.5f);
        int version = w.Scene.Version;
        w.Draw();
        w.Scene.Version.Should().NotBe(version);
        w.Scene.LayerCount.Should().Be(2);
        w.Scene.LayerOpacity(1).Should().Be(0.5f);
    });

    static (LayerPrim[] Layers, ClipPrim[] Clips, QuadPrim[] Quads, SpritePrim[] Sprites, PrimitiveBatch[] Batches) Tables(Scene s) =>
        (s.Layers[..s.LayerCount], s.Clips[..s.ClipCount], s.SortedQuads[..s.QuadCount], s.SortedSprites[..s.SpriteCount], [.. s.Batches]);

    [Fact]
    public void A_transform_that_changes_after_drawing_moves_its_live_layer_in_place_drawing_what_a_repaint_would() => Run(d =>
    {
        var t = Signal(Transform.Identity);
        int clicks = 0, hidden = 0;
        Node card = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            card = Div().Absolute().Left(100).Top(100).W(200).H(120).Bg(White).Rounded(12).Transform(() => t.Value).Children(
                Div().W(80).H(30).Bg(Red).OnClick(_ => clicks++).Child(Text("Go")),
                Div().W(180).H(40).OverflowYScroll().Rounded(8).Bg(Blue).Children(
                    Div().W(180).H(40).Bg(Green),
                    Div().W(180).H(40).Bg(Red).OnClick(_ => hidden++)))));
        w.Draw();

        t.Value = Transform.Translate(10, 0);
        int version = w.Scene.Version;
        w.Draw();
        w.Scene.Version.Should().NotBe(version);

        foreach (var next in new[] { Transform.Rotate(30), Transform.Translate(-400, 0), Transform.Translate(300, 40).Then(Transform.Scale(1.5f)) })
        {
            t.Value = next;
            version = w.Scene.Version;
            w.Draw();
            w.Scene.Version.Should().Be(version);
            var moved = Tables(w.Scene);
            w.InvalidatePaint();
            w.Draw();
            var painted = Tables(w.Scene);
            moved.Layers.Should().Equal(painted.Layers);
            moved.Clips.Should().Equal(painted.Clips);
            moved.Quads.Should().Equal(painted.Quads);
            moved.Sprites.Should().Equal(painted.Sprites);
            moved.Batches.Should().Equal(painted.Batches);
        }

        t.Value = Transform.Translate(300, 0);
        w.Draw();
        Click(w, new Point(140, 115));
        clicks.Should().Be(0);
        Click(w, new Point(440, 115));
        clicks.Should().Be(1);
        Click(w, new Point(490, 175));
        hidden.Should().Be(0);
    });

    [Fact]
    public void Hover_follows_a_live_layer_moved_under_a_still_pointer() => Run(d =>
    {
        var t = Signal(Transform.Identity);
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().Absolute().Left(0).Top(0).W(100).H(100).Bg(Red).Hover(s => s.Bg(Blue)).Transform(() => t.Value)));
        w.Draw();
        t.Value = Transform.Translate(1, 0);
        w.Draw();
        w.Dispatch(new MouseMoveEvent(new Point(250, 50)));
        w.Draw();
        box.States().Should().Be(NodeStates.None);
        int version = w.Scene.Version;
        t.Value = Transform.Translate(200, 0);
        w.Draw();
        w.Scene.Version.Should().Be(version);
        w.IsDirty.Should().BeTrue();
        w.Draw();
        box.States().Should().Be(NodeStates.Hover);
    });

    [Theory]
    [InlineData(30f)]
    [InlineData(9999f)]
    public void What_a_round_box_clips_is_pressed_inside_its_corners_alone_while_it_moves(float radius) => Run(d =>
    {
        var t = Signal(Transform.Identity);
        int pressed = 0;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().W(100).H(60).Rounded(radius).OverflowHidden().Transform(() => t.Value)
                .Child(Div().SizeFull().OnClick(_ => pressed++))));
        w.Draw();
        t.Value = Transform.Translate(50, 0);
        w.Draw();
        Click(w, new Point(100, 30));
        pressed.Should().Be(1);
        Click(w, new Point(53, 3));
        pressed.Should().Be(1);
    });

    [Fact]
    public void What_is_drawn_after_a_live_layer_stays_above_it_when_it_moves_over() => Run(d =>
    {
        var t = Signal(Transform.Identity);
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Children(
            Div().Absolute().Left(0).Top(0).W(100).H(40).Bg(White).Transform(() => t.Value).Child(Text("under")),
            Div().Absolute().Left(300).Top(0).W(100).H(40).Bg(Blue)));
        w.Draw();
        t.Value = Transform.Translate(1, 0);
        w.Draw();
        t.Value = Transform.Translate(300, 0);
        w.Draw();
        var s = w.Scene;
        int blue = Array.FindIndex(s.SortedQuads, 0, s.QuadCount, q => q.Background == Blue);
        int Batch(PrimitiveKind kind, int at) => s.Batches.FindIndex(b => b.Kind == kind && at >= b.Start && at < b.Start + b.Count);
        (s.SpriteCount > 0).Should().BeTrue();
        (Batch(PrimitiveKind.Quad, blue) > Batch(PrimitiveKind.Sprite, s.SpriteCount - 1)).Should().BeTrue();
    });

    [Fact]
    public void A_transformed_node_is_hit_where_it_is_drawn_not_where_layout_put_it() => Run(d =>
    {
        int scaled = 0, moved = 0;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .Child(Div().Absolute().Left(100).Top(100).W(40).H(40).Bg(Red).Transform(Transform.Scale(2)).OnClick(_ => scaled++))
            .Child(Div().Absolute().Left(400).Top(100).W(40).H(40).Bg(Blue).Transform(Transform.Translate(200, 0)).OnClick(_ => moved++)));
        w.Draw();
        Click(w, new Point(85, 85));
        scaled.Should().Be(1);
        Click(w, new Point(410, 110));
        moved.Should().Be(0);
        Click(w, new Point(610, 110));
        moved.Should().Be(1);
    });

    [Fact]
    public void A_rotated_box_is_hit_on_its_turned_shape() => Run(d =>
    {
        int hits = 0;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .Child(Div().Absolute().Left(100).Top(190).W(200).H(20).Bg(Red).Transform(Transform.Rotate(90)).OnClick(_ => hits++)));
        w.Draw();
        Click(w, new Point(110, 200));
        hits.Should().Be(0);
        Click(w, new Point(200, 120));
        hits.Should().Be(1);
    });

    [Fact]
    public void The_pointer_goes_to_the_topmost_node_and_its_ancestors_not_to_what_it_covers() => Run(d =>
    {
        var log = new List<string>();
        var hovered = new List<string>();
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnClick(_ => log.Add("root"))
            .Child(Div().Absolute().Left(0).Top(0).W(100).H(100).OnClick(_ => log.Add("under")).OnHover(h => { if (h) { hovered.Add("under"); } }))
            .Child(Div().Absolute().Left(50).Top(50).W(100).H(100).OnClick(_ => log.Add("over")).OnHover(h => { if (h) { hovered.Add("over"); } })
                .Child(Div().W(20).H(20).OnClick(_ => log.Add("inner")))));
        w.Draw();
        Click(w, new Point(60, 60));
        log.Should().Equal(["inner"]);
        Click(w, new Point(85, 85));
        log.Should().Equal(["inner", "over"]);
        Click(w, new Point(25, 25));
        log.Should().Equal(["inner", "over", "under"]);
        hovered.Clear();
        w.Dispatch(new MouseMoveEvent(new Point(90, 90)));
        hovered.Should().Equal(["over"]);
    });

    [Fact]
    public void An_overlay_draws_last_outside_its_clips_and_is_hit_first() => Run(d =>
    {
        var log = new List<string>();
        Node menu = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .Child(Div().W(100).H(100).OverflowHidden().Opacity(0.5f)
                .Child(menu = Div().Absolute().Left(60).Top(10).W(200).H(150).Bg(Green).Overlay().OnClick(_ => log.Add("menu"))))
            .Child(Div().W(300).H(300).Bg(Blue).OnClick(_ => log.Add("page"))));
        w.Draw();
        var s = w.Scene;
        var last = s.SortedQuads[s.QuadCount - 1];
        last.Background.Should().Be(Green);
        last.Layer.Should().Be(0u);
        (last.ContentMask.Right >= 260 * 2).Should().BeTrue();
        Click(w, new Point(150, 130));
        log.Should().Equal(["menu"]);
    });

    [Fact]
    public void An_overlay_past_the_window_edge_is_moved_inside_it() => Run(d =>
    {
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .Child(Div().Absolute().Left(1200).Top(780).W(200).H(100).Bg(Green).Overlay()));
        w.Draw();
        var q = w.Scene.SortedQuads[w.Scene.QuadCount - 1];
        q.Bounds.Should().Be(new Bounds((1280 - 200) * 2, (800 - 100) * 2, 400, 200));
    });

    [Fact]
    public void A_rounded_container_clips_what_it_holds_to_its_corners() => Run(d =>
    {
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .Child(Div().W(100).H(100).Rounded(20).OverflowHidden().Child(Div().SizeFull().Bg(Red))));
        w.Draw();
        w.Scene.ClipCount.Should().Be(2);
        var child = w.Scene.SortedQuads[w.Scene.QuadCount - 1];
        child.Layer.Should().NotBe(0u);
        var layer = w.Scene.Layers[child.Layer];
        layer.Clip.Should().Be(1u);
        w.Scene.Clips[1].Radii.Should().Be(new Corners(40, 40, 40, 40));
    });

    static Node List(int rows, out Node[] items, int rowHeight = 30)
    {
        var made = new Node[rows];
        var list = Div().W(400).H(300).OverflowYScroll();
        for (int i = 0; i < rows; i++)
        {
            list.Child(made[i] = Div().H(rowHeight).FlexNone().Bg(i % 2 == 0 ? Red : Blue));
        }

        items = made;
        return list;
    }

    [Fact]
    public void Scrollbars_show_while_scrolling_then_fade_by_restyling_and_let_the_window_sleep() => Run(d =>
    {
        IdleTrim.Delay = Timeout.InfiniteTimeSpan;
        var host = NewHost();
        Node list = default;
        Node[] rows = [];
        var w = SignalWindow.Mount(host, () => Div().SizeFull().Child(list = List(100, out rows)));
        w.Draw();
        bool IsThumb(QuadPrim q) => q.CornerRadii.TopLeft == 6;
        Rgba Thumb() => w.Scene.SortedQuads[..w.Scene.QuadCount].ToArray().Last(IsThumb).Background;
        w.Scene.SortedQuads[..w.Scene.QuadCount].Where(IsThumb).Should().BeEmpty();

        w.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, -60), Precise: true));
        w.Draw();
        list.ScrollOffset.Y.Should().Be(60);
        Thumb().Should().Be(w.ScrollbarColor);

        int version = w.Scene.Version;
        d.AdvanceTime(1000 * Ms);
        d.RunDue();
        w.IsDirty.Should().BeTrue();
        w.Draw();
        w.Scene.Version.Should().Be(version);
        Thumb().A.Should().BeInRange(0.01f, w.ScrollbarColor.A - 0.01f);
        d.AdvanceTime(300 * Ms);
        w.Draw();
        Thumb().A.Should().Be(0);
        w.Scene.Version.Should().Be(version);
        w.IsDirty.Should().BeFalse();
        d.TimerCount.Should().Be(0);
    });

    [Fact]
    public void Dragging_a_thumb_scrolls_in_proportion_and_a_press_on_the_track_pages() => Run(d =>
    {
        Node list = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(list = List(100, out _)));
        w.Draw();
        w.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, -1), Precise: true));
        w.Draw();
        float x = 400 - 2 - 3;
        w.Dispatch(new MouseDownEvent(new Point(x, 10), MouseButton.Left));
        w.Dispatch(new MouseMoveEvent(new Point(x, 10 + 133)));
        w.Dispatch(new MouseUpEvent(new Point(x, 10 + 133), MouseButton.Left));
        w.Draw();
        float thumb = MathF.Max(24, 296 * 300 / 3000f);
        list.ScrollOffset.Y.Should().BeApproximately(133 / (296 - thumb) * 2700 + 1, 0.5f);

        float before = list.ScrollOffset.Y;
        w.Dispatch(new MouseDownEvent(new Point(x, 290), MouseButton.Left));
        w.Dispatch(new MouseUpEvent(new Point(x, 290), MouseButton.Left));
        for (int i = 0; i < 20; i++) { d.AdvanceTime(16 * Ms); w.Draw(); }
        list.ScrollOffset.Y.Should().BeApproximately(before + 270, 0.5f);
    });

    [Fact]
    public void A_wheel_notch_glides_and_quick_notches_add_up() => Run(d =>
    {
        Node list = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(list = List(100, out _)));
        w.Draw();
        w.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, -100)));
        w.Draw();
        list.ScrollOffset.Y.Should().Be(0);
        d.AdvanceTime(40 * Ms);
        w.Draw();
        float partway = list.ScrollOffset.Y;
        partway.Should().BeInRange(1, 99);
        w.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, -100)));
        for (int i = 0; i < 20; i++) { d.AdvanceTime(16 * Ms); w.Draw(); }
        list.ScrollOffset.Y.Should().Be(200);
        w.IsDirty.Should().BeFalse();
    });

    [Fact]
    public void A_drag_scroll_view_follows_the_pointer_and_coasts_after_a_fling() => Run(d =>
    {
        int clicks = 0;
        Node list = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(list = List(200, out _).DragScroll().OnClick(_ => clicks++)));
        w.Draw();
        float y = 280;
        w.Dispatch(new MouseDownEvent(new Point(100, y), MouseButton.Left));
        for (int i = 0; i < 8; i++)
        {
            d.AdvanceTime(10 * Ms);
            y -= 20;
            w.Dispatch(new MouseMoveEvent(new Point(100, y)));
        }
        list.ScrollOffset.Y.Should().Be(160);
        w.Dispatch(new MouseUpEvent(new Point(100, y), MouseButton.Left));
        clicks.Should().Be(0);
        float released = list.ScrollOffset.Y;
        for (int i = 0; i < 120; i++) { d.AdvanceTime(16 * Ms); w.Draw(); }
        float coasted = list.ScrollOffset.Y - released;
        coasted.Should().BeInRange(550, 700);
        w.IsDirty.Should().BeFalse();

        w.Dispatch(new MouseDownEvent(new Point(100, 200), MouseButton.Left));
        for (int i = 0; i < 4; i++) { d.AdvanceTime(10 * Ms); w.Dispatch(new MouseMoveEvent(new Point(100, 200 - 30 * (i + 1)))); }
        w.Dispatch(new MouseUpEvent(new Point(100, 80), MouseButton.Left));
        w.Draw();
        float flung = list.ScrollOffset.Y;
        d.AdvanceTime(16 * Ms);
        w.Draw();
        (list.ScrollOffset.Y > flung).Should().BeTrue();
        w.Dispatch(new MouseDownEvent(new Point(100, 200), MouseButton.Left));
        float stopped = list.ScrollOffset.Y;
        d.AdvanceTime(16 * Ms);
        w.Draw();
        list.ScrollOffset.Y.Should().Be(stopped);
    });

    [Fact]
    public void Scroll_into_view_shows_a_node_by_its_alignment() => Run(d =>
    {
        Node list = default;
        Node[] rows = [];
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(list = List(100, out rows)));
        w.Draw();
        rows[50].ScrollIntoView();
        w.Draw();
        list.ScrollOffset.Y.Should().Be(51 * 30 - 300);
        rows[45].ScrollIntoView();
        w.Draw();
        list.ScrollOffset.Y.Should().Be(51 * 30 - 300);
        rows[10].ScrollIntoView();
        w.Draw();
        list.ScrollOffset.Y.Should().Be(10 * 30);
        rows[50].ScrollIntoView(ScrollAlign.Center);
        w.Draw();
        list.ScrollOffset.Y.Should().Be(50 * 30 + 15 - 150);
        rows[99].ScrollIntoView(ScrollAlign.Start);
        w.Draw();
        list.ScrollOffset.Y.Should().Be(2700);
        rows[0].ScrollIntoView(ScrollAlign.End, animate: true);
        w.Draw();
        list.ScrollOffset.Y.Should().Be(2700);
        for (int i = 0; i < 50; i++) { d.AdvanceTime(16 * Ms); w.Draw(); }
        list.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void Tab_scrolls_the_node_it_focuses_into_view() => Run(d =>
    {
        Node list = default;
        var fields = new Node[20];
        var w = SignalWindow.Mount(NewHost(), () =>
        {
            list = Div().W(400).H(200).OverflowYScroll();
            for (int i = 0; i < fields.Length; i++)
            {
                list.Child(fields[i] = Div().H(40).FlexNone().Focusable());
            }

            return Div().SizeFull().Child(list);
        });
        w.Draw();
        for (int i = 0; i < 6; i++)
        {
            w.Dispatch(new KeyDownEvent(Key.Tab));
        }

        w.Draw();
        fields[5].IsFocused.Should().BeTrue();
        list.ScrollOffset.Y.Should().Be(6 * 40 - 200);
    });

    static ImageData Checker()
    {
        byte[] px = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255];
        return ImageData.FromRgba(2, 2, px, premultiplied: true);
    }

    [Fact]
    public void An_image_sizes_its_box_by_its_natural_size_and_keeps_its_shape_when_narrowed() => Run(d =>
    {
        var wide = ImageData.FromRgba(200, 100, new byte[200 * 100 * 4], premultiplied: true);
        Node natural = default, retina = default, narrow = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().ItemsStart()
            .Child(natural = Image(wide))
            .Child(retina = Image(wide, pixelScale: 2))
            .Child(Div().W(100).Child(narrow = Image(wide))));
        w.Draw();
        ((natural.Layout.Width, natural.Layout.Height)).Should().Be((200f, 100f));
        ((retina.Layout.Width, retina.Layout.Height)).Should().Be((100f, 50f));
        ((narrow.Layout.Width, narrow.Layout.Height)).Should().Be((100f, 50f));
        w.Scene.ImageCount.Should().Be(3);
    });

    [Fact]
    public void An_image_from_a_file_loads_off_the_thread_then_lays_out() => Run(d =>
    {
        var dir = Directory.CreateTempSubdirectory("iodine-image-");
        try
        {
            var file = Path.Combine(dir.FullName, "checker.png");
            Png.Write(file, 4, 2, new byte[4 * 2 * 4]);
            Node img = default;
            var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().ItemsStart().Child(img = Image(file)));
            w.Draw();
            img.Layout.Width.Should().Be(0);
            var until = DateTime.UtcNow.AddSeconds(10);
            while (!d.HasPosted && DateTime.UtcNow < until)
            {
                Thread.Sleep(1);
            }

            d.RunDue();
            w.IsDirty.Should().BeTrue();
            w.Draw();
            ((img.Layout.Width, img.Layout.Height)).Should().Be((4f, 2f));
            w.Scene.ImageCount.Should().Be(1);
        }
        finally { dir.Delete(recursive: true); }
    });

    [Theory]
    [InlineData(ColorRange.Standard)]
    [InlineData(ColorRange.Wide)]
    public void An_image_from_a_file_keeps_its_colors_when_asked_to(ColorRange range) => Run(d =>
    {
        var dir = Directory.CreateTempSubdirectory("iodine-image-");
        try
        {
            var file = Path.Combine(dir.FullName, "red.png");
            File.WriteAllBytes(file, ColorTests.Png(1, 1, 6, [255, 0, 0, 255], ("iCCP", ColorTests.Iccp(ColorTests.DisplayP3))));
            Node img = default;
            var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().ItemsStart().Child(img = Image(file, range).Fit(ImageFit.Cover)));
            w.Draw();
            var until = DateTime.UtcNow.AddSeconds(10);
            while (!d.HasPosted && DateTime.UtcNow < until)
            {
                Thread.Sleep(1);
            }

            d.RunDue();
            w.Draw();
            w.Scene.ImageCount.Should().Be(1);
            var content = img.Store.ContentOf(img.Id)!;
            (content.Image!.Range, content.Fit).Should().Be((range, ImageFit.Cover));
        }
        finally { dir.Delete(recursive: true); }
    });

    [Fact]
    public void Covering_a_box_clips_the_image_to_it() => Run(d =>
    {
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .Child(Image(Checker(), ImageFit.Cover).W(100).H(50)));
        w.Draw();
        w.Scene.ClipCount.Should().Be(2);
        var s = w.Scene.SortedImages[0];
        s.Bounds.Should().Be(new Bounds(0, -50, 200, 200));
    });

    [Fact]
    public void Image_pages_let_go_of_the_images_drawn_longest_ago_when_over_budget()
    {
        var pages = new ImagePages { Budget = 1 << 20 };
        var a = ImageData.FromRgba(300, 300, new byte[300 * 300 * 4], true);
        var b = ImageData.FromRgba(300, 300, new byte[300 * 300 * 4], true);
        var c = ImageData.FromRgba(300, 300, new byte[300 * 300 * 4], true);
        var sa = pages.Place(a); pages.EndFrame();
        var sb = pages.Place(b); pages.EndFrame();
        var sc = pages.Place(c); pages.EndFrame();
        pages.HasPage(sa.Page).Should().BeFalse();
        (pages.HasPage(sb.Page) && pages.HasPage(sc.Page)).Should().BeTrue();
        (pages.Bytes <= pages.Budget).Should().BeTrue();

        var small = ImageData.FromRgba(16, 16, new byte[16 * 16 * 4], true);
        var s1 = pages.Place(small);
        pages.Place(small).Should().Be(s1);
    }

    [Fact]
    public void Paths_parse_and_rasterize_once_per_transform()
    {
        var path = VectorPath.Parse("M0 0 L10 0 L10 10 Z m 20 0 h 5 v 5 h -5 z");
        path.Bounds.Should().Be(new Bounds(0, 0, 25, 10));
        var arc = new PathBuilder().MoveTo(0, 0).ArcTo(10, 10, 0, false, true, 20, 0).ToPath();
        arc.Bounds.Height.Should().BeInRange(9.5f, 10.5f);

        var text = TextSystem.CreateDefault();
        var scene = new Scene();
        scene.Begin(new Size(200, 200));
        text.Paths.Paint(scene, path, Matrix3x2.Identity, Red, Bounds.Infinite);
        int tiles = text.Paths.TileCount;
        text.Paths.Paint(scene, path, Matrix3x2.CreateTranslation(50, 50), Red, Bounds.Infinite);
        text.Paths.TileCount.Should().Be(tiles);
        text.Paths.Paint(scene, path, Matrix3x2.CreateScale(2), Red, Bounds.Infinite);
        text.Paths.TileCount.Should().Be(tiles + 1);
        text.Paths.Paint(scene, path, Matrix3x2.Identity, Red, Bounds.Infinite, stroke: new StrokeStyle(2, LineCap.Round, LineJoin.Round));
        text.Paths.TileCount.Should().Be(tiles + 2);
        scene.SpriteCount.Should().Be(4);
    }

    [Fact]
    public void Equal_paths_share_coverage_and_a_large_one_is_cut_into_pieces()
    {
        var text = TextSystem.CreateDefault();
        var scene = new Scene();
        scene.Begin(new Size(2000, 2000));
        text.Paths.Paint(scene, VectorPath.Parse("M0 0 H10 V10 Z"), Matrix3x2.Identity, Red, Bounds.Infinite);
        text.Paths.Paint(scene, VectorPath.Parse("M0 0 H10 V10 Z"), Matrix3x2.Identity, Red, Bounds.Infinite);
        text.Paths.TileCount.Should().Be(1);

        int sprites = scene.SpriteCount;
        var big = new PathBuilder().AddRect(new Bounds(0, 0, 600, 600)).ToPath();
        text.Paths.Paint(scene, big, Matrix3x2.Identity, Red, Bounds.Infinite);
        scene.SpriteCount.Should().Be(sprites + 9);
        scene.Finish();
        float area = 0;
        for (int i = 0; i < scene.SpriteCount; i++)
        {
            if (scene.SortedSprites[i].Bounds.Width > 20)
            {
                area += scene.SortedSprites[i].Bounds.Width * scene.SortedSprites[i].Bounds.Height;
            }
        }

        area.Should().BeInRange(600 * 600, 602 * 602);
    }

    [Fact]
    public void Coverage_filled_in_pieces_matches_coverage_filled_whole()
    {
        var r = new Iodine.CSUI.Typography.GlyphRasterizer();
        var rng = new Random(3);
        r.BeginPath();
        r.PathMoveTo(3, 300);
        for (int x = 3; x < 700; x += 17)
        {
            r.PathLineTo(x, 20 + (float)rng.NextDouble() * 260);
        }

        r.PathLineTo(700, 300);
        r.PathClose();
        r.PathMoveTo(100.5f, 100.25f); r.PathLineTo(600.75f, 150.5f); r.PathLineTo(350.2f, 290.9f); r.PathClose();
        r.Finish().Should().BeTrue();
        int w = r.Width, h = r.Height;
        foreach (bool evenOdd in (ReadOnlySpan<bool>)[false, true])
        {
            var whole = new byte[w * h];
            r.Fill(whole, r.Left, r.Top, w, h, evenOdd);
            const int P = 100;
            for (int py = 0; py < h; py += P)
            {
                for (int px = 0; px < w; px += P)
                {
                    int pw = Math.Min(P, w - px), ph = Math.Min(P, h - py);
                    var piece = new byte[pw * ph];
                    r.Fill(piece, r.Left + px, r.Top + py, pw, ph, evenOdd);
                    for (int y = 0; y < ph; y++)
                    {
                        for (int x = 0; x < pw; x++)
                        {
                            int expected = whole[(py + y) * w + px + x], actual = piece[y * pw + x];
                            (Math.Abs(expected - actual) <= 1).Should().BeTrue($"evenOdd={evenOdd} at ({px + x},{py + y}): whole {expected}, piece {actual}");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void Lines_ending_on_a_pieces_side_stay_inside_it()
    {
        var r = new Iodine.CSUI.Typography.GlyphRasterizer();
        var rng = new Random(11);
        var piece = new byte[256 * 256];
        for (int n = 0; n < 3000; n++)
        {
            float phase = (float)rng.NextDouble() * 20, w = 300 + (float)rng.NextDouble() * 500, h = 60 + (float)rng.NextDouble() * 200;
            int steps = 40 + rng.Next(160);
            r.BeginPath();
            r.PathMoveTo(0, h);
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                r.PathLineTo(t * w, h * (0.5f - 0.35f * MathF.Sin(t * 12 + phase) * MathF.Cos(t * 3 - phase * 0.5f)));
            }
            r.PathLineTo(w, h);
            r.PathClose();
            r.Finish().Should().BeTrue();
            int size = n % 3 == 0 ? 256 : 17 + rng.Next(200);
            for (int py = 0; py < r.Height; py += size)
            {
                for (int px = 0; px < r.Width; px += size)
                {
                    int pw = Math.Min(size, r.Width - px), ph = Math.Min(size, r.Height - py);
                    r.Fill(piece.AsSpan(0, pw * ph), r.Left + px, r.Top + py, pw, ph, evenOdd: false);
                }
            }
        }
    }

    [Fact]
    public void A_full_atlas_is_emptied_and_windows_drawn_from_it_repaint() => Run(d =>
    {
        var text = new TextSystem(atlasSize: 256);
        var host = new WindowHostTests.RecordingHost(text);
        var radius = Signal(10f);
        var w = SignalWindow.Mount(host, () => Div().SizeFull()
            .Child(Text("Hello"))
            .Child(Canvas(() => radius.Value, (c, r) => c.Fill(new PathBuilder().AddCircle(30, 30, r).ToPath(), Red)).W(60).H(60)));
        var other = SignalWindow.Mount(host, () => Div().SizeFull().Child(Text("Another window")));
        w.Draw();
        other.Draw();
        other.IsDirty.Should().BeFalse();
        int version = other.Scene.Version;
        for (int i = 0; i < 80; i++)
        {
            radius.Value = 10 + i % 20 + i / 20 * 0.25f;
            w.Draw();
            w.Scene.SpriteCount.Should().Be(6);
        }
        (text.Atlas.Generation > 0).Should().BeTrue();
        other.IsDirty.Should().BeTrue();
        other.Draw();
        other.Scene.Version.Should().NotBe(version);
        other.IsDirty.Should().BeFalse();
    });

    [Fact]
    public void Svg_parses_shapes_with_their_paint_and_current_color()
    {
        var svg = SvgDocument.Parse("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="48" height="48">
              <g fill="currentColor">
                <circle cx="12" cy="12" r="10"/>
                <rect x="2" y="2" width="4" height="4" fill="#ff0000" stroke="blue" stroke-width="2"/>
              </g>
              <path d="M4 20 L20 20" stroke="currentColor" fill="none" stroke-linecap="round"/>
            </svg>
            """);
        svg.ViewBox.Should().Be(new Bounds(0, 0, 24, 24));
        svg.Size.Should().Be(new Size(48, 48));
        svg.Shapes.Count.Should().Be(3);
        svg.Shapes[0].Fill.Should().Be(new SvgPaint(White, Current: true));
        svg.Shapes[1].Fill!.Value.Color.Should().Be(Red);
        svg.Shapes[1].StrokeStyle.Width.Should().Be(2);
        svg.Shapes[2].Fill.Should().BeNull();
        svg.Shapes[2].StrokeStyle.Cap.Should().Be(LineCap.Round);
        svg.Shapes[0].Fill!.Value.Resolve(Green).Should().Be(Green);
    }

    [Fact]
    public void Svg_reading_skips_what_it_does_not_draw_and_decodes_entities()
    {
        var svg = SvgDocument.Parse("""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd" [
              <!ENTITY thing "ignored">
            ]>
            <!-- made by hand -->
            <svg:svg xmlns:svg="http://www.w3.org/2000/svg" viewBox='0 0 10 10'>
              <defs><linearGradient id="g"><stop offset="0"/></linearGradient><path d="M0 0 H5"/></defs>
              <svg:g style="fill: #00ff00; opacity: 0.5" transform="translate(1 2)">
                <title>A &amp; B &lt;C&gt;</title>
                <svg:rect x="0" y="0" width="2" height="&#x33;"/>
                <![CDATA[ <path d="M0 0"/> ]]>
              </svg:g>
              <circle cx="5" cy="5" r="1" fill="red"></circle>
            </svg:svg>
            """);
        svg.Shapes.Count.Should().Be(2);
        var rect = svg.Shapes[0];
        rect.Path.Bounds.Should().Be(new Bounds(1, 2, 2, 3));
        rect.Fill!.Value.Color.Should().Be(new Rgba(0, 1, 0, 0.5f));
        svg.Shapes[1].Fill!.Value.Color.Should().Be(Red);
        FluentActions.Invoking(() => SvgDocument.Parse("<html><body/></html>")).Should().ThrowExactly<FormatException>();
        FluentActions.Invoking(() => SvgDocument.Parse("<svg viewBox=0 0 1 1></svg>")).Should().ThrowExactly<FormatException>();
    }

    [Fact]
    public void Svg_gradients_are_found_wherever_defined_and_take_what_their_templates_give()
    {
        var svg = SvgDocument.Parse("""
            <svg viewBox="0 0 200 100" xmlns:xlink="http://www.w3.org/1999/xlink">
              <rect x="10" y="20" width="100" height="50" fill="url(#late)"/>
              <rect width="10" height="10" fill="url(#missing) #00ff00"/>
              <rect width="10" height="10" fill="url(#missing)" stroke="url('#late')" stroke-width="2"/>
              <defs>
                <linearGradient id="base" x1="0" y1="0" x2="0" y2="1" spreadMethod="reflect">
                  <stop offset="20%" stop-color="red"/>
                  <stop offset="0.1" style="stop-color: blue; stop-opacity: 0.5"/>
                  <stop offset="1" stop-color="currentColor"/>
                </linearGradient>
                <linearGradient id="late" href="#base" x2="1" y2="0"/>
                <radialGradient id="r" gradientUnits="userSpaceOnUse" cx="50%" cy="50" r="10" fx="130" xlink:href="#base"/>
                <linearGradient id="one"><stop offset="0.5" stop-color="#0000ff"/></linearGradient>
                <rect width="5" height="5"/>
              </defs>
              <circle cx="100" cy="50" r="10" fill="url(#r)" fill-opacity="0.5" transform="translate(5 0)"/>
              <rect width="10" height="10" fill="url(#one)"/>
            </svg>
            """);
        svg.Shapes.Count.Should().Be(5);

        var late = svg.Shapes[0].Fill!.Value;
        var g = late.Gradient!;
        g.Kind.Should().Be(GradientKind.Linear);
        ((g.X1, g.Y1, g.X2, g.Y2)).Should().Be((0f, 0f, 1f, 0f));
        g.Spread.Should().Be(GradientSpread.Reflect);
        g.BoundingBoxUnits.Should().BeTrue();
        g.Stops[0].Should().Be(new SvgStop(0.2f, new SvgPaint(Red)));
        g.Stops[1].Should().Be(new SvgStop(0.2f, new SvgPaint(new Rgba(0, 0, 1, 0.5f))));
        g.Stops[2].Should().Be(new SvgStop(1, new SvgPaint(White, Current: true)));
        Vector2.Transform(Vector2.Zero, late.Space).Should().Be(new Vector2(10, 20));
        Vector2.Transform(Vector2.One, late.Space).Should().Be(new Vector2(110, 70));

        svg.Shapes[1].Fill.Should().Be(new SvgPaint(Green));
        svg.Shapes[2].Fill.Should().BeNull();
        svg.Shapes[2].Stroke!.Value.Gradient.Should().BeSameAs(g);

        var radial = svg.Shapes[3].Fill!.Value;
        var r = radial.Gradient!;
        r.Kind.Should().Be(GradientKind.Radial);
        r.BoundingBoxUnits.Should().BeFalse();
        ((r.Cx, r.Cy, r.R)).Should().Be((100f, 50f, 10f));
        r.Fx.Should().BeApproximately(109.99f, MathF.Pow(10, -3));
        r.Fy.Should().Be(50f);
        r.Spread.Should().Be(GradientSpread.Reflect);
        radial.Color.A.Should().Be(0.5f);
        Vector2.Transform(new Vector2(100, 50), radial.Space).Should().Be(new Vector2(105, 50));

        svg.Shapes[4].Fill.Should().Be(new SvgPaint(new Rgba(0, 0, 1, 1)));
    }

    [Fact]
    public void Svg_gradients_draw_the_colours_their_geometry_puts_at_each_pixel()
    {
        string[] docs =
        [
            """
            <svg viewBox="0 0 200 200"><rect width="200" height="200" fill="url(#g)"/>
            <linearGradient id="g" x1="0.35" x2="0.6" gradientTransform="rotate(30 0.5 0.5)" spreadMethod="reflect">
              <stop offset="0" stop-color="#ff0000"/><stop offset="0.5" stop-color="#00ff00"/><stop offset="1" stop-color="#0000ff"/>
            </linearGradient></svg>
            """,
            """
            <svg viewBox="0 0 200 200"><rect width="200" height="200" fill="url(#g)"/>
            <radialGradient id="g" gradientUnits="userSpaceOnUse" cx="100" cy="100" r="45" fx="80" fy="90" spreadMethod="repeat">
              <stop offset="0" stop-color="#ffff00"/><stop offset="1" stop-color="#0000ff"/>
            </radialGradient></svg>
            """,
            """
            <svg viewBox="0 0 200 200"><rect y="50" width="200" height="100" fill="url(#g)"/>
            <radialGradient id="g"><stop offset="0.2" stop-color="#ffffff"/><stop offset="0.9" stop-color="#ff00ff"/></radialGradient></svg>
            """,
        ];
        foreach (var markup in docs)
        {
            var svg = SvgDocument.Parse(markup);
            var f = Render(() => Div().SizeFull().Child(Svg(svg).W(200).H(200)));
            var shape = svg.Shapes[0];
            var box = shape.Path.Bounds;
            for (int y = 4; y < 200; y += 13)
            {
                for (int x = 4; x < 200; x += 13)
                {
                    if (!box.Dilate(-2).Contains(new Point(x, y)))
                    {
                        continue;
                    }

                    Near(f[x, y], Expected(shape.Fill!.Value, x + 0.5f, y + 0.5f), 4);
                }
            }
        }
    }

    [Fact]
    public void Svg_clips_and_masks_are_found_wherever_defined_in_the_space_of_what_they_clip()
    {
        var svg = SvgDocument.Parse("""
            <svg viewBox="0 0 100 100">
              <rect x="10" y="20" width="40" height="20" clip-path="url(#box)"/>
              <g clip-path="url(#user)" mask="url(#m)" transform="translate(5 0)">
                <rect width="10" height="10"/>
                <circle cx="50" cy="50" r="5" clip-path="url(#missing)"/>
              </g>
              <rect width="10" height="10" mask="url(#box)"/>
              <defs>
                <clipPath id="box" clipPathUnits="objectBoundingBox"><rect x="0.5" width="0.5" height="1"/></clipPath>
                <clipPath id="user" clip-rule="evenodd"><circle cx="20" cy="20" r="10" clip-path="url(#box)"/><rect width="1" height="1"/></clipPath>
                <mask id="m"><rect width="100" height="100" fill="white"/></mask>
              </defs>
            </svg>
            """);
        svg.Shapes.Count.Should().Be(4);

        var own = svg.Shapes[0].Clip!;
        ((own.ClipPathCount, own.MaskCount)).Should().Be((1, 0));
        own.Clips[0][0].Path.Bounds.Should().Be(new Bounds(30, 20, 20, 20));

        var group = svg.Shapes[1].Clip!;
        ((group.ClipPathCount, group.MaskCount)).Should().Be((1, 1));
        group.Clips[0].Length.Should().Be(2);
        Close(new Bounds(15, 10, 20, 20), group.Clips[0][0].Path.Bounds);
        group.Clips[0][0].Rule.Should().Be(FillRule.EvenOdd);
        Close(new Bounds(5, 0, 100, 100), group.Masks[0].Content[0].Path.Bounds);
        Close(new Bounds(5 - 5.5f, -5.5f, 66, 66), group.Masks[0].Region.Bounds);
        var circle = svg.Shapes[2].Clip!;
        ((circle.ClipPathCount, circle.MaskCount)).Should().Be((1, 1));
        Close(group.Clips[0][0].Path.Bounds, circle.Clips[0][0].Path.Bounds);
        svg.Shapes[3].Clip.Should().BeNull();
    }

    [Fact]
    public void Svg_text_is_laid_out_in_its_fonts_into_outlines()
    {
        var svg = SvgDocument.Parse("""
            <svg viewBox="0 0 400 200" font-family="NoSuchFont, sans-serif">
              <text x="10" y="50" font-size="40">
                Hello   <tspan fill="#f00" font-weight="bold">big</tspan>
                world
              </text>
              <text x="200" y="120" font-size="2.5em" text-anchor="middle">Mid<title>not drawn</title></text>
              <text x="390" y="180" text-anchor="end" font-size="20">End</text>
              <text x="5" y="190" xml:space="preserve" font-size="20">a  b</text>
              <text x="5" y="190" font-size="20">a b</text>
              <defs><text>hidden</text></defs>
              <text/>
            </svg>
            """);
        svg.HasText.Should().BeTrue();
        svg.Shapes.Count.Should().Be(7);
        svg.Shapes.Should().AllSatisfy(s => s.Path.IsEmpty.Should().BeTrue());

        using var text = new TextSystem(atlasSize: 256);
        svg.LayOutText(text);
        var s = svg.Shapes;
        s.Should().AllSatisfy(x => x.Path.IsEmpty.Should().BeFalse());
        s[0].Fill!.Value.Color.Should().Be(Rgba.Black);
        s[1].Fill!.Value.Color.Should().Be(new Rgba(1, 0, 0, 1));
        s[0].Path.Bounds.X.Should().BeInRange(10, 14);
        (s[1].Path.Bounds.X > s[0].Path.Bounds.Right).Should().BeTrue();
        (s[2].Path.Bounds.X > s[1].Path.Bounds.Right).Should().BeTrue();
        s[0].Path.Bounds.Bottom.Should().BeInRange(49, 51);
        s[0].Path.Bounds.Height.Should().BeInRange(26, 31);
        var mid = s[3].Path.Bounds;
        (mid.X + mid.Width / 2).Should().BeInRange(197, 203);
        mid.Height.Should().BeInRange(26, 31);
        s[4].Path.Bounds.Right.Should().BeInRange(387, 390);
        (s[5].Path.Bounds.Width > s[6].Path.Bounds.Width + 3).Should().BeTrue();
    }

    [Fact]
    public void Svg_text_draws_where_it_is_laid_out_and_takes_gradients_and_clips()
    {
        static SvgDocument Doc(string body) => SvgDocument.Parse($"""<svg viewBox="0 0 200 200">{body}</svg>""");
        (int, int, int, int) red = (255, 0, 0, 255);

        var doc = Doc("""<text x="100" y="170" font-family="sans-serif" font-size="160" text-anchor="middle" fill="#ff0000">I</text>""");
        var f = Render(() => Div().SizeFull().Child(Svg(doc).W(200).H(200)));
        var ink = doc.Shapes[0].Path.Bounds;
        int cx = (int)(ink.X + ink.Width / 2), cy = (int)(ink.Y + ink.Height / 2);
        cx.Should().BeInRange(97, 103);
        Near(f[cx, cy], red);
        Near(f[cx, (int)ink.Y - 3], Clear);
        Near(f[(int)ink.X - 3, cy], Clear);

        doc = Doc("""
            <clipPath id="c" clipPathUnits="objectBoundingBox"><rect width="1" height="0.5"/></clipPath>
            <text x="100" y="170" font-family="sans-serif" font-size="160" text-anchor="middle" fill="#ff0000" clip-path="url(#c)">I</text>
            """);
        f = Render(() => Div().SizeFull().Child(Svg(doc).W(200).H(200)));
        ink = doc.Shapes[0].Path.Bounds;
        cx = (int)(ink.X + ink.Width / 2);
        Near(f[cx, (int)ink.Y + 4], red);
        Near(f[cx, (int)ink.Bottom - 4], Clear);

        doc = Doc("""
            <linearGradient id="g" x2="0" y2="1"><stop offset="0" stop-color="#f00"/><stop offset="1" stop-color="#00f"/></linearGradient>
            <text x="100" y="170" font-family="sans-serif" font-size="160" text-anchor="middle" fill="url(#g)">I</text>
            """);
        f = Render(() => Div().SizeFull().Child(Svg(doc).W(200).H(200)));
        ink = doc.Shapes[0].Path.Bounds;
        cx = (int)(ink.X + ink.Width / 2);
        var top = f[cx, (int)ink.Y + 2];
        var bottom = f[cx, (int)ink.Bottom - 2];
        (top.Item1 > top.Item3 + 60).Should().BeTrue($"top {top}");
        (bottom.Item3 > bottom.Item1 + 60).Should().BeTrue($"bottom {bottom}");
    }

    static void Close(Bounds expected, Bounds actual)
    {
        (MathF.Abs(expected.X - actual.X) < 1e-3f && MathF.Abs(expected.Y - actual.Y) < 1e-3f
            && MathF.Abs(expected.Width - actual.Width) < 1e-3f && MathF.Abs(expected.Height - actual.Height) < 1e-3f).Should().BeTrue($"expected {expected}, got {actual}");
    }

    [Fact]
    public void Svg_clips_and_masks_cut_and_fade_what_they_hold()
    {
        static SvgDocument Doc(string body) => SvgDocument.Parse($"""<svg viewBox="0 0 200 200">{body}</svg>""");
        (int, int, int, int) red = (255, 0, 0, 255);

        var f = Render(() => Div().SizeFull().Child(Svg(Doc("""
            <clipPath id="c"><circle cx="100" cy="100" r="50"/></clipPath>
            <rect width="200" height="200" fill="#ff0000" clip-path="url(#c)"/>
            """)).W(200).H(200)));
        Near(f[100, 100], red);
        Near(f[100, 55], red);
        Near(f[100, 45], Clear);
        Near(f[20, 20], Clear);

        f = Render(() => Div().SizeFull().Child(Svg(Doc("""
            <clipPath id="c" clipPathUnits="objectBoundingBox" clip-rule="evenodd">
              <path d="M0.5 0 A0.5 0.5 0 1 1 0.5 1 A0.5 0.5 0 1 1 0.5 0 Z M0.5 0.25 A0.25 0.25 0 1 1 0.5 0.75 A0.25 0.25 0 1 1 0.5 0.25 Z"/>
            </clipPath>
            <rect x="50" y="50" width="100" height="100" fill="#ff0000" clip-path="url(#c)"/>
            """)).W(200).H(200)));
        Near(f[100, 100], Clear);
        Near(f[100, 62], red);
        Near(f[100, 45], Clear);

        f = Render(() => Div().SizeFull().Child(Svg(Doc("""
            <clipPath id="c"><rect width="100" height="200"/></clipPath>
            <g clip-path="url(#c)"><rect width="200" height="90" fill="#ff0000"/><rect y="110" width="200" height="90" fill="#00ff00"/></g>
            """)).W(200).H(200)));
        Near(f[50, 50], red);
        Near(f[150, 50], Clear);
        Near(f[50, 150], (0, 255, 0, 255));
        Near(f[150, 150], Clear);

        f = Render(() => Div().SizeFull().Child(Svg(Doc("""
            <linearGradient id="g" gradientUnits="userSpaceOnUse" x1="0" x2="200"><stop offset="0" stop-color="#fff"/><stop offset="1" stop-color="#000"/></linearGradient>
            <mask id="m"><rect width="200" height="200" fill="url(#g)"/></mask>
            <rect width="200" height="200" fill="#ff0000" mask="url(#m)"/>
            """)).W(200).H(200)));
        foreach (int x in (ReadOnlySpan<int>)[3, 50, 100, 150, 196])
        {
            float lum = 1 - (x + 0.5f) / 200;
            var (cr, cg, cb, _) = Clear;
            Near(f[x, 100], ((int)MathF.Round(cr + (255 - cr) * lum), (int)MathF.Round(cg * (1 - lum)), (int)MathF.Round(cb * (1 - lum)), 255), 4);
        }
    }

    /// <summary>
    /// What an opaque gradient puts at a point (the viewBox drawn at 1 px a unit), worked out another way than the
    /// shader does: a radial gradient's place along it is found by bisection, not the quadratic's root.
    /// </summary>
    static (int, int, int, int) Expected(SvgPaint paint, float x, float y)
    {
        var g = paint.Gradient!;
        Matrix3x2.Invert(paint.Space, out var inverse);
        var q = Vector2.Transform(new Vector2(x, y), inverse);
        float t;
        if (g.Kind == GradientKind.Linear)
        {
            var d = new Vector2(g.X2 - g.X1, g.Y2 - g.Y1);
            t = Vector2.Dot(q - new Vector2(g.X1, g.Y1), d) / d.LengthSquared();
        }
        else
        {
            var focus = new Vector2(g.Fx, g.Fy);
            var centre = new Vector2(g.Cx, g.Cy);
            float Outside(float s) => Vector2.Distance(q, focus + s * (centre - focus)) - (g.Fr + s * (g.R - g.Fr));
            float lo = 0, hi = 100;
            for (int i = 0; i < 60; i++)
            {
                float mid = (lo + hi) / 2; if (Outside(mid) > 0)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }
            t = lo;
        }
        t = g.Spread switch
        {
            GradientSpread.Repeat => t - MathF.Floor(t),
            GradientSpread.Reflect => (t - 2 * MathF.Floor(t / 2)) is var u && u > 1 ? 2 - u : t - 2 * MathF.Floor(t / 2),
            _ => Math.Clamp(t, 0, 1),
        };
        var stops = g.Stops;
        var c = stops[0].Color.Color;
        if (t >= stops[^1].Offset)
        {
            c = stops[^1].Color.Color;
        }
        else
        {
            for (int i = 1; i < stops.Count; i++)
            {
                if (t < stops[i].Offset)
                {
                    if (t > stops[i - 1].Offset)
                    {
                        float k = (t - stops[i - 1].Offset) / (stops[i].Offset - stops[i - 1].Offset);
                        Rgba a = stops[i - 1].Color.Color, b = stops[i].Color.Color;
                        c = new Rgba(a.R + (b.R - a.R) * k, a.G + (b.G - a.G) * k, a.B + (b.B - a.B) * k, 1);
                    }
                    break;
                }
            }
        }

        return ((int)MathF.Round(c.R * 255), (int)MathF.Round(c.G * 255), (int)MathF.Round(c.B * 255), 255);
    }

    sealed class Frame(byte[] rgba, int width)
    {
        public (int R, int G, int B, int A) this[int x, int y]
        {
            get
            {
                int i = (y * width + x) * 4;
                return (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
            }
        }
    }

    static readonly (int, int, int, int) Clear = (0x11, 0x12, 0x14, 255);

    [Fact]
    public void A_window_closed_before_it_drew_leaves_the_next_one_drawing()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        Run(_ =>
        {
            var text = TextSystem.CreateDefault();
            new HeadlessHost(gpu.Gpu, text, new Size(20, 20), 1f).Dispose();
            using var host = new HeadlessHost(gpu.Gpu, text, new Size(20, 20), 1f);
            using var w = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0xFF0000)));
            w.Draw();
            Near(new Frame(host.ReadPixels(), 20)[10, 10], (255, 0, 0, 255));
        });
    }

    [Fact]
    public void A_part_of_a_picture_is_read_as_the_whole_has_it()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        Run(_ =>
        {
            var text = TextSystem.CreateDefault();
            using var host = new HeadlessHost(gpu.Gpu, text, new Size(100, 40), 1f);
            using var w = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0x0000FF)).Child(
                Div().Absolute().Left(30).Top(10).W(5).H(4).Bg(Rgba.Hex(0xFF0000))));
            w.Draw();
            var part = new byte[7 * 6 * 4];
            host.ReadPixels(29, 9, 7, 6, part);

            var frame = new Frame(part, 7);
            Near(frame[0, 0], (0, 0, 255, 255));
            Near(frame[1, 1], (255, 0, 0, 255));
            Near(frame[5, 4], (255, 0, 0, 255));
            Near(frame[6, 5], (0, 0, 255, 255));
        });
    }

    Frame Render(Func<Node> app, int width = 200, int height = 200)
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        Frame? frame = null;
        Run(_ =>
        {
            using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(width, height), 1f);
            using var w = SignalWindow.Mount(host, app);
            w.Draw();
            frame = new Frame(host.ReadPixels(), width);
        });
        return frame!;
    }

    static void Near((int R, int G, int B, int A) actual, (int R, int G, int B, int A) expected, int tolerance = 3)
    {
        (Math.Abs(actual.R - expected.R) <= tolerance && Math.Abs(actual.G - expected.G) <= tolerance
            && Math.Abs(actual.B - expected.B) <= tolerance).Should().BeTrue($"expected {expected}, got {actual}");
    }

    [Fact]
    public void A_window_that_draws_nothing_shows_its_theme_s_background_and_follows_it()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        Run(_ =>
        {
            Themes.Mode = ThemeMode.Light;
            using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(20, 20), 1f);
            using var w = SignalWindow.Mount(host, static () => Div().SizeFull());
            w.Draw();
            Near(new Frame(host.ReadPixels(), 20)[10, 10], (255, 255, 255, 255));
            int version = w.Scene.Version;

            Themes.Mode = ThemeMode.Dark;
            w.Draw().Should().BeTrue();

            Near(new Frame(host.ReadPixels(), 20)[10, 10], Clear);
            w.Scene.Version.Should().Be(version, "the same scene is shown over another colour");
            w.Draw().Should().BeFalse();
        });
    }

    [Fact]
    public void A_live_layer_moved_in_place_shows_the_pixels_a_repaint_would()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        Run(_ =>
        {
            var t = Signal(Transform.Identity);
            using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(200, 200), 2f);
            using var w = SignalWindow.Mount(host, () => Div().SizeFull().Child(
                Div().Absolute().Left(50).Top(50).W(100).H(100).Bg(White).Rounded(16).OverflowHidden().Transform(() => t.Value).Children(
                    Div().W(120).H(40).Bg(Red),
                    Div().W(60).H(60).Bg(Blue).Rounded(30))));
            w.Draw();
            t.Value = Transform.Rotate(5);
            w.Draw();
            t.Value = Transform.Rotate(30).Then(Transform.Translate(20, -10));
            int version = w.Scene.Version;
            w.Draw();
            w.Scene.Version.Should().Be(version);
            var moved = host.ReadPixels();
            w.InvalidatePaint();
            w.Draw();
            w.Scene.Version.Should().NotBe(version);
            moved.Should().Equal(host.ReadPixels());
        });
    }

    [Fact]
    public void A_linear_gradient_runs_from_its_first_stop_to_its_last()
    {
        var f = Render(() => Div().SizeFull().Child(Div().W(200).H(20).Bg(Gradient.Linear(90, Red, Blue))));
        Near(f[0, 10], (255, 0, 0, 255), 4);
        Near(f[199, 10], (0, 0, 255, 255), 4);
        Near(f[100, 10], (127, 0, 127, 255), 4);
        Near(f[100, 30], Clear);
    }

    [Fact]
    public void A_radial_gradient_spreads_from_its_centre()
    {
        var f = Render(() => Div().SizeFull().Child(Div().W(200).H(200).Bg(Gradient.Radial(White, new Rgba(0, 0, 0, 1)))));
        Near(f[100, 100], (255, 255, 255, 255), 4);
        (f[150, 100].R < f[120, 100].R && f[120, 100].R < f[100, 100].R).Should().BeTrue();
        (f[0, 0].R < 10).Should().BeTrue();
    }

    [Fact]
    public void A_rounded_clip_cuts_the_child_at_the_corner()
    {
        var f = Render(() => Div().SizeFull().P(10).Child(Div().W(100).H(100).Rounded(40).OverflowHidden().Child(Div().SizeFull().Bg(Red))));
        Near(f[12, 12], Clear);
        Near(f[60, 60], (255, 0, 0, 255));
        Near(f[60, 11], (255, 0, 0, 255));
        Near(f[108, 108], Clear);
    }

    [Fact]
    public void Opacity_fades_a_node_and_its_children_together()
    {
        var f = Render(() => Div().SizeFull()
            .Child(Div().W(100).H(100).Opacity(0.5f).Child(Div().SizeFull().Bg(White))));
        var expected = ((255 + Clear.Item1) / 2, (255 + Clear.Item2) / 2, (255 + Clear.Item3) / 2, 255);
        Near(f[50, 50], expected, 2);
        Near(f[150, 50], Clear);
    }

    [Fact]
    public void A_turned_bar_draws_turned()
    {
        var f = Render(() => Div().SizeFull()
            .Child(Div().Absolute().Left(20).Top(90).W(160).H(20).Bg(Red).Transform(Transform.Rotate(90))));
        Near(f[100, 30], (255, 0, 0, 255));
        Near(f[30, 100], Clear);
    }

    [Fact]
    public void An_image_draws_its_texels_stretched_over_its_box()
    {
        var img = Checker();
        var f = Render(() => Div().SizeFull().Child(Image(img, ImageFit.Fill).W(100).H(100)));
        Near(f[20, 20], (255, 0, 0, 255), 2);
        Near(f[80, 20], (0, 255, 0, 255), 2);
        Near(f[20, 80], (0, 0, 255, 255), 2);
        Near(f[80, 80], (255, 255, 255, 255), 2);
        var middle = f[50, 50];
        middle.R.Should().BeInRange(100, 155);
        Near(f[150, 150], Clear);
    }

    [Fact]
    public void A_canvas_fills_and_strokes_paths()
    {
        var triangle = VectorPath.Parse("M10 10 L90 10 L10 90 Z");
        var line = VectorPath.Parse("M110 50 L190 50");
        var f = Render(() => Div().SizeFull().Child(Canvas(c =>
        {
            c.Fill(triangle, Red);
            c.Stroke(line, new StrokeStyle(10), Green);
        }).SizeFull()));
        Near(f[25, 25], (255, 0, 0, 255));
        Near(f[80, 80], Clear);
        Near(f[150, 50], (0, 255, 0, 255));
        Near(f[150, 60], Clear);
    }

    [Fact]
    public void An_svg_icon_takes_the_text_colour()
    {
        var svg = SvgDocument.Parse("""<svg viewBox="0 0 10 10"><circle cx="5" cy="5" r="4" fill="currentColor"/></svg>""");
        var f = Render(() => Div().SizeFull().Child(Svg(svg).W(100).H(100).TextColor(Green)));
        Near(f[50, 50], (0, 255, 0, 255));
        Near(f[3, 3], Clear);
    }

    [Fact]
    public void An_overlay_shows_outside_its_parents_clip()
    {
        var f = Render(() => Div().SizeFull()
            .Child(Div().W(50).H(50).OverflowHidden()
                .Child(Div().Absolute().Left(60).Top(0).W(40).H(40).Bg(Red).Overlay())));
        Near(f[80, 20], (255, 0, 0, 255));
    }
}
