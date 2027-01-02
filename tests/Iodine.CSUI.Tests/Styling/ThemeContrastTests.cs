using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Someone who asks for more contrast gets it: in the colours of their contrast theme on Windows, and from the theme's own
/// colours elsewhere. Either way what is written can be read, wherever the tokens say it may be written.
/// </summary>
public class ThemeContrastTests
{
    static ContrastColors Of(uint background, uint text, uint highlight, uint highlightText, uint buttonText, uint disabled, uint link) => new()
    {
        Background = Rgba.Hex(background),
        Text = Rgba.Hex(text),
        Highlight = Rgba.Hex(highlight),
        HighlightText = Rgba.Hex(highlightText),
        Button = Rgba.Hex(background),
        ButtonText = Rgba.Hex(buttonText),
        Disabled = Rgba.Hex(disabled),
        Link = Rgba.Hex(link),
    };

    /// <summary>The contrast themes that come with Windows 11 and Windows 10, as GetSysColor gave them with each one on.</summary>
    static readonly Dictionary<string, ContrastColors> s_windows = new()
    {
        ["Aquatic"] = Of(0x202020, 0xFFFFFF, 0x8EE3F0, 0x263B50, 0xFFFFFF, 0xA6A6A6, 0x75E9FC),
        ["Desert"] = Of(0xFFFAEF, 0x3D3D3D, 0x903909, 0xFFF5E3, 0x202020, 0x676767, 0x1C5E75),
        ["Dusk"] = Of(0x2D3236, 0xFFFFFF, 0xA1BFDE, 0x212D3B, 0xB6F6F0, 0xA6A6A6, 0x70EBDE),
        ["Night sky"] = Of(0x000000, 0xFFFFFF, 0xD6B4FD, 0x2B2B2B, 0xFFEE32, 0xA6A6A6, 0x8080FF),
        ["High Contrast Black"] = Of(0x000000, 0xFFFFFF, 0x1AEBFF, 0x000000, 0xFFFFFF, 0x3FF23F, 0xFFFF00),
        ["High Contrast White"] = Of(0xFFFFFF, 0x000000, 0x37006E, 0xFFFFFF, 0x000000, 0x600000, 0x00009F),
        ["High Contrast #1"] = Of(0x000000, 0xFFFF00, 0x008000, 0xFFFFFF, 0xFFFFFF, 0x00FF00, 0x8080FF),
        ["High Contrast #2"] = Of(0x000000, 0x00FF00, 0x0000FF, 0xFFFFFF, 0xFFFFFF, 0xC0C0C0, 0x8080FF),
    };

    static readonly Dictionary<string, Theme> s_themes = new()
    {
        ["Light"] = Theme.Light,
        ["Dark"] = Theme.Dark,
        ["Mac Light"] = Mac.Light,
        ["Mac Dark"] = Mac.Dark,
        ["Windows Light"] = Win.Light,
        ["Windows Dark"] = Win.Dark,
        ["Adwaita Light"] = Adw.Light,
        ["Adwaita Dark"] = Adw.Dark,
        ["Adwaita Yellow"] = Adw.ThemeFor(AdwAccent.Yellow, dark: false),
        ["Adwaita Dark Purple"] = Adw.ThemeFor(AdwAccent.Purple, dark: true),
        ["iOS Light"] = Ios.Light,
        ["iOS Dark"] = Ios.Dark,
        ["Purple"] = Theme.Light with { Accent = Rgba.Hex(0xB48CFF), AccentHover = Rgba.Hex(0xC3A4FF), AccentPressed = Rgba.Hex(0xA070FF) },
    };

    public static TheoryData<string> Themes_ => [.. s_themes.Keys];

    public static TheoryData<string, string> Windows
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (string colors in s_windows.Keys)
            {
                foreach (string theme in s_themes.Keys)
                {
                    data.Add(colors, theme);
                }
            }

            return data;
        }
    }

    static Rgba[] Surfaces(Theme t) => [t.Background, t.Surface, t.SurfaceRaised];

    static void Reads(Theme t, double text)
    {
        foreach (var surface in Surfaces(t))
        {
            surface.A.Should().Be(1);
            foreach (var (name, color, least) in new[]
            {
                ("Text", t.Text, text), ("TextMuted", t.TextMuted, text), ("TextDisabled", t.TextDisabled, surface == t.Background ? 4.5 : 3),
                ("Accent", t.Accent, 4.5), ("AccentHover", t.AccentHover, 4.5), ("AccentPressed", t.AccentPressed, 4.5),
                ("Danger", t.Danger, 4.5), ("Warning", t.Warning, 4.5), ("Success", t.Success, 4.5),
                ("Border", t.Border, 3), ("BorderStrong", t.BorderStrong, 4.5), ("Focus", t.Focus, 3),
            })
            {
                color.A.Should().Be(1, name);
                TextContrast.Between(color, surface).Should().BeGreaterThanOrEqualTo(least, "{0} {1} is on {2}", name, color, surface);
            }

            foreach (var status in new[] { t.Danger, t.Warning, t.Success })
            {
                TextContrast.Between(status, Contrast.Mix(surface, status, 0.15f)).Should().BeGreaterThanOrEqualTo(4.5, "{0} is over its own tint on {1}", status, surface);
            }

            foreach (var selected in new[] { t.Text, t.TextMuted })
            {
                TextContrast.Between(selected, Contrast.Over(t.Selection, surface)).Should().BeGreaterThanOrEqualTo(4.5, "{0} is selected on {1}", selected, surface);
            }
        }

        TextContrast.Between(t.Accent, Contrast.Over(t.Selection, t.Background)).Should().BeGreaterThanOrEqualTo(4.5, "a link may be selected");
        foreach (var shade in new[] { t.Accent, t.AccentHover, t.AccentPressed })
        {
            TextContrast.Between(t.TextOnAccent, shade).Should().BeGreaterThanOrEqualTo(4.5, "a button's label is on {0}", shade);
        }
    }

    [Theory]
    [MemberData(nameof(Themes_))]
    public void A_theme_with_more_contrast_reads_at_7_to_1_and_keeps_its_surfaces(string name)
    {
        var usual = s_themes[name];
        var strong = usual.WithMoreContrast();
        Reads(strong, 7);
        (strong.Background, strong.Surface, strong.SurfaceRaised, strong.IsDark).Should().Be((usual.Background, usual.Surface, usual.SurfaceRaised, usual.IsDark));
        strong.WithMoreContrast().Should().Be(strong, "doing it twice changes nothing more");
    }

    [Theory]
    [InlineData("Light"), InlineData("Dark")]
    public void The_accents_shades_still_differ(string name)
    {
        var strong = s_themes[name].WithMoreContrast();
        new[] { strong.Accent, strong.AccentHover, strong.AccentPressed }.Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void A_theme_in_a_contrast_themes_colours_can_be_read(string colors, string theme)
    {
        var picked = s_windows[colors];
        var t = s_themes[theme].WithContrastColors(picked);
        Reads(t, 4.5);
        (t.Background, t.Text, t.IsDark).Should().Be((picked.Background, picked.Text, colors is not ("Desert" or "High Contrast White")));
        t.SurfaceRaised.Should().NotBe(t.Background, "a row under the pointer has to show");
        t.WithContrastColors(picked).Should().Be(t);
        if (!colors.Contains('#'))
        {
            (t.Accent, t.TextOnAccent, t.TextDisabled).Should().Be((picked.Highlight, picked.HighlightText, picked.Disabled));
        }
    }

    /// <summary>The theme for what is on the accent is made once, not each time the state it follows changes back.</summary>
    [Fact]
    public void What_turns_on_the_accent_again_has_the_same_theme() => TestWindow.Run(() =>
    {
        Themes.Mode = ThemeMode.Light;
        var (on, other) = (Signal(true), Signal(0));
        List<Theme> seen = [];
        using var w = new TestWindow(() => Div().Child(OnAccent(() => on.Value && other.Value >= 0, () =>
        {
            Effect(() => seen.Add(Themes.Current));
            return Text("Save");
        })));
        other.Value = 1;
        seen.Should().ContainSingle("nothing it follows is another");
        on.Value = false;
        on.Value = true;
        seen.Should().HaveCount(3);
        seen[1].Should().BeSameAs(Themes.App);
        seen[2].Should().BeSameAs(seen[0]);
        Themes.Mode = ThemeMode.Dark;
        seen[^1].Should().Be(Theme.Dark.OnAccent());
    });

    sealed record Brand(string Name);

    [Fact]
    public void What_shows_follows_the_setting_the_colours_and_the_apps_own_say() => TestWindow.Run(() =>
    {
        Node title = default, box = default;
        var runs = 0;
        Themes.System = SystemTheme.Light;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            title = Text("Title"),
            box = Div().Size(20).Bg(t => { runs++; return t.SurfaceRaised; }).Hover(static s => s.Bg(static t => t.Accent))));
        w.Draw();
        Themes.Current.Should().BeSameAs(Theme.Light);
        runs = 0;

        Preferences.IncreaseContrast = true;
        w.Draw();
        Themes.App.Should().Be(Theme.Light.WithMoreContrast());
        title.Store.PaintedTextColor(title.Id).Should().Be(Rgba.Black);
        runs.Should().Be(1, "a switch of contrast is a switch of theme, once");

        Preferences.ContrastColors = s_windows["Night sky"];
        w.Draw();
        Themes.IsDark.Should().BeTrue("the contrast theme is dark, whatever mode the OS is in");
        w.Window.Background.Should().Be(Rgba.Black);
        title.Store.PaintedTextColor(title.Id).Should().Be(Rgba.White);
        w.Hover(box);
        box.Style.Background.Should().Be(Rgba.Hex(0xD6B4FD));

        Themes.MoreContrast = static t => t.WithMoreContrast().With(new Brand("strong"));
        w.Draw();
        Themes.App.Get<Brand>().Name.Should().Be("strong");
        w.Window.Background.Should().Be(Theme.Dark.Background);

        Preferences.IncreaseContrast = false;
        w.Draw();
        Themes.Current.Should().BeSameAs(Theme.Light);
        w.Window.Background.Should().Be(Rgba.White);
        FluentActions.Invoking(static () => Themes.MoreContrast = null!).Should().Throw<ArgumentNullException>();
    });

    [Fact]
    public void A_provided_theme_gets_more_contrast_too_and_one_with_tokens_of_its_own_stays_of_its_kind() => TestWindow.Run(() =>
    {
        Theme plain = null!, branded = null!, alike = null!;
        Preferences.IncreaseContrast = true;
        Preferences.ContrastColors = s_windows["Desert"];
        using var w = new TestWindow(() => Div().Children(
            ProvideTheme(static () => Theme.Dark, () => Div().Bg(t => (plain = t).Background)),
            ProvideTheme(static () => Theme.Dark.With(new Brand("dark")), () => Div().Bg(t => (branded = t).Background)),
            ProvideTheme(static () => Theme.Light.With(new Brand("light")), () => Div().Bg(t => (alike = t).Background))));
        w.Draw();
        plain.Background.Should().Be(Rgba.Hex(0xFFFAEF), "they picked a light contrast theme");
        branded.Should().Be(Theme.Dark.With(new Brand("dark")).WithMoreContrast(), "its own tokens go with dark surfaces");
        (alike.Background, alike.Get<Brand>().Name).Should().Be((Rgba.Hex(0xFFFAEF), "light"));
    });

    [Fact]
    public void The_OS_says_its_colours_with_the_setting_and_a_Windows_colour_starts_at_red() => TestWindow.Run(() =>
    {
        int runs = 0;
        Reactive.Effect(() =>
        {
            _ = Themes.App;
            runs++;
        });
        Preferences.Hear(new SystemPreferences { IncreaseContrast = true, ContrastColors = s_windows["Dusk"] });
        Themes.App.Background.Should().Be(Rgba.Hex(0x2D3236));
        Preferences.Hear(new SystemPreferences { IncreaseContrast = true, ContrastColors = s_windows["Desert"] });
        Themes.App.Background.Should().Be(Rgba.Hex(0xFFFAEF), "one contrast theme may follow another");
        Preferences.Hear(SystemPreferences.None);
        Themes.App.Should().BeSameAs(Theme.Light);
        runs.Should().Be(4);
        (s_windows["Dusk"] with { }).Should().Be(s_windows["Dusk"]);
        SystemDisplay.OfColorRef(0x00EFFAFF).Should().Be(Rgba.Hex(0xFFFAEF));
    });

    [Fact]
    public void A_disabled_colour_is_the_muted_one_unless_a_theme_says_otherwise()
    {
        Theme.Light.TextDisabled.Should().Be(Theme.Light.TextMuted);
        (Theme.Light with { TextMuted = Rgba.Black }).TextDisabled.Should().Be(Rgba.Black);
        (Theme.Light with { TextDisabled = Rgba.White }).TextDisabled.Should().Be(Rgba.White);
    }
}
