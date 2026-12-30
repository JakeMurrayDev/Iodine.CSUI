using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Nodes that show the system's own views and its glass: where the scene has them, who draws which glass, and who gets the pointer.</summary>
public class NativeViewTests
{
    static readonly Rgba Red = Rgba.Hex(0xFF0000);

    /// <summary>Something that can be kept and let go as a view can. Nothing shows it: no test here has a window of the system's.</summary>
    static NativeItem Item(out nint view)
    {
        view = 1;
        if (OperatingSystem.IsMacOS())
        {
            ObjC.LoadAppKit().Should().BeTrue();
            view = AppleView.New(AppleView.Plain == "UIView" ? "UIView" : "NSView", default);
        }

        return NativeItem.Hosting(view);
    }

    static Node Hosted(NativeItem item, float x, float y, float side) => HostView(item).Absolute().Left(x).Top(y).Size(side);

    static Node Below(Func<Length> top, NativeItem item) =>
        Div().SizeFull().OverflowHidden().FlexCol().Children(Div().FlexNone().H(top), HostView(item).Size(200).FlexNone());

    static NativeItem[] Shown(TestWindow w) => [.. w.Window.Scene.Natives.ToArray().Select(static n => n.Item)];

    static TestWindow WithNativeGlass(Func<Node> app)
    {
        var w = new TestWindow(app);
        w.Host.NativeGlass = true;
        w.Window.InvalidatePaint();
        w.Draw();
        return w;
    }

    [Fact]
    public void A_view_lies_where_its_node_does_in_its_corners_clip_and_layer() => TestWindow.Run(() =>
    {
        var item = Item(out _);
        var opacity = Signal(1f);
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Absolute().Left(10).Top(10).Size(100).OverflowHidden().Child(
            Hosted(item, 20, 20, 200).Rounded(12).Opacity(() => opacity.Value))));
        w.Draw();
        var n = w.Window.Scene.Natives[0];
        n.Bounds.Should().Be(new Bounds(60, 60, 400, 400), "the window has two device pixels to a point");
        n.ContentMask.Should().Be(new Bounds(20, 20, 200, 200));
        n.CornerRadii.Should().Be(Corners.All(24));

        opacity.Value = 0.5f;
        w.Draw();
        n = w.Window.Scene.Natives[0];
        w.Window.Scene.Layers[n.Layer].Opacity.Should().Be(0.5f);
    });

    [Fact]
    public void A_view_out_of_sight_is_not_shown_and_comes_back() => TestWindow.Run(() =>
    {
        var item = Item(out _);
        var top = Signal(0f);
        using var w = new TestWindow(() => Below(() => top.Value, item));
        w.Draw();
        Shown(w).Should().Equal(item);
        top.Value = 5000;
        w.Draw();
        Shown(w).Should().BeEmpty();
        top.Value = 10;
        w.Draw();
        Shown(w).Should().Equal(item);
    });

    [Fact]
    public void The_view_is_let_go_with_its_node() => TestWindow.Run(() =>
    {
        var there = Signal(true);
        var item = Item(out nint view);
        using var w = new TestWindow(() => Div().Child(Div().Show(() => there.Value, () => HostView(item).Size(50))));
        w.Draw();
        item.View.Should().Be(view);
        there.Value = false;
        w.Draw();
        item.View.Should().Be(0);
        Shown(w).Should().BeEmpty();
    });

    [Fact]
    public void A_screen_reader_finds_the_view_in_place_of_its_node() => TestWindow.Run(() =>
    {
        var item = Item(out _);
        var hidden = Signal(false);
        var modal = Signal(false);
        var there = Signal(true);
        var name = Signal("Map");
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().Inert(() => modal.Value).Show(() => there.Value, () =>
                HostView(item).Size(100).Role(Role.Image).Label(() => name.Value).AccessibilityHidden(() => hidden.Value))));
        w.Draw();
        w.Query(Role.Image, "Map").Should().NotBeNull("a system that doesn't look into the view has the node");

        w.Host.HeardNatives = [];
        w.Window.InvalidatePaint();
        w.Draw();
        w.Host.HeardNatives.Should().ContainSingle();
        w.Host.HeardNatives[item].Should().Be("Map");
        w.QueryAll(Role.Image).Should().BeEmpty("it would be found twice");

        name.Value = "Chart";
        w.Draw();
        w.Host.HeardNatives[item].Should().Be("Chart");

        modal.Value = true;
        w.Draw();
        w.Host.HeardNatives.Should().BeEmpty("a dialog hides what is under it");
        modal.Value = false;
        w.Draw();
        w.Host.HeardNatives.Should().ContainKey(item);

        hidden.Value = true;
        w.Draw();
        w.Host.HeardNatives.Should().BeEmpty("the app hid it");
        hidden.Value = false;
        w.Draw();
        w.Host.HeardNatives.Should().ContainKey(item);

        there.Value = false;
        w.Draw();
        UiStore.Current.NativeNodes.Should().BeEmpty();
    });

    [Fact]
    public void A_pointer_meets_the_view_where_nothing_that_takes_it_lies_above() => TestWindow.Run(() =>
    {
        var item = Item(out _);
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Hosted(item, 0, 0, 200),
            Div().Absolute().Left(0).Top(0).Size(50).OnClick(static _ => { }).Child(Text("Over")),
            Div().Absolute().Left(100).Top(0).Size(50).Bg(Red)));
        w.Draw();
        w.Window.NativeAt(new Point(20, 20)).Should().BeNull("a button lies there");
        w.Window.NativeAt(new Point(120, 20)).Should().Be(item, "what takes no pointer doesn't keep one from it");
        w.Window.NativeAt(new Point(60, 150)).Should().Be(item);
        w.Window.NativeAt(new Point(300, 20)).Should().BeNull();
    });

    [Fact]
    public void A_view_whose_node_lets_pointers_through_or_is_disabled_takes_none() => TestWindow.Run(() =>
    {
        NativeItem through = Item(out _), disabled = Item(out _);
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Hosted(through, 0, 0, 100).PointerPassThrough(true), Hosted(disabled, 200, 0, 100).Disabled(static () => true)));
        w.Draw();
        w.Window.NativeAt(new Point(50, 50)).Should().BeNull();
        w.Window.NativeAt(new Point(250, 50)).Should().BeNull();
    });

    /// <summary>The view takes the pointer, so nothing of the window's own is pressed, and a popup stayed open over a map that was being moved.</summary>
    [Theory]
    [InlineData(PointerKind.Mouse)]
    [InlineData(PointerKind.Touch)]
    public void A_press_on_a_view_closes_a_popup_it_lies_outside_of(PointerKind pointer) => TestWindow.Run(() =>
    {
        NativeItem outside = Item(out _), inside = Item(out _);
        List<(PointerPhase Phase, bool Outside)> heard = [];
        Node there = default, trigger = default;
        var popup = new Popup(Signal(false));
        using var w = new TestWindow(() => Div().SizeFull().OnWindowPointer(e => heard.Add((e.Phase, e.Target == there))).Children(
            there = Hosted(outside, 300, 300, 100),
            trigger = Div().Size(40),
            popup.Portal(() => popup.Positioner(Div()).Child(popup.Surface(Div().Child(HostView(inside).Size(60)), Role.Dialog)))));
        popup.AddTrigger(trigger);
        popup.Show(trigger);
        w.Draw();
        w.Draw();
        var at = w.Window.Scene.Natives.ToArray().Single(n => n.Item == inside).Bounds;
        w.Window.NativePressed(new MouseDownEvent(new Point(at.X / 2 + 5, at.Y / 2 + 5), MouseButton.Left, Pointer: pointer));
        popup.Open.Should().BeTrue("the view is in it");
        heard.Clear();
        w.Window.NativePressed(new MouseDownEvent(new Point(350, 350), MouseButton.Left, Pointer: pointer));
        popup.Open.Should().BeFalse();
        heard.Should().Equal((PointerPhase.Down, true), (PointerPhase.Up, true));
    });

    /// <summary>A field that kept the focus while a web page's had the keyboard showed a caret, and a click on it typed into the page.</summary>
    [Fact]
    public void Focus_takes_the_keyboard_back_from_a_view_that_had_it() => TestWindow.Run(() =>
    {
        Node field = default, button = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Gap(10).Children(
            field = TextField().W(200).H(30), button = Div().Size(50).Focusable()));
        w.Click(field);
        w.Host.NativeKeyboard = true;
        w.Click(field);
        w.Focused.Should().Be(field);
        (w.Host.NativeKeyboard, w.Host.TextInput, w.Host.TextInputsStarted).Should().Be((false, true, 2));

        w.Host.NativeKeyboard = true;
        w.Window.SetFocus(button);
        w.Host.NativeKeyboard.Should().BeFalse("a dialog's button that gets the focus gets the keys");

        w.Host.NativeKeyboard = true;
        w.Click(new Point(300, 300));
        (w.Host.NativeKeyboard, w.Focused.IsAlive).Should().Be((false, false));
    });

    [Fact]
    public void Windows_and_Linux_refuse_a_view_and_say_so_beforehand() => TestWindow.Run(() =>
    {
        NativeViews.Supported.Should().Be(OperatingSystem.IsMacOS() || OperatingSystem.IsIOS());
        using var w = new TestWindow(static () => Div());
        if (NativeViews.Supported)
        {
            ((Func<Node>)(static () => NativeView(0))).Should().Throw<ArgumentException>().WithMessage("Iodine: *");
        }
        else
        {
            ((Func<Node>)(static () => NativeView(1))).Should().Throw<PlatformNotSupportedException>().WithMessage("Iodine: *");
        }
    });

    [Fact]
    public void The_framework_draws_glass_unless_a_view_lies_under_it_or_the_app_says_otherwise() => TestWindow.Run(() =>
    {
        var item = Item(out _);
        static Node Piece(float x, GlassDrawing drawing) => Div().Absolute().Left(x).Top(10).Size(40).Glass(new Glass { Drawing = drawing });
        using var w = WithNativeGlass(() => Div().SizeFull().Children(
            Hosted(item, 0, 0, 200),
            Piece(10, GlassDrawing.Automatic), Piece(60, GlassDrawing.Rendered), Piece(300, GlassDrawing.Automatic), Piece(400, GlassDrawing.Native)));
        w.Window.Scene.Natives.ToArray().Select(static n => n.Bounds.X).Should().BeEquivalentTo([0f, 20, 800]);
        w.Window.Scene.GlassCount.Should().Be(2);

        w.Host.NativeGlass = false;
        w.Window.InvalidatePaint();
        w.Draw();
        Shown(w).Should().Equal(item);
        w.Window.Scene.GlassCount.Should().Be(4, "where the system has none the framework draws all of it");
    });

    [Fact]
    public void The_systems_glass_follows_the_theme_the_tint_and_the_variant_in_place() => TestWindow.Run(() =>
    {
        var tint = Signal<Rgba?>(null);
        using var w = WithNativeGlass(() => ProvideTheme(static () => Theme.Dark, () => Div().SizeFull().Child(
            Div().Size(40).Glass(() => Glass.Clear with { Drawing = GlassDrawing.Native, Tint = tint.Value }))));
        var piece = Shown(w).Should().ContainSingle().Subject;
        piece.Look.Should().Be(new NativeGlassLook(Clear: true, Dark: true, default));
        int version = w.Window.Scene.Version;
        tint.Value = Red;
        w.Draw();
        piece.Look.Should().Be(new NativeGlassLook(Clear: true, Dark: true, Red));
        w.Window.Scene.Version.Should().Be(version);
    });

    [Fact]
    public void Pressed_glass_of_the_systems_moves_with_what_lies_on_it_and_lights_up() => TestWindow.Run(() =>
    {
        Node button = default;
        using var w = WithNativeGlass(() => Div().SizeFull().Children(
            Div().Absolute().Left(200).Top(0).Size(40).Glass(new Glass { Drawing = GlassDrawing.Native }).Child(Div().Size(5).Bg(Red)),
            button = Div().Absolute().Left(100).Top(100).Size(44).Rounded(22).Glass(new Glass { Drawing = GlassDrawing.Native, Interactive = true }).Child(Div().Size(5).Bg(Red))));
        w.Window.Scene.LevelCount.Should().Be(2);
        w.Press(button);
        w.Advance(TimeSpan.FromSeconds(1));
        var scene = w.Window.Scene;
        var n = scene.Natives.ToArray().Single(static n => n.Bounds.X == 200);
        scene.Layers[n.Layer].Transform.M11.Should().BeApproximately(1.36f, 0.01f);
        Lights(scene).Should().ContainSingle(static a => a > 0.15f);
        scene.LevelCount.Should().Be(2, "it needs no surface of its own while it is pressed");
        w.Release();
        w.Advance(TimeSpan.FromSeconds(1));
        Lights(w.Window.Scene).Should().NotContain(static a => a > 0);

        static float[] Lights(Scene s) => [.. s.SortedQuads[..s.QuadCount].Where(static q => q.Background is { R: 1, G: 1, B: 1 }).Select(static q => q.Background.A)];
    });

    [Fact]
    public void Glass_the_framework_draws_stays_its_own_when_it_is_pressed_beside_a_view() => TestWindow.Run(() =>
    {
        var item = Item(out _);
        Node button = default;
        using var w = WithNativeGlass(() => Div().SizeFull().Children(
            Hosted(item, 0, 0, 100),
            button = Div().Absolute().Left(200).Top(200).Size(44).Glass(Glass.Regular with { Interactive = true })));
        w.Press(button);
        w.Advance(TimeSpan.FromSeconds(0.1));
        (w.Window.Scene.GlassCount, w.Window.Scene.Natives.Length).Should().Be((1, 1));
        w.Release();
    });

    [Fact]
    public void Scrolling_and_pressing_the_systems_views_and_glass_allocate_nothing() => TestWindow.Run(() =>
    {
        var item = Item(out _);
        var top = Signal(0f);
        Node button = default;
        using var w = WithNativeGlass(() => Div().SizeFull().Children(
            Below(() => top.Value, item),
            Div().Absolute().Left(0).Top(0).W(300).H(60).GlassGroup().Children(
                Div().Size(50).Glass(Glass.Regular with { Drawing = GlassDrawing.Native }).Child(Text("A")),
                button = Div().Size(50).Glass(Glass.Regular with { Drawing = GlassDrawing.Native, Interactive = true }).Child(Text("B")))));
        w.CheckAllocations(i => top.Value = i % 50);
        w.CheckAllocations(i =>
        {
            if (i % 20 == 0) { w.Press(button); }
            if (i % 20 == 10) { w.Release(); }
            w.Advance(TimeSpan.FromMilliseconds(16));
        });
    });
}
