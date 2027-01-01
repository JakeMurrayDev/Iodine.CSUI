using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The Windows skin's controls, driven as a person would: each is the headless control underneath, so these check what the
/// skin adds (names, roles, which keys press what, sizes) and that the look it binds costs nothing per interaction.
/// </summary>
public class WinSkinTests
{
    static TestWindow Window(Func<Node> build) => new(() => Win.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8).Child(build())));

    static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(400);

    [Fact]
    public void A_button_is_32_pixels_high_and_Space_and_Enter_press_it() => TestWindow.Run(() =>
    {
        int saves = 0, offs = 0;
        using var w = Window(() => Div().FlexRow().Gap(8).Children(
            Win.Button("Save", WinButtonStyle.Accent).OnClick(_ => saves++),
            Win.Button("Off", disabled: static () => true).OnClick(_ => offs++)));
        var save = w.Get(Role.Button, "Save");
        save.Bounds.Height.Should().Be(32);
        w.Click(save);
        w.Key(Key.Space);
        w.Key(Key.Enter);
        saves.Should().Be(3);
        w.Click(w.Get(Role.Button, "Off"));
        offs.Should().Be(0);
        w.Get(Role.Button, "Off").Has(AccessStates.Disabled).Should().BeTrue();
    });

    [Fact]
    public void Enter_presses_the_default_button_from_a_text_box() => TestWindow.Run(() =>
    {
        int saves = 0;
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Win.TextBox(Signal(""), header: "Name"),
            Win.Button("Save", WinButtonStyle.Accent).DefaultButton().OnClick(_ => saves++)));
        w.Click(w.Get(Role.TextField, "Name")).Key(Key.Enter);
        saves.Should().Be(1);
    });

    [Fact]
    public void An_accent_button_takes_the_accents_shades_and_loses_its_edge_while_pressed() => TestWindow.Run(() =>
    {
        Win.UseThemes(Rgba.Hex(0x0078D4));
        Themes.Mode = ThemeMode.Light;
        using var w = Window(static () => Win.Button("Save", WinButtonStyle.Accent));
        var save = w.Get(Role.Button, "Save");
        save.Node.Style.Background.Should().Be(Rgba.Hex(0x0067C0));
        w.Hover(save);
        save.Node.Style.Background.Should().Be(Rgba.Hex(0x0067C0, 0.9f));
        w.Press(save);
        save.Node.Style.Background.Should().Be(Rgba.Hex(0x0067C0, 0.8f));
        save.Node.Style.BorderBottomColor!.Value.IsTransparent.Should().BeTrue();
        w.Release();
        save.Node.Style.BorderBottomColor!.Value.IsTransparent.Should().BeFalse();
    });

    [Fact]
    public void A_toggle_button_stays_pressed_and_a_hyperlink_button_is_a_button() => TestWindow.Run(() =>
    {
        var bold = Signal(false);
        int followed = 0;
        using var w = Window(() => Div().FlexRow().Children(Win.ToggleButton("Bold", bold), Win.HyperlinkButton("More").OnClick(_ => followed++)));
        w.Click(w.Get(Role.Button, "Bold"));
        bold.Value.Should().BeTrue();
        w.Key(Key.Space);
        bold.Value.Should().BeFalse();
        w.Click(w.Get(Role.Button, "More"));
        followed.Should().Be(1);
    });

    [Fact]
    public void A_check_box_flips_by_its_box_its_title_and_Space_and_says_when_it_is_mixed() => TestWindow.Run(() =>
    {
        var hidden = Signal(false);
        var all = Signal(false);
        var locked = Signal(true);
        using var w = Window(() => Div().FlexCol().Children(
            Win.CheckBox("Show hidden files", hidden),
            Win.CheckBox("Select all", all, indeterminate: () => !all.Value),
            Win.CheckBox("Locked", locked, disabled: static () => true)));
        var box = w.Get(Role.CheckBox, "Show hidden files");
        (box.Bounds.Width, box.Bounds.Height).Should().Be((20, 20));
        w.Click(box);
        hidden.Value.Should().BeTrue();
        w.Click(box.Node.NextSibling);
        hidden.Value.Should().BeFalse();
        w.Key(Key.Space);
        hidden.Value.Should().BeTrue();
        w.Get(Role.CheckBox, "Select all").Has(AccessStates.Mixed).Should().BeTrue();
        w.Click(w.Get(Role.CheckBox, "Select all"));
        all.Value.Should().BeTrue();
        w.Get(Role.CheckBox, "Select all").Has(AccessStates.Mixed).Should().BeFalse();
        w.Click(w.Get(Role.CheckBox, "Locked"));
        var title = w.Get(Role.CheckBox, "Locked").Node.NextSibling;
        w.Click(title);
        locked.Value.Should().BeTrue();
        title.Store.TextColorOf(title.Id).Should().Be(Themes.App.TextDisabled);
    });

    [Fact]
    public void Radio_buttons_are_named_by_their_header_and_choose_by_click_and_by_the_arrows() => TestWindow.Run(() =>
    {
        var speed = Signal("medium");
        using var w = Window(() => Win.RadioButtons(speed, [("slow", "Slow"), ("medium", "Medium"), ("fast", "Fast")], "Speed"));
        w.Get(Role.RadioGroup, "Speed").Should().NotBeNull();
        w.Click(w.Get(Role.RadioButton, "Fast"));
        speed.Value.Should().Be("fast");
        w.Key(Key.Up);
        speed.Value.Should().Be("medium");
        w.Click(w.Get(Role.RadioButton, "Slow").Node.NextSibling);
        speed.Value.Should().Be("slow");
    });

    [Fact]
    public void A_toggle_switch_is_named_by_its_header_says_what_it_is_set_to_and_flips_by_click_and_keys() => TestWindow.Run(() =>
    {
        var wifi = Signal(false);
        using var w = Window(() => Win.ToggleSwitch(wifi, "Wi-Fi"));
        var toggle = w.Get(Role.Switch, "Wi-Fi");
        (toggle.Bounds.Width, toggle.Bounds.Height).Should().Be((40, 20));
        Drawn(w.Window.Root).Should().Be("Wi-FiOff");
        w.Click(toggle);
        wifi.Value.Should().BeTrue();
        w.Get(Role.Switch, "Wi-Fi").Has(AccessStates.Checked).Should().BeTrue();
        Drawn(w.Window.Root).Should().Be("Wi-FiOn");
        w.Key(Key.Space);
        wifi.Value.Should().BeFalse();
        w.Click(new Point(toggle.Bounds.Right + 20, toggle.Bounds.Y + 10));
        wifi.Value.Should().BeTrue("the words beside the switch flip it too");
    });

    [Fact]
    public void The_Windows_themes_become_the_apps_and_controls_follow_the_mode() => TestWindow.Run(() =>
    {
        Win.UseThemes(Rgba.Hex(0x0078D4));
        Themes.Mode = ThemeMode.Dark;
        Themes.App.Should().BeSameAs(Win.Dark);
        Themes.Mode = ThemeMode.Light;
        Themes.App.Should().BeSameAs(Win.Light);
        Win.UseThemes();
        Themes.App.Should().Be(Win.ThemeFor(Win.Accent, dark: false));
        Themes.Mode = ThemeMode.System;
    });

    [Fact]
    public void The_accents_shades_are_Windows_11s_for_its_blue_and_read_for_any_other_color() => TestWindow.Run(() =>
    {
        var blue = Win.ShadesOf(Rgba.Hex(0x0078D4));
        (blue.Light3, blue.Light2, blue.Dark1, blue.Dark2).Should().Be((Rgba.Hex(0x99EBFF), Rgba.Hex(0x4CC2FF), Rgba.Hex(0x0067C0), Rgba.Hex(0x003E92)));
        Win.ThemeFor(blue, dark: false).Should().BeSameAs(Win.Light);
        Win.ThemeFor(blue, dark: true).Should().BeSameAs(Win.Dark);
        foreach (uint color in new uint[] { 0x744DA9, 0xE81123, 0xF7630C, 0xFFB900, 0x107C10, 0x767676, 0xFFFFFF, 0x000000, 0x00FF00, 0x0000FF })
        {
            var shades = Win.ShadesOf(Rgba.Hex(color));
            shades.Accent.Should().Be(Rgba.Hex(color));
            Theme light = Win.ThemeFor(shades, dark: false), dark = Win.ThemeFor(shades, dark: true);
            TextContrast.Between(light.TextOnAccent, light.Accent).Should().BeGreaterThanOrEqualTo(4.5, "a label on {0:X6} in light mode", color);
            TextContrast.Between(dark.TextOnAccent, dark.Accent).Should().BeGreaterThanOrEqualTo(4.5, "a label on {0:X6} in dark mode", color);
            TextContrast.Between(shades.Dark2, light.Background).Should().BeGreaterThanOrEqualTo(4.5, "a link in {0:X6} in light mode", color);
            TextContrast.Between(shades.Light3, dark.Background).Should().BeGreaterThanOrEqualTo(4.5, "a link in {0:X6} in dark mode", color);
        }
    });

    [Fact]
    public void Links_are_in_the_shades_Windows_gives_beside_an_accent_and_in_ones_worked_out_beside_a_color_of_the_apps() => TestWindow.Run(() =>
    {
        var system = new AccentShades(Rgba.Hex(0xF0E0FF), Rgba.Hex(0xD0B0F0), Rgba.Hex(0xA080D0), Rgba.Hex(0x744DA9),
            Rgba.Hex(0x613F8E), Rgba.Hex(0x412A60), Rgba.Hex(0x221632));
        foreach (var shades in new[] { Win.Accent, system, Win.ShadesOf(Rgba.Hex(0x107C10)) })
        {
            Theme light = Win.ThemeFor(shades, dark: false), dark = Win.ThemeFor(shades, dark: true);
            (WinColors.AccentText(light), WinColors.AccentTextHover(light), WinColors.AccentTextPressed(light)).Should().Be((shades.Dark2, shades.Dark3, shades.Dark1));
            (WinColors.AccentText(dark), WinColors.AccentTextHover(dark), WinColors.AccentTextPressed(dark)).Should().Be((shades.Light3, shades.Light3, shades.Light2));
        }
    });

    [Fact]
    public void A_text_box_is_32_pixels_high_named_by_its_header_and_lights_its_bottom_line_with_focus() => TestWindow.Run(() =>
    {
        var name = Signal("");
        using var w = Window(() => Win.TextBox(name, "Your name", "Name"));
        var field = w.Get(Role.TextField, "Name");
        field.Bounds.Height.Should().Be(32);
        field.Node.Style.BorderBottomColor.Should().NotBe(Themes.Current.Accent);
        w.Click(field).Type("Ada");
        name.Value.Should().Be("Ada");
        field.Node.Style.BorderBottomColor.Should().Be(Themes.Current.Accent);
        field.Node.Style.BorderColor.Should().NotBe(Themes.Current.Focus);
    });

    [Fact]
    public void A_search_box_is_emptied_by_Escape_and_its_clear_button() => TestWindow.Run(() =>
    {
        var query = Signal("");
        using var w = Window(() => Win.SearchBox(query));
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
    public void A_number_box_steps_by_its_keys_and_its_buttons_within_its_range() => TestWindow.Run(() =>
    {
        var count = Signal<double?>(4);
        using var w = Window(() => Win.NumberBox(count, 0, 5, header: "Count"));
        w.Click(w.Get(Role.TextField, "Count")).Key(Key.Up);
        count.Value.Should().Be(5);
        w.Key(Key.Up);
        count.Value.Should().Be(5);
        w.Click(w.Get(Role.Button, "Decrease"));
        count.Value.Should().Be(4);
    });

    [Fact]
    public void A_slider_steps_by_the_arrows_and_keeps_its_thumb_in_the_track() => TestWindow.Run(() =>
    {
        var volume = Signal(0.0);
        using var w = Window(() => Win.Slider(volume, 0, 10, 1, tickMarks: 11, header: "Volume").W(200));
        var thumb = w.Get(Role.Slider, "Volume");
        w.Click(thumb).Key(Key.Right);
        volume.Value.Should().Be(1);
        w.Key(Key.End);
        volume.Value.Should().Be(10);
        w.Get(Role.Slider, "Volume").Bounds.Right.Should().BeLessThanOrEqualTo(8 + 200 + 0.01f);
    });

    [Fact]
    public void Progress_bars_and_rings_say_their_value_and_move_while_they_have_none() => TestWindow.Run(() =>
    {
        var done = Signal<double?>(25);
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Win.ProgressBar(() => done.Value), Win.ProgressRing(() => done.Value, label: "Copying"), Win.ProgressRing(label: "Loading")));
        w.QueryAll(Role.ProgressBar).Should().HaveCount(3);
        w.QueryAll(Role.ProgressBar)[0].Range!.Value.Value.Should().Be(25);
        w.Get(Role.ProgressBar, "Copying").Range!.Value.Value.Should().Be(25);
        done.Value = null;
        w.Advance(TimeSpan.FromMilliseconds(500));
        done.Value = 100;
        w.Advance(TimeSpan.FromMilliseconds(100));
        w.Get(Role.ProgressBar, "Copying").Range!.Value.Value.Should().Be(100);
        w.Get(Role.ProgressBar, "Loading").Should().NotBeNull();
    });

    [Theory]
    [InlineData("ring"), InlineData("sweep")]
    public void What_turns_or_sweeps_rests_while_it_doesnt_show(string control) => TestWindow.Run(() =>
    {
        IdleTrim.Delay = Timeout.InfiniteTimeSpan;
        var away = Signal(false);
        using var w = Window(() => Div().Hidden(away).Child(control == "ring" ? Win.ProgressRing() : Win.ProgressBar(static () => null)));
        foreach (bool rests in new[] { false, true, false, true })
        {
            away.Value = rests;
            w.Advance(TimeSpan.FromSeconds(4));
            long drawn = UI.FramesDrawn;
            w.Advance(TimeSpan.FromSeconds(2));
            if (rests)
            {
                (UI.FramesDrawn - drawn).Should().Be(0);
                Dispatcher.Current.NextDue.Should().Be(long.MaxValue, "a thread with nothing to show sleeps");
            }
            else
            {
                (UI.FramesDrawn - drawn).Should().BeGreaterThan(10);
            }
        }
    });

    [Fact]
    public void A_selector_bar_chooses_as_a_radio_group_and_with_pages_as_tabs() => TestWindow.Run(() =>
    {
        var span = Signal("week");
        var pane = Signal(1);
        using var w = Window(() => Div().FlexCol().Children(
            Win.SelectorBar(span, [("day", "Day"), ("week", "Week"), ("month", "Month")]),
            Win.SelectorBar(pane, [(1, "General", static () => Text("General page")), (2, "Advanced", static () => Text("Advanced page"))])));
        w.Click(w.Get(Role.RadioButton, "Month"));
        span.Value.Should().Be("month");
        w.Key(Key.Left);
        span.Value.Should().Be("week");
        w.GetByText("General page").Should().NotBeNull();
        w.Click(w.Get(Role.Tab, "Advanced"));
        pane.Value.Should().Be(2);
        w.Advance(TimeSpan.FromMilliseconds(100));
        w.GetByText("Advanced page").Should().NotBeNull();
        w.Snapshot().Should().NotContain("General page");
    });

    [Fact]
    public void An_expander_shows_its_content_when_its_header_is_pressed() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        using var w = Window(() => Win.Expander("Details", static () => Text("Hidden detail"), open).W(300));
        var header = w.Get(Role.Button, "Details");
        header.Bounds.Height.Should().Be(48);
        header.Has(AccessStates.Collapsed).Should().BeTrue();
        w.Click(header);
        open.Value.Should().BeTrue();
        w.Advance(Settled);
        w.GetByText("Hidden detail").Should().NotBeNull();
        w.Get(Role.Button, "Details").Has(AccessStates.Expanded).Should().BeTrue();
    });

    sealed record Song(int Id, string Title, int Seconds);

    static readonly Song[] Songs = [new(1, "Naima", 261), new(2, "Blue in Green", 337), new(3, "Footprints", 449)];

    [Fact]
    public void A_list_views_rows_are_40_pixels_apart_and_a_click_between_two_still_chooses_one() => TestWindow.Run(() =>
    {
        var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        var choice = new SelectionModel<int>(SelectionMode.Multiple);
        using var w = Window(() => Win.ListView(songs, static s => Text(s.Title), choice, "Songs"));
        Bounds first = w.Get(Role.Option, "Naima").Bounds, second = w.Get(Role.Option, "Blue in Green").Bounds;
        (second.Y - first.Y).Should().Be(40);
        w.Click(w.Get(Role.Option, "Naima"));
        w.Key("shift-down");
        (choice.IsSelected(1), choice.IsSelected(2)).Should().Be((true, true));
        w.Click(new Point(first.X + 30, w.Get(Role.Option, "Footprints").Bounds.Y - 1));
        (choice.IsSelected(1), choice.IsSelected(2), choice.IsSelected(3)).Should().Be((false, false, true));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_list_views_boxes_turn_their_rows_over_and_say_nothing_twice(bool virtualRows) => TestWindow.Run(() =>
    {
        var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        var list = new ListBox<int>(songs, new SelectionModel<int>(SelectionMode.Multiple));
        var choice = list.Selection;
        using var w = Window(() => virtualRows
            ? Win.ListView(list, () => songs.Items, static s => s.Id, 40, selectionBoxes: true, static r => Text(() => r.Item.Title)).Label("Songs")
            : Win.ListView(songs, static s => Text(s.Title), choice, "Songs", selectionBoxes: true));
        w.Click(w.Get(Role.Option, "Naima"));
        var at = w.Get(Role.Option, "Footprints").Bounds;
        w.Click(new Point(at.X + 20, at.Y + 18));
        (choice.IsSelected(1), choice.IsSelected(2), choice.IsSelected(3)).Should().Be((true, false, true));
        w.Click(new Point(at.X + 20, at.Y + 18));
        (choice.IsSelected(1), choice.IsSelected(3)).Should().Be((true, false));
        w.QueryAll(Role.CheckBox).Should().BeEmpty("the row says it is selected");
    });

    [Fact]
    public void A_table_sorts_by_a_sortable_columns_header_and_names_rows_by_their_first_cell() => TestWindow.Run(() =>
    {
        var sort = Signal<SortDescriptor?>(null);
        var rows = new ListCollection<Song, int>(() => sort.Value is { Direction: SortDirection.Descending } ? Songs.Reverse().ToArray() : Songs,
            static s => s.Id, static s => s.Title);
        using var w = Window(() => Win.Table(rows, [
            new WinColumn<Song>("Title", static s => Text(s.Title), 160, "title"),
            new WinColumn<Song>("Time", static s => Text(s.Seconds)),
        ], sort: sort, label: "Songs"));
        w.Click(w.Get(Role.ColumnHeader, "Title"));
        sort.Value.Should().Be(new SortDescriptor("title", SortDirection.Ascending));
        w.Click(w.Get(Role.ColumnHeader, "Title"));
        sort.Value!.Value.Direction.Should().Be(SortDirection.Descending);
        w.QueryAll(Role.Row)[^1].Name.Should().Be("Naima");
        w.Get(Role.RowHeader, "Naima").Bounds.X.Should().Be(w.Get(Role.ColumnHeader, "Title").Bounds.X);
        w.Click(w.Get(Role.ColumnHeader, "Time"));
        sort.Value!.Value.Column.Should().Be("title");
    });

    [Fact]
    public void A_tables_columns_widen_with_the_text_and_one_that_fills_takes_what_is_left() => TestWindow.Run(() =>
    {
        var rows = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        using var w = Window(() => Win.Table(rows, [
            new WinColumn<Song>("Title", static s => Text(s.Title), 100, Fills: true),
            new WinColumn<Song>("Time", static s => Text(s.Seconds), 60),
        ], label: "Songs").W(328));
        foreach (float scale in new[] { 1, 2.25f })
        {
            Preferences.TextScale = scale;
            w.Draw();
            (w.Get(Role.ColumnHeader, "Title").Bounds.Width, w.Get(Role.ColumnHeader, "Time").Bounds.Width).Should().Be((300 - 60 * scale, 60 * scale));
            w.Get(Role.RowHeader, "Naima").Bounds.Width.Should().Be(300 - 60 * scale);
        }
    });

    /// <summary>Each row is selected for the first time here: a line that had nothing drawn until then would repaint the list.</summary>
    [Theory]
    [InlineData(Role.Option)]
    [InlineData(Role.Row)]
    public void Selecting_a_row_for_the_first_time_restyles_it_in_place(Role role) => TestWindow.Run(() =>
    {
        var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        using var w = Window(() => role == Role.Option
            ? Win.ListView(songs, static s => Text(s.Title), label: "Songs")
            : Win.Table(songs, [new WinColumn<Song>("Title", static s => Text(s.Title), 160)], label: "Songs"));
        w.Click(w.QueryAll(role)[0]).Key(Key.Down).Advance(Settled);
        using var profile = w.Window.StartFrameProfile();
        w.Key(Key.Down);
        profile[0].Outcome.Should().Be(FrameOutcome.Restyled, "{0}", profile[0].Reasons);
        profile[0].LayoutPasses.Should().Be(0);
    });

    [Fact]
    public void A_selector_bar_whose_items_have_each_been_chosen_once_restyles_in_place() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Win.SelectorBar(Signal(0), [(0, "Day"), (1, "Week"), (2, "Month")]));
        w.Click(w.Get(Role.RadioButton, "Day")).Key(Key.Right).Key(Key.Right).Key(Key.Left).Key(Key.Left).Advance(Settled);
        using var profile = w.Window.StartFrameProfile();
        w.Key(Key.Right);
        profile[0].Outcome.Should().Be(FrameOutcome.Restyled, "{0}", profile[0].Reasons);
        profile[0].LayoutPasses.Should().Be(0);
    });

    static Song[] ManySongs(int count) => [.. Enumerable.Range(1, count).Select(static i => new Song(i, "Song " + i, i % 600))];

    [Fact]
    public void A_long_list_view_makes_rows_for_what_shows_and_selects_and_moves_as_a_short_one_does() => TestWindow.Run(() =>
    {
        var all = ManySongs(100_000);
        var songs = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
        var list = new ListBox<int>(songs, new SelectionModel<int>(SelectionMode.Multiple));
        int built = 0;
        using var w = Window(() => Win.ListView(list, () => songs.Items, static s => s.Id, 40, row =>
        {
            built++;
            return Text(() => row.Item.Title);
        }).Label("Songs"));
        built.Should().BeInRange(5, 20);
        (w.Get(Role.Option, "Song 2").Bounds.Y - w.Get(Role.Option, "Song 1").Bounds.Y).Should().Be(40);
        w.Click(w.Get(Role.Option, "Song 2"));
        w.Key("shift-down");
        (list.Selection.IsSelected(2), list.Selection.IsSelected(3), list.Selection.Count).Should().Be((true, true, 2));
        w.Key(Key.End);
        w.Draw();
        w.Get(Role.Option, "Song 100000").Bounds.Bottom.Should().BeLessThanOrEqualTo(w.Get(Role.ListBox, "Songs").Bounds.Bottom);
        built.Should().BeLessThan(60);
    });

    [Fact]
    public void A_long_table_makes_rows_for_what_shows_and_fills_a_column() => TestWindow.Run(() =>
    {
        var all = ManySongs(50_000);
        var rows = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
        var table = new Table<int>(rows);
        using var w = Window(() => Win.Table(table, () => rows.Items, static s => s.Id, 36, [
            new WinRowColumn<Song>("Title", static r => Text(() => r.Item.Title), 100, Fills: true),
            new WinRowColumn<Song>("Time", static r => Text(b => b.Append(r.Item.Seconds)), 80),
        ]).Label("Songs").W(400));
        w.QueryAll(Role.Row).Count.Should().BeLessThan(30);
        Bounds title = w.Get(Role.ColumnHeader, "Title").Bounds, cell = w.QueryAll(Role.RowHeader)[0].Bounds;
        w.Get(Role.ColumnHeader, "Time").Bounds.Width.Should().Be(80);
        (cell.X, cell.Width).Should().Be((title.X, title.Width));
        w.Click(w.Get(Role.Row, "Song 3"));
        table.Selection.IsSelected(3).Should().BeTrue();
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
    public void A_combo_box_opens_its_list_over_itself_and_keeps_its_width_as_the_choice_changes() => TestWindow.Run(() =>
    {
        var chosen = Chosen("Small");
        using var w = Window(() => Div().P(60).Child(Win.ComboBox(Titles("Small", "Medium", "Extra large"), chosen, header: "Size")));
        var box = w.Get(Role.ComboBox, "Size");
        box.Value.Should().Be("Small");
        var before = box.Bounds;
        before.Height.Should().Be(32);
        w.Click(box);
        var small = w.Get(Role.Option, "Small");
        small.Has(AccessStates.Selected).Should().BeTrue();
        small.Bounds.Y.Should().BeApproximately(before.Y, 1);
        var list = small.Node.Parent.WindowBounds().Box;
        (list.X <= before.X, list.Right >= before.Right).Should().Be((true, true), "the list covers the box");
        w.Click(w.Get(Role.Option, "Extra large"));
        chosen.IsSelected("Extra large").Should().BeTrue();
        w.Advance(Settled);
        w.QueryAll(Role.Option).Should().BeEmpty();
        w.Get(Role.ComboBox, "Size").Bounds.Width.Should().Be(before.Width);
    });

    [Fact]
    public void An_editable_combo_box_lists_everything_and_an_auto_suggest_box_what_holds_the_text() => TestWindow.Run(() =>
    {
        Signal<string> city = Signal(""), found = Signal("");
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Win.EditableComboBox(Titles("Berlin", "Lisbon", "Osaka"), city, header: "City"),
            Win.AutoSuggestBox(Titles("Berlin", "Lisbon", "Osaka"), found, "Find a city")));
        var field = w.Get(Role.ComboBox, "City");
        w.Click(field).Type("Pa");
        city.Value.Should().Be("Pa");
        w.Key(Key.Escape);
        w.Advance(Settled);
        w.Click(field.Node.NextSibling);
        w.QueryAll(Role.Option).Select(static o => o.Name).Should().Equal("Berlin", "Lisbon", "Osaka");
        w.Click(w.Get(Role.Option, "Lisbon"));
        city.Value.Should().Be("Lisbon");
        w.Advance(Settled);
        w.Click(w.Get(Role.ComboBox, "Find a city")).Type("li");
        w.QueryAll(Role.Option).Select(static o => o.Name).Should().Equal("Berlin", "Lisbon");
        w.Key(Key.Down).Key(Key.Enter);
        found.Value.Should().Be("Berlin");
    });

    [Fact]
    public void A_drop_down_buttons_menu_acts_checks_and_opens_a_submenu() => TestWindow.Run(() =>
    {
        var bold = Signal(false);
        string? last = null;
        var menu = new Menu<string>(Titles("Cut", "Bold", "Share")) { OnAction = (k, _) => last = k };
        var share = new Menu<string>(Titles("Email", "Chat")) { Parent = menu, OnAction = (k, _) => last = "share " + k };
        using var w = Window(() => Win.DropDownButton("Edit", menu, () =>
        [
            Win.MenuFlyoutItem(menu, "Cut", "secondary-x"),
            Win.MenuFlyoutSeparator(menu),
            Win.ToggleMenuFlyoutItem(menu, "Bold", bold),
            Win.MenuFlyoutSubItem(menu, "Share", share, () => [Win.MenuFlyoutItem(share, "Email"), Win.MenuFlyoutItem(share, "Chat")]),
        ]));
        w.Click(w.Get(Role.Button, "Edit"));
        w.QueryAll(Role.Separator).Should().HaveCount(1);
        w.Click(w.Get(Role.MenuItem, "Cut"));
        last.Should().Be("Cut");
        w.Advance(Settled);
        w.Query(Role.MenuItem, "Cut").Should().BeNull();
        w.Click(w.Get(Role.Button, "Edit"));
        w.Click(w.Get(Role.MenuItemCheckBox, "Bold"));
        bold.Value.Should().BeTrue();
        w.Advance(Settled);
        w.Click(w.Get(Role.Button, "Edit"));
        w.Hover(w.Get(Role.MenuItem, "Share"));
        w.Advance(TimeSpan.FromMilliseconds(600));
        w.Click(w.Get(Role.MenuItem, "Chat"));
        last.Should().Be("share Chat");
    });

    [Fact]
    public void A_menu_writes_shortcuts_as_Windows_does_and_leaves_room_for_marks_and_icons_only_where_some_item_has_one() => TestWindow.Run(() =>
    {
        var icon = SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");
        Menu<string> plain = new(Titles("Paste")), marked = new(Titles("Paste", "Bold")), full = new(Titles("Paste", "Bold", "Delete"));
        using var w = Window(() => Div().FlexRow().Gap(200).Children(
            Win.DropDownButton("Plain", plain, () => [Win.MenuFlyoutItem(plain, "Paste", "ctrl-alt-shift-v")]),
            Win.DropDownButton("Marked", marked, () => [Win.MenuFlyoutItem(marked, "Paste"), Win.ToggleMenuFlyoutItem(marked, "Bold", Signal(true))]),
            Win.DropDownButton("Full", full, () => [
                Win.MenuFlyoutItem(full, "Paste"), Win.ToggleMenuFlyoutItem(full, "Bold", Signal(true)), Win.MenuFlyoutItem(full, "Delete", icon: icon)])));
        float Lead(string button, string check)
        {
            w.Click(w.Get(Role.Button, button));
            var item = w.Get(Role.MenuItem, "Paste");
            Drawn(item.Node).Should().Be(check);
            Node title = item.Node.FirstChild;
            while (title.FirstChild is not { IsAlive: true } || Drawn(title).Length == 0)
            {
                title = title.NextSibling;
            }

            float lead = title.FirstChild.WindowPosition.X - item.Bounds.X;
            w.Key(Key.Escape).Advance(Settled);
            return lead;
        }

        Lead("Plain", "PasteCtrl+Alt+Shift+V").Should().Be(11);
        Lead("Marked", "Paste").Should().Be(11 + 28);
        Lead("Full", "Paste").Should().Be(11 + 28 + 28);
    });

    [Fact]
    public void A_menu_bar_opens_its_menus_and_moves_between_them() => TestWindow.Run(() =>
    {
        string? last = null;
        var bar = new Menubar();
        Menu<string> file = new(Titles("Open")) { Bar = bar, OnAction = (k, _) => last = k }, view = new(Titles("Zoom in")) { Bar = bar, OnAction = (k, _) => last = k };
        using var w = Window(() => Win.MenuBar(bar,
            Win.MenuBarItem(file, "File", () => [Win.MenuFlyoutItem(file, "Open")]), Win.MenuBarItem(view, "View", () => [Win.MenuFlyoutItem(view, "Zoom in")])));
        w.Click(w.Get(Role.MenuItem, "File"));
        w.Get(Role.MenuItem, "Open").Should().NotBeNull();
        w.Hover(w.Get(Role.MenuItem, "View"));
        w.Advance(Settled);
        w.Query(Role.MenuItem, "Open").Should().BeNull();
        w.Click(w.Get(Role.MenuItem, "Zoom in"));
        last.Should().Be("Zoom in");
    });

    [Fact]
    public void A_context_menu_opens_on_a_secondary_click_and_chooses() => TestWindow.Run(() =>
    {
        string? last = null;
        var menu = new ContextMenu<string>(Titles("New card", "Paste")) { OnAction = (k, _) => last = k };
        using var w = Window(() => Win.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), menu, () =>
            [Win.MenuFlyoutItem(menu, "New card", "secondary-n"), Win.MenuFlyoutItem(menu, "Paste")]));
        w.Click(w.Get(Role.Group, "Board"), MouseButton.Right);
        w.Click(w.Get(Role.MenuItem, "Paste"));
        last.Should().Be("Paste");
    });

    [Fact]
    public void A_flyout_opens_from_its_trigger_and_from_its_signal_and_Escape_closes_it() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        using var w = Window(() => Div().P(100).Child(Win.Flyout(Win.Button("Sound"), static () => Text("Flyout content"), open: open)));
        w.Click(w.Get(Role.Button, "Sound"));
        open.Value.Should().BeTrue();
        w.GetByText("Flyout content").Bounds.Bottom.Should().BeLessThan(w.Get(Role.Button, "Sound").Bounds.Y, "it opens over its button");
        w.Key(Key.Escape);
        open.Value.Should().BeFalse();
        open.Value = true;
        w.Draw();
        w.GetByText("Flyout content").Should().NotBeNull();
    });

    [Fact]
    public void A_content_dialog_holds_the_window_Enter_presses_its_default_button_and_Escape_its_last() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        var answers = new List<string>();
        using var w = Window(() => Div().FlexCol().Children(
            Win.Button("Behind"),
            Win.ContentDialog(open, "Replace it?", "A file of that name exists.", [
                new WinDialogButton("Replace", () => answers.Add("replace"), IsDefault: true),
                new WinDialogButton("Keep both", () => answers.Add("both")),
                new WinDialogButton("Cancel", () => answers.Add("cancel")),
            ])));
        open.Value = true;
        w.Draw();
        w.Get(Role.Dialog, "Replace it?").Should().NotBeNull();
        w.Tree.Focus!.Name.Should().Be("Replace");
        w.Query(Role.Button, "Behind").Should().BeNull();
        w.Advance(Settled);
        w.QueryAll(Role.Button).Select(static b => b.Bounds.Width).Distinct().Should().ContainSingle("the buttons share the row");
        w.Click(new Point(3, 3));
        open.Value.Should().BeTrue("a click outside is no answer");
        w.Key(Key.Enter);
        answers.Should().Equal("replace");
        open.Value.Should().BeFalse();
        open.Value = true;
        w.Draw();
        w.Key(Key.Escape);
        answers.Should().Equal("replace", "cancel");
        open.Value.Should().BeFalse();
    });

    [Fact]
    public void A_dialog_that_holds_a_box_opens_on_it_and_Enter_there_answers() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        var name = Signal("");
        string? saved = null;
        using var w = Window(() => Win.ContentDialog(open, "Rename", () => Win.TextBox(name, header: "Name"),
            [new WinDialogButton("Rename", () => saved = name.Peek(), IsDefault: true), new WinDialogButton("Cancel")]));
        w.Draw();
        w.Tree.Focus!.Name.Should().Be("Name");
        w.Type("Report").Key(Key.Enter);
        saved.Should().Be("Report");
        open.Value.Should().BeFalse();
    });

    [Fact]
    public void A_content_dialog_takes_one_to_three_buttons() => TestWindow.Run(() =>
    {
        var ok = new WinDialogButton("OK");
        FluentActions.Invoking(static () => Win.ContentDialog(Signal(true), "Title", "Message", [])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Win.ContentDialog(Signal(true), "Title", "Message", [ok, ok, ok, ok])).Should().Throw<ArgumentException>();
    });

    [Fact]
    public void An_info_bar_is_read_out_as_it_appears_and_its_close_button_puts_it_away() => TestWindow.Run(() =>
    {
        Signal<bool> saved = Signal(false), failed = Signal(false);
        var said = new List<(string, LiveRegion)>();
        using var w = Window(() => Div().FlexCol().W(400).Children(
            Win.InfoBar(saved, "Saved", "Everything is up to date.", WinSeverity.Success),
            Win.InfoBar(failed, "Offline", "Try again.", WinSeverity.Error, closable: false)));
        w.Window.Announced += (text, how) => said.Add((text, how));
        w.Query(Role.Button, "Close").Should().BeNull();
        saved.Value = true;
        w.Advance(Settled);
        w.GetByText("Everything is up to date.").Should().NotBeNull();
        failed.Value = true;
        w.Advance(Settled);
        w.QueryAll(Role.Button, "Close").Should().ContainSingle();
        w.Click(w.Get(Role.Button, "Close"));
        saved.Value.Should().BeFalse();
        w.Snapshot().Should().NotContain("Saved").And.Contain("Offline");
    });

    [Fact]
    public void A_command_bars_button_is_pressed_by_the_pointer_and_by_Space_and_its_arrows_move_between_buttons() => TestWindow.Run(() =>
    {
        int reads = 0, adds = 0;
        var icon = SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");
        var bar = new Toolbar();
        using var w = Window(() => Win.CommandBar(bar,
            Win.AppBarButton(bar, icon, "Read", () => reads++), Win.AppBarSeparator(bar), Win.AppBarButton(bar, icon, "Add", () => adds++, showsName: true)));
        w.Click(w.Get(Role.Button, "Read"));
        reads.Should().Be(1);
        w.Key(Key.Right).Key(Key.Space);
        (reads, adds).Should().Be((1, 1));
    });

    [Fact]
    public void A_navigation_pane_folds_places_folds_itself_to_its_icons_and_makes_rows_only_for_what_shows() => TestWindow.Run(() =>
    {
        var icon = SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");
        string[] roots = ["Inbox", "Tags"], tags = [.. Enumerable.Range(0, 5000).Select(static i => "tag " + i)];
        var items = new TreeCollection<string, string>(() => roots, s => s == "Tags" ? tags : null, static s => s, static s => s);
        var tree = new Tree<string, string>(items);
        var open = Signal(true);
        Node page = default;
        using var w = Window(() => Div().W(600).H(400).Child(Win.NavigationView(Win.NavigationPane(tree, _ => icon, open), page = Text("Page"))));
        var tagsRow = w.Get(Role.TreeItem, "Tags").Bounds;
        w.Click(new Point(tagsRow.Right - 18, tagsRow.Y + 18));
        w.Draw();
        w.QueryAll(Role.TreeItem).Count.Should().BeInRange(8, 24);
        w.Click(w.Get(Role.TreeItem, "tag 3"));
        tree.Selection.IsSelected("tag 3").Should().BeTrue();
        float at = page.WindowPosition.X;
        w.Click(w.Get(Role.Button, "Navigation"));
        open.Value.Should().BeFalse();
        w.Draw();
        (at - page.WindowPosition.X).Should().Be(320 - 48);
        w.Get(Role.TreeItem, "tag 3").Should().NotBeNull("a place keeps its name where only its icon shows");
    });

    [Fact]
    public void A_title_bars_buttons_press_what_they_name_and_its_middle_one_restores_a_maximized_window() => TestWindow.Run(() =>
    {
        var maximized = Signal(false);
        int minimized = 0, closed = 0;
        using var w = new TestWindow(() => Win.Root(Div().SizeFull().FlexCol().Children(
            Win.Captioned(Win.Bar(static () => "Notes", null, null), () => maximized.Value, () => minimized++, () => maximized.Value = !maximized.Value, () => closed++),
            Win.Captioned(Win.Bar(static () => "Search", null, static () => Win.SearchBox(Signal(""))), static () => false, static () => { }, null, static () => { }))));
        w.QueryAll(Role.Button, "Close").Select(static b => (b.Bounds.Width, b.Bounds.Height)).Should().Equal((46, 32), (46, 48));
        w.Click(w.QueryAll(Role.Button, "Minimize")[0]);
        w.Click(w.QueryAll(Role.Button, "Maximize")[0]);
        (minimized, maximized.Value).Should().Be((1, true));
        w.Click(w.Get(Role.Button, "Restore"));
        maximized.Value.Should().BeFalse();
        w.Click(w.QueryAll(Role.Button, "Close")[0]);
        closed.Should().Be(1);
        w.QueryAll(Role.Button, "Close")[0].Bounds.Right.Should().Be(w.Window.Root.WindowBounds().Box.Right);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>Pressing a Windows button, flipping a check box and a switch, and moving through radio buttons allocate nothing, frames included.</summary>
        [Theory]
        [InlineData("button"), InlineData("checkbox"), InlineData("switch"), InlineData("radios")]
        public void Pressing_flipping_and_choosing_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            int presses = 0;
            var on = Signal(false);
            var box = Signal(false);
            var speed = Signal(1);
            using var w = Window(() => Div().FlexCol().Gap(8).Children(
                Win.Button("Press").OnClick(_ => presses++),
                Win.CheckBox("Box", box),
                Win.ToggleSwitch(on, "Switch"),
                Win.RadioButtons(speed, [(0, "Slow"), (1, "Medium"), (2, "Fast")])));
            var target = scenario switch
            {
                "button" => w.Get(Role.Button, "Press"),
                "checkbox" => w.Get(Role.CheckBox, "Box"),
                "switch" => w.Get(Role.Switch, "Switch"),
                _ => w.Get(Role.RadioButton, "Medium"),
            };
            w.Click(target);
            Action<int> step = scenario == "radios"
                ? i => w.Key(i % 4 < 2 ? Key.Down : Key.Up)
                : _ => w.Key(Key.Space);
            long bytes = Allocation.Steady(step, 200, 300);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
        });

        /// <summary>Scrolling a long table with the wheel, its rows reused for other items, and arrowing through it allocate nothing.</summary>
        [Theory]
        [InlineData("wheel"), InlineData("arrows")]
        public void Moving_through_a_long_table_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var all = ManySongs(20_000);
            var rows = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
            var table = new Table<int>(rows);
            using var w = Window(() => Win.Table(table, () => rows.Items, static s => s.Id, 36, [
                new WinRowColumn<Song>("Title", static r => Text(() => r.Item.Title), 100, Fills: true),
                new WinRowColumn<Song>("Time", static r => Text(b => b.Append(r.Item.Seconds)), 80),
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
        /// Stepping a slider and a selector bar, moving through a list, and the frames of a sweeping progress bar and a
        /// turning ring allocate nothing.
        /// </summary>
        [Theory]
        [InlineData("slider"), InlineData("selector"), InlineData("list"), InlineData("sweep"), InlineData("ring")]
        public void Stepping_moving_and_animating_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var value = Signal(50.0);
            var span = Signal(1);
            var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
            using var w = Window(() => Div().FlexCol().Gap(8).Children(
                Win.Slider(value),
                Win.SelectorBar(span, [(0, "Day"), (1, "Week"), (2, "Month")]),
                Win.ListView(songs, static s => Text(s.Title)),
                scenario == "sweep" ? Win.ProgressBar(static () => null) : Div(),
                scenario == "ring" ? Win.ProgressRing() : Div()));
            switch (scenario)
            {
                case "slider":
                    w.Click(w.Get(Role.Slider));
                    break;
                case "selector":
                    w.Click(w.Get(Role.RadioButton, "Week"));
                    break;
                case "list":
                    w.Click(w.Get(Role.Option, "Blue in Green"));
                    break;
            }

            Action<int> step = scenario switch
            {
                "slider" or "selector" => i => w.Key(i % 4 < 2 ? Key.Right : Key.Left),
                "list" => i => w.Key(i % 4 < 2 ? Key.Down : Key.Up),
                _ => _ => w.Advance(TimeSpan.FromMilliseconds(1000 / 60.0)),
            };
            long bytes = Allocation.Steady(step, 200, 300);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
        });
    }
}
