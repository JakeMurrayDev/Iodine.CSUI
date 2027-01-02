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

    /// <summary>Lines of varying heights in a list that can have focus, next to something else that can.</summary>
    sealed class Lines : IDisposable
    {
        public readonly Signal<string> Subject = Signal("d0");
        public readonly Signal<IReadOnlyList<(string Of, int At, float Height)>> Shown;
        public readonly SelectableList<(string, int)> List;
        public readonly TestWindow Window;
        public VirtualList<(string Of, int At, float Height)> Layout = null!;
        public Node Elsewhere;

        public Lines(IReadOnlyList<(string, int, float)> first, bool atEnd = false, bool startsOver = true)
        {
            Shown = Signal(first);
            var rows = new ListCollection<(string Of, int At, float Height), (string, int)>(() => Shown.Value, static l => (l.Of, l.At));
            List = new SelectableList<(string, int)>(rows, new SelectionModel<(string, int)>(SelectionMode.Multiple)) { SelectOnRemoval = true };
            Window = new TestWindow(() =>
            {
                List.Layout = Layout = VirtualList<(string Of, int At, float Height)>(() => rows.Items, 20,
                    row => List.Row(Div().H(() => row.Item.Height).FlexNone(), row, static l => (l.Of, l.At))).StayAtEnd(atEnd);
                if (startsOver)
                {
                    Layout.StartsOverWith(() => Subject.Value);
                }

                return Div().FlexCol().Children(List.Root(Layout.Node.H(200).FlexNone()), Elsewhere = Div().H(20).FlexNone().Focusable());
            });
            Window.Draw();
        }

        public static IReadOnlyList<(string, int, float)> Of(string subject, int count, bool varies = true, int seed = 1)
        {
            var random = new Random(seed);
            return [.. Enumerable.Range(0, count).Select(i => (subject, i, varies ? 10f + random.Next(60) : 20))];
        }

        /// <summary>How much of the content is above the view, by the real heights of the lines and not by those assumed.</summary>
        public double Above
        {
            get
            {
                float y = Layout.Node.ScrollOffset.Y;
                int first = Layout.IndexAtOffset(y);
                return To(first) + y - Layout.OffsetOf(first);
            }
        }

        public double To(int line) => Shown.Peek().Take(line).Sum(static l => (double)l.Height);

        public double End => Math.Max(0, To(int.MaxValue) - 200);

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, true, false)]
    public void With_focus_in_the_list_what_was_asked_for_shows_and_goes_on_showing(bool varies, bool atEnd, bool startsOver, bool focused) => TestWindow.Run(() =>
    {
        using var s = new Lines(Lines.Of("d0", 1000, varies), atEnd, startsOver);
        s.Window.Click(new Point(5, 65)).Draw();
        if (!focused)
        {
            s.Window.Click(s.Elsewhere).Draw();
        }

        using (Reactive.BatchScope())
        {
            s.Subject.Value = "d1";
            s.Shown.Value = Lines.Of("d1", 1000, varies, seed: 2);
            if (!atEnd)
            {
                s.Layout.ScrollToIndex(500, ScrollAlign.Start);
            }
        }

        void Shows() => s.Above.Should().BeApproximately(atEnd ? s.End : s.To(500), 1);
        s.Window.Draw();
        Shows();
        s.Window.Draw().Draw();
        Shows();
        s.Shown.Value = [.. s.Shown.Peek(), ("d1", 1000, 20)];
        s.Window.Draw().Draw();
        Shows();
        if (!focused)
        {
            return;
        }

        int at = s.List.FocusedIndex;
        s.Window.Focused.IsAlive.Should().BeTrue();
        s.Window.Key(Key.Down).Draw().Draw();
        s.List.FocusedIndex.Should().Be(at + 1);
        s.Window.Focused.Should().Be(s.List.RowOf(s.Shown.Peek()[at + 1] is var l ? (l.Of, l.At) : default), "keys go to the list all the while");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_place_put_back_in_the_change_is_what_shows(bool focused) => TestWindow.Run(() =>
    {
        using var s = new Lines(Lines.Of("d0", 1000, varies: false));
        s.Window.Click(new Point(5, 65)).Draw();
        if (!focused)
        {
            s.Window.Click(s.Elsewhere).Draw();
        }

        foreach (bool before in new[] { true, false })
        {
            string next = before ? "d1" : "d2";
            using (Reactive.BatchScope())
            {
                if (before)
                {
                    s.Layout.Node.ScrollTo(new Point(0, 4000));
                }

                s.Shown.Value = Lines.Of(next, 1000, varies: false);
                s.Subject.Value = next;
                if (!before)
                {
                    s.Layout.Node.ScrollTo(new Point(0, 4000));
                }
            }

            s.Window.Draw().Draw();
            s.Above.Should().Be(4000);
        }

        s.Layout.Node.ScrollTo(new Point(0, 6000));
        s.Window.Draw();
        s.Subject.Value = "d3";
        s.Window.Draw();
        s.Above.Should().Be(0, "a frame showed that place, so it isn't part of this change");

        s.Layout.Node.ScrollTo(new Point(0, 6000));
        s.Window.Draw();
        using (Reactive.BatchScope())
        {
            s.Layout.Node.ScrollTo(new Point(0, 4000));
            s.Subject.Value = "d4";
            s.Layout.StartOver();
        }

        s.Window.Draw();
        s.Above.Should().Be(0, "starting over was asked for last");
    });

    [Theory]
    [InlineData(20, false)]
    [InlineData(21, false)]
    [InlineData(20, true)]
    [InlineData(21, true)]
    public void The_item_with_focus_doesnt_pull_the_list_from_the_top_of_another_thing_it_is_in_too(float estimate, bool grows) => TestWindow.Run(() =>
    {
        var items = Signal<int[]>([.. Enumerable.Range(100, 200)]);
        var shown = Signal(0);
        var label = Signal("a");
        var list = new SelectableList<int>(new ListCollection<int, int>(() => items.Value, static k => k), new SelectionModel<int>(SelectionMode.Multiple));
        Node root = default;
        using var w = new TestWindow(() =>
        {
            var rows = VirtualList<int>(() => items.Value, estimate, row => list.Row(Div().H(20), row, static k => k)).StartsOverWith(() => shown.Value);
            list.Layout = rows;
            return Div().FlexCol().Children(root = list.Root(rows.Node.H(200)), Text(() => label.Value));
        }, new Size(300, 300));
        w.Draw();
        root.ScrollTo(new Point(0, 1100));
        w.Draw().Draw().Click(list.RowOf(157)).Draw();
        list.Selected.Should().Equal(157);

        using (Reactive.BatchScope())
        {
            shown.Value++;
            items.Value = [.. Enumerable.Range(130, 200)];
        }

        w.Draw();
        root.ScrollOffset.Y.Should().Be(0);
        if (grows)
        {
            items.Value = [.. Enumerable.Range(130, 201)];
        }

        label.Value = "two\nlines";
        w.Draw().Draw();
        root.ScrollOffset.Y.Should().Be(0);
        root.Contains(w.Focused).Should().BeTrue();
        w.Key(Key.Down).Draw().Draw();
        list.Selected.Should().Equal(158);
        root.Contains(w.Focused).Should().BeTrue();
        root.ScrollOffset.Y.Should().BeGreaterThan(0, "the arrow key shows the item it goes to");
    });

    [Theory]
    [InlineData(20, false, false)]
    [InlineData(20, true, false)]
    [InlineData(20, true, true)]
    [InlineData(24, false, false)]
    [InlineData(24, true, false)]
    [InlineData(24, true, true)]
    public void An_item_that_goes_right_after_the_change_leaves_the_list_at_its_top(float estimate, bool selects, bool byMenu) => TestWindow.Run(() =>
    {
        var items = Signal<int[]>([.. Enumerable.Range(0, 200)]);
        var shown = Signal(0);
        var list = new SelectableList<int>(new ListCollection<int, int>(() => items.Value, static k => k), new SelectionModel<int>(SelectionMode.Multiple))
        {
            SelectOnRemoval = selects,
            RowMenu = k => new NativeMenu("", NativeMenuItem.Run("Remove", () => items.Value = [.. items.Peek().Where(i => i != k)])),
        };
        Node root = default;
        VirtualList<int> rows = null!;
        using var w = new TestWindow(() =>
        {
            rows = VirtualList<int>(() => items.Value, estimate, row => list.Row(Div().H(() => estimate == 20 ? 20 : 16 + row.Item % 5 * 6), row, static k => k)).StartsOverWith(() => shown.Value);
            list.Layout = rows;
            return root = list.Root(rows.Node.H(200));
        }, new Size(300, 300));
        w.Draw();
        root.ScrollTo(new Point(0, 1400));
        w.Draw().Draw();
        int key = list.Collection.KeyAt(rows.Rendered.First + 8);
        w.Click(list.RowOf(key), byMenu ? MouseButton.Right : MouseButton.Left).Draw();
        list.Selected.Should().Equal(key);

        shown.Value++;
        if (byMenu)
        {
            w.Host.Menus[^1].Menu.Items[0].Run!();
        }
        else
        {
            items.Value = [.. items.Peek().Where(i => i != key)];
        }

        w.Draw();
        root.ScrollOffset.Y.Should().Be(0);
        w.Draw().Draw();
        root.ScrollOffset.Y.Should().Be(0);
        list.Selected.Should().BeEmpty("nothing in it is in the place of what was");
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_list_waiting_for_the_row_in_the_place_of_one_that_went_starts_over_too(bool varies, bool selects) => TestWindow.Run(() =>
    {
        var items = Signal<int[]>([.. Enumerable.Range(0, 200)]);
        var shown = Signal(0);
        var list = new SelectableList<int>(new ListCollection<int, int>(() => items.Value, static k => k), new SelectionModel<int>(SelectionMode.Multiple)) { SelectOnRemoval = selects };
        Node root = default, before = default;
        using var w = new TestWindow(() =>
        {
            var rows = VirtualList<int>(() => items.Value, varies ? 24 : 20, row => list.Row(Div().H(() => varies ? 16 + (row.Item % 5 * 6) : 20), row, static k => k)).StartsOverWith(() => shown.Value);
            list.Layout = rows;
            return Div().FlexCol().Children(before = Div().H(20).Focusable(), root = list.Root(rows.Node.H(200)));
        }, new Size(300, 300));
        w.Draw();
        root.ScrollTo(new Point(0, 1400));
        w.Draw().Draw().Click(new Point(100, 120)).Draw();
        int key = list.Collection.KeyAt(list.FocusedIndex);
        root.ScrollTo(new Point(0, 2800));
        w.Draw().Draw();
        items.Value = [.. items.Peek().Where(i => i != key)];
        list.RowOf(list.Collection.KeyAt(list.FocusedIndex)).IsAlive.Should().BeFalse("its row comes with the next frame");
        shown.Value++;
        w.Draw();
        root.ScrollOffset.Y.Should().Be(0);
        root.Contains(w.Focused).Should().BeTrue();

        before.Focus();
        w.Draw().Key(Key.Tab).Draw().Draw();
        root.Contains(w.Focused).Should().BeTrue();
        root.ScrollOffset.Y.Should().BeGreaterThan(0, "a person who comes to the list is shown the item that has focus");
    });

    [Fact]
    public void A_chat_that_changes_twice_in_one_batch_opens_at_its_end() => TestWindow.Run(() =>
    {
        using var s = new Lines(Lines.Of("d0", 1000), atEnd: true);
        s.Layout.Node.ScrollTo(default);
        s.Window.Draw();
        using (Reactive.BatchScope())
        {
            s.Shown.Value = Lines.Of("d1", 500, seed: 2);
            s.Subject.Value = "d1";
            s.Layout.StartOver();
            s.Shown.Value = Lines.Of("d2", 500, seed: 3);
            s.Subject.Value = "d2";
        }

        s.Window.Draw().Draw();
        s.Above.Should().BeApproximately(s.End, 1);
    });

    /// <summary>A review's own random test, shortened: it found 110 of 1,745 changes wrong, all of them with focus in the list.</summary>
    [Fact]
    public void Whatever_came_before_a_change_shows_its_start_its_end_or_what_was_asked_for() => TestWindow.Run(() =>
    {
        for (int seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            bool atEnd = random.Next(3) == 0, varies = random.Next(3) != 0;
            IReadOnlyList<(string, int, float)> Made(string subject) => Lines.Of(subject, random.Next(8) == 0 ? random.Next(5) : random.Next(20, 600), varies, random.Next());
            using var s = new Lines(Made("d0"), atEnd);
            for (int step = 1; step < 6; step++)
            {
                for (int k = random.Next(4); k > 0; k--)
                {
                    int count = s.Shown.Peek().Count;
                    switch (random.Next(4))
                    {
                        case 0:
                            s.Layout.Node.ScrollTo(new Point(0, random.Next(20_000)));
                            break;
                        case 1:
                            s.Window.Click(new Point(5, 5 + random.Next(190)));
                            break;
                        case 2:
                            s.Window.Key(random.Next(2) == 0 ? Key.PageDown : Key.End);
                            break;
                        case 3 when count > 0:
                            s.Layout.ScrollToIndex(random.Next(count), (ScrollAlign)random.Next(4), animate: random.Next(2) == 0);
                            break;
                    }

                    _ = random.Next(2) == 0 ? s.Window.Draw() : s.Window.Advance(TimeSpan.FromMilliseconds(20 + random.Next(300)));
                }

                bool focused = s.List.FocusedIndex >= 0, before = random.Next(2) == 0, subjectFirst = random.Next(2) == 0;
                string subject = $"d{step}";
                var next = Made(subject);
                int? line = random.Next(3) == 0 && next.Count > 30 && !atEnd ? random.Next(next.Count) : null;
                using (Reactive.BatchScope())
                {
                    if (before && line is { } early)
                    {
                        s.Layout.ScrollToIndex(early, ScrollAlign.Start);
                    }

                    if (subjectFirst)
                    {
                        s.Subject.Value = subject;
                    }

                    s.Shown.Value = next;
                    s.Subject.Value = subject;
                    if (!before && line is { } late)
                    {
                        s.Layout.ScrollToIndex(late, ScrollAlign.Start);
                    }
                }

                s.Window.Draw().Draw();
                s.Above.Should().BeApproximately(line is { } shown ? Math.Min(s.To(shown), s.End) : atEnd ? s.End : 0, 1,
                    $"of seed {seed}, step {step}, with {next.Count} lines, {line} asked for and focus {(focused ? "in" : "out of")} the list");
                s.Window.Window.CheckInvariants();
            }
        }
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
