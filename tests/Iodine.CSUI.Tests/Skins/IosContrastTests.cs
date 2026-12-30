using Iodine.CSUI.Skins.iOS;
using Iodine.Headless.CSUI;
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
        Ios.Button("Delete", IosButtonStyle.Tinted, IosButtonRole.Destructive),
        Ios.Button("Erase", IosButtonStyle.Filled, IosButtonRole.Destructive),
        Ios.Switch(Signal(true), "Wi-Fi"),
        Ios.Segmented(Signal("Day"), [("Day", "Day"), ("Week", "Week")]).W(300).Label("View"),
        Ios.Badge(static () => "12"),
        Ios.TextField(Signal("Ana"), "Name").W(300),
        Ios.TextField(Signal(""), "City").W(300),
        Ios.SearchField(Signal("")).W(300),
        Ios.DatePicker(Signal(new DateTime(2026, 12, 30, 9, 30, 0)), IosDatePickerMode.DateAndTime));

    /// <summary>This month, with today chosen or another day: today stands on a color of its own in both.</summary>
    static Func<Node> Calendar(bool today) => () => Ios.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8)).Children(
        Ios.DatePicker(Signal(today ? DateTime.Today : DateTime.Today.AddDays(DateTime.Today.Day == 1 ? 1 : -1)), style: IosDatePickerStyle.Inline));

    static Node Menu()
    {
        string[] titles = ["Copy", "Hidden", "Delete"];
        var menu = new Menu<string>(new ListCollection<string, string>(() => titles, static t => t, static t => t));
        return Ios.Root(Div().SizeFull().FlexCol().ItemsStart().P(8)).Children(Ios.PullDownButton("Edit", menu, () =>
        [
            Ios.MenuItem(menu, "Copy", subtitle: "All of it"),
            Ios.MenuSection(menu, "Show", Ios.MenuCheckboxItem(menu, "Hidden", Signal(true))),
            Ios.MenuItem(menu, "Delete", role: IosButtonRole.Destructive),
        ]));
    }

    static Node Alert() => Ios.Root(Div().SizeFull()).Children(Ios.Alert(Signal(true), "Delete it?", "It is deleted everywhere.",
        [new("Delete", IosButtonRole.Destructive), new("Keep", IosButtonRole.Primary), new("Cancel", IosButtonRole.Cancel)]));

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void A_calendars_a_menus_and_an_alerts_text_stands_out_too(ThemeMode mode) => TestWindow.Run(() =>
    {
        Ios.UseThemes();
        Themes.Mode = mode;
        foreach (var build in new[] { Calendar(today: true), Calendar(today: false), Menu, Alert })
        {
            using var w = new TestWindow(build, new Size(500, 980));
            if (w.QueryAll(Role.Button, "Edit") is [var edit])
            {
                w.Click(edit);
            }

            w.Advance(TimeSpan.FromSeconds(1));
            w.ShouldStandOutWhenAsked(gpu);
        }
    });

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
