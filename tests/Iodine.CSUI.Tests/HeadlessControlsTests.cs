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

    // ---------------------------------------------------------------- switch

    [Fact]
    public void A_switch_flips_by_click_Enter_Space_and_its_label_and_its_thumb_has_its_states() => TestWindow.Run(() =>
    {
        bool refuse = false;
        var asked = new List<(bool Value, PointerKind? Pointer)>();
        var wifi = new Switch { OnChange = (v, ref d) => { asked.Add((v, d.Pointer)); if (refuse) d.Cancel(); } };
        Node thumb = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Gap(8).Children(
            wifi.Root(Box(40).Child(thumb = wifi.Thumb(Box()))),
            wifi.Label(Text("Wi-Fi"))));
        Assert.Equal("Wi-Fi", w.Get(Role.Switch).Name);          // its label names it
        w.Click(w.Get(Role.Switch));
        Assert.True(wifi.Checked);
        Assert.True(w.Get(Role.Switch).Has(AccessStates.Checked));
        Assert.True((thumb.States & NodeStates.Checked) != 0);
        w.Key(Key.Enter);
        Assert.False(wifi.Checked);
        w.Key(Key.Space);
        Assert.True(wifi.Checked);
        w.Click(w.GetByText("Wi-Fi"));                            // the label presses it and focuses it
        Assert.False(wifi.Checked);
        Assert.Equal("Wi-Fi", FocusedName(w));
        refuse = true;
        w.Click(w.Get(Role.Switch));
        Assert.False(wifi.Checked);
        Assert.Equal(
            [(true, PointerKind.Mouse), (false, PointerKind.Keyboard), (true, PointerKind.Keyboard),
             (false, PointerKind.Mouse), (true, PointerKind.Mouse)],
            asked);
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
        Assert.True(w.Get(Role.Switch, "Sync").Has(AccessStates.ReadOnly | AccessStates.Required));
        w.Tab();
        Assert.Equal("Sync", FocusedName(w));
        w.Key(Key.Space).Click(w.Get(Role.Switch, "Sync"));
        Assert.True(sync.Checked);
        w.Tab();
        Assert.Equal("Sync", FocusedName(w));                     // the disabled switch is no Tab stop
        w.Click(w.Get(Role.Switch, "Beta"));
        Assert.False(beta.Checked);
        locked.Value = false;
        off.Value = false;
        w.Click(w.Get(Role.Switch, "Sync")).Click(w.Get(Role.Switch, "Beta"));
        Assert.False(sync.Checked);
        Assert.True(beta.Checked);
    });

    // ---------------------------------------------------------------- checkbox

    [Fact]
    public void A_checkbox_checks_on_Space_released_not_on_Enter_and_shows_its_mark_while_checked() => TestWindow.Run(() =>
    {
        var terms = new Checkbox();
        Node mark = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Children(
            terms.Indicator(terms.Root(Box()), () => mark = Div().W(10).H(10)),
            terms.Label(Text("I agree"))));
        Assert.Equal("I agree", w.Get(Role.CheckBox).Name);
        Assert.False(mark.IsAlive);
        w.Tab().Key(Key.Enter);
        Assert.False(terms.Checked);                               // Enter submits forms; it doesn't check
        w.Window.Dispatch(new KeyDownEvent(Key.Space, Modifiers.None));
        Assert.False(terms.Checked);                               // not yet: on release
        w.Window.Dispatch(new KeyUpEvent(Key.Space, Modifiers.None));
        Assert.True(terms.Checked);
        Assert.True(w.Get(Role.CheckBox).Has(AccessStates.Checked));
        Assert.True(mark.IsAlive);
        Assert.True((mark.States & NodeStates.Checked) != 0);    // the mark has the box's states
        w.Click(w.GetByText("I agree"));
        Assert.False(terms.Checked);
        w.Advance(TimeSpan.FromMilliseconds(50));                  // the mark has no transitions: gone a frame later
        Assert.False(mark.IsAlive);
    });

    [Fact]
    public void An_indeterminate_checkbox_reads_as_mixed_until_it_is_pressed() => TestWindow.Run(() =>
    {
        var mixed = Signal(true);
        var all = new Checkbox { Indeterminate = () => mixed.Value, OnChange = (_, ref _) => mixed.Value = false };
        using var w = new TestWindow(() => Div().SizeFull().Child(all.Root(Box().Label("All"))));
        Assert.True(w.Get(Role.CheckBox).Has(AccessStates.Mixed));
        Assert.False(w.Get(Role.CheckBox).Has(AccessStates.Checked));
        w.Click(w.Get(Role.CheckBox));
        Assert.True(all.Checked);
        Assert.False(w.Get(Role.CheckBox).Has(AccessStates.Mixed));
        Assert.True(w.Get(Role.CheckBox).Has(AccessStates.Checked));
    });

    // ---------------------------------------------------------------- checkbox group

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
            OnChange = (v, ref d) => { proposed.Add(string.Join(",", v)); if (refuse) d.Cancel(); },
        };
        using var w = new TestWindow(() => Apples(g, null));
        Assert.True(w.Get(Role.CheckBox, "Gala").Has(AccessStates.Checked));
        w.Click(w.Get(Role.CheckBox, "Honeycrisp")).Click(w.Get(Role.CheckBox, "Fuji"));
        Assert.Equal(["gala", "honeycrisp", "fuji"], g.Value.Value);
        w.Click(w.Get(Role.CheckBox, "Gala"));
        Assert.Equal(["honeycrisp", "fuji"], g.Value.Value);
        refuse = true;
        w.Click(w.Get(Role.CheckBox, "Gala"));
        Assert.Equal(["honeycrisp", "fuji"], g.Value.Value);
        Assert.False(w.Get(Role.CheckBox, "Gala").Has(AccessStates.Checked));
        Assert.Equal(["gala,honeycrisp", "gala,honeycrisp,fuji", "honeycrisp,fuji", "honeycrisp,fuji,gala"], proposed);
        g.Value.Value = ["fuji"];                                    // the value is the truth
        Assert.True(w.Get(Role.CheckBox, "Fuji").Has(AccessStates.Checked));
        Assert.False(w.Get(Role.CheckBox, "Honeycrisp").Has(AccessStates.Checked));
    });

    [Fact]
    public void A_parent_checkbox_checks_all_then_none_then_the_boxes_as_they_were_left() => TestWindow.Run(() =>
    {
        var g = new CheckboxGroup<string> { AllValues = ["fuji", "gala", "honeycrisp"] };
        var parent = g.Parent();
        using var w = new TestWindow(() => Apples(g, parent));
        var all = () => w.Get(Role.CheckBox, "All apples");
        Assert.False(all().Has(AccessStates.Checked) || all().Has(AccessStates.Mixed));
        w.Click(all());                                             // none checked: all
        Assert.Equal(["fuji", "gala", "honeycrisp"], g.Value.Value);
        Assert.True(all().Has(AccessStates.Checked));
        w.Click(all());                                             // all: none
        Assert.Empty(g.Value.Value);

        w.Click(w.Get(Role.CheckBox, "Gala"));                      // by hand: mixed
        Assert.True(all().Has(AccessStates.Mixed));
        w.Click(all());
        Assert.Equal(3, g.Value.Value.Length);
        w.Click(all());
        Assert.Empty(g.Value.Value);
        w.Click(all());
        Assert.Equal(["gala"], g.Value.Value);                     // back to the boxes as they were left
        w.Click(all());
        Assert.Equal(3, g.Value.Value.Length);
    });

    [Fact]
    public void A_disabled_box_keeps_its_state_through_the_parent_cycle() => TestWindow.Run(() =>
    {
        var g = new CheckboxGroup<string>("gala") { AllValues = ["fuji", "gala", "honeycrisp"] };
        var parent = g.Parent();
        using var w = new TestWindow(() => Apples(g, parent, galaDisabled: () => true));
        var all = () => w.Get(Role.CheckBox, "All apples");
        w.Click(all());
        Assert.Equal(["fuji", "gala", "honeycrisp"], g.Value.Value);
        w.Click(all());
        Assert.Equal(["gala"], g.Value.Value);                     // checked and disabled: stays checked
        w.Click(w.Get(Role.CheckBox, "Gala"));
        Assert.Equal(["gala"], g.Value.Value);                     // and can't be unchecked by hand
    });

    // ---------------------------------------------------------------- radio group

    static Node Sizes(RadioGroup<string?> g, Func<bool>? mediumDisabled = null) => g.Root(Div().SizeFull().FlexRow().Children(
        g.Radio("s").Root(Box().Label("Small")),
        g.Radio("m", mediumDisabled).Root(Box().Label("Medium")),
        g.Radio("l").Root(Box().Label("Large"))));

    [Fact]
    public void A_radio_group_is_one_Tab_stop_on_the_chosen_radio_and_the_arrows_choose_as_they_move() => TestWindow.Run(() =>
    {
        var g = new RadioGroup<string?>("m");
        using var w = new TestWindow(() => Div().SizeFull().Children(Div().W(20).H(20).Focusable().Label("Before"),
            Sizes(g), Div().W(20).H(20).Focusable().Label("After")));
        Assert.Equal(Role.RadioGroup, w.Get(Role.RadioGroup).Role);
        Assert.True(w.Get(Role.RadioButton, "Medium").Has(AccessStates.Checked));
        w.Tab().Tab();
        Assert.Equal("Medium", FocusedName(w));                     // the chosen radio is the Tab stop
        w.Key(Key.Right);
        Assert.Equal("Large", FocusedName(w));
        Assert.Equal("l", g.Value.Value);
        w.Key(Key.Right);                                           // wraps
        Assert.Equal(("Small", "s"), (FocusedName(w), g.Value.Value));
        w.Key(Key.Up, Modifiers.Shift);                             // either axis, and Shift too
        Assert.Equal(("Large", "l"), (FocusedName(w), g.Value.Value));
        w.Key(Key.Down, Modifiers.Control);                         // another modifier: not the group's
        Assert.Equal("l", g.Value.Value);
        w.Tab();
        Assert.Equal("After", FocusedName(w));
        w.Tab(backward: true);
        Assert.Equal("Large", FocusedName(w));
    });

    [Fact]
    public void The_arrows_pass_a_disabled_radio_and_Enter_and_a_chosen_radio_ask_nothing() => TestWindow.Run(() =>
    {
        var asked = new List<string?>();
        var g = new RadioGroup<string?>("s") { OnChange = (v, ref _) => asked.Add(v) };
        using var w = new TestWindow(() => Sizes(g, mediumDisabled: () => true));
        w.Tab();
        w.Key(Key.Right);
        Assert.Equal(("Large", "l"), (FocusedName(w), g.Value.Value));
        w.Click(w.Get(Role.RadioButton, "Medium"));
        Assert.Equal("l", g.Value.Value);
        w.Click(w.Get(Role.RadioButton, "Large")).Key(Key.Space);   // chosen already
        w.Key(Key.Left);
        Assert.Equal("Small", FocusedName(w));
        w.Key(Key.Enter);
        Assert.Equal("s", g.Value.Value);
        Assert.Equal(["l", "s"], asked);
    });

    [Fact]
    public void A_radio_group_can_refuse_and_a_read_only_group_moves_focus_without_choosing() => TestWindow.Run(() =>
    {
        bool refuse = true;
        var locked = Signal(false);
        var g = new RadioGroup<string?> { OnChange = (_, ref d) => { if (refuse) d.Cancel(); }, ReadOnly = () => locked.Value };
        using var w = new TestWindow(() => Div().SizeFull().Child(Sizes(g)));
        Assert.Empty(w.QueryAll(Role.RadioButton).Where(r => r.Has(AccessStates.Checked)));   // null chooses none
        w.Tab();
        Assert.Equal("Small", FocusedName(w));                      // none chosen: the first
        w.Click(w.Get(Role.RadioButton, "Large"));
        Assert.Null(g.Value.Value);
        refuse = false;
        locked.Value = true;
        Assert.True(w.Get(Role.RadioGroup).Has(AccessStates.ReadOnly));
        w.Key(Key.Left);
        Assert.Equal("Medium", FocusedName(w));
        Assert.Null(g.Value.Value);
        locked.Value = false;
        w.Key(Key.Space);
        Assert.Equal("m", g.Value.Value);
    });

    [Fact]
    public void A_vertical_radio_group_takes_only_Up_and_Down_and_reads_right_to_left_when_told() => TestWindow.Run(() =>
    {
        var down = new RadioGroup<string?>("s") { Orientation = Iodine.CSUI.Orientation.Vertical };
        var rtl = new RadioGroup<string?>("s") { Orientation = Iodine.CSUI.Orientation.Horizontal, Direction = TextDirection.RightToLeft };
        using var w = new TestWindow(() => Div().SizeFull().Children(Sizes(down), Sizes(rtl)));
        w.Tab().Key(Key.Right);
        Assert.Equal("s", down.Value.Value);
        w.Key(Key.Down);
        Assert.Equal("m", down.Value.Value);
        w.Tab().Key(Key.Left);                                      // right to left: Left is next
        Assert.Equal("m", rtl.Value.Value);
        w.Key(Key.Down);
        Assert.Equal("m", rtl.Value.Value);
    });

    // ---------------------------------------------------------------- progress, meter, separator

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
        Assert.Equal("Uploading", bar.Name);
        Assert.Equal("50%", bar.Value);                             // its place in the range
        Assert.Equal(new AccessRange(30, 20, 40), bar.Range);
        Assert.Equal(100, fill.Layout.Width);
        Assert.Null(w.Tree.Root.Descendants().FirstOrDefault(n => n.Name == "50%"));   // the text is the bar's to say
        Assert.Equal(NodeStates.None, root.States & (NodeStates.Indeterminate | NodeStates.Complete));

        sent.Value = 45;
        Assert.Equal(ProgressStatus.Complete, upload.Status);
        Assert.Equal(new AccessRange(40, 20, 40), w.Get(Role.ProgressBar).Range);
        Assert.Equal(200, fill.Layout.Width);
        Assert.True((track.States & NodeStates.Complete) != 0);

        sent.Value = null;
        bar = w.Get(Role.ProgressBar);
        Assert.Equal(ProgressStatus.Indeterminate, upload.Status);
        Assert.Equal("indeterminate progress", bar.Value);
        Assert.True(double.IsNaN(bar.Range!.Value.Value));
        Assert.Equal("", upload.Text);
        Assert.Null(upload.Percent);
        Assert.True((fill.States & NodeStates.Indeterminate) != 0);
        Assert.Equal(200, fill.Layout.Width);                       // auto while indeterminate: its styles say

        sent.Value = double.NaN;
        Assert.Equal(ProgressStatus.Indeterminate, upload.Status);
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
        Assert.Equal("3 of 8 files", w.Get(Role.ProgressBar).Value);
        Assert.Equal("[3 of 8]", value.Text);
        done.Value = null;
        Assert.Equal("counting files", w.Get(Role.ProgressBar).Value);
        Assert.Equal("[indeterminate]", value.Text);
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
        Assert.Equal(("Battery", "25%"), (meter.Name, meter.Value));
        Assert.Equal(new AccessRange(0.25, 0, 1), meter.Range);
        Assert.Equal(20, fill.Layout.Width);
        charge.Value = double.NaN;
        Assert.Equal(new AccessRange(0, 0, 1), w.Get(Role.Meter).Range);
        charge.Value = 3;
        Assert.Equal((new AccessRange(1, 0, 1), "100%"), (w.Get(Role.Meter).Range, w.Get(Role.Meter).Value));
        Assert.Equal(80, fill.Layout.Width);
    });

    [Fact]
    public void A_separator_says_its_orientation_and_takes_no_focus() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Separator.Root(Div().H(1)),
            Separator.Root(Div().W(1).H(20), Iodine.CSUI.Orientation.Vertical)));
        var both = w.QueryAll(Role.Separator);
        Assert.True(both[0].Has(AccessStates.Horizontal));          // said even though it is the default
        Assert.True(both[1].Has(AccessStates.Vertical));
        Assert.False(both[0].Has(AccessStates.Focusable));
    });

    // ---------------------------------------------------------------- avatar

    static void WaitForPosted(TestWindow w)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!w.Dispatcher.HasPosted && DateTime.UtcNow < until) Thread.Sleep(1);
        w.Advance(TimeSpan.FromMilliseconds(20));
    }

    [Fact]
    public void An_avatar_shows_its_fallback_until_the_image_loads_and_again_if_a_new_one_fails() => TestWindow.Run(() =>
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
                .Child(avatar.Image(Div().SizeFull(), () => path.Value, alt: "Ada", onStatusChange: heard.Add))
                .Child(avatar.Fallback(Div().SizeFull(), () => Text("AL")))));
            Assert.Equal(ImageLoadingStatus.Loading, avatar.Status);
            Assert.Equal("AL", w.GetByText("AL").Name);
            Assert.Null(w.Query(Role.Image, "Ada"));
            WaitForPosted(w);
            Assert.Equal(ImageLoadingStatus.Loaded, avatar.Status);
            Assert.NotNull(w.Query(Role.Image, "Ada"));
            Assert.Throws<InvalidOperationException>(() => w.GetByText("AL"));

            path.Value = Path.Combine(dir.FullName, "missing.png");
            Assert.Equal(ImageLoadingStatus.Loading, avatar.Status);
            WaitForPosted(w);
            Assert.Equal(ImageLoadingStatus.Error, avatar.Status);
            w.Advance(TimeSpan.FromMilliseconds(50));
            Assert.Null(w.Query(Role.Image, "Ada"));
            Assert.Equal("AL", w.GetByText("AL").Name);
            Assert.Equal([ImageLoadingStatus.Loading, ImageLoadingStatus.Loaded, ImageLoadingStatus.Loading, ImageLoadingStatus.Error], heard);

            path.Value = null;                                      // no source: an error at once
            Assert.Equal(ImageLoadingStatus.Error, avatar.Status);
        }
        finally { dir.Delete(recursive: true); }
    });

    [Fact]
    public void An_avatars_fallback_can_wait_so_a_quick_load_shows_no_flash() => TestWindow.Run(() =>
    {
        var avatar = new Avatar();
        using var w = new TestWindow(() => avatar.Root(Div().W(32).H(32)
            .Child(avatar.Fallback(Div().SizeFull(), () => Text("AL"), TimeSpan.FromMilliseconds(300)))));
        Assert.Equal(ImageLoadingStatus.Idle, avatar.Status);      // no image: idle, and the fallback stays
        Assert.Throws<InvalidOperationException>(() => w.GetByText("AL"));
        w.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Throws<InvalidOperationException>(() => w.GetByText("AL"));
        w.Advance(TimeSpan.FromMilliseconds(150));
        Assert.Equal("AL", w.GetByText("AL").Name);
    });

    // ---------------------------------------------------------------- presence with a bound opacity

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
        Assert.True(part.IsTransitioning());                        // fading in from 0
        w.Advance(TimeSpan.FromMilliseconds(100));
        open.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(50));
        Assert.True(part.IsAlive);                                  // still fading out
        w.Advance(TimeSpan.FromMilliseconds(100));
        Assert.False(presence.Mounted);
        Assert.False(part.IsAlive);
    });

    // ---------------------------------------------------------------- allocation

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
        if (scenario == "checkbox") w.Tab();
        if (scenario == "radios") w.Tab().Tab();
        Action<int> step = scenario switch
        {
            "switch" => i => w.Key(i % 2 == 0 ? Key.Enter : Key.Space),
            "checkbox" => _ => w.Key(Key.Space),
            "radios" => i => w.Key(i % 7 < 4 ? Key.Right : Key.Left),
            _ => i => { value.Value = i % 101; w.Draw(); },
        };
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 200 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 300; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over 300 steps");
    });
}
