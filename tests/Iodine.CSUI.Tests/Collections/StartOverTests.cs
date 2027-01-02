using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A virtual list goes back to its start when it shows another thing, and only then.</summary>
public sealed class StartOverTests
{
    sealed record Document(string Name, IReadOnlyList<string> Lines);

    static Document Made(string name, int lines, string text = "line") => new(name, [.. Enumerable.Range(0, lines).Select(i => $"{name} {text} {i}")]);

    sealed class Viewer : IDisposable
    {
        public readonly Signal<Document> Shown;
        public readonly TestWindow Window;
        public VirtualList<string> List = null!;

        public Viewer(Document first, bool atEnd = false, Func<string, float>? height = null)
        {
            Shown = Signal(first);
            Window = new TestWindow(() => Div().Child((List = VirtualList<string>(() => Shown.Value.Lines, 20,
                row => Div().H(() => height?.Invoke(row.Item) ?? 20).W(600).FlexNone().Child(Text(() => row.Item))).StayAtEnd(atEnd).StartsOverWith(() => Shown.Value.Name)).Node
                .OverflowScroll().W(300).H(200)));
            Window.Draw();
        }

        public Point At => List.Node.ScrollOffset;

        public void Scroll(Point to) => List.Node.ScrollTo(to);

        public void Dispose() => Window.Dispose();
    }

    [Fact]
    public void Another_document_starts_at_its_top_and_more_of_the_same_stays_where_it_is() => TestWindow.Run(() =>
    {
        using var v = new Viewer(Made("a", 1000));
        v.Scroll(new Point(40, 5000));
        v.Window.Draw();
        v.At.Should().Be(new Point(40, 5000));

        v.Shown.Value = Made("a", 1200);
        v.Window.Draw();
        v.At.Should().Be(new Point(40, 5000));

        v.Shown.Value = Made("b", 1000);
        v.Window.Draw();
        v.At.Should().Be(default(Point));
        v.List.Rendered.First.Should().Be(0);
        v.Window.GetByText("b line 0").Should().NotBeNull();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_line_asked_for_with_the_change_is_what_shows(bool before) => TestWindow.Run(() =>
    {
        using var v = new Viewer(Made("a", 1000));
        v.Scroll(new Point(0, 5000));
        v.Window.Draw();
        using (Reactive.BatchScope())
        {
            if (before)
            {
                v.List.ScrollToIndex(500, ScrollAlign.Start);
            }

            v.Shown.Value = Made("b", 1000);
        }

        if (!before)
        {
            v.List.ScrollToIndex(500, ScrollAlign.Start);
        }

        v.Window.Draw();
        v.At.Y.Should().Be(10_000);
    });

    [Fact]
    public void What_was_asked_for_before_the_change_is_given_up_and_so_is_a_scroll_under_way() => TestWindow.Run(() =>
    {
        using var v = new Viewer(Made("a", 1000));
        v.List.ScrollToIndex(500);
        using (Reactive.BatchScope())
        {
        }

        v.Shown.Value = Made("b", 1000);
        v.Window.Draw();
        v.At.Should().Be(default(Point));

        v.List.ScrollToIndex(900, ScrollAlign.Start, animate: true);
        v.Window.Advance(TimeSpan.FromMilliseconds(50));
        v.At.Y.Should().BeGreaterThan(0);
        v.Shown.Value = Made("c", 1000);
        v.Window.Draw().Advance(TimeSpan.FromSeconds(2));
        v.At.Should().Be(default(Point));
    });

    [Fact]
    public void A_list_that_stays_at_its_end_opens_each_thing_at_its_end() => TestWindow.Run(() =>
    {
        using var v = new Viewer(Made("a", 100), atEnd: true);
        v.At.Y.Should().Be(1800);
        v.Scroll(new Point(0, 400));
        v.Window.Draw();
        v.Shown.Value = Made("b", 300);
        v.Window.Draw();
        v.At.Y.Should().Be(5800);
        v.Shown.Value = Made("b", 310);
        v.Window.Draw();
        v.At.Y.Should().Be(6000);
    });

    [Fact]
    public void Heights_measured_for_one_thing_arent_taken_for_anothers() => TestWindow.Run(() =>
    {
        using var v = new Viewer(Made("a", 400, "tall"), height: static text => text.Contains("tall") ? 50 : 20);
        for (int y = 0; y < 15_000; y += 150)
        {
            v.Scroll(new Point(0, y));
            v.Window.Draw();
        }

        v.Shown.Value = Made("b", 400);
        v.Window.Draw();
        v.List.OffsetOf(300).Should().Be(6000);
    });

    [Fact]
    public void A_long_list_far_down_starts_over_too() => TestWindow.Run(() =>
    {
        using var v = new Viewer(Made("a", 400_000));
        v.List.ScrollToIndex(399_000, ScrollAlign.Start);
        v.Window.Draw().Draw();
        v.At.Y.Should().BeGreaterThan(7_000_000);
        v.Shown.Value = Made("b", 400_000);
        v.Window.Draw();
        v.At.Should().Be(default(Point));
        v.Window.GetByText("b line 0").Should().NotBeNull();
    });

    [Fact]
    public void Focus_goes_to_the_first_item_selected_or_the_first_and_not_to_the_one_at_the_old_place() => TestWindow.Run(() =>
    {
        var folder = Signal((Name: 0, Files: (IReadOnlyList<int>)[.. Enumerable.Range(0, 500)]));
        var files = new ListCollection<int, int>(() => folder.Value.Files, static k => k);
        var list = new SelectableList<int>(files, new SelectionModel<int>(SelectionMode.Multiple));
        using var w = new TestWindow(() =>
        {
            var view = VirtualList<int>(() => files.Items, 20, row => list.Row(Div().H(20), row, static k => k));
            list.Layout = view;
            list.Layout.StartsOverWith(() => folder.Value.Name).Should().BeSameAs(view);
            return list.Root(view.Node.H(200));
        });
        w.Draw().Click(list.RowOf(0)).Key(Key.End).Draw();
        list.FocusedIndex.Should().Be(499);

        folder.Value = (1, [.. Enumerable.Range(1000, 500)]);
        w.Draw();
        list.FocusedIndex.Should().Be(0);
        w.Focused.Should().Be(list.RowOf(1000));
        ((VirtualList<int>)list.Layout!).Node.ScrollOffset.Y.Should().Be(0);

        using (Reactive.BatchScope())
        {
            folder.Value = (2, [.. Enumerable.Range(2000, 500)]);
            list.Selection.Replace(2300);
            list.SetCurrent(2300);
        }

        w.Draw();
        list.FocusedIndex.Should().Be(300);
        w.Focused.Should().Be(list.RowOf(2300));
        ((VirtualList<int>)list.Layout!).Node.ScrollOffset.Y.Should().BeGreaterThan(5000);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Items_that_load_later_are_at_their_top_if_the_list_is_emptied_till_then(bool focused) => TestWindow.Run(() =>
    {
        var folder = Signal(0);
        var files = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 500)]);
        var rows = new ListCollection<int, int>(() => files.Value, static k => k);
        var list = new SelectableList<int>(rows);
        Node elsewhere = default;
        using var w = new TestWindow(() =>
        {
            var view = VirtualList<int>(() => rows.Items, 20, row => list.Row(Div().H(20), row, static k => k)).StartsOverWith(() => folder.Value);
            list.Layout = view;
            return Div().FlexCol().Children(elsewhere = Div().H(20).Focusable(), list.Root(view.Node.H(200)));
        });
        w.Draw().Click(list.RowOf(0)).Key(Key.End).Draw();
        if (!focused)
        {
            w.Click(elsewhere);
        }

        using (Reactive.BatchScope())
        {
            folder.Value = 1;
            files.Value = [];
        }

        w.Draw().Draw();
        files.Value = [.. Enumerable.Range(1000, 500)];
        w.Draw().Draw();
        ((VirtualList<int>)list.Layout!).Node.ScrollOffset.Y.Should().Be(0);
        list.FocusedIndex.Should().Be(0);
        if (focused)
        {
            w.Key(Key.Down);
            w.Focused.Should().Be(list.RowOf(1001));
            return;
        }

        w.Key(Key.Tab);
        w.Focused.Should().Be(list.RowOf(1000));
    });

    sealed class Plain(int count) : IListLayout
    {
        public readonly List<int> Shown = [];
        public int Count => count;
        public float ViewportSize => 100;
        public float OffsetOf(int index) => index * 10;
        public int IndexAtOffset(float offset) => (int)(offset / 10);
        public void ScrollToIndex(int index, ScrollAlign align = ScrollAlign.Nearest, bool animate = false) => Shown.Add(index);
    }

    [Fact]
    public void A_layout_of_an_apps_own_says_all_its_rows_are_made_and_starts_over_by_a_scroll() => TestWindow.Run(() =>
    {
        IListLayout layout = new Plain(12);
        layout.Rendered.Should().Be((0, 12));
        var subject = Signal("a");
        var owner = Reactive.Root(owner =>
        {
            layout.StartsOverWith(() => subject.Value);
            return owner;
        });
        ((Plain)layout).Shown.Should().BeEmpty();
        subject.Value = "b";
        ((Plain)layout).Shown.Should().Equal(0);
        owner.Dispose();
    });

    [Fact]
    public void The_rows_made_are_told_by_the_layout_a_skins_list_has() => TestWindow.Run(() =>
    {
        using var v = new Viewer(Made("a", 1000));
        IListLayout layout = v.List;
        layout.Rendered.Should().Be(v.List.Rendered);
        layout.Rendered.End.Should().BeInRange(10, 30);
        layout.StartOver();
    });
}
