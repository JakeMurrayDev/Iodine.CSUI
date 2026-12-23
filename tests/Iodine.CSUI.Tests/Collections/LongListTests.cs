using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Lists tens of millions of pixels long, where a float holds only every second or fourth pixel. Rows stand exactly where
/// their heights put them and move by what the wheel says, wherever the view is and however it got there.
/// </summary>
public class LongListTests
{
    const int Rows = 1_400_000;

    sealed class Fixture : IDisposable
    {
        public readonly Signal<IReadOnlyList<int>> Items;
        public readonly List<(VirtualRow<int> Row, Node Node, Node Field)> Made = [];
        public readonly TestWindow Window;
        public readonly RowState<int, int, string> Drafts = RowState("", (int i) => i);
        public VirtualList<int> List = null!;

        public Fixture(int count, bool fields = false, Func<int, float>? height = null, float gap = 0, bool drags = false)
        {
            Items = Signal<IReadOnlyList<int>>(Enumerable.Range(0, count).ToArray());
            Window = new TestWindow(() => Div().SizeFull().Child(
                List = VirtualList(Items, 24, r =>
                {
                    var field = fields ? TextField(Drafts.For(r)).W(200) : Text(b => b.Append(r.Item));
                    var node = Div().H(() => height?.Invoke(r.Item) ?? 24).Child(field);
                    Made.Add((r, node, field));
                    return node;
                }).W(400).H(600).Gap(gap)), new Size(400, 600));
            if (drags)
            {
                List.Node.DragScroll();
            }

            Window.Draw();
        }

        public Node Node => List.Node;

        public IEnumerable<(int Item, float Top, float Height)> Shown() =>
            Made.Where(m => m.Row.Index >= List.Rendered.First && m.Row.Index < List.Rendered.End && !m.Row.Parked && m.Node.IsAlive)
                .Select(m => (m.Row.Index, m.Node.WindowPosition.Y, m.Node.Layout.Height))
                .Where(m => m.Y + m.Height > 0 && m.Y < 600)
                .Select(m => (m.Index, m.Y, m.Height))
                .OrderBy(m => m.Index);

        public void Scroll(float by)
        {
            Window.Window.Dispatch(new ScrollWheelEvent(new Point(200, 300), new Point(0, -by), Precise: true));
            Window.Draw();
        }

        public void ScrollTo(Point offset)
        {
            var node = List.Node;
            node.ScrollOffset = offset;
        }

        public void Stacked(float gap = 0)
        {
            var shown = Shown().ToList();
            shown.Should().NotBeEmpty();
            shown[0].Top.Should().BeLessThanOrEqualTo(gap);
            (shown[^1].Top + shown[^1].Height + gap).Should().BeGreaterThanOrEqualTo(600);
            for (int i = 1; i < shown.Count; i++)
            {
                shown[i].Item.Should().Be(shown[i - 1].Item + 1);
                shown[i].Top.Should().BeApproximately(shown[i - 1].Top + shown[i - 1].Height + gap, 0.26f);
            }
        }

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(1f)]
    [InlineData(3f)]
    public void The_last_of_a_million_rows_scroll_by_what_the_trackpad_says(float by) => TestWindow.Run(() =>
    {
        using var f = new Fixture(Rows);
        f.List.ScrollToIndex(Rows - 1000, ScrollAlign.Start);
        f.Window.Draw();
        f.Window.Draw();
        var (item, top, _) = f.Shown().Skip(10).First();
        for (int i = 1; i <= 12; i++)
        {
            f.Scroll(by);
            f.Shown().Single(s => s.Item == item).Top.Should().BeApproximately(top - (i * by), 0.01f);
        }

        f.Stacked();
    });

    [Fact]
    public void Rows_go_by_evenly_where_layout_moves_its_origin() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Rows);
        f.List.ScrollToIndex(2 * (1 << 20) / 24 - 100, ScrollAlign.Start);
        f.Window.Draw();
        foreach (float by in (float[])[90.5f, -90.5f])
        {
            for (int i = 0; i < 40; i++)
            {
                var before = f.Shown().ToDictionary(s => s.Item, s => s.Top);
                f.Scroll(by);
                f.Stacked();
                var after = f.Shown().Where(s => before.ContainsKey(s.Item)).ToList();
                after.Should().NotBeEmpty();
                after.Should().OnlyContain(s => Math.Abs(before[s.Item] - s.Top - by) < 0.26f);
            }
        }
    });

    [Fact]
    public void Keys_and_animated_scrolls_reach_the_very_ends() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Rows);
        f.List.ScrollToIndex(Rows - 1, ScrollAlign.End, animate: true);
        f.Window.Draw();
        f.Window.Advance(TimeSpan.FromSeconds(1.5));
        f.Window.Draw();
        var last = f.Shown().Last();
        last.Item.Should().Be(Rows - 1);
        (last.Top + last.Height).Should().BeApproximately(600, 0.26f);

        f.Node.Focusable().Focus();
        f.Window.Key(Key.Home);
        f.Window.Advance(TimeSpan.FromSeconds(1.5));
        f.Window.Draw();
        f.Shown().First().Should().Be((0, 0f, 24f));
        f.Node.ScrollOffset.Y.Should().Be(0);

        f.Window.Key(Key.End);
        f.Window.Advance(TimeSpan.FromSeconds(1.5));
        f.Window.Draw();
        last = f.Shown().Last();
        last.Item.Should().Be(Rows - 1);
        (last.Top + last.Height).Should().BeApproximately(600, 0.26f);
    });

    [Fact]
    public void Offsets_and_sizes_read_from_outside_count_from_the_lists_top() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Rows);
        f.List.ScrollToIndex(1_000_000, ScrollAlign.Start);
        f.Window.Draw();
        f.Window.Draw();
        f.Node.ScrollOffset.Y.Should().Be(24_000_000);
        f.Node.ContentSize.Height.Should().BeApproximately(Rows * 24f, 4);
        f.Node.ScrollState().Offset.Y.Should().Be(24_000_000);
        f.Node.ScrollState().Range.Height.Should().BeApproximately(Rows * 24f - 600, 4);
        f.List.IndexAtOffset(f.Node.ScrollOffset.Y).Should().Be(1_000_000);

        f.ScrollTo(new Point(0, 2400));
        f.Window.Draw();
        f.Shown().First().Item.Should().Be(100);
        f.Stacked();
    });

    [Theory]
    [InlineData(80_000)]
    [InlineData(Rows)]
    public void Typing_in_a_field_far_above_brings_its_own_row_back(int count) => TestWindow.Run(() =>
    {
        using var f = new Fixture(count, fields: true);
        f.List.ScrollToIndex(50_000, ScrollAlign.Start);
        f.Window.Draw();
        f.Window.Draw();
        int item = f.Shown().Skip(3).First().Item;
        f.Window.Click(f.Made.Single(m => m.Row.Index == item && !m.Row.Parked).Field);
        f.Window.Type("a");

        f.List.ScrollToIndex(count - 1, ScrollAlign.End);
        f.Window.Draw();
        f.Window.Draw();
        f.Shown().Last().Item.Should().Be(count - 1);
        f.Stacked();

        f.Window.Type("b");
        f.Window.Draw();
        f.Window.Draw();
        f.Drafts[item].Should().Be("ab");
        f.Shown().Should().Contain(s => s.Item == item);
        f.Stacked();
    });

    [Fact]
    public void A_finger_dragging_across_the_origins_move_keeps_its_row() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Rows, drags: true);
        f.ScrollTo(new Point(0, (2 * (1 << 20)) - 120));
        f.Window.Draw();
        f.Window.PointerKind = PointerKind.Touch;
        f.Window.Press(new Point(200, 500));
        f.Window.Hover(new Point(200, 480));
        f.Window.Draw();
        var (item, top, _) = f.Shown().Skip(20).First();
        for (int y = 460; y >= 100; y -= 20)
        {
            f.Window.Hover(new Point(200, y));
            f.Window.Draw();
            foreach (var row in f.Shown().Where(s => s.Item == item))
            {
                row.Top.Should().BeApproximately(top - (480 - y), 0.26f);
            }
        }

        f.Window.Release();
        f.Node.ScrollOffset.Y.Should().BeGreaterThan(2 * (1 << 20));
    });

    [Fact]
    public void A_list_cut_short_while_far_down_shows_what_is_left() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Rows);
        f.List.ScrollToIndex(Rows - 1, ScrollAlign.End);
        f.Window.Draw();
        f.Window.Draw();
        f.Items.Value = Enumerable.Range(0, 10).ToArray();
        f.Window.Draw();
        f.Shown().Select(s => s.Item).Should().Equal(Enumerable.Range(0, 10));
        f.Node.ScrollOffset.Y.Should().Be(0);

        f.Items.Value = Enumerable.Range(0, Rows).ToArray();
        f.Window.Draw();
        f.Stacked();
    });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Rows_stand_where_their_heights_put_them_however_the_view_moves(int seed) => TestWindow.Run(() =>
    {
        var random = new Random(seed);
        using var f = new Fixture(Rows, height: i => 18 + (i % 7 * 3.5f), gap: seed % 2 * 4);
        for (int step = 0; step < 60; step++)
        {
            switch (random.Next(5))
            {
                case 0:
                    f.List.ScrollToIndex(random.Next(Rows), (ScrollAlign)random.Next(4));
                    break;
                case 1:
                    f.List.ScrollToIndex(random.Next(Rows), ScrollAlign.Center, animate: true);
                    f.Window.Draw();
                    f.Window.Advance(TimeSpan.FromSeconds(random.NextDouble()));
                    break;
                case 2:
                    f.ScrollTo(new Point(0, random.Next(3) * (1 << 20) + random.Next(-500, 500)));
                    break;
                default:
                    f.Scroll(random.Next(-1500, 1500) / 2f);
                    break;
            }

            f.Window.Draw();
            f.Window.Draw();
            f.Stacked(seed % 2 * 4);
        }
    });

    [Fact]
    public void Scrolling_over_the_origins_move_allocates_nothing() => TestWindow.Run(() =>
    {
        using var f = new Fixture(Rows);
        f.List.ScrollToIndex(2 * (1 << 20) / 24 - 200, ScrollAlign.Start);
        f.Window.Draw();
        f.Window.CheckAllocations(i => f.Scroll((i / 200 % 2 == 0 ? 1 : -1) * 90));
    });

    [Fact]
    public void An_offset_above_the_top_shows_the_top_with_the_view_filled() => TestWindow.Run(() =>
    {
        using var f = new Fixture(100);
        f.ScrollTo(new Point(0, -300));
        f.Window.Draw();
        f.Node.ScrollOffset.Y.Should().Be(0);
        f.Stacked();
    });

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(6);
}
