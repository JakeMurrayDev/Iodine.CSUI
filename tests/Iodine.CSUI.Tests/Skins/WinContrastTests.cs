using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The Windows skin's text for a person who asks for more contrast, or who uses one of Windows's contrast themes.</summary>
public sealed class WinContrastTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    sealed record Song(int Id, string Title);

    static Node Controls()
    {
        var songs = new ListCollection<Song, int>(static () => [new Song(1, "Naima"), new Song(2, "Blue in Green")], static s => s.Id, static s => s.Title);
        ReadOnlySpan<(int Value, string Title)> sizes = [(0, "Small"), (1, "Large")];
        return Win.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8)).Children(
            Win.Button("Save", WinButtonStyle.Accent),
            Win.Button("Cancel"),
            Win.Button("Later", WinButtonStyle.Subtle),
            Win.HyperlinkButton("More"),
            Win.ToggleButton("Bold", new Signal<bool>(true)),
            Win.CheckBox("Sync", new Signal<bool>(true)),
            Win.RadioButtons(new Signal<int>(1), sizes, "Size"),
            Win.SelectorBar(new Signal<int>(0), sizes),
            Win.ToggleSwitch(new Signal<bool>(true), "Wi-Fi"),
            Win.TextBox(new Signal<string>("Ada")),
            Win.TextBox(new Signal<string>(""), "Last name"),
            Win.SearchBox(new Signal<string>("")),
            Win.NumberBox(new Signal<double?>(3)),
            Win.InfoBar(new Signal<bool>(true), "Offline", "Try again.", WinSeverity.Error),
            Win.Expander("Advanced", static () => Text("Nothing more")).W(200),
            Win.Table(songs, [new WinColumn<Song>("Title", static s => Text(s.Title), 160)], label: "Songs").W(200).H(110));
    }

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void Every_controls_text_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode) => TestWindow.Run(() =>
    {
        Win.UseThemes(Rgba.Hex(0x0078D4));
        Themes.Mode = mode;
        using var w = new TestWindow(Controls, new Size(500, 980));
        w.ShouldStandOutWhenAsked(gpu);
        w.Click(w.Get(Role.Row, "Naima"));
        w.Advance(TimeSpan.FromSeconds(1)).ShouldStandOutWhenAsked(gpu);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_colors_an_app_gives_text_in_a_row_read_on_a_selected_one_too(bool virtualRows) => TestWindow.Run(() =>
    {
        Win.UseThemes(Rgba.Hex(0x0078D4));
        var songs = new ListCollection<Song, int>(static () => [new Song(1, "Naima"), new Song(2, "Blue in Green")], static s => s.Id, static s => s.Title);
        static Node Words(Func<string> title) => Div().FlexRow().Gap(8).Children(Text(title), Text("Ballad").TextColor(static t => t.TextMuted),
            Text("New").TextColor(static t => t.Success), Text("Late").TextColor(static t => t.Danger), Win.HyperlinkButton("More"), Win.Button("Play"));
        var table = new Table<int>(songs, new SelectionModel<int>(SelectionMode.Multiple));
        var list = new ListBox<int>(songs, new SelectionModel<int>(SelectionMode.Multiple));
        using var w = new TestWindow(() => Win.Root(Div().SizeFull().FlexCol().Gap(8).P(8)).Children(virtualRows
            ? [
                Win.Table(table, () => songs.Items, static s => s.Id, [new WinRowColumn<Song>("Title", static r => Words(() => r.Item.Title), 400)], new WinTableOptions<Song> { SelectionBoxes = true }),
                Win.ListView(list, () => songs.Items, static s => s.Id, 40, selectionBoxes: true, static r => Words(() => r.Item.Title)).W(480),
            ]
            : [
                Win.Table(table, songs, [new WinColumn<Song>("Title", static s => Words(() => s.Title), 400)], new WinTableOptions<Song> { SelectionBoxes = true }),
                Win.ListView(songs, static s => Words(() => s.Title), list.Selection, selectionBoxes: true).W(480),
            ]), new Size(600, 500));
        var byCode = new ChangeDetails(ChangeReason.ImperativeAction);
        table.Selection.Replace(1, ref byCode);
        list.Selection.Replace(2, ref byCode);
        w.Advance(TimeSpan.FromSeconds(1)).ShouldStandOut(gpu);
    });

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void A_toasts_text_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode) => TestWindow.Run(() =>
    {
        Win.UseThemes(Rgba.Hex(0x0078D4));
        Themes.Mode = mode;
        var toasts = new Toasts { Limit = 5, Timeout = TimeSpan.Zero };
        using var w = new TestWindow(() => Win.Root(Div().SizeFull()).Child(Win.Toasts(toasts)), new Size(500, 980));
        foreach (string type in (string[])["success", "warning", "error", "loading", ""])
        {
            toasts.Add(new ToastOptions { Title = "Saved", Description = "Everything is up to date", Type = type, Action = new ToastAction("Undo", static () => { }) });
        }

        w.Advance(TimeSpan.FromSeconds(1)).ShouldStandOutWhenAsked(gpu);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_part_of_the_window_in_either_theme_takes_the_colors_of_the_persons_contrast_theme(bool dark) => TestWindow.Run(() =>
    {
        Rgba shown = default;
        using var w = new TestWindow(() => ProvideTheme(() => Win.ThemeFor(Win.ShadesOf(Rgba.Hex(0x107C10)), dark), () => Div().Bg(t => shown = t.Background)));
        shown.Should().Be(dark ? Win.Dark.Background : Win.Light.Background);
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
    public void What_is_disabled_keeps_an_outline_with_more_contrast() => TestWindow.Run(() =>
    {
        Preferences.IncreaseContrast = true;
        using var w = new TestWindow(static () => Win.Root(Div().SizeFull()).Children(
            Win.Button("Save", WinButtonStyle.Accent, static () => true),
            Win.ToggleButton("Bold", new Signal<bool>(true), static () => true),
            Win.CheckBox("Sync", new Signal<bool>(true), disabled: static () => true),
            Win.ToggleSwitch(new Signal<bool>(true), "Wi-Fi", disabled: static () => true)));
        foreach (var node in new[] { w.Get(Role.Button, "Save"), w.Get(Role.Button, "Bold"), w.Get(Role.CheckBox, "Sync"), w.Get(Role.Switch, "Wi-Fi") })
        {
            node.Node.Style.BorderColor.Should().Be(Themes.App.TextDisabled, node.Name);
        }
    });
}
