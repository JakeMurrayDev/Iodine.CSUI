using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The Mac skin's text for a person who asks for more contrast, whose shades AppKit changes too.</summary>
public sealed class MacContrastTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    sealed record Song(int Id, string Title);

    static Node Controls()
    {
        var songs = new ListCollection<Song, int>(static () => [new Song(1, "Naima"), new Song(2, "Blue in Green")], static s => s.Id, static s => s.Title);
        ReadOnlySpan<(int Value, string Title)> sizes = [(0, "Small"), (1, "Large")];
        return Mac.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8)).Children(
            Mac.Button("Save", MacButtonRole.Default),
            Mac.Button("Cancel"),
            Mac.Button("Delete", MacButtonRole.Destructive),
            Mac.Checkbox("Sync", new Signal<bool>(true)),
            Mac.RadioGroup(new Signal<int>(1), sizes),
            Mac.Segmented(new Signal<int>(0), sizes),
            Mac.Switch(new Signal<bool>(true), "Wi-Fi"),
            Mac.TextField(new Signal<string>("Ada")),
            Mac.TextField(new Signal<string>(""), "Last name"),
            Mac.SearchField(new Signal<string>("")),
            Mac.NumberField(new Signal<double?>(3)),
            Mac.Disclosure("Advanced", static () => Text("Nothing more")),
            Mac.Table(songs, [new MacColumn<Song>("Title", static s => Text(s.Title), 160)], label: "Songs").W(200).H(90));
    }

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void Every_controls_text_stands_out_for_a_person_who_asks_for_more_contrast(ThemeMode mode) => TestWindow.Run(() =>
    {
        Mac.UseThemes(MacAccent.Blue);
        Themes.Mode = mode;
        using var w = new TestWindow(Controls, new Size(500, 620));
        w.ShouldStandOutWhenAsked(gpu);
        w.Click(w.Get(Role.Row, "Naima"));
        w.Advance(TimeSpan.FromSeconds(1)).ShouldStandOutWhenAsked(gpu);
    });
}
