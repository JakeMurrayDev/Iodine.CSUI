namespace Iodine.CSUI.Tests;

/// <summary>Flex wrapping, aspect ratios and grids, on a bare layout tree.</summary>
public class LayoutTests
{
    /// <summary>
    /// Leaves are "words": payload N is N words 30 px wide with 5 px between, 10 px a line, wrapped to the
    /// width given (at least one word a line).
    /// </summary>
    sealed class Words : ILeafMeasure
    {
        public Size Measure(LayoutTree tree, int node, int payload, float availableWidth)
        {
            int perLine = float.IsFinite(availableWidth) ? Math.Max(1, (int)((availableWidth + 5) / 35 + 1e-4f)) : payload;
            perLine = Math.Min(perLine, Math.Max(payload, 1));
            int lines = payload == 0 ? 0 : (payload + perLine - 1) / perLine;
            return new Size(payload == 0 ? 0 : perLine * 35 - 5, lines * 10);
        }
    }

    readonly LayoutTree _t = new() { Measurer = new Words() };

    int Box(Style s, params int[] children)
    {
        int id = _t.Alloc();
        _t.SetStyle(id, s);
        foreach (int c in children)
        {
            _t.AppendChild(id, c);
        }

        return id;
    }

    int Text(int words, Style s = default)
    {
        int id = Box(s.Equals(default(Style)) ? new Style() : s);
        _t.SetLeaf(id, words);
        return id;
    }

    static Style S(Func<Style, Style> f) => f(new Style());

    static Style Fixed(float w, float h) => new() { Width = w, Height = h };

    Bounds At(int id) => _t.Box(id).Local;

    void Layout(int root, float w, float h) => FlexLayout.Compute(_t, root, new Size(w, h));

    /// <summary>Counts its measures, and refuses past a limit, so a layout doing far too much fails rather than runs on.</summary>
    sealed class Counting(ILeafMeasure inner, int limit) : ILeafMeasure
    {
        public int Calls;
        public Size Measure(LayoutTree tree, int node, int payload, float availableWidth)
        {
            if (++Calls > limit)
            {
                throw new InvalidOperationException($"more than {limit} measures");
            }

            return inner.Measure(tree, node, payload, availableWidth);
        }
    }

    /// <summary>A box is laid out again when it is given other constraints than those its layout is kept by.</summary>
    [Theory]
    [InlineData(FlexWrap.Wrap)]
    [InlineData(FlexWrap.NoWrap)]
    public void A_row_that_changes_width_gives_what_keeps_its_own_the_same_constraints(FlexWrap wrap)
    {
        var style = new Style { Direction = FlexDirection.Row, Wrap = wrap, AlignItems = Align.Start };
        int tag = Box(new Style { Padding = Edges.All(4) }, Text(2)), limited = Box(new Style { MaxWidth = Length.Fraction(0.5f) }, Text(2));
        int row = Box(style, tag, limited);
        int root = Box(new Style { AlignItems = Align.Start }, row);
        var (before, limitedBefore) = KeysAt(500);
        var (after, limitedAfter) = KeysAt(499);
        (before.KnownW, before.KnownH, before.AvailW, before.AvailH).Should().Be((after.KnownW, after.KnownH, after.AvailW, after.AvailH), "its layout stands");
        (limitedBefore.AvailW, limitedAfter.AvailW).Should().Be((500f, 499f), "its limit is a share of the row");

        (LayoutTree.CacheKey Tag, LayoutTree.CacheKey Limited) KeysAt(float width)
        {
            _t.SetStyle(row, style with { Width = width });
            _t.MarkDirty(row);
            Layout(root, 600, 400);
            return (_t.Nodes[tag].LayoutKey, _t.Nodes[limited].LayoutKey);
        }
    }

    /// <summary>It kept the length of its words unless it had a smallest width of 0 too, so the row ran out of its box and cut it with no "…".</summary>
    [Fact]
    public void Text_that_ends_in_an_ellipsis_gives_way_in_a_row_and_other_text_does_not()
    {
        int cut = Text(4, S(s => s with { TextOverflow = TextOverflow.Ellipsis })), held = Text(4, S(s => s with { TextOverflow = TextOverflow.Ellipsis, MinWidth = 20 })), whole = Text(4);
        foreach (int text in (int[])[cut, held, whole])
        {
            Layout(Box(new Style { Direction = FlexDirection.Row, AlignItems = Align.Start }, text), 10, 100);
        }

        (At(cut).Width, At(held).Width, At(whole).Width).Should().Be((10f, 20f, 30f));
    }

    [Theory]
    [InlineData("row")]
    [InlineData("column")]
    [InlineData("row column")]
    [InlineData("row column column")]
    public void Boxes_sized_by_what_they_hold_lay_out_in_one_pass_however_deeply_nested(string turns)
    {
        var directions = turns.Split(' ').Select(d => d == "row" ? FlexDirection.Row : FlexDirection.Column).ToArray();
        Bounds Leaf(int depth, out int measures)
        {
            var counting = new Counting(new Words(), limit: 200);
            var t = new LayoutTree { Measurer = counting };
            int leaf = t.Alloc();
            t.SetStyle(leaf, new Style());
            t.SetLeaf(leaf, 7);
            int node = leaf;
            for (int i = 0; i < depth; i++)
            {
                int box = t.Alloc();
                t.SetStyle(box, new Style { Direction = directions[i % directions.Length], Padding = Edges.All(1) });
                t.AppendChild(box, node);
                node = box;
            }
            int root = t.Alloc();
            t.SetStyle(root, new Style { AlignItems = Align.Start });
            t.AppendChild(root, node);
            FlexLayout.Compute(t, root, new Size(400, 400));
            measures = t.Box(leaf).Local.Width > 0 ? counting.Calls : -1;
            t.SetLeaf(leaf, 3);
            t.MarkDirty(leaf);
            FlexLayout.Compute(t, root, new Size(400, 400));
            return t.Box(leaf).Local;
        }
        var one = Leaf(1, out int shallow);
        var ten = Leaf(10, out int some);
        var deep = Leaf(100, out int measures);
        deep.Size.Should().Be(one.Size);
        deep.Size.Should().Be(ten.Size);
        deep.Size.Should().Be(new Size(3 * 35 - 5, 10));
        measures.Should().Be(some);
        measures.Should().BeInRange(shallow, 20);
        System.Runtime.CompilerServices.Unsafe.SizeOf<LayoutTree.Record>().Should().Be(92);
        System.Runtime.CompilerServices.Unsafe.SizeOf<Style>().Should().Be(452, "every node with state styles keeps a copy");
    }

    /// <summary>A most width that text in a box wraps to must not multiply the work at every level.</summary>
    [Theory]
    [InlineData("row")]
    [InlineData("column")]
    [InlineData("row column")]
    [InlineData("grid")]
    [InlineData("grid row")]
    [InlineData("grid column")]
    public void Boxes_with_a_most_width_stay_cheap_to_lay_out_however_deeply_nested(string turns)
    {
        var styles = turns.Split(' ').Select(static d => d switch
        {
            "row" => new Style { Direction = FlexDirection.Row },
            "column" => new Style { Direction = FlexDirection.Column, AlignItems = Align.Start },
            _ => new Style { Display = Display.Grid, Columns = GridTracks.Of(GridTrack.Auto), JustifyItems = Align.Start },
        }).ToArray();
        foreach (int words in new[] { 1, 7 })
        {
            foreach (float step in new[] { 0, 0.5f, -0.5f })
            {
                Measures(words, step, 20).Should().BeLessThanOrEqualTo(100, $"{words} words, {step} px less each time");
            }
        }

        int Measures(int words, float step, int depth)
        {
            var counting = new Counting(new Words(), limit: 100_000);
            var t = new LayoutTree { Measurer = counting };
            int node = t.Alloc();
            t.SetStyle(node, new Style());
            t.SetLeaf(node, words);
            for (int i = 0; i < depth; i++)
            {
                int box = t.Alloc();
                t.SetStyle(box, styles[i % styles.Length] with { MaxWidth = 150 - (i * step), Padding = Edges.All(step == 0 ? 2 : 0) });
                t.AppendChild(box, node);
                node = box;
            }

            int root = t.Alloc();
            t.SetStyle(root, new Style { AlignItems = Align.Start });
            t.AppendChild(root, node);
            FlexLayout.Compute(t, root, new Size(400, 400));
            t.Box(node).Local.Width.Should().BeLessThanOrEqualTo(150 - ((depth - 1) * step));
            return counting.Calls;
        }
    }

    /// <summary>Columns of a set width stick out of a room too narrow for them, as in a browser, unless the grid has a most width.</summary>
    [Fact]
    public void A_grid_is_as_wide_as_its_set_columns_up_to_its_most_width()
    {
        Width(new Style()).Should().Be(420);
        Width(new Style { MaxWidth = 250 }).Should().Be(250);

        float Width(Style s)
        {
            int grid = Box(s with { Display = Display.Grid, Columns = GridTracks.Of(GridTrack.Px(210), GridTrack.Px(210)) }, Text(1), Text(1));
            Layout(Box(new Style { AlignItems = Align.Start }, grid), 300, 400);
            return At(grid).Width;
        }
    }

    [Fact]
    public void Earlier_size_results_go_back_with_their_boxes_and_trimming_gives_back_the_rest()
    {
        var t = new LayoutTree { Measurer = new Words() };
        int root = t.Alloc();
        t.SetStyle(root, new Style { AlignItems = Align.Start });
        int Chain(int words)
        {
            int leaf = t.Alloc();
            t.SetStyle(leaf, new Style());
            t.SetLeaf(leaf, words);
            int node = leaf;
            for (int i = 0; i < 30; i++)
            {
                int box = t.Alloc();
                t.SetStyle(box, new Style { Direction = i % 2 == 0 ? FlexDirection.Row : FlexDirection.Column });
                t.AppendChild(box, node);
                node = box;
            }
            t.AppendChild(root, node);
            return leaf;
        }
        void Free(int top)
        {
            for (int n = top; n != 0;)
            {
                int next = t.FirstChild(n);
                t.Free(n);
                n = next;
            }
        }
        List<(LayoutTree.CacheKey, float, float)> Kept(int top)
        {
            var kept = new List<(LayoutTree.CacheKey, float, float)>();
            for (int n = top; t.FirstChild(n) != 0; n = t.FirstChild(n))
            {
                ref readonly var r = ref t.Nodes[n];
                for (int i = r.Earlier, e = r.Payload - 1; i > 0; i--, e = t.EarlierSizes[e].Next)
                {
                    kept.Add((t.EarlierSizes[e].Key, t.EarlierSizes[e].W, t.EarlierSizes[e].H));
                }
            }
            return kept;
        }
        Chain(5);
        int second = Chain(2);
        FlexLayout.Compute(t, root, new Size(400, 400));
        int firstTop = t.FirstChild(root), secondTop = t.NextSibling(firstTop);
        var kept = Kept(secondTop);
        kept.Should().NotBeEmpty();
        int pool = t.EarlierSizes.Length;

        t.RemoveAllChildren(root);
        t.AppendChild(root, secondTop);
        Free(firstTop);
        t.TrimExcess();
        (t.EarlierSizes.Length < pool).Should().BeTrue();
        Kept(secondTop).Should().Equal(kept);

        t.SetLeaf(second, 5);
        t.MarkDirty(second);
        FlexLayout.Compute(t, root, new Size(400, 400));
        t.Box(second).Local.Size.Should().Be(new Size(5 * 35 - 5, 10));

        t.RemoveAllChildren(root);
        Free(secondTop);
        t.TrimExcess();
        t.EarlierSizes.Should().BeEmpty();
    }

    [Fact]
    public void A_wrapping_row_starts_a_new_line_when_the_next_item_does_not_fit()
    {
        var items = Enumerable.Range(0, 5).Select(_ => Box(Fixed(100, 20))).ToArray();
        int row = Box(S(s => s with { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = Align.Start, RowGap = 5, ColumnGap = 10 }), items);
        int root = Box(new Style { AlignItems = Align.Start }, row);
        Layout(root, 320, 400);
        At(items[0]).Should().Be(new Bounds(0, 0, 100, 20));
        At(items[2]).Should().Be(new Bounds(220, 0, 100, 20));
        At(items[3]).Should().Be(new Bounds(0, 25, 100, 20));
        At(items[4]).Should().Be(new Bounds(110, 25, 100, 20));
        At(row).Should().Be(new Bounds(0, 0, 320, 45));
    }

    [Fact]
    public void Each_line_grows_and_justifies_on_its_own()
    {
        var a = Box(new Style { Width = 100, Height = 10, FlexGrow = 1 });
        var b = Box(new Style { Width = 100, Height = 10, FlexGrow = 1 });
        var c = Box(new Style { Width = 100, Height = 10 });
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Width = 250, JustifyContent = Justify.Center }, a, b, c);
        Layout(Box(new Style(), row), 400, 400);
        At(a).Should().Be(new Bounds(0, 0, 125, 10));
        At(b).Should().Be(new Bounds(125, 0, 125, 10));
        At(c).Should().Be(new Bounds(75, 10, 100, 10));
    }

    [Fact]
    public void Lines_stretch_to_fill_the_container_and_stretch_their_items()
    {
        var a = Box(new Style { Width = 60 });
        var b = Box(new Style { Width = 60, Height = 30 });
        var c = Box(new Style { Width = 60 });
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Width = 130, Height = 100 }, a, b, c);
        Layout(Box(new Style(), row), 400, 400);
        At(a).Should().Be(new Bounds(0, 0, 60, 65));
        At(b).Should().Be(new Bounds(60, 0, 60, 30));
        At(c).Should().Be(new Bounds(0, 65, 60, 35));
    }

    [Theory]
    [InlineData(AlignContent.Start, 0, 20)]
    [InlineData(AlignContent.Center, 30, 50)]
    [InlineData(AlignContent.End, 60, 80)]
    [InlineData(AlignContent.SpaceBetween, 0, 80)]
    [InlineData(AlignContent.SpaceAround, 15, 65)]
    public void Align_content_places_the_lines(AlignContent align, float first, float second)
    {
        var a = Box(Fixed(60, 20));
        var b = Box(Fixed(60, 20));
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Width = 100, Height = 100, AlignContent = align }, a, b);
        Layout(Box(new Style(), row), 400, 400);
        At(a).Y.Should().BeApproximately(first, MathF.Pow(10, -3));
        At(b).Y.Should().BeApproximately(second, MathF.Pow(10, -3));
    }

    [Fact]
    public void Wrap_reverse_stacks_lines_upwards()
    {
        var a = Box(Fixed(60, 20));
        var b = Box(Fixed(60, 20));
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.WrapReverse, Width = 100, Height = 100, AlignContent = AlignContent.Start }, a, b);
        Layout(Box(new Style(), row), 400, 400);
        At(a).Y.Should().Be(80);
        At(b).Y.Should().Be(60);
    }

    [Fact]
    public void A_wrapping_column_breaks_at_its_height()
    {
        var items = Enumerable.Range(0, 3).Select(_ => Box(Fixed(40, 50))).ToArray();
        int col = Box(new Style { Wrap = FlexWrap.Wrap, Height = 120, AlignItems = Align.Start, ColumnGap = 8 }, items);
        Layout(Box(new Style { AlignItems = Align.Start }, col), 400, 400);
        At(items[1]).Should().Be(new Bounds(0, 50, 40, 50));
        At(items[2]).Should().Be(new Bounds(48, 0, 40, 50));
        At(col).Width.Should().Be(88);
    }

    /// <summary>Where Chrome puts the same boxes. A share of the room is of the room there is, once, and a ratio is of a size within its limits.</summary>
    [Fact]
    public void Limits_in_percent_and_ratios_agree_with_a_browser()
    {
        var row = new Style { Direction = FlexDirection.Row, AlignItems = Align.Start };
        var column = new Style { Direction = FlexDirection.Column };
        var most = Length.Fraction(0.8f);
        var half = Length.Fraction(0.5f);

        Chrome("a short item keeps its width", row, [Text(2, new Style { MaxWidth = most })], "0,0,65,10");
        Chrome("and stands at the end", row with { JustifyContent = Justify.End }, [Text(2, new Style { MaxWidth = most })], "235,0,65,10");
        Chrome("a long one takes its share", row, [Text(8, new Style { MaxWidth = most })], "0,0,240,20");
        Chrome("two with half each", row, [Text(3, new Style { MaxWidth = half }), Text(6, new Style { MaxWidth = half })], "0,0,100,10", "100,0,150,20");
        Chrome("a box of them", row, [Box(new Style { MaxWidth = most, Direction = FlexDirection.Column }, Text(2), Text(1))], "0,0,65,20");

        Hugs("a row as wide as its item, which takes half of that", row, [Text(3, new Style { MaxWidth = half })], "0,0,100,30", "0,0,50,30");
        Hugs("and one beside it", row, [Text(4, new Style { MaxWidth = half }), Text(1)], "0,0,165,20", "0,0,82.5,20", "82.5,0,30,10");

        int tall;
        Chrome("half of a height that is set", column, [tall = Box(column with { Height = 40 }, Text(32, new Style { MaxHeight = half }))], "0,0,300,40");
        At(_t.FirstChild(tall)).Should().Be(new Bounds(0, 0, 300, 20));
        Chrome("across a row too", row with { AlignItems = Align.Stretch, Height = 100 }, [Box(new Style { Width = 30, MaxHeight = half })], "0,0,30,50");

        foreach (bool grid in new[] { false, true })
        {
            var down = grid ? new Style { Display = Display.Grid, Columns = GridTracks.Of(GridTrack.Fr(1)), AlignContent = AlignContent.Start } : column;
            foreach (bool leaf in new[] { false, true })
            {
                int One(Style s) => leaf ? Text(1, s) : Box(s);
                string of = $"grid {grid}, leaf {leaf}";
                Chrome($"a width of all, at most 200, and a ratio of 1: {of}", down, [One(new Style { Width = Length.Full, MaxWidth = 200, AspectRatio = 1 })], "0,0,200,200");
                Chrome($"a stretched one at most 200, and a ratio of 2: {of}", down, [One(new Style { MaxWidth = 200, AspectRatio = 2 })], "0,0,200,100");
                Chrome($"at least 100 wide: {of}", row, [One(new Style { Width = 50, MinWidth = 100, AspectRatio = 1 })], "0,0,100,100");
                Chrome($"at most 100 tall: {of}", row, [One(new Style { Height = 200, MaxHeight = 100, AspectRatio = 2 })], "0,0,200,100");
                Chrome($"words in a square: {of}", row, [leaf ? Text(4, new Style { MaxWidth = 65, AspectRatio = 1 }) : Box(new Style { MaxWidth = 65, AspectRatio = 1 }, Text(4))], "0,0,65,65");
            }
        }

        void Chrome(string what, Style around, int[] items, params string[] expected)
        {
            around.Width = 300;
            int root = Box(new Style { AlignItems = Align.Start }, Box(around, items));
            Layout(root, 300, 400);
            Landed(what, items, expected);
        }

        void Hugs(string what, Style around, int[] items, params string[] expected)
        {
            int box = Box(around, items);
            Layout(Box(new Style { AlignItems = Align.Start }, box), 300, 400);
            Landed(what, [box, .. items], expected);
        }

        void Landed(string what, int[] nodes, string[] expected) => nodes.Select(At)
            .Select(static b => FormattableString.Invariant($"{b.X:0.##},{b.Y:0.##},{b.Width:0.##},{b.Height:0.##}")).Should().Equal(expected, because: what);
    }

    /// <summary>What Chrome gives the same items in 1,000 px: each is its grow factor, shrink factor and basis, then its smallest and largest size.</summary>
    [Theory]
    [InlineData("1 1 0 >300, 1 1 0", "500, 500")]
    [InlineData("1 1 0 >600, 1 1 0, 1 1 0", "600, 200, 200")]
    [InlineData("1 1 0 <100, 1 1 0", "100, 900")]
    [InlineData("1 1 0 >300, 1 1 0 <200, 1 1 0", "400, 200, 400")]
    [InlineData("0 1 600 >550, 0 1 600", "550, 450")]
    [InlineData("1 1 100 >300, 1 1 100", "500, 500")]
    [InlineData("0.5 1 0", "500")]
    [InlineData("0.25 1 0, 0.25 1 0", "250, 250")]
    [InlineData("1 1 0 <100, 2 1 0 <250, 1 1 0, 1 1 0 >400", "100, 250, 250, 400")]
    [InlineData("0 0.25 800, 0 0.25 800", "650, 650")]
    [InlineData("0 1 800 <500, 0 1 700", "500, 500")]
    [InlineData("0.5 1 0 <100, 0.25 1 0", "100, 250")]
    [InlineData("1 1 800 <200, 1 1 100", "200, 800")]
    [InlineData("0 1 400 >600, 0 1 600", "600, 400")]
    public void Items_share_the_room_again_when_one_reaches_a_limit_as_in_a_browser(string line, string expected)
    {
        foreach (bool row in new[] { true, false })
        {
            var items = line.Split(", ").Select(item => Box(Sized(item.Split(' '), row))).ToArray();
            var around = row ? new Style { Direction = FlexDirection.Row, Width = 1000 } : new Style { Direction = FlexDirection.Column, Height = 1000 };
            Layout(Box(new Style { AlignItems = Align.Start }, Box(around, items)), 2000, 2000);
            string.Join(", ", items.Select(At).Select(b => FormattableString.Invariant($"{(row ? b.Width : b.Height):0.##}"))).Should().Be(expected, because: row ? "in a row" : "in a column");
        }

        static Style Sized(string[] parts, bool row)
        {
            float Number(int i, int from = 0) => float.Parse(parts[i].AsSpan(from), System.Globalization.CultureInfo.InvariantCulture);
            var style = new Style { FlexGrow = Number(0), FlexShrink = Number(1), FlexBasis = Number(2) };
            for (int i = 3; i < parts.Length; i++)
            {
                ref var limit = ref parts[i][0] == '>' ? ref (row ? ref style.MinWidth : ref style.MinHeight) : ref (row ? ref style.MaxWidth : ref style.MaxHeight);
                limit = Number(i, from: 1);
            }

            return style;
        }
    }

    [Fact]
    public void Each_line_of_a_wrapping_row_shares_its_own_room_again()
    {
        var item = new Style { FlexGrow = 1, FlexBasis = 400, Height = 10 };
        int[] items = [Box(item with { MaxWidth = 420 }), Box(item), Box(item with { MinWidth = 500 }), Box(item)];
        Layout(Box(new Style { AlignItems = Align.Start }, Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Width = 1000 }, items)), 2000, 400);
        items.Select(id => At(id).Width).Should().Equal(420, 580, 500, 500);
    }

    /// <summary>Where Chrome puts the same boxes with <c>flex: 1 1 0%</c>, but for the last two: it gives each as much as it holds.</summary>
    [Fact]
    public void A_box_as_long_as_its_content_counts_that_of_an_item_that_takes_a_share()
    {
        var share = new Style { FlexGrow = 1, FlexBasis = 0 };
        var column = new Style { Direction = FlexDirection.Column, Width = 300 };
        var row = new Style { Direction = FlexDirection.Row };
        int Keeps(float w, float h) => Box(new Style { Width = w, Height = h, FlexShrink = 0 });

        Hugs("the rest of a card", column, [Box(share, Keeps(20, 50)), Keeps(300, 60)], "0,0,300,110", "0,0,300,50", "0,50,300,60");
        Hugs("the rest of a row", row, [Box(share, Keeps(80, 10)), Keeps(40, 10)], "0,0,120,10", "0,0,80,10", "80,0,40,10");
        Hugs("a list in a popup of at most 100", column with { MaxHeight = 100 }, [Keeps(300, 30), Box(share with { OverflowY = Overflow.Scroll }, Keeps(20, 200))], "0,0,300,100", "0,0,300,30", "0,30,300,70");
        Hugs("a card of at least 200", column with { MinHeight = 200 }, [Box(share, Keeps(20, 50)), Keeps(300, 60)], "0,0,300,200", "0,0,300,140", "0,140,300,60");
        Hugs("two in a column", column, [Box(share, Keeps(20, 10)), Box(share, Keeps(20, 50))], "0,0,300,60", "0,0,300,30", "0,30,300,30");
        Hugs("two in a row", row, [Box(share, Keeps(10, 10)), Box(share, Keeps(50, 10))], "0,0,60,10", "0,0,30,10", "30,0,30,10");

        void Hugs(string what, Style around, int[] items, params string[] expected)
        {
            int box = Box(around, items);
            Layout(Box(new Style { AlignItems = Align.Start }, box), 400, 400);
            new[] { box }.Concat(items).Select(At)
                .Select(static b => FormattableString.Invariant($"{b.X:0.##},{b.Y:0.##},{b.Width:0.##},{b.Height:0.##}")).Should().Equal(expected, because: what);
        }
    }

    [Fact]
    public void Wrapped_text_items_shrink_to_fit_a_line_before_breaking_it()
    {
        var a = Text(4);
        var b = Text(2);
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Width = 150, AlignItems = Align.Start }, a, b);
        Layout(Box(new Style(), row), 400, 400);
        At(a).Should().Be(new Bounds(0, 0, 135, 10));
        At(b).Should().Be(new Bounds(0, 10, 65, 10));
    }

    [Fact]
    public void An_aspect_ratio_gives_the_size_that_is_not_set()
    {
        var wide = Box(new Style { Width = 160, AspectRatio = 16f / 9 });
        var tall = Box(new Style { Height = 50, AspectRatio = 0.5f });
        int col = Box(new Style { AlignItems = Align.Start }, wide, tall);
        Layout(col, 400, 400);
        At(wide).Should().Be(new Bounds(0, 0, 160, 90));
        At(tall).Should().Be(new Bounds(0, 90, 25, 50));
    }

    [Fact]
    public void A_stretched_item_takes_its_other_size_from_its_ratio()
    {
        var square = Box(new Style { AspectRatio = 1 });
        var thumb = Box(new Style { AspectRatio = 2, FlexShrink = 0 });
        int col = Box(new Style(), square);
        int row = Box(new Style { Direction = FlexDirection.Row, Height = 40 }, thumb);
        Layout(Box(new Style { AlignItems = Align.Start }, Box(new Style { Width = 300 }, col), row), 400, 400);
        At(square).Should().Be(new Bounds(0, 0, 300, 300));
        At(thumb).Should().Be(new Bounds(0, 0, 80, 40));
    }

    [Fact]
    public void With_neither_size_set_the_content_gives_the_width()
    {
        var label = Text(2, new Style { AspectRatio = 1 });
        var box = Box(new Style { AspectRatio = 2, Padding = Edges.All(5) }, Text(1));
        Layout(Box(new Style { AlignItems = Align.Start }, label, box), 400, 400);
        At(label).Should().Be(new Bounds(0, 0, 65, 65));
        At(box).Should().Be(new Bounds(0, 65, 40, 20));
    }

    static Style Grid(GridTracks cols, float gap = 0) => new() { Display = Display.Grid, Columns = cols, RowGap = gap, ColumnGap = gap };

    [Fact]
    public void Equal_columns_share_the_width_and_items_fill_them_row_by_row()
    {
        var cells = Enumerable.Range(0, 5).Select(i => Box(new Style { Height = 10 + i })).ToArray();
        int grid = Box(Grid(GridTracks.Repeat(3, GridTrack.Fr()), gap: 10), cells);
        Layout(Box(new Style(), grid), 320, 400);
        At(cells[0]).Should().Be(new Bounds(0, 0, 100, 10));
        At(cells[1]).Should().Be(new Bounds(110, 0, 100, 11));
        At(cells[2]).Should().Be(new Bounds(220, 0, 100, 12));
        At(cells[3]).Should().Be(new Bounds(0, 22, 100, 13));
        At(grid).Should().Be(new Bounds(0, 0, 320, 36));
    }

    [Fact]
    public void Items_stretch_to_their_row_unless_aligned()
    {
        var tall = Box(new Style { Height = 40 });
        var stretched = Box(new Style());
        var centred = Box(new Style { Width = 20, Height = 10, AlignSelf = Align.Center, JustifySelf = Align.Center });
        int grid = Box(Grid(GridTracks.Repeat(3, GridTrack.Fr())), tall, stretched, centred);
        Layout(Box(new Style(), grid), 300, 400);
        At(stretched).Should().Be(new Bounds(100, 0, 100, 40));
        At(centred).Should().Be(new Bounds(240, 15, 20, 10));
    }

    [Fact]
    public void Px_auto_and_fr_columns_mix()
    {
        var a = Box(new Style());
        var b = Text(3);
        var c = Box(new Style());
        var d = Box(new Style());
        int grid = Box(Grid(GridTracks.Of(GridTrack.Px(50), GridTrack.Auto, GridTrack.Fr(2), GridTrack.Fr(1))), a, b, c, d);
        Layout(Box(new Style(), grid), 400, 400);
        At(a).Should().Be(new Bounds(0, 0, 50, 10));
        At(b).Should().Be(new Bounds(50, 0, 100, 10));
        new BoundsComparer().Equals(At(c), new Bounds(150, 0, 166.667f, 10)).Should().BeTrue();
        new BoundsComparer().Equals(At(d), new Bounds(316.667f, 0, 83.333f, 10)).Should().BeTrue();
    }

    [Fact]
    public void An_auto_column_squeezed_wraps_its_text_to_the_narrowest_it_can()
    {
        var a = Text(4);
        var b = Text(4);
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Auto)), a, b);
        Layout(Box(new Style(), grid), 200, 400);
        At(a).Width.Should().BeApproximately(100, MathF.Pow(10, -3));
        At(b).Should().Be(new Bounds(100, 0, 100, 20));
    }

    [Fact]
    public void Spans_and_explicit_places()
    {
        var wide = Box(new Style { GridColumn = new(0, 2) });
        var placed = Box(new Style { GridColumn = new(3, 1), GridRow = new(2, 1) });
        var tall = Box(new Style { GridRow = new(0, 2) });
        var next = Box(new Style());
        int grid = Box(Grid(GridTracks.Repeat(3, GridTrack.Px(50))) with { AutoRows = GridTrack.Px(20) }, wide, placed, tall, next);
        Layout(Box(new Style(), grid), 400, 400);
        At(wide).Should().Be(new Bounds(0, 0, 100, 20));
        At(placed).Should().Be(new Bounds(100, 20, 50, 20));
        At(tall).Should().Be(new Bounds(0, 20, 50, 40));
        At(next).Should().Be(new Bounds(50, 20, 50, 20));
    }

    [Fact]
    public void A_spanning_item_widens_the_auto_columns_it_crosses()
    {
        var narrow = Box(new Style { Width = 20 });
        var wideSpan = Box(new Style { Width = 100, GridColumn = new(1, 2), GridRow = new(2, 1) });
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Auto)) with { JustifyContent = Justify.Start }, narrow, wideSpan);
        Layout(Box(new Style { AlignItems = Align.Start }, grid), 400, 400);
        At(grid).Width.Should().BeApproximately(100, MathF.Pow(10, -3));
    }

    [Fact]
    public void Fill_makes_as_many_columns_as_fit()
    {
        var cells = Enumerable.Range(0, 7).Select(_ => Box(new Style { Height = 10 })).ToArray();
        int grid = Box(Grid(GridTracks.Fill(100), gap: 10), cells);
        Layout(Box(new Style(), grid), 340, 400);
        At(cells[0]).Width.Should().BeApproximately(106.667f, MathF.Pow(10, -3));
        new BoundsComparer().Equals(At(cells[3]), new Bounds(0, 20, 106.667f, 10)).Should().BeTrue();
        Layout(Box(new Style(), Box(Grid(GridTracks.Fill(100)), Box(new Style()))), 90, 400);
    }

    [Fact]
    public void A_grid_with_no_width_is_as_wide_as_its_content()
    {
        var a = Text(2);
        var b = Box(new Style { Width = 40 });
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Fr(1)), gap: 5), a, b);
        Layout(Box(new Style { AlignItems = Align.Start }, grid), 400, 400);
        At(grid).Should().Be(new Bounds(0, 0, 65 + 5 + 40, 10));
    }

    [Fact]
    public void Fixed_columns_are_placed_by_justify_content_and_rows_by_align_content()
    {
        var a = Box(new Style());
        int grid = Box(Grid(GridTracks.Of(GridTrack.Px(40))) with
        {
            Rows = GridTracks.Of(GridTrack.Px(20)),
            Height = 100,
            JustifyContent = Justify.Center,
            AlignContent = AlignContent.End,
        }, a);
        Layout(Box(new Style(), grid), 200, 400);
        At(a).Should().Be(new Bounds(80, 80, 40, 20));
    }

    [Fact]
    public void Auto_rows_stretch_into_a_taller_grid()
    {
        var a = Box(new Style());
        var b = Box(new Style());
        int grid = Box(Grid(GridTracks.Of(GridTrack.Fr())) with { Height = 100 }, a, b);
        Layout(Box(new Style(), grid), 200, 400);
        At(b).Should().Be(new Bounds(0, 50, 200, 50));
    }

    [Fact]
    public void Percent_columns_and_a_hidden_item()
    {
        var a = Box(new Style());
        var hidden = Box(new Style { Hidden = true });
        var b = Box(new Style());
        int grid = Box(Grid(GridTracks.Of(GridTrack.Fraction(0.25f), GridTrack.Fraction(0.75f))), a, hidden, b);
        Layout(Box(new Style(), grid), 200, 400);
        At(b).Should().Be(new Bounds(50, 0, 150, 0));
    }

    [Fact]
    public void A_scrolling_grid_reports_its_content_size()
    {
        var cells = Enumerable.Range(0, 10).Select(_ => Box(new Style { Height = 30 })).ToArray();
        int grid = Box(Grid(GridTracks.Repeat(2, GridTrack.Fr())) with { Height = 50, OverflowX = Overflow.Hidden, OverflowY = Overflow.Scroll }, cells);
        Layout(Box(new Style(), grid), 200, 400);
        _t.ContentSize(grid).Should().Be(new Size(200, 150));
        At(grid).Should().Be(new Bounds(0, 0, 200, 50));
    }

    [Fact]
    public void Items_span_named_lines()
    {
        var content = Box(new Style { GridColumn = GridPlacement.Area("content") });
        var full = Box(new Style { GridColumn = GridPlacement.Lines("full-start", "full-end") });
        var fromLine = Box(new Style { GridColumn = GridPlacement.Lines("content-end") });
        var unknown = Box(new Style { GridColumn = GridPlacement.Lines("nowhere") });
        int grid = Box(Grid(GridTracks.Named("full-start", 20, "content-start", GridTrack.Fr(1), "content-end", 20, "full-end"))
            with
        { AutoRows = GridTrack.Px(10) }, content, full, fromLine, unknown);
        Layout(Box(new Style(), grid), 200, 400);
        At(content).Should().Be(new Bounds(20, 0, 160, 10));
        At(full).Should().Be(new Bounds(0, 10, 200, 10));
        At(fromLine).Should().Be(new Bounds(180, 20, 20, 10));
        At(unknown).Should().Be(new Bounds(0, 30, 20, 10));
        GridTracks.Named("a", 20, "b", "c", 30).Should().Be(GridTracks.Named("a", 20, "b c", 30));
    }

    [Fact]
    public void Items_go_in_named_areas_which_make_the_grid()
    {
        static Style In(string area, float height = float.NaN) =>
            new() { Height = float.IsNaN(height) ? Length.Auto : height, GridColumn = GridPlacement.Area(area), GridRow = GridPlacement.Area(area) };
        var main = Box(In("main", 30));
        var head = Box(In("head", 10));
        var side = Box(In("side"));
        var foot = Box(In("foot", 10));
        var byLines = Box(new Style { GridColumn = GridPlacement.Lines("main-start", "main-end"), GridRow = GridPlacement.Lines("foot") });
        int grid = Box(new Style { Display = Display.Grid, Columns = GridTracks.Of(60, GridTrack.Fr(1)), Areas = GridAreas.Of("head head", "side main", "foot foot") },
            main, head, side, foot, byLines);
        Layout(Box(new Style(), grid), 300, 400);
        At(head).Should().Be(new Bounds(0, 0, 300, 10));
        At(side).Should().Be(new Bounds(0, 10, 60, 30));
        At(main).Should().Be(new Bounds(60, 10, 240, 30));
        At(foot).Should().Be(new Bounds(0, 40, 300, 10));
        At(byLines).Should().Be(new Bounds(60, 40, 240, 10));
    }

    [Fact]
    public void Areas_are_rectangles_in_rows_of_one_length_and_names_are_words()
    {
        FluentActions.Invoking(() => GridAreas.Of("a a", "a b")).Should().ThrowExactly<ArgumentException>().Which.Message.Should().Contain("rectangle");
        FluentActions.Invoking(() => GridAreas.Of("a a", "b")).Should().ThrowExactly<ArgumentException>().Which.Message.Should().Contain("same number");
        FluentActions.Invoking(() => GridPlacement.Lines("two words")).Should().ThrowExactly<ArgumentException>();
        GridAreas.Of("a  b", "...  b").Should().Be(GridAreas.Of("a b", ". b"));
        GridAreas.Of("a b c", "a . c").Columns.Should().Be(3);
    }

    [Fact]
    public void Dense_placement_fills_the_holes_sparse_placement_leaves()
    {
        int[] Cells(bool dense, out int grid)
        {
            var cells = new[] { 2, 2, 1 }.Select(span => Box(new Style { Height = 10, GridColumn = new(0, (short)span) })).ToArray();
            grid = Box(Grid(GridTracks.Repeat(3, GridTrack.Px(50))) with { AutoFlow = dense ? GridAutoFlow.RowDense : GridAutoFlow.Row }, cells);
            return cells;
        }
        var sparse = Cells(dense: false, out int a);
        var dense = Cells(dense: true, out int b);
        Layout(Box(new Style { AlignItems = Align.Start }, a, b), 400, 400);
        At(sparse[1]).Should().Be(new Bounds(0, 10, 100, 10));
        At(sparse[2]).Should().Be(new Bounds(100, 10, 50, 10));
        At(dense[2]).Should().Be(new Bounds(100, 0, 50, 10));
    }

    [Fact]
    public void Dense_placement_matches_a_search_from_the_top_for_every_card()
    {
        var random = new Random(7);
        for (int round = 0; round < 20; round++)
        {
            const int cols = 5;
            var spec = Enumerable.Range(0, 40).Select(_ => (
                Col: random.Next(8) == 0 ? random.Next(cols - 1) : -1,
                ColSpan: 1 + random.Next(3),
                RowSpan: random.Next(4) == 0 ? 2 : 1)).Select(c => c with { ColSpan = Math.Min(c.ColSpan, cols - Math.Max(0, c.Col)) }).ToArray();
            var cards = spec.Select(c => Box(new Style { GridColumn = new((short)(c.Col + 1), (short)c.ColSpan), GridRow = new(0, (short)c.RowSpan) })).ToArray();
            int grid = Box(Grid(GridTracks.Repeat(cols, GridTrack.Px(10))) with { AutoRows = GridTrack.Px(10), AutoFlow = GridAutoFlow.RowDense }, cards);
            Layout(Box(new Style { AlignItems = Align.Start }, grid), 400, 4000);

            var taken = new HashSet<(int, int)>();
            bool Free(int r, int c, int rs, int cs)
            {
                if (c + cs > cols)
                {
                    return false;
                }

                for (int y = r; y < r + rs; y++)
                {
                    for (int x = c; x < c + cs; x++)
                    {
                        if (taken.Contains((y, x)))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }
            for (int i = 0; i < spec.Length; i++)
            {
                var (col, cs, rs) = spec[i];
                int row = 0, at = Math.Max(col, 0);
                while (true)
                {
                    if (col >= 0) { if (Free(row, col, rs, cs)) { break; } row++; continue; }
                    if (Free(row, at, rs, cs))
                    {
                        break;
                    }

                    if (++at + cs > cols) { at = 0; row++; }
                }
                for (int y = row; y < row + rs; y++)
                {
                    for (int x = at; x < at + cs; x++)
                    {
                        taken.Add((y, x));
                    }
                }

                At(cards[i]).Should().Be(new Bounds(at * 10, row * 10, cs * 10, rs * 10));
            }
        }
    }

    static Style SubgridRow() => new() { Display = Display.Grid, Columns = GridTracks.Subgrid, GridColumn = new(0, 2) };

    [Fact]
    public void A_subgrid_lines_its_items_up_with_its_parents_columns_and_sizes_them()
    {
        var shortLabel = Text(1);
        var shortValue = Box(new Style { Height = 10 });
        var longLabel = Text(3);
        var longValue = Box(new Style { Height = 10 });
        int a = Box(SubgridRow(), shortLabel, shortValue);
        int b = Box(SubgridRow(), longLabel, longValue);
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Fr(1)), gap: 10), a, b);
        Layout(Box(new Style(), grid), 300, 400);
        At(a).Should().Be(new Bounds(0, 0, 300, 10));
        At(shortLabel).Should().Be(new Bounds(0, 0, 100, 10));
        At(shortValue).Should().Be(new Bounds(110, 0, 190, 10));
        At(longValue).Should().Be(new Bounds(110, 0, 190, 10));
        At(b).Should().Be(new Bounds(0, 20, 300, 10));
    }

    [Fact]
    public void Subgrids_nest()
    {
        var label = Text(5);
        var value = Box(new Style { Height = 10 });
        int inner = Box(SubgridRow(), label, value);
        int outer = Box(SubgridRow(), inner);
        var below = Box(new Style { Height = 5 });
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Fr(1))), outer, below);
        Layout(Box(new Style(), grid), 400, 400);
        At(below).Width.Should().BeApproximately(170, MathF.Pow(10, -3));
        At(value).Should().Be(new Bounds(170, 0, 230, 10));
    }

    [Fact]
    public void Cards_that_share_their_rows_line_their_parts_up_and_their_padding_pushes_them_in()
    {
        static Style Card() => new() { Display = Display.Grid, Rows = GridTracks.Subgrid, GridRow = new(0, 3), Padding = Edges.All(5) };
        var title1 = Text(1);
        var body1 = Text(4);
        var foot1 = Box(new Style { Height = 10 });
        var title2 = Text(6);
        var body2 = Text(1);
        var foot2 = Box(new Style { Height = 10 });
        int c1 = Box(Card(), title1, body1, foot1);
        int c2 = Box(Card(), title2, body2, foot2);
        int grid = Box(Grid(GridTracks.Repeat(2, GridTrack.Px(80))), c1, c2);
        Layout(Box(new Style { AlignItems = Align.Start }, grid), 400, 400);
        At(c1).Should().Be(new Bounds(0, 0, 80, 70));
        At(c2).Should().Be(new Bounds(80, 0, 80, 70));
        At(title2).Should().Be(new Bounds(5, 5, 70, 30));
        At(body1).Should().Be(new Bounds(5, 35, 70, 20));
        At(body2).Should().Be(new Bounds(5, 35, 70, 20));
        At(foot1).Should().Be(new Bounds(5, 55, 70, 10));
    }

    sealed class BoundsComparer : IEqualityComparer<Bounds>
    {
        public bool Equals(Bounds a, Bounds b) =>
            MathF.Abs(a.X - b.X) < 0.01f && MathF.Abs(a.Y - b.Y) < 0.01f && MathF.Abs(a.Width - b.Width) < 0.01f && MathF.Abs(a.Height - b.Height) < 0.01f;
        public int GetHashCode(Bounds b) => 0;
    }
}
