using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The Linux skin's text for a person who asks for more contrast, or who uses a contrast theme of the OS.</summary>
public sealed class AdwContrastTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    sealed record Song(int Id, string Title);

    static ListCollection<Song, int> Songs() =>
        new(static () => [new Song(1, "Naima"), new Song(2, "Blue in Green")], static s => s.Id, static s => s.Title);

    static Node Controls()
    {
        ReadOnlySpan<(int Value, string Title)> sizes = [(0, "Small"), (1, "Large")];
        return Adw.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8)).Children(
            Div().FlexRow().Gap(8).Children(
                Adw.Button("Save", AdwButtonStyle.Suggested),
                Adw.Button("Delete", AdwButtonStyle.Destructive),
                Adw.Button("Cancel"),
                Adw.Button("Later", AdwButtonStyle.Flat),
                Adw.LinkButton("More")),
            Adw.ToggleButton("Bold", new Signal<bool>(true)),
            Adw.CheckButton("Sync", new Signal<bool>(true)),
            Adw.RadioButtons(new Signal<int>(1), sizes, "Size"),
            Adw.ToggleGroup(new Signal<int>(0), sizes),
            Adw.ViewSwitcher(new Signal<int>(0), [(0, "General", null, static () => Text("General page")), (1, "Advanced", null, static () => Text("Advanced page"))]),
            Adw.Entry(new Signal<string>("Ada")),
            Adw.Entry(new Signal<string>(""), "Last name"),
            Adw.SearchEntry(new Signal<string>("")),
            Adw.SpinButton(new Signal<double?>(3)),
            Div().W(320).FlexCol().Child(Adw.PreferencesGroup("Account", "Shown to others",
                Adw.SwitchRow("Night light", new Signal<bool>(true), "After sunset"),
                Adw.EntryRow("Display name", new Signal<string>("Ada")),
                Adw.EntryRow("Nickname", new Signal<string>("")),
                Adw.ExpanderRow("Advanced", static () => [Adw.ActionRow("Version", "Up to date")], open: new Signal<bool>(true)))),
            Div().W(400).FlexCol().Child(Adw.Banner(new Signal<bool>(true), "Updates wait", "Update anyway")),
            Adw.ColumnView(Songs(), [new AdwColumn<Song>("Title", static s => Text(s.Title), 160)], label: "Songs").W(200).H(110),
            Adw.ListView(Songs(), static s => Text(s.Title), label: "Queue").W(200).H(100));
    }

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void Every_controls_text_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode) => TestWindow.Run(() =>
    {
        Adw.UseThemes(AdwAccent.Blue);
        Themes.Mode = mode;
        using var w = new TestWindow(Controls, new Size(500, 1300));
        w.ShouldStandOutWhenAsked(gpu);
        w.Click(w.Get(Role.Row, "Naima")).Click(w.Get(Role.Option, "Naima"));
        w.Advance(TimeSpan.FromSeconds(1)).ShouldStandOutWhenAsked(gpu);
    });

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void An_open_menus_text_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode) => TestWindow.Run(() =>
    {
        Adw.UseThemes(AdwAccent.Blue);
        Themes.Mode = mode;
        var titles = new ListCollection<string, string>(static () => ["Cut", "Bold"], static t => t, static t => t);
        var menu = new Headless.CSUI.Menu<string>(titles);
        using var w = new TestWindow(() => Adw.Root(Div().SizeFull().P(8)).Child(Adw.MenuButton("Edit", menu, () =>
            [Adw.MenuItem(menu, "Cut", "ctrl-x"), Adw.MenuCheckItem(menu, "Bold", new Signal<bool>(true))])));
        w.Click(w.Get(Role.Button, "Edit")).Advance(TimeSpan.FromSeconds(1)).ShouldStandOutWhenAsked(gpu);
        w.Hover(w.Get(Role.MenuItem, "Cut")).Advance(TimeSpan.FromSeconds(1)).ShouldStandOutWhenAsked(gpu);
    });

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void An_alert_dialogs_text_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode) => TestWindow.Run(() =>
    {
        Adw.UseThemes(AdwAccent.Blue);
        Themes.Mode = mode;
        using var w = new TestWindow(static () => Adw.Root(Div().SizeFull()).Child(Adw.AlertDialog(new Signal<bool>(true), "Replace it?", "A file of that name exists.",
            [new AdwResponse("Cancel"), new AdwResponse("Replace", Style: AdwButtonStyle.Destructive, IsDefault: true)])));
        w.Advance(TimeSpan.FromSeconds(1)).ShouldStandOutWhenAsked(gpu);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_part_of_the_window_in_either_theme_takes_the_colors_of_the_persons_contrast_theme(bool dark) => TestWindow.Run(() =>
    {
        Rgba shown = default;
        using var w = new TestWindow(() => ProvideTheme(() => Adw.ThemeFor(AdwAccent.Green, dark), () => Div().Bg(t => shown = t.Background)));
        shown.Should().Be(dark ? Adw.Dark.Background : Adw.Light.Background);
        Preferences.ContrastColors = new ContrastColors
        {
            Background = Rgba.Black, Text = Rgba.White, Highlight = Rgba.Hex(0xD6B4FD), HighlightText = Rgba.Hex(0x2B2B2B),
            Button = Rgba.Black, ButtonText = Rgba.Hex(0xFFEE32), Disabled = Rgba.Hex(0xA6A6A6), Link = Rgba.Hex(0x8080FF),
        };
        Preferences.IncreaseContrast = true;
        w.Draw();
        shown.Should().Be(Rgba.Black);
    });

    [Fact]
    public void A_buttons_edge_shows_only_for_a_person_who_asks_for_more_contrast_and_moves_nothing() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(static () => Adw.Root(Div().SizeFull().FlexRow().ItemsStart()).Children(
            Adw.Button("Cancel"), Adw.Button("Off", disabled: static () => true), Adw.ToggleButton("Bold", new Signal<bool>(true))));
        AccessNode[] usual = [w.Get(Role.Button, "Cancel"), w.Get(Role.Button, "Off"), w.Get(Role.Button, "Bold")];
        foreach (var button in usual)
        {
            button.Node.Style.BorderColor.IsTransparent.Should().BeTrue(button.Name);
        }

        Preferences.IncreaseContrast = true;
        w.Draw();
        foreach (var button in usual)
        {
            button.Node.Style.BorderColor.Should().Be(Themes.App.BorderStrong, button.Name);
            w.Get(Role.Button, button.Name).Bounds.Should().Be(button.Bounds);
        }
    });
}
