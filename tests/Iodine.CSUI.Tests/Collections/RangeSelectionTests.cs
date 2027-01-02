using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class RangeSelectionTests
{
    static (TestWindow Window, SelectableList<int> List) Open(PlatformConventions conventions, int disabled = 0, SelectionBehavior? behavior = null)
    {
        PlatformConventions.Current = conventions;
        int[] keys = [1, 2, 3, 4, 5, 6, 7, 8, 9];
        var list = new SelectableList<int>(
            new ListCollection<int, int>(() => keys, static k => k, static k => $"Row {k}", k => k == disabled),
            new SelectionModel<int>(SelectionMode.Multiple) { Behavior = behavior });
        var w = new TestWindow(() => list.Root(Div().FlexCol().Label("Rows").Children(
            [.. keys.Select(k => list.Row(Div().H(20).Child(Text($"Row {k}")), k))])));
        return (w, list);
    }

    static int[] Chosen(SelectableList<int> list) => [.. list.Selection.ToImmutableArray().Order()];

    static void Press(TestWindow w, SelectableList<int> list, int key, Modifiers modifiers = Modifiers.None) =>
        w.Click(list.RowOf(key), modifiers: modifiers);

    public static TheoryData<PlatformKind> ReplacesWithTheRange => [PlatformKind.Windows, PlatformKind.Linux];

    [Theory]
    [MemberData(nameof(ReplacesWithTheRange))]
    public void Shift_selects_the_range_and_nothing_else_on_Windows_and_Linux(PlatformKind platform) => TestWindow.Run(() =>
    {
        var (w, list) = Open(PlatformConventions.For(platform));
        using (w)
        {
            Press(w, list, 1);
            Press(w, list, 3, Modifiers.Control);
            Press(w, list, 5, Modifiers.Shift);
            Chosen(list).Should().Equal(3, 4, 5);
            Press(w, list, 2, Modifiers.Shift);
            Chosen(list).Should().Equal(2, 3);

            Press(w, list, 1);
            Press(w, list, 4, Modifiers.Control);
            w.Key(Key.Down, Modifiers.Shift).Key(Key.Down, Modifiers.Shift);
            Chosen(list).Should().Equal(4, 5, 6);
            w.Key(Key.Up, Modifiers.Shift);
            Chosen(list).Should().Equal(4, 5);
        }
    });

    [Theory]
    [MemberData(nameof(ReplacesWithTheRange))]
    public void Ctrl_and_Shift_add_the_range_on_Windows_and_Linux(PlatformKind platform) => TestWindow.Run(() =>
    {
        var (w, list) = Open(PlatformConventions.For(platform), disabled: 5);
        using (w)
        {
            Press(w, list, 1);
            Press(w, list, 3, Modifiers.Control);
            Press(w, list, 6, Modifiers.Control | Modifiers.Shift);
            Chosen(list).Should().Equal(1, 3, 4, 6);
            Press(w, list, 4, Modifiers.Control | Modifiers.Shift);
            Chosen(list).Should().Equal(1, 3, 4, 6);

            Press(w, list, 1);
            Press(w, list, 7, Modifiers.Control);
            w.Key(Key.Down, Modifiers.Control | Modifiers.Shift);
            Chosen(list).Should().Equal(1, 7, 8);
        }
    });

    [Fact]
    public void Ctrl_and_Shift_from_a_row_turned_off_selects_the_range_on_Windows_and_deselects_it_on_Linux() => TestWindow.Run(() =>
    {
        foreach (var (conventions, expected) in new[]
        {
            (PlatformConventions.Windows, new[] { 2, 3, 4, 5, 6 }),
            (PlatformConventions.Linux, [5, 6]),
        })
        {
            var (w, list) = Open(conventions);
            using (w)
            {
                Press(w, list, 2);
                Press(w, list, 6, Modifiers.Shift);
                Press(w, list, 2, Modifiers.Control);
                Press(w, list, 4, Modifiers.Control | Modifiers.Shift);
                Chosen(list).Should().Equal(expected);
            }
        }
    });

    [Fact]
    public void Shift_keeps_what_is_outside_the_range_on_a_Mac() => TestWindow.Run(() =>
    {
        var (w, list) = Open(PlatformConventions.MacOS);
        using (w)
        {
            Press(w, list, 1);
            Press(w, list, 3, Modifiers.Super);
            Press(w, list, 5, Modifiers.Shift);
            Chosen(list).Should().Equal(1, 3, 4, 5);
            Press(w, list, 2, Modifiers.Shift);
            Chosen(list).Should().Equal(1, 2, 3);

            Press(w, list, 1);
            Press(w, list, 3, Modifiers.Super);
            Press(w, list, 6, Modifiers.Super | Modifiers.Shift);
            Chosen(list).Should().Equal(1, 3, 6);

            Press(w, list, 1);
            Press(w, list, 3, Modifiers.Super);
            w.Key(Key.Down, Modifiers.Super | Modifiers.Shift);
            Chosen(list).Should().Equal(1, 3, 4);
        }
    });

    [Fact]
    public void Shift_after_a_row_was_turned_off_extends_from_the_nearest_selected_row_on_a_Mac() => TestWindow.Run(() =>
    {
        var (w, list) = Open(PlatformConventions.MacOS);
        using (w)
        {
            Press(w, list, 1);
            Press(w, list, 8, Modifiers.Super);
            Press(w, list, 5, Modifiers.Super);
            Press(w, list, 5, Modifiers.Super);
            Chosen(list).Should().Equal(1, 8);
            Press(w, list, 6, Modifiers.Shift);
            Chosen(list).Should().Equal(1, 6, 7, 8);
        }
    });

    [Fact]
    public void Where_a_press_turns_a_row_over_Shift_gives_the_range_the_state_of_the_row_before() => TestWindow.Run(() =>
    {
        var (w, list) = Open(PlatformConventions.Windows, behavior: SelectionBehavior.Toggle);
        using (w)
        {
            Press(w, list, 1);
            Press(w, list, 3);
            Press(w, list, 6, Modifiers.Shift);
            Chosen(list).Should().Equal(1, 3, 4, 5, 6);
            Press(w, list, 4);
            Press(w, list, 5, Modifiers.Shift);
            Chosen(list).Should().Equal(1, 3, 6);
        }
    });
}
