using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A field shows focus by its border, and gives the border back the color it had.</summary>
public sealed class FieldBorderTests
{
    static readonly Rgba s_red = Rgba.Hex(0xC42B1C), s_green = Rgba.Hex(0x107C10);

    static void Show(Func<Node> build, Action<TestWindow, Node> check) => TestWindow.Run(() =>
    {
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = build()), new Size(400, 300));
        check(w, field);
    });

    static void FocusAndLeave(TestWindow w, Node field, Action? between = null)
    {
        field.Focus();
        w.Draw();
        field.Style.BorderColor.Should().Be(Themes.App.Focus);
        between?.Invoke();
        w.Draw();
        w.Window.ClearFocus();
        w.Draw();
    }

    [Fact]
    public void The_apps_color_is_back_once_focus_has_left() => Show(static () => TextField().BorderColor(s_red), static (w, field) =>
    {
        FocusAndLeave(w, field);
        field.Style.BorderColor.Should().Be(s_red);
    });

    [Fact]
    public void A_color_given_while_focused_stays() => Show(static () => TextField(), static (w, field) =>
    {
        FocusAndLeave(w, field, () => field.BorderColor(s_green));
        field.Style.BorderColor.Should().Be(s_green);
    });

    [Fact]
    public void Each_side_keeps_its_own_color() => Show(static () => TextField().BorderColor(s_red).BorderBColor(s_green), static (w, field) =>
    {
        var before = field.Style;
        field.Focus();
        w.Draw();
        w.Window.ClearFocus();
        w.Draw();
        field.Style.Should().Be(before);
    });

    [Fact]
    public void A_field_with_state_styles_gets_its_color_back() =>
        Show(static () => TextField().BorderColor(s_red).Hover(static s => s.Bg(s_green)), static (w, field) =>
        {
            FocusAndLeave(w, field);
            field.Style.BorderColor.Should().Be(s_red);
        });

    [Fact]
    public void A_border_in_transition_gets_its_color_back() =>
        Show(static () => TextField().BorderColor(s_red).Transition(StyleProps.BorderColor, 100), static (w, field) =>
        {
            w.Advance(TimeSpan.FromSeconds(1));
            field.Focus();
            w.Advance(TimeSpan.FromMilliseconds(40));
            w.Window.ClearFocus();
            w.Advance(TimeSpan.FromMilliseconds(40));
            field.Focus();
            w.Advance(TimeSpan.FromSeconds(1));
            field.Style.BorderColor.Should().Be(Themes.App.Focus);
            w.Window.ClearFocus();
            w.Advance(TimeSpan.FromSeconds(1));
            field.Style.BorderColor.Should().Be(s_red);
        });

    [Fact]
    public void A_plain_field_follows_a_theme_that_changes_while_it_has_focus() => Show(static () => TextField(), static (w, field) =>
    {
        try
        {
            Themes.Mode = ThemeMode.Light;
            FocusAndLeave(w, field, static () => Themes.Mode = ThemeMode.Dark);
            field.Style.BorderColor.Should().Be(Theme.Dark.BorderStrong);
        }
        finally
        {
            Themes.Mode = ThemeMode.System;
        }
    });
}
