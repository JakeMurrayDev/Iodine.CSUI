using System.Collections.Immutable;

using AwesomeAssertions;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A list that stays at its end, as a chat or a log does, and scrolls to an index that has not been laid out.</summary>
public sealed class EndOfListTests
{
    sealed record Line(int Id, float Height);

    sealed class Log : IDisposable
    {
        public Log(int lines, bool stays = true, Func<int, float>? height = null, float assumed = 20)
        {
            _height = height ?? (static id => 20 + id * 7 % 5 * 13);
            Lines = Signal<IReadOnlyList<Line>>([.. Enumerable.Range(0, lines).Select(Make)]);
            W = new TestWindow(() => Div().SizeFull().FlexCol().Children(
                List = VirtualList(Lines, assumed, row => Div().Children(Div().H(() => row.Item.Height + Grown.Value.GetValueOrDefault(row.Item.Id)))).StayAtEnd(stays).Flex1().MinH(0),
                Div().FlexNone().H(() => Below.Value)), new Size(300, 400));
            W.Draw();
        }

        readonly Func<int, float> _height;

        public TestWindow W { get; }

        public VirtualList<Line> List { get; private set; } = null!;

        public Signal<IReadOnlyList<Line>> Lines { get; }

        public Signal<ImmutableDictionary<int, float>> Grown { get; } = Signal(ImmutableDictionary<int, float>.Empty);

        public Signal<float> Below { get; } = Signal(0f);

        public Line Make(int id) => new(id, _height(Math.Abs(id)));

        public float Offset
        {
            get => List.Node.ScrollOffset.Y;
            set
            {
                var node = List.Node;
                node.ScrollOffset = new Point(0, value);
                W.Draw();
            }
        }

        /// <summary>How much there is to scroll below what shows.</summary>
        public float Left => List.Node.ContentSize.Height - List.Node.Layout.Height - Offset;

        public void After(params int[] ids) => Put([.. Lines.Peek(), .. ids.Select(Make)]);

        public void Before(params int[] ids) => Put([.. ids.Select(Make), .. Lines.Peek()]);

        public void Grow(int id, float by)
        {
            Grown.Value = Grown.Peek().SetItem(id, Grown.Peek().GetValueOrDefault(id) + by);
            W.Draw();
        }

        void Put(Line[] lines)
        {
            Lines.Value = lines;
            W.Draw();
        }

        /// <summary>The line at the top of the view, and how far it is scrolled past.</summary>
        public (int Id, float Past) Top
        {
            get
            {
                int at = List.IndexAtOffset(Offset);
                return (Lines.Peek()[at].Id, Offset - List.OffsetOf(at));
            }
        }

        public void Dispose() => W.Dispose();
    }

    static void ShouldBeAtEnd(Log log, string because) => log.Left.Should().BeApproximately(0, 0.1f, because);

    sealed class Counted(int of, int count) : IReadOnlyList<(int Of, int At)>
    {
        public int Reads { get; private set; }

        public int Count => count;

        public (int Of, int At) this[int index]
        {
            get
            {
                Reads++;
                return (of, index);
            }
        }

        public IEnumerator<(int Of, int At)> GetEnumerator() => Enumerable.Range(0, count).Select(i => (of, i)).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Theory]
    [InlineData(1 / 3f, true)]
    [InlineData(0.1f, true)]
    [InlineData(0.55f, true)]
    [InlineData(51 / 61f, true)]
    [InlineData(8 / 61f, false)]
    [InlineData(18 / 61f, false)]
    [InlineData(28 / 61f, false)]
    public void Back_at_its_end_what_watches_it_knows_where_it_is_and_how_long(float part, bool stays) => TestWindow.Run(() =>
    {
        using var log = new Log(4000, stays, id => 20 + (id * 7 % 5 * 13) + part);
        log.List.ScrollToEnd();
        log.W.Draw();
        ScrollState told = default;
        var watching = Effect(() => told = log.List.Node.ScrollState());
        foreach (int notches in new[] { 1, 3, 10, 40 })
        {
            for (int i = 0; i < 2 * notches; i++)
            {
                log.W.Wheel(log.List.Node, i < notches ? -40 : 40);
            }

            told.Offset.Y.Should().BeApproximately(told.Range.Height, 0.1f);
            told.Should().BeEquivalentTo(log.List.Node.ScrollState(), static o => o.Including(static s => s.Offset).Including(static s => s.Content));
        }

        watching.Dispose();
    });

    [Theory]
    [InlineData(Orientation.Vertical, true)]
    [InlineData(Orientation.Vertical, false)]
    [InlineData(Orientation.Horizontal, true)]
    [InlineData(Orientation.Horizontal, false)]
    public void However_a_list_moves_what_watches_it_is_told_what_the_frame_shows(Orientation orientation, bool stays) => TestWindow.Run(() =>
    {
        bool sideways = orientation == Orientation.Horizontal;
        for (int seed = 0; seed < 12; seed++)
        {
            var rng = new Random(seed);
            bool rightToLeft = rng.Next(2) == 0;
            float gap = rng.Next(3) * 3.3f, around = rng.Next(3) * 5.7f, side = 300 + (rng.NextSingle() * 100);
            float[] sizes = [.. Enumerable.Range(0, 3200).Select(_ => 15 + (rng.NextSingle() * 60))];
            var items = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 3000)]);
            VirtualList<int> list = null!;
            Node Content() => Div().SizeFull().Child(Div().W(side).H(side).FlexCol().Children(
                (list = VirtualList(items, 30, row => sideways ? Div().HFull().Child(Div().W(() => sizes[row.Item])) : Div().Child(Div().H(() => sizes[row.Item])), orientation: orientation))
                    .StayAtEnd(stays).Flex1().MinH(0).Gap(gap).P(around)));
            using var w = new TestWindow(() => rightToLeft ? Provide(ReadingDirection, TextDirection.RightToLeft, Content) : Content(), new Size(500, 500));
            w.Draw();
            var node = list.Node;
            ScrollState told = default;
            var watching = Effect(() => told = node.ScrollState());
            for (int step = 0; step < 160; step++)
            {
                switch (rng.Next(12))
                {
                    case 0:
                        items.Value = [.. items.Peek(), items.Peek().Count];
                        w.Draw();
                        break;
                    case 1:
                        list.ScrollToEnd();
                        w.Draw();
                        break;
                    case 2:
                        node.ScrollOffset = sideways ? new Point(rng.Next(-90_000, 90_000), 0) : new Point(0, rng.Next(200_000));
                        w.Draw();
                        break;
                    default:
                        float by = (rng.NextSingle() * 300) - 100;
                        w.Wheel(node, sideways ? 0 : by, !sideways ? 0 : rightToLeft ? -by : by);
                        break;
                }

                told.Content.Should().Be(node.ContentSize, $"seed {seed}, step {step}");
            }

            watching.Dispose();
        }
    });

    [Fact]
    public void Going_to_another_very_long_list_does_not_read_all_of_it() => TestWindow.Run(static () =>
    {
        var items = Signal<IReadOnlyList<(int Of, int At)>>(new Counted(0, 1_000_000));
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Child(
            VirtualList(items, 20, static row => Div().H(20).Child(Text(() => row.Item.Of + "/" + row.Item.At))).StayAtEnd().Flex1().MinH(0)), new Size(300, 400));
        w.Draw();
        var other = new Counted(1, 1_000_000);
        items.Value = other;
        w.Draw();
        w.GetByText("1/999999").Should().NotBeNull();
        other.Reads.Should().BeLessThan(100_000);
    });

    [Fact]
    public void It_opens_at_its_end_and_stays_there_in_the_frame_that_changes_it() => TestWindow.Run(() =>
    {
        using var log = new Log(500);
        ShouldBeAtEnd(log, "it opened");
        log.List.Rendered.End.Should().Be(500);
        log.After(500);
        ShouldBeAtEnd(log, "a line came");
        log.After([.. Enumerable.Range(501, 40)]);
        ShouldBeAtEnd(log, "many came at once");
        log.Before([.. Enumerable.Range(1, 30).Select(static i => -i)]);
        ShouldBeAtEnd(log, "earlier lines came");
        log.Grow(540, 90);
        ShouldBeAtEnd(log, "the last line grew");
        log.Grow(537, -10);
        ShouldBeAtEnd(log, "one above it shrank");
        log.Below.Value = 120;
        log.W.Draw();
        ShouldBeAtEnd(log, "the view got shorter");
        log.Below.Value = 0;
        log.W.Draw();
        ShouldBeAtEnd(log, "the view got taller");
    });

    [Theory]
    [InlineData(5)]
    [InlineData(300)]
    public void However_wrong_the_size_assumed_it_opens_at_its_end(float height) => TestWindow.Run(() =>
    {
        using var log = new Log(500, height: _ => height, assumed: 60);
        ShouldBeAtEnd(log, "it opened");
        log.List.Rendered.End.Should().Be(500);
        log.List.IndexAtOffset(log.Offset).Should().BeGreaterThanOrEqualTo(log.List.Rendered.First);
        log.W.Wheel(log.List.Node, -40);
        log.W.Advance(TimeSpan.FromSeconds(1)).Draw();
        log.Left.Should().BeApproximately(40, 0.1f, "a person's scroll moves it");
        log.W.Wheel(log.List.Node, 40);
        log.W.Advance(TimeSpan.FromSeconds(1)).Draw();
        log.Before(-2, -1);
        ShouldBeAtEnd(log, "earlier lines came");
        log.List.IndexAtOffset(log.Offset).Should().BeGreaterThanOrEqualTo(log.List.Rendered.First);
    });

    [Fact]
    public void Scrolled_away_it_keeps_what_shows_and_back_at_its_end_it_stays_again() => TestWindow.Run(() =>
    {
        using var log = new Log(500);
        log.W.Wheel(log.List.Node, -600);
        log.W.Advance(TimeSpan.FromSeconds(1)).Draw();
        var top = log.Top;
        log.Left.Should().BeGreaterThan(100);
        log.After(500, 501);
        log.Top.Should().Be(top, "what is being read stays");
        log.Before(-3, -2, -1);
        log.Top.Should().Be(top);
        log.Grow(501, 50);
        log.Top.Should().Be(top);
        log.Below.Value = 100;
        log.W.Draw();
        log.Top.Should().Be(top);
        log.W.Wheel(log.List.Node, 5000);
        log.W.Advance(TimeSpan.FromSeconds(1)).Draw();
        ShouldBeAtEnd(log, "they scrolled back");
        log.After(502);
        ShouldBeAtEnd(log, "and a line came");
    });

    [Theory]
    [InlineData(5, 60)]
    [InlineData(90, 20)]
    [InlineData(46, 40)]
    public void Scrolling_up_over_lines_never_laid_out_moves_what_shows_by_just_that_much(float height, float assumed) => TestWindow.Run(() =>
    {
        using var log = new Log(500, height: id => height + id % 3, assumed: assumed);
        float Screen(int index) => log.List.OffsetOf(index) - log.Offset;
        foreach (float by in new[] { 40f, 150, 250, 390, 15, 390, 390 })
        {
            int shown = log.List.IndexAtOffset(log.Offset) + 1;
            float before = Screen(shown);
            log.W.Wheel(log.List.Node, -by);
            log.W.Advance(TimeSpan.FromSeconds(1)).Draw();
            Screen(shown).Should().BeApproximately(before + by, 0.1f, $"line {shown} was on screen before a scroll of {by}");
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Going_to_the_end_goes_to_what_was_just_added(bool animate) => TestWindow.Run(() =>
    {
        using var log = new Log(300);
        log.Offset = 200;
        using (Reactive.BatchScope())
        {
            log.Lines.Value = [.. log.Lines.Peek(), log.Make(300), log.Make(301)];
            log.List.ScrollToEnd(animate);
        }

        log.W.Draw();
        if (animate)
        {
            log.W.Advance(TimeSpan.FromMilliseconds(60)).Draw();
            log.After(302);
            log.W.Advance(TimeSpan.FromSeconds(1)).Draw();
        }

        ShouldBeAtEnd(log, "it was sent there");
        log.After(303);
        ShouldBeAtEnd(log, "and stays there");
    });

    [Fact]
    public void Earlier_lines_that_load_at_the_top_go_above_what_shows() => TestWindow.Run(() =>
    {
        using var log = new Log(100);
        log.Offset = 0;
        log.Top.Should().Be((0, 0f));
        log.Before([.. Enumerable.Range(1, 30).Select(static i => -i)]);
        log.Top.Should().Be((0, 0f), "the oldest line shown before is still at the top");
        log.Offset.Should().BeGreaterThan(400);
        using var plain = new Log(100, stays: false);
        plain.Before(-1);
        plain.Top.Should().Be((-1, 0f), "another list at its start shows what comes at the start");
    });

    [Fact]
    public void A_short_one_fills_its_view_then_follows() => TestWindow.Run(() =>
    {
        using var log = new Log(0);
        for (int i = 0; i < 40; i++)
        {
            log.After(i);
            if (log.List.Node.ContentSize.Height <= 400)
            {
                log.Offset.Should().Be(0);
            }
            else
            {
                ShouldBeAtEnd(log, $"line {i} came");
            }
        }

        log.Offset.Should().BeGreaterThan(400);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void What_is_seen_first_stays_as_the_row_it_is_in_grows_above_it(bool sideways, bool rightToLeft) => TestWindow.Run(() =>
    {
        IReadOnlyList<int> items = [.. Enumerable.Range(0, 60)];
        var picture = Signal(0f);
        var more = Signal(0f);
        var waits = Signal(true);
        Dictionary<VirtualRow<int>, (Node Words, Node Row)> made = [];
        VirtualList<int> list = null!;
        Node Part(Func<float> size) => sideways ? Div().HFull().FlexNone().W(() => size()) : Div().FlexNone().H(() => size());
        Node Content() => Div().SizeFull().Children((list = VirtualList(() => items, 100, row =>
        {
            var words = Part(() => 60);
            var all = Div().Children(
                Part(() => row.Item == 20 ? picture.Value : 0),
                Part(() => 20).Hidden(() => row.Item != 20 || !waits.Value),
                words,
                Part(() => 40 + (row.Item == 20 ? more.Value : 0)));
            made[row] = (words, all);
            return sideways ? all.FlexRow().HFull() : all.FlexCol();
        }, orientation: sideways ? Orientation.Horizontal : Orientation.Vertical)).Flex1());
        using var w = new TestWindow(() => rightToLeft ? Provide(ReadingDirection, TextDirection.RightToLeft, Content) : Content(), new Size(300, 300));
        float Words() => made.Single(static x => x.Key.Index == 20).Value.Words.WindowBounds().Box is var b ? sideways ? b.X : b.Y : 0;

        w.Draw();
        list.ScrollToIndex(20, ScrollAlign.Start);
        w.Draw();
        var view = list.Node;
        Point By(float by) => !sideways ? new Point(0, by) : new Point(rightToLeft ? -by : by, 0);
        view.ScrollOffset = view.ScrollOffset is var at ? new Point(at.X + By(10).X, at.Y + By(10).Y) : default;
        w.Draw();
        float before = Words();
        (picture.Value, waits.Value) = (150, false);
        w.Draw();
        Words().Should().BeApproximately(before, 0.1f, "the picture came above the words, at the edge of the view");
        more.Value = 90;
        w.Draw();
        Words().Should().BeApproximately(before, 0.1f, "what comes after them pushes down what follows");
        picture.Value = 30;
        w.Draw();
        Words().Should().BeApproximately(before, 0.1f);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Scrolling_to_a_line_that_was_never_laid_out_lands_on_it(bool animate) => TestWindow.Run(() =>
    {
        using var log = new Log(2000, stays: false);
        foreach (var (index, align) in new[]
        {
            (1500, ScrollAlign.Start), (300, ScrollAlign.End), (1000, ScrollAlign.Center), (1999, ScrollAlign.End), (1100, ScrollAlign.Nearest), (1990, ScrollAlign.Nearest), (0, ScrollAlign.Start),
        })
        {
            log.List.ScrollToIndex(index, align, animate);
            log.W.Draw();
            if (animate)
            {
                log.W.Advance(TimeSpan.FromSeconds(1)).Draw();
            }

            float start = log.List.OffsetOf(index) - log.Offset, height = log.Lines.Peek()[index].Height;
            float wanted = align switch
            {
                ScrollAlign.Start => 0,
                ScrollAlign.Center => 200 - height / 2,
                ScrollAlign.End => 400 - height,
                _ => index == 1100 ? 0 : 400 - height,
            };
            start.Should().BeApproximately(wanted, 0.1f, $"{align} to {index}");
        }
    });

    [Fact]
    public void Whatever_comes_and_goes_the_end_stays_or_what_shows_does() => TestWindow.Run(() =>
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var rng = new Random(seed);
            using var log = new Log(rng.Next(0, 120));
            int next = 1000, earlier = -1;
            for (int step = 0; step < 60; step++)
            {
                bool atEnd = log.Left < 0.5f;
                var top = log.Lines.Peek().Count > 0 ? log.Top : default;
                string did;
                switch (rng.Next(7))
                {
                    case 0:
                        log.After([.. Enumerable.Range(0, rng.Next(1, 5)).Select(_ => next++)]);
                        did = "lines came";
                        break;
                    case 1:
                        log.Before([.. Enumerable.Range(0, rng.Next(1, 30)).Select(_ => earlier--).Reverse()]);
                        did = "earlier lines came";
                        break;
                    case 2 when log.Lines.Peek().Count > 0:
                        int at = rng.Next(log.Lines.Peek().Count);
                        if (!atEnd && at <= log.List.IndexAtOffset(log.Offset))
                        {
                            continue;
                        }

                        log.Grow(log.Lines.Peek()[at].Id, rng.Next(1, 80));
                        did = $"line {at} grew";
                        break;
                    case 3:
                        log.Below.Value = rng.Next(0, 200);
                        log.W.Draw();
                        did = "the view's height changed";
                        break;
                    default:
                        log.W.Wheel(log.List.Node, rng.Next(-500, 400));
                        log.W.Advance(TimeSpan.FromSeconds(1)).Draw();
                        log.W.Window.CheckInvariants();
                        continue;
                }

                string because = $"seed {seed}, step {step}: {did}";
                if (atEnd)
                {
                    log.Left.Should().BeLessThan(0.5f, because);
                }
                else if (log.Left > 0.5f)
                {
                    log.Top.Id.Should().Be(top.Id, because);
                    log.Top.Past.Should().BeApproximately(top.Past, 0.1f, because);
                }

                log.W.Window.CheckInvariants();
            }
        }
    });

    [Fact]
    public void Following_a_stream_of_lines_allocates_no_more_than_the_lines() => TestWindow.Run(() =>
    {
        using var log = new Log(200, height: static _ => 20);
        IReadOnlyList<Line> a = log.Lines.Peek(), b = [.. a, log.Make(900)];
        log.W.CheckAllocations(i => log.Lines.Value = i % 2 == 0 ? b : a, steps: 100);
    });
}
