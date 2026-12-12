using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Testing;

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
    }
}
