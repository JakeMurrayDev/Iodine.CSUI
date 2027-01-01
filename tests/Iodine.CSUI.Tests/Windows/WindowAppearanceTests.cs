using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What the OS draws of a window, such as its title bar, is light or dark as the app is: by the app's choice, or by the OS's
/// own mode while the app leaves it to it.
/// </summary>
public class WindowAppearanceTests
{
    static readonly TextSystem Text = TextSystem.CreateDefault();

    static readonly ContrastColors NightSky = new()
    {
        Background = Rgba.Black, Text = Rgba.White, Highlight = Rgba.Hex(0xD6B4FD), HighlightText = Rgba.Hex(0x2B2B2B),
        Button = Rgba.Black, ButtonText = Rgba.Hex(0xFFEE32), Disabled = Rgba.Hex(0xA6A6A6), Link = Rgba.Hex(0x8080FF),
    };

    static (SignalWindow Window, WindowHostTests.RecordingHost Host) Open()
    {
        var host = new WindowHostTests.RecordingHost(Text);
        return (SignalWindow.Mount(host, static () => Div().SizeFull()), host);
    }

    [Fact]
    public void Each_window_is_told_what_the_app_chose_and_System_hands_the_choice_back() => TestWindow.Run(() =>
    {
        Themes.System = SystemTheme.Light;
        var (first, one) = Open();
        var (second, two) = Open();
        one.Appearances.Should().Equal([SystemTheme.Unknown], "the app has chosen nothing, so the OS decides");

        Themes.Mode = ThemeMode.Dark;
        Themes.Mode = ThemeMode.Light;
        Themes.Mode = ThemeMode.System;
        one.Appearances.Should().Equal([SystemTheme.Unknown, SystemTheme.Dark, SystemTheme.Light, SystemTheme.Unknown]);
        two.Appearances.Should().Equal(one.Appearances);

        first.Dispose();
        Themes.Mode = ThemeMode.Dark;
        one.Appearances.Should().HaveCount(4, "a closed window is told nothing more");
        two.Appearances.Should().HaveCount(5);
        second.Dispose();
    });

    [Fact]
    public void A_window_that_goes_by_the_OS_is_told_nothing_when_the_OS_changes() => TestWindow.Run(() =>
    {
        Themes.System = SystemTheme.Light;
        var (window, host) = Open();
        Themes.System = SystemTheme.Dark;
        Themes.IsDark.Should().BeTrue();
        host.Appearances.Should().Equal([SystemTheme.Unknown], "the OS changes the window itself");
        window.Dispose();
    });

    [Fact]
    public void A_contrast_theme_decides_for_the_window_as_for_the_colours() => TestWindow.Run(() =>
    {
        Themes.Mode = ThemeMode.Light;
        var (window, host) = Open();
        Preferences.Hear(new SystemPreferences { IncreaseContrast = true, ContrastColors = NightSky });
        Themes.IsDark.Should().BeTrue();
        host.Appearances.Should().Equal([SystemTheme.Light, SystemTheme.Dark]);
        Preferences.Hear(SystemPreferences.None);
        host.Appearances.Should().Equal([SystemTheme.Light, SystemTheme.Dark, SystemTheme.Light]);
        window.Dispose();
    });

    [Fact]
    public void A_window_opened_after_the_choice_can_ask_for_it_before_it_shows() => TestWindow.Run(() =>
    {
        Themes.Mode = ThemeMode.Dark;
        PlatformWindow.AppearanceOfApp!().Should().Be(SystemTheme.Dark);
        int runs = 0;
        Reactive.Effect(() =>
        {
            _ = PlatformWindow.AppearanceOfApp!();
            runs++;
        });
        Themes.Mode = ThemeMode.System;
        PlatformWindow.AppearanceOfApp!().Should().Be(SystemTheme.Unknown);
        runs.Should().Be(1, "opening a window in a computation doesn't open it again when the mode changes");
    });
}
