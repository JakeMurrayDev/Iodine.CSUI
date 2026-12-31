using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The Linux skin's controls, driven as a person would: each is the headless control underneath, so these check what the
/// skin adds (names, roles, which keys press what, sizes) and that the look it binds costs nothing per interaction.
/// </summary>
public class AdwSkinTests
{
    static TestWindow Window(Func<Node> build) => new(() => Adw.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8).Child(build())));

    static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(400);

    static SvgDocument Icon() => SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");

    static float Opacity(Node node) => node.Store.EffectsRef(node.Id).Opacity;

    [Fact]
    public void A_button_is_34_pixels_high_and_Space_and_Enter_press_it() => TestWindow.Run(() =>
    {
        int saves = 0, offs = 0;
        using var w = Window(() => Div().FlexRow().Gap(8).Children(
            Adw.Button("Save", AdwButtonStyle.Suggested).OnClick(_ => saves++),
            Adw.Button("Off", disabled: static () => true).OnClick(_ => offs++),
            Adw.Button(Svg(Icon()).Size(16), AdwButtonStyle.Flat, null).Label("Add")));
        var save = w.Get(Role.Button, "Save");
        save.Bounds.Height.Should().Be(34);
        w.Click(save);
        w.Key(Key.Space);
        w.Key(Key.Enter);
        saves.Should().Be(3);
        w.Click(w.Get(Role.Button, "Off"));
        offs.Should().Be(0);
        w.Get(Role.Button, "Off").Has(AccessStates.Disabled).Should().BeTrue();
        Bounds add = w.Get(Role.Button, "Add").Bounds;
        (add.Width, add.Height).Should().Be((34, 34));
    });

    [Fact]
    public void Enter_presses_the_default_button_from_an_entry() => TestWindow.Run(() =>
    {
        int saves = 0;
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Adw.Entry(Signal(""), label: "Name"),
            Adw.Button("Save", AdwButtonStyle.Suggested).DefaultButton().OnClick(_ => saves++)));
        w.Click(w.Get(Role.TextField, "Name")).Key(Key.Enter);
        saves.Should().Be(1);
    });

    [Fact]
    public void A_suggested_button_is_filled_with_the_accent_and_what_is_disabled_is_half_as_strong() => TestWindow.Run(() =>
    {
        Adw.UseThemes(AdwAccent.Blue);
        Themes.Mode = ThemeMode.Light;
        using var w = Window(static () => Div().FlexRow().Gap(8).Children(
            Adw.Button("Save", AdwButtonStyle.Suggested), Adw.Button("Cancel"),
            Adw.Button("Off", disabled: static () => true), Adw.Button("Faint", AdwButtonStyle.Flat, static () => true)));
        Node save = w.Get(Role.Button, "Save").Node, cancel = w.Get(Role.Button, "Cancel").Node;
        save.Style.Background.Should().Be(Rgba.Hex(0x3584E4));
        cancel.Style.Background.Should().Be(AdwColors.Share10(Themes.App));
        w.Hover(cancel).Advance(Settled);
        cancel.Style.Background.Should().Be(AdwColors.Share15(Themes.App));
        w.Press(cancel).Advance(Settled);
        cancel.Style.Background.Should().Be(AdwColors.Share30(Themes.App));
        w.Release();
        Opacity(save).Should().Be(1);
        Opacity(w.Get(Role.Button, "Off").Node).Should().Be(0.5f);
        Opacity(w.Get(Role.Button, "Faint").Node).Should().BeApproximately(0.3f, 0.001f);
    });

    [Fact]
    public void A_toggle_button_stays_pressed_and_a_link_button_is_a_button() => TestWindow.Run(() =>
    {
        var bold = Signal(false);
        int followed = 0;
        using var w = Window(() => Div().FlexRow().Children(Adw.ToggleButton("Bold", bold), Adw.LinkButton("More").OnClick(_ => followed++)));
        w.Click(w.Get(Role.Button, "Bold"));
        bold.Value.Should().BeTrue();
        w.Key(Key.Space);
        bold.Value.Should().BeFalse();
        w.Click(w.Get(Role.Button, "More"));
        followed.Should().Be(1);
    });

    [Fact]
    public void A_check_button_flips_by_its_box_its_title_and_Space_and_says_when_it_is_mixed() => TestWindow.Run(() =>
    {
        var hidden = Signal(false);
        var all = Signal(false);
        var locked = Signal(true);
        using var w = Window(() => Div().FlexCol().Children(
            Adw.CheckButton("Show hidden files", hidden),
            Adw.CheckButton("Select all", all, indeterminate: () => !all.Value),
            Adw.CheckButton("Locked", locked, disabled: static () => true)));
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
        Opacity(title).Should().Be(0.5f);
    });

    [Fact]
    public void Radio_buttons_choose_by_click_by_title_and_by_the_arrows() => TestWindow.Run(() =>
    {
        var speed = Signal("medium");
        using var w = Window(() => Adw.RadioButtons(speed, [("slow", "Slow"), ("medium", "Medium"), ("fast", "Fast")], "Speed"));
        w.Get(Role.RadioGroup, "Speed").Should().NotBeNull();
        w.Click(w.Get(Role.RadioButton, "Fast"));
        speed.Value.Should().Be("fast");
        w.Key(Key.Up);
        speed.Value.Should().Be("medium");
        w.Click(w.Get(Role.RadioButton, "Slow").Node.NextSibling);
        speed.Value.Should().Be("slow");
    });

    [Fact]
    public void A_switch_is_46_by_26_pixels_and_flips_by_click_and_keys() => TestWindow.Run(() =>
    {
        var wifi = Signal(false);
        using var w = Window(() => Adw.Switch(wifi, "Wi-Fi"));
        var toggle = w.Get(Role.Switch, "Wi-Fi");
        (toggle.Bounds.Width, toggle.Bounds.Height).Should().Be((46, 26));
        w.Click(toggle);
        wifi.Value.Should().BeTrue();
        w.Get(Role.Switch, "Wi-Fi").Has(AccessStates.Checked).Should().BeTrue();
        w.Key(Key.Space);
        wifi.Value.Should().BeFalse();
    });

    [Fact]
    public void Adwaitas_themes_become_the_apps_and_controls_follow_the_mode() => TestWindow.Run(() =>
    {
        Adw.UseThemes(AdwAccent.Blue);
        Themes.Mode = ThemeMode.Dark;
        Themes.App.Should().BeSameAs(Adw.Dark);
        Themes.Mode = ThemeMode.Light;
        Themes.App.Should().BeSameAs(Adw.Light);
        Adw.UseThemes();
        Themes.App.Should().Be(Adw.ThemeFor(Adw.Accent, dark: false));
        Themes.Mode = ThemeMode.System;
    });

    [Fact]
    public void Each_accent_is_GNOMEs_color_and_writes_in_a_shade_that_reads_on_the_page() => TestWindow.Run(() =>
    {
        uint[] colors = [0x3584E4, 0x2190A4, 0x3A944A, 0xC88800, 0xED5B00, 0xE62D42, 0xD56199, 0x9141AC, 0x6F8396];
        Enum.GetValues<AdwAccent>().Should().HaveCount(colors.Length);
        foreach (var accent in Enum.GetValues<AdwAccent>())
        {
            Theme light = Adw.ThemeFor(accent, dark: false), dark = Adw.ThemeFor(accent, dark: true);
            (light.Accent, dark.Accent).Should().Be((Rgba.Hex(colors[(int)accent]), Rgba.Hex(colors[(int)accent])));
            (light.IsDark, dark.IsDark).Should().Be((false, true));
            TextContrast.Between(AdwColors.Written(light), light.Background).Should().BeGreaterThanOrEqualTo(4.5, "a link in {0} in light mode", accent);
            TextContrast.Between(AdwColors.Written(dark), dark.Background).Should().BeGreaterThanOrEqualTo(4.5, "a link in {0} in dark mode", accent);
        }

        Adw.ThemeFor(AdwAccent.Blue, dark: false).Should().BeSameAs(Adw.Light);
        Adw.ThemeFor(AdwAccent.Blue, dark: true).Should().BeSameAs(Adw.Dark);
        FluentActions.Invoking(static () => Adw.ThemeFor((AdwAccent)9, dark: true)).Should().Throw<ArgumentOutOfRangeException>();
    });

    [Theory]
    [InlineData(0x3584E4, AdwAccent.Blue), InlineData(0x2190A4, AdwAccent.Teal), InlineData(0x3A944A, AdwAccent.Green)]
    [InlineData(0xC88800, AdwAccent.Yellow), InlineData(0xED5B00, AdwAccent.Orange), InlineData(0xE62D42, AdwAccent.Red)]
    [InlineData(0xD56199, AdwAccent.Pink), InlineData(0x9141AC, AdwAccent.Purple), InlineData(0x6F8396, AdwAccent.Slate)]
    [InlineData(0x3DAEE9, AdwAccent.Blue), InlineData(0x808080, AdwAccent.Slate), InlineData(0x000000, AdwAccent.Slate)]
    [InlineData(0x00FF00, AdwAccent.Green), InlineData(0xFF0000, AdwAccent.Red), InlineData(0xFFFF00, AdwAccent.Yellow)]
    public void A_color_from_the_desktop_gives_the_nearest_of_GNOMEs_accents(int color, AdwAccent accent) =>
        Accents.Nearest(Rgba.Hex((uint)color)).Should().Be(accent);

    [Fact]
    public void An_entry_is_34_pixels_high_named_by_its_label_and_keeps_its_edge_as_it_gains_and_loses_focus() => TestWindow.Run(() =>
    {
        var name = Signal("");
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Adw.Entry(name, "Your name", "Name"), Adw.Entry(Signal(""), "Placeholder"), Adw.Entry(Signal("Off"), label: "Off", disabled: static () => true)));
        var field = w.Get(Role.TextField, "Name");
        field.Bounds.Height.Should().Be(34);
        var edge = field.Node.Style.Shadow;
        w.Click(field).Type("Ada");
        name.Value.Should().Be("Ada");
        w.Click(w.Get(Role.TextField, "Placeholder"));
        field.Node.Style.Shadow.Should().Be(edge);
        field.Node.Style.BorderWidths.Top.Should().Be(0, "a field colors its own border as focus moves, so the skin draws the edge otherwise");
        w.Get(Role.TextField, "Off").Has(AccessStates.Disabled).Should().BeTrue();
    });

    [Fact]
    public void A_text_view_takes_several_lines() => TestWindow.Run(() =>
    {
        var notes = Signal("");
        using var w = Window(() => Adw.TextView(notes, label: "Notes", rows: 3));
        w.Click(w.QueryAll(Role.TextArea, "Notes").Single()).Type("One").Key(Key.Enter).Type("Two");
        notes.Value.Should().Be("One\nTwo");
    });

    [Fact]
    public void A_search_entry_is_emptied_by_Escape_and_its_clear_button() => TestWindow.Run(() =>
    {
        var query = Signal("");
        using var w = Window(() => Adw.SearchEntry(query));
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
    public void A_spin_button_steps_by_its_keys_and_its_buttons_within_its_range() => TestWindow.Run(() =>
    {
        var count = Signal<double?>(4);
        using var w = Window(() => Adw.SpinButton(count, 0, 5, label: "Count"));
        w.Click(w.Get(Role.TextField, "Count")).Key(Key.Up);
        count.Value.Should().Be(5);
        w.Key(Key.Up);
        count.Value.Should().Be(5);
        w.Click(w.Get(Role.Button, "Decrease"));
        count.Value.Should().Be(4);
        w.Get(Role.Button, "Decrease").Bounds.X.Should().BeLessThan(w.Get(Role.Button, "Increase").Bounds.X, "GTK puts minus before plus");
    });

    [Fact]
    public void A_scale_steps_by_the_arrows_and_keeps_its_knob_inside_its_width() => TestWindow.Run(() =>
    {
        var volume = Signal(0.0);
        using var w = Window(() => Adw.Scale(volume, 0, 10, 1, marks: 11, label: "Volume").W(200));
        w.Click(w.Get(Role.Slider, "Volume")).Key(Key.Right);
        volume.Value.Should().Be(1);
        w.Key(Key.End);
        volume.Value.Should().Be(10);
        w.Get(Role.Slider, "Volume").Bounds.Right.Should().BeLessThanOrEqualTo(8 + 200 + 0.01f);
        w.Key(Key.Home);
        w.Get(Role.Slider, "Volume").Bounds.X.Should().BeGreaterThanOrEqualTo(8 - 0.01f);
    });

    [Fact]
    public void Page_Up_moves_a_scale_by_whole_steps() => TestWindow.Run(() =>
    {
        var volume = Signal(0.0);
        using var w = Window(() => Adw.Scale(volume, 0, 25, 2, label: "Volume").W(200));
        w.Get(Role.Slider, "Volume").Node.Focus();
        w.Key(Key.PageUp);
        volume.Value.Should().Be(2, "a tenth of the range is 2.5, and a step is 2");
    });

    [Fact]
    public void Progress_bars_say_their_value_and_move_while_they_have_none_and_a_spinner_is_named() => TestWindow.Run(() =>
    {
        var done = Signal<double?>(25);
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Adw.ProgressBar(() => done.Value, label: "Copying"), Adw.Spinner(label: "Loading"), Adw.Spinner(16)));
        w.QueryAll(Role.ProgressBar).Should().HaveCount(3);
        w.Get(Role.ProgressBar, "Copying").Range!.Value.Value.Should().Be(25);
        done.Value = null;
        w.Advance(TimeSpan.FromMilliseconds(500));
        done.Value = 100;
        w.Advance(TimeSpan.FromMilliseconds(100));
        w.Get(Role.ProgressBar, "Copying").Range!.Value.Value.Should().Be(100);
        w.Get(Role.ProgressBar, "Loading").Bounds.Width.Should().Be(32);
        w.Get(Role.ProgressBar, "Busy").Bounds.Width.Should().Be(16);
    });

    [Theory]
    [InlineData("spinner"), InlineData("bar")]
    public void What_turns_or_moves_to_and_fro_rests_while_it_doesnt_show(string control) => TestWindow.Run(() =>
    {
        IdleTrim.Delay = Timeout.InfiniteTimeSpan;
        var away = Signal(false);
        using var w = Window(() => Div().Hidden(away).Child(control == "spinner" ? Adw.Spinner() : Adw.ProgressBar(static () => null)));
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
    public void A_toggle_group_chooses_as_a_radio_group_and_a_view_switcher_as_tabs() => TestWindow.Run(() =>
    {
        var span = Signal("week");
        var pane = Signal(1);
        using var w = Window(() => Div().FlexCol().Children(
            Adw.ToggleGroup(span, [("day", "Day"), ("week", "Week"), ("month", "Month")], "Span"),
            Adw.ViewSwitcher(pane, [(1, "General", Icon(), static () => Text("General page")), (2, "Advanced", null, static () => Text("Advanced page"))])));
        w.Get(Role.RadioGroup, "Span").Should().NotBeNull();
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
    public void A_preferences_groups_rows_are_at_least_50_pixels_high_and_a_pressed_one_is_a_button() => TestWindow.Run(() =>
    {
        int opened = 0, offs = 0;
        using var w = Window(() => Div().W(360).FlexCol().Child(Adw.PreferencesGroup("Account", "Shown to others",
            Adw.ActionRow("Storage", "12 GB used", Text("Open"), () => opened++, Icon()),
            Adw.ActionRow("Locked", pressed: () => offs++, disabled: static () => true),
            Adw.ActionRow("Version", end: Text("1.0")))));
        w.Get(Role.Group, "Account").Should().NotBeNull();
        var row = w.QueryAll(Role.Button).Single(static b => b.Name!.Contains("Storage", StringComparison.Ordinal));
        (row.Bounds.Width, row.Bounds.Height >= 50).Should().Be((360, true));
        w.Click(row);
        w.Key(Key.Enter);
        opened.Should().Be(2);
        w.Click(w.Get(Role.Button, "Locked"));
        offs.Should().Be(0);
        w.QueryAll(Role.Button).Should().HaveCount(2, "a row that does nothing is no button");
    });

    [Fact]
    public void A_switch_row_is_the_switch_and_flips_wherever_it_is_pressed() => TestWindow.Run(() =>
    {
        Signal<bool> night = Signal(false), locked = Signal(true);
        using var w = Window(() => Div().W(360).FlexCol().Child(Adw.BoxedList(
            Adw.SwitchRow("Night light", night, "Warmer colors after sunset"), Adw.SwitchRow("Locked", locked, disabled: static () => true))));
        var row = w.Get(Role.Switch, "Night light");
        row.Bounds.Width.Should().Be(360);
        w.Click(new Point(row.Bounds.X + 20, row.Bounds.Y + 12));
        night.Value.Should().BeTrue();
        w.Key(Key.Space);
        night.Value.Should().BeFalse();
        w.Click(w.Get(Role.Switch, "Locked"));
        locked.Value.Should().BeTrue();
        w.QueryAll(Role.Switch).Should().HaveCount(2);
    });

    [Fact]
    public void An_entry_row_takes_the_caret_wherever_it_is_pressed_and_moves_its_title_over_the_text() => TestWindow.Run(() =>
    {
        var name = Signal("");
        using var w = Window(() => Div().W(360).FlexCol().Children(Adw.BoxedList(Adw.EntryRow("Display name", name)), Adw.Button("Elsewhere")));
        var field = w.Get(Role.TextField, "Display name");
        float middle = field.Bounds.Y + field.Bounds.Height / 2;
        float height = w.Get(Role.Button, "Elsewhere").Bounds.Y - 8;
        height.Should().BeGreaterThanOrEqualTo(50);
        w.Click(new Point(8 + 354, middle));
        w.Tree.Focus!.Name.Should().Be("Display name");
        w.Type("Ada").Advance(Settled);
        name.Value.Should().Be("Ada");
        w.Get(Role.TextField, "Display name").Bounds.Height.Should().BeGreaterThan(14, "the text shows under the title");
        (w.Get(Role.Button, "Elsewhere").Bounds.Y - 8).Should().Be(height, "the row keeps its height as its title moves");
        w.QueryAll(Role.TextField).Should().ContainSingle();
    });

    [Fact]
    public void An_entry_row_has_a_pencil_at_its_end_until_it_is_typed_in() => TestWindow.Run(() =>
    {
        var name = Signal("Ada");
        using var w = Window(() => Div().W(360).FlexCol().Children(
            Adw.BoxedList(Adw.EntryRow("Display name", name), Adw.EntryRow("Nickname", Signal("")), Adw.EntryRow("Off", Signal("x"), static () => true)),
            Adw.Button("Elsewhere")));
        Node Pencil(string row) => w.Get(Role.TextField, row).Node.Parent.NextSibling;
        foreach (string row in new[] { "Display name", "Nickname", "Off" })
        {
            var pencil = Pencil(row).WindowBounds().Box;
            (pencil.Width, pencil.Height, pencil.Right).Should().Be((16, 16, 8 + 360 - 21), row);
            w.Get(Role.TextField, row).Bounds.Width.Should().Be(360 - 12 - 52, "text stops before the pencil");
        }

        var title = w.Get(Role.TextField, "Nickname").Node.NextSibling.FirstChild;
        title.Store.TextColorOf(title.Id).Should().Be(Themes.App.TextMuted, "a title that stands for the text is as faint as one over it");

        var at = Pencil("Display name").WindowBounds().Box;
        w.Click(new Point(at.X + 8, at.Y + 8));
        w.Tree.Focus!.Name.Should().Be("Display name");
        Pencil("Display name").Style.Hidden.Should().BeTrue();
        w.Get(Role.TextField, "Display name").Bounds.Width.Should().Be(360 - 24, "text takes the pencil's room");
        w.Type("!");
        w.Click(w.Get(Role.Button, "Elsewhere"));
        Pencil("Display name").Style.Hidden.Should().BeFalse();
        w.QueryAll(Role.Image).Should().BeEmpty("the pencil says nothing to assistive technology");
    });

    [Fact]
    public void A_boxed_lists_first_and_last_rows_take_its_corners_so_their_focus_rings_follow_them() => TestWindow.Run(() =>
    {
        Corners all = new(12, 12, 12, 12), top = new(12, 12, 0, 0), bottom = new(0, 0, 12, 12), none = default;
        var open = Signal(false);
        using var w = Window(() => Div().W(360).FlexCol().Gap(8).Children(
            Adw.BoxedList(Adw.SwitchRow("Alone", Signal(true))),
            Adw.BoxedList(Adw.SwitchRow("First", Signal(true)), Adw.SwitchRow("Second", Signal(true)),
                Adw.ExpanderRow("Advanced", static () => [Adw.SwitchRow("Inside", Signal(true)), Adw.SwitchRow("Last", Signal(true))], open: open)),
            Adw.BoxedList(Adw.ExpanderRow("At the top", static () => [Adw.SwitchRow("Within", Signal(true))], open: Signal(true)), Adw.SwitchRow("Under", Signal(true))),
            Adw.BoxedList(Adw.ExpanderRow("Open", static () =>
                [Adw.SwitchRow("Before", Signal(true)), Adw.ExpanderRow("Deeper", static () => [Adw.SwitchRow("Deepest", Signal(true))], open: Signal(true))], open: Signal(true))),
            Adw.BoxedList(Div().H(20).Rounded(4).Role(Role.Group).Label("Its own"))));
        w.Advance(Settled);
        Corners Of(Role role, string name) => w.Get(role, name).Node.Style.CornerRadii;
        (Of(Role.Switch, "Alone"), Of(Role.Switch, "First"), Of(Role.Switch, "Second")).Should().Be((all, top, none));
        Of(Role.Button, "Advanced").Should().Be(bottom);
        (Of(Role.Button, "At the top"), Of(Role.Switch, "Within"), Of(Role.Switch, "Under")).Should().Be((top, none, bottom));
        (Of(Role.Button, "Open"), Of(Role.Switch, "Before"), Of(Role.Button, "Deeper"), Of(Role.Switch, "Deepest")).Should().Be((top, none, none, bottom), "a list open from the start");
        Of(Role.Group, "Its own").Should().Be(new Corners(4, 4, 4, 4));
        open.Value = true;
        w.Advance(Settled);
        (Of(Role.Button, "Advanced"), Of(Role.Switch, "Inside"), Of(Role.Switch, "Last")).Should().Be((none, none, bottom));
        open.Value = false;
        w.Advance(Settled);
        Of(Role.Button, "Advanced").Should().Be(bottom);
    });

    [Fact]
    public void An_expander_row_shows_its_rows_when_it_is_pressed() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        using var w = Window(() => Adw.BoxedList(Adw.ExpanderRow("Advanced", static () => [Adw.ActionRow("Hidden detail")], open: open)).W(300));
        var row = w.Get(Role.Button, "Advanced");
        row.Has(AccessStates.Collapsed).Should().BeTrue();
        w.Click(row);
        open.Value.Should().BeTrue();
        w.Advance(Settled);
        w.GetByText("Hidden detail").Bounds.Y.Should().BeGreaterThan(w.Get(Role.Button, "Advanced").Bounds.Bottom);
        w.Get(Role.Button, "Advanced").Has(AccessStates.Expanded).Should().BeTrue();
    });

    sealed record Song(int Id, string Title, int Seconds);

    static readonly Song[] Songs = [new(1, "Naima", 261), new(2, "Blue in Green", 337), new(3, "Footprints", 449)];

    [Fact]
    public void A_list_views_rows_are_48_pixels_apart_and_Shift_extends_the_selection() => TestWindow.Run(() =>
    {
        var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        var choice = new SelectionModel<int>(SelectionMode.Multiple);
        using var w = Window(() => Adw.ListView(songs, static s => Text(s.Title), choice, "Songs"));
        Bounds first = w.Get(Role.Option, "Naima").Bounds, second = w.Get(Role.Option, "Blue in Green").Bounds;
        (second.Y - first.Y).Should().Be(48);
        w.Click(w.Get(Role.Option, "Naima"));
        w.Key("shift-down");
        (choice.IsSelected(1), choice.IsSelected(2), choice.IsSelected(3)).Should().Be((true, true, false));
        w.Hover(new Point(500, 400));
        w.Get(Role.Option, "Naima").Node.Style.Background.Should().Be(AdwColors.Chosen(Themes.Current));
        w.Hover(w.Get(Role.Option, "Naima"));
        w.Get(Role.Option, "Naima").Node.Style.Background.Should().Be(AdwColors.ChosenHover(Themes.Current));
    });

    [Fact]
    public void A_column_view_sorts_by_a_sortable_columns_header_and_names_rows_by_their_first_cell() => TestWindow.Run(() =>
    {
        var sort = Signal<SortDescriptor?>(null);
        var rows = new ListCollection<Song, int>(() => sort.Value is { Direction: SortDirection.Descending } ? Songs.Reverse().ToArray() : Songs,
            static s => s.Id, static s => s.Title);
        using var w = Window(() => Adw.ColumnView(rows, [
            new AdwColumn<Song>("Title", static s => Text(s.Title), 160, "title"),
            new AdwColumn<Song>("Time", static s => Text(s.Seconds)),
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
    public void A_column_views_columns_widen_with_the_text_and_one_that_fills_takes_what_is_left() => TestWindow.Run(() =>
    {
        var rows = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        using var w = Window(() => Adw.ColumnView(rows, [
            new AdwColumn<Song>("Title", static s => Text(s.Title), 100, Fills: true),
            new AdwColumn<Song>("Time", static s => Text(s.Seconds), 60),
        ], label: "Songs").W(300));
        foreach (float scale in new[] { 1, 2.25f })
        {
            Preferences.TextScale = scale;
            w.Draw();
            w.Get(Role.ColumnHeader, "Time").Bounds.Width.Should().BeApproximately(60 * scale, 0.01f);
            w.Get(Role.ColumnHeader, "Title").Bounds.Width.Should().BeApproximately(300 - 60 * scale, 0.01f);
            w.Get(Role.RowHeader, "Naima").Bounds.Width.Should().BeApproximately(300 - 60 * scale, 0.01f);
        }
    });

    /// <summary>Each row is selected for the first time here: a tint that had nothing drawn until then would repaint the list.</summary>
    [Theory]
    [InlineData(Role.Option)]
    [InlineData(Role.Row)]
    public void Selecting_a_row_for_the_first_time_restyles_it_in_place(Role role) => TestWindow.Run(() =>
    {
        var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
        using var w = Window(() => role == Role.Option
            ? Adw.ListView(songs, static s => Text(s.Title), label: "Songs")
            : Adw.ColumnView(songs, [new AdwColumn<Song>("Title", static s => Text(s.Title), 160)], label: "Songs"));
        w.Click(w.QueryAll(role)[0]).Key(Key.Down).Advance(Settled);
        using var profile = w.Window.StartFrameProfile();
        w.Key(Key.Down);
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
        using var w = Window(() => Adw.ListView(list, () => songs.Items, static s => s.Id, 48, row =>
        {
            built++;
            return Text(() => row.Item.Title);
        }).Label("Songs"));
        built.Should().BeInRange(4, 20);
        (w.Get(Role.Option, "Song 2").Bounds.Y - w.Get(Role.Option, "Song 1").Bounds.Y).Should().Be(48);
        w.Click(w.Get(Role.Option, "Song 2"));
        w.Key("shift-down");
        (list.Selection.IsSelected(2), list.Selection.IsSelected(3), list.Selection.Count).Should().Be((true, true, 2));
        w.Key(Key.End);
        w.Draw();
        w.Get(Role.Option, "Song 100000").Bounds.Bottom.Should().BeLessThanOrEqualTo(w.Get(Role.ListBox, "Songs").Bounds.Bottom);
        built.Should().BeLessThan(60);
    });

    [Fact]
    public void A_long_column_view_makes_rows_for_what_shows_and_fills_a_column() => TestWindow.Run(() =>
    {
        var all = ManySongs(50_000);
        var rows = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
        var table = new Table<int>(rows);
        using var w = Window(() => Adw.ColumnView(table, () => rows.Items, static s => s.Id, 36, [
            new AdwRowColumn<Song>("Title", static r => Text(() => r.Item.Title), 100, Fills: true),
            new AdwRowColumn<Song>("Time", static r => Text(b => b.Append(r.Item.Seconds)), 80),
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
    public void A_drop_down_opens_its_list_under_itself_and_keeps_its_width_as_the_choice_changes() => TestWindow.Run(() =>
    {
        var chosen = Chosen("Small");
        using var w = Window(() => Div().P(60).Child(Adw.DropDown(Titles("Small", "Medium", "Extra large"), chosen, label: "Size")));
        var box = w.Get(Role.ComboBox, "Size");
        box.Value.Should().Be("Small");
        var before = box.Bounds;
        before.Height.Should().Be(34);
        w.Click(box);
        var small = w.Get(Role.Option, "Small");
        small.Has(AccessStates.Selected).Should().BeTrue();
        small.Bounds.Y.Should().BeGreaterThan(before.Bottom);
        w.Click(w.Get(Role.Option, "Extra large"));
        chosen.IsSelected("Extra large").Should().BeTrue();
        w.Advance(Settled);
        w.QueryAll(Role.Option).Should().BeEmpty();
        w.Get(Role.ComboBox, "Size").Bounds.Width.Should().Be(before.Width);
    });

    [Fact]
    public void A_suggestion_entry_lists_what_holds_the_text_and_everything_where_it_has_an_arrow() => TestWindow.Run(() =>
    {
        Signal<string> city = Signal(""), found = Signal("");
        using var w = Window(() => Div().FlexCol().Gap(8).Children(
            Adw.SuggestionEntry(Titles("Berlin", "Lisbon", "Osaka"), city, label: "City", arrow: true),
            Adw.SuggestionEntry(Titles("Berlin", "Lisbon", "Osaka"), found, "Find a city")));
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
    public void A_menu_buttons_menu_acts_checks_chooses_and_opens_a_submenu() => TestWindow.Run(() =>
    {
        var bold = Signal(false);
        var side = Signal(1);
        string? last = null;
        var menu = new Menu<string>(Titles("Cut", "Bold", "Right", "Share")) { OnAction = (k, _) => last = k };
        var share = new Menu<string>(Titles("Email", "Chat")) { Parent = menu, OnAction = (k, _) => last = "share " + k };
        var sides = menu.RadioGroup(side);
        using var w = Window(() => Adw.MenuButton("Edit", menu, () =>
        [
            Adw.MenuItem(menu, "Cut", "secondary-x"),
            Adw.MenuSeparator(menu),
            Adw.MenuCheckItem(menu, "Bold", bold),
            Adw.MenuRadioItem(menu, sides, "Right", 2),
            Adw.MenuSubmenu(menu, "Share", share, () => [Adw.MenuItem(share, "Email"), Adw.MenuItem(share, "Chat")]),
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
        w.Click(w.Get(Role.MenuItemRadio, "Right"));
        side.Value.Should().Be(2);
        w.Advance(Settled);
        w.Click(w.Get(Role.Button, "Edit"));
        w.Hover(w.Get(Role.MenuItem, "Share"));
        w.Advance(TimeSpan.FromMilliseconds(600));
        w.Click(w.Get(Role.MenuItem, "Chat"));
        last.Should().Be("share Chat");
    });

    [Fact]
    public void A_menu_button_around_an_icon_is_named_and_opens_its_menu() => TestWindow.Run(() =>
    {
        string? last = null;
        var menu = new Menu<string>(Titles("Preferences")) { OnAction = (k, _) => last = k };
        using var w = Window(() => Adw.MenuButton(Svg(Icon()).Size(16), "Main menu", menu, () => [Adw.MenuItem(menu, "Preferences")]));
        w.Click(w.Get(Role.Button, "Main menu"));
        w.Click(w.Get(Role.MenuItem, "Preferences"));
        last.Should().Be("Preferences");
    });

    [Fact]
    public void A_menu_writes_shortcuts_as_GTK_does_and_leaves_room_for_marks_and_icons_only_where_some_item_has_one() => TestWindow.Run(() =>
    {
        Menu<string> plain = new(Titles("Paste")), marked = new(Titles("Paste", "Bold")), full = new(Titles("Paste", "Bold", "Delete"));
        using var w = Window(() => Div().FlexRow().Gap(200).Children(
            Adw.MenuButton("Plain", plain, () => [Adw.MenuItem(plain, "Paste", "ctrl-alt-shift-v")]),
            Adw.MenuButton("Marked", marked, () => [Adw.MenuItem(marked, "Paste"), Adw.MenuCheckItem(marked, "Bold", Signal(true))]),
            Adw.MenuButton("Full", full, () => [
                Adw.MenuItem(full, "Paste"), Adw.MenuCheckItem(full, "Bold", Signal(true)), Adw.MenuItem(full, "Delete", icon: Icon())])));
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

        float bare = Lead("Plain", "PasteShift+Ctrl+Alt+V"), beside = Lead("Marked", "Paste"), after = Lead("Full", "Paste");
        bare.Should().Be(12);
        beside.Should().BeGreaterThan(bare + 14, "a check mark is 14 pixels wide");
        after.Should().BeGreaterThan(beside + 16, "an icon is 16 pixels wide");
    });

    [Fact]
    public void A_menu_bar_opens_its_menus_and_moves_between_them() => TestWindow.Run(() =>
    {
        string? last = null;
        var bar = new Menubar();
        Menu<string> file = new(Titles("Open")) { Bar = bar, OnAction = (k, _) => last = k }, view = new(Titles("Zoom in")) { Bar = bar, OnAction = (k, _) => last = k };
        using var w = Window(() => Adw.MenuBar(bar,
            Adw.MenuBarItem(file, "File", () => [Adw.MenuItem(file, "Open")]), Adw.MenuBarItem(view, "View", () => [Adw.MenuItem(view, "Zoom in")])));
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
        using var w = Window(() => Adw.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), menu, () =>
            [Adw.MenuItem(menu, "New card", "secondary-n"), Adw.MenuItem(menu, "Paste")]));
        w.Click(w.Get(Role.Group, "Board"), MouseButton.Right);
        w.Click(w.Get(Role.MenuItem, "Paste"));
        last.Should().Be("Paste");
    });

    [Fact]
    public void A_tooltip_opens_after_a_rest_and_leaves_the_triggers_name_alone() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Adw.Tooltip(Adw.Button("Info"), "Shows what it does"));
        w.Hover(w.Get(Role.Button, "Info")).Advance(TimeSpan.FromSeconds(2));
        w.GetByText("Shows what it does").Bounds.Y.Should().BeGreaterThan(w.Get(Role.Button, "Info").Bounds.Bottom);
        w.Hover(new Point(500, 400)).Advance(TimeSpan.FromSeconds(1));
        w.Snapshot().Should().NotContain("Shows what it does");
    });

    [Fact]
    public void A_popover_opens_under_its_trigger_and_from_its_signal_and_Escape_closes_it() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        using var w = Window(() => Div().P(100).Child(Adw.Popover(Adw.Button("Sound"), static () => Text("Popover content"), open: open)));
        w.Click(w.Get(Role.Button, "Sound"));
        open.Value.Should().BeTrue();
        w.GetByText("Popover content").Bounds.Y.Should().BeGreaterThan(w.Get(Role.Button, "Sound").Bounds.Bottom);
        w.Key(Key.Escape);
        open.Value.Should().BeFalse();
        open.Value = true;
        w.Draw();
        w.GetByText("Popover content").Should().NotBeNull();
    });

    [Theory]
    [InlineData(Side.Top), InlineData(Side.Bottom), InlineData(Side.Left), InlineData(Side.Right)]
    public void A_popovers_arrow_straddles_its_edge_and_points_at_its_trigger(Side side) => TestWindow.Run(() =>
    {
        using var w = Window(() => Div().P(150).Child(Adw.Popover(Adw.Button("Sound"), static () => Text("Popover content"), side)));
        w.Click(w.Get(Role.Button, "Sound")).Advance(Settled);
        var popup = w.GetByText("Popover content").Node.Parent;
        var (box, trigger, arrow) = (popup.BoundsIn(), w.Get(Role.Button, "Sound").Bounds, popup.FirstChild.MiddleInWindow);
        bool across = side is Side.Top or Side.Bottom;
        (across ? arrow.Y : arrow.X).Should().BeApproximately(side switch
        {
            Side.Top => box.Bottom,
            Side.Bottom => box.Y,
            Side.Left => box.Right,
            _ => box.X,
        }, 0.5f, "half of the arrow's box is outside the popover");
        (across ? arrow.X - trigger.X - trigger.Width / 2 : arrow.Y - trigger.Y - trigger.Height / 2).Should().BeApproximately(0, 1);
        (side switch { Side.Top => trigger.Y - box.Bottom, Side.Bottom => box.Y - trigger.Bottom, Side.Left => trigger.X - box.Right, _ => box.X - trigger.Right })
            .Should().BeApproximately(12, 0.5f, "the arrow's height fits between them");
    });

    [Fact]
    public void An_alert_dialog_holds_the_window_Enter_gives_its_default_response_and_Escape_its_first() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        var answers = new List<string>();
        using var w = Window(() => Div().FlexCol().Children(
            Adw.Button("Behind"),
            Adw.AlertDialog(open, "Replace it?", "A file of that name exists.", [
                new AdwResponse("Cancel", () => answers.Add("cancel")),
                new AdwResponse("Replace", () => answers.Add("replace"), AdwButtonStyle.Destructive, IsDefault: true),
            ])));
        open.Value = true;
        w.Draw();
        w.Get(Role.AlertDialog, "Replace it?").Should().NotBeNull();
        w.Tree.Focus!.Name.Should().Be("Replace");
        w.Query(Role.Button, "Behind").Should().BeNull();
        w.Advance(Settled);
        Bounds cancel = w.Get(Role.Button, "Cancel").Bounds, replace = w.Get(Role.Button, "Replace").Bounds;
        (cancel.Y, cancel.Width).Should().Be((replace.Y, replace.Width), "two short responses share the row");
        cancel.X.Should().BeLessThan(replace.X);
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
    public void Responses_too_long_for_a_row_are_one_over_the_other_with_the_last_at_the_top() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Adw.AlertDialog(Signal(true), "Save Changes?", static () => "Changes that aren't saved are lost.", [
            new AdwResponse("Cancel"), new AdwResponse("Discard all the changes", Style: AdwButtonStyle.Destructive), new AdwResponse("Save", IsDefault: true)]));
        w.Draw().Advance(Settled);
        Bounds cancel = w.Get(Role.Button, "Cancel").Bounds, discard = w.Get(Role.Button, "Discard all the changes").Bounds, save = w.Get(Role.Button, "Save").Bounds;
        (save.Y < discard.Y, discard.Y < cancel.Y, save.X == cancel.X, save.Width == cancel.Width).Should().Be((true, true, true, true));
        w.Tree.Focus!.Name.Should().Be("Save");
    });

    [Fact]
    public void A_dialog_that_holds_an_entry_opens_on_it_and_Enter_there_answers() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        var name = Signal("");
        string? saved = null;
        using var w = Window(() => Adw.AlertDialog(open, "Rename", () => Adw.Entry(name, label: "Name"),
            [new AdwResponse("Cancel"), new AdwResponse("Rename", () => saved = name.Peek(), AdwButtonStyle.Suggested, IsDefault: true)]));
        w.Draw();
        w.Tree.Focus!.Name.Should().Be("Name");
        w.Type("Report").Key(Key.Enter);
        saved.Should().Be("Report");
        open.Value.Should().BeFalse();
    });

    [Fact]
    public void An_alert_dialog_takes_at_least_one_response() => TestWindow.Run(() =>
        FluentActions.Invoking(static () => Adw.AlertDialog(Signal(true), "Title", "Message", [])).Should().Throw<ArgumentException>());

    [Fact]
    public void A_banner_is_read_out_as_it_appears_and_its_button_closes_it_or_does_what_the_app_says() => TestWindow.Run(() =>
    {
        Signal<bool> metered = Signal(false), offline = Signal(false);
        int retried = 0;
        using var w = Window(() => Div().FlexCol().W(400).Children(
            Adw.Banner(metered, "Updates wait", "Update anyway"),
            Adw.Banner(offline, "You are offline", "Try again", () => retried++)));
        w.QueryAll(Role.Button).Should().BeEmpty();
        metered.Value = true;
        w.Advance(Settled);
        w.Snapshot().Should().Contain("Updates wait").And.Contain("live=polite", "a screen reader reads it out once the person is idle");
        w.Click(w.Get(Role.Button, "Update anyway"));
        metered.Value.Should().BeFalse();
        offline.Value = true;
        w.Advance(Settled);
        w.Click(w.Get(Role.Button, "Try again"));
        (retried, offline.Value).Should().Be((1, true), "the app says when the banner goes");
    });

    [Fact]
    public void A_banners_button_is_beside_its_title_or_under_it_where_they_have_no_room() => TestWindow.Run(() =>
    {
        var width = Signal(700f);
        using var w = Window(() => Div().Bind(() => width.Value, static (n, wide) => n.W(wide)).FlexCol()
            .Child(Adw.Banner(Signal(true), "Updates wait: the connection is metered", "Update anyway")));
        var title = () => w.GetByText("Updates wait: the connection is metered").Bounds;
        var press = () => w.Get(Role.Button, "Update anyway").Bounds;
        press().X.Should().BeGreaterThanOrEqualTo(title().Right);
        width.Value = 300;
        w.Draw();
        press().Y.Should().BeGreaterThanOrEqualTo(title().Bottom);
        press().Right.Should().BeLessThanOrEqualTo(8 + 300);
    });

    [Fact]
    public void A_toolbars_button_is_pressed_by_the_pointer_and_by_Space_and_its_arrows_move_between_buttons() => TestWindow.Run(() =>
    {
        int reads = 0, adds = 0;
        var bar = new Toolbar();
        using var w = Window(() => Adw.Toolbar(bar,
            Adw.ToolbarButton(bar, Icon(), "Read", () => reads++), Adw.ToolbarSeparator(bar), Adw.ToolbarButton(bar, Icon(), "Add", () => adds++, showsName: true)));
        w.Click(w.Get(Role.Button, "Read"));
        reads.Should().Be(1);
        w.Key(Key.Right).Key(Key.Space);
        (reads, adds).Should().Be((1, 1));
    });

    [Fact]
    public void A_sidebar_takes_a_quarter_of_the_window_within_its_limits_and_chooses_as_its_arrows_move() => TestWindow.Run(() =>
    {
        var places = Titles("Inbox", "Drafts", "Sent");
        var selection = Chosen("Inbox");
        foreach (var (window, sidebar) in new[] { (600f, 180f), (960f, 240f), (1400f, 280f) })
        {
            Node page = default;
            using var w = new TestWindow(() => Adw.Root(Div().SizeFull()).Child(Adw.NavigationSplitView(
                Adw.Sidebar(places, selection, static _ => Icon(), static p => p == "Inbox" ? Text("4") : Div(), "Places"), page = Div().Flex1())), new Size(window, 400));
            page.WindowPosition.X.Should().Be(sidebar);
            w.Get(Role.ListBox, "Places").Should().NotBeNull();
            w.QueryAll(Role.Option).Should().HaveCount(3);
            w.Get(Role.Option, "Drafts").Bounds.Height.Should().BeGreaterThanOrEqualTo(36);
            w.Click(w.Get(Role.Option, "Inbox 4")).Key(Key.Down);
            selection.IsSelected("Drafts").Should().BeTrue();
        }
    });

    [Fact]
    public void A_header_bars_buttons_press_what_they_name_and_its_title_stays_in_the_middle() => TestWindow.Run(() =>
    {
        var maximized = Signal(false);
        int minimized = 0, closed = 0;
        using var w = new TestWindow(() =>
        {
            var full = Adw.Bar(static () => "Notes", static () => Adw.Button("New"), null, out var after);
            Adw.Controls(after, () => maximized.Value, () => minimized++, () => maximized.Value = !maximized.Value, () => closed++);
            var still = Adw.Bar(static () => "Sheet", null, null, out var end);
            Adw.Controls(end, static () => false, static () => { }, null, static () => { });
            return Adw.Root(Div().SizeFull().FlexCol()).Children(full, still, Adw.HeaderBar(null, static () => "Plain"));
        });
        float width = w.Window.Root.WindowBounds().Box.Width;
        foreach (string title in new[] { "Notes", "Sheet", "Plain" })
        {
            var box = w.GetByText(title).Bounds;
            (box.X + box.Width / 2).Should().BeApproximately(width / 2, 1, title);
        }

        w.QueryAll(Role.Button, "Close").Select(static b => (b.Bounds.Width, b.Bounds.Height)).Should().Equal((24, 24), (24, 24));
        w.QueryAll(Role.Button, "Maximize").Should().ContainSingle("a window that can't be resized has none");
        w.Click(w.QueryAll(Role.Button, "Minimize")[0]);
        w.Click(w.Get(Role.Button, "Maximize"));
        (minimized, maximized.Value).Should().Be((1, true));
        w.Click(w.Get(Role.Button, "Restore"));
        maximized.Value.Should().BeFalse();
        w.Click(w.QueryAll(Role.Button, "Close")[0]);
        closed.Should().Be(1);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>Pressing a button, flipping a check button, a switch and a switch row, and moving through radio buttons allocate nothing, frames included.</summary>
        [Theory]
        [InlineData("button"), InlineData("checkbox"), InlineData("switch"), InlineData("row"), InlineData("radios")]
        public void Pressing_flipping_and_choosing_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            int presses = 0;
            Signal<bool> on = Signal(false), box = Signal(false), night = Signal(false);
            var speed = Signal(1);
            using var w = Window(() => Div().FlexCol().Gap(8).Children(
                Adw.Button("Press").OnClick(_ => presses++),
                Adw.CheckButton("Box", box),
                Adw.Switch(on, "Switch"),
                Adw.BoxedList(Adw.SwitchRow("Night light", night)),
                Adw.RadioButtons(speed, [(0, "Slow"), (1, "Medium"), (2, "Fast")])));
            var target = scenario switch
            {
                "button" => w.Get(Role.Button, "Press"),
                "checkbox" => w.Get(Role.CheckBox, "Box"),
                "switch" => w.Get(Role.Switch, "Switch"),
                "row" => w.Get(Role.Switch, "Night light"),
                _ => w.Get(Role.RadioButton, "Medium"),
            };
            w.Click(target);
            Action<int> step = scenario == "radios"
                ? i => w.Key(i % 4 < 2 ? Key.Down : Key.Up)
                : _ => w.Key(Key.Space);
            long bytes = Allocation.Steady(step, 200, 300);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
        });

        /// <summary>Scrolling a long column view with the wheel, its rows reused for other items, and arrowing through it allocate nothing.</summary>
        [Theory]
        [InlineData("wheel"), InlineData("arrows")]
        public void Moving_through_a_long_column_view_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var all = ManySongs(20_000);
            var rows = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
            var table = new Table<int>(rows);
            using var w = Window(() => Adw.ColumnView(table, () => rows.Items, static s => s.Id, 36, [
                new AdwRowColumn<Song>("Title", static r => Text(() => r.Item.Title), 100, Fills: true),
                new AdwRowColumn<Song>("Time", static r => Text(b => b.Append(r.Item.Seconds)), 80),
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
        /// Stepping a scale and a toggle group, moving through a list, and the frames of a progress bar without a value and
        /// a turning spinner allocate nothing.
        /// </summary>
        [Theory]
        [InlineData("scale"), InlineData("toggles"), InlineData("list"), InlineData("bar"), InlineData("spinner")]
        public void Stepping_moving_and_animating_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var value = Signal(50.0);
            var span = Signal(1);
            var songs = new ListCollection<Song, int>(static () => Songs, static s => s.Id, static s => s.Title);
            using var w = Window(() => Div().FlexCol().Gap(8).Children(
                Adw.Scale(value),
                Adw.ToggleGroup(span, [(0, "Day"), (1, "Week"), (2, "Month")]),
                Adw.ListView(songs, static s => Text(s.Title)),
                scenario == "bar" ? Adw.ProgressBar(static () => null) : Div(),
                scenario == "spinner" ? Adw.Spinner() : Div()));
            switch (scenario)
            {
                case "scale":
                    w.Click(w.Get(Role.Slider));
                    break;
                case "toggles":
                    w.Click(w.Get(Role.RadioButton, "Week"));
                    break;
                case "list":
                    w.Click(w.Get(Role.Option, "Blue in Green"));
                    break;
            }

            Action<int> step = scenario switch
            {
                "scale" or "toggles" => i => w.Key(i % 4 < 2 ? Key.Right : Key.Left),
                "list" => i => w.Key(i % 4 < 2 ? Key.Down : Key.Up),
                _ => _ => w.Advance(TimeSpan.FromMilliseconds(1000 / 60.0)),
            };
            long bytes = Allocation.Steady(step, 200, 300);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
        });
    }
}
