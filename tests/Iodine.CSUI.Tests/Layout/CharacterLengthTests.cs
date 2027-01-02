using Iodine.CSUI.Testing;
using Iodine.CSUI.Typography;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A length counted in characters is as long as that many are in the font of the node that has it, wherever a length can be.</summary>
public class CharacterLengthTests
{
    const string Ten = "0123456789";
    static readonly SvgDocument s_drop = SvgDocument.Parse("""<svg viewBox="0 0 10 10"><path d="M0 0 L10 0 L10 10 Z"/></svg>""");
    static Length InTen => Length.Characters(10);

    public static TheoryData<string> Places =>
        ["width", "height", "size", "bound", "least", "least height", "most", "most height", "basis", "wrapped", "childless", "grid item", "table item", "grid", "grid at least", "square grid", "absolute", "fixed", "text", "drawing", "state", "right to left"];

    /// <summary>A box as long as ten characters, along the axis that is measured.</summary>
    static (Node All, Node Box) Make(string place)
    {
        Node box = default;
        var all = place switch
        {
            "width" => Div().Flex().Child(box = Div().W(InTen).H(10).Child(Div())),
            "height" => Div().Flex().ItemsStart().Child(box = Div().W(10).H(InTen)),
            "size" => Div().Flex().ItemsStart().Child(box = Div().Size(InTen)),
            "bound" => Div().Flex().Child(box = Div().W(static () => InTen).H(10)),
            "least" => Div().Flex().Child(box = Div().MinW(InTen).H(10)),
            "least height" => Div().Flex().ItemsStart().Child(box = Div().MinH(InTen).W(10)),
            "most" => Div().Flex().Child(box = Div().W(900).FlexNone().MaxW(InTen).H(10)),
            "most height" => Div().Flex().ItemsStart().Child(box = Div().H(900).MaxH(InTen).W(10)),
            "basis" => Div().Flex().Child(box = Div().FlexBasis(InTen).FlexShrink(0).H(10)),
            "wrapped" => Div().Flex().FlexWrap().Child(box = Div().W(InTen).H(10)),
            "childless" => Div().FlexCol().ItemsStart().Child(box = Div().W(InTen).H(10)),
            "grid item" => Div().GridCols(GridTrack.Fr()).Child(box = Div().W(InTen).H(10)),
            "table item" => Div().GridCols(GridTrack.Auto, GridTrack.Fr()).Children(box = Div().Child(Div().W(InTen).H(10)), Div()),
            "grid" => Div().Flex().Child(box = Div().GridCols(GridTrack.Fr()).W(InTen).Child(Div().H(10))),
            "grid at least" => Div().Flex().Child(box = Div().GridCols(GridTrack.Auto).MinW(InTen).Child(Div().H(10))),
            "square grid" => Div().Flex().ItemsStart().Child(box = Div().GridCols(GridTrack.Fr()).Aspect(1).H(InTen).Child(Div().H(10))),
            "absolute" => Div().SizeFull().Child(box = Div().Absolute().Top(0).Left(0).W(InTen).H(10)),
            "fixed" => Div().Child(box = Div().Fixed().Top(0).Left(0).W(InTen).H(10)),
            "text" => Div().Flex().Child(box = Text("a").W(InTen)),
            "drawing" => Div().Flex().Child(box = Text("").Child(Svg(s_drop).W(InTen).H(10))),
            "state" => Div().Flex().Child(box = Div().H(10).Selected(static () => true).When(NodeStates.Selected, static s => s.W(InTen))),
            _ => Provide(ReadingDirection, TextDirection.RightToLeft, () => Div().Flex().Child(box = Div().W(InTen).H(10))),
        };
        return (all, box);
    }

    static bool IsTall(string place) => place is "height" or "least height" or "most height";

    [Theory]
    [MemberData(nameof(Places))]
    public void A_length_in_characters_is_as_long_as_they_are_and_follows_the_font_in_every_place(string place) => TestWindow.Run(() =>
    {
        Preferences.TextScale = 1;
        var size = Signal(14f);
        Node box = default, digits = default;
        using var w = new TestWindow(() =>
        {
            (var all, box) = Make(place);
            return Div().SizeFull().FontMono().TextSize(() => size.Value).FlexCol().Children(
                Div().Flex().Child(digits = Text(Ten).NoWrap().FlexNone()),
                all);
        }, new Size(1000, 1000));
        float Measured() => IsTall(place) ? box.Layout.Height : box.Layout.Width;
        float usual = digits.Layout.Width;
        usual.Should().BeGreaterThan(60);
        Measured().Should().BeApproximately(usual, 0.01f);

        size.Value = 28;
        w.Draw();
        digits.Layout.Width.Should().BeGreaterThan(usual * 1.9f);
        Measured().Should().BeApproximately(digits.Layout.Width, 0.01f);

        Preferences.TextScale = 2;
        w.Draw();
        digits.Layout.Width.Should().BeGreaterThan(usual * 2.5f);
        Measured().Should().BeApproximately(digits.Layout.Width, 0.01f);

        Preferences.TextScale = 1;
        size.Value = 14;
        w.Draw();
        Measured().Should().BeApproximately(usual, 0.01f);
    });

    /// <summary>A font with wider digits in bold, as not every one has: Noto Sans, the usual one on many Linux desktops, has them as wide in both.</summary>
    /// <remarks>Where it isn't installed, as on a Mac and on Windows, it is the system's own, whose bold digits are wider too.</remarks>
    static FontFamily WiderInBold => FontFamily.Named("DejaVu Sans");

    public static TheoryData<string> Fonts => ["family", "weight", "italic", "size", "spacing", "features", "fixed"];

    [Theory]
    [MemberData(nameof(Fonts))]
    public void It_follows_everything_a_characters_width_depends_on_from_an_ancestor_no_text_is_in(string what) => TestWindow.Run(() =>
    {
        Preferences.TextScale = 1.5f;
        var changed = Signal(false);
        Node box = default, digits = default, other = default;
        Node Inside(Node outer) => (what is "weight" ? outer.Font(WiderInBold) : outer).Selected(() => changed.Value).When(NodeStates.Selected, s =>
        {
            _ = what switch
            {
                "family" => s.FontSerif(),
                "weight" => s.Bold(),
                "italic" => s.Italic(),
                "size" => s.TextSize(31),
                "spacing" => s.Tracking(0.5f),
                "features" => s.FontFeatures(FontFeatures.TabularFigures),
                _ => s.FixedTextSize(),
            };
        });
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            Inside(Div()).Child(digits = Text("0000000000").NoWrap()),
            Inside(Div()).FlexCol().ItemsStart().Child(Div().FlexCol().ItemsStart().Child(box = Div().H(10).W(InTen))),
            other = Div().H(10).W(InTen)), new Size(1000, 1000));
        float before = box.Layout.Width, aside = other.Layout.Width;
        before.Should().BeApproximately(digits.Layout.Width, 0.01f);
        changed.Value = true;
        w.Draw();
        box.Layout.Width.Should().BeApproximately(digits.Layout.Width, 0.01f);
        if (what is not ("features" or "italic"))
        {
            box.Layout.Width.Should().NotBeApproximately(before, 0.5f);
        }

        other.Layout.Width.Should().Be(aside);
        changed.Value = false;
        w.Draw();
        box.Layout.Width.Should().BeApproximately(before, 0.01f);
        Preferences.TextScale = 1;
    });

    [Theory]
    [InlineData(1, 12)]
    [InlineData(80, 12)]
    [InlineData(1000, 12)]
    [InlineData(1000, 13.37f)]
    [InlineData(5000, 11)]
    public void A_line_of_code_fits_a_box_of_as_many_characters_and_one_more_does_not(int count, float size) => TestWindow.Run(() =>
    {
        var line = string.Concat(Enumerable.Repeat("let a = b; ", count / 11 + 1))[..count];
        Node fits = default, over = default, one = default;
        using var w = new TestWindow(() => Div().SizeFull().FontMono().TextSize(size).FlexCol().ItemsStart().Children(
            one = Text("0"),
            fits = Text(line[..^1] + "x").W(Length.Characters(count)).FlexNone(),
            over = Text(line.Replace(' ', '_') + " x").W(Length.Characters(count + 1)).FlexNone()));
        fits.Layout.Height.Should().Be(one.Layout.Height);
        over.Layout.Height.Should().Be(one.Layout.Height * 2);
    });

    [Fact]
    public void Padding_and_border_are_inside_it_as_in_any_size() => TestWindow.Run(() =>
    {
        Node box = default, plain = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            plain = Div().H(10).W(InTen),
            box = Div().H(40).P(8).Border(1).W(InTen)));
        box.Layout.Width.Should().Be(plain.Layout.Width);
    });

    [Fact]
    public void The_same_length_differs_between_two_fonts_beside_each_other() => TestWindow.Run(() =>
    {
        Node small = default, large = default, own = default;
        using var w = new TestWindow(() => Div().SizeFull().FontMono().TextSize(10).FlexCol().ItemsStart().Children(
            small = Div().H(10).W(InTen),
            Div().TextSize(20).Child(large = Div().H(10).W(InTen)),
            own = Div().H(10).TextSize(30).W(InTen)));
        large.Layout.Width.Should().BeApproximately(small.Layout.Width * 2, 0.1f);
        own.Layout.Width.Should().BeApproximately(small.Layout.Width * 3, 0.1f);
    });

    [Fact]
    public void A_row_kept_for_reuse_comes_back_in_the_new_font() => TestWindow.Run(() =>
    {
        int[] items = [.. Enumerable.Range(0, 200)];
        var size = Signal(10f);
        var cells = new List<Node>();
        Node digits = default;
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => Div().SizeFull().FontMono().TextSize(() => size.Value).FlexCol().Children(
            Div().Flex().Child(digits = Text(Ten).NoWrap().FlexNone()),
            (list = VirtualList(() => items, 20, _ =>
            {
                var cell = Div().H(20).W(InTen);
                cells.Add(cell);
                return Div().Flex().H(20).Child(cell);
            })).Node.W(400).H(200)));
        list.ScrollToIndex(100);
        w.Draw();
        w.Resize(new Size(800, 120));
        w.Draw();
        size.Value = 20;
        w.Draw();
        w.Resize(new Size(800, 600));
        list.ScrollToIndex(20);
        w.Draw();
        list.ScrollToIndex(0);
        w.Draw();
        int seen = 0;
        foreach (var cell in cells)
        {
            if (cell.IsAlive && cell.WindowBounds().Box.Width > 0)
            {
                seen++;
                cell.Layout.Width.Should().BeApproximately(digits.Layout.Width, 0.01f);
            }
        }

        seen.Should().BeGreaterThan(5);
    });

    [Fact]
    public void A_transition_runs_between_two_of_them() => TestWindow.Run(() =>
    {
        var wide = Signal(false);
        Node box = default, digits = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().FontMono().Children(
            digits = Text(Ten).NoWrap(),
            box = Div().H(10).W(() => Length.Characters(wide.Value ? 20 : 10)).Transition(StyleProps.Width, 100, Easing.Linear)));
        w.Draw();
        float ten = digits.Layout.Width;
        wide.Value = true;
        w.Draw();
        w.Advance(TimeSpan.FromMilliseconds(50));
        box.Layout.Width.Should().BeInRange(ten * 1.4f, ten * 1.6f);
        w.Advance(TimeSpan.FromMilliseconds(100));
        box.Layout.Width.Should().BeApproximately(ten * 2, 0.01f);
    });

    /// <summary>A grid's tracks and gaps take no characters, but a track sized by what it holds is as wide as a box that does.</summary>
    [Fact]
    public void A_track_sized_by_such_a_box_is_as_wide_and_follows_its_font() => TestWindow.Run(() =>
    {
        var size = Signal(14f);
        Node digits = default, held = default, after = default;
        using var w = new TestWindow(() => Div().SizeFull().FontMono().TextSize(() => size.Value).FlexCol().Children(
            Div().Flex().Child(digits = Text(Ten).NoWrap().FlexNone()),
            Div().GridCols(GridTrack.Auto, GridTrack.Fr()).Gap(7).Children(Div().Child(held = Div().W(InTen).H(10)), after = Div().H(10))), new Size(1000, 200));
        foreach (float px in (ReadOnlySpan<float>)[14, 28, 11, 14])
        {
            size.Value = px;
            w.Draw();
            held.Layout.Width.Should().BeApproximately(digits.Layout.Width, 0.01f);
            (after.WindowPosition.X - held.WindowPosition.X).Should().BeApproximately(digits.Layout.Width + 7, 0.6f);
        }
    });

    [Fact]
    public void A_change_of_font_or_text_size_lays_out_again_only_boxes_with_such_a_length_and_a_theme_none() => TestWindow.Run(() =>
    {
        Preferences.TextScale = 1;
        Themes.Mode = ThemeMode.Light;
        var size = Signal(14f);
        Node outer = default, box = default;
        using var w = new TestWindow(() => Div().SizeFull().Bg(static t => t.Background).Child(outer = Div().TextSize(() => size.Value).FlexCol().Children(
            [.. Enumerable.Range(0, 30).Select(static i => Div().H(4).Bg(static t => t.Surface).Child(Div().W(i % 3 == 0 ? 20 : i % 3 == 1 ? Length.Text(20) : Length.Full).MinW(5).H(2)))])
            .Child(Div().Child(box = Div().W(InTen).H(4)))), new Size(400, 400));
        var laidOut = new HashSet<int>();
        box.Store.Tree.Dirtied = id => laidOut.Add(id);

        size.Value = 20;
        w.Draw();
        laidOut.Should().BeEquivalentTo([outer.Id, box.Id]);

        laidOut.Clear();
        Preferences.TextScale = 1.5f;
        w.Draw();
        laidOut.Should().BeEquivalentTo([box.Id]);

        laidOut.Clear();
        Themes.Mode = ThemeMode.Dark;
        w.Draw();
        laidOut.Should().BeEmpty();
        box.Store.Tree.Dirtied = null;
        Themes.Mode = ThemeMode.System;
        Preferences.TextScale = 1;
    });

    /// <summary>A diff's rows: what stays at the side, the code, and room after it. The longest line need not show.</summary>
    [Fact]
    public void Rows_of_code_scroll_across_as_far_as_the_longest_line_whichever_show() => TestWindow.Run(() =>
    {
        string[] lines = [.. Enumerable.Range(0, 500).Select(static i => new string('x', i == 400 ? 300 : 1 + i % 50))];
        VirtualList<string> list = null!;
        Node one = default;
        using var w = new TestWindow(() => Div().SizeFull().FontMono().TextSize(12).Children(
            one = Text("0").Absolute(),
            (list = VirtualList(() => lines, 20, row => Div().H(20).Pr(24).FlexRow().Children(
                Div().W(100).FlexNone(),
                Text(() => row.Item).MinW(Length.Characters(300)).NoWrap().Flex1()))).W(400).H(200).OverflowScroll()), new Size(400, 200));
        w.Draw();
        Node view = list;
        view.ScrollOffset = new Point(1e6f, 0);
        w.Draw();
        view.ScrollOffset.X.Should().BeApproximately(100 + one.Layout.Width * 300 + 24 - 400, 1);
    });

    [Fact]
    public void It_is_not_a_length_until_a_font_is_known()
    {
        InTen.Resolve(500).Should().Be(float.NaN);
        InTen.IsAuto.Should().BeFalse();
        InTen.Should().NotBe(Length.Px(10)).And.NotBe(Length.Text(10));
    }

    [Fact]
    public void Asking_again_for_a_font_in_use_shapes_nothing_and_allocates_nothing() => TestWindow.Run(() =>
    {
        var tall = Signal(10f);
        using var w = new TestWindow(() => Div().SizeFull().FontMono().FlexCol().Children(
            [.. Enumerable.Range(0, 40).Select(i => Div().H(() => tall.Value).TextSize(10 + i % 2).MinW(Length.Characters(30)).Child(Div().H(4)))]));
        var shaper = w.Window.Text.Shaper;
        Action<int> step = i =>
        {
            tall.Value = 10 + (i & 7);
            w.Draw();
        };
        step(1);
        var (words, hits, misses) = shaper.CacheStats;
        Allocation.Steady(step, warmUp: 200, steps: 64).Should().Be(0);
        shaper.CacheStats.Should().Be((words, hits, misses));
    });
}

[Collection(RegisteredFonts.Name)]
public sealed class CharacterLengthRegisteredFontTests
{
    [Fact]
    public void A_font_registered_after_its_family_was_first_asked_for_counts_for_text_and_lengths_made_after() => TestWindow.Run(() =>
    {
        var family = FontFamily.Named("Iodine Registered Late");
        var late = Signal(false);
        Node text = default, box = default;
        using var w = new TestWindow(() => Div().SizeFull().Font(family).TextSize(32).FlexCol().ItemsStart().Children(
            Text("000"), Div().H(10).W(Length.Characters(3)),
            Div().FlexCol().ItemsStart().Show(() => late.Value, () => Div().FlexCol().ItemsStart().Children(
                text = Text("000").NoWrap(),
                box = Div().H(10).W(Length.Characters(3))))));
        Fonts.Register(TestColorFont.Bytes("Iodine Registered Late", '0'));
        late.Value = true;
        w.Draw();
        var run = text.Store.Runs[text.Store.Tree.Payload(text.Id)];
        w.Window.Host.Text.Fonts.Slots[text.Store.Glyphs.Items[run.GlyphOffset].Font].Face.Path.Should().StartWith("memory:");
        box.Layout.Width.Should().BeApproximately(text.Layout.Width, 0.01f);
    });
}
