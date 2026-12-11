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
        foreach (int c in children) _t.AppendChild(id, c);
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

    // ---------------------------------------------------------------- nesting

    /// <summary>Counts its measures, and refuses past a limit, so a layout doing far too much fails rather than runs on.</summary>
    sealed class Counting(ILeafMeasure inner, int limit) : ILeafMeasure
    {
        public int Calls;
        public Size Measure(LayoutTree tree, int node, int payload, float availableWidth)
        {
            if (++Calls > limit) throw new InvalidOperationException($"more than {limit} measures");
            return inner.Measure(tree, node, payload, availableWidth);
        }
    }

    [Theory]
    [InlineData("row")]
    [InlineData("column")]
    [InlineData("row column")]
    [InlineData("row column column")]
    public void Boxes_sized_by_what_they_hold_lay_out_in_one_pass_however_deeply_nested(string turns)
    {
        // A box asks the one it holds for its size under a few constraints a pass (its basis, its cross size at that
        // basis), each again under the few it is asked under itself. Answered from one cache entry, each answer put
        // out the others, so the box held worked its subtree out again for each: the work doubled at every level.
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
            // Laid out again from scratch after a change at the bottom: no answer kept from before it.
            t.SetLeaf(leaf, 3);
            t.MarkDirty(leaf);
            FlexLayout.Compute(t, root, new Size(400, 400));
            return t.Box(leaf).Local;
        }
        var one = Leaf(1, out int shallow);
        var ten = Leaf(10, out int some);
        var deep = Leaf(100, out int measures);
        Assert.Equal(one.Size, deep.Size);             // the same box at any depth, inside its boxes' padding
        Assert.Equal(ten.Size, deep.Size);
        Assert.Equal(new Size(3 * 35 - 5, 10), deep.Size);   // the three words now, on one line
        // The leaf measured a few times however deep, not once per path to it: the boxes keep the few answers they
        // are asked for, so each is worked out a few times a pass; the leaf keeps one, so it is measured for each.
        Assert.Equal(some, measures);
        Assert.InRange(measures, shallow, 20);
        // The count of earlier results is in the record's padding: the record every walk reads stays 92 bytes.
        Assert.Equal(92, System.Runtime.CompilerServices.Unsafe.SizeOf<LayoutTree.Record>());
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
        // What each box of a chain keeps besides its latest answer, from its top down.
        List<(LayoutTree.CacheKey, float, float)> Kept(int top)
        {
            var kept = new List<(LayoutTree.CacheKey, float, float)>();
            for (int n = top; t.FirstChild(n) != 0; n = t.FirstChild(n))
            {
                ref readonly var r = ref t.Nodes[n];
                for (int i = r.Earlier, e = r.Payload - 1; i > 0; i--, e = t.EarlierSizes[e].Next)
                    kept.Add((t.EarlierSizes[e].Key, t.EarlierSizes[e].W, t.EarlierSizes[e].H));
            }
            return kept;
        }
        Chain(5);
        int second = Chain(2);
        FlexLayout.Compute(t, root, new Size(400, 400));
        int firstTop = t.FirstChild(root), secondTop = t.NextSibling(firstTop);
        var kept = Kept(secondTop);
        Assert.NotEmpty(kept);
        int pool = t.EarlierSizes.Length;

        // The first chain freed: its entries go back to the pool, and trimming moves the second's to the front of
        // a smaller one, each box's still its own.
        t.RemoveAllChildren(root);
        t.AppendChild(root, secondTop);
        Free(firstTop);
        t.TrimExcess();
        Assert.True(t.EarlierSizes.Length < pool);
        Assert.Equal(kept, Kept(secondTop));

        // Changed at the bottom, the chain is worked out again and lands where a fresh tree puts it.
        t.SetLeaf(second, 5);
        t.MarkDirty(second);
        FlexLayout.Compute(t, root, new Size(400, 400));
        Assert.Equal(new Size(5 * 35 - 5, 10), t.Box(second).Local.Size);

        // Every box but the root freed: trimming leaves no pool at all.
        t.RemoveAllChildren(root);
        Free(secondTop);
        t.TrimExcess();
        Assert.Empty(t.EarlierSizes);
    }

    // ---------------------------------------------------------------- flex wrap

    [Fact]
    public void A_wrapping_row_starts_a_new_line_when_the_next_item_does_not_fit()
    {
        var items = Enumerable.Range(0, 5).Select(_ => Box(Fixed(100, 20))).ToArray();
        int row = Box(S(s => s with { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = Align.Start, RowGap = 5, ColumnGap = 10 }), items);
        int root = Box(new Style { AlignItems = Align.Start }, row);
        Layout(root, 320, 400);
        // 100 + 10 + 100 + 10 + 100 = 320 fits exactly; the fourth goes to the next line.
        Assert.Equal(new Bounds(0, 0, 100, 20), At(items[0]));
        Assert.Equal(new Bounds(220, 0, 100, 20), At(items[2]));
        Assert.Equal(new Bounds(0, 25, 100, 20), At(items[3]));
        Assert.Equal(new Bounds(110, 25, 100, 20), At(items[4]));
        Assert.Equal(new Bounds(0, 0, 320, 45), At(row));   // as wide as its longest line, two lines and a gap tall
    }

    [Fact]
    public void Each_line_grows_and_justifies_on_its_own()
    {
        var a = Box(new Style { Width = 100, Height = 10, FlexGrow = 1 });
        var b = Box(new Style { Width = 100, Height = 10, FlexGrow = 1 });
        var c = Box(new Style { Width = 100, Height = 10 });
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Width = 250, JustifyContent = Justify.Center }, a, b, c);
        Layout(Box(new Style(), row), 400, 400);
        Assert.Equal(new Bounds(0, 0, 125, 10), At(a));   // the first line's 50 px shared by both
        Assert.Equal(new Bounds(125, 0, 125, 10), At(b));
        Assert.Equal(new Bounds(75, 10, 100, 10), At(c));  // alone on its line, centred
    }

    [Fact]
    public void Lines_stretch_to_fill_the_container_and_stretch_their_items()
    {
        var a = Box(new Style { Width = 60 });
        var b = Box(new Style { Width = 60, Height = 30 });
        var c = Box(new Style { Width = 60 });
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Width = 130, Height = 100 }, a, b, c);
        Layout(Box(new Style(), row), 400, 400);
        // Lines of 30 and 0 share the 70 px spare: 65 and 35.
        Assert.Equal(new Bounds(0, 0, 60, 65), At(a));
        Assert.Equal(new Bounds(60, 0, 60, 30), At(b));
        Assert.Equal(new Bounds(0, 65, 60, 35), At(c));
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
        Assert.Equal(first, At(a).Y, 3);
        Assert.Equal(second, At(b).Y, 3);
    }

    [Fact]
    public void Wrap_reverse_stacks_lines_upwards()
    {
        var a = Box(Fixed(60, 20));
        var b = Box(Fixed(60, 20));
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.WrapReverse, Width = 100, Height = 100, AlignContent = AlignContent.Start }, a, b);
        Layout(Box(new Style(), row), 400, 400);
        Assert.Equal(80, At(a).Y);
        Assert.Equal(60, At(b).Y);
    }

    [Fact]
    public void A_wrapping_column_breaks_at_its_height()
    {
        var items = Enumerable.Range(0, 3).Select(_ => Box(Fixed(40, 50))).ToArray();
        int col = Box(new Style { Wrap = FlexWrap.Wrap, Height = 120, AlignItems = Align.Start, ColumnGap = 8 }, items);
        Layout(Box(new Style { AlignItems = Align.Start }, col), 400, 400);
        Assert.Equal(new Bounds(0, 50, 40, 50), At(items[1]));
        Assert.Equal(new Bounds(48, 0, 40, 50), At(items[2]));
        Assert.Equal(88, At(col).Width);
    }

    [Fact]
    public void Wrapped_text_items_shrink_to_fit_a_line_before_breaking_it()
    {
        // A 4-word item (135 px) and a 2-word item (65 px) in 150 px: the second starts the next line.
        var a = Text(4);
        var b = Text(2);
        int row = Box(new Style { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Width = 150, AlignItems = Align.Start }, a, b);
        Layout(Box(new Style(), row), 400, 400);
        Assert.Equal(new Bounds(0, 0, 135, 10), At(a));
        Assert.Equal(new Bounds(0, 10, 65, 10), At(b));
    }

    // ---------------------------------------------------------------- aspect ratio

    [Fact]
    public void An_aspect_ratio_gives_the_size_that_is_not_set()
    {
        var wide = Box(new Style { Width = 160, AspectRatio = 16f / 9 });
        var tall = Box(new Style { Height = 50, AspectRatio = 0.5f });
        int col = Box(new Style { AlignItems = Align.Start }, wide, tall);
        Layout(col, 400, 400);
        Assert.Equal(new Bounds(0, 0, 160, 90), At(wide));
        Assert.Equal(new Bounds(0, 90, 25, 50), At(tall));
    }

    [Fact]
    public void A_stretched_item_takes_its_other_size_from_its_ratio()
    {
        var square = Box(new Style { AspectRatio = 1 });                  // stretched across a 300 px column
        var thumb = Box(new Style { AspectRatio = 2, FlexShrink = 0 });    // stretched down a 40 px row
        int col = Box(new Style(), square);
        int row = Box(new Style { Direction = FlexDirection.Row, Height = 40 }, thumb);
        Layout(Box(new Style { AlignItems = Align.Start }, Box(new Style { Width = 300 }, col), row), 400, 400);
        Assert.Equal(new Bounds(0, 0, 300, 300), At(square));
        Assert.Equal(new Bounds(0, 0, 80, 40), At(thumb));
    }

    [Fact]
    public void With_neither_size_set_the_content_gives_the_width()
    {
        var label = Text(2, new Style { AspectRatio = 1 });   // 65 px of text
        var box = Box(new Style { AspectRatio = 2, Padding = Edges.All(5) }, Text(1));   // 30 px + padding
        Layout(Box(new Style { AlignItems = Align.Start }, label, box), 400, 400);
        Assert.Equal(new Bounds(0, 0, 65, 65), At(label));
        Assert.Equal(new Bounds(0, 65, 40, 20), At(box));
    }

    // ---------------------------------------------------------------- grid

    static Style Grid(GridTracks cols, float gap = 0) => new() { Display = Display.Grid, Columns = cols, RowGap = gap, ColumnGap = gap };

    [Fact]
    public void Equal_columns_share_the_width_and_items_fill_them_row_by_row()
    {
        var cells = Enumerable.Range(0, 5).Select(i => Box(new Style { Height = 10 + i })).ToArray();
        int grid = Box(Grid(GridTracks.Repeat(3, GridTrack.Fr()), gap: 10), cells);
        Layout(Box(new Style(), grid), 320, 400);
        Assert.Equal(new Bounds(0, 0, 100, 10), At(cells[0]));
        Assert.Equal(new Bounds(110, 0, 100, 11), At(cells[1]));
        Assert.Equal(new Bounds(220, 0, 100, 12), At(cells[2]));
        // The first row is as tall as its tallest item; the second starts after it and the gap.
        Assert.Equal(new Bounds(0, 22, 100, 13), At(cells[3]));
        Assert.Equal(new Bounds(0, 0, 320, 36), At(grid));
    }

    [Fact]
    public void Items_stretch_to_their_row_unless_aligned()
    {
        var tall = Box(new Style { Height = 40 });
        var stretched = Box(new Style());
        var centred = Box(new Style { Width = 20, Height = 10, AlignSelf = Align.Center, JustifySelf = Align.Center });
        int grid = Box(Grid(GridTracks.Repeat(3, GridTrack.Fr())), tall, stretched, centred);
        Layout(Box(new Style(), grid), 300, 400);
        Assert.Equal(new Bounds(100, 0, 100, 40), At(stretched));
        Assert.Equal(new Bounds(240, 15, 20, 10), At(centred));
    }

    [Fact]
    public void Px_auto_and_fr_columns_mix()
    {
        // 50 px, an auto column as wide as its widest item (3 words: 100 px), and 2fr : 1fr of the rest.
        var a = Box(new Style());
        var b = Text(3);
        var c = Box(new Style());
        var d = Box(new Style());
        int grid = Box(Grid(GridTracks.Of(GridTrack.Px(50), GridTrack.Auto, GridTrack.Fr(2), GridTrack.Fr(1))), a, b, c, d);
        Layout(Box(new Style(), grid), 400, 400);
        Assert.Equal(new Bounds(0, 0, 50, 10), At(a));
        Assert.Equal(new Bounds(50, 0, 100, 10), At(b));
        Assert.Equal(new Bounds(150, 0, 166.667f, 10), At(c), new BoundsComparer());
        Assert.Equal(new Bounds(316.667f, 0, 83.333f, 10), At(d), new BoundsComparer());
    }

    [Fact]
    public void An_auto_column_squeezed_wraps_its_text_to_the_narrowest_it_can()
    {
        // Two auto columns of 4-word texts (135 px each) in 200 px: each gets at least its longest word
        // (30 px), and the rest is shared equally up to their natural widths.
        var a = Text(4);
        var b = Text(4);
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Auto)), a, b);
        Layout(Box(new Style(), grid), 200, 400);
        Assert.Equal(100, At(a).Width, 3);
        Assert.Equal(new Bounds(100, 0, 100, 20), At(b));   // 3 words a line, 2 lines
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
        Assert.Equal(new Bounds(0, 0, 100, 20), At(wide));
        Assert.Equal(new Bounds(100, 20, 50, 20), At(placed));      // placed first, where it says
        Assert.Equal(new Bounds(0, 20, 50, 40), At(tall));          // the third column's second row is taken
        Assert.Equal(new Bounds(50, 20, 50, 20), At(next));         // the next free cell after the cursor
    }

    [Fact]
    public void A_spanning_item_widens_the_auto_columns_it_crosses()
    {
        var narrow = Box(new Style { Width = 20 });
        var wideSpan = Box(new Style { Width = 100, GridColumn = new(1, 2), GridRow = new(2, 1) });
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Auto)) with { JustifyContent = Justify.Start }, narrow, wideSpan);
        Layout(Box(new Style { AlignItems = Align.Start }, grid), 400, 400);
        Assert.Equal(100, At(grid).Width, 3);
    }

    [Fact]
    public void Fill_makes_as_many_columns_as_fit()
    {
        var cells = Enumerable.Range(0, 7).Select(_ => Box(new Style { Height = 10 })).ToArray();
        int grid = Box(Grid(GridTracks.Fill(100), gap: 10), cells);
        Layout(Box(new Style(), grid), 340, 400);
        // (340 + 10) / 110 = 3 columns of (340 - 20) / 3.
        Assert.Equal(106.667f, At(cells[0]).Width, 3);
        Assert.Equal(new Bounds(0, 20, 106.667f, 10), At(cells[3]), new BoundsComparer());
        Layout(Box(new Style(), Box(Grid(GridTracks.Fill(100)), Box(new Style()))), 90, 400);   // never fewer than one
    }

    [Fact]
    public void A_grid_with_no_width_is_as_wide_as_its_content()
    {
        var a = Text(2);
        var b = Box(new Style { Width = 40 });
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Fr(1)), gap: 5), a, b);
        Layout(Box(new Style { AlignItems = Align.Start }, grid), 400, 400);
        Assert.Equal(new Bounds(0, 0, 65 + 5 + 40, 10), At(grid));
    }

    [Fact]
    public void Fixed_columns_are_placed_by_justify_content_and_rows_by_align_content()
    {
        var a = Box(new Style());
        int grid = Box(Grid(GridTracks.Of(GridTrack.Px(40))) with
        {
            Rows = GridTracks.Of(GridTrack.Px(20)), Height = 100, JustifyContent = Justify.Center, AlignContent = AlignContent.End,
        }, a);
        Layout(Box(new Style(), grid), 200, 400);
        Assert.Equal(new Bounds(80, 80, 40, 20), At(a));
    }

    [Fact]
    public void Auto_rows_stretch_into_a_taller_grid()
    {
        var a = Box(new Style());
        var b = Box(new Style());
        int grid = Box(Grid(GridTracks.Of(GridTrack.Fr())) with { Height = 100 }, a, b);
        Layout(Box(new Style(), grid), 200, 400);
        Assert.Equal(new Bounds(0, 50, 200, 50), At(b));
    }

    [Fact]
    public void Percent_columns_and_a_hidden_item()
    {
        var a = Box(new Style());
        var hidden = Box(new Style { Hidden = true });
        var b = Box(new Style());
        int grid = Box(Grid(GridTracks.Of(GridTrack.Percent(0.25f), GridTrack.Percent(0.75f))), a, hidden, b);
        Layout(Box(new Style(), grid), 200, 400);
        Assert.Equal(new Bounds(50, 0, 150, 0), At(b));
    }

    [Fact]
    public void A_scrolling_grid_reports_its_content_size()
    {
        var cells = Enumerable.Range(0, 10).Select(_ => Box(new Style { Height = 30 })).ToArray();
        int grid = Box(Grid(GridTracks.Repeat(2, GridTrack.Fr())) with { Height = 50, OverflowX = Overflow.Hidden, OverflowY = Overflow.Scroll }, cells);
        Layout(Box(new Style(), grid), 200, 400);
        Assert.Equal(new Size(200, 150), _t.ContentSize(grid));
        Assert.Equal(new Bounds(0, 0, 200, 50), At(grid));
    }

    // ---------------------------------------------------------------- grid: names, dense, subgrid

    [Fact]
    public void Items_span_named_lines()
    {
        var content = Box(new Style { GridColumn = GridPlacement.Area("content") });             // content-start to content-end
        var full = Box(new Style { GridColumn = GridPlacement.Lines("full-start", "full-end") });
        var fromLine = Box(new Style { GridColumn = GridPlacement.Lines("content-end") });       // a track on from the line
        var unknown = Box(new Style { GridColumn = GridPlacement.Lines("nowhere") });            // no such line: placed automatically
        int grid = Box(Grid(GridTracks.Named("full-start", 20, "content-start", GridTrack.Fr(1), "content-end", 20, "full-end"))
            with { AutoRows = GridTrack.Px(10) }, content, full, fromLine, unknown);
        Layout(Box(new Style(), grid), 200, 400);
        Assert.Equal(new Bounds(20, 0, 160, 10), At(content));
        Assert.Equal(new Bounds(0, 10, 200, 10), At(full));
        Assert.Equal(new Bounds(180, 20, 20, 10), At(fromLine));
        Assert.Equal(new Bounds(0, 30, 20, 10), At(unknown));
        Assert.Equal(GridTracks.Named("a", 20, "b c", 30), GridTracks.Named("a", 20, "b", "c", 30));   // one line, two names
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
        Assert.Equal(new Bounds(0, 0, 300, 10), At(head));
        Assert.Equal(new Bounds(0, 10, 60, 30), At(side));
        Assert.Equal(new Bounds(60, 10, 240, 30), At(main));
        Assert.Equal(new Bounds(0, 40, 300, 10), At(foot));
        Assert.Equal(new Bounds(60, 40, 240, 10), At(byLines));   // an area's edges are named lines too
    }

    [Fact]
    public void Areas_are_rectangles_in_rows_of_one_length_and_names_are_words()
    {
        Assert.Contains("rectangle", Assert.Throws<ArgumentException>(() => GridAreas.Of("a a", "a b")).Message);
        Assert.Contains("same number", Assert.Throws<ArgumentException>(() => GridAreas.Of("a a", "b")).Message);
        Assert.Throws<ArgumentException>(() => GridPlacement.Lines("two words"));
        Assert.Equal(GridAreas.Of("a b", ". b"), GridAreas.Of("a  b", "...  b"));
        Assert.Equal(3, GridAreas.Of("a b c", "a . c").Columns);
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
        Assert.Equal(new Bounds(0, 10, 100, 10), At(sparse[1]));   // no room beside the first: the next row
        Assert.Equal(new Bounds(100, 10, 50, 10), At(sparse[2]));  // after the one before it
        Assert.Equal(new Bounds(100, 0, 50, 10), At(dense[2]));    // the hole beside the first
    }

    [Fact]
    public void Dense_placement_matches_a_search_from_the_top_for_every_card()
    {
        // The layout starts each search where the last one of that width ended; a plain search from the top
        // for every card must find the same cells.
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
                if (c + cs > cols) return false;
                for (int y = r; y < r + rs; y++)
                    for (int x = c; x < c + cs; x++)
                        if (taken.Contains((y, x))) return false;
                return true;
            }
            for (int i = 0; i < spec.Length; i++)
            {
                var (col, cs, rs) = spec[i];
                int row = 0, at = Math.Max(col, 0);
                while (true)
                {
                    if (col >= 0) { if (Free(row, col, rs, cs)) break; row++; continue; }
                    if (Free(row, at, rs, cs)) break;
                    if (++at + cs > cols) { at = 0; row++; }
                }
                for (int y = row; y < row + rs; y++)
                    for (int x = at; x < at + cs; x++) taken.Add((y, x));
                Assert.Equal(new Bounds(at * 10, row * 10, cs * 10, rs * 10), At(cards[i]));
            }
        }
    }

    static Style SubgridRow() => new() { Display = Display.Grid, Columns = GridTracks.Subgrid, GridColumn = new(0, 2) };

    [Fact]
    public void A_subgrid_lines_its_items_up_with_its_parents_columns_and_sizes_them()
    {
        // Rows of a label and a value, each row a subgrid across both columns: the labels' column is as wide as
        // the widest label in any row, and the parent's gap applies.
        var shortLabel = Text(1);
        var shortValue = Box(new Style { Height = 10 });
        var longLabel = Text(3);
        var longValue = Box(new Style { Height = 10 });
        int a = Box(SubgridRow(), shortLabel, shortValue);
        int b = Box(SubgridRow(), longLabel, longValue);
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Fr(1)), gap: 10), a, b);
        Layout(Box(new Style(), grid), 300, 400);
        Assert.Equal(new Bounds(0, 0, 300, 10), At(a));
        Assert.Equal(new Bounds(0, 0, 100, 10), At(shortLabel));
        Assert.Equal(new Bounds(110, 0, 190, 10), At(shortValue));
        Assert.Equal(new Bounds(110, 0, 190, 10), At(longValue));
        Assert.Equal(new Bounds(0, 20, 300, 10), At(b));
    }

    [Fact]
    public void Subgrids_nest()
    {
        var label = Text(5);   // 170 px
        var value = Box(new Style { Height = 10 });
        int inner = Box(SubgridRow(), label, value);
        int outer = Box(SubgridRow(), inner);
        var below = Box(new Style { Height = 5 });
        int grid = Box(Grid(GridTracks.Of(GridTrack.Auto, GridTrack.Fr(1))), outer, below);
        Layout(Box(new Style(), grid), 400, 400);
        Assert.Equal(170, At(below).Width, 3);   // the first column fits a label two subgrids down
        Assert.Equal(new Bounds(170, 0, 230, 10), At(value));
    }

    [Fact]
    public void Cards_that_share_their_rows_line_their_parts_up_and_their_padding_pushes_them_in()
    {
        // Two cards, each a title, a body and a footer in three rows shared with the grid, padded by 5: the
        // bodies start together, below the taller title.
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
        // 70 px inside the padding: 2 words a line. Rows: the 30 px title and its 5 px of padding, 20, then 10 and 5.
        Assert.Equal(new Bounds(0, 0, 80, 70), At(c1));
        Assert.Equal(new Bounds(80, 0, 80, 70), At(c2));
        Assert.Equal(new Bounds(5, 5, 70, 30), At(title2));
        Assert.Equal(new Bounds(5, 35, 70, 20), At(body1));
        Assert.Equal(new Bounds(5, 35, 70, 20), At(body2));
        Assert.Equal(new Bounds(5, 55, 70, 10), At(foot1));
    }

    sealed class BoundsComparer : IEqualityComparer<Bounds>
    {
        public bool Equals(Bounds a, Bounds b) =>
            MathF.Abs(a.X - b.X) < 0.01f && MathF.Abs(a.Y - b.Y) < 0.01f && MathF.Abs(a.Width - b.Width) < 0.01f && MathF.Abs(a.Height - b.Height) < 0.01f;
        public int GetHashCode(Bounds b) => 0;
    }
}
