using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A length given at the usual text size grows with the person's, wherever a length can be.</summary>
public class TextLengthTests
{
    static readonly SvgDocument s_drop = SvgDocument.Parse("""<svg viewBox="0 0 10 10"><path d="M0 0 L10 0 L10 10 Z"/></svg>""");

    public static TheoryData<string> Places =>
        ["width", "height", "size", "bound", "least", "least height", "most", "most height", "basis", "wrapped", "grid item", "table item", "column", "filled column", "row", "absolute", "fixed", "text", "drawing", "state", "right to left"];

    /// <summary>A box of 100 pixels at the usual text size, along the axis that is measured.</summary>
    static (Node All, Node Box) Make(string place)
    {
        Node box = default;
        var all = place switch
        {
            "width" => Div().Flex().Child(box = Div().W(Length.Text(100)).H(10)),
            "height" => Div().Flex().ItemsStart().Child(box = Div().W(10).H(Length.Text(100))),
            "size" => Div().Flex().ItemsStart().Child(box = Div().Size(Length.Text(100))),
            "bound" => Div().Flex().Child(box = Div().W(static () => Length.Text(100)).H(10)),
            "least" => Div().Flex().Child(box = Div().MinW(Length.Text(100)).H(10)),
            "least height" => Div().Flex().ItemsStart().Child(box = Div().MinH(Length.Text(100)).W(10)),
            "most" => Div().Flex().Child(box = Div().W(900).FlexNone().MaxW(Length.Text(100)).H(10)),
            "most height" => Div().Flex().ItemsStart().Child(box = Div().H(900).MaxH(Length.Text(100)).W(10)),
            "basis" => Div().Flex().Child(box = Div().FlexBasis(Length.Text(100)).FlexShrink(0).H(10)),
            "wrapped" => Div().Flex().FlexWrap().Child(box = Div().W(Length.Text(100)).H(10)),
            "grid item" => Div().GridCols(GridTrack.Fr()).Child(box = Div().W(Length.Text(100)).H(10)),
            "table item" => Div().GridCols(GridTrack.Auto, GridTrack.Fr()).Children(box = Div().Child(Div().W(Length.Text(100)).H(10)), Div()),
            "column" => Div().GridCols(GridTrack.Text(100), GridTrack.Fr()).Children(box = Div().H(10), Div()),
            "filled column" => Div().W(Length.Text(250)).GridCols(GridTracks.Fill(GridTrack.Text(100))).Gap(0).Child(Div().H(10).Child(box = Div().W(Length.Text(100)).H(10))),
            "row" => Div().GridCols(GridTrack.Px(10)).GridRows(GridTrack.Text(100)).Child(box = Div()),
            "absolute" => Div().SizeFull().Child(box = Div().Absolute().Top(0).Left(0).W(Length.Text(100)).H(10)),
            "fixed" => Div().Child(box = Div().Fixed().Top(0).Left(0).W(Length.Text(100)).H(10)),
            "text" => Div().Flex().Child(box = Text("a").W(Length.Text(100))),
            "drawing" => Div().Flex().Child(box = Text("").Child(Svg(s_drop).W(Length.Text(100)).H(10))),
            "state" => Div().Flex().Child(box = Div().H(10).Selected(static () => true).When(NodeStates.Selected, static s => s.W(Length.Text(100)))),
            _ => Provide(ReadingDirection, TextDirection.RightToLeft, () => Div().Flex().Child(box = Div().W(Length.Text(100)).H(10))),
        };
        return (all, box);
    }

    static bool IsTall(string place) => place is "height" or "least height" or "most height" or "row";

    [Theory]
    [MemberData(nameof(Places))]
    public void A_length_at_the_usual_text_size_grows_with_the_persons_in_every_place(string place) => TestWindow.Run(() =>
    {
        Preferences.TextScale = 1;
        Node box = default;
        Node Build()
        {
            (var all, box) = Make(place);
            return Div().SizeFull().Child(all);
        }

        float Measured() => IsTall(place) ? box.Layout.Height : box.Layout.Width;
        using var w = new TestWindow(Build, new Size(1000, 1000));
        Measured().Should().BeApproximately(100, 0.01f);
        Preferences.TextScale = 2.25f;
        w.Draw();
        Measured().Should().BeApproximately(225, 0.01f);
        Preferences.TextScale = 1;
        w.Draw();
        Measured().Should().BeApproximately(100, 0.01f);
        Preferences.TextScale = 1.5f;
        using var late = new TestWindow(Build, new Size(1000, 1000));
        Measured().Should().BeApproximately(150, 0.01f);
    });

    [Fact]
    public void It_is_as_long_as_the_width_an_app_works_out_from_the_size_of_text() => TestWindow.Run(() =>
    {
        Node given = default, worked = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            given = Div().H(10).W(Length.Text(104)),
            worked = Div().H(10).W(static () => 104 * Preferences.TextSizeOf(14) / 14)));
        foreach (float scale in new[] { 1, 1.1f, 1.5f, 2.25f, 0.8f })
        {
            Preferences.TextScale = scale;
            w.Draw();
            given.Layout.Width.Should().BeApproximately(worked.Layout.Width, 0.001f);
        }
    });

    [Fact]
    public void It_reaches_what_no_text_is_near_and_what_shows_again_later() => TestWindow.Run(() =>
    {
        var shown = Signal(true);
        Node kept = default, alone = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            alone = Div().H(10).W(Length.Text(100)),
            Div().Hidden(() => !shown.Value).Child(kept = Div().H(10).W(Length.Text(100)))));
        shown.Value = false;
        w.Draw();
        Preferences.TextScale = 2;
        w.Draw();
        alone.Layout.Width.Should().Be(200);
        shown.Value = true;
        w.Draw();
        kept.Layout.Width.Should().Be(200);
    });

    [Fact]
    public void A_row_kept_for_reuse_comes_back_at_the_new_size() => TestWindow.Run(() =>
    {
        int[] items = [.. Enumerable.Range(0, 200)];
        var cells = new List<Node>();
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => Div().SizeFull().Child(
            (list = VirtualList(() => items, 20, _ =>
            {
                var cell = Div().H(20).W(Length.Text(100));
                cells.Add(cell);
                return Div().Flex().H(20).Child(cell);
            })).Node.W(400).H(200)));
        list.ScrollToIndex(100);
        w.Draw();
        w.Resize(new Size(800, 120));
        w.Draw();
        Preferences.TextScale = 2;
        w.Draw();
        w.Resize(new Size(800, 600));
        list.ScrollToIndex(20);
        w.Draw();
        list.ScrollToIndex(0);
        w.Draw();
        foreach (var cell in cells)
        {
            if (cell.IsAlive && cell.WindowBounds().Box.Width > 0)
            {
                cell.Layout.Width.Should().Be(200);
            }
        }
    });

    [Fact]
    public void A_transition_runs_between_two_of_them() => TestWindow.Run(() =>
    {
        var wide = Signal(false);
        Node box = default;
        using var w = new TestWindow(() => Div().SizeFull().Flex().Child(
            box = Div().H(10).W(() => Length.Text(wide.Value ? 200 : 100)).Transition(StyleProps.Width, 100, Easing.Linear)));
        Preferences.TextScale = 2;
        w.Draw();
        wide.Value = true;
        w.Draw();
        w.Advance(TimeSpan.FromMilliseconds(50));
        box.Layout.Width.Should().BeInRange(280, 320);
        w.Advance(TimeSpan.FromMilliseconds(100));
        box.Layout.Width.Should().Be(400);
    });

    [Fact]
    public void A_length_resolves_at_the_text_size_it_is_given()
    {
        Length.Text(100).Resolve(500).Should().Be(100);
        Length.Text(100).Resolve(500, 1.5f).Should().Be(150);
        Length.Px(100).Resolve(500, 1.5f).Should().Be(100);
        Length.Fraction(0.5f).Resolve(500, 1.5f).Should().Be(250);
        Length.Auto.Resolve(500, 1.5f).Should().Be(float.NaN);
        Length.Text(100).Should().NotBe(Length.Px(100));
        Length.Text(100).IsAuto.Should().BeFalse();
    }
}
