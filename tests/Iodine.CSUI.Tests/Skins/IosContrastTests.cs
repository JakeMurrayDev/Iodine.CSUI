using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The iPhone skin's text for a person who asks for more contrast.</summary>
public sealed class IosContrastTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static Node Controls() => Ios.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8)).Children(
        Ios.Label("Settings", IosTextStyle.LargeTitle),
        Ios.Button("Save", IosButtonStyle.Filled),
        Ios.Button("Later"),
        Ios.Button("Copy", IosButtonStyle.Gray),
        Ios.Button("Share", IosButtonStyle.Tinted),
        Ios.Button("Delete", IosButtonStyle.Tinted, IosButtonRole.Destructive));

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void Every_controls_text_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode) => TestWindow.Run(() =>
    {
        Ios.UseThemes();
        Themes.Mode = mode;
        using var w = new TestWindow(Controls, new Size(500, 980));
        w.ShouldStandOutWhenAsked(gpu);
    });

    [Fact]
    public void Asking_for_more_contrast_gives_UIKits_own_stronger_colors() => TestWindow.Run(() =>
    {
        Ios.UseThemes(IosColors.SystemGreen);
        Themes.Mode = ThemeMode.Light;
        using var w = new TestWindow(static () => Ios.Root(Div().SizeFull()).Children(
            Ios.Button("Save", IosButtonStyle.Filled),
            ProvideTheme(static () => Themes.App, static () => Ios.Button("Again", IosButtonStyle.Filled))));
        Node save = w.Get(Role.Button, "Save").Node, again = w.Get(Role.Button, "Again").Node;
        save.Style.Background.Should().Be(Rgba.Hex(0x34C759));
        Preferences.IncreaseContrast = true;
        w.Draw();
        save.Style.Background.Should().Be(Rgba.Hex(0x008932));
        again.Style.Background.Should().Be(Rgba.Hex(0x008932), "a theme made stronger twice is no stronger");
    });
}
