using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a window answers when an iPad asks how its pointer looks at a place.</summary>
public class SystemPointerTests
{
    static PointerLook At(TestWindow w, float x, float y) => ((IWindowContent)w.Window).PointerAt(new Point(x, y));

    static Node Box(float x, float y, float width = 100, float height = 40) => Div().Absolute().Left(x).Top(y).W(width).H(height);

    [Fact]
    public void Where_no_node_asks_the_pointer_is_the_systems_own()
    {
        using var w = new TestWindow(() => Div().SizeFull().Child(Box(0, 0).OnClick(_ => { })));

        At(w, 10, 10).Should().Be(default(PointerLook));
        At(w, 300, 300).Should().Be(default(PointerLook));
    }

    [Fact]
    public void A_node_that_asks_gives_its_box_its_corners_and_its_effect()
    {
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Box(10, 20).Rounded(8).PointerEffect(PointerEffect.Lift),
            Box(10, 80).Rounded(500).PointerEffect()));

        var lifted = At(w, 15, 25);
        lifted.Region.Should().Be(new Bounds(10, 20, 100, 40));
        (lifted.Effect, lifted.Radius).Should().Be((PointerEffect.Lift, 8f));
        var chosen = At(w, 50, 100);
        (chosen.Effect, chosen.Radius).Should().Be((PointerEffect.Automatic, 20f), "corners go no further than half the side");
        chosen.Node.Should().NotBe(lifted.Node);
        At(w, 5, 25).Node.Should().Be(0);
    }

    [Fact]
    public void The_innermost_node_that_asks_decides_and_an_effect_goes_before_its_cursor()
    {
        using var w = new TestWindow(() => Div().SizeFull().Child(
            Box(0, 0, 200, 200).PointerEffect(PointerEffect.Hover).Cursor(CursorStyle.Pointer).Children(
                Box(0, 0).Cursor(CursorStyle.ResizeEW),
                Box(0, 100).OnClick(_ => { }))));

        At(w, 10, 10).Should().Match<PointerLook>(static l => l.Effect == PointerEffect.None && l.Cursor == CursorStyle.ResizeEW);
        At(w, 10, 110).Effect.Should().Be(PointerEffect.Hover);
    }

    [Fact]
    public void A_disabled_node_has_no_effect()
    {
        using var w = new TestWindow(() => Div().SizeFull().Child(Box(0, 0).PointerEffect().Disabled()));

        At(w, 10, 10).Effect.Should().Be(PointerEffect.None);
    }

    [Fact]
    public void Over_text_that_can_be_edited_it_is_an_I_beam_as_tall_as_a_line()
    {
        using var w = new TestWindow(() => Div().SizeFull().Child(TextField("Some text").W(200).H(60).TextSize(20)));

        var look = At(w, 20, 30);
        look.Cursor.Should().Be(CursorStyle.Text);
        look.Line.Should().Be(26);
    }

    [Fact]
    public void A_node_cut_off_by_the_view_that_scrolls_it_has_the_part_that_shows()
    {
        Node view = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(view = Div().W(100).H(100).OverflowYScroll().FlexCol().Children(
            Div().H(60).FlexNone().PointerEffect(), Div().H(500).FlexNone())));
        w.Window.Dispatch(new ScrollWheelEvent(new Point(10, 10), new Point(0, -40), Precise: true));
        w.Draw();

        At(w, 10, 10).Region.Should().Be(new Bounds(0, 0, 100, 20));
        At(w, 10, 30).Node.Should().Be(0);
    }

    [Fact]
    public void While_a_node_is_dragged_it_says_how_the_pointer_looks_everywhere()
    {
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Box(0, 0).Cursor(CursorStyle.ResizeEW).OnPan(_ => true),
            Box(0, 100).PointerEffect(PointerEffect.Lift).OnClick(_ => { })));

        w.Window.Dispatch(new MouseDownEvent(new Point(10, 10), MouseButton.Left));
        w.Window.Dispatch(new MouseMoveEvent(new Point(300, 300)));
        var held = At(w, 300, 300);
        held.Cursor.Should().Be(CursorStyle.ResizeEW);
        held.Region.Should().Be(new Bounds(0, 0, w.Host.LogicalSize.Width, w.Host.LogicalSize.Height));
        w.Window.Dispatch(new MouseUpEvent(new Point(300, 300), MouseButton.Left));
        At(w, 300, 300).Node.Should().Be(0);

        w.Window.Dispatch(new MouseDownEvent(new Point(10, 110), MouseButton.Left));
        At(w, 12, 112).Region.Should().Be(new Bounds(0, 100, 100, 40), "a pressed button keeps its own shape");
        w.Window.Dispatch(new MouseUpEvent(new Point(10, 110), MouseButton.Left));
    }

    [Fact]
    public void A_node_that_comes_under_a_pointer_at_rest_has_the_system_ask_again()
    {
        var shown = Signal(false);
        using var w = new TestWindow(() => Div().SizeFull().Show(() => shown.Value, () => Box(0, 0).PointerEffect()));
        w.Window.Dispatch(new MouseMoveEvent(new Point(10, 10)));
        w.Draw();
        int asked = w.Host.PointerStales;

        shown.Value = true;
        w.Draw();
        w.Host.PointerStales.Should().Be(asked + 1);
        w.Window.InvalidatePaint();
        w.Draw();
        w.Host.PointerStales.Should().Be(asked + 1, "nothing about it changed");
        At(w, 10, 10).Effect.Should().Be(PointerEffect.Automatic);
    }

    [Fact]
    public void Making_the_systems_pointer_allocates_nothing()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("the Objective-C runtime is Apple's");
        }

        Shapes();
        ObjC.Selector(new string('a', 300) + ":").Should().NotBe(ObjC.Selector(new string('a', 299) + ":"), "a long name isn't cut");
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            Shapes();
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);

        static void Shapes()
        {
            var pool = ObjC.PoolPush();
            foreach (var cursor in (ReadOnlySpan<CursorStyle>)[CursorStyle.Text, CursorStyle.Crosshair, CursorStyle.Pointer])
            {
                UIKitPointer.Shaped(new PointerLook(1, new Bounds(0, 0, 100, 40), cursor, PointerEffect.None, 6, 20), 2);
            }

            ObjC.PoolPop(pool);
        }
    }
}
