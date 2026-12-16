using AwesomeAssertions;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A virtual list given grid columns: a grid of cards that makes only those in view. It is held against a grid that makes
/// every card, which it must look the same as, and the arrow keys against each other in the two.
/// </summary>
public class VirtualGridTests
{
    public static TheoryData<int> Seeds() => FuzzSeeds.Range(20);

    sealed class Cards
    {
        public readonly Signal<IReadOnlyList<int>> Items;
        public readonly Signal<float> Width;
        public readonly Signal<float> Gap;
        public readonly TestWindow Window;
        public readonly Dictionary<Node, Func<int>> Made = new();
        public VirtualList<int>? List;
        public Node View;
        public SelectableList<int>? Keys;

        public Cards(bool isVirtual, IReadOnlyList<int> items, Func<int, float> height, Func<Node, Node>? columns = null, float gap = 8, float width = 500,
            TextDirection direction = TextDirection.LeftToRight, bool selects = false, bool loop = false, Func<int, bool>? disabled = null, Func<VirtualRow<int>, Node>? inside = null, float estimate = 60)
        {
            columns ??= static n => n.GridColsFill(100);
            (Items, Width, Gap) = (Signal(items), Signal(width), Signal(gap));
            Node Card(Func<int> item)
            {
                var node = Div().H(() => height(item()));
                Made[node] = item;
                return node;
            }

            Node Build()
            {
                if (selects)
                {
                    Keys = new SelectableList<int>(new ListCollection<int, int>(() => Items.Value, static i => i, static i => "Card " + i, disabled)) { Loop = loop };
                }

                if (isVirtual)
                {
                    List = VirtualList<int>(() => Items.Value, estimate, row =>
                    {
                        var card = Card(() => row.Item);
                        Keys?.Row(card, row, static i => i);
                        return inside is null ? card : card.Child(inside(row));
                    });
                    View = List.Node;
                    if (Keys is not null)
                    {
                        Keys.Layout = List;
                    }
                }
                else
                {
                    View = Div().OverflowYScroll().For(() => Items.Value, i => Keys is null ? Card(() => i) : Keys.Row(Card(() => i), i));
                }

                columns(View).Gap(() => Gap.Value).P(5).H(400).W(() => Width.Value);
                Keys?.Root(View);
                return Div().SizeFull().ItemsStart().Child(View);
            }

            Window = new TestWindow(() => direction == TextDirection.RightToLeft ? Provide(ReadingDirection, direction, Build) : Build(), new Size(900, 600));
            Window.Draw();
        }

        public float At
        {
            get => View.ScrollOffset.Y;
            set
            {
                var view = View;
                view.ScrollOffset = new Point(0, value);
                Window.Draw().Draw();
            }
        }

        public float Range => UiStore.Current.Tree.ContentSize(View.Id).Height;

        /// <summary>The boxes of the cards that show, in the window.</summary>
        public SortedDictionary<int, Bounds> Shown()
        {
            var view = View.WindowBounds().Box;
            var shown = new SortedDictionary<int, Bounds>();
            foreach (var (node, item) in Made)
            {
                if (node.IsAlive && node.Parent == View && node.WindowBounds().Box is var box && box.Bottom > view.Y && box.Y < view.Bottom)
                {
                    shown.Add(item(), box);
                }
            }

            return shown;
        }
    }

    static float Even(int item) => 60;

    static float Mixed(int item) => 30 + Math.Abs(item * 37 % 71);

    static void Same(SortedDictionary<int, Bounds> one, SortedDictionary<int, Bounds> other, string why)
    {
        one.Keys.Should().Equal(other.Keys, why);
        foreach (var (item, box) in one)
        {
            var to = other[item];
            box.X.Should().BeApproximately(to.X, 0.01f, $"{why}, card {item}");
            box.Y.Should().BeApproximately(to.Y, 0.05f, $"{why}, card {item}");
            box.Width.Should().BeApproximately(to.Width, 0.01f, $"{why}, card {item}");
            box.Height.Should().BeApproximately(to.Height, 0.05f, $"{why}, card {item}");
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void It_shows_what_a_grid_that_makes_every_card_shows(int seed) => TestWindow.Run(() =>
    {
        var random = new Random(seed);
        Func<Node, Node> columns = random.Next(4) switch
        {
            0 => static n => n.GridCols(3),
            1 => static n => n.GridCols(GridTrack.Px(80), GridTrack.Fr(), GridTrack.Fr(2)),
            2 => static n => n.GridColsFill(70).GapX(3),
            _ => static n => n.GridColsFill(120),
        };
        var items = Enumerable.Range(0, random.Next(1, 400)).ToArray();
        float gap = random.Next(3) * 5;
        var direction = (TextDirection)random.Next(2);
        var all = new Cards(false, items, Even, columns, gap, direction: direction);
        var few = new Cards(true, items, Even, columns, gap, direction: direction);
        using var a = all.Window;
        using var b = few.Window;
        for (int step = 0; step < FuzzSeeds.Steps(40); step++)
        {
            string how = $"seed {seed}, step {step}";
            switch (random.Next(5))
            {
                case 0:
                    all.Width.Value = few.Width.Value = 120 + random.Next(700);
                    break;
                case 1:
                    all.Gap.Value = few.Gap.Value = random.Next(4) * 4;
                    break;
                case 2:
                    all.Items.Value = few.Items.Value = [.. Enumerable.Range(random.Next(50), random.Next(400))];
                    break;
                default:
                    few.At = random.Next(4) == 0 ? 0 : random.Next((int)Math.Max(1, few.Range));
                    break;
            }

            a.Draw();
            b.Draw();
            all.At = few.At;
            all.At.Should().Be(few.At, how);
            few.Range.Should().BeApproximately(all.Range, 0.1f, how);
            Same(few.Shown(), all.Shown(), how);
        }
    });

    [Fact]
    public void Lines_of_cards_of_many_heights_lie_as_in_a_grid_that_makes_every_card() => TestWindow.Run(() =>
    {
        var items = Enumerable.Range(0, 300).ToArray();
        var all = new Cards(false, items, Mixed);
        var few = new Cards(true, items, Mixed);
        using var a = all.Window;
        using var b = few.Window;
        for (int i = 0; i < 100 && few.At < few.Range - 400; i++)
        {
            few.At += 150;
            all.At = few.At;
            Same(few.Shown(), all.Shown(), $"at {few.At}");
        }

        few.Range.Should().BeApproximately(all.Range, 0.1f);
        few.List!.RowCount.Should().BeLessThan(70);
    });

    [Fact]
    public void It_makes_only_the_cards_in_view() => TestWindow.Run(() =>
    {
        var few = new Cards(true, [.. Enumerable.Range(0, 100_000)], Even);
        using var w = few.Window;
        few.List!.Columns.Should().Be(4);
        few.List.RowCount.Should().BeLessThan(45);
        few.List.ScrollToIndex(70_001, ScrollAlign.Start);
        w.Draw();
        few.At.Should().Be((70_000 / 4 * 68) + 5 - 5);
        few.Shown().Should().ContainKeys(70_000, 70_001, 70_003);
        few.List.OffsetOf(70_002).Should().Be(17_500 * 68);
        few.List.IndexAtOffset((17_500 * 68) + 30).Should().Be(70_000);
        few.List.OffsetOf(100_000).Should().Be((25_000 * 68) - 8);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_first_card_in_view_stays_at_the_top_as_the_columns_change_and_comes_back_as_they_do(bool mixed) => TestWindow.Run(() =>
    {
        var few = new Cards(true, [.. Enumerable.Range(0, 1000)], mixed ? Mixed : Even);
        using var w = few.Window;
        few.List!.ScrollToIndex(403, ScrollAlign.Start);
        w.Draw().Draw();
        int first = few.Shown().Keys.First();
        first.Should().Be(400);
        foreach (float width in new float[] { 460, 380, 300, 250, 160, 120, 240, 330, 700, 880, 600, 500 })
        {
            few.Width.Value = width;
            w.Draw();
            int columns = few.List.Columns, top = few.Shown().Keys.First();
            top.Should().Be(first / columns * columns, $"at {width} px wide, {columns} columns");
        }

        few.Shown().Keys.First().Should().Be(first);
    });

    [Theory]
    [InlineData(1, 0.9f)]
    [InlineData(4, 0.9f)]
    [InlineData(4, 0.3f)]
    public void A_line_of_pictures_at_the_top_stays_there_however_low_a_narrower_list_makes_it(int columns, float above) => TestWindow.Run(() =>
    {
        var width = Signal(900f);
        VirtualList<int>? list = null;
        using var w = new TestWindow(() => Div().Child((list = VirtualList(() => Enumerable.Range(0, 1000).ToArray(), 60, static row => Div().Aspect(1.5f).Label(() => $"Picture {row.Item}")))
            .Node.H(500).W(() => width.Value).GridCols(columns).Gap(8)), new Size(1000, 520), 1);
        list!.ScrollToIndex(400, ScrollAlign.Start);
        w.Draw().Draw();
        float tall = list.OffsetOf(400 + columns) - list.OffsetOf(400) - 8;
        w.Window.Dispatch(new ScrollWheelEvent(new Point(50, 50), new Point(0, -tall * above), Precise: true));
        w.Draw();
        list.IndexAtOffset(list.Node.ScrollOffset.Y).Should().Be(400);
        for (int step = 0; step <= 120; step++)
        {
            width.Value = 900 - ((60 - Math.Abs(step - 60)) * 12);
            w.Draw();
            float y = list.Node.ScrollOffset.Y, height = list.OffsetOf(400 + columns) - list.OffsetOf(400) - 8;
            list.IndexAtOffset(y).Should().Be(400, $"{width.Value} wide");
            ((y - list.OffsetOf(400)) / height).Should().BeApproximately(above, 0.02f, $"{width.Value} wide");
        }
    });

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(31)]
    public void A_grid_switched_between_two_looks_stays_where_its_reader_is_wherever_they_went_in_between(int down) => TestWindow.Run(() =>
    {
        var large = Signal(false);
        VirtualList<int>? list = null;
        int[] items = [.. Enumerable.Range(0, 1000)];
        using var w = new TestWindow(() =>
        {
            var keys = new SelectableList<int>(new ListCollection<int, int>(() => items, static i => i, static i => "Card " + i));
            list = VirtualList(() => items, 200, row =>
            {
                var card = Div().Bind(() => large.Value, static (n, big) => n.H(big ? 310 : 240));
                keys.Row(card, row, static i => i);
                return card;
            });
            keys.Layout = list;
            return Div().Child(keys.Root(list.Node).H(700).W(600).Bind(() => large.Value, static (n, big) => n.GridCols(big ? 2 : 3).Gap(big ? 25 : 20)));
        }, new Size(640, 720), 1);
        list!.ScrollToIndex(60, ScrollAlign.Start);
        w.Draw().Draw();
        w.Window.Dispatch(new ScrollWheelEvent(new Point(50, 50), new Point(0, -90), Precise: true));
        w.Draw();
        Switch();
        Switch();
        list.IndexAtOffset(list.Node.ScrollOffset.Y).Should().Be(60);
        list.Node.Focus();
        for (int i = 0; i < down; i++)
        {
            w.Key(Key.Down);
        }

        w.Advance(TimeSpan.FromSeconds(1)).Draw();
        Switch();
        Switch();
        var (index, offset) = (list.IndexAtOffset(list.Node.ScrollOffset.Y), list.Node.ScrollOffset.Y);
        for (int i = 0; i < 10; i++)
        {
            Switch();
            (list.IndexAtOffset(list.Node.ScrollOffset.Y) / 6).Should().Be(index / 6, $"after {i + 1} more switches");
            if (i % 2 == 1)
            {
                list.Node.ScrollOffset.Y.Should().BeApproximately(offset, 0.5f, $"after {i + 1} more switches");
            }
        }

        void Switch()
        {
            large.Value = !large.Peek();
            w.Draw();
        }
    });

    [Fact]
    public void Cards_that_arrive_above_leave_what_shows_where_it_is_by_whole_lines() => TestWindow.Run(() =>
    {
        var few = new Cards(true, [.. Enumerable.Range(0, 400)], Mixed);
        using var w = few.Window;
        few.At = 2000;
        var before = few.Shown();
        few.Items.Value = [.. Enumerable.Range(1000, 8), .. few.Items.Peek()];
        w.Draw();
        Same(few.Shown(), before, "two lines arrived");

        few.Items.Value = [.. few.Items.Peek().Skip(4)];
        w.Draw();
        Same(few.Shown(), before, "a line went");

        int top = before.Keys.First();
        float y = before[top].Y;
        few.Items.Value = [2000, .. few.Items.Peek()];
        w.Draw();
        few.Shown()[top].Y.Should().BeApproximately(y, 0.05f, "one card arrived, and the first card in view moves along its line");
    });

    [Fact]
    public void A_card_with_focus_is_kept_out_of_view_and_nothing_moves_for_it() => TestWindow.Run(() =>
    {
        var drafts = RowState("", static (int i) => i);
        var fields = new Dictionary<int, Node>();
        var few = new Cards(true, [.. Enumerable.Range(0, 400)], Mixed, inside: row => fields[row.Item] = TextField(drafts.For(row)));
        var plain = new Cards(true, [.. Enumerable.Range(0, 400)], Mixed);
        using var w = few.Window;
        using var other = plain.Window;
        fields[6].Focus();
        w.Type("a");
        for (int i = 0; i < 20; i++)
        {
            few.At += 190;
            plain.At += 190;
            Same(few.Shown(), plain.Shown(), $"at {few.At}");
            few.Range.Should().BeApproximately(plain.Range, 80);
        }

        w.Type("b");
        drafts[6].Should().Be("ab");
        for (int i = 0; i < 20; i++)
        {
            few.At -= 190;
            plain.At -= 190;
        }

        few.At.Should().Be(0);
        Same(few.Shown(), plain.Shown(), "back at the start");
        fields[6].IsFocused.Should().BeTrue();
    });

    [Theory]
    [InlineData(Orientation.Vertical)]
    [InlineData(Orientation.Horizontal)]
    public void A_gap_spaces_a_plain_lists_rows(Orientation orientation) => TestWindow.Run(() =>
    {
        bool down = orientation == Orientation.Vertical;
        VirtualList<int> list = null!;
        var rows = new Dictionary<Node, VirtualRow<int>>();
        using var w = new TestWindow(() => Div().SizeFull().Child((list = VirtualList<int>(static () => [.. Enumerable.Range(0, 500)], 30, row =>
        {
            var node = Div().Size(row.Item % 7 == 0 ? 44 : 30);
            rows[node] = row;
            return node.Bind(() => row.Item, down ? static (n, i) => n.StyleRef.Height = i % 7 == 0 ? 44 : 30 : static (n, i) => n.StyleRef.Width = i % 7 == 0 ? 44 : 30);
        }, orientation: orientation)).Size(300).Gap(6)));
        w.Draw();
        list.ScrollToIndex(140, ScrollAlign.Start);
        w.Draw().Draw();
        list.ScrollToIndex(140, ScrollAlign.Start);
        w.Draw().Draw();
        var places = rows.Where(r => r.Key.IsAlive && r.Key.Parent == list.Node).ToDictionary(static r => r.Value.ItemSignal.Peek(), static r => r.Key.WindowBounds().Box);
        float Start(int i) => down ? places[i].Y : places[i].X;
        Start(140).Should().BeApproximately(0, 0.01f);
        Start(141).Should().BeApproximately(50, 0.01f);
        Start(142).Should().BeApproximately(86, 0.01f);
        Start(148).Should().BeApproximately(50 + (36 * 6) + 50, 0.01f);
        list.OffsetOf(1).Should().Be(50);
        for (int at = 0; at < 40; at++)
        {
            w.Wheel(list.Node, down ? 200 : 0, down ? 0 : 200).Draw();
        }

        list.ScrollToIndex(499, ScrollAlign.End);
        w.Draw().Draw();
        list.ScrollToIndex(499, ScrollAlign.End);
        w.Draw().Draw();
        var last = rows.Single(r => r.Key.IsAlive && r.Key.Parent == list.Node && r.Value.ItemSignal.Peek() == 499).Key.WindowBounds().Box;
        (down ? last.Bottom : last.Right).Should().BeApproximately(300, 0.01f, "no gap follows the last row");
    });

    [Fact]
    public void A_list_that_runs_sideways_cant_have_columns() => TestWindow.Run(() =>
    {
        var mount = static () => new TestWindow(static () => Div().SizeFull().Child(VirtualList<int>(static () => [1, 2, 3], 30, static _ => Div().Size(30), orientation: Orientation.Horizontal).Size(300).GridCols(2))).Draw();
        mount.Should().Throw<InvalidOperationException>().WithMessage("*sideways*");
    });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void The_keys_reach_the_same_cards_in_both_grids(int seed) => TestWindow.Run(() =>
    {
        var random = new Random(seed);
        var off = Enumerable.Range(0, 200).Where(_ => random.Next(5) == 0).ToHashSet();
        var items = Enumerable.Range(0, random.Next(2, 150)).ToArray();
        var direction = (TextDirection)random.Next(2);
        bool loop = random.Next(3) == 0;
        var all = new Cards(false, items, Even, direction: direction, selects: true, loop: loop, disabled: off.Contains);
        var few = new Cards(true, items, Even, direction: direction, selects: true, loop: loop, disabled: off.Contains);
        using var a = all.Window;
        using var b = few.Window;
        Key[] keys = [Key.Down, Key.Down, Key.Up, Key.Left, Key.Right, Key.Home, Key.End];
        a.Tab();
        b.Tab();
        var path = new List<Key>();
        for (int step = 0; step < FuzzSeeds.Steps(80); step++)
        {
            if (random.Next(12) == 0)
            {
                all.Width.Value = few.Width.Value = 220 + random.Next(600);
                a.Draw();
                b.Draw();
            }

            var key = random.Next(10) == 0 ? keys[^1] : keys[random.Next(5)];
            path.Add(key);
            a.Key(key).Draw();
            b.Key(key).Draw();
            few.Keys!.FocusedIndex.Should().Be(all.Keys!.FocusedIndex, $"seed {seed}, after {string.Join(" ", path)}");
        }
    });

    [Theory]
    [InlineData(true, TextDirection.LeftToRight)]
    [InlineData(false, TextDirection.LeftToRight)]
    [InlineData(true, TextDirection.RightToLeft)]
    [InlineData(false, TextDirection.RightToLeft)]
    public void Arrows_go_where_they_point(bool isVirtual, TextDirection direction) => TestWindow.Run(() =>
    {
        var cards = new Cards(isVirtual, [.. Enumerable.Range(0, 42)], Even, static n => n.GridCols(5), direction: direction, selects: true);
        using var w = cards.Window;
        var (onward, back) = direction == TextDirection.LeftToRight ? (Key.Right, Key.Left) : (Key.Left, Key.Right);
        w.Tab();
        void Goes(Key key, int to)
        {
            w.Key(key).Draw();
            cards.Keys!.FocusedIndex.Should().Be(to, $"after {key}");
        }

        Goes(onward, 1);
        Goes(onward, 2);
        Goes(Key.Down, 7);
        Goes(Key.Down, 12);
        Goes(back, 11);
        Goes(Key.Up, 6);
        Goes(back, 5);
        Goes(back, 4);
        Goes(Key.Up, 4);
        Goes(Key.End, 41);
        Goes(Key.Up, 36);
        Goes(onward, 37);
        Goes(onward, 38);
        Goes(Key.Down, 41);
        Goes(Key.Down, 41);
        Goes(Key.Home, 0);
        Goes(Key.PageDown, 25);
        Goes(onward, 26);
        Goes(Key.PageDown, 41);
        Goes(Key.PageUp, isVirtual ? 11 : 16);
    });

    [Fact]
    public void Tags_that_wrap_are_moved_through_by_line_too() => TestWindow.Run(() =>
    {
        int[] widths = [60, 120, 40, 90, 70, 30, 150, 60, 80];
        var tags = new SelectableList<int>(new ListCollection<int, int>(() => [.. Enumerable.Range(0, widths.Length)], static i => i, static i => "Tag " + i)) { Orientation = Orientation.Horizontal };
        using var w = new TestWindow(() => Div().SizeFull().Child(tags.Root(Div().W(260).Flex().FlexWrap().Gap(5))
            .For<int>(() => [.. Enumerable.Range(0, widths.Length)], i => Div().P(1).Child(tags.Row(Div().W(widths[i]).H(20), i)))));
        w.Draw().Tab();
        foreach (var (key, to) in new[] { (Key.Right, 1), (Key.Down, 4), (Key.Down, 6), (Key.Up, 3), (Key.Right, 4), (Key.Left, 3), (Key.Up, 0), (Key.Up, 0), (Key.End, 8), (Key.Down, 8) })
        {
            w.Key(key).Draw();
            tags.FocusedIndex.Should().Be(to, $"after {key}");
        }
    });

    [Fact]
    public void A_column_leaves_left_and_right_and_a_single_row_up_and_down_to_what_is_around_it() => TestWindow.Run(() =>
    {
        foreach (bool across in new[] { false, true })
        {
            var heard = new List<Key>();
            var list = new SelectableList<int>(new ListCollection<int, int>(static () => [0, 1, 2, 3], static i => i, static i => "Item " + i))
            {
                Orientation = across ? Orientation.Horizontal : Orientation.Vertical,
            };
            using var w = new TestWindow(() => Div().SizeFull().OnKeyDown(k => { heard.Add(k.Key); return false; }).Child(
                list.Root(across ? Div().Flex() : Div()).For<int>(static () => [0, 1, 2, 3], i => list.Row(Div().Size(20), i))));
            w.Draw().Tab();
            w.Key(Key.Right).Key(Key.Down).Key(Key.Left).Key(Key.Up);
            heard.Should().Equal(across ? [Key.Tab, Key.Down, Key.Up] : [Key.Tab, Key.Right, Key.Left]);
            list.FocusedIndex.Should().Be(0);
        }
    });

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Focus_lands_on_a_row_made_for_the_key_that_reached_it(int columns) => TestWindow.Run(() =>
    {
        var cards = new Cards(true, [.. Enumerable.Range(0, 400)], Even, n => n.GridCols(columns), selects: true, disabled: static i => i % 5 == 3);
        using var w = cards.Window;
        w.Tab();
        foreach (var key in new[] { Key.End, Key.Home, Key.End, Key.Up, Key.PageUp, Key.Home, Key.PageDown, Key.End })
        {
            w.Key(key).Draw();
            var row = cards.Keys!.RowOf(cards.Keys.FocusedIndex);
            w.Focused.Should().Be(row, $"after {key}, on item {cards.Keys.FocusedIndex}");
            cards.Shown().Should().ContainKey(cards.Keys.FocusedIndex);
        }
    });

    [Theory]
    [InlineData(Orientation.Vertical)]
    [InlineData(Orientation.Horizontal)]
    public void Rows_show_in_a_lists_padding(Orientation orientation) => TestWindow.Run(() =>
    {
        bool down = orientation == Orientation.Vertical;
        VirtualList<int> list = null!;
        var rows = new Dictionary<Node, VirtualRow<int>>();
        using var w = new TestWindow(() => Div().SizeFull().Child(list = VirtualList<int>(static () => [.. Enumerable.Range(0, 500)], 20, row =>
        {
            var node = Div().Size(20);
            rows[node] = row;
            return node;
        }, overscan: 0, orientation: orientation).Size(300).P(70)));
        for (float at = 0; at < 900; at += 35)
        {
            var node = list.Node;
            node.ScrollOffset = down ? new Point(0, at) : new Point(at, 0);
            w.Draw();
            float start = 70 - at;
            var expected = Enumerable.Range(0, 500).Where(i => start + (i * 20) + 20 > 0 && start + (i * 20) < 300);
            rows.Where(r => r.Key.Parent == list.Node).Select(static r => r.Value.ItemSignal.Peek()).Should().Contain(expected, $"at {at}");
        }
    });

    [Fact]
    public void A_place_watched_in_a_list_follows_where_the_list_moves_itself() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 200)]);
        VirtualList<int> list = null!;
        var seen = new Dictionary<int, float>();
        using var w = new TestWindow(() => Div().SizeFull().Child(list = VirtualList<int>(() => items.Value, 20, row =>
        {
            var node = Div().H(20);
            Reactive.Effect(() => seen[row.Item] = node.WindowBounds().Box.Y);
            return node;
        }).Size(300)));
        var view = list.Node;
        view.ScrollOffset = new Point(0, 9000);
        w.Draw();
        seen[199].Should().Be(280);
        items.Value = [.. Enumerable.Range(0, 40)];
        w.Draw();
        seen[39].Should().Be(280);
        items.Value = [.. Enumerable.Range(0, 5)];
        w.Draw();
        seen[4].Should().Be(80);
    });
}
