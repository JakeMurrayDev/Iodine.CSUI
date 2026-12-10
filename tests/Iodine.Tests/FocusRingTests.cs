using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

/// <summary>
/// Outlines and the built-in focus ring: drawn outside the box over what it holds, clipped only by what clips the
/// box, shown in place when focus on a node becomes visible (from the keyboard), in its theme's focus colour.
/// </summary>
public class FocusRingTests
{
    static readonly Rgba Red = new(1, 0, 0, 1), White = new(1, 1, 1, 1);

    static WindowHostTests.RecordingHost NewHost() => new(TextSystem.CreateDefault());

    static bool Press(SignalWindow w, Key key, Modifiers m = Modifiers.None) => w.Dispatch(new KeyDownEvent(key, m));

    static void Click(SignalWindow w, Node n)
    {
        var at = n.WindowPosition + new Point(2, 2);
        w.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        w.Dispatch(new MouseUpEvent(at, MouseButton.Left));
    }

    /// <summary>The scene's quads whose border is <paramref name="width"/> device px and whose inside is clear: outlines.</summary>
    static List<QuadPrim> Outlines(SignalWindow w, float width = FocusRing.Width * 2)
    {
        var list = new List<QuadPrim>();
        for (int i = 0; i < w.Scene.QuadCount; i++)
        {
            var q = w.Scene.Quad(i);
            if (q.Background.IsTransparent && q.BorderWidths.Top == width) list.Add(q);
        }
        return list;
    }

    [Fact]
    public void Tab_shows_the_ring_in_place_and_a_click_does_not()
    {
        Node a = default, b = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().P(20).FlexCol().Gap(10).Children(
            a = Div().W(100).H(30).Bg(White).Rounded(6).Focusable(),
            b = Div().W(100).H(30).Bg(White).Focusable(),
            Div().W(100).H(30).Bg(White)));               // not focusable: no ring
        w.Draw();
        Assert.Empty(Outlines(w));                        // no ring shows: none drawn, so the pointer's frames pay nothing
        int version = w.Scene.Version;

        Press(w, Key.Tab);
        w.Draw();
        Assert.NotEqual(version, w.Scene.Version);       // the first ring: one repaint, which draws every ring ready
        var rings = Outlines(w);
        Assert.Equal(2, rings.Count);
        version = w.Scene.Version;
        var ring = rings.Single(q => !q.BorderColor.IsTransparent);
        Assert.Equal(Themes.AppNow.Focus, ring.BorderColor);
        var box = a.WindowPosition;
        float grow = FocusRing.Offset + FocusRing.Width;
        Assert.Equal(new Bounds((box.X - grow) * 2, (box.Y - grow) * 2, (100 + 2 * grow) * 2, (30 + 2 * grow) * 2), ring.Bounds);
        Assert.Equal((6 + grow) * 2, ring.CornerRadii.TopLeft);   // follows the rounded corners

        Press(w, Key.Tab);
        w.Draw();
        Assert.Equal(version, w.Scene.Version);
        ring = Outlines(w).Single(q => !q.BorderColor.IsTransparent);
        Assert.Equal(0, ring.CornerRadii.TopLeft);       // square corners stay square
        Assert.Equal((b.WindowPosition.Y - grow) * 2, ring.Bounds.Y);

        Assert.Equal(version, w.Scene.Version);          // the next Tab restyles two quads in place

        Click(w, a);                                      // the pointer: focus moves, the ring doesn't show
        w.Draw();
        Assert.True(a.IsFocused);
        Assert.NotEqual(version, w.Scene.Version);       // the last ring gone: one repaint drops them all
        Assert.Empty(Outlines(w));
        version = w.Scene.Version;
        Click(w, b);                                      // the pointer moving focus costs nothing
        w.Draw();
        Assert.Equal(version, w.Scene.Version);
        Press(w, Key.Tab);                                // a ring again: a repaint draws them
        w.Draw();
        Assert.True(a.IsFocused);
        Assert.Equal(2, Outlines(w).Count);
    }

    [Fact]
    public void A_node_can_opt_out_or_draw_its_own_and_a_text_field_draws_none()
    {
        Node plain = default, own = default, field = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().P(20).FlexCol().Gap(10).Children(
            Div().W(100).H(30).Focusable().FocusRing(false),
            own = Div().W(100).H(30).Focusable().FocusVisible(s => s.Outline(3, 1, t => t.Danger)),
            plain = Div().W(100).H(30).Focusable(),
            field = TextField("hi")));
        w.Draw();
        Assert.Empty(Outlines(w));                        // no ring shows, so none is held ready
        Press(w, Key.Tab);                                // the opted-out one first: nothing shows, but focus is
        w.Draw();                                         // visible, so the rings are held ready from now on
        Assert.Single(Outlines(w));                       // only the plain one has a ring
        Assert.All(Outlines(w), q => Assert.True(q.BorderColor.IsTransparent));
        Press(w, Key.Tab);
        Press(w, Key.Tab);                                // the plain one: its ring shows
        w.Draw();
        Assert.True(plain.IsFocused);
        Assert.False(Outlines(w).Single().BorderColor.IsTransparent);
        Press(w, Key.Tab, Modifiers.Shift);
        Press(w, Key.Tab, Modifiers.Shift);              // back to the opted-out one: nothing shows
        w.Draw();
        Assert.All(Outlines(w), q => Assert.True(q.BorderColor.IsTransparent));
        Press(w, Key.Tab);                                // its own outline, not the ring
        w.Draw();
        Assert.True(own.IsFocused);
        var mine = Outlines(w, 6).Single();
        Assert.Equal(Themes.AppNow.Danger, mine.BorderColor);
        Assert.Equal((own.WindowPosition.X - 4) * 2, mine.Bounds.X);
        Assert.All(Outlines(w), q => Assert.True(q.BorderColor.IsTransparent));
        Press(w, Key.Tab);
        Press(w, Key.Tab);
        w.Draw();
        Assert.True(field.IsFocused || field.ChildNodes.Any(c => c.IsFocused) || w.Focused.IsAlive);
        Assert.All(Outlines(w), q => Assert.True(q.BorderColor.IsTransparent));   // a field shows focus with its border
        Assert.Empty(Outlines(w, 6));                     // its own goes with focus
    }

    [Fact]
    public void A_ring_is_drawn_over_what_the_box_holds_outside_its_clip_and_clipped_by_its_ancestors()
    {
        Node card = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().Absolute().Left(0).Top(0).W(300).H(200).OverflowHidden().Child(
                card = Div().Absolute().Left(-10).Top(50).W(100).H(40).OverflowHidden().Rounded(8).Focusable()
                    .Child(Div().W(200).H(80).Bg(Red)))));
        w.Draw();
        Press(w, Key.Tab);
        w.Draw();
        int ringIndex = -1, childIndex = -1;
        for (int i = 0; i < w.Scene.QuadCount; i++)
        {
            var q = w.Scene.Quad(i);
            if (q.Background == Red) childIndex = i;
            if (!q.BorderColor.IsTransparent && q.Background.IsTransparent) ringIndex = i;
        }
        Assert.True(ringIndex > childIndex);              // over what it holds
        var ring = w.Scene.Quad(ringIndex);
        Assert.Equal(new Bounds(0, 0, 600, 400), ring.ContentMask);   // its parent's clip, not its own
    }

    [Fact]
    public void A_shown_ring_takes_a_new_theme_and_one_under_a_provided_theme_takes_that()
    {
        var dark = Signal(false);
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().P(20).FlexCol().Gap(10).Children(
            Div().W(100).H(30).Focusable(),
            ProvideTheme(() => dark.Value ? Theme.Dark : Theme.Light with { Focus = Red }, () => Div().W(100).H(30).Focusable())));
        Themes.Mode = ThemeMode.Light;
        try
        {
            w.Draw();
            Press(w, Key.Tab);
            w.Draw();
            Assert.Equal(Theme.Light.Focus, Outlines(w).Single(q => !q.BorderColor.IsTransparent).BorderColor);
            int version = w.Scene.Version;
            Themes.Mode = ThemeMode.Dark;
            w.Draw();
            Assert.Equal(Theme.Dark.Focus, Outlines(w).Single(q => !q.BorderColor.IsTransparent).BorderColor);
            Assert.Equal(version, w.Scene.Version);
            Press(w, Key.Tab);
            w.Draw();
            Assert.Equal(Red, Outlines(w).Single(q => !q.BorderColor.IsTransparent).BorderColor);
            dark.Value = true;
            w.Draw();
            Assert.Equal(Theme.Dark.Focus, Outlines(w).Single(q => !q.BorderColor.IsTransparent).BorderColor);
        }
        finally { Themes.Mode = ThemeMode.System; }
    }

    [Fact]
    public void An_outline_on_any_box_takes_no_room_and_its_colour_restyles_in_place()
    {
        var hot = Signal(false);
        Node box = default, next = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().FlexCol().Children(
            box = Div().W(100).H(30).Outline(1, 3, Red).Hover(s => s.Outline(1, 3, White)),
            next = Div().W(100).H(30)));
        w.Draw();
        Assert.Equal(30, next.WindowPosition.Y);
        var o = Outlines(w, 2).Single();
        Assert.Equal(Red, o.BorderColor);
        Assert.Equal(new Bounds(-8, -8, 216, 76), o.Bounds);
        int version = w.Scene.Version;
        w.Dispatch(new MouseMoveEvent(new Point(50, 15)));
        w.Draw();
        Assert.Equal(White, Outlines(w, 2).Single().BorderColor);
        Assert.Equal(version, w.Scene.Version);
    }
}
