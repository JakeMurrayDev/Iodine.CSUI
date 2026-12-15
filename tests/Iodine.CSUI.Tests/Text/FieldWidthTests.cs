using AwesomeAssertions;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>How wide text fields and areas are where an app gives them no width.</summary>
public class FieldWidthTests
{
    static void Widths(Func<Node, Node> around, float field, float area) => TestWindow.Run(() =>
    {
        foreach (string text in new[] { "", "A line that is longer by far than the field it was typed into, and then some" })
        {
            foreach (var (make, width) in new (Func<Node>, float)[] { (() => TextField(text), field), (() => TextArea(text), area), (() => SecureField(text), field) })
            {
                Node box = default;
                using var w = new TestWindow(() => Div().SizeFull().Flex().ItemsStart().Child(around(box = make())), new Size(1000, 600));
                w.Draw();
                box.Layout.Width.Should().Be(width, $"of a field holding '{text}'");
                _ = w.Tree;
                UiStore.Current.Tree.MarkDirty(box.Id);
                w.Draw();
                box.Layout.Width.Should().Be(width, $"of a field holding '{text}', laid out again after a screen reader has read it");
            }
        }
    });

    [Fact]
    public void It_fills_a_column_as_a_box_does() => Widths(static f => Div().W(200).FlexCol().Child(f), 200, 200);

    [Fact]
    public void It_fills_a_wide_column_too() => Widths(static f => Div().W(700).FlexCol().Child(f), 700, 700);

    [Fact]
    public void It_fills_a_grid_cell() => Widths(static f => Div().W(500).GridCols(2).Child(f), 250, 250);

    [Fact]
    public void In_a_row_it_has_its_natural_width() => Widths(static f => Div().W(700).Flex().Child(f), 240, 320);

    [Fact]
    public void In_a_row_with_less_room_it_narrows() => Widths(static f => Div().W(150).Flex().Child(f), 150, 150);

    [Fact]
    public void In_a_centred_column_it_has_its_natural_width_or_the_room_there_is()
    {
        Widths(static f => Div().W(700).FlexCol().ItemsCenter().Child(f), 240, 320);
        Widths(static f => Div().W(100).FlexCol().ItemsCenter().Child(f), 100, 100);
    }

    [Fact]
    public void In_a_column_as_wide_as_what_it_holds_it_is_as_wide_as_the_widest() =>
        Widths(static f => Div().FlexCol().Children(f, Div().W(400).H(10)), 400, 400);

    [Fact]
    public void Alone_in_such_a_column_it_gives_the_column_its_natural_width() => Widths(static f => Div().FlexCol().Child(f), 240, 320);

    [Fact]
    public void A_width_limits_and_growth_still_decide()
    {
        Widths(static f => Div().W(700).Flex().Child(f.W(90)), 90, 90);
        Widths(static f => Div().W(700).Flex().Child(f.Flex1()), 700, 700);
        Widths(static f => Div().W(700).FlexCol().Child(f.MaxW(300)), 300, 300);
        Widths(static f => Div().W(700).Flex().Child(f.MinW(400)), 400, 400);
    }
}
