using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Every text is drawn larger for someone who asked for larger text, but for text told to keep its size.</summary>
public class TextScaleTests
{
    static Size SizeOf(Node node) => node.BoundsIn().Size;

    /// <summary>How large one kind of text stands at a text size, first asked for before it is built and then while it shows.</summary>
    static (Size Before, Size While) Drawn(Func<Node> make, float scale)
    {
        Size At(float first)
        {
            Preferences.TextScale = first;
            Node node = default;
            using var w = new TestWindow(() => Div().SizeFull().Flex().ItemsStart().Children(node = make()), new Size(900, 600));
            Preferences.TextScale = scale;
            w.Draw();
            return SizeOf(node);
        }

        return (At(scale), At(1));
    }

    public static TheoryData<string> Kinds => ["plain", "inherited", "wrapped", "spaced", "parts", "state", "field", "area", "rich"];

    static Node Make(string kind, float size) => kind switch
    {
        "plain" => Text("Larger words").TextSize(size),
        "inherited" => Div().TextSize(size).Child(Div().Child(Text("Larger words"))),
        "wrapped" => Text("Words enough to take more than the one line they are given here").TextSize(size).W(120),
        "spaced" => Text("Larger words").TextSize(size).Tracking(0.2f).Leading(2),
        "parts" => Text("Larger ").TextSize(size).Children(Text("bold").Bold(), Text(" words")),
        "state" => Div().Selected(static () => true).When(NodeStates.Selected, s => s.TextSize(size)).Child(Text("Larger words")),
        "field" => TextField("Larger words").TextSize(size).W(300),
        "area" => TextArea("Larger words\non two lines").TextSize(size).W(300).H(Length.Auto),
        _ => RichTextArea("Larger words\non two lines").TextSize(size).W(300).H(Length.Auto),
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Text_is_drawn_at_the_size_the_person_asks_for(string kind) => TestWindow.Run(() =>
    {
        var usual = Drawn(() => Make(kind, 12), 1);
        var asked = Drawn(() => Make(kind, 12), 1.5f);
        var larger = Drawn(() => Make(kind, 18), 1);
        asked.Before.Should().Be(larger.Before, "12 px text at 150% is 18 px text");
        asked.While.Should().Be(larger.Before, "and so is text that was there when the size changed");
        asked.Before.Height.Should().BeGreaterThan(usual.Before.Height);
    });

    [Fact]
    public void The_first_20_pixels_grow_and_the_rest_stays() => TestWindow.Run(() =>
    {
        Preferences.TextSizeOf(14).Should().Be(14);
        Preferences.TextScale = 2.25f;
        Preferences.TextSizeOf(14).Should().Be(31.5f);
        Preferences.TextSizeOf(20).Should().Be(45);
        Preferences.TextSizeOf(40).Should().Be(65);
        for (float px = 1; px < 80; px += 0.5f)
        {
            Preferences.TextSizeOf(px + 0.5f).Should().BeGreaterThan(Preferences.TextSizeOf(px), "a larger size stays the larger one");
        }

        Preferences.TextScale = 0.5f;
        Preferences.TextSizeOf(14).Should().Be(7);
        Preferences.TextSizeOf(40).Should().Be(30);
    });

    [Fact]
    public void Text_told_to_keep_its_size_does_and_what_is_in_it_may_follow_again() => TestWindow.Run(() =>
    {
        Node kept = default, follows = default, within = default, part = default;
        var isKept = Signal(true);
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            Div().FlexCol().ItemsStart().FixedTextSize().Children(
                kept = Text("Words").TextSize(14),
                Div().FlexCol().ItemsStart().FixedTextSize(false).Child(follows = Text("Words").TextSize(14))),
            within = Div().FlexCol().ItemsStart().Bind(isKept, static (n, on) => n.FixedTextSize(on)).Child(Text("Words").TextSize(14)),
            part = Text("Words ").TextSize(14).Children(Text("fixed").FixedTextSize())));
        var usual = SizeOf(kept);
        float mixed = SizeOf(part).Width;
        Preferences.TextScale = 2;
        w.Draw();
        SizeOf(kept).Should().Be(usual);
        SizeOf(within).Should().Be(usual);
        SizeOf(follows).Height.Should().Be(2 * usual.Height);
        SizeOf(part).Width.Should().BeInRange(mixed + 10, 2 * mixed - 10, "only some of it grew");
        isKept.Value = false;
        w.Draw();
        SizeOf(within).Should().Be(SizeOf(follows));
    });

    [Fact]
    public void An_area_of_so_many_rows_stays_that_many_rows_tall() => TestWindow.Run(() =>
    {
        Node area = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(area = TextArea("", rows: 3)));
        SizeOf(area).Height.Should().Be(3 * 18 + 14);
        Preferences.TextScale = 2;
        w.Draw();
        SizeOf(area).Height.Should().Be(3 * 36 + 14);
    });

    [Fact]
    public void Rows_a_list_keeps_for_reuse_come_back_at_the_size_asked_for() => TestWindow.Run(() =>
    {
        var rows = new Dictionary<int, Node>();
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => list = VirtualList<int>(static () => Enumerable.Range(0, 500).ToArray(), 20, row =>
        {
            var text = Text(t => t.Append(row.Item));
            rows[rows.Count] = text;
            return Div().Child(text);
        }), new Size(200, 300));
        w.Wheel(new Point(50, 50), 2000);
        w.Advance(TimeSpan.FromSeconds(1));
        Preferences.TextScale = 2;
        w.Draw();
        w.Wheel(new Point(50, 50), -2000);
        w.Advance(TimeSpan.FromSeconds(1));
        rows.Values.Where(static r => r.IsAlive && r.Parent.IsAlive && SizeOf(r).Height > 0).Should().OnlyContain(static r => SizeOf(r).Height == 36);
    });

    [Fact]
    public void A_press_lands_on_the_letter_under_it_and_the_caret_stands_beside_it() => TestWindow.Run(() =>
    {
        var typed = Signal("iiiiiiiiii");
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(field = TextField(typed).W(300)));
        Preferences.TextScale = 2;
        w.Draw();
        var letters = field.TextBounds(0, 5);
        letters.Size.Height.Should().BeGreaterThan(30);
        w.Click(new Point(letters.Origin.X + letters.Size.Width + 0.5f, letters.Origin.Y + letters.Size.Height / 2));
        w.Type("X");
        typed.Value.Should().Be("iiiiiXiiiii");
    });
}
