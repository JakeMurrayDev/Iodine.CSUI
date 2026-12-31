using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The iPhone skin's controls, driven as a person would: each is the headless control underneath, so these check what the
/// skin adds (names, roles, sizes measured from UIKit, what a finger reaches) and that the look it binds costs nothing per
/// interaction.
/// </summary>
public class IosSkinTests
{
    static TestWindow Window(Func<Node> build) => new(() => Ios.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(20).P(20).Child(build())));

    [Theory]
    [InlineData(IosControlSize.Small, 28, 35.33)]
    [InlineData(IosControlSize.Medium, 34.33, 41.67)]
    [InlineData(IosControlSize.Large, 50.33, 57.67)]
    public void A_button_is_as_high_as_UIKits_at_the_usual_text_size_and_the_largest_ordinary_one(IosControlSize size, double usual, double large) => TestWindow.Run(() =>
    {
        using var w = Window(() => Ios.Button("Save", IosButtonStyle.Filled, size: size));
        w.Get(Role.Button, "Save").Bounds.Height.Should().BeApproximately((float)usual, 0.01f);
        Preferences.TextScale = 23 / 17f;
        w.Draw();
        w.Get(Role.Button, "Save").Bounds.Height.Should().BeApproximately((float)large, 0.01f);
    });

    [Fact]
    public void A_buttons_title_takes_a_second_line_only_where_one_has_no_room() => TestWindow.Run(() =>
    {
        using var w = Window(static () => Div().FlexCol().ItemsStart().W(200).Children(Ios.Button("Save the changes"), Ios.Button("Save the changes and close the document")));
        w.Get(Role.Button, "Save the changes").Bounds.Height.Should().BeApproximately(34.33f, 0.01f);
        var both = w.Get(Role.Button, "Save the changes and close the document").Bounds;
        both.Height.Should().BeGreaterThan(50);
        both.Width.Should().BeLessThanOrEqualTo(200);
    });

    [Fact]
    public void Every_theme_of_the_skins_has_UIKits_continuous_corners() => TestWindow.Run(() =>
    {
        foreach (bool strong in (bool[])[false, true])
        {
            Preferences.IncreaseContrast = strong;
            Ios.UseThemes(IosColors.SystemGreen);
            foreach (var mode in (ThemeMode[])[ThemeMode.Light, ThemeMode.Dark])
            {
                Themes.Mode = mode;
                foreach (var theme in (Theme[])[Themes.App, Ios.Elevated(Themes.App), mode == ThemeMode.Dark ? Ios.Dark : Ios.Light])
                {
                    theme.CornerCurve.Should().Be(CornerCurve.Continuous);
                }
            }
        }
    });

    [Fact]
    public void A_controls_corners_are_continuous_in_an_apps_own_theme_too() => TestWindow.Run(() =>
    {
        Themes.LightTheme = Theme.Light;
        var name = new Signal<string>("Ada");
        using var w = Window(() => Ios.TextField(name, "Name"));
        var node = w.Get(Role.TextField, "Name").Node;
        while (node.Style.CornerRadii is not { TopLeft: > 0 })
        {
            node = node.Parent;
        }

        node.Style.CornerCurve.Should().Be(CornerCurve.Continuous);
    });

    [Theory]
    [InlineData(IosTextStyle.LargeTitle, 34, 40, 60)]
    [InlineData(IosTextStyle.Headline, 17, 23, 53)]
    [InlineData(IosTextStyle.Body, 17, 23, 53)]
    [InlineData(IosTextStyle.Caption2, 11, 17, 40)]
    public void A_text_style_grows_in_its_own_steps(IosTextStyle style, float usual, float large, float largest) => TestWindow.Run(() =>
    {
        using var w = Window(() => Ios.Label("Text", style).Role(Role.Label));
        foreach (var (body, size) in new[] { (17, usual), (23, large), (53, largest) })
        {
            Preferences.TextScale = body / 17f;
            w.Draw();
            w.Get(Role.Label, "Text").Node.Style.FontSize!.Value.Should().BeApproximately(size, 0.01f);
        }
    });

    [Fact]
    public void Every_size_of_button_takes_a_finger_within_44_points() => TestWindow.Run(() =>
    {
        foreach (var size in Enum.GetValues<IosControlSize>())
        {
            int presses = 0;
            using var w = Window(() => Ios.Button("Save", size: size).OnClick(_ => presses++));
            var box = w.Get(Role.Button, "Save").Bounds;
            float reach = MathF.Max(0, 44 - box.Height) / 2 - 0.5f;
            w.TouchDown(1, new Point(box.X + box.Width / 2, box.Y - reach)).TouchUp(1);
            w.TouchDown(1, new Point(box.X + box.Width / 2, box.Bottom + reach)).TouchUp(1);
            presses.Should().Be(2, size.ToString());
        }
    });

    [Fact]
    public void A_pressed_button_takes_UIKits_shades_and_a_disabled_one_does_nothing() => TestWindow.Run(() =>
    {
        Ios.UseThemes();
        Themes.Mode = ThemeMode.Light;
        int offs = 0;
        using var w = Window(() => Div().FlexCol().Gap(20).Children(
            Ios.Button("Save", IosButtonStyle.Filled), Ios.Button("Off", IosButtonStyle.Filled, disabled: static () => true).OnClick(_ => offs++)));
        var save = w.Get(Role.Button, "Save");
        save.Node.Style.Background.Should().Be(Rgba.Hex(0x0088FF));
        w.Press(save);
        save.Node.Style.Background.Should().Be(Rgba.Hex(0x0088FF, 0.75f));
        w.Release();
        w.Click(w.Get(Role.Button, "Off"));
        offs.Should().Be(0);
        w.Get(Role.Button, "Off").Has(AccessStates.Disabled).Should().BeTrue();
    });

    [Fact]
    public void Return_presses_the_primary_button_and_Escape_the_one_that_cancels() => TestWindow.Run(() =>
    {
        int saves = 0, cancels = 0;
        using var w = Window(() => Div().FlexRow().Gap(8).Children(
            Ios.Button("Cancel", role: IosButtonRole.Cancel).OnClick(_ => cancels++),
            Ios.Button("Save", IosButtonStyle.Filled, IosButtonRole.Primary).OnClick(_ => saves++)));
        w.Key(Key.Enter);
        w.Key(Key.Escape);
        (saves, cancels).Should().Be((1, 1));
    });

    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static Point By(AccessNode node, float x, float y = 0)
    {
        var box = node.Bounds;
        return new(box.X + box.Width / 2 + x, box.Y + box.Height / 2 + y);
    }

    /// <summary>Runs a test as on an iPhone, with what a hand would feel noted down.</summary>
    static void OnPhone(Action<List<Haptic>> test) => TestWindow.Run(() =>
    {
        var felt = new List<Haptic>();
        PlatformConventions.Current = PlatformConventions.IOS;
        Haptics.t_heard = (haptic, _) => felt.Add(haptic);
        try { test(felt); }
        finally { Haptics.t_heard = null; }
    });

    static ListCollection<string, string> Titles(params string[] titles) => new(() => titles, static t => t, static t => t);

    [Fact]
    public void A_switch_flips_by_a_tap_or_by_sliding_its_knob_and_a_finger_feels_it_once() => OnPhone(felt =>
    {
        var on = Signal(false);
        using var w = Window(() => Ios.Switch(on, "Wi-Fi"));
        var node = w.Get(Role.Switch, "Wi-Fi");
        (node.Bounds.Width, node.Bounds.Height).Should().Be((63, 28));
        w.TouchDown(1, By(node, -20, -21)).TouchUp(1);
        on.Value.Should().BeTrue("44 points take the finger");
        felt.Should().ContainSingle();
        felt.Clear();

        w.TouchDown(1, By(node, 14)).TouchMove(1, By(node, 0)).TouchMove(1, By(node, -14)).Advance(Ms(500));
        on.Value.Should().BeTrue("it flips as the finger lets go");
        w.TouchUp(1).Advance(Ms(500));
        on.Value.Should().BeFalse();
        felt.Should().ContainSingle();
        felt.Clear();
        w.TouchDown(1, By(node, -14)).TouchMove(1, By(node, 0)).TouchMove(1, By(node, 14)).TouchMove(1, By(node, -14)).TouchUp(1);
        on.Value.Should().BeFalse("the knob is back where it was");
        felt.Should().BeEmpty();
    });

    [Fact]
    public void A_stepper_steps_within_its_range_and_goes_on_while_it_is_held() => OnPhone(felt =>
    {
        var guests = Signal(2.0);
        using var w = Window(() => Ios.Stepper(guests, 1, 8));
        w.TouchDown(1, w.Get(Role.Button, "Decrement")).TouchUp(1);
        guests.Value.Should().Be(1);
        w.Draw();
        w.Get(Role.Button, "Decrement").Has(AccessStates.Disabled).Should().BeTrue();
        felt.Should().Equal(Haptic.Selection);
        w.TouchDown(1, w.Get(Role.Button, "Increment")).Advance(Ms(3000)).TouchUp(1);
        guests.Value.Should().Be(8);
        guests.Value = 4;
        w.Draw().Click(w.Get(Role.Button, "Increment"));
        guests.Value.Should().Be(5, "it goes on from what the app set");
    });

    [Fact]
    public void A_segmented_control_chooses_by_a_tap_the_arrows_and_the_segment_a_finger_lets_go_of() => OnPhone(felt =>
    {
        var view = Signal("Day");
        using var w = Window(() => Ios.Segmented(view, [("Day", "Day"), ("Week", "Week"), ("Month", "Month")]).W(300).Label("View"));
        w.Click(w.Get(Role.RadioButton, "Week"));
        view.Value.Should().Be("Week");
        w.Key(Key.Right);
        view.Value.Should().Be("Month");
        felt.Should().BeEmpty("no finger did it");

        w.TouchDown(1, w.Get(Role.RadioButton, "Month")).TouchMove(1, w.Get(Role.RadioButton, "Week")).TouchMove(1, w.Get(Role.RadioButton, "Day"));
        view.Value.Should().Be("Month");
        w.TouchUp(1);
        view.Value.Should().Be("Day");
        felt.Should().Equal(Haptic.Selection, Haptic.Selection);
    });

    [Fact]
    public void A_screen_reader_hears_the_name_an_app_gives_a_slider_and_what_a_field_is_for() => OnPhone(_ =>
    {
        using var w = Window(static () => Div().FlexCol().W(300).Children(
            Ios.Slider(Signal(30.0)).Label("Volume"),
            Ios.TextField(Signal(""), "Name"), Ios.SecureField(Signal(""), "Password"), Ios.TextArea(Signal(""), "Notes")));
        w.Get(Role.Slider).Name.Should().Be("Volume");
        w.Get(Role.TextField).Name.Should().Be("Name");
        w.Get(Role.PasswordField).Name.Should().Be("Password");
        w.Get(Role.TextArea).Name.Should().Be("Notes");
    });

    [Fact]
    public void A_page_control_turns_a_page_by_a_press_beside_the_dot_by_sliding_and_for_a_screen_reader() => OnPhone(felt =>
    {
        var page = Signal(1);
        using var w = Window(() => Ios.PageControl(page, static () => 5, background: true).Label("Page"));
        var node = w.Get(Role.Slider, "Page");
        node.Value.Should().Be("page 2 of 5");
        w.TouchDown(1, By(node, 40, 20)).TouchUp(1);
        page.Value.Should().Be(2);
        w.TouchDown(1, By(node, -40)).TouchUp(1);
        page.Value.Should().Be(1);
        w.TouchDown(1, By(node, 0)).TouchMove(1, By(node, 17)).TouchMove(1, By(node, 36)).TouchUp(1);
        page.Value.Should().Be(4);
        felt.Should().NotBeEmpty().And.OnlyContain(static h => h == Haptic.Selection);
        w.Do(node, AccessAction.Increment);
        page.Value.Should().Be(4, "it is the last");
        w.Do(node, AccessAction.Decrement);
        page.Value.Should().Be(3);
    });

    [Fact]
    public void A_search_field_clears_with_its_cross_and_keeps_the_focus() => TestWindow.Run(() =>
    {
        var search = Signal("");
        using var w = Window(() => Ios.SearchField(search).W(300));
        w.QueryAll(Role.Button).Should().BeEmpty();
        w.Click(w.Get(Role.SearchBox)).Type("milk");
        search.Value.Should().Be("milk");
        w.Draw().Click(w.Get(Role.Button));
        search.Value.Should().BeEmpty();
        w.Get(Role.SearchBox).Node.IsFocused.Should().BeTrue();
    });

    [Fact]
    public void A_picker_takes_the_row_it_stops_on_and_follows_the_app() => OnPhone(felt =>
    {
        var fruit = Signal("Cherry");
        using var w = Window(() => Ios.Picker(fruit, [("Apple", "Apple"), ("Banana", "Banana"), ("Cherry", "Cherry"), ("Fig", "Fig")], "Fruit"));
        var node = w.Get(Role.SpinButton, "Fruit");
        (node.Value, node.Bounds.Height).Should().Be(("Cherry", 216));
        w.TouchDown(1, By(node, 0)).TouchMove(1, By(node, 0, 20)).TouchMove(1, By(node, 0, 64)).Advance(Ms(200)).TouchUp(1).Advance(Ms(1000));
        fruit.Value.Should().Be("Apple");
        felt.Should().Equal(Haptic.Selection, Haptic.Selection);
        fruit.Value = "Fig";
        w.Advance(Ms(1000));
        w.Get(Role.SpinButton, "Fruit").Value.Should().Be("Fig");
    });

    [Theory]
    [InlineData("picker"), InlineData("no rows"), InlineData("slider"), InlineData("stepper"), InlineData("segmented"), InlineData("no segments"), InlineData("pages"), InlineData("no pages")]
    public void Building_a_control_never_writes_the_apps_value(string control) => TestWindow.Run(() =>
    {
        var word = Signal("Kiwi");
        var number = Signal(200.0);
        var page = Signal(9);
        using var w = Window(() => control switch
        {
            "picker" => Ios.Picker(word, [("Apple", "Apple"), ("Fig", "Fig")], "Fruit"),
            "no rows" => Ios.Picker(word, ReadOnlySpan<(string, string)>.Empty, "Fruit"),
            "slider" => Ios.Slider(number),
            "stepper" => Ios.Stepper(number),
            "segmented" => Ios.Segmented(word, [("Apple", "Apple"), ("Fig", "Fig")]),
            "no segments" => Ios.Segmented(word, ReadOnlySpan<(string, string)>.Empty),
            "pages" => Ios.PageControl(page, static () => 5),
            _ => Ios.PageControl(page, static () => 0),
        });
        w.Advance(Ms(1000));
        (word.Value, number.Value, page.Value).Should().Be(("Kiwi", 200, 9));
        (word.Value, number.Value, page.Value) = ("Plum", 300, 12);
        w.Advance(Ms(1000));
        (word.Value, number.Value, page.Value).Should().Be(("Plum", 300, 12), "nor does following the app");
    });

    [Fact]
    public void A_picker_shows_the_first_row_for_a_value_none_has_and_a_press_takes_it() => TestWindow.Run(() =>
    {
        var fruit = Signal("Fig");
        using var w = Window(() => Ios.Picker(fruit, [("Apple", "Apple"), ("Banana", "Banana"), ("Fig", "Fig")], "Fruit"));
        fruit.Value = "Kiwi";
        w.Advance(Ms(1000));
        var node = w.Get(Role.SpinButton, "Fruit");
        node.Value.Should().BeNullOrEmpty("it doesn't say that Apple is chosen");
        w.TouchDown(1, By(node, 0)).TouchUp(1).Advance(Ms(1000));
        fruit.Value.Should().Be("Apple");
        w.TouchDown(1, By(node, 0, 32)).TouchUp(1).Advance(Ms(1000));
        fruit.Value.Should().Be("Banana");
    });

    [Fact]
    public void A_page_control_follows_how_many_pages_there_are() => TestWindow.Run(() =>
    {
        var (page, pages) = (Signal(0), Signal(0));
        using var w = Window(() => Ios.PageControl(page, () => pages.Value));
        w.QueryAll(Role.Slider).Should().BeEmpty("there is no page to say");
        pages.Value = 3;
        w.Draw();
        var three = w.Get(Role.Slider);
        (three.Value, three.Range).Should().Be(("page 1 of 3", new AccessRange(1, 1, 3)));
        pages.Value = 5;
        w.Draw();
        var five = w.Get(Role.Slider);
        five.Value.Should().Be("page 1 of 5");
        five.Bounds.Width.Should().BeApproximately(three.Bounds.Width + 2 * 17.667f, 0.01f);
        w.TouchDown(1, By(five, 0)).TouchMove(1, By(five, 17)).TouchMove(1, By(five, 36)).TouchUp(1);
        page.Value.Should().Be(4);
        pages.Value = 2;
        w.Draw();
        (page.Value, w.Get(Role.Slider).Value).Should().Be((4, "page 2 of 2"));
        w.Do(w.Get(Role.Slider), AccessAction.Decrement);
        page.Value.Should().Be(0, "a step goes from the page it shows");
    });

    [Fact]
    public void Tab_reaches_both_halves_of_a_stepper_and_a_finger_leaves_the_focus() => OnPhone(_ =>
    {
        var guests = Signal(2.0);
        using var w = Window(() => Div().Children(Ios.Button("Before"), Ios.Stepper(guests, 1, 8), Ios.Button("After")));
        string Focused() => w.QueryAll(Role.Button).Single(static b => b.Node.IsFocused).Name!;
        w.Tab().Tab();
        Focused().Should().Be("Decrement");
        w.Tab();
        Focused().Should().Be("Increment");
        w.Key(Key.Space);
        w.Key(Key.Enter);
        guests.Value.Should().Be(4);
        w.Tab();
        Focused().Should().Be("After");
        w.TouchDown(1, w.Get(Role.Button, "Increment")).TouchUp(1);
        guests.Value.Should().Be(5);
        Focused().Should().Be("After");
    });

    [Fact]
    public void A_stepper_keeps_the_focus_at_the_end_of_its_range() => OnPhone(_ =>
    {
        var guests = Signal(4.0);
        using var w = Window(() => Div().Children(Ios.Stepper(guests, 0, 5), Ios.Button("After")));
        var more = w.Tab().Tab().Get(Role.Button, "Increment").Node;
        w.Key(Key.Space).Key(Key.Space);
        (guests.Value, more.IsFocused).Should().Be((5, true));
        w.Tab();
        w.Get(Role.Button, "After").Node.IsFocused.Should().BeTrue();
    });

    [Fact]
    public void A_date_picker_keeps_the_day_in_the_month_and_the_date_in_its_range() => TestWindow.Run(() =>
    {
        var when = Signal(new DateTime(2027, 1, 31, 9, 30, 0));
        using var w = Window(() => Ios.DatePicker(when, IosDatePickerMode.Date, IosDatePickerStyle.Wheels, min: new DateTime(2026, 12, 25), max: new DateTime(2027, 6, 30)));
        var wheels = w.QueryAll(Role.SpinButton);
        wheels.Should().HaveCount(3);
        w.Do(wheels[0], AccessAction.Increment).Advance(Ms(1000));
        when.Value.Should().Be(new DateTime(2027, 2, 28, 9, 30, 0), "February has no 31st, and the time stays");
        w.Do(w.QueryAll(Role.SpinButton)[2], AccessAction.Decrement).Advance(Ms(1000));
        when.Value.Should().Be(new DateTime(2026, 12, 25, 9, 30, 0), "the range starts there");
    });

    [Fact]
    public void A_compact_date_opens_a_calendar_whose_day_it_takes() => TestWindow.Run(() =>
    {
        var when = Signal(new DateTime(2026, 12, 30, 9, 30, 0));
        using var w = Window(() => Ios.DatePicker(when, IosDatePickerMode.DateAndTime));
        var parts = w.QueryAll(Role.Button);
        parts.Should().HaveCount(2);
        w.Click(parts[0]).Advance(Ms(1000));
        w.Click(w.QueryAll(Role.Button).Single(static b => b.Name?.Contains("15", StringComparison.Ordinal) == true)).Advance(Ms(1000));
        when.Value.Should().Be(new DateTime(2026, 12, 15, 9, 30, 0));
    });

    [Fact]
    public void A_compact_time_goes_under_its_date_where_the_text_is_too_large_for_both() => OnPhone(_ =>
    {
        using var w = Window(static () => Div().FlexRow().W(280).Child(Ios.DatePicker(Signal(new DateTime(2026, 12, 30, 9, 30, 0)), IosDatePickerMode.DateAndTime)));
        Bounds Of(string label) => w.QueryAll(Role.Button).Single(b => b.Name!.StartsWith(label, StringComparison.Ordinal)).Bounds;
        Of("Time").Y.Should().BeLessThan(Of("Date").Bottom);
        Preferences.TextScale = 2.25f;
        w.Draw();
        Of("Time").Y.Should().BeGreaterThanOrEqualTo(Of("Date").Bottom);
        Of("Date").Right.Should().BeLessThanOrEqualTo(280 + Of("Date").X);
    });

    public static TheoryData<string> Popups => ["alert", "three answers", "with a field", "sheet", "sheet by its button", "menu", "pop-up button", "popover", "calendar"];

    [Theory]
    [MemberData(nameof(Popups))]
    public void What_opens_stays_on_the_screen_and_shows_all_its_text_at_the_largest_sizes(string popup) => OnPhone(_ =>
    {
        const string Delete = "Delete “Holiday”?", Gone = "The album is deleted from all your devices. This can’t be undone.";
        var open = Signal(popup is "alert" or "three answers" or "with a field" or "sheet");
        IosAlertButton[] two = [new("Cancel", IosButtonRole.Cancel), new("Delete", IosButtonRole.Destructive)];
        IosAlertButton[] three = [new("Delete Album", IosButtonRole.Destructive), new("Delete Album and Photos", IosButtonRole.Destructive), new("Cancel", IosButtonRole.Cancel)];
        var titles = Titles("Copy", "Duplicate", "Show Hidden Files");
        var menu = new Menu<string>(titles);
        var chosen = new SelectionModel<string>();
        var details = new ChangeDetails(ChangeReason.None);
        chosen.Replace("Duplicate", ref details);
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().FlexCol().ItemsStart().P(20).Child(popup switch
        {
            "alert" => Ios.Alert(open, Delete, Gone, two),
            "three answers" => Ios.Alert(open, Delete, Gone, three),
            "with a field" => Ios.Alert(open, Delete, static () => Gone, two, static () => Ios.AlertField(Signal(""), "Name")),
            "sheet" => Ios.ActionSheet(open, Delete, Gone, three),
            "sheet by its button" => Ios.ActionSheet(Ios.Button("Open"), Delete, Gone, three),
            "menu" => Ios.PullDownButton("Open", menu, () => [Ios.MenuItem(menu, "Copy"), Ios.MenuItem(menu, "Duplicate", subtitle: "In this folder"), Ios.MenuItem(menu, "Show Hidden Files")]),
            "pop-up button" => Ios.PopUpButton(titles, chosen),
            "popover" => Ios.Popover(Ios.Button("Open"), static () => Ios.Label(Gone, IosTextStyle.Body).P(20)),
            _ => Ios.DatePicker(Signal(new DateTime(2026, 12, 30))),
        })), new Size(402, 874)).SetInsets(new WindowInsets(new Edges(62, 0, 34, 0), 0));
        w.Advance(TimeSpan.FromSeconds(1));
        if (!open.Value)
        {
            w.Click(w.QueryAll(Role.Button)[0]).Advance(TimeSpan.FromSeconds(1));
        }

        w.ShouldFitLargeText(popup);
        foreach (float body in new[] { 17f, 23f, 28f, 40f, 53f })
        {
            Preferences.TextScale = body / 17f;
            w.Advance(TimeSpan.FromSeconds(1));
            var panel = new[] { Role.AlertDialog, Role.Dialog, Role.Menu, Role.ListBox }.SelectMany(role => w.QueryAll(role)).First().Bounds;
            panel.X.Should().BeGreaterThanOrEqualTo(0, "at {0} points", body);
            panel.Y.Should().BeGreaterThanOrEqualTo(62, "at {0} points", body);
            panel.Right.Should().BeLessThanOrEqualTo(402, "at {0} points", body);
            panel.Bottom.Should().BeLessThanOrEqualTo(840, "at {0} points", body);
        }

        w.SetInsets(w.Insets with { Keyboard = 336 }).Advance(TimeSpan.FromSeconds(1));
        foreach (string answer in popup is "alert" or "with a field" ? new[] { "Delete", "Cancel" } : [])
        {
            var button = w.Get(Role.Button, answer).Node;
            var view = button.Parent;
            while (view.Style.OverflowY != Overflow.Scroll)
            {
                view = view.Parent;
            }

            button.WindowBounds().Box.Y.Should().BeGreaterThanOrEqualTo(view.WindowBounds().Box.Y, "nothing scrolls up to {0}", answer);
        }
    });

    /// <summary>A phone on its side with the keyboard up: its window, what the keyboard covers, and how many answers the alert has.</summary>
    [Theory]
    [InlineData(874, 402, 224, 2)]
    [InlineData(874, 402, 224, 3)]
    [InlineData(667, 375, 200, 2)]
    [InlineData(667, 375, 200, 3)]
    [InlineData(568, 320, 200, 2)]
    [InlineData(568, 320, 200, 3)]
    public void An_alerts_field_is_seen_and_its_answers_are_reached_on_a_phone_on_its_side_with_the_keyboard_up(int width, int height, int keyboard, int count) => OnPhone(_ =>
    {
        foreach (float body in new[] { 17f, 23f, 28f, 40f, 53f })
        {
            Preferences.TextScale = body / 17f;
            foreach (string answer in new[] { "Save", "Cancel", "Later" }.Take(count))
            {
                string at = $"at {body} points";
                var (open, name, said) = (Signal(true), Signal(""), "");
                IosAlertButton[] answers = [new("Cancel", IosButtonRole.Cancel, () => said = "Cancel"), new("Save", IosButtonRole.Primary, () => said = "Save"), new("Later", IosButtonRole.Normal, () => said = "Later")];
                var insets = new WindowInsets(new Edges(0, 62, 20, 62), 0);
                using var w = new TestWindow(() => Ios.Root(Div().SizeFull().Child(Ios.Alert(open, "New Folder", static () => "Enter a name for this folder.",
                    answers.AsSpan(0, count), () => Ios.AlertField(name, "Name")))), new Size(width, height)).SetInsets(insets);
                w.Advance(Ms(1000));
                w.SetInsets(insets with { Keyboard = keyboard }).Advance(Ms(1000));
                float bottom = height - keyboard;
                var field = w.Get(Role.TextField, "Name").Node;
                field.IsFocused.Should().BeTrue(at);
                var seen = Seen(field, bottom);
                seen.Height.Should().BeGreaterThanOrEqualTo(Math.Min(44, field.WindowBounds().Box.Height), "the field is where one types, {0}", at);
                w.Type("Ana");
                name.Value.Should().Be("Ana");

                var button = w.Get(Role.Button, answer).Node;
                for (int i = 0; i < 12 && Seen(button, bottom).Height < 40; i++)
                {
                    var over = Seen(Scroller(button), bottom);
                    float away = button.WindowBounds().Box.Y > over.Y ? -30 : 30;
                    var from = new Point(over.X + 8, over.Y + over.Height / 2);
                    w.TouchDown(1, from).Advance(Ms(16)).TouchMove(1, new Point(from.X, from.Y + away / 2)).Advance(Ms(16)).TouchMove(1, new Point(from.X, from.Y + away)).Advance(Ms(200)).TouchUp(1).Advance(Ms(1000));
                }

                var shown = Seen(button, bottom);
                shown.Height.Should().BeGreaterThanOrEqualTo(40, "a finger scrolls to {0}, {1}", answer, at);
                w.TouchDown(1, new Point(shown.X + shown.Width / 2, shown.Y + shown.Height / 2)).TouchUp(1).Advance(Ms(1000));
                said.Should().Be(answer, at);
                open.Value.Should().BeFalse();
            }
        }

        static Node Scroller(Node node)
        {
            do
            {
                node = node.Parent;
            }
            while (node.Style.OverflowY != Overflow.Scroll);
            return node;
        }

        static Bounds Seen(Node node, float bottom)
        {
            var box = node.WindowBounds().Box;
            float top = Math.Max(0, box.Y), end = Math.Min(bottom, box.Bottom);
            for (var n = node.Parent; n.IsAlive; n = n.Parent)
            {
                if (n.Style.ClipsContent)
                {
                    var clip = n.WindowBounds().Box;
                    (top, end) = (Math.Max(top, clip.Y), Math.Min(end, clip.Bottom));
                }
            }

            return new Bounds(box.X, top, box.Width, Math.Max(0, end - top));
        }
    });

    [Theory]
    [InlineData(17, true)]
    [InlineData(33, true)]
    [InlineData(40, false)]
    public void An_alerts_two_answers_stand_side_by_side_while_both_have_room(float body, bool beside) => OnPhone(_ =>
    {
        using var w = Window(static () => Ios.Alert(Signal(true), "Allow Notifications?", "You can change this later in Settings.",
            [new("Cancel", IosButtonRole.Cancel), new("Allow", IosButtonRole.Primary)]));
        Preferences.TextScale = body / 17f;
        w.Advance(TimeSpan.FromSeconds(1));
        var (cancel, allow) = (w.Get(Role.Button, "Cancel").Bounds, w.Get(Role.Button, "Allow").Bounds);
        cancel.Width.Should().BeApproximately(beside ? 140 : 288, 0.01f);
        allow.Width.Should().BeApproximately(cancel.Width, 0.01f);
        (cancel.Y == allow.Y).Should().Be(beside);
    });

    [Fact]
    public void A_menu_covers_its_button_and_a_tap_on_an_item_does_it_and_closes() => OnPhone(_ =>
    {
        string did = "";
        var menu = new Menu<string>(Titles("Copy", "Delete")) { OnAction = (k, _) => did = k };
        using var w = Window(() => Ios.PullDownButton("Options", menu, () => [Ios.MenuItem(menu, "Copy"), Ios.MenuItem(menu, "Delete", role: IosButtonRole.Destructive)]));
        var button = w.Get(Role.Button, "Options");
        w.TouchDown(1, button);
        menu.Open.Should().BeFalse();
        w.TouchUp(1).Advance(Ms(1000));
        var opened = w.Get(Role.Menu);
        opened.Bounds.Width.Should().Be(250);
        opened.Bounds.Y.Should().BeLessThanOrEqualTo(button.Bounds.Bottom);
        w.Get(Role.MenuItem, "Copy").Bounds.Height.Should().Be(42);
        w.TouchDown(1, w.Get(Role.MenuItem, "Delete")).TouchUp(1).Advance(Ms(1000));
        did.Should().Be("Delete");
        w.QueryAll(Role.Menu).Should().BeEmpty();
    });

    [Theory]
    [InlineData(PointerKind.Mouse)]
    [InlineData(PointerKind.Pen)]
    [InlineData(PointerKind.Touch)]
    public void A_quick_press_opens_a_menu_over_its_button_and_chooses_nothing_in_it(PointerKind pointer) => OnPhone(_ =>
    {
        string did = "";
        var repeat = new SelectionModel<string>();
        var menu = new Menu<string>(Titles("Copy", "Delete")) { OnAction = (k, _) => did = k };
        using var w = Window(() => Div().FlexCol().Gap(300).Children(
            Ios.PullDownButton("Options", menu, () => [Ios.MenuItem(menu, "Copy"), Ios.MenuItem(menu, "Delete")]),
            Ios.PopUpButton(Titles("Daily", "Weekly"), repeat, IosButtonStyle.Gray, placeholder: "Never", label: "Repeat")));
        w.PointerKind = pointer;
        foreach (var (button, role) in new[] { ("Options", Role.Menu), ("Repeat", Role.ListBox) })
        {
            w.Press(w.Get(Role.Button, button)).Advance(Ms(90)).Release().Advance(Ms(1000));
            w.QueryAll(role).Should().ContainSingle($"{button} stays open");
            w.Key(Key.Escape).Advance(Ms(1000));
        }

        did.Should().BeEmpty();
        repeat.IsSelected("Daily").Should().BeFalse();
        repeat.IsSelected("Weekly").Should().BeFalse();
    });

    [Fact]
    public void A_pop_up_button_shows_what_is_chosen_from_it() => OnPhone(_ =>
    {
        var repeat = new SelectionModel<string>();
        using var w = Window(() => Ios.PopUpButton(Titles("Daily", "Weekly"), repeat, IosButtonStyle.Gray, placeholder: "Never", label: "Repeat"));
        w.TouchDown(1, w.Get(Role.Button, "Repeat")).TouchUp(1).Advance(Ms(1000));
        w.TouchDown(1, w.Get(Role.Option, "Weekly")).TouchUp(1).Advance(Ms(1000));
        repeat.IsSelected("Weekly").Should().BeTrue();
        w.Get(Role.Button, "Repeat").Value.Should().Be("Weekly");

        w.TouchDown(1, w.Get(Role.Button, "Repeat")).TouchUp(1).Advance(Ms(1000));
        bool Shaded(string title) => w.Get(Role.Option, title).Node.Style.Background is { A: > 0 };
        Shaded("Weekly").Should().BeFalse("UIKit's says what is chosen with the check mark alone");
        w.Key(Key.Up);
        (Shaded("Daily"), Shaded("Weekly")).Should().Be((true, false));
        w.Key(Key.Down);
        Shaded("Weekly").Should().BeTrue();
    });

    [Fact]
    public void A_context_menu_opens_under_a_finger_that_holds_and_is_felt() => OnPhone(felt =>
    {
        var menu = new ContextMenu<string>(Titles("Open", "Share"));
        using var w = Window(() => Ios.ContextMenu(Div().Size(200).Label("Card").Role(Role.Group), menu, () => [Ios.MenuItem(menu, "Open"), Ios.MenuItem(menu, "Share")]));
        w.TouchDown(1, w.Get(Role.Group, "Card")).Advance(Ms(100));
        w.QueryAll(Role.Menu).Should().BeEmpty();
        w.Advance(Ms(900));
        w.Get(Role.MenuItem, "Share").Should().NotBeNull();
        felt.Should().Equal(Haptic.MediumImpact);
        w.TouchUp(1).Advance(Ms(1000));
        w.Get(Role.MenuItem, "Share").Should().NotBeNull("lifting leaves it open");
    });

    public static TheoryData<string, bool, bool> Turns()
    {
        var data = new TheoryData<string, bool, bool>();
        foreach (string what in new[] { "menu", "pop-up", "calendar", "popover", "long menu" })
        {
            data.Add(what, true, true);
            data.Add(what, true, false);
            data.Add(what, false, true);
            data.Add(what, false, false);
        }

        return data;
    }

    /// <summary>A popup finds its size and its side together: as high as one side lets it be, then as high as the next. The frame that opens it, or turns the phone, shows where that ends.</summary>
    [Theory]
    [MemberData(nameof(Turns))]
    public void What_a_button_opened_finds_its_place_as_the_phone_turns(string what, bool landscapeFirst, bool insetsFirst) => OnPhone(_ =>
    {
        var date = Signal(new DateTime(2026, 12, 30));
        Size landscape = new(844, 390), portrait = new(390, 844);
        WindowInsets low = new(new Edges(0, 59, 21, 59), 0), high = new(new Edges(59, 0, 34, 0), 0);
        foreach (bool atBottom in new[] { true, false })
        {
            var menu = new Menu<string>(Titles([.. Enumerable.Range(0, what == "long menu" ? 12 : 2).Select(static i => $"Item {i}")]));
            Node Build() => what switch
            {
                "calendar" => Ios.DatePicker(date),
                "pop-up" => Ios.PopUpButton(menu.Items, new SelectionModel<string>(), placeholder: "Go"),
                "popover" => Ios.Popover(Ios.Button("Go"), static () => Div().W(280).H(300)),
                _ => Ios.PullDownButton("Go", menu, () => [.. Enumerable.Range(0, menu.Items.Count).Select(i => Ios.MenuItem(menu, $"Item {i}"))]),
            };
            using var w = new TestWindow(() => Ios.Root((atBottom ? Div().JustifyEnd() : Div()).SizeFull().FlexCol().ItemsEnd().P(20).Child(Build())),
                landscapeFirst ? landscape : portrait);
            w.SetInsets(landscapeFirst ? low : high);
            w.TouchDown(1, w.QueryAll(Role.Button)[0]).TouchUp(1).Advance(Ms(1000));
            AccessNode Panel() => w.Query(Role.Menu) ?? w.Query(Role.ListBox) ?? w.Get(Role.Dialog);
            if (insetsFirst)
            {
                w.SetInsets(landscapeFirst ? high : low);
            }

            w.Resize(landscapeFirst ? portrait : landscape);
            w.SetInsets(landscapeFirst ? high : low);
            var at = Panel().Node.WindowBounds();
            at.Box.Width.Should().BeGreaterThan(200);
            Bounds clear = at.Insets.ClearArea(at.Window), box = at.Box;
            (box.X >= clear.X && box.Right <= clear.Right && box.Y >= clear.Y && box.Bottom <= clear.Bottom).Should().BeTrue($"{box} lies in {clear}");
            w.Advance(Ms(1000));
            Panel().Node.WindowBounds().Box.Should().Be(box, "it was there at once");
        }
    });

    [Fact]
    public void An_alert_asks_in_the_middle_and_only_a_button_answers_it() => OnPhone(_ =>
    {
        string did = "";
        var open = Signal(false);
        using var w = Window(() => Ios.Alert(open, "Delete it?", "It is deleted everywhere.",
            [new("Cancel", IosButtonRole.Cancel, () => did += "cancel "), new("Delete", IosButtonRole.Destructive, () => did += "delete ")]));
        open.Value = true;
        w.Advance(Ms(1000));
        var alert = w.Get(Role.AlertDialog, "Delete it?");
        alert.Bounds.Width.Should().Be(320);
        (alert.Bounds.X + alert.Bounds.Width / 2).Should().BeApproximately(640, 0.5f);
        Bounds cancel = w.Get(Role.Button, "Cancel").Bounds, delete = w.Get(Role.Button, "Delete").Bounds;
        (cancel.Width, cancel.Height, delete.X - cancel.Right).Should().Be((140, 48, 8));
        w.TouchDown(1, new Point(5, 5)).TouchUp(1).Advance(Ms(1000));
        open.Value.Should().BeTrue("a tap outside doesn't answer it");
        w.TouchDown(1, w.Get(Role.Button, "Delete")).TouchUp(1).Advance(Ms(1000));
        (open.Value, did).Should().Be((false, "delete "));
        open.Value = true;
        w.Advance(Ms(1000)).Key(Key.Escape).Advance(Ms(1000));
        (open.Value, did).Should().Be((false, "delete cancel "));
    });

    [Fact]
    public void An_action_sheet_by_its_button_leaves_the_cancel_button_out_and_a_tap_outside_cancels() => OnPhone(_ =>
    {
        string did = "";
        using var w = Window(() => Ios.ActionSheet(Ios.Button("Delete"), null, null,
            [new("Delete Photo", IosButtonRole.Destructive, () => did += "delete "), new("Cancel", IosButtonRole.Cancel, () => did += "cancel ")]));
        w.TouchDown(1, w.Get(Role.Button, "Delete")).TouchUp(1).Advance(Ms(1000));
        w.QueryAll(Role.Button, "Cancel").Should().BeEmpty();
        w.TouchDown(1, new Point(900, 700)).TouchUp(1).Advance(Ms(1000));
        did.Should().Be("cancel ");
        w.TouchDown(1, w.Get(Role.Button, "Delete")).TouchUp(1).Advance(Ms(1000));
        w.TouchDown(1, w.Get(Role.Button, "Delete Photo")).TouchUp(1).Advance(Ms(1000));
        did.Should().Be("cancel delete ");
    });

    [Fact]
    public void Someone_who_asks_for_less_motion_sees_no_knob_slide_and_no_alert_grow() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        Signal<bool> on = Signal(false), open = Signal(false);
        using var w = Window(() => Div().Children(Ios.Switch(on, "Wi-Fi"), Ios.Alert(open, "Sure?", (string?)null, [new("Yes", IosButtonRole.Primary)])));
        w.Draw();
        var knob = w.Get(Role.Switch).Node.FirstChild;
        float off = knob.WindowBounds().Box.X;
        on.Value = true;
        open.Value = true;
        w.Draw().Draw();
        knob.WindowBounds().Box.X.Should().Be(off + 22, "it is there at once");
        w.Get(Role.AlertDialog, "Sure?").Node.WindowBounds().Box.Width.Should().Be(320, "it doesn't grow into place");
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        static readonly SvgDocument s_dot = SvgDocument.Parse("""<svg viewBox="0 0 26 26"><circle cx="13" cy="13" r="8" fill="currentColor"/></svg>""");

        static float Pulled(Node n) => !n.IsAlive ? 0 : n.ScrollState().Past.Y + Pulled(n.Parent);

        /// <summary>An iPhone's window with a whole screen in it.</summary>
        static TestWindow Screen(Func<Node> build)
        {
            PlatformConventions.Current = PlatformConventions.IOS;
            return new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(build())), new Size(402, 874), 3).SetInsets(new(new Edges(62, 0, 34, 0), 0));
        }

        /// <summary>Pressing, flipping, sliding, stepping, choosing and turning the skin's controls allocates nothing, frames included.</summary>
        [Theory]
        [InlineData("button"), InlineData("glass"), InlineData("switch"), InlineData("slider"), InlineData("segmented"), InlineData("pages"), InlineData("picker"), InlineData("dates"), InlineData("days"), InlineData("years"), InlineData("spinner"), InlineData("switch slid"), InlineData("menu")]
        [InlineData("row"), InlineData("row swiped"), InlineData("row moved"), InlineData("row moved at the edge"), InlineData("tab"), InlineData("tabs slid"), InlineData("sheet"), InlineData("page"), InlineData("page pulled"), InlineData("back")]
        public void Using_a_control_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            int presses = 0;
            var on = Signal(false);
            var volume = Signal(50.0);
            var view = Signal(1);
            var page = Signal(1);
            var when = Signal(new DateTime(2026, 12, 15, 9, 30, 0));
            var menu = new Menu<string>(Titles("Copy", "Paste", "Delete"));
            var open = Signal(true);
            var path = new ScreenPath<string>("Mail", "Inbox");
            Node Rows() => Ios.List(IosListStyle.Plain, () => Ios.Section(null, null, [.. Enumerable.Range(1, 40).Select(n =>
                Ios.SwipeActions(Ios.Row($"Row {n}", accessory: IosAccessory.Chevron).OnClick(_ => presses++), static () => [new("Delete", static () => { }) { Destructive = true }]))]));
            Node Page(string title) => Ios.Page(new() { Title = () => title, Large = true, Refresh = static () => Task.CompletedTask, Trailing = static () => [Ios.BarButton("Edit", static () => { })] }, Rows);
            string[] songs = [.. Enumerable.Range(1, 40).Select(static n => $"Song {n}")];
            using var w = scenario switch
            {
                "row" or "row swiped" or "page" or "page pulled" => Screen(() => Page("Mail")),
                "row moved" or "row moved at the edge" => Screen(() => Ios.Page(new() { Title = static () => "Songs" }, () => Ios.List(IosListStyle.InsetGrouped,
                    () => Ios.Section(() => songs, static s => Ios.Row(s), editing: static () => true, onMove: static (_, _) => { })))),
                "tab" or "tabs slid" => Screen(() => Ios.Tabs(new(view, [.. Titles("One", "Two", "Three").Items.Select(t => new IosTab(() => t, s_dot, () => Page(t)))]))),
                "sheet" => Screen(() => Div().SizeFull().Children(Page("Mail"), Ios.Sheet(open, () => Page("Letter"), new() { Detents = [IosDetent.Medium, IosDetent.Large] }))),
                "back" => Screen(() => Ios.NavigationStack(new ScreenStack<string>(path, s => Page(s.Value)) { Title = static s => s })),
                _ => Window(Control),
            };
            Node Control() => scenario switch
            {
                "button" => Ios.Button("Save", IosButtonStyle.Filled).OnClick(_ => presses++),
                "glass" => Ios.Button("Save", IosButtonStyle.Glass).OnClick(_ => presses++),
                "switch" or "switch slid" => Ios.Switch(on, "Wi-Fi"),
                "slider" => Ios.Slider(volume).W(300),
                "segmented" => Ios.Segmented(view, [(0, "Day"), (1, "Week"), (2, "Month")]),
                "pages" => Ios.PageControl(page, static () => 5),
                "picker" => Ios.Picker(view, [(0, "Apple"), (1, "Banana"), (2, "Cherry"), (3, "Fig")], "Fruit"),
                "dates" or "years" => Ios.DatePicker(when, style: IosDatePickerStyle.Wheels),
                "days" => Ios.DatePicker(when, IosDatePickerMode.DateAndTime, IosDatePickerStyle.Wheels),
                "menu" => Ios.PullDownButton("Edit", menu, () => [Ios.MenuItem(menu, "Copy"), Ios.MenuItem(menu, "Paste"), Ios.MenuItem(menu, "Delete")]),
                _ => Ios.ActivityIndicator(),
            };
            Action<int> arrows = i => w.Key(i % 4 < 2 ? Key.Down : Key.Up);
            Action<int> step;
            Func<float>? changes = null;
            switch (scenario)
            {
                case "button" or "glass":
                    var save = w.Get(Role.Button, "Save");
                    step = i => { if (i % 2 == 0) { w.Press(save); } else { w.Release(); } };
                    break;
                case "switch":
                    w.Get(Role.Switch).Node.Focus();
                    step = i => { if (i % 20 == 0) { w.Key(Key.Space); } w.Advance(TimeSpan.FromMilliseconds(16)); };
                    break;
                case "switch slid":
                    var knob = w.Get(Role.Switch);
                    w.TouchDown(1, By(knob, 0));
                    step = i => w.TouchMove(1, By(knob, i % 40 - 20)).Advance(TimeSpan.FromMilliseconds(16));
                    break;
                case "slider":
                    var slider = w.Get(Role.Slider);
                    var middle = slider.Bounds;
                    w.TouchDown(1, By(slider, 0));
                    step = i => w.TouchMove(1, new Point(middle.X + 40 + i % 60 * 3, middle.Y + 5));
                    break;
                case "segmented":
                    w.Click(w.Get(Role.RadioButton, "Week"));
                    step = i => { if (i % 20 == 0) { w.Key(i % 40 == 0 ? Key.Right : Key.Left); } w.Advance(TimeSpan.FromMilliseconds(16)); };
                    break;
                case "pages":
                    w.Get(Role.Slider).Node.Focus();
                    step = i => w.Key(i % 4 < 2 ? Key.Right : Key.Left);
                    break;
                case "picker":
                    w.Get(Role.SpinButton).Node.Focus();
                    step = i => { if (i % 20 == 0) { arrows(i / 20); } w.Advance(TimeSpan.FromMilliseconds(16)); };
                    break;
                case "dates":
                    w.QueryAll(Role.SpinButton)[1].Node.Focus();
                    step = i => { if (i % 20 == 0) { arrows(i / 20); } w.Advance(TimeSpan.FromMilliseconds(16)); };
                    break;
                case "days" or "years":
                    var turned = By(w.Get(Role.SpinButton, scenario == "days" ? "Day" : "Year"), 0);
                    w.TouchDown(1, turned).TouchMove(1, new Point(turned.X, turned.Y - 20));
                    step = i => w.TouchMove(1, new Point(turned.X, turned.Y - 20 - i * 16)).Advance(TimeSpan.FromMilliseconds(16));
                    break;
                case "menu":
                    w.Click(w.Get(Role.Button, "Edit")).Advance(Ms(1000));
                    step = arrows;
                    break;
                case "row":
                    var tapped = new Point(150, 300);
                    step = i => { if (i % 2 == 0) { w.TouchDown(1, tapped); } else { w.TouchUp(1); } w.Advance(Ms(16)); };
                    changes = () => presses;
                    break;
                case "row swiped":
                    w.TouchDown(1, new Point(300, 300)).TouchMove(1, new Point(240, 300));
                    step = i => w.TouchMove(1, new Point(240 - i % 100, 300)).Advance(Ms(16));
                    changes = () => w.QueryAll(Role.Button, "Delete").Sum(static b => b.Bounds.X);
                    break;
                case "row moved" or "row moved at the edge":
                    var lines = w.QueryAll(Role.Image, IosStrings.Reorder)[2].Bounds;
                    float x = lines.X + lines.Width / 2, y = lines.Y + lines.Height / 2;
                    w.TouchDown(1, new Point(x, y)).TouchMove(1, new Point(x, y + 20));
                    bool edge = scenario != "row moved";
                    step = i => w.TouchMove(1, new Point(x, edge ? (i % 200 < 100 ? 830 : 125) + i % 2 : y + 20 + i % 60 * 4)).Advance(Ms(16));
                    changes = () => w.QueryAll(Role.ListItem).Sum(static r => r.Node.WindowBounds().Box.Y);
                    break;
                case "tabs slid":
                    Point from = By(w.Get(Role.Tab, "One"), 0), over = By(w.Get(Role.Tab, "Three"), 0);
                    w.TouchDown(1, from).TouchMove(1, new Point(from.X + 20, from.Y));
                    step = i => w.TouchMove(1, new Point(float.Lerp(from.X + 20, over.X, i % 60 / 59f), from.Y)).Advance(Ms(16));
                    var two = w.Get(Role.Tab, "Two").Node;
                    changes = () => two.Store.TextColorOf(two.Id).GetHashCode();
                    break;
                case "tab":
                    Point first = By(w.Get(Role.Tab, "One"), 0), second = By(w.Get(Role.Tab, "Two"), 0);
                    step = i => { if (i % 20 < 2) { var at = i % 40 < 20 ? first : second; if (i % 20 == 0) { w.TouchDown(1, at); } else { w.TouchUp(1); } } w.Advance(Ms(16)); };
                    changes = () => view.Value;
                    break;
                case "sheet":
                    w.Advance(Ms(1000)).TouchDown(1, new Point(200, 445)).TouchMove(1, new Point(200, 415));
                    step = i => w.TouchMove(1, new Point(200, 415 - i % 80 * 4)).Advance(Ms(16));
                    changes = () => w.Get(Role.Dialog).Node.WindowBounds().Box.Y;
                    break;
                case "page":
                    w.TouchDown(1, new Point(200, 700)).TouchMove(1, new Point(200, 680));
                    step = i => w.TouchMove(1, new Point(200, 680 - i % 60 * 3)).Advance(Ms(16));
                    changes = () => w.QueryAll(Role.ListItem)[0].Node.WindowBounds().Box.Y;
                    break;
                case "page pulled":
                    w.TouchDown(1, new Point(200, 300)).TouchMove(1, new Point(200, 320));
                    step = i => w.TouchMove(1, new Point(200, 320 + i % 30 * 2)).Advance(Ms(16));
                    changes = () => Pulled(w.QueryAll(Role.ListItem)[0].Node);
                    break;
                case "back":
                    w.TouchDown(1, new Point(2, 500)).TouchMove(1, new Point(40, 500));
                    step = i => w.TouchMove(1, new Point(40 + i % 60 * 4, 500)).Advance(Ms(16));
                    changes = () => w.QueryAll(Role.ListItem).Max(static r => r.Node.WindowBounds().Box.X);
                    break;
                default:
                    step = _ => w.Advance(TimeSpan.FromMilliseconds(16));
                    break;
            }

            long bytes = Allocation.Steady(step, 240, 320);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 320 steps");
            if (changes is null)
            {
                return;
            }

            var seen = new HashSet<float>();
            for (int i = 0; i < 40; i++)
            {
                step(i);
                seen.Add(changes());
            }

            seen.Count.Should().BeGreaterThan(1, "a gesture that misses costs nothing either");
        });
    }
}
