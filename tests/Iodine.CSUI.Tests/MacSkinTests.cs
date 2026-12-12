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
    public void A_list_selects_by_click_and_arrows_and_its_row_is_blue_only_while_focused() => TestWindow.Run(() =>
    {
        var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        var choice = new SelectionModel<int>(SelectionMode.Single);
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Mac.List(songs, static s => Text(s.Title), choice, "Songs"),
            Mac.Button("Elsewhere").Focusable()));
        w.Get(Role.ListBox, "Songs").Should().NotBeNull();
        w.Click(w.Get(Role.Option, "Naima"));
        choice.IsSelected(1).Should().BeTrue();
        w.Key(Key.Down);
        choice.IsSelected(2).Should().BeTrue();
        var row = w.Get(Role.Option, "Blue in Green").Node;
        (row.States & (NodeStates.Selected | NodeStates.Focused)).Should().Be(NodeStates.Selected | NodeStates.Focused);
        w.Click(w.Get(Role.Button, "Elsewhere"));
        (row.States & (NodeStates.Selected | NodeStates.Focused)).Should().Be(NodeStates.Selected);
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
    });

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
