using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What shows where an app sets no colour: text in its theme's text colour, over its theme's background. And the tokens
/// an app adds to a theme.
/// </summary>
public class ThemeDefaultsTests
{
    static readonly Rgba Red = Rgba.Hex(0xFF0000), Green = Rgba.Hex(0x00FF00);

    sealed record Brand(Rgba Canvas, float Gap);

    sealed record Motion(int Quick);

    internal static double Contrast(Rgba a, Rgba b)
    {
        static double Linear(float v) => v <= 0.04045f ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        static double Luminance(Rgba c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    static Rgba Over(Rgba top, Rgba under) => new(
        top.R * top.A + under.R * (1 - top.A), top.G * top.A + under.G * (1 - top.A), top.B * top.A + under.B * (1 - top.A), 1);

    static Rgba Painted(Node text) => text.Store.PaintedTextColor(text.Id);

    static Node LineOf(Node field) => field.ChildNodes.First();

    static void InMode(ThemeMode mode, Action test) => TestWindow.Run(() =>
    {
        Themes.Mode = mode;
        _ = Themes.App;
        test();
    });

    public static TheoryData<ThemeMode, bool, string> Fields()
    {
        var data = new TheoryData<ThemeMode, bool, string>();
        foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
        {
            foreach (bool provided in new[] { false, true })
            {
                foreach (string field in new[] { "text", "secure", "area", "rich" })
                {
                    data.Add(mode, provided, field);
                }
            }
        }

        return data;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_on_the_accent_and_in_it_is_readable_in_both_themes(bool dark)
    {
        var t = dark ? Theme.Dark : Theme.Light;
        foreach (var shade in new[] { t.Accent, t.AccentHover, t.AccentPressed })
        {
            Contrast(t.TextOnAccent, shade).Should().BeGreaterThanOrEqualTo(4.5, "a button's label is on {0}", shade);
        }

        foreach (var shade in new[] { t.Accent, t.AccentHover })
        {
            foreach (var surface in new[] { t.Background, t.Surface, t.SurfaceRaised })
            {
                Contrast(shade, surface).Should().BeGreaterThanOrEqualTo(4.5, "a link in {0} is on {1}", shade, surface);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Red_green_and_amber_are_readable_as_text_over_their_own_tint_and_under_a_label(bool dark)
    {
        var t = dark ? Theme.Dark : Theme.Light;
        foreach (var color in new[] { t.Danger, t.Warning, t.Success })
        {
            foreach (var surface in new[] { t.Background, t.Surface, t.SurfaceRaised })
            {
                Contrast(color, surface).Should().BeGreaterThanOrEqualTo(4.5, "{0} is written on {1}", color, surface);
                Contrast(color, Over(color.WithAlpha(0.15f), surface)).Should().BeGreaterThanOrEqualTo(4.5, "{0} is written on a panel it tints, on {1}", color, surface);
            }

            Contrast(t.Background, color).Should().BeGreaterThanOrEqualTo(4.5, "a button's label is on {0}", color);
            Contrast(t.TextOnAccent, color).Should().BeGreaterThanOrEqualTo(4.5, "a button's label is on {0}", color);
        }
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void A_field_with_no_colours_set_is_readable(ThemeMode mode, bool provided, string kind) => InMode(mode, () =>
    {
        Node field = default;
        Node Make() => field = kind switch
        {
            "text" => TextField("hello", "hint"),
            "secure" => SecureField("hello", "hint"),
            "area" => TextArea("hello", "hint"),
            _ => RichTextArea("hello", "hint"),
        };
        using var w = new TestWindow(() => provided
            ? Div().TextColor(static t => t.Text).Child(ProvideTheme(() => mode == ThemeMode.Light ? Theme.Dark : Theme.Light, Make))
            : Div().Child(Make()));
        w.Draw();

        Contrast(Painted(LineOf(field)), field.Background).Should().BeGreaterThanOrEqualTo(4.5);
        Contrast(Painted(field.ChildNodes.Last()), field.Background).Should().BeGreaterThanOrEqualTo(4.5, "the placeholder is text too");
    });

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void Text_in_a_window_that_sets_no_colours_is_readable_and_follows_the_theme(ThemeMode mode) => InMode(mode, () =>
    {
        Node text = default;
        using var w = new TestWindow(() => Div().Child(text = Text("hello")));
        w.Draw();
        Contrast(Painted(text), w.Window.Background).Should().BeGreaterThanOrEqualTo(4.5);
        Painted(text).Should().Be(Themes.App.Text);
        w.Window.Background.Should().Be(Themes.App.Background);

        Themes.Mode = mode == ThemeMode.Light ? ThemeMode.Dark : ThemeMode.Light;
        w.Draw();

        Painted(text).Should().Be(Themes.App.Text);
        w.Window.Scene.SpriteColor(0).Should().Be(Themes.App.Text, "the glyphs on screen changed too");
        w.Window.Background.Should().Be(Themes.App.Background);
    });

    public static TheoryData<string> Colours() => ["plain", "bound", "token", "general", "state", "later"];

    [Theory]
    [MemberData(nameof(Colours))]
    public void A_colour_the_root_sets_wins(string how) => InMode(ThemeMode.Light, () =>
    {
        Node text = default;
        using var w = new TestWindow(() =>
        {
            var root = Div().Child(text = Text("hello"));
            return how switch
            {
                "plain" => root.TextColor(Red),
                "bound" => root.TextColor(static () => Red),
                "token" => root.TextColor(static _ => Red),
                "general" => root.Bind(static () => Red, static (n, c) => n.SetTextColor(c)),
                "state" => root.TextColor(Red).Hover(static s => s.Bg(Green)),
                _ => root,
            };
        });
        if (how == "later")
        {
            w.Window.Root.TextColor(Red);
        }

        w.Draw();
        Painted(text).Should().Be(Red);
        Themes.Mode = ThemeMode.Dark;
        w.Draw();
        Painted(text).Should().Be(Red);
    });

    [Fact]
    public void Text_under_a_provided_theme_takes_its_colour_unless_the_content_sets_one() => InMode(ThemeMode.Light, () =>
    {
        var provided = Signal(Theme.Dark);
        Node muted = default, inside = default, inner = default, given = default;
        using var w = new TestWindow(() => Div().TextColor(static t => t.TextMuted).Children(
            muted = Text("muted"),
            ProvideTheme(() => provided.Value, () => Div().Children(
                inside = Text("inside"),
                ProvideTheme(static () => Theme.Light with { Text = Green }, () => Div().Child(inner = Text("inner"))))),
            ProvideTheme(() => provided.Value, () => Div().TextColor(Red).Child(given = Text("given")))));
        w.Draw();

        Painted(muted).Should().Be(Theme.Light.TextMuted);
        Painted(inside).Should().Be(Theme.Dark.Text);
        Painted(inner).Should().Be(Green);
        Painted(given).Should().Be(Red);

        provided.Value = Theme.Dark with { Text = Green };
        w.Draw();
        Painted(inside).Should().Be(Green);
        Painted(muted).Should().Be(Theme.Light.TextMuted);
    });

    [Fact]
    public void A_window_whose_root_provides_a_theme_has_that_theme_s_background() => InMode(ThemeMode.Light, () =>
    {
        var provided = Signal(Theme.Dark);
        Node text = default;
        using var w = new TestWindow(() => ProvideTheme(static () => Theme.Light,
            () => ProvideTheme(() => provided.Value, () => Div().Child(text = Text("hello")))));
        w.Draw();
        w.Window.Background.Should().Be(Theme.Dark.Background, "the inner theme is the one the root is in");
        Painted(text).Should().Be(Theme.Dark.Text);

        provided.Value = Theme.Light with { Background = Green };
        w.Draw();
        w.Window.Background.Should().Be(Green);
    });

    [Fact]
    public void A_field_keeps_its_text_on_its_own_surface() => InMode(ThemeMode.Light, () =>
    {
        Node field = default, given = default, own = default, hovered = default;
        var colours = new TextFieldColors(Background: Green, Border: Red, FocusBorder: Red, Selection: Red, Caret: Red, Placeholder: Red);
        using var w = new TestWindow(() => Div().TextColor(Rgba.White).Children(
            field = TextField("a"),
            given = TextField("b", colors: colours),
            own = TextField("c").TextColor(Red),
            hovered = TextField("d").Hover(static s => s.Bg(Green))));
        w.Draw();
        Painted(LineOf(field)).Should().Be(Theme.Light.Text, "white text around it would be lost on its surface");
        Painted(LineOf(given)).Should().Be(Rgba.White, "colours that name none for text take the text's around them");
        Painted(LineOf(own)).Should().Be(Red);

        Themes.Mode = ThemeMode.Dark;
        w.Draw();
        Painted(LineOf(field)).Should().Be(Theme.Dark.Text);
        Painted(LineOf(hovered)).Should().Be(Theme.Dark.Text);
        Painted(LineOf(given)).Should().Be(Rgba.White);
        Painted(LineOf(own)).Should().Be(Red);
    });

    [Fact]
    public void A_drag_preview_takes_the_text_colour_of_its_source_s_theme() => InMode(ThemeMode.Light, () =>
    {
        Node source = default, preview = default;
        using var w = new TestWindow(() => Div().FlexCol().Child(ProvideTheme(static () => Theme.Dark,
            () => source = Div().W(100).H(40).FlexNone().Draggable(static () => "card", s => Div().Child(preview = Text(s))))));
        w.Draw();
        w.Press(source).Hover(new Point(60, 100));

        Painted(preview).Should().Be(Theme.Dark.Text);
    });

    [Fact]
    public void Colours_a_theme_leaves_unset_come_from_the_built_in_one() => InMode(ThemeMode.Light, () =>
    {
        Node text = default;
        var theme = Signal(new Theme { Name = "Bare" });
        using var w = new TestWindow(() => ProvideTheme(() => theme.Value, () => Div().Child(text = Text("hello"))));
        w.Draw();
        (Painted(text), w.Window.Background).Should().Be((Theme.Light.Text, Theme.Light.Background));

        theme.Value = new Theme { Name = "Bare dark", IsDark = true, Background = Rgba.White.WithAlpha(0.5f) };
        w.Draw();
        Painted(text).Should().Be(Theme.Dark.Text);
        w.Window.Background.A.Should().Be(1, "an opaque window has an opaque background");
        w.Window.Background.R.Should().BeApproximately((1 + Theme.Dark.Background.R) / 2, 1e-4f);
    });

    [Fact]
    public void Nothing_is_left_when_a_provided_theme_goes() => InMode(ThemeMode.Light, () =>
    {
        var graph = Reactive.LiveCounts;
        var ui = UI.LiveCounts;
        var shown = Signal(true);
        using (var w = new TestWindow(() => Div().Show(() => shown.Value, static () => ProvideTheme(static () => Theme.Dark, static () => Div().Child(Text("a"))))))
        {
            for (int i = 0; i < 20; i++)
            {
                shown.Value = !shown.Peek();
                w.Draw();
            }
        }

        Reactive.LiveCounts.Should().Be(graph);
        UI.LiveCounts.Should().Be(ui);
    });

    [Fact]
    public void An_app_s_tokens_go_with_the_theme_to_bindings_and_state_styles() => InMode(ThemeMode.Light, () =>
    {
        var light = Theme.Light.With(new Brand(Red, 4));
        var dark = Theme.Dark.With(new Brand(Green, 8));
        var theme = Signal(light);
        Node box = default, hovered = default;
        using var w = new TestWindow(() => ProvideTheme(() => theme.Value, () => Div().FlexCol().Children(
            box = Div().H(20).Bg(static t => t.Get<Brand>().Canvas).P(static () => Themes.Current.Get<Brand>().Gap),
            hovered = Div().H(20).Hover(static s => s.Bg(static t => t.Get<Brand>().Canvas)))));
        w.Hover(hovered);
        (box.Background, box.Style.Padding.Left, hovered.Style.Background).Should().Be((Red, 4f, Red));

        theme.Value = dark;
        w.Draw();
        (box.Background, box.Style.Padding.Left, hovered.Style.Background).Should().Be((Green, 8f, Green));
    });

    [Fact]
    public void A_theme_holds_one_value_of_each_type_and_with_keeps_them()
    {
        var first = new Brand(Red, 4);
        var theme = Theme.Light.With(first).With(new Motion(80)).With(new Brand(Green, 8));

        theme.Get<Brand>().Should().Be(new Brand(Green, 8), "the later one replaces the earlier");
        theme.Get<Motion>().Quick.Should().Be(80);
        (theme with { Accent = Red }).Get<Motion>().Quick.Should().Be(80);
        Theme.Light.TryGet<Brand>(out _).Should().BeFalse("With gives a new theme");
        Theme.Light.With(first).Should().Be(Theme.Light.With(new Brand(Red, 4)), "equal tokens make equal themes");
        Theme.Light.With(first).Should().NotBe(Theme.Light);
    }

    [Fact]
    public void Asking_for_tokens_a_theme_has_not_got_says_how_to_add_them()
    {
        var ask = static () => Theme.Dark.Get<Brand>();

        ask.Should().Throw<InvalidOperationException>().WithMessage("*\"Dark\"*Brand*With*ProvideTheme*");
    }
}
