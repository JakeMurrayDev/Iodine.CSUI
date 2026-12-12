using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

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
            if (q.Background.IsTransparent && q.BorderWidths.Top == width)
            {
                list.Add(q);
            }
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
            Div().W(100).H(30).Bg(White)));
        w.Draw();
        Outlines(w).Should().BeEmpty();
        int version = w.Scene.Version;

        Press(w, Key.Tab);
        w.Draw();
        w.Scene.Version.Should().NotBe(version);
        var rings = Outlines(w);
        rings.Count.Should().Be(2);
        version = w.Scene.Version;
        var ring = rings.Single(q => !q.BorderColor.IsTransparent);
        ring.BorderColor.Should().Be(Themes.AppNow.Focus);
        var box = a.WindowPosition;
        float grow = FocusRing.Offset + FocusRing.Width;
        ring.Bounds.Should().Be(new Bounds((box.X - grow) * 2, (box.Y - grow) * 2, (100 + 2 * grow) * 2, (30 + 2 * grow) * 2));
        ring.CornerRadii.TopLeft.Should().Be((6 + grow) * 2);

        Press(w, Key.Tab);
        w.Draw();
        w.Scene.Version.Should().Be(version);
        ring = Outlines(w).Single(q => !q.BorderColor.IsTransparent);
        ring.CornerRadii.TopLeft.Should().Be(0);
        ring.Bounds.Y.Should().Be((b.WindowPosition.Y - grow) * 2);

        w.Scene.Version.Should().Be(version);

        Click(w, a);
        w.Draw();
        a.IsFocused.Should().BeTrue();
        w.Scene.Version.Should().NotBe(version);
        Outlines(w).Should().BeEmpty();
        version = w.Scene.Version;
        Click(w, b);
        w.Draw();
        w.Scene.Version.Should().Be(version);
        Press(w, Key.Tab);
        w.Draw();
        a.IsFocused.Should().BeTrue();
        Outlines(w).Count.Should().Be(2);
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
        Outlines(w).Should().BeEmpty();
        Press(w, Key.Tab);
        w.Draw();
        Outlines(w).Should().ContainSingle();
        Outlines(w).Should().AllSatisfy(q => q.BorderColor.IsTransparent.Should().BeTrue());
        Press(w, Key.Tab);
        Press(w, Key.Tab);
        w.Draw();
        plain.IsFocused.Should().BeTrue();
        Outlines(w).Single().BorderColor.IsTransparent.Should().BeFalse();
        Press(w, Key.Tab, Modifiers.Shift);
        Press(w, Key.Tab, Modifiers.Shift);
        w.Draw();
        Outlines(w).Should().AllSatisfy(q => q.BorderColor.IsTransparent.Should().BeTrue());
        Press(w, Key.Tab);
        w.Draw();
        own.IsFocused.Should().BeTrue();
        var mine = Outlines(w, 6).Single();
        mine.BorderColor.Should().Be(Themes.AppNow.Danger);
        mine.Bounds.X.Should().Be((own.WindowPosition.X - 4) * 2);
        Outlines(w).Should().AllSatisfy(q => q.BorderColor.IsTransparent.Should().BeTrue());
        Press(w, Key.Tab);
        Press(w, Key.Tab);
        w.Draw();
        (field.IsFocused || field.ChildNodes.Any(c => c.IsFocused) || w.Focused.IsAlive).Should().BeTrue();
        Outlines(w).Should().AllSatisfy(q => q.BorderColor.IsTransparent.Should().BeTrue());
        Outlines(w, 6).Should().BeEmpty();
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
            if (q.Background == Red)
            {
                childIndex = i;
            }

            if (!q.BorderColor.IsTransparent && q.Background.IsTransparent)
            {
                ringIndex = i;
            }
        }
        (ringIndex > childIndex).Should().BeTrue();
        var ring = w.Scene.Quad(ringIndex);
        ring.ContentMask.Should().Be(new Bounds(0, 0, 600, 400));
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
            Outlines(w).Single(q => !q.BorderColor.IsTransparent).BorderColor.Should().Be(Theme.Light.Focus);
            int version = w.Scene.Version;
            Themes.Mode = ThemeMode.Dark;
            w.Draw();
            Outlines(w).Single(q => !q.BorderColor.IsTransparent).BorderColor.Should().Be(Theme.Dark.Focus);
            w.Scene.Version.Should().Be(version);
            Press(w, Key.Tab);
            w.Draw();
            Outlines(w).Single(q => !q.BorderColor.IsTransparent).BorderColor.Should().Be(Red);
            dark.Value = true;
            w.Draw();
            Outlines(w).Single(q => !q.BorderColor.IsTransparent).BorderColor.Should().Be(Theme.Dark.Focus);
        }
        finally { Themes.Mode = ThemeMode.System; }
    }

    [Fact]
    public void A_theme_sizes_the_ring_and_a_switch_to_another_size_repaints_it()
    {
        Node a = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().P(20).FlexCol().Gap(10).Children(
            a = Div().W(100).H(30).Focusable(),
            Div().W(100).H(30).Focusable()));
        Themes.Mode = ThemeMode.Light;
        Themes.LightTheme = Theme.Light with { FocusRingWidth = 3, FocusRingOffset = 0 };
        try
        {
            w.Draw();
            Press(w, Key.Tab);
            w.Draw();
            Outlines(w, 6).Count.Should().Be(2);
            var box = a.WindowPosition;
            Outlines(w, 6).Single(q => !q.BorderColor.IsTransparent).Bounds
                .Should().Be(new Bounds((box.X - 3) * 2, (box.Y - 3) * 2, 106 * 2, 36 * 2));
            int version = w.Scene.Version;
            Press(w, Key.Tab);
            w.Draw();
            w.Scene.Version.Should().Be(version);

            Themes.LightTheme = Theme.Light;
            w.Draw();
            w.Scene.Version.Should().NotBe(version);
            Outlines(w, 6).Should().BeEmpty();
            Outlines(w).Count.Should().Be(2);
            float grow = FocusRing.Offset + FocusRing.Width;
            Outlines(w).Single(q => !q.BorderColor.IsTransparent).Bounds.Size.Width.Should().Be((100 + 2 * grow) * 2);
            version = w.Scene.Version;
            Press(w, Key.Tab);
            w.Draw();
            w.Scene.Version.Should().Be(version);
        }
        finally
        {
            Themes.LightTheme = Theme.Light;
            Themes.Mode = ThemeMode.System;
        }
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
        next.WindowPosition.Y.Should().Be(30);
        var o = Outlines(w, 2).Single();
        o.BorderColor.Should().Be(Red);
        o.Bounds.Should().Be(new Bounds(-8, -8, 216, 76));
        int version = w.Scene.Version;
        w.Dispatch(new MouseMoveEvent(new Point(50, 15)));
        w.Draw();
        Outlines(w, 2).Single().BorderColor.Should().Be(White);
        w.Scene.Version.Should().Be(version);
    }
}
