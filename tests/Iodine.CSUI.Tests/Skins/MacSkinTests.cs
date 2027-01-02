using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The Mac skin's controls, driven as a person would: each is the headless control underneath, so these check what the
/// skin adds (names, roles, which keys press what, sizes) and that the look it binds costs nothing per interaction.
/// </summary>
public class MacSkinTests
{
    static TestWindow Window(Func<Node> build) => new(() => Mac.Root(Div().SizeFull().FlexCol().Gap(8).P(8).Child(build())));

    [Fact]
    public void Push_buttons_are_named_by_their_titles_and_Return_and_Escape_press_the_default_and_cancel_ones() => TestWindow.Run(() =>
    {
        int oks = 0, cancels = 0, offs = 0;
        using var w = Window(() => Div().FlexRow().Gap(8).Children(
            Mac.Button("Cancel", MacButtonRole.Cancel).OnClick(_ => cancels++),
            Mac.Button("OK", MacButtonRole.Default).OnClick(_ => oks++),
            Mac.Button("Off", disabled: static () => true).OnClick(_ => offs++)));
        w.Click(w.Get(Role.Button, "OK"));
        oks.Should().Be(1);
        w.Key(Key.Enter);
        oks.Should().Be(2);
        w.Key(Key.Escape);
        cancels.Should().Be(1);
        w.Click(w.Get(Role.Button, "Off"));
        offs.Should().Be(0);
        w.Get(Role.Button, "Off").Has(AccessStates.Disabled).Should().BeTrue();
    });

    [Fact]
    public void Space_presses_a_focused_button_and_Return_still_presses_the_default_one_as_in_AppKit() => TestWindow.Run(() =>
    {
        int saves = 0, others = 0;
        using var w = Window(() => Div().FlexRow().Gap(8).Children(
            Mac.Button("Other").OnClick(_ => others++),
            Mac.Button("Save", MacButtonRole.Default).OnClick(_ => saves++)));
        w.Tab();
        w.Tree.Focus!.Name.Should().Be("Other");
        w.Key(Key.Enter);
        (saves, others).Should().Be((1, 0));
        w.Key(Key.Space);
        (saves, others).Should().Be((1, 1));
    });

    [Fact]
    public void An_unchecked_box_draws_no_mark_and_an_unchosen_radio_no_dot() => TestWindow.Run(() =>
    {
        var on = Signal(false);
        var speed = Signal("slow");
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Mac.Checkbox("Box", on),
            Mac.RadioGroup(speed, [("slow", "Slow"), ("fast", "Fast")])));
        int Shown()
        {
            var scene = w.Window.Scene;
            int n = 0;
            for (int i = 0; i < scene.SpriteCount; i++)
            {
                n += scene.LayerOpacity((int)scene.SortedSprites[i].Layer) > 0 ? 1 : 0;
            }

            return n;
        }

        Rgba Dot(string name) => w.Get(Role.RadioButton, name).Node.FirstChild.Style.Background;
        int off = Shown();
        Dot("Slow").Should().Be(Rgba.White);
        Dot("Fast").IsTransparent.Should().BeTrue();
        w.Click(w.Get(Role.CheckBox, "Box"));
        Shown().Should().Be(off + 1);
        w.Click(w.Get(Role.RadioButton, "Fast"));
        Dot("Slow").IsTransparent.Should().BeTrue();
        Dot("Fast").Should().Be(Rgba.White);
        w.Click(w.Get(Role.CheckBox, "Box"));
        Shown().Should().Be(off);
    });

    [Theory]
    [InlineData(MacControlSize.Mini, 16f)]
    [InlineData(MacControlSize.Small, 20f)]
    [InlineData(MacControlSize.Regular, 24f)]
    [InlineData(MacControlSize.Large, 28f)]
    public void A_push_button_is_as_high_as_AppKit_draws_its_size(MacControlSize size, float height) => TestWindow.Run(() =>
    {
        using var w = Window(() => Div().FlexRow().ItemsStart().Child(Mac.Button("Title", size: size)));
        w.Get(Role.Button, "Title").Bounds.Height.Should().Be(height);
    });

    [Fact]
    public void A_check_box_flips_by_its_box_its_title_and_Space_and_says_when_it_is_mixed() => TestWindow.Run(() =>
    {
        var hidden = Signal(false);
        var all = Signal(false);
        var locked = Signal(true);
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Mac.Checkbox("Show hidden files", hidden),
            Mac.Checkbox("Select all", all, indeterminate: () => !all.Value),
            Mac.Checkbox("Locked", locked, disabled: static () => true)));
        var box = w.Get(Role.CheckBox, "Show hidden files");
        w.Click(box);
        hidden.Value.Should().BeTrue();
        w.Get(Role.CheckBox, "Show hidden files").Has(AccessStates.Checked).Should().BeTrue();
        w.Click(w.GetByText("Show hidden files"));
        hidden.Value.Should().BeFalse();
        w.Key(Key.Space);
        hidden.Value.Should().BeTrue();
        w.Get(Role.CheckBox, "Select all").Has(AccessStates.Mixed).Should().BeTrue();
        w.Click(w.Get(Role.CheckBox, "Select all"));
        all.Value.Should().BeTrue();
        w.Get(Role.CheckBox, "Select all").Has(AccessStates.Mixed).Should().BeFalse();
        w.Click(w.Get(Role.CheckBox, "Locked"));
        locked.Value.Should().BeTrue();
    });

    [Fact]
    public void A_radio_group_chooses_by_click_and_by_the_arrows() => TestWindow.Run(() =>
    {
        var speed = Signal("medium");
        using var w = Window(() => Mac.RadioGroup(speed, [("slow", "Slow"), ("medium", "Medium"), ("fast", "Fast")]));
        w.Get(Role.RadioButton, "Medium").Has(AccessStates.Checked).Should().BeTrue();
        w.Click(w.Get(Role.RadioButton, "Fast"));
        speed.Value.Should().Be("fast");
        w.Key(Key.Up);
        speed.Value.Should().Be("medium");
        w.Click(w.GetByText("Slow"));
        speed.Value.Should().Be("slow");
    });

    [Fact]
    public void A_switch_is_named_by_its_title_and_flips_by_click_and_keys() => TestWindow.Run(() =>
    {
        var wifi = Signal(false);
        using var w = Window(() => Mac.Switch(wifi, "Wi-Fi"));
        var toggle = w.Get(Role.Switch, "Wi-Fi");
        toggle.Bounds.Width.Should().Be(54);
        toggle.Bounds.Height.Should().Be(24);
        w.Click(toggle);
        wifi.Value.Should().BeTrue();
        w.Get(Role.Switch, "Wi-Fi").Has(AccessStates.Checked).Should().BeTrue();
        w.Key(Key.Space);
        wifi.Value.Should().BeFalse();
        w.Click(w.GetByText("Wi-Fi"));
        wifi.Value.Should().BeTrue();
    });

    [Fact]
    public void The_Mac_themes_become_the_apps_and_controls_follow_the_mode() => TestWindow.Run(() =>
    {
        Mac.UseThemes();
        Themes.Mode = ThemeMode.Dark;
        Themes.App.Should().BeSameAs(Mac.Dark);
        Themes.Mode = ThemeMode.Light;
        Themes.App.Should().BeSameAs(Mac.Light);
        Themes.Mode = ThemeMode.System;
    });

    [Fact]
    public void A_text_field_is_24_points_high_and_typing_writes_its_signal() => TestWindow.Run(() =>
    {
        var name = Signal("");
        using var w = Window(() => Mac.TextField(name, "Name"));
        var field = w.Get(Role.TextField);
        field.Bounds.Height.Should().Be(24);
        w.Click(field).Type("Ada");
        name.Value.Should().Be("Ada");
    });

    [Fact]
    public void A_search_field_is_a_search_box_that_Escape_and_its_clear_button_empty() => TestWindow.Run(() =>
    {
        var query = Signal("");
        using var w = Window(() => Mac.SearchField(query));
        w.Query(Role.Button, "Clear").Should().BeNull();
        w.Click(w.Get(Role.SearchBox, "Search")).Type("blue");
        query.Value.Should().Be("blue");
        w.Key(Key.Escape);
        query.Value.Should().BeEmpty();
        w.Type("naima");
        w.Click(w.Get(Role.Button, "Clear"));
        query.Value.Should().BeEmpty();
        w.Tree.Focus!.Role.Should().Be(Role.SearchBox);
    });

    [Fact]
    public void A_number_field_steps_by_its_keys_and_its_stepper_within_its_range() => TestWindow.Run(() =>
    {
        var count = Signal<double?>(4);
        using var w = Window(() => Mac.NumberField(count, 0, 5));
        var field = w.Get(Role.TextField);
        w.Click(field).Key(Key.Up);
        count.Value.Should().Be(5);
        w.Key(Key.Up);
        count.Value.Should().Be(5);
        w.Click(w.Get(Role.Button, "Decrease"));
        count.Value.Should().Be(4);
    });

    [Fact]
    public void A_slider_steps_by_the_arrows_and_keeps_its_knob_in_the_track() => TestWindow.Run(() =>
    {
        var volume = Signal(0.0);
        using var w = Window(() => Mac.Slider(volume, 0, 10, 1).W(200));
        var knob = w.Get(Role.Slider);
        knob.Range!.Value.Max.Should().Be(10);
        w.Click(knob).Key(Key.Right);
        volume.Value.Should().Be(1);
        w.Key(Key.End);
        volume.Value.Should().Be(10);
        var track = w.Get(Role.Slider).Bounds;
        track.Width.Should().Be(20);
        (track.X + track.Width).Should().BeLessThanOrEqualTo(8 + 200 + 0.01f);
    });

    [Fact]
    public void A_progress_bar_says_its_value_and_sweeps_while_it_has_none() => TestWindow.Run(() =>
    {
        var done = Signal<double?>(25);
        using var w = Window(() => Div().FlexCol().Gap(8).Children(Mac.ProgressBar(() => done.Value), Mac.Spinner(label: "Loading")));
        w.Get(Role.ProgressBar, "Loading").Should().NotBeNull();
        w.QueryAll(Role.ProgressBar).Should().HaveCount(2);
        w.QueryAll(Role.ProgressBar)[0].Range!.Value.Value.Should().Be(25);
        done.Value = null;
        w.Advance(TimeSpan.FromMilliseconds(500));
        done.Value = 100;
        w.Advance(TimeSpan.FromMilliseconds(100));
        w.QueryAll(Role.ProgressBar)[0].Range!.Value.Value.Should().Be(100);
    });

    /// <summary>
    /// A spinner or a sweeping bar that is hidden, in something hidden or scrolled away draws nothing and wakes nothing,
    /// and goes on once it shows. The timer that trims memory after a quiet while is off, so that none is left.
    /// </summary>
    [Theory]
    [InlineData("spinner", "hidden"), InlineData("spinner", "around it hidden"), InlineData("spinner", "scrolled away")]
    [InlineData("sweep", "hidden"), InlineData("sweep", "around it hidden"), InlineData("sweep", "scrolled away")]
    public void What_turns_or_sweeps_rests_while_it_doesnt_show(string control, string how) => TestWindow.Run(() =>
    {
        IdleTrim.Delay = Timeout.InfiniteTimeSpan;
        var away = Signal(false);
        Node view = default;
        using var w = Window(() =>
        {
            var node = control == "spinner" ? Mac.Spinner() : Mac.ProgressBar(static () => null);
            if (how == "hidden")
            {
                node.Hidden(away);
            }

            return view = Div().H(100).FlexCol().OverflowYScroll().Children(
                Div().FlexNone().Hidden(() => how == "around it hidden" && away.Value).Child(node),
                Div().FlexNone().H(1000));
        });
        foreach (bool rests in new[] { false, true, false, true })
        {
            away.Value = rests;
            if (how == "scrolled away")
            {
                w.Window.SetScroll(view.Id, new Point(0, rests ? 500 : 0), byUser: false);
            }

            w.Advance(TimeSpan.FromSeconds(4));
            long drawn = UI.FramesDrawn;
            w.Advance(TimeSpan.FromSeconds(2));
            if (rests)
            {
                (UI.FramesDrawn - drawn).Should().Be(0);
                Animator.Current.HasActive.Should().BeFalse();
                Dispatcher.Current.NextDue.Should().Be(long.MaxValue, "a thread with nothing to show sleeps");
            }
            else
            {
                (UI.FramesDrawn - drawn).Should().BeGreaterThan(10);
            }
        }
    });

    [Fact]
    public void A_segmented_control_is_a_radio_group_that_chooses_by_click_and_arrows() => TestWindow.Run(() =>
    {
        var span = Signal("week");
        using var w = Window(() => Mac.Segmented(span, [("day", "Day"), ("week", "Week"), ("month", "Month")]));
        w.Get(Role.RadioGroup).Should().NotBeNull();
        w.Get(Role.RadioButton, "Week").Bounds.Height.Should().Be(24);
        w.Click(w.Get(Role.RadioButton, "Month"));
        span.Value.Should().Be("month");
        w.Key(Key.Left);
        span.Value.Should().Be("week");
    });

    [Fact]
    public void A_tab_view_shows_the_chosen_tabs_content() => TestWindow.Run(() =>
    {
        var pane = Signal(1);
        using var w = Window(() => Mac.TabView(pane, [(1, "General", static () => Text("General pane")), (2, "Advanced", static () => Text("Advanced pane"))]));
        w.Get(Role.Tab, "General").Has(AccessStates.Selected).Should().BeTrue();
        w.GetByText("General pane").Should().NotBeNull();
        w.Click(w.Get(Role.Tab, "Advanced"));
        pane.Value.Should().Be(2);
        w.Advance(TimeSpan.FromMilliseconds(100));
        w.GetByText("Advanced pane").Should().NotBeNull();
        w.Snapshot().Should().NotContain("General pane");
    });

    [Fact]
    public void A_disclosure_shows_its_content_when_its_title_is_pressed() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        using var w = Window(() => Mac.Disclosure("Details", static () => Text("Hidden detail"), open));
        var title = w.Get(Role.Button, "Details");
        title.Has(AccessStates.Collapsed).Should().BeTrue();
        w.Click(title);
        open.Value.Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(400));
        w.GetByText("Hidden detail").Should().NotBeNull();
        w.Get(Role.Button, "Details").Has(AccessStates.Expanded).Should().BeTrue();
    });

    sealed record Song(int Id, string Title, int Seconds);

    static readonly Song[] Songs = [new(1, "Naima", 261), new(2, "Blue in Green", 337), new(3, "Footprints", 449)];

    [Fact]
    public void A_list_selects_by_click_and_arrows_and_every_selected_row_is_blue_while_the_list_has_focus() => TestWindow.Run(() =>
    {
        var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        var choice = new SelectionModel<int>(SelectionMode.Multiple);
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Mac.List(songs, static s => Text(s.Title), choice, "Songs"),
            Mac.Button("Elsewhere").Focusable()));
        w.Get(Role.ListBox, "Songs").Should().NotBeNull();
        w.Click(w.Get(Role.Option, "Naima"));
        choice.IsSelected(1).Should().BeTrue();
        w.Key("shift-down");
        (choice.IsSelected(1), choice.IsSelected(2)).Should().Be((true, true));
        var first = w.Get(Role.Option, "Naima").Node;
        var second = w.Get(Role.Option, "Blue in Green").Node;
        static NodeStates Look(Node row) => row.States & (NodeStates.Selected | NodeStates.Emphasized);
        (Look(first), Look(second)).Should().Be((NodeStates.Selected | NodeStates.Emphasized, NodeStates.Selected | NodeStates.Emphasized));
        w.Window.Dispatch(new WindowFocusEvent(false));
        w.Advance(TimeSpan.FromMilliseconds(16));
        (Look(first), Look(second)).Should().Be((NodeStates.Selected, NodeStates.Selected));
        w.Window.Dispatch(new WindowFocusEvent(true));
        w.Advance(TimeSpan.FromMilliseconds(16));
        Look(first).Should().Be(NodeStates.Selected | NodeStates.Emphasized);
        w.Click(w.Get(Role.Button, "Elsewhere"));
        (Look(first), Look(second)).Should().Be((NodeStates.Selected, NodeStates.Selected));
        first.Style.Background.Should().Be(Rgba.Hex(0xDCDCDC));
    });

    [Fact]
    public void A_table_sorts_by_a_sortable_columns_header_and_names_rows_by_their_first_cell() => TestWindow.Run(() =>
    {
        var sort = Signal<SortDescriptor?>(null);
        var rows = new ListCollection<Song, int>(() => sort.Value is { Direction: SortDirection.Descending } ? Songs.Reverse().ToArray() : Songs,
            static s => s.Id, static s => s.Title);
        using var w = Window(() => Mac.Table(rows, [
            new MacColumn<Song>("Title", static s => Text(s.Title), 160, "title"),
            new MacColumn<Song>("Time", static s => Text(s.Seconds)),
        ], sort: sort, label: "Songs"));
        w.Get(Role.ColumnHeader, "Title").Should().NotBeNull();
        w.Click(w.Get(Role.ColumnHeader, "Title"));
        sort.Value.Should().Be(new SortDescriptor("title", SortDirection.Ascending));
        w.Click(w.Get(Role.ColumnHeader, "Title"));
        sort.Value!.Value.Direction.Should().Be(SortDirection.Descending);
        w.QueryAll(Role.Row)[^1].Name.Should().Be("Naima");
        w.Click(w.Get(Role.ColumnHeader, "Time"));
        sort.Value!.Value.Column.Should().Be("title");
    });

    static Song[] ManySongs(int count) => [.. Enumerable.Range(1, count).Select(static i => new Song(i, "Song " + i, i % 600))];

    [Fact]
    public void A_long_list_makes_rows_for_what_shows_and_selects_and_moves_as_a_short_one_does() => TestWindow.Run(() =>
    {
        var all = ManySongs(100_000);
        var songs = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
        var list = new ListBox<int>(songs, new SelectionModel<int>(SelectionMode.Multiple));
        int built = 0;
        using var w = Window(() => Mac.List(list, () => songs.Items, static s => s.Id, 24, row =>
        {
            built++;
            return Text(() => row.Item.Title);
        }).Label("Songs"));
        built.Should().BeInRange(8, 24);
        w.Get(Role.ListBox, "Songs").Should().NotBeNull();
        w.Click(w.Get(Role.Option, "Song 2"));
        w.Key("shift-down");
        (list.Selection.IsSelected(2), list.Selection.IsSelected(3), list.Selection.Count).Should().Be((true, true, 2));
        var row = w.Get(Role.Option, "Song 2").Node;
        (row.States & (NodeStates.Selected | NodeStates.Emphasized)).Should().Be(NodeStates.Selected | NodeStates.Emphasized);
        w.Key(Key.End);
        w.Draw();
        var last = w.Get(Role.Option, "Song 100000");
        list.Selection.IsSelected(100_000).Should().BeTrue();
        last.Bounds.Bottom.Should().BeLessThanOrEqualTo(w.Get(Role.ListBox, "Songs").Bounds.Bottom);
        built.Should().BeLessThan(60);
    });

    [Fact]
    public void A_long_table_makes_rows_for_what_shows_fills_a_column_and_sorts_by_its_headers() => TestWindow.Run(() =>
    {
        var all = ManySongs(50_000);
        var back = all.Reverse().ToArray();
        var sort = Signal<SortDescriptor?>(null);
        var rows = new ListCollection<Song, int>(() => sort.Value is { Direction: SortDirection.Descending } ? back : all, static s => s.Id, static s => s.Title);
        var table = new Table<int>(rows, sort: sort);
        using var w = Window(() => Mac.Table(table, () => rows.Items, static s => s.Id, 24, [
            new MacRowColumn<Song>("Title", static r => Text(() => r.Item.Title), 100, "title", Fills: true),
            new MacRowColumn<Song>("Time", static r => Text(b => b.Append(r.Item.Seconds)), 80),
        ]).Label("Songs").W(400));
        w.QueryAll(Role.Row).Count.Should().BeLessThan(30);
        var title = w.Get(Role.ColumnHeader, "Title").Bounds;
        var time = w.Get(Role.ColumnHeader, "Time").Bounds;
        time.Width.Should().Be(80);
        title.Width.Should().BeGreaterThan(280);
        var cells = w.QueryAll(Role.RowHeader);
        cells[0].Bounds.Width.Should().Be(title.Width);
        cells[0].Bounds.X.Should().Be(title.X);
        w.Click(w.Get(Role.ColumnHeader, "Title"));
        w.Click(w.Get(Role.ColumnHeader, "Title"));
        w.Draw();
        w.Get(Role.Row, "Song 50000").Should().NotBeNull();
        w.Click(w.Get(Role.Row, "Song 50000"));
        table.Selection.IsSelected(50_000).Should().BeTrue();
    });

    [Fact]
    public void A_popover_opens_from_its_trigger_and_from_its_signal_and_Escape_closes_it() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        using var w = Window(() => Mac.Popover(Mac.Button("Rename…"), static () => Text("Popover content"), open: open));
        w.Click(w.Get(Role.Button, "Rename…"));
        open.Value.Should().BeTrue();
        w.GetByText("Popover content").Should().NotBeNull();
        w.Key(Key.Escape);
        open.Value.Should().BeFalse();
        open.Value = true;
        w.Draw();
        var content = w.GetByText("Popover content");
        content.Bounds.Y.Should().BeGreaterThan(w.Get(Role.Button, "Rename…").Bounds.Y);
    });

    [Fact]
    public void A_popover_opened_by_its_signal_before_any_press_shows_beside_its_trigger() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        using var w = Window(() => Div().P(40).Child(Mac.Popover(Mac.Button("Rename…"), static () => Text("Popover content"), open: open)));
        w.Draw();
        var trigger = w.Get(Role.Button, "Rename…").Bounds;
        var content = w.GetByText("Popover content").Bounds;
        content.Y.Should().BeGreaterThan(trigger.Y + trigger.Height);
        (content.X + content.Width / 2).Should().BeApproximately(trigger.X + trigger.Width / 2, 40);
        var arrow = w.GetByText("Popover content").Node.Parent.FirstChild.WindowBounds().Box;
        (arrow.X + arrow.Width / 2).Should().BeApproximately(trigger.X + trigger.Width / 2, 0.01f);
    });

    [Theory]
    [InlineData(Side.Top), InlineData(Side.Bottom), InlineData(Side.Left), InlineData(Side.Right)]
    public void A_popovers_arrow_straddles_its_edge_and_points_at_its_trigger(Side side) => TestWindow.Run(() =>
    {
        using var w = Window(() => Div().P(150).Child(Mac.Popover(Mac.Button("Rename…"), static () => Text("Popover content"), side)));
        w.Click(w.Get(Role.Button, "Rename…")).Advance(TimeSpan.FromSeconds(1));
        CheckArrow(w, "Rename…", side);
        Bounds box = w.GetByText("Popover content").Node.Parent.BoundsIn(), trigger = w.Get(Role.Button, "Rename…").Bounds;
        (side switch { Side.Top => trigger.Y - box.Bottom, Side.Bottom => box.Y - trigger.Bottom, Side.Left => trigger.X - box.Right, _ => box.X - trigger.Right })
            .Should().BeApproximately(10, 0.5f, "the half of the arrow outside, 8.5 high, fits between them");
    });

    [Fact]
    public void A_popovers_arrow_changes_edges_with_it_when_the_window_leaves_no_room_on_its_side() => TestWindow.Run(() =>
    {
        using var w = Window(() => Div().P(150).Child(Mac.Popover(Mac.Button("Rename…"), static () => Text("Popover content"))));
        w.Resize(new Size(500, 400));
        w.Click(w.Get(Role.Button, "Rename…")).Advance(TimeSpan.FromSeconds(1));
        CheckArrow(w, "Rename…", Side.Bottom);
        w.Resize(new Size(500, 200)).Advance(TimeSpan.FromSeconds(1));
        CheckArrow(w, "Rename…", Side.Top);
        w.Resize(new Size(500, 400)).Advance(TimeSpan.FromSeconds(1));
        CheckArrow(w, "Rename…", Side.Bottom);
    });

    [Fact]
    public void A_popovers_arrow_stays_clear_of_its_rounded_corner_beside_a_small_trigger_at_the_windows_edge() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Mac.Popover(Mac.Button("i"), static () => Text("Popover content")));
        w.Click(w.Get(Role.Button, "i")).Advance(TimeSpan.FromSeconds(1));
        var popup = w.GetByText("Popover content").Node.Parent;
        (popup.FirstChild.MiddleInWindow.X - popup.BoundsIn().X).Should().BeGreaterThan(12 + 8.5f, "the corner's radius and half of the arrow");
    });

    static void CheckArrow(TestWindow w, string trigger, Side side)
    {
        var popup = w.GetByText("Popover content").Node.Parent;
        var (box, at) = (popup.BoundsIn(), w.Get(Role.Button, trigger).Bounds);
        var (middle, tip) = (popup.FirstChild.MiddleInWindow, popup.FirstChild.ToWindow(default));
        var (edge, x, y) = side switch
        {
            Side.Top => (box.Bottom, 0, 1),
            Side.Bottom => (box.Y, 0, -1),
            Side.Left => (box.Right, 1, 0),
            _ => (box.X, -1, 0),
        };
        (y != 0 ? middle.Y : middle.X).Should().BeApproximately(edge, 0.5f, "half of the arrow is outside the popover");
        (y != 0 ? middle.X - at.X - at.Width / 2 : middle.Y - at.Y - at.Height / 2).Should().BeApproximately(0, 1);
        (tip.X - middle.X).Should().BeApproximately(x * 8.49f, 0.1f, "the corner between the two sides with a border points at the trigger");
        (tip.Y - middle.Y).Should().BeApproximately(y * 8.49f, 0.1f);
    }

    [Fact]
    public void An_alert_holds_the_window_and_Return_and_Escape_answer_it() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        var answers = new List<string>();
        int behind = 0;
        using var w = Window(() => Div().FlexCol().Children(
            Mac.Button("Behind").OnClick(_ => behind++),
            Mac.Alert(open, "Replace it?", "A file of that name exists.", [
                new MacAlertButton("Replace", MacButtonRole.Default, () => answers.Add("replace")),
                new MacAlertButton("Cancel", MacButtonRole.Cancel, () => answers.Add("cancel")),
            ])));
        open.Value = true;
        w.Draw();
        w.Get(Role.AlertDialog, "Replace it?").Should().NotBeNull();
        w.Key(Key.Enter);
        answers.Should().Equal(["replace"]);
        open.Value.Should().BeFalse();
        open.Value = true;
        w.Draw();
        w.Key(Key.Escape);
        answers.Should().Equal(["replace", "cancel"]);
        open.Value = true;
        w.Draw();
        w.Query(Role.Button, "Behind").Should().BeNull();
    });

    [Fact]
    public void An_alert_without_a_cancel_button_stays_open_on_Escape() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        using var w = Window(() => Mac.Alert(open, "Saved", "The document was saved.", [new MacAlertButton("OK", MacButtonRole.Default)]));
        w.Key(Key.Escape);
        open.Value.Should().BeTrue();
        w.Key(Key.Enter);
        open.Value.Should().BeFalse();
    });

    static string Drawn(Node node)
    {
        var text = new System.Text.StringBuilder();
        void Walk(Node n)
        {
            if ((n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0)
            {
                text.Append(n.Text);
            }

            for (var c = n.FirstChild; c.IsAlive; c = c.NextSibling)
            {
                Walk(c);
            }
        }

        Walk(node);
        return text.ToString();
    }

    static ListCollection<string, string> Titles(params string[] titles) => new(() => titles, static t => t, static t => t);

    static SelectionModel<string> Chosen(string key)
    {
        var model = new SelectionModel<string>();
        var details = new ChangeDetails(ChangeReason.None);
        model.Set([key], ref details);
        return model;
    }

    [Fact]
    public void A_pop_up_button_shows_its_choice_keeps_its_width_and_chooses_from_a_menu_with_a_check_mark() => TestWindow.Run(() =>
    {
        var sizes = Titles("Small", "Medium", "Extra large");
        var chosen = Chosen("Small");
        using var w = Window(() => Div().FlexRow().Child(Mac.PopUpButton(sizes, chosen)));
        var button = w.Get(Role.ComboBox);
        button.Value.Should().Be("Small");
        float width = button.Bounds.Width;
        button.Bounds.Height.Should().Be(24);
        w.Click(button);
        w.QueryAll(Role.Option).Select(static o => o.Name).Should().Equal("Small", "Medium", "Extra large");
        w.Get(Role.Option, "Small").Has(AccessStates.Selected).Should().BeTrue();
        w.Click(w.Get(Role.Option, "Extra large"));
        chosen.IsSelected("Extra large").Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(300));
        w.QueryAll(Role.Option).Should().BeEmpty();
        w.Get(Role.ComboBox).Value.Should().Be("Extra large");
        w.Get(Role.ComboBox).Bounds.Width.Should().Be(width);
    });

    [Fact]
    public void A_pull_down_button_opens_a_menu_whose_items_act_check_and_open_a_submenu() => TestWindow.Run(() =>
    {
        var entries = Titles("Cut", "Bold", "Share");
        var shareTo = Titles("Email", "Messages");
        var bold = Signal(false);
        string? last = null;
        var menu = new Menu<string>(entries) { OnAction = (k, _) => last = k };
        var share = new Menu<string>(shareTo) { Parent = menu, OnAction = (k, _) => last = "share " + k };
        using var w = Window(() => Div().FlexRow().Child(Mac.PullDownButton("Edit", menu, () =>
        [
            Mac.MenuItem(menu, "Cut", "secondary-x"),
            Mac.MenuSeparator(menu),
            Mac.MenuCheckboxItem(menu, "Bold", bold),
            Mac.Submenu(menu, "Share", share, () => [Mac.MenuItem(share, "Email"), Mac.MenuItem(share, "Messages")]),
        ])));
        w.Click(w.Get(Role.Button, "Edit"));
        w.Get(Role.MenuItem, "Cut").Should().NotBeNull();
        w.QueryAll(Role.Separator).Should().HaveCount(1);
        w.Click(w.Get(Role.MenuItem, "Cut"));
        last.Should().Be("Cut");
        w.Advance(TimeSpan.FromMilliseconds(300));
        w.Query(Role.MenuItem, "Cut").Should().BeNull();
        w.Click(w.Get(Role.Button, "Edit"));
        w.Click(w.Get(Role.MenuItemCheckBox, "Bold"));
        bold.Value.Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(300));
        w.Click(w.Get(Role.Button, "Edit"));
        w.Get(Role.MenuItemCheckBox, "Bold").Has(AccessStates.Checked).Should().BeTrue();
        w.Hover(w.Get(Role.MenuItem, "Share"));
        w.Advance(TimeSpan.FromMilliseconds(400));
        w.Click(w.Get(Role.MenuItem, "Messages"));
        last.Should().Be("share Messages");
    });

    [Fact]
    public void A_menu_item_shows_its_shortcut_as_AppKit_draws_it_and_is_named_by_its_title_alone() => TestWindow.Run(() =>
    {
        var menu = new Menu<string>(Titles("Paste and Match Style"));
        using var w = Window(() => Div().FlexRow().Child(Mac.PullDownButton("Edit", menu, () =>
            [Mac.MenuItem(menu, "Paste and Match Style", "ctrl-alt-shift-cmd-v")])));
        w.Click(w.Get(Role.Button, "Edit"));
        var item = w.Get(Role.MenuItem, "Paste and Match Style");
        Drawn(item.Node).Should().Be("Paste and Match Style⌃⌥⇧⌘V");
        item.Bounds.Height.Should().Be(24);
    });

    [Fact]
    public void A_context_menu_opens_on_a_secondary_press_and_chooses() => TestWindow.Run(() =>
    {
        string? last = null;
        var menu = new ContextMenu<string>(Titles("New card", "Paste")) { OnAction = (k, _) => last = k };
        using var w = Window(() => Mac.ContextMenu(Div().H(120).Label("Board").Role(Role.Group), menu, () =>
            [Mac.MenuItem(menu, "New card", "secondary-n"), Mac.MenuItem(menu, "Paste")]));
        w.Click(w.Get(Role.Group, "Board"), MouseButton.Right);
        w.Click(w.Get(Role.MenuItem, "Paste"));
        last.Should().Be("Paste");
    });

    [Fact]
    public void A_combo_box_keeps_typed_text_and_its_button_lists_suggestions_that_fill_it() => TestWindow.Run(() =>
    {
        var text = Signal("");
        using var w = Window(() => Mac.ComboBox(Titles("Berlin", "Lisbon", "Osaka"), text, "City"));
        var field = w.Get(Role.ComboBox, "City");
        field.Node.Parent.BoundsIn().Height.Should().Be(24);
        w.Click(field).Type("Pa");
        text.Value.Should().Be("Pa");
        w.Key(Key.Escape);
        w.Advance(TimeSpan.FromMilliseconds(300));
        w.QueryAll(Role.Option).Should().BeEmpty();
        w.Click(field.Node.NextSibling);
        w.QueryAll(Role.Option).Select(static o => o.Name).Should().Equal("Berlin", "Lisbon", "Osaka");
        w.Click(w.Get(Role.Option, "Lisbon"));
        text.Value.Should().Be("Lisbon");
    });

    [Fact]
    public void A_combo_box_lists_every_suggestion_whatever_its_text() => TestWindow.Run(() =>
    {
        var text = Signal("Combo");
        using var w = Window(() => Mac.ComboBox(Titles("Berlin", "Lisbon", "Osaka"), text, "City"));
        var field = w.Get(Role.ComboBox, "City");
        w.Click(field.Node.NextSibling);
        w.Advance(TimeSpan.FromMilliseconds(100));
        w.QueryAll(Role.Option).Select(static o => o.Name).Should().Equal("Berlin", "Lisbon", "Osaka");
    });

    [Fact]
    public void An_accent_tints_a_theme_with_AppKits_own_colors_for_it() => TestWindow.Run(() =>
    {
        Mac.ThemeFor(MacAccent.Blue, dark: false).Should().BeSameAs(Mac.Light);
        Mac.ThemeFor(MacAccent.Blue, dark: true).Should().BeSameAs(Mac.Dark);
        var purple = Mac.ThemeFor(MacAccent.Purple, dark: true);
        (purple.Accent, purple.Focus, purple.Selection).Should().Be((Rgba.Hex(0xA550A7), Rgba.Hex(0xDC78DE, 0.5f), Rgba.Hex(0x705771)));
        purple.IsDark.Should().BeTrue();
        Mac.ThemeFor(MacAccent.Purple, dark: true).Should().BeSameAs(purple);
        Mac.ThemeFor(MacAccent.Graphite, dark: false).Focus.Should().Be(Rgba.Hex(0x99999E));
        Mac.ThemeFor(MacAccent.Red, dark: false).Accent.Should().Be(Rgba.Hex(0xE0383E));
    });

    [Fact]
    public void Selected_rows_take_the_accents_own_selection_color() => TestWindow.Run(() =>
    {
        Mac.UseThemes(MacAccent.Green);
        Themes.Mode = ThemeMode.Light;
        var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        using var w = Window(() => Mac.List(songs, static s => Text(s.Title), label: "Songs"));
        w.Click(w.Get(Role.Option, "Naima"));
        w.Get(Role.Option, "Naima").Node.Style.Background.Should().Be(Rgba.Hex(0x4DA033));
        Themes.Mode = ThemeMode.Dark;
        w.Advance(TimeSpan.FromMilliseconds(16));
        w.Get(Role.Option, "Naima").Node.Style.Background.Should().Be(Rgba.Hex(0x43932A));
    });

    [Fact]
    public void The_OS_accent_is_read_and_AppKits_color_change_is_heard() => TestWindow.Run(() =>
    {
        if (OperatingSystem.IsWindows())
        {
            Platform.AccentColor.Should().Be(Platform.AccentShades?.Accent);
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            (Platform.AccentColor?.A ?? 1).Should().Be(1, "a desktop may have no accent, or no portal to say so");
            return;
        }

        Platform.AccentColor.Should().NotBeNull();
        Platform.AccentColor!.Value.A.Should().Be(1);
        int heard = 0;
        Action changed = () => heard++;
        Platform.AccentColorChanged += changed;
        SystemAccent.Post();
        Platform.AccentColorChanged -= changed;
        SystemAccent.Post();
        heard.Should().Be(1);
    });

    [Fact]
    public void A_toolbars_button_is_pressed_by_the_pointer_and_by_Space_and_its_arrows_move_between_buttons() => TestWindow.Run(() =>
    {
        int reads = 0, adds = 0;
        var icon = SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");
        var bar = new Toolbar();
        using var w = Window(() => Mac.Toolbar(bar, Mac.ToolbarButton(bar, icon, "Read", () => reads++), Mac.ToolbarButton(bar, icon, "Add", () => adds++)));
        w.Click(w.Get(Role.Button, "Read"));
        reads.Should().Be(1);
        w.Tab();
        w.Key(Key.Right);
        w.Key(Key.Space);
        (reads, adds).Should().Be((1, 1));
    });

    [Fact]
    public void An_alerts_message_says_what_is_so_as_it_opens() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        string files = "a file";
        using var w = Window(() => Mac.Alert(open, "Discard?", () => files + " will be lost", [new MacAlertButton("Cancel", MacButtonRole.Cancel)]));
        files = "two files";
        open.Value = true;
        w.Draw();
        w.GetByText("two files will be lost").Should().NotBeNull();
    });

    static void DragBy(TestWindow w, AccessNode grip, Point by)
    {
        var box = grip.Node.WindowBounds().Box;
        var from = new Point(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        w.Drag(from, from + by);
    }

    [Fact]
    public void A_divider_sizes_its_pane_by_a_drag_or_the_arrow_keys_within_its_limits() => TestWindow.Run(() =>
    {
        var width = Signal(200f);
        var height = Signal(150f);
        Node folders = default, files = default, notes = default;
        using var w = Window(() => Div().W(500).H(400).Child(
            Mac.SplitView(
                folders = Text("Folders"),
                Mac.SplitView(files = Text("Files"), notes = Text("Notes"), height, 50, 300, "Notes' height", Orientation.Vertical, sizesSecond: true),
                width, 100, 300, "Folders' width")));
        var across = w.Get(Role.Separator, "Folders' width");
        var down = w.Get(Role.Separator, "Notes' height");
        float left = folders.WindowPosition.X, top = folders.WindowPosition.Y;
        files.WindowPosition.X.Should().Be(left + 201);
        notes.WindowPosition.Y.Should().Be(top + 400 - 150);

        DragBy(w, across, new Point(40, 5));
        width.Value.Should().Be(240);
        DragBy(w, across, new Point(400, 0));
        width.Value.Should().Be(300);
        files.WindowPosition.X.Should().Be(left + 301);
        DragBy(w, down, new Point(0, -60));
        height.Value.Should().Be(210);
        across.Node.Focus();
        w.Key(Key.Left);
        width.Value.Should().Be(290);
        down.Node.Focus();
        w.Key(Key.Up);
        height.Value.Should().Be(220);
    });

    [Fact]
    public void A_pane_gives_way_in_a_window_too_narrow_for_both() => TestWindow.Run(() =>
    {
        var width = Signal(300f);
        Node files = default;
        using var w = Window(() => Div().W(250).H(100).Child(Mac.SplitView(Text("Folders"), files = Text("Files"), width, 100, 300, "Folders' width", leastOther: 0)));
        width.Value.Should().Be(300);
        DragBy(w, w.Get(Role.Separator), new Point(-50, 0));
        width.Value.Should().BeInRange(195, 200);
    });

    [Fact]
    public void A_sidebar_folds_its_headings_and_makes_rows_only_for_the_items_in_view() => TestWindow.Run(() =>
    {
        string[] roots = ["Inbox", "Tags"], tags = [.. Enumerable.Range(0, 5000).Select(static i => "tag " + i)];
        var items = new TreeCollection<string, string>(() => roots, s => s == "Tags" ? tags : null, static s => s, static s => s);
        var tree = new Tree<string, string>(items);
        using var w = Window(() => Div().W(200).H(300).Child(Mac.Sidebar(tree, static row => Text(() => row.Item)).Label("Mailboxes")));
        w.QueryAll(Role.TreeItem).Should().HaveCount(2);
        w.Get(Role.TreeItem, "Tags").Node.Focus();
        w.Key(Key.Right);
        w.Draw();
        w.QueryAll(Role.TreeItem).Count.Should().BeInRange(10, 24);
        w.Click(w.Get(Role.TreeItem, "tag 3"));
        tree.Selection.IsSelected("tag 3").Should().BeTrue();
        w.Key(Key.End);
        w.Get(Role.TreeItem, "tag 4999").Should().NotBeNull();
        w.Key(Key.Home);
        var chevron = w.Get(Role.TreeItem, "Tags").Node.WindowBounds().Box;
        w.Click(new Point(chevron.Right - 14, chevron.Y + 14));
        w.Draw();
        w.QueryAll(Role.TreeItem).Should().HaveCount(2);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>Pressing a Mac button, flipping a Mac check box and switch, and moving through a Mac radio group allocate nothing, frames included.</summary>
        [Theory]
        [InlineData("button"), InlineData("checkbox"), InlineData("switch"), InlineData("radios")]
        public void Pressing_flipping_and_choosing_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            int presses = 0;
            var on = Signal(false);
            var box = Signal(false);
            var speed = Signal(1);
            using var w = Window(() => Div().FlexCol().Gap(8).Children(
                Mac.Button("Press").OnClick(_ => presses++),
                Mac.Checkbox("Box", box),
                Mac.Switch(on, "On"),
                Mac.RadioGroup(speed, [(0, "Slow"), (1, "Medium"), (2, "Fast")])));
            var target = scenario switch
            {
                "button" => w.Get(Role.Button, "Press"),
                "checkbox" => w.Get(Role.CheckBox, "Box"),
                "switch" => w.Get(Role.Switch, "On"),
                _ => w.Get(Role.RadioButton, "Medium"),
            };
            w.Click(target);
            Action<int> step = scenario == "radios"
                ? i => w.Key(i % 4 < 2 ? Key.Down : Key.Up)
                : _ => w.Key(Key.Space);
            long bytes = Allocation.Steady(step, 200, 300);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
        });

        /// <summary>Scrolling a long Mac table with the wheel, its rows reused for other items, and arrowing through it allocate nothing.</summary>
        [Theory]
        [InlineData("wheel"), InlineData("arrows")]
        public void Moving_through_a_long_table_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var all = ManySongs(20_000);
            var rows = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
            var table = new Table<int>(rows);
            using var w = Window(() => Mac.Table(table, () => rows.Items, static s => s.Id, 24, [
                new MacRowColumn<Song>("Title", static r => Text(() => r.Item.Title), 100, Fills: true),
                new MacRowColumn<Song>("Time", static r => Text(b => b.Append(r.Item.Seconds)), 80),
            ]).Label("Songs").W(400));
            w.Click(w.Get(Role.Row, "Song 3"));
            var middle = w.Get(Role.Grid, "Songs");
            Action<int> step = scenario == "wheel"
                ? i => w.Wheel(middle, i / 40 % 2 == 0 ? 37 : -37)
                : i => w.Key(i / 40 % 2 == 0 ? Key.Down : Key.Up);
            long bytes = Allocation.Steady(step, 400, 400);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 400 steps");
        });

        /// <summary>
        /// Stepping a slider and a segmented control, moving through a list, and the frames of a sweeping progress bar and
        /// a turning spinner allocate nothing.
        /// </summary>
        [Theory]
        [InlineData("slider"), InlineData("segmented"), InlineData("list"), InlineData("sweep"), InlineData("spinner")]
        public void Stepping_moving_and_animating_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var value = Signal(50.0);
            var span = Signal(1);
            var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
            using var w = Window(() => Div().FlexCol().Gap(8).Children(
                Mac.Slider(value),
                Mac.Segmented(span, [(0, "Day"), (1, "Week"), (2, "Month")]),
                Mac.List(songs, static s => Text(s.Title)),
                scenario == "sweep" ? Mac.ProgressBar(static () => null) : Div(),
                scenario == "spinner" ? Mac.Spinner() : Div()));
            switch (scenario)
            {
                case "slider":
                    w.Click(w.Get(Role.Slider));
                    break;
                case "segmented":
                    w.Click(w.Get(Role.RadioButton, "Week"));
                    break;
                case "list":
                    w.Click(w.Get(Role.Option, "Blue in Green"));
                    break;
            }

            Action<int> step = scenario switch
            {
                "slider" => i => w.Key(i % 4 < 2 ? Key.Right : Key.Left),
                "segmented" => i => w.Key(i % 4 < 2 ? Key.Right : Key.Left),
                "list" => i => w.Key(i % 4 < 2 ? Key.Down : Key.Up),
                _ => _ => w.Advance(TimeSpan.FromMilliseconds(1000 / 60.0)),
            };
            long bytes = Allocation.Steady(step, 200, 300);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
        });
    }
}
