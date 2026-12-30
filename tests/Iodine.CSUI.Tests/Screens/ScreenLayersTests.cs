using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Screens that move with the system's own views on them, and with glass on them and over them.</summary>
public class ScreenLayersTests
{
    static readonly Rgba Back = Rgba.Hex(0x0000FF), Front = Rgba.Hex(0x00FF00);

    internal static NativeItem Item()
    {
        nint view = 1;
        if (OperatingSystem.IsMacOS())
        {
            ObjC.LoadAppKit().Should().BeTrue();
            view = AppleView.New(AppleView.Plain == "UIView" ? "UIView" : "NSView", default);
        }

        return NativeItem.Hosting(view);
    }

    /// <summary>Two screens, each a color, the one beneath or the one in front with a view of the system's on it from edge to edge.</summary>
    static App Hosting(NativeItem item, string on, Func<Node, Node>? around = null)
    {
        var a = new App("A", "B").Show(s => Div().SizeFull().Bg(s.Value == "A" ? Back : Front).Children(
            s.Value == on ? HostView(item).Absolute().Left(0).Top(100).W(400).H(200) : Div(),
            Div().Absolute().Left(0).Top(600).W(400).H(50).Glass()), around: around);
        a.Window.Host.NativeGlass = true;
        a.Window.Window.InvalidatePaint();
        a.Window.Draw();
        return a;
    }

    static void Swipe(App a, float by)
    {
        a.Window.Window.Dispatch(new MouseDownEvent(new Point(5, 400), MouseButton.Left, Pointer: PointerKind.Touch));
        for (int i = 0; i <= 10; i++)
        {
            a.Window.Advance(Ms(10));
            a.Window.Window.Dispatch(new MouseMoveEvent(new Point(5 + 14 + (by * i / 10), 400), Pointer: PointerKind.Touch));
            a.Window.Draw();
        }

        a.Stack.IsSwiping.Should().BeTrue();
    }

    static void LetGo(App a)
    {
        a.Window.Window.Dispatch(new MouseUpEvent(new Point(5, 400), MouseButton.Left, Pointer: PointerKind.Touch) { IsCanceled = true });
        a.Settle();
    }

    /// <summary>The level a color is drawn at.</summary>
    static int LevelOf(Scene scene, Rgba color)
    {
        for (int level = 0; level < scene.LevelCount; level++)
        {
            for (int i = scene.LevelStart(level); i < scene.LevelStart(level + 1); i++)
            {
                var batch = scene.Batches[i];
                if (batch.Kind == PrimitiveKind.Quad && scene.SortedQuads[batch.Start..(batch.Start + batch.Count)].ToArray().Any(q => q.Background == color))
                {
                    return level;
                }
            }
        }

        return -1;
    }

    [Fact]
    public void A_view_on_the_screen_beneath_lies_under_the_one_in_front_and_moves_with_its_own() => OnPhone(() =>
    {
        var item = Item();
        using var a = Hosting(item, on: "A");
        var scene = a.Window.Window.Scene;
        scene.Natives.Length.Should().Be(0, "the screen it is on is covered");
        Swipe(a, 200);
        var view = scene.Natives[0];
        view.Item.Should().Be(item);
        LevelOf(scene, Back).Should().BeLessThan(view.Level);
        LevelOf(scene, Front).Should().BeGreaterThanOrEqualTo(view.Level);
        scene.Layers[view.Layer].Transform.M31.Should().BeApproximately(2 * a.X("A"), 0.5f, "two device pixels to a point");
        LetGo(a);
        scene.Natives.Length.Should().Be(0);
    });

    [Fact]
    public void A_view_on_the_screen_in_front_moves_with_it() => OnPhone(() =>
    {
        var item = Item();
        using var a = Hosting(item, on: "B");
        var scene = a.Window.Window.Scene;
        scene.Natives.Length.Should().Be(1);
        Swipe(a, 200);
        var view = scene.Natives[0];
        LevelOf(scene, Front).Should().BeLessThan(view.Level);
        scene.Layers[view.Layer].Transform.M31.Should().BeApproximately(2 * a.X("B"), 0.5f);
        LetGo(a);
        scene.Natives.Length.Should().Be(1);
    });

    [Fact]
    public void Only_a_view_on_the_arriving_screen_takes_a_finger_while_they_move() => OnPhone(() =>
    {
        var item = Item();
        using var a = Hosting(item, on: "A");
        a.Path.Pop();
        a.Window.Draw().Advance(Ms(100));
        a.X("B").Should().BeInRange(100, 380);
        a.Window.Window.NativeAt(new Point(60, 200)).Should().Be(item);
        a.Window.Window.NativeAt(new Point(395, 200)).Should().BeNull("the screen that goes lies over it there");

        a.Settle();
        a.Path.Push("B");
        a.Window.Draw().Advance(Ms(100));
        a.X("B").Should().BeInRange(20, 380);
        a.Window.Window.NativeAt(new Point(5, 200)).Should().BeNull("it goes itself");
    });

    [Fact]
    public void A_finger_at_the_edge_goes_back_also_over_a_view_that_would_take_it() => OnPhone(() =>
    {
        var item = Item();
        using var a = Hosting(item, on: "B");
        a.Window.Window.NativeAt(new Point(5, 200), touch: true).Should().BeNull("the window has the finger, and the stack takes it");
        a.Window.Window.NativeAt(new Point(5, 200)).Should().Be(item, "a mouse doesn't swipe, and VoiceOver finds the view");
        a.Window.Window.NativeAt(new Point(395, 200), touch: true).Should().Be(item);
        a.Window.Window.NativeAt(new Point(200, 200), touch: true).Should().Be(item, "elsewhere the view goes first, as a slider does");
        a.Stack.Swipe = BackSwipe.None;
        a.Window.Window.NativeAt(new Point(5, 200), touch: true).Should().Be(item);
    });

    [Fact]
    public void At_the_root_a_view_has_the_edge() => OnPhone(() =>
    {
        var item = Item();
        using var a = Hosting(item, on: "A");
        a.Path.Pop();
        a.Settle();
        a.Window.Window.NativeAt(new Point(5, 200), touch: true).Should().Be(item);
    });

    [Fact]
    public void Glass_over_the_screens_shows_a_view_that_slides_under_it_and_is_the_frameworks_again_once_they_are_still() => OnPhone(() =>
    {
        var item = Item();
        using var a = Hosting(item, on: "A", around: host => Div().SizeFull().Children(host, Div().Absolute().Left(0).Top(120).W(400).H(44).Glass()));
        var scene = a.Window.Window.Scene;
        (scene.Natives.Length, scene.GlassCount).Should().Be((0, 2), "no view shows");
        Swipe(a, 200);
        scene.Natives.ToArray().Select(static n => n.Item).Should().Contain(item).And.HaveCountGreaterThan(1, "only the system's glass shows what the system's view does");
        LetGo(a);
        (scene.Natives.Length, scene.GlassCount).Should().Be((0, 2));
    });

    [Fact]
    public void Frames_of_a_swipe_with_the_systems_views_and_glass_allocate_nothing() => OnPhone(() =>
    {
        var item = Item();
        using var a = Hosting(item, on: "A", around: host => Div().SizeFull().Children(host, Div().Absolute().Left(0).Top(120).W(400).H(44).Glass()));
        Swipe(a, 100);
        a.Window.CheckAllocations(i =>
        {
            a.Window.Window.Dispatch(new MouseMoveEvent(new Point(120 + (i % 50), 400), Pointer: PointerKind.Touch));
            a.Window.Draw();
        });
        LetGo(a);
    });
}
