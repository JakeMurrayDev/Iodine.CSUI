using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A text with a least or a most width is as high as its lines at the width it ends up with.</summary>
public class LimitedTextTests
{
    const string Words = "Words enough to take more than the one line there would be room for";

    public static TheoryData<string> Places => ["row", "column", "start", "absolute", "grid", "part", "wide", "box", "box row", "box stretched", "box grid", "box wrap"];

    static Node Place(string place, Node text) => place switch
    {
        "row" => Div().W(600).FlexRow().ItemsStart().Child(text.MaxW(150)),
        "column" => Div().W(600).FlexCol().Child(text.MaxW(150)),
        "start" => Div().W(600).FlexCol().ItemsStart().Child(text.MaxW(150)),
        "absolute" => Div().Relative().W(600).H(300).Child(text.Absolute().Top(6).End(6).MaxW(150)),
        "grid" => Div().W(600).GridCols(GridTrack.Fr()).ItemsStart().Child(text.MaxW(150)),
        "part" => Div().W(600).FlexCol().ItemsStart().Child(text.MaxW(Length.Fraction(0.25f))),
        "wide" => Div().W(600).FlexCol().ItemsStart().Child(text.W(400).MaxW(150)),
        "box" => Div().W(600).FlexCol().ItemsStart().Child(Div().MaxW(150).FlexCol().Child(text)),
        "box row" => Div().W(600).FlexRow().ItemsStart().Child(Div().MaxW(150).FlexRow().Child(text)),
        "box stretched" => Div().W(600).FlexCol().Child(Div().MaxW(150).FlexCol().Child(text)),
        "box grid" => Div().W(600).FlexCol().ItemsStart().Child(Div().MaxW(150).GridCols(GridTrack.Auto).Child(text)),
        _ => Div().W(600).FlexCol().ItemsStart().Child(Div().MaxW(150).FlexRow().FlexWrap().Child(text)),
    };

    [Theory]
    [MemberData(nameof(Places))]
    public void A_text_kept_narrower_than_its_room_is_as_high_as_the_lines_it_wraps_to(string place) => TestWindow.Run(() =>
    {
        Node limited = default, given = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            Place(place, limited = Text(Words).Px(8).Py(3)),
            given = Text(Words).Px(8).Py(3).W(150)), new Size(900, 700));
        limited.BoundsIn().Height.Should().Be(given.BoundsIn().Height).And.BeGreaterThan(50);
        limited.BoundsIn().Width.Should().BeInRange(place.StartsWith("box", StringComparison.Ordinal) ? 130 : 150, 150);
    });

    [Fact]
    public void A_text_kept_wider_than_its_room_is_as_high_as_the_lines_it_has_there() => TestWindow.Run(() =>
    {
        Node limited = default, given = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            Div().Relative().W(100).H(200).Child(limited = Text(Words).Absolute().Top(0).Start(0).MinW(250)),
            given = Text(Words).W(250)), new Size(900, 700));
        limited.BoundsIn().Height.Should().Be(given.BoundsIn().Height);
        limited.BoundsIn().Width.Should().Be(250);
    });
}
