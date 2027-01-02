using System.Runtime.CompilerServices;

using AwesomeAssertions;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

[Collection(AllocationBudgets.Name)]
public class GridTrackListTests
{
    [Fact]
    public void Equal_lists_are_one_and_lists_that_differ_in_anything_are_not()
    {
        GridTracks.Of(GridTrack.Px(10), GridTrack.Fr(1)).Should().Be(GridTracks.Of(10, GridTrack.Fr(1)));
        GridTracks.Repeat(3, GridTrack.Fr(1)).Should().Be(GridTracks.Of(GridTrack.Fr(1), GridTrack.Fr(1), GridTrack.Fr(1)));
        GridTracks[] different =
        [
            GridTracks.None, GridTracks.Subgrid, GridTracks.Of(10), GridTracks.Of(GridTrack.Auto), GridTracks.Of(GridTrack.Fraction(10)),
            GridTracks.Of(10, 10), GridTracks.Fill(GridTrack.Px(10)), GridTracks.Of(GridTrack.Fr(10)),
            GridTracks.Named("a", 10), GridTracks.Named(10, "a"), GridTracks.Named("b", 10),
        ];
        different.Distinct().Should().HaveCount(different.Length);
    }

    [Fact]
    public void A_thousand_lists_kept_as_values_hold_their_tracks()
    {
        var made = Enumerable.Range(0, 1000).Select(static i => GridTracks.Of(GridTrack.Px(i + 0.125f), GridTrack.Fr(i))).ToArray();
        made.Distinct().Should().HaveCount(1000);
        for (int i = 0; i < made.Length; i++)
        {
            made[i].Tracks.ToArray().Should().Equal([GridTrack.Px(i + 0.125f), GridTrack.Fr(i)]);
            GridTracks.Of(GridTrack.Px(i + 0.125f), GridTrack.Fr(i)).Should().Be(made[i]);
        }
    }

    [Fact]
    public void A_dragged_track_keeps_no_more_lists_than_it_made_between_two_sweeps() => TestWindow.Run(() =>
    {
        var width = Signal(50f);
        Node first = default;
        using var w = new TestWindow(() => Div().SizeFull().Bind(() => width.Value, static (n, v) => n.GridCols(GridTrack.Px(v), GridTrack.Fr(1)))
            .Children(first = Div().H(10), Div().H(10)));
        int before = GridTrackLists.Count;
        for (int i = 0; i < 2000; i++)
        {
            width.Value += 0.0625f;
            w.Window.Draw();
            first.Layout.Width.Should().Be(width.Peek());
        }

        (GridTrackLists.Count - before).Should().BeLessThan(StyleTable.FirstTrackListSweep * 4, "2,000 widths were shown");
    });

    [Fact]
    public void Tracks_dragged_beside_grids_that_change_how_many_they_have_allocate_nothing() => TestWindow.Run(() =>
    {
        var width = Signal(50f);
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().Bind(() => width.Value, static (n, v) => n.GridCols(GridTrack.Px(v), GridTrack.Px(8), GridTrack.Fr())).Child(Div().H(10)),
            Div().Bind(() => (int)(width.Value * 16) % 5, static (n, count) =>
            {
                ReadOnlySpan<GridTrack> tracks = [GridTrack.Fr(), GridTrack.Px(30), GridTrack.Fr(), GridTrack.Px(40), GridTrack.Fr(2)];
                n.GridCols(tracks[..(count + 1)]);
            }).Child(Div().H(10))));
        Allocation.Steady(
            i =>
            {
                width.Value += 0.0625f;
                w.Window.Draw();
            },
            1000,
            1000).Should().Be(0);
    });

    [Fact]
    public void A_list_let_go_is_not_found_again_once_the_table_has_grown()
    {
        var owner = new StyleTable();
        GridTrack[] first = [.. Enumerable.Repeat(GridTrack.Px(0.25f), 13)], second = [.. Enumerable.Repeat(GridTrack.Px(0.75f), 13)];
        int Find(GridTrack[] tracks) => GridTrackLists.Find(tracks, [], fill: false, subgrid: false, owner);

        Find(first);
        new GridTrackLists.Sweep(owner).Dispose();
        int room = GridTrackLists.Room;
        for (int i = 0; GridTrackLists.Room == room; i++)
        {
            Find([.. Enumerable.Repeat(GridTrack.Px(i + 0.25f), 12)]);
        }

        int one = Find(first), other = Find(second);
        GridTrackLists.At(one).Tracks.ToArray().Should().Equal(first);
        GridTrackLists.At(other).Tracks.ToArray().Should().Equal(second);
        new GridTrackLists.Sweep(owner).Dispose();
    }

    [Fact]
    public void Lists_in_use_outlive_every_sweep() => TestWindow.Run(() =>
    {
        var width = Signal(50f);
        var wide = Signal(false);
        var kept = GridTracks.Of(GridTrack.Px(33.5f), GridTrack.Fr(1));
        Node still = default, value = default, hovered = default, shared = default;
        Node Pair(Node grid, out Node first)
        {
            grid.W(300).H(20).Children(first = Div().H(10), Div().H(10));
            return grid;
        }

        using var w = new TestWindow(() => Div().SizeFull().Children(
            Pair(Div().GridCols(GridTrack.Px(41.25f), GridTrack.Fr(1)), out still),
            Pair(Div().Bind(() => wide.Value, (n, v) => n.GridCols(v ? GridTracks.Of(GridTrack.Px(90.5f), GridTrack.Fr(1)) : kept)), out value),
            Pair(Div().GridCols(GridTrack.Px(61.75f), GridTrack.Fr(1)).When(NodeStates.Hover, static s => s.GridCols(GridTrack.Px(71.25f), GridTrack.Fr(1))), out hovered),
            Pair(Div().Bind(() => width.Value, static (n, v) => n.GridCols(GridTrack.Px(v), GridTrack.Fr(1))), out shared)));

        void Drag()
        {
            for (int i = 0; i < 300; i++)
            {
                width.Value += 0.0625f;
                w.Window.Draw();
            }
        }

        Drag();
        still.Layout.Width.Should().Be(41.25f);
        value.Layout.Width.Should().Be(33.5f);
        hovered.Layout.Width.Should().Be(61.75f);

        w.Hover(hovered);
        wide.Value = true;
        Drag();
        hovered.Layout.Width.Should().Be(71.25f);
        value.Layout.Width.Should().Be(90.5f);

        w.Hover(new Point(1, 500));
        wide.Value = false;
        Drag();
        still.Layout.Width.Should().Be(41.25f);
        value.Layout.Width.Should().Be(33.5f);
        hovered.Layout.Width.Should().Be(61.75f);
        shared.Layout.Width.Should().Be(width.Peek());
    });

    [Fact]
    public void Lists_never_keep_the_styles_they_were_made_for()
    {
        var table = MakeOne();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        table.IsAlive.Should().BeFalse("a thread's styles go when it ends");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference MakeOne()
    {
        var table = new StyleTable();
        var style = default(Style);
        GridTracks.Set(ref style, table, columns: true, [GridTrack.Px(7.0625f)], fill: false);
        table.TrackLists.Should().Be(1);
        return new WeakReference(table);
    }

    [Fact]
    public void A_list_two_stores_use_stays_when_one_lets_it_go()
    {
        static void Show(Action<TestWindow, Signal<float>> test) => TestWindow.Run(() =>
        {
            var width = Signal(17.375f);
            using var w = new TestWindow(() => Div().SizeFull().Bind(() => width.Value, static (n, v) => n.GridCols(GridTrack.Px(v), GridTrack.Fr(1))).Children(Div().H(10), Div().H(10)));
            test(w, width);
        });

        Show((kept, _) =>
        {
            Show((w, width) =>
            {
                for (int i = 0; i < 300; i++)
                {
                    width.Value += 0.0625f;
                    w.Window.Draw();
                }
            });
            kept.Window.Root.Style.Columns.Tracks[0].Should().Be(GridTrack.Px(17.375f));
        });
    }
}
