using System.Collections.Immutable;

using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The headless selection controls and displays, driven as a person would: switches, check boxes and their groups,
/// radio groups, progress bars, meters, separators and avatars.
/// </summary>
public class HeadlessControlsTests
{
    static readonly Rgba Red = new(1, 0, 0, 1), Blue = new(0, 0, 1, 1);

    static Node Box(int w = 20) => Div().W(w).H(20);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    [Fact]
    public void A_switch_flips_by_click_Enter_Space_and_its_label_and_its_thumb_has_its_states() => TestWindow.Run(() =>
    {
        bool refuse = false;
        var asked = new List<(bool Value, PointerKind? Pointer)>();
        var wifi = new Switch { OnChange = (v, ref d) => { asked.Add((v, d.Pointer)); if (refuse) { d.Cancel(); } } };
        Node thumb = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Gap(8).Children(
            wifi.Root(Box(40).Child(thumb = wifi.Thumb(Box()))),
            wifi.Label(Text("Wi-Fi"))));
        w.Get(Role.Switch).Name.Should().Be("Wi-Fi");
        w.Click(w.Get(Role.Switch));
        wifi.Checked.Should().BeTrue();
        w.Get(Role.Switch).Has(AccessStates.Checked).Should().BeTrue();
        ((thumb.States & NodeStates.Checked) != 0).Should().BeTrue();
        w.Key(Key.Enter);
        wifi.Checked.Should().BeFalse();
        w.Key(Key.Space);
        wifi.Checked.Should().BeTrue();
        w.Click(w.GetByText("Wi-Fi"));
        wifi.Checked.Should().BeFalse();
        FocusedName(w).Should().Be("Wi-Fi");
        refuse = true;
        w.Click(w.Get(Role.Switch));
        wifi.Checked.Should().BeFalse();
        asked.Should().Equal([(true, PointerKind.Mouse), (false, PointerKind.Keyboard), (true, PointerKind.Keyboard),
             (false, PointerKind.Mouse), (true, PointerKind.Mouse)]);
    });

    [Fact]
    public void A_read_only_switch_takes_focus_but_no_change_and_a_disabled_one_neither() => TestWindow.Run(() =>
    {
        var locked = Signal(true);
        var off = Signal(true);
        var sync = new Switch(true) { ReadOnly = () => locked.Value, Required = () => true };
        var beta = new Switch { Disabled = () => off.Value };
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            sync.Root(Box().Label("Sync")), beta.Root(Box().Label("Beta"))));
        w.Get(Role.Switch, "Sync").Has(AccessStates.ReadOnly | AccessStates.Required).Should().BeTrue();
        w.Tab();
        FocusedName(w).Should().Be("Sync");
        w.Key(Key.Space).Click(w.Get(Role.Switch, "Sync"));
        sync.Checked.Should().BeTrue();
        w.Tab();
        FocusedName(w).Should().Be("Sync");
        w.Click(w.Get(Role.Switch, "Beta"));
        beta.Checked.Should().BeFalse();
        locked.Value = false;
        off.Value = false;
        w.Click(w.Get(Role.Switch, "Sync")).Click(w.Get(Role.Switch, "Beta"));
        sync.Checked.Should().BeFalse();
        beta.Checked.Should().BeTrue();
    });

    [Fact]
    public void A_checkbox_checks_on_Space_released_not_on_Enter_and_shows_its_mark_while_checked() => TestWindow.Run(() =>
    {
        var terms = new Checkbox();
        Node mark = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            terms.Indicator(terms.Root(Box()), () => mark = Div().W(10).H(10)),
            terms.Label(Text("I agree"))));
        w.Get(Role.CheckBox).Name.Should().Be("I agree");
        mark.IsAlive.Should().BeFalse();
        w.Tab().Key(Key.Enter);
        terms.Checked.Should().BeFalse();
        w.Window.Dispatch(new KeyDownEvent(Key.Space, Modifiers.None));
        terms.Checked.Should().BeFalse();
        w.Window.Dispatch(new KeyUpEvent(Key.Space, Modifiers.None));
        terms.Checked.Should().BeTrue();
        w.Get(Role.CheckBox).Has(AccessStates.Checked).Should().BeTrue();
        mark.IsAlive.Should().BeTrue();
        ((mark.States & NodeStates.Checked) != 0).Should().BeTrue();
        w.Click(w.GetByText("I agree"));
        terms.Checked.Should().BeFalse();
        w.Advance(TimeSpan.FromMilliseconds(50));
        mark.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void An_indeterminate_checkbox_reads_as_mixed_until_it_is_pressed() => TestWindow.Run(() =>
    {
        var mixed = Signal(true);
        var all = new Checkbox { Indeterminate = () => mixed.Value, OnChange = (_, ref _) => mixed.Value = false };
        using var w = new TestWindow(() => Div().SizeFull().Child(all.Root(Box().Label("All"))));
        w.Get(Role.CheckBox).Has(AccessStates.Mixed).Should().BeTrue();
        w.Get(Role.CheckBox).Has(AccessStates.Checked).Should().BeFalse();
        w.Click(w.Get(Role.CheckBox));
        all.Checked.Should().BeTrue();
        w.Get(Role.CheckBox).Has(AccessStates.Mixed).Should().BeFalse();
        w.Get(Role.CheckBox).Has(AccessStates.Checked).Should().BeTrue();
    });

    static Node Apples(CheckboxGroup<string> g, Checkbox? parent, Func<bool>? galaDisabled = null) => g.Root(Div().SizeFull().Children(
        parent is null ? Div() : parent.Root(Box().Label("All apples")),
        g.Checkbox("fuji").Root(Box().Label("Fuji")),
        g.Checkbox("gala", galaDisabled).Root(Box().Label("Gala")),
        g.Checkbox("honeycrisp").Root(Box().Label("Honeycrisp"))));

    [Fact]
    public void A_checkbox_group_holds_the_checked_values_in_the_order_checked_and_can_refuse() => TestWindow.Run(() =>
    {
        bool refuse = false;
        var proposed = new List<string>();
        var g = new CheckboxGroup<string>("gala")
        {
            OnChange = (v, ref d) => { proposed.Add(string.Join(",", v)); if (refuse) { d.Cancel(); } },
        };
        using var w = new TestWindow(() => Apples(g, null));
        w.Get(Role.CheckBox, "Gala").Has(AccessStates.Checked).Should().BeTrue();
        w.Click(w.Get(Role.CheckBox, "Honeycrisp")).Click(w.Get(Role.CheckBox, "Fuji"));
        g.Value.Value.Should().Equal(["gala", "honeycrisp", "fuji"]);
        w.Click(w.Get(Role.CheckBox, "Gala"));
        g.Value.Value.Should().Equal(["honeycrisp", "fuji"]);
        refuse = true;
        w.Click(w.Get(Role.CheckBox, "Gala"));
        g.Value.Value.Should().Equal(["honeycrisp", "fuji"]);
        w.Get(Role.CheckBox, "Gala").Has(AccessStates.Checked).Should().BeFalse();
        proposed.Should().Equal(["gala,honeycrisp", "gala,honeycrisp,fuji", "honeycrisp,fuji", "honeycrisp,fuji,gala"]);
        g.Value.Value = ["fuji"];
        w.Get(Role.CheckBox, "Fuji").Has(AccessStates.Checked).Should().BeTrue();
        w.Get(Role.CheckBox, "Honeycrisp").Has(AccessStates.Checked).Should().BeFalse();
    });

    [Fact]
    public void A_parent_checkbox_checks_all_then_none_then_the_boxes_as_they_were_left() => TestWindow.Run(() =>
    {
        var g = new CheckboxGroup<string> { AllValues = ["fuji", "gala", "honeycrisp"] };
        var parent = g.Parent();
        using var w = new TestWindow(() => Apples(g, parent));
        var all = () => w.Get(Role.CheckBox, "All apples");
        (all().Has(AccessStates.Checked) || all().Has(AccessStates.Mixed)).Should().BeFalse();
        w.Click(all());
        g.Value.Value.Should().Equal(["fuji", "gala", "honeycrisp"]);
        all().Has(AccessStates.Checked).Should().BeTrue();
        w.Click(all());
        g.Value.Value.Should().BeEmpty();

        w.Click(w.Get(Role.CheckBox, "Gala"));
        all().Has(AccessStates.Mixed).Should().BeTrue();
        w.Click(all());
        g.Value.Value.Length.Should().Be(3);
        w.Click(all());
        g.Value.Value.Should().BeEmpty();
        w.Click(all());
        g.Value.Value.Should().Equal(["gala"]);
        w.Click(all());
        g.Value.Value.Length.Should().Be(3);
    });

    [Fact]
    public void A_disabled_box_keeps_its_state_through_the_parent_cycle() => TestWindow.Run(() =>
    {
        var g = new CheckboxGroup<string>("gala") { AllValues = ["fuji", "gala", "honeycrisp"] };
        var parent = g.Parent();
        using var w = new TestWindow(() => Apples(g, parent, galaDisabled: () => true));
        var all = () => w.Get(Role.CheckBox, "All apples");
        w.Click(all());
        g.Value.Value.Should().Equal(["fuji", "gala", "honeycrisp"]);
        w.Click(all());
        g.Value.Value.Should().Equal(["gala"]);
        w.Click(w.Get(Role.CheckBox, "Gala"));
        g.Value.Value.Should().Equal(["gala"]);
    });

    static Node Medium(Radio radio) => radio.Indicator(radio.Root(Box().Label("Medium")), static () => Box(8), keepMounted: true);

    static Node Sizes(RadioGroup<string?> g, Func<bool>? mediumDisabled = null) => g.Root(Div().SizeFull().FlexRow().Children(
        g.Radio("s").Root(Box().Label("Small")),
        Medium(g.Radio("m", mediumDisabled)),
        g.Radio("l").Root(Box().Label("Large"))));

    [Fact]
    public void A_radio_group_is_one_Tab_stop_on_the_chosen_radio_and_the_arrows_choose_as_they_move() => TestWindow.Run(() =>
    {
        var g = new RadioGroup<string?>("m");
        using var w = new TestWindow(() => Div().SizeFull().Children(Div().W(20).H(20).Focusable().Label("Before"),
            Sizes(g), Div().W(20).H(20).Focusable().Label("After")));
        w.Get(Role.RadioGroup).Role.Should().Be(Role.RadioGroup);
        w.Get(Role.RadioButton, "Medium").Has(AccessStates.Checked).Should().BeTrue();
        w.Tab().Tab();
        FocusedName(w).Should().Be("Medium");
        w.Key(Key.Right);
        FocusedName(w).Should().Be("Large");
        g.Value.Value.Should().Be("l");
        w.Key(Key.Right);
        ((FocusedName(w), g.Value.Value)).Should().Be(("Small", "s"));
        w.Key(Key.Up, Modifiers.Shift);
        ((FocusedName(w), g.Value.Value)).Should().Be(("Large", "l"));
        w.Key(Key.Down, Modifiers.Control);
        g.Value.Value.Should().Be("l");
        w.Tab();
        FocusedName(w).Should().Be("After");
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Large");
    });

    [Fact]
    public void The_arrows_pass_a_disabled_radio_and_Enter_and_a_chosen_radio_ask_nothing() => TestWindow.Run(() =>
    {
        var asked = new List<string?>();
        var g = new RadioGroup<string?>("s") { OnChange = (v, ref _) => asked.Add(v) };
        using var w = new TestWindow(() => Sizes(g, mediumDisabled: () => true));
        w.Tab();
        w.Key(Key.Right);
        ((FocusedName(w), g.Value.Value)).Should().Be(("Large", "l"));
        w.Click(w.Get(Role.RadioButton, "Medium"));
        g.Value.Value.Should().Be("l");
        w.Click(w.Get(Role.RadioButton, "Large")).Key(Key.Space);
        w.Key(Key.Left);
        FocusedName(w).Should().Be("Small");
        w.Key(Key.Enter);
        g.Value.Value.Should().Be("s");
        asked.Should().Equal(["l", "s"]);
    });

    [Fact]
    public void A_radio_group_can_refuse_and_a_read_only_group_moves_focus_without_choosing() => TestWindow.Run(() =>
    {
        bool refuse = true;
        var locked = Signal(false);
        var g = new RadioGroup<string?> { OnChange = (_, ref d) => { if (refuse) { d.Cancel(); } }, ReadOnly = () => locked.Value };
        using var w = new TestWindow(() => Div().SizeFull().Child(Sizes(g)));
        w.QueryAll(Role.RadioButton).Where(r => r.Has(AccessStates.Checked)).Should().BeEmpty();
        w.Tab();
        FocusedName(w).Should().Be("Small");
        w.Click(w.Get(Role.RadioButton, "Large"));
        g.Value.Value.Should().BeNull();
        refuse = false;
        locked.Value = true;
        w.Get(Role.RadioGroup).Has(AccessStates.ReadOnly).Should().BeTrue();
        w.Key(Key.Left);
        FocusedName(w).Should().Be("Medium");
        g.Value.Value.Should().BeNull();
        locked.Value = false;
        w.Key(Key.Space);
        g.Value.Value.Should().Be("m");
    });

    [Fact]
    public void A_vertical_radio_group_takes_only_Up_and_Down_and_reads_right_to_left_when_told() => TestWindow.Run(() =>
    {
        var down = new RadioGroup<string?>("s") { Orientation = Iodine.CSUI.Orientation.Vertical };
        var rtl = new RadioGroup<string?>("s") { Orientation = Iodine.CSUI.Orientation.Horizontal, Direction = TextDirection.RightToLeft };
        using var w = new TestWindow(() => Div().SizeFull().Children(Sizes(down), Sizes(rtl)));
        w.Tab().Key(Key.Right);
        down.Value.Value.Should().Be("s");
        w.Key(Key.Down);
        down.Value.Value.Should().Be("m");
        w.Tab().Key(Key.Left);
        rtl.Value.Value.Should().Be("m");
        w.Key(Key.Down);
        rtl.Value.Value.Should().Be("m");
    });

    [Fact]
    public void A_progress_bar_says_how_far_with_its_states_text_range_and_indicator_width() => TestWindow.Run(() =>
    {
        var sent = Signal<double?>(30);
        var upload = new Progress(() => sent.Value) { Min = 20, Max = 40 };
        Node root = default, fill = default, track = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(root = upload.Root(Div().W(200).Children(
            upload.Label(Text("Uploading")),
            track = upload.Track(Div().W(200).H(4).Child(fill = upload.Indicator(Div().H(4)))),
            upload.Value()))));
        var bar = w.Get(Role.ProgressBar);
        bar.Name.Should().Be("Uploading");
        bar.Value.Should().Be("50%");
        bar.Range.Should().Be(new AccessRange(30, 20, 40));
        fill.Layout.Width.Should().Be(100);
        w.Tree.Root.Descendants().FirstOrDefault(n => n.Name == "50%").Should().BeNull();
        (root.States & (NodeStates.Indeterminate | NodeStates.Complete)).Should().Be(NodeStates.None);

        sent.Value = 45;
        upload.Status.Should().Be(ProgressStatus.Complete);
        w.Get(Role.ProgressBar).Range.Should().Be(new AccessRange(40, 20, 40));
        fill.Layout.Width.Should().Be(200);
        ((track.States & NodeStates.Complete) != 0).Should().BeTrue();

        sent.Value = null;
        bar = w.Get(Role.ProgressBar);
        upload.Status.Should().Be(ProgressStatus.Indeterminate);
        bar.Value.Should().Be("indeterminate progress");
        double.IsNaN(bar.Range!.Value.Value).Should().BeTrue();
        upload.Text.Should().Be("");
        upload.Percent.Should().BeNull();
        ((fill.States & NodeStates.Indeterminate) != 0).Should().BeTrue();
        fill.Layout.Width.Should().Be(200);

        sent.Value = double.NaN;
        upload.Status.Should().Be(ProgressStatus.Indeterminate);
    });

    [Fact]
    public void A_progress_bar_writes_its_text_as_told() => TestWindow.Run(() =>
    {
        var done = Signal<double?>(3);
        var files = new Progress(() => done.Value)
        {
            Max = 8,
            Format = v => $"{v} of 8",
            ValueText = (text, raw) => raw is null ? "counting files" : $"{text} files",
        };
        Node value = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(
            files.Root(Div().Child(value = files.Value((text, raw) => $"[{text}]")))));
        w.Get(Role.ProgressBar).Value.Should().Be("3 of 8 files");
        value.Text.Should().Be("[3 of 8]");
        done.Value = null;
        w.Get(Role.ProgressBar).Value.Should().Be("counting files");
        value.Text.Should().Be("[indeterminate]");
    });

    [Fact]
    public void A_meter_always_has_a_value_and_reads_as_a_meter() => TestWindow.Run(() =>
    {
        var charge = Signal(0.25);
        var battery = new Meter(() => charge.Value) { Max = 1 };
        Node fill = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(battery.Root(Div().Children(
            battery.Label(Text("Battery")),
            battery.Track(Div().W(80).H(6).Child(fill = battery.Indicator(Div().H(6)))),
            battery.Value()))));
        var meter = w.Get(Role.Meter);
        ((meter.Name, meter.Value)).Should().Be(("Battery", "25%"));
        meter.Range.Should().Be(new AccessRange(0.25, 0, 1));
        fill.Layout.Width.Should().Be(20);
        charge.Value = double.NaN;
        w.Get(Role.Meter).Range.Should().Be(new AccessRange(0, 0, 1));
        charge.Value = 3;
        ((w.Get(Role.Meter).Range, w.Get(Role.Meter).Value)).Should().Be((new AccessRange(1, 0, 1), "100%"));
        fill.Layout.Width.Should().Be(80);
    });

    [Fact]
    public void A_separator_says_its_orientation_and_takes_no_focus() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Separator.Root(Div().H(1)),
            Separator.Root(Div().W(1).H(20), Iodine.CSUI.Orientation.Vertical)));
        var both = w.QueryAll(Role.Separator);
        both[0].Has(AccessStates.Horizontal).Should().BeTrue();
        both[1].Has(AccessStates.Vertical).Should().BeTrue();
        both[0].Has(AccessStates.Focusable).Should().BeFalse();
    });

    static Task RunAvatarLoad(Action test) => Task.Factory.StartNew(() => TestWindow.Run(test),
        TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    static void WaitForLoad(TestWindow w, Avatar avatar)
    {
        SpinWait.SpinUntil(() =>
        {
            if (w.Dispatcher.HasPosted)
            {
                w.Advance(TimeSpan.FromMilliseconds(20));
            }

            return avatar.Status != ImageLoadingStatus.Loading;
        }, TimeSpan.FromSeconds(10)).Should().BeTrue("the current avatar load should finish");
    }

    [Fact]
    public Task An_avatar_shows_its_fallback_until_the_image_loads_and_again_if_a_new_one_fails() => RunAvatarLoad(() =>
    {
        var dir = Directory.CreateTempSubdirectory("iodine-avatar-");
        try
        {
            var photo = Path.Combine(dir.FullName, "ada.png");
            Png.Write(photo, 4, 4, new byte[4 * 4 * 4]);
            var path = Signal<string?>(photo);
            var heard = new List<ImageLoadingStatus>();
            var avatar = new Avatar();
            using var w = new TestWindow(() => avatar.Root(Div().W(32).H(32)
                .Child(avatar.Image(Div().SizeFull(), () => path.Value, alt: static () => "Ada", onStatusChange: heard.Add))
                .Child(avatar.Fallback(Div().SizeFull(), () => Text("AL")))));
            avatar.Status.Should().Be(ImageLoadingStatus.Loading);
            w.GetByText("AL").Name.Should().Be("AL");
            w.Query(Role.Image, "Ada").Should().BeNull();
            WaitForLoad(w, avatar);
            avatar.Status.Should().Be(ImageLoadingStatus.Loaded);
            w.Query(Role.Image, "Ada").Should().NotBeNull();
            FluentActions.Invoking(() => w.GetByText("AL")).Should().ThrowExactly<InvalidOperationException>();

            path.Value = Path.Combine(dir.FullName, "missing.png");
            avatar.Status.Should().Be(ImageLoadingStatus.Loading);
            WaitForLoad(w, avatar);
            avatar.Status.Should().Be(ImageLoadingStatus.Error);
            w.Advance(TimeSpan.FromMilliseconds(50));
            w.Query(Role.Image, "Ada").Should().BeNull();
            w.GetByText("AL").Name.Should().Be("AL");
            heard.Should().Equal([ImageLoadingStatus.Loading, ImageLoadingStatus.Loaded, ImageLoadingStatus.Loading, ImageLoadingStatus.Error]);

            path.Value = null;
            avatar.Status.Should().Be(ImageLoadingStatus.Error);
        }
        finally { dir.Delete(recursive: true); }
    });

    [Fact]
    public Task An_avatar_loads_through_the_app_and_its_name_follows_the_person() => RunAvatarLoad(() =>
    {
        var person = Signal("ada");
        var asked = new Dictionary<string, (TaskCompletionSource<ImageData> Load, CancellationToken Cancel)>();
        var avatar = new Avatar();
        using var w = new TestWindow(() => avatar.Root(Div().W(32).H(32)
            .Child(avatar.Image(Div().SizeFull(), () => person.Value, alt: () => person.Value.ToUpperInvariant(), load: (key, cancel) =>
            {
                var load = new TaskCompletionSource<ImageData>();
                asked[key] = (load, cancel);
                return load.Task;
            }))));
        asked["ada"].Load.SetResult(ImageData.FromRgba(2, 2, new byte[16], premultiplied: true));
        WaitForLoad(w, avatar);
        w.Query(Role.Image, "ADA").Should().NotBeNull();

        person.Value = "grace";
        person.Value = "joan";
        asked["grace"].Cancel.IsCancellationRequested.Should().BeTrue();
        asked["joan"].Load.SetResult(ImageData.FromRgba(2, 2, new byte[16], premultiplied: true));
        asked["grace"].Load.SetException(new IOException("gone"));
        WaitForLoad(w, avatar);
        avatar.Status.Should().Be(ImageLoadingStatus.Loaded);
        w.Query(Role.Image, "JOAN").Should().NotBeNull();
        w.Tree.QueryAll(Role.Image).Should().ContainSingle();
    });

    [Fact]
    public void An_avatar_shows_an_image_the_app_has_and_its_fallback_while_there_is_none() => TestWindow.Run(() =>
    {
        var photo = Signal<ImageData?>(null);
        var avatar = new Avatar();
        using var w = new TestWindow(() => avatar.Root(Div().W(32).H(32)
            .Child(avatar.ImageFrom(Div().SizeFull(), () => photo.Value, alt: static () => "Ada"))
            .Child(avatar.Fallback(Div().SizeFull(), () => Text("AL")))));
        avatar.Status.Should().Be(ImageLoadingStatus.Idle);
        w.GetByText("AL").Name.Should().Be("AL");

        photo.Value = ImageData.FromRgba(2, 2, new byte[16], premultiplied: true);
        w.Draw();
        avatar.Status.Should().Be(ImageLoadingStatus.Loaded);
        w.Query(Role.Image, "Ada").Should().NotBeNull();

        photo.Value = null;
        w.Draw();
        avatar.Status.Should().Be(ImageLoadingStatus.Idle);
        w.GetByText("AL").Name.Should().Be("AL");
        w.Advance(TimeSpan.FromMilliseconds(50));
        w.Query(Role.Image, "Ada").Should().BeNull();
    });

    [Fact]
    public void A_picture_whose_text_is_empty_is_decoration_until_it_has_some() => TestWindow.Run(() =>
    {
        var name = Signal<string?>(null);
        var photo = ImageData.FromRgba(2, 2, new byte[16], premultiplied: true);
        var avatar = new Avatar();
        using var w = new TestWindow(() => avatar.Root(Div().W(32).H(32).Child(avatar.ImageFrom(Div().SizeFull(), () => photo, alt: () => name.Value))));
        w.Tree.QueryAll(Role.Image).Should().BeEmpty();

        name.Value = "Ada";
        w.Draw();
        w.Query(Role.Image, "Ada").Should().NotBeNull();

        name.Value = "";
        w.Draw();
        w.Tree.QueryAll(Role.Image).Should().BeEmpty();
    });

    [Fact]
    public void An_avatars_fallback_can_wait_so_a_quick_load_shows_no_flash() => TestWindow.Run(() =>
    {
        var avatar = new Avatar();
        using var w = new TestWindow(() => avatar.Root(Div().W(32).H(32)
            .Child(avatar.Fallback(Div().SizeFull(), () => Text("AL"), TimeSpan.FromMilliseconds(300)))));
        avatar.Status.Should().Be(ImageLoadingStatus.Idle);
        FluentActions.Invoking(() => w.GetByText("AL")).Should().ThrowExactly<InvalidOperationException>();
        w.Advance(TimeSpan.FromMilliseconds(200));
        FluentActions.Invoking(() => w.GetByText("AL")).Should().ThrowExactly<InvalidOperationException>();
        w.Advance(TimeSpan.FromMilliseconds(150));
        w.GetByText("AL").Name.Should().Be("AL");
    });

    [Fact]
    public void A_part_that_fades_by_its_opacity_stays_until_the_fade_ends() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        Presence presence = null!;
        Node part = default;
        using var w = new TestWindow(() =>
        {
            presence = new Presence(() => open.Value);
            return Div().SizeFull().Show(() => presence.Mounted, () => part = presence.Part(Div().W(50).H(50).Bg(Blue)
                .Opacity(() => presence.Status is TransitionStatus.None ? 1 : 0)
                .Transition(StyleProps.Opacity, 100, Easing.Linear)));
        });
        open.Value = true;
        w.Advance(TimeSpan.FromMilliseconds(50));
        part.IsTransitioning().Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(100));
        open.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(50));
        part.IsAlive.Should().BeTrue();
        w.Advance(TimeSpan.FromMilliseconds(100));
        presence.Mounted.Should().BeFalse();
        part.IsAlive.Should().BeFalse();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>
        /// Flipping switches and check boxes, moving through a radio group, and moving a progress bar and a meter allocate
        /// nothing: frames included. A check box group's value is a new array on each change, as an immutable value is, so
        /// it is not here.
        /// </summary>
        [Theory]
        [InlineData("switch"), InlineData("checkbox"), InlineData("radios"), InlineData("progress"), InlineData("meter")]
        public void Flipping_choosing_and_moving_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var on = new Switch();
            var box = new Checkbox();
            var sizes = new RadioGroup<string?>("s");
            var value = Signal(0.0);
            var bar = new Progress(() => value.Value);
            var meter = new Meter(() => value.Value);
            using var w = new TestWindow(() => Div().SizeFull().Children(
                on.Root(Box().Label("On").Bg(Blue).When(NodeStates.Checked, s => s.Bg(Red))),
                box.Root(Box().Label("Box")),
                Sizes(sizes),
                bar.Root(Div().W(100).Children(bar.Track(Div().W(100).H(4).Child(bar.Indicator(Div().H(4)))), bar.Value())),
                meter.Root(Div().W(100).Children(meter.Indicator(Div().H(4)), meter.Value()))));
            w.Tab();
            if (scenario == "checkbox")
            {
                w.Tab();
            }

            if (scenario == "radios")
            {
                w.Tab().Tab();
            }

            Action<int> step = scenario switch
            {
                "switch" => i => w.Key(i % 2 == 0 ? Key.Enter : Key.Space),
                "checkbox" => _ => w.Key(Key.Space),
                "radios" => i => w.Key(i % 7 < 4 ? Key.Right : Key.Left),
                _ => i => { value.Value = i % 101; w.Draw(); }
                ,
            };
            long bytes = Allocation.Steady(step, 200, 300);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
        });
    }
}
