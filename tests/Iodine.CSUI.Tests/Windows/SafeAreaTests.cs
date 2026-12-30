using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What a phone's bars and on-screen keyboard cover of a window: the root and the nodes that keep clear of it, what else is
/// added to their padding, the popups placed inside it, and the views that scroll a caret out from under a keyboard.
/// </summary>
public class SafeAreaTests
{
    static readonly Size Phone = new(402, 874);
    static readonly WindowInsets Bars = new(new Edges(62, 0, 34, 0), 0), Sideways = new(new Edges(0, 59, 21, 59), 0);
    const float KeyboardUp = 336, Clear = 874 - KeyboardUp;

    static TestWindow PhoneWindow(Func<Node> app, WindowInsets? insets = null) => new TestWindow(app, Phone).SetInsets(insets ?? Bars);

    static TestWindow Keyboard(TestWindow w, float height = KeyboardUp) => w.SetInsets(w.Insets with { Keyboard = height });

    static Bounds At(Node n) => n.WindowBounds().Box;

    static Edges Padding(Node n) => n.Style.Padding;

    static Node Rows(int count, float height = 50)
    {
        var rows = Div().FlexCol().FlexNone();
        for (int i = 0; i < count; i++)
        {
            rows.Child(Div().H(height).FlexNone());
        }

        return rows;
    }

    [Fact]
    public void The_clear_area_is_what_the_bars_and_the_keyboard_leave()
    {
        Bars.ClearArea(Phone).Should().Be(new Bounds(0, 62, 402, 778));
        (Bars with { Keyboard = 336 }).ClearArea(Phone).Should().Be(new Bounds(0, 62, 402, 476), "the keyboard covers the home indicator's place, and isn't added to it");
        (Bars with { Keyboard = 20 }).ClearArea(Phone).Should().Be(new Bounds(0, 62, 402, 778));
        new WindowInsets(Edges.All(500), 0).ClearArea(Phone).Size.Should().Be(new Size(0, 0));
        default(WindowInsets).ClearArea(Phone).Should().Be(new Bounds(0, 0, 402, 874));
    }

    [Fact]
    public void The_root_covers_the_window_and_its_content_is_clear() => TestWindow.Run(() =>
    {
        Node content = default;
        using var w = PhoneWindow(() => Div().SizeFull().Child(content = Div().SizeFull()));
        At(w.Window.Root).Should().Be(new Bounds(0, 0, 402, 874), "its background goes under the bars");
        At(content).Should().Be(new Bounds(0, 62, 402, 778));

        Keyboard(w);
        At(w.Window.Root).Should().Be(new Bounds(0, 0, 402, 874));
        At(content).Should().Be(new Bounds(0, 62, 402, Clear - 62));

        w.Resize(new Size(874, 402)).SetInsets(Sideways);
        At(content).Should().Be(new Bounds(59, 0, 874 - 118, 402 - 21));

        w.SetInsets(default);
        At(content).Should().Be(new Bounds(0, 0, 874, 402));
        w.Window.Draw().Should().BeFalse("nothing is left to do");
    });

    /// <summary>What an iPhone Duo's outer screen says: round corners the safe area leaves to the content.</summary>
    static readonly WindowInsets Outer = new(new Edges(0, 84, 34, 0), 0)
    {
        RowCorners = new Edges(0, 84, 34, 2),
        ColumnCorners = new Edges(17, 84, 34, 0),
    };

    [Fact]
    public void Corners_are_cleared_the_way_a_node_says() => TestWindow.Run(() =>
    {
        Node content = default, row = default, column = default, edge = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(content = Div().SizeFull(),
            row = Div().Absolute().SafeArea(SafeAreaEdges.Top | SafeAreaEdges.Horizontal | SafeAreaEdges.RowCorners),
            column = Div().Absolute().SafeArea(SafeAreaEdges.Vertical | SafeAreaEdges.ColumnCorners),
            edge = Div().Absolute().SafeArea(SafeAreaEdges.Right | SafeAreaEdges.RowCorners)), new Size(466, 678)).SetInsets(Outer);
        At(content).Should().Be(new Bounds(0, 17, 466 - 84, 678 - 17 - 34), "the root begins under the round corner");
        Padding(row).Should().Be(new Edges(0, 84, 0, 2));
        Padding(column).Should().Be(new Edges(17, 0, 34, 0));
        Padding(edge).Should().Be(new Edges(0, 84, 0, 0), "it says nothing of the left");

        w.SetInsets(new WindowInsets(Outer.SafeArea, 0));
        Padding(row).Should().Be(new Edges(0, 84, 0, 0), "a system that says nothing of corners leaves the safe area");
        At(content).Y.Should().Be(0);
    });

    [Fact]
    public void The_fold_parts_the_clear_area()
    {
        var size = new Size(700, 900);
        var bars = new WindowInsets(new Edges(40, 0, 30, 0), 0);
        bars.ClearAreaBeside(size, new Point(350, 800)).Should().Be(bars.ClearArea(size), "there is no fold");

        var across = bars with { Fold = new Bounds(0, 430, 700, 40) };
        across.ClearAreaBeside(size, new Point(350, 100)).Should().Be(new Bounds(0, 40, 700, 390));
        across.ClearAreaBeside(size, new Point(350, 700)).Should().Be(new Bounds(0, 470, 700, 400));
        (across with { Keyboard = 500 }).ClearAreaBeside(size, new Point(350, 700)).Should().Be(new Bounds(0, 40, 700, 360), "the keyboard has all of the lower half");

        var down = bars with { Fold = new Bounds(330, 0, 40, 900) };
        down.ClearAreaBeside(size, new Point(100, 100)).Should().Be(new Bounds(0, 40, 330, 830));
        down.ClearAreaBeside(size, new Point(600, 100)).Should().Be(new Bounds(370, 40, 330, 830));
        across.ClearArea(size).Should().Be(bars.ClearArea(size), "nothing covers the fold");
    }

    [Fact]
    public void What_reads_the_fold_follows_it() => TestWindow.Run(() =>
    {
        Node panes = default;
        int runs = 0;
        var again = Signal(0);
        SignalWindow? window = null;
        using var w = TestWindow.Attach(h => window = SignalWindow.Mount(h, () =>
        {
            Effect(() => { runs++; _ = again.Value; _ = window?.Fold; });
            return panes = Div().SizeFull();
        }), Phone);
        w.Window.Fold.Should().BeNull();
        var fold = new Bounds(0, 430, 402, 30);
        again.Value++;
        w.Draw();
        runs.Should().Be(2, "it now knows its window");
        w.SetInsets(Bars with { Fold = fold });
        w.Window.Fold.Should().Be(fold);
        runs.Should().Be(3);
        w.SetInsets(Bars with { Fold = fold, Keyboard = 100 });
        runs.Should().Be(3);
        panes.IsAlive.Should().BeTrue();
    });

    [Fact]
    public void Insets_the_host_has_from_the_start_are_in_the_first_frame() => TestWindow.Run(() =>
    {
        Node content = default;
        using var w = TestWindow.Attach(h =>
        {
            ((TestHost)h).Insets = Bars;
            return SignalWindow.Mount(h, () => Div().SizeFull().Child(content = Div().SizeFull()));
        }, Phone);
        At(content).Y.Should().Be(62);
        w.Window.SafeArea.Should().Be(Bars.SafeArea);
    });

    [Fact]
    public void A_window_nothing_covers_has_no_more_than_before() => TestWindow.Run(() =>
    {
        Node content = default;
        using var w = new TestWindow(() => Div().SizeFull().P(10).Child(content = Div().SizeFull().SafeArea()));
        var store = w.Window.Root.Store;
        At(content).Should().Be(new Bounds(10, 10, 1260, 780));
        (store.Ui[w.Window.Root.Id].Flags & UiFlags.StateStyled).Should().Be(UiFlags.None, "the root has no style of its own to add to");
        (store.Ui[content.Id].Flags & UiFlags.StateStyled).Should().Be(UiFlags.None);
        store.SafeAreasStale.Should().BeFalse();
        w.Window.Draw().Should().BeFalse();
        w.SetInsets(default).Window.Draw().Should().BeFalse();
    });

    [Fact]
    public void The_insets_are_added_to_the_padding_a_node_has_whenever_it_is_set() => TestWindow.Run(() =>
    {
        var bound = Signal(5f);
        Node before = default, after = default, follows = default, reading = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            before = Div().P(8).SafeArea(),
            after = Div().SafeArea().P(8),
            follows = Div().Pt(1).Pb(() => bound.Value).SafeArea(),
            Provide(ReadingDirection, TextDirection.RightToLeft, () => reading = Div().Ps(12).Pe(3).SafeArea())), Sideways);
        Padding(w.Window.Root).Should().Be(Edges.Zero, "it opted out");
        Padding(before).Should().Be(new Edges(8, 67, 29, 67));
        Padding(after).Should().Be(new Edges(8, 67, 29, 67));
        Padding(follows).Should().Be(new Edges(1, 59, 26, 59));
        Padding(reading).Should().Be(new Edges(0, 59 + 12, 21, 59 + 3), "reading starts at the right");

        bound.Value = 40;
        after.P(2);
        w.Draw();
        Padding(follows).Bottom.Should().Be(61);
        Padding(after).Should().Be(new Edges(2, 61, 23, 61));

        w.SetInsets(default);
        Padding(before).Should().Be(Edges.All(8));
        Padding(after).Should().Be(Edges.All(2));
        Padding(follows).Should().Be(new Edges(1, 0, 40, 0));
        Padding(reading).Should().Be(new Edges(0, 12, 0, 3));
    });

    [Fact]
    public void Each_edge_is_kept_clear_of_only_when_asked() => TestWindow.Run(() =>
    {
        Node bar = default, list = default, footer = default, keyboard = default;
        var insets = new WindowInsets(new Edges(62, 10, 34, 20), 0);
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            bar = Div().SafeArea(SafeAreaEdges.Top | SafeAreaEdges.Horizontal),
            list = Div().SafeArea(SafeAreaEdges.Bottom | SafeAreaEdges.Keyboard),
            footer = Div().SafeArea(SafeAreaEdges.Bottom),
            keyboard = Div().SafeArea(SafeAreaEdges.Keyboard)), insets);
        Padding(bar).Should().Be(new Edges(62, 10, 0, 20));
        Padding(list).Should().Be(new Edges(0, 0, 34, 0));
        Padding(keyboard).Should().Be(Edges.Zero);

        Keyboard(w, 300);
        Padding(list).Should().Be(new Edges(0, 0, 300, 0), "the keyboard reaches further than the bar under it");
        Padding(footer).Should().Be(new Edges(0, 0, 34, 0));
        Padding(keyboard).Should().Be(new Edges(0, 0, 300, 0));

        Keyboard(w, 12);
        Padding(list).Bottom.Should().Be(34);
        bar.SafeArea(SafeAreaEdges.Left);
        list.SafeArea(SafeAreaEdges.None);
        w.Draw();
        Padding(bar).Should().Be(new Edges(0, 0, 0, 20), "asking again replaces the edges");
        Padding(list).Should().Be(Edges.Zero);
    });

    [Fact]
    public void A_state_style_that_sets_padding_sets_the_nodes_own_under_the_insets() => TestWindow.Run(() =>
    {
        Node box = default, late = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            box = Div().H(200).P(8).SafeArea(SafeAreaEdges.Top).When(NodeStates.Hover, static s => s.P(20)),
            late = Div().H(200).P(4).SafeArea(SafeAreaEdges.Top)));
        Padding(box).Should().Be(new Edges(70, 8, 8, 8));
        w.Hover(box);
        Padding(box).Should().Be(new Edges(82, 20, 20, 20));
        w.Hover(new Point(200, 800));
        Padding(box).Should().Be(new Edges(70, 8, 8, 8));

        late.When(NodeStates.Hover, static s => s.Pt(1));
        w.Draw();
        w.Hover(late);
        Padding(late).Should().Be(new Edges(63, 4, 4, 4), "a state style given after the insets came counts too");
    });

    [Fact]
    public void A_state_style_given_after_the_insets_came_sees_the_theme_around_its_node() => TestWindow.Run(() =>
    {
        var theme = Theme.Light with { Accent = Rgba.Hex(0x123456) };
        var late = Signal(false);
        Node box = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(ProvideTheme(() => theme, () =>
        {
            var node = box = Div().H(200).SafeArea(SafeAreaEdges.Top);
            Effect(() =>
            {
                if (late.Value)
                {
                    node.When(NodeStates.None, static s => s.Bg(s.Theme.Accent));
                }
            });
            return node;
        })));
        late.Value = true;
        w.Draw();
        box.Store.BackgroundOf(box.Id).Should().Be(theme.Accent);
    });

    [Fact]
    public void A_transition_moves_the_nodes_own_padding_and_the_insets_show_at_once() => TestWindow.Run(() =>
    {
        var pad = Signal(12f);
        Node box = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(
            box = Div().H(300).SafeArea().Pb(() => pad.Value).Transition(StyleProps.Padding, 160, Easing.Linear)), new WindowInsets(new Edges(0, 0, 33.666668f, 0), 0));
        w.Advance(TimeSpan.FromMilliseconds(50));
        for (float up = 17.3f; up < 300; up += 31.7f)
        {
            Keyboard(w, up);
            Padding(box).Bottom.Should().Be(12 + MathF.Max(33.666668f, up));
            box.IsTransitioning().Should().BeFalse("only the insets moved");
        }

        Keyboard(w, 100);
        pad.Value = 112;
        w.Draw();
        w.Advance(TimeSpan.FromMilliseconds(80));
        Padding(box).Bottom.Should().BeInRange(100 + 40, 100 + 85, "it is on its way");
        float own = Padding(box).Bottom - 100;
        Keyboard(w, 200);
        Padding(box).Bottom.Should().BeApproximately(200 + own, 0.01f, "the keyboard shows at once, the rest where it was");
        w.Advance(TimeSpan.FromMilliseconds(200));
        Padding(box).Bottom.Should().Be(312);
        box.IsTransitioning().Should().BeFalse();
    });

    [Fact]
    public void The_windows_insets_are_read_as_signals() => TestWindow.Run(() =>
    {
        var safe = new List<Edges>();
        var keyboard = new List<float>();
        var there = new List<WindowInsets>();
        Node node = default;
        using var w = PhoneWindow(() => Div().SizeFull().Child(node = Div()), default(WindowInsets));
        Effect(() => safe.Add(w.Window.SafeArea));
        Effect(() => keyboard.Add(w.Window.KeyboardInset));
        Effect(() => there.Add(node.WindowBounds().Insets));
        w.SetInsets(Bars);
        Keyboard(w, 100);
        Keyboard(w, 200);
        safe.Should().Equal(Edges.Zero, Bars.SafeArea);
        keyboard.Should().Equal(0, 100, 200);
        there.Distinct().Should().Equal(default, Bars, Bars with { Keyboard = 100 }, Bars with { Keyboard = 200 });
    });

    [Fact]
    public void A_binding_that_reads_the_insets_is_in_the_same_frame() => TestWindow.Run(() =>
    {
        Node box = default;
        using var w = PhoneWindow(() =>
        {
            var bar = box = Div().Fixed().Left(0).Right(0).H(40);
            return Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(bar.Bind(() => bar.WindowBounds().Insets.Keyboard, static (n, up) => n.Bottom(up)));
        });
        At(box).Bottom.Should().Be(874);
        Keyboard(w);
        At(box).Bottom.Should().Be(Clear, "nothing else needed a layout");
    });

    [Fact]
    public void A_node_put_in_the_window_later_keeps_clear_from_its_first_frame() => TestWindow.Run(() =>
    {
        var shown = Signal(false);
        Node late = default, kept = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            Div().Show(() => shown.Value, () => late = Div().SafeArea(SafeAreaEdges.Top))));
        kept = Div().SafeArea(SafeAreaEdges.Top);
        w.Draw();
        w.SetInsets(Bars with { SafeArea = new Edges(50, 0, 0, 0) });
        shown.Value = true;
        w.Window.Root.Child(kept);
        w.Draw();
        Padding(late).Top.Should().Be(50);
        Padding(kept).Top.Should().Be(50, "it was made before the insets changed, and in no window");
        shown.Value = false;
        w.Draw();
        w.SetInsets(Bars);
        shown.Value = true;
        w.Draw();
        Padding(late).Top.Should().Be(62);
    });

    [Fact]
    public void Rows_of_a_virtual_list_keep_clear_as_they_come() => TestWindow.Run(() =>
    {
        int[] items = [.. Enumerable.Range(0, 1000)];
        var made = new List<(VirtualRow<int> Row, Node Node)>();
        VirtualList<int> list = null!;
        Node Row(int item) => made.Single(r => r.Row.Item == item && r.Node.Parent.IsAlive).Node;
        using var w = PhoneWindow(() =>
        {
            list = VirtualList(() => items, 40, row =>
            {
                var node = Div().H(40).SafeArea(SafeAreaEdges.Horizontal);
                made.Add((row, node));
                return node;
            }, overscan: 0);
            return Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(list.Node.SizeFull().SafeArea(SafeAreaEdges.Vertical | SafeAreaEdges.Keyboard));
        }, new WindowInsets(new Edges(62, 11, 34, 7), 0));
        Padding(Row(3)).Should().Be(new Edges(0, 11, 0, 7));
        At(Row(0)).Y.Should().Be(62);
        list.ScrollToIndex(500, ScrollAlign.Start);
        w.Draw();
        Padding(Row(500)).Should().Be(new Edges(0, 11, 0, 7));
        At(Row(500)).Y.Should().Be(62, "the list goes under the bar, and the row it shows doesn't");
        list.ScrollToIndex(999, ScrollAlign.End);
        w.Draw();
        At(Row(999)).Bottom.Should().Be(840);
        Keyboard(w);
        list.ScrollToIndex(999, ScrollAlign.End);
        w.Draw();
        At(Row(999)).Bottom.Should().Be(Clear);
    });

    [Fact]
    public void A_window_built_again_keeps_clear_and_one_that_opted_out_still_does() => TestWindow.Run(() =>
    {
        Node content = default;
        bool opts = false;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(opts ? SafeAreaEdges.None : SafeAreaEdges.All).Child(content = Div().SizeFull()));
        using var plain = PhoneWindow(() => Div().SizeFull().Child(Div()));
        w.Window.Rebuild();
        plain.Window.Rebuild();
        w.Draw();
        plain.Draw();
        At(content).Y.Should().Be(62);
        Padding(plain.Window.Root).Should().Be(Bars.SafeArea);
        opts = true;
        w.Window.Rebuild();
        w.Draw();
        At(content).Y.Should().Be(0);
    });

    [Fact]
    public void Each_window_has_its_own_insets() => TestWindow.Run(() =>
    {
        using var phone = PhoneWindow(() => Div().SizeFull());
        using var desk = new TestWindow(() => Div().SizeFull());
        Padding(desk.Window.Root).Should().Be(Edges.Zero);
        Padding(phone.Window.Root).Should().Be(Bars.SafeArea);
        desk.SetInsets(Sideways);
        Padding(desk.Window.Root).Should().Be(Sideways.SafeArea);
        Padding(phone.Window.Root).Should().Be(Bars.SafeArea);
        desk.Window.SafeArea.Should().Be(Sideways.SafeArea);
    });

    [Fact]
    public void A_root_that_scrolls_has_the_insets_as_padding_around_its_content() => TestWindow.Run(() =>
    {
        Node rows = default, header = default;
        using var w = PhoneWindow(() => Div().SizeFull().OverflowYScroll().FlexCol().Children(
            header = Div().H(30).FlexNone().Sticky(top: 0), rows = Rows(40)));
        At(header).Y.Should().Be(62);
        w.Wheel(w.Window.Root, 200);
        w.Advance(TimeSpan.FromSeconds(1));
        At(rows).Y.Should().BeLessThan(0, "the content goes under the bar on its way");
        At(header).Y.Should().Be(62, "what sticks does so below it");
        w.Wheel(w.Window.Root, 100_000);
        w.Advance(TimeSpan.FromSeconds(1));
        At(rows).Bottom.Should().Be(840, "its end can be scrolled clear");

        Keyboard(w);
        w.Wheel(w.Window.Root, 100_000);
        w.Advance(TimeSpan.FromSeconds(1));
        At(rows).Bottom.Should().Be(Clear);
        Keyboard(w, 0);
        At(rows).Bottom.Should().Be(840, "the end of the content comes back to the end of the view");
    });

    [Fact]
    public void Scrolling_to_a_node_shows_it_clear_of_the_bars() => TestWindow.Run(() =>
    {
        var rows = new Node[60];
        Node view = default;
        using var w = PhoneWindow(() =>
        {
            view = Div().SizeFull().OverflowYScroll().FlexCol();
            for (int i = 0; i < rows.Length; i++)
            {
                view.Child(rows[i] = Div().H(50).FlexNone());
            }

            return view;
        });
        rows[30].ScrollIntoView(ScrollAlign.Start);
        w.Draw();
        At(rows[30]).Y.Should().Be(62);
        rows[45].ScrollIntoView();
        w.Draw();
        At(rows[45]).Bottom.Should().Be(840);
        rows[20].ScrollIntoView(ScrollAlign.Center);
        w.Draw();
        (At(rows[20]).Y + 25).Should().Be((62 + 840) / 2f);
        Keyboard(w);
        rows[45].ScrollIntoView();
        w.Draw();
        At(rows[45]).Bottom.Should().Be(Clear);
    });

    [Fact]
    public void Paging_moves_by_what_shows_between_the_bars() => TestWindow.Run(() =>
    {
        Node view = default;
        using var w = PhoneWindow(() => view = Div().SizeFull().OverflowYScroll().FlexCol().Focusable().Child(Rows(100)));
        Keyboard(w);
        view.Focus();
        w.Draw();
        w.Key("pagedown");
        w.Advance(TimeSpan.FromSeconds(1));
        view.ScrollOffset.Y.Should().BeLessThan(Clear - 62, "a line read before stays in view");
        view.ScrollOffset.Y.Should().BeGreaterThan(200);
    });

    [Fact]
    public void What_sticks_to_the_bottom_of_a_scrolling_root_and_its_scrollbar_are_clear() => TestWindow.Run(() =>
    {
        Node footer = default;
        using var w = PhoneWindow(() => Div().SizeFull().OverflowYScroll().FlexCol().Children(
            Rows(40), footer = Div().H(30).FlexNone().Sticky(bottom: 0)));
        At(footer).Bottom.Should().Be(840);
        w.Wheel(w.Window.Root, 100);
        Thumb().Y.Should().BeGreaterThanOrEqualTo(62);
        w.Wheel(w.Window.Root, 100_000);
        Thumb().Bottom.Should().BeLessThanOrEqualTo(840);
        Keyboard(w);
        At(footer).Bottom.Should().Be(Clear);

        Bounds Thumb()
        {
            var scene = w.Window.Scene;
            return Enumerable.Range(0, scene.QuadCount).Select(i => scene.SortedQuads[i]).Single(q => q.Bounds.X > 780).Bounds.Scale(0.5f);
        }
    });

    [Fact]
    public void A_window_the_insets_left_paints_as_one_that_never_had_any() => TestWindow.Run(() =>
    {
        static Node App() => Div().SizeFull().P(12).Bg(Rgba.Hex(0xEEEEEE)).OverflowYScroll().FlexCol().Gap(4).Children(
            Div().H(40).FlexNone().Bg(Rgba.Hex(0x335577)).Sticky(top: 0).Child(Text("Title")),
            TextField("field"),
            Div().P(6).Bg(Rgba.Hex(0xFFFFFF)).When(NodeStates.Hover, static s => s.P(9)).SafeArea(SafeAreaEdges.Bottom).Child(Text("Card")));
        using var never = new TestWindow(App, Phone);
        using var once = PhoneWindow(App);
        Keyboard(once);
        Quads(once).Should().NotEqual(Quads(never));
        once.SetInsets(default);
        Quads(once).Should().Equal(Quads(never));

        static QuadPrim[] Quads(TestWindow w) => [.. Enumerable.Range(0, w.Window.Scene.QuadCount).Select(i => w.Window.Scene.SortedQuads[i])];
    });

    [Fact]
    public void Nothing_is_kept_of_a_node_that_is_gone() => TestWindow.Run(() =>
    {
        var shown = Signal(true);
        using var w = PhoneWindow(() => Div().SizeFull().Child(Div().Show(() => shown.Value, static () => Div().SafeArea())));
        var store = w.Window.Root.Store;
        for (int i = 0; i < 6; i++)
        {
            shown.Value = !shown.Value;
            w.Draw();
            w.SetInsets(i % 2 == 0 ? Bars : Sideways);
            store.Validate();
        }

        shown.Value = false;
        w.Draw();
        var fresh = Div();
        w.Window.Root.Child(fresh);
        w.Draw();
        Padding(fresh).Should().Be(Edges.Zero, "a node in the place of one that is gone starts afresh");
        w.Window.Draw().Should().BeFalse();
    });

    [Fact]
    public void A_node_in_no_window_asks_for_no_frames() => TestWindow.Run(() =>
    {
        using var w = PhoneWindow(() => Div().SizeFull());
        var kept = Div().SafeArea();
        w.Draw();
        w.Window.Draw().Should().BeFalse();
        Padding(kept).Should().Be(Edges.Zero);
    });

    [Fact]
    public void The_style_pane_shows_and_edits_the_nodes_own_padding() => TestWindow.Run(() =>
    {
        Node box = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(box = Div().H(300).P(8).SafeArea()));
        string own = StyleEdit.Read(box.Store, box.Id, StyleField.Padding);
        w.SetInsets(default);
        StyleEdit.Read(box.Store, box.Id, StyleField.Padding).Should().Be(own);
        w.SetInsets(Bars);
        StyleEdit.Write(box, StyleField.Padding, "10").Should().BeTrue();
        w.Draw();
        Padding(box).Should().Be(new Edges(72, 10, 44, 10));
    });

    [Fact]
    public void A_fixed_node_moves_in_from_the_edges_it_is_placed_from() => TestWindow.Run(() =>
    {
        Node button = default, inFlow = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            inFlow = Div().H(20).P(3).SafeArea(SafeAreaEdges.Top, SafeAreaMode.Offset),
            button = Div().Fixed().Right(16).Bottom(16).W(56).H(56).SafeArea(mode: SafeAreaMode.Offset)));
        At(button).Should().Be(new Bounds(402 - 72, 840 - 72, 56, 56));
        At(inFlow).Y.Should().Be(0);
        Padding(inFlow).Should().Be(Edges.All(3));
        Keyboard(w);
        At(button).Bottom.Should().Be(Clear - 16);
        button.SafeArea(SafeAreaEdges.Bottom);
        w.Draw();
        At(button).Bottom.Should().Be(874 - 16, "it has the insets as padding now");
        Padding(button).Bottom.Should().Be(34);
    });

    [Fact]
    public void A_view_keeps_clear_of_the_apps_own_bars_too() => TestWindow.Run(() =>
    {
        var rows = new Node[60];
        Node view = default, own = default;
        var bar = Signal(54f);
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            view = Div().H(874).FlexNone().OverflowYScroll().FlexCol().SafeArea(SafeAreaEdges.Vertical | SafeAreaEdges.Keyboard)
                .MoreSafeArea(() => new Edges(bar.Value, 0, 49, 0)),
            own = Div().MoreSafeArea(Edges.All(5)).P(3)));
        for (int i = 0; i < rows.Length; i++)
        {
            view.Child(rows[i] = Div().H(50).FlexNone());
        }

        w.Draw();
        Padding(own).Should().Be(Edges.All(8), "it needs no SafeArea of its own");
        At(rows[0]).Y.Should().Be(62 + 54);
        rows[30].ScrollIntoView();
        w.Draw();
        At(rows[30]).Bottom.Should().Be(874 - 34 - 49);
        rows[10].ScrollIntoView();
        w.Draw();
        At(rows[10]).Y.Should().Be(62 + 54);
        Keyboard(w);
        rows[40].ScrollIntoView();
        w.Draw();
        At(rows[40]).Bottom.Should().Be(Clear, "the keyboard lies over the bar at the bottom");
        bar.Value = 100;
        w.Draw();
        rows[10].ScrollIntoView();
        w.Draw();
        At(rows[10]).Y.Should().Be(162);
    });

    [Fact]
    public void An_apps_bars_are_kept_clear_of_in_a_window_nothing_else_covers() => TestWindow.Run(() =>
    {
        Node view = default, content = default;
        using var w = new TestWindow(() => view = Div().SizeFull().MoreSafeArea(new Edges(54, 0, 0, 0)).DefaultSafeArea(SafeAreaEdges.Vertical).Child(content = Div().SizeFull()), Phone);
        At(content).Should().Be(new Bounds(0, 54, 402, 874 - 54));
        w.SetInsets(Bars);
        At(content).Should().Be(new Bounds(0, 62 + 54, 402, 874 - 54 - 62 - 34));
        view.MoreSafeArea(Edges.Zero);
        w.SetInsets(default);
        At(content).Should().Be(new Bounds(0, 0, 402, 874));
    });

    [Fact]
    public void A_box_that_only_keeps_clear_leaves_presses_to_what_it_lies_over() => TestWindow.Run(() =>
    {
        int under = 0;
        Node bar = default, button = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            Div().SizeFull().OnClick(_ => under++),
            bar = Div().Absolute().Top(0).Left(0).Right(0).SafeArea(SafeAreaEdges.Top).FlexRow().Child(button = Div().Size(44).OnClick(static _ => { }))));
        w.Draw();
        w.Click(new Point(200, 80));
        under.Should().Be(1, "the bar has nothing to press there");
        w.Click(new Point(20, 80));
        under.Should().Be(1, "it has a button here");

        bar.When(NodeStates.Hover, static s => s.Bg(Rgba.Black));
        w.Draw();
        w.Click(new Point(200, 80));
        under.Should().Be(1, "a bar that shows the pointer over it takes the press");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_bar_that_is_drawn_as_something_keeps_the_presses_on_it(bool insets) => TestWindow.Run(() =>
    {
        int under = 0;
        Node bar = default, plain = default;
        var fill = Signal(Rgba.Transparent);
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            Div().SizeFull().OnClick(_ => under++),
            bar = Div().Absolute().Bottom(0).Left(0).Right(0).MinH(50).SafeArea(SafeAreaEdges.Bottom).Bg(() => fill.Value),
            plain = Div().Absolute().Top(100).Left(0).Size(50).Bg(Rgba.White)), insets ? null : default(WindowInsets));
        int Press(Point at)
        {
            under = 0;
            w.Draw().Click(at);
            return under;
        }

        var on = new Point(200, 850);
        Press(on).Should().Be(1, "a clear one is only there to place what it holds");
        fill.Value = Rgba.White;
        Press(on).Should().Be(0, "nobody expects to press what lies under a bar");
        fill.Value = Rgba.Transparent;
        Press(on).Should().Be(1);
        bar.Glass();
        Press(on).Should().Be(0, "glass is something too");
        Press(new(20, 120)).Should().Be(1, "a box that isn't at an edge is decoration, as before");
        plain.MoreSafeArea(new Edges(1, 0, 0, 0));
        Press(new(20, 120)).Should().Be(0);
    });

    [Theory]
    [InlineData(PlatformKind.Windows)]
    [InlineData(PlatformKind.MacOS)]
    [InlineData(PlatformKind.IOS)]
    public void A_filled_bar_keeps_presses_and_nothing_else(PlatformKind platform) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        int under = 0, dropped = 0;
        Node list = default, source = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            list = Div().SizeFull().OverflowYScroll().FlexCol().OnClick(_ => under++).OnDrop<string>((_, _) => dropped++).Child(Div().H(3000).FlexNone()),
            Div().Absolute().Left(0).Right(0).Top(0).H(40).WindowDrag().Child(Div().SizeFull().SafeArea(SafeAreaEdges.Horizontal).Bg(Rgba.Black)),
            source = Div().Absolute().Left(0).Top(100).Size(50).Draggable(static () => "it"),
            Div().Absolute().Left(0).Right(0).Bottom(0).H(80).SafeArea(SafeAreaEdges.Bottom).Bg(Rgba.White)), new Size(900, 700));
        w.Draw();
        var bar = new Point(300, 660);
        w.Click(bar);
        under.Should().Be(0);
        w.Window.RegionAt(new Point(300, 20)).Should().Be(WindowRegion.Drag, "the window is dragged by what fills its title bar");
        w.Window.Dispatch(new ScrollWheelEvent(bar, new Point(0, -100), Precise: true));
        w.Draw();
        list.ScrollOffset.Y.Should().BeGreaterThan(50, "the wheel scrolls what is under it");
        if (platform == PlatformKind.IOS)
        {
            return;
        }

        w.Drag(source, bar);
        dropped.Should().Be(1, "what is dropped on it goes to what is under it");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_filled_bar_that_cant_be_seen_lets_presses_through(bool around) => TestWindow.Run(() =>
    {
        int under = 0;
        var opacity = Signal(1f);
        using var w = PhoneWindow(() =>
        {
            var bar = Div().Absolute().Bottom(0).Left(0).Right(0).H(80).SafeArea(SafeAreaEdges.Bottom).Bg(Rgba.White);
            var holds = around ? Div().Absolute().Left(0).Top(0).SizeFull().Child(bar) : bar;
            holds.Opacity(() => opacity.Value);
            return Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(Div().SizeFull().OnClick(_ => under++), holds);
        });
        foreach (var (at, presses) in ((float, int)[])[(1, 0), (0, 1), (0.5f, 1), (0, 2)])
        {
            opacity.Value = at;
            w.Draw().Click(new Point(200, 850));
            under.Should().Be(presses, $"its opacity is {at}");
        }
    });

    [Fact]
    public void A_state_given_after_the_insets_went_is_found_by_the_pointer() => TestWindow.Run(() =>
    {
        int under = 0;
        Node bar = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Children(
            Div().SizeFull().OnClick(_ => under++),
            bar = Div().Absolute().Bottom(0).Left(0).Right(0).H(100).SafeArea(SafeAreaEdges.Bottom)));
        w.Draw().SetInsets(default).Draw();
        bar.State(NodeStates.Open, static () => false);
        w.Draw().Click(new Point(200, 800));
        under.Should().Be(0, "as when it has one from the start");
    });

    [Fact]
    public void Each_window_adds_its_own_insets_to_the_apps_bars() => TestWindow.Run(() =>
    {
        Node first = default, second = default;
        var more = Signal(10f);
        Node Build(out Node page) => page = Div().SizeFull().SafeArea(SafeAreaEdges.Top).MoreSafeArea(() => new Edges(more.Value, 0, 0, 0));
        using var one = PhoneWindow(() => Build(out first));
        using var two = PhoneWindow(() => Build(out second), new WindowInsets(new Edges(20, 0, 0, 0), 0));
        one.Draw();
        two.Draw();
        (Padding(first).Top, Padding(second).Top).Should().Be((72, 30));
        more.Value = 50;
        one.SetInsets(default).Draw();
        two.Draw();
        (Padding(first).Top, Padding(second).Top).Should().Be((50, 70));
    });

    [Fact]
    public void A_window_without_insets_allocates_nothing_more_for_them() => TestWindow.Run(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => view = Div().SizeFull().OverflowYScroll().FlexCol().Child(Rows(100)), Phone);
        w.CheckAllocations(i => w.Wheel(view, i % 80 < 40 ? 20 : -20));
        w.SetInsets(Bars);
        w.CheckAllocations(i => w.Wheel(view, i % 80 < 40 ? 20 : -20));
    });
}
