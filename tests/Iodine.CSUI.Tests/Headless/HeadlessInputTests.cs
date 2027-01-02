using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The headless families that take a value typed or dragged: inputs, number fields and sliders, driven as a person would.</summary>
public class HeadlessInputTests
{
    static readonly NumberFormatInfo UsSymbols = new() { CurrencySymbol = "$", PercentPositivePattern = 1, PercentNegativePattern = 1 };
    static readonly NumberFormatInfo DeSymbols = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
        CurrencyDecimalSeparator = ",",
        CurrencyGroupSeparator = ".",
        PercentDecimalSeparator = ",",
        PercentGroupSeparator = ".",
        CurrencySymbol = "\u20AC",
        CurrencyPositivePattern = 3,
    };
    static readonly NumberFormatInfo FrSymbols = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = "\u202F",
        CurrencyDecimalSeparator = ",",
        CurrencyGroupSeparator = "\u202F",
    };
    static readonly NumberFormat Us = new() { Symbols = UsSymbols };

    static NumberFormatInfo SymbolsOf(string culture) => culture switch { "de-DE" => DeSymbols, "fr-FR" => FrSymbols, _ => UsSymbols };

    static Node Field() => TextField().W(120).H(24);

    [Fact]
    public void An_input_sets_its_value_as_typed_and_shows_a_value_set_from_code() => TestWindow.Run(() =>
    {
        var name = new Input("Ada");
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = name.Root(Field())));
        field.Text.Should().Be("Ada");
        w.Click(field).Type("m");
        name.Value.Should().Be("Adam");
        var signal = Signal("x");
        var bound = new Input(signal);
        Node other = default;
        using var w2 = new TestWindow(() => Div().SizeFull().Child(other = bound.Root(Field())));
        signal.Set("from code");
        w2.Draw();
        other.Text.Should().Be("from code");
    });

    [Fact]
    public void An_input_asks_before_each_edit_with_its_cause_and_a_refused_edit_leaves_the_text() => TestWindow.Run(() =>
    {
        var reasons = new List<(string, ChangeReason)>();
        var code = new Input
        {
            OnChange = (v, ref d) =>
            {
                reasons.Add((v, d.Reason));
                if (v.Length > 4)
                {
                    d.Cancel();
                }
            },
        };
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = code.Root(Field())));
        w.Click(field).Type("abcde");
        code.Value.Should().Be("abcd");
        field.Text.Should().Be("abcd");
        reasons[^1].Should().Be(("abcde", ChangeReason.InputChange));
        w.Key("secondary-a").Key(Key.Backspace);
        reasons[^1].Should().Be(("", ChangeReason.InputClear));
        w.Host.ClipboardText = "xy";
        w.Key("secondary-v");
        reasons[^1].Should().Be(("xy", ChangeReason.InputPaste));
        code.Value.Should().Be("xy");
        field.Text = "set";
        reasons[^1].Should().Be(("xy", ChangeReason.InputPaste));
    });

    [Fact]
    public void A_disabled_input_takes_no_focus_or_typing() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        var input = new Input("a") { Disabled = () => off.Value };
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = input.Root(Field())));
        w.Click(field).Type("b");
        input.Value.Should().Be("a");
        field.IsDisabled.Should().BeTrue();
        off.Set(false);
        w.Click(field).Type("b");
        input.Value.Should().Be("ab");
    });

    [Theory]
    [InlineData("en-US", "1,234.5", 1234.5)]
    [InlineData("de-DE", "1.234,5", 1234.5)]
    [InlineData("en-US", "1.234.567.89", 1234567.89)]
    [InlineData("de-DE", "1.234.567,89", 1234567.89)]
    [InlineData("en-US", "٣٤", 34)]
    [InlineData("en-US", "一二", 12)]
    [InlineData("en-US", "１２", 12)]
    [InlineData("en-US", "−5", -5)]
    [InlineData("en-US", "12-", -12)]
    [InlineData("en-US", "12%", 0.12)]
    [InlineData("en-US", "5‰", 0.005)]
    [InlineData("en-US", "1e3", 1000)]
    [InlineData("fr-FR", "1 234,5", 1234.5)]
    public void A_number_format_reads_numbers_written_many_ways(string culture, string text, double expected)
    {
        var format = new NumberFormat { Symbols = SymbolsOf(culture) };
        format.TryParse(text, out var value).Should().BeTrue();
        value.Should().BeApproximately(expected, Math.Pow(10, -9));
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("1-2")]
    [InlineData("--1")]
    [InlineData("(1)")]
    [InlineData("abc")]
    [InlineData("∞")]
    public void A_number_format_reads_no_number_from_anything_else(string text) =>
        Us.TryParse(text, out _).Should().BeFalse();

    [Fact]
    public void A_number_format_shows_decimals_percent_and_currency_in_its_culture()
    {
        static string Show(NumberFormat f, double v)
        {
            Span<char> buffer = stackalloc char[64];
            return f.TryFormat(v, buffer, out int n) ? buffer[..n].ToString() : "?";
        }
        Show(Us, 1234.5678).Should().Be("1,234.568");
        Show(Us, 1234.5).Should().Be("1,234.5");
        Show(new NumberFormat { Style = NumberStyle.Percent, Symbols = UsSymbols }, 0.07).Should().Be("7%");
        Show(new NumberFormat { Style = NumberStyle.Currency, Symbols = UsSymbols }, 1234.5).Should().Be("$1,234.50");
        Show(new NumberFormat { Symbols = DeSymbols }, 1234.5).Should().Be("1.234,5");
        Show(new NumberFormat { Symbols = UsSymbols, Grouping = false, MinimumFractionDigits = 2 }, 1234.5).Should().Be("1234.50");
    }

    sealed class Field_
    {
        public readonly NumberField Number;
        public readonly List<(double? Value, ChangeReason Reason, int Direction)> Changes = new();
        public readonly List<(double? Value, ChangeReason Reason)> Commits = new();
        public Node Input, Up, Down, Scrub;

        public Field_(double? value, double? min = null, double? max = null, bool snap = false, bool wheel = false, NumberFormat? format = null,
            Func<double?, bool>? refuse = null)
        {
            Number = new NumberField(value)
            {
                Min = min,
                Max = max,
                SnapOnStep = snap,
                AllowWheelScrub = wheel,
                Format = format ?? Us,
                OnChange = (v, ref d) =>
                {
                    Changes.Add((v, d.Reason, d.Direction));
                    if (refuse?.Invoke(v) == true)
                    {
                        d.Cancel();
                    }
                },
                OnCommit = (v, in d) => Commits.Add((v, d.Reason)),
            };
        }

        public Node Build() => Number.Root(Div().SizeFull().FlexRow().Gap(4).Children(
            Down = Number.Decrement(Div().W(24).H(24)),
            Input = Number.Input(Field()),
            Up = Number.Increment(Div().W(24).H(24)),
            Scrub = Number.ScrubArea(Div().W(100).H(24)),
            Div().W(24).H(24).Focusable()));
    }

    [Fact]
    public void A_number_field_takes_digits_refuses_letters_and_shows_the_value_formatted_when_left() => TestWindow.Run(() =>
    {
        var f = new Field_(null);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Type("12a34.5");
        f.Input.Text.Should().Be("1234.5");
        f.Number.Value.Should().Be(1234.5);
        f.Changes[^1].Reason.Should().Be(ChangeReason.InputChange);
        f.Commits.Should().BeEmpty();
        w.Type("..");
        f.Input.Text.Should().Be("1234.5");
        w.Tab();
        f.Input.Text.Should().Be("1,234.5");
        f.Commits[^1].Should().Be((1234.5, ChangeReason.InputBlur));
    });

    [Fact]
    public void A_number_field_steps_with_the_arrow_keys_by_its_small_and_large_steps_and_stops_at_its_ends() => TestWindow.Run(() =>
    {
        var f = new Field_(5, min: 0, max: 20);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key(Key.Up);
        f.Number.Value.Should().Be(6);
        f.Changes[^1].Should().Be((6, ChangeReason.Keyboard, 1));
        f.Commits[^1].Should().Be((6, ChangeReason.Keyboard));
        w.Key(Key.Up, Modifiers.Shift);
        f.Number.Value.Should().Be(16);
        w.Key(Key.Down, Modifiers.Alt);
        f.Number.Value.Should().Be(15.9);
        f.Input.Text.Should().Be("15.9");
        w.Key(Key.Up, Modifiers.Shift);
        f.Number.Value.Should().Be(20);
        int changes = f.Changes.Count;
        w.Key(Key.Up);
        f.Changes.Count.Should().Be(changes);
        w.Key(Key.Home);
        f.Number.Value.Should().Be(0);
        f.Changes[^1].Direction.Should().Be(0);
        w.Key(Key.End);
        f.Number.Value.Should().Be(20);
    });

    [Fact]
    public void A_number_field_steps_from_what_was_typed_and_cleans_up_binary_fractions() => TestWindow.Run(() =>
    {
        var f = new Field_(0.1);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key("secondary-a").Type("0.7");
        w.Key(Key.Up, Modifiers.Alt);
        f.Number.Value.Should().Be(0.8);
        f.Input.Text.Should().Be("0.8");
    });

    [Fact]
    public void A_snapping_number_field_steps_onto_the_grid() => TestWindow.Run(() =>
    {
        var f = new Field_(5.5, snap: true);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key(Key.Up);
        f.Number.Value.Should().Be(6);
        f.Number.Decrease();
        f.Number.Value.Should().Be(5);
        var g = new Field_(5.5, snap: true);
        using var w2 = new TestWindow(g.Build);
        w2.Click(g.Input).Key(Key.Down);
        g.Number.Value.Should().Be(5);
    });

    [Fact]
    public void A_refused_typed_change_refuses_the_edit() => TestWindow.Run(() =>
    {
        var f = new Field_(null, refuse: v => v > 500);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Type("1234");
        f.Input.Text.Should().Be("123");
        f.Number.Value.Should().Be(123);
    });

    [Fact]
    public void A_stepper_button_steps_once_when_clicked_and_keeps_the_caret_in_the_field() => TestWindow.Run(() =>
    {
        var f = new Field_(1, max: 3);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Type("0");
        f.Number.Value.Should().Be(3);
        f.Up.IsDisabled.Should().BeTrue();
        w.Click(f.Down);
        f.Input.IsFocused.Should().BeTrue();
        f.Number.Value.Should().Be(2);
        f.Input.Text.Should().Be("2");
        f.Changes[^1].Should().Be((2, ChangeReason.DecrementPress, -1));
        f.Commits.Should().ContainSingle().Which.Should().Be((2, ChangeReason.DecrementPress));
        f.Up.IsDisabled.Should().BeFalse();
        w.Click(f.Up);
        f.Number.Value.Should().Be(3);
        w.Tree.Focus!.Role.Should().Be(Role.TextField);
    });

    [Fact]
    public void A_held_stepper_repeats_after_a_pause_and_commits_once_when_let_go() => TestWindow.Run(() =>
    {
        var f = new Field_(0);
        using var w = new TestWindow(f.Build);
        w.Press(f.Up);
        f.Number.Value.Should().Be(1);
        w.Advance(TimeSpan.FromMilliseconds(300));
        f.Number.Value.Should().Be(1);
        w.Advance(TimeSpan.FromMilliseconds(110));
        f.Number.Value.Should().Be(2);
        w.Advance(TimeSpan.FromMilliseconds(130));
        f.Number.Value.Should().Be(4);
        f.Commits.Should().BeEmpty();
        w.Release();
        f.Commits.Should().ContainSingle().Which.Should().Be((4, ChangeReason.IncrementPress));
        w.Advance(TimeSpan.FromMilliseconds(200));
        f.Number.Value.Should().Be(4);
    });

    [Fact]
    public void A_number_field_steps_with_the_wheel_only_when_asked_and_focused() => TestWindow.Run(() =>
    {
        var f = new Field_(0, wheel: true);
        using var w = new TestWindow(f.Build);
        w.Wheel(f.Input, -20);
        f.Number.Value.Should().Be(0);
        w.Click(f.Input).Wheel(f.Input, -20);
        f.Number.Value.Should().Be(1);
        f.Commits[^1].Should().Be((1, ChangeReason.Wheel));
        w.Wheel(f.Input, 20);
        f.Number.Value.Should().Be(0);
    });

    [Fact]
    public void A_scrub_area_steps_by_the_pixels_dragged_and_commits_once() => TestWindow.Run(() =>
    {
        var f = new Field_(0);
        using var w = new TestWindow(f.Build);
        var from = f.Scrub.WindowPosition;
        w.Press(new Point(from.X + 10, from.Y + 10));
        f.Number.Scrubbing.Should().BeTrue();
        f.Scrub.States.HasFlag(NodeStates.Dragging).Should().BeTrue();
        w.Hover(new Point(from.X + 40, from.Y + 10));
        f.Number.Value.Should().Be(30);
        f.Changes[^1].Should().Be((30, ChangeReason.Scrub, 1));
        w.Hover(new Point(from.X + 30, from.Y + 10));
        f.Number.Value.Should().Be(20);
        w.Release();
        f.Number.Scrubbing.Should().BeFalse();
        f.Commits.Should().ContainSingle().Which.Should().Be((20, ChangeReason.Scrub));
    });

    [Fact]
    public void A_percent_field_reads_typed_percent_and_shows_it_back() => TestWindow.Run(() =>
    {
        var f = new Field_(0.5, format: new NumberFormat { Style = NumberStyle.Percent, Symbols = UsSymbols });
        using var w = new TestWindow(f.Build);
        f.Input.Text.Should().Be("50%");
        w.Click(f.Input).Key("secondary-a").Type("25");
        f.Number.Value.Should().Be(0.25);
        w.Tab();
        f.Input.Text.Should().Be("25%");
    });

    static Node Track(Slider s, out Node control, params Node[] thumbs)
    {
        Node made = default;
        var root = s.Root(Div().SizeFull().P(10).Child(
            made = s.Control(Div().W(200).H(20).Child(
                s.Track(Div().W(200).H(20).Children([s.Indicator(Div().H(4)), .. thumbs]))))));
        control = made;
        return root;
    }

    [Fact]
    public void Pressing_a_slider_track_moves_the_thumb_there_and_drags_it_and_commits_once() => TestWindow.Run(() =>
    {
        var changes = new List<(double, ChangeReason)>();
        var commits = new List<(double, ChangeReason)>();
        var s = new Slider(0)
        {
            OnChange = (v, ref d) => changes.Add((v[0], d.Reason)),
            OnCommit = (v, in d) => commits.Add((v[0], d.Reason)),
        };
        Node control = default, thumb = default;
        using var w = new TestWindow(() => Track(s, out control, thumb = s.Thumb(Div().W(20).H(20))));
        var at = control.WindowPosition;
        w.Press(new Point(at.X + 100, at.Y + 10));
        s.Value.Should().Be(50);
        changes[^1].Should().Be((50, ChangeReason.TrackPress));
        s.Dragging.Should().BeTrue();
        thumb.IsFocused.Should().BeTrue();
        w.Hover(new Point(at.X + 150, at.Y + 10));
        s.Value.Should().Be(75);
        changes[^1].Should().Be((75, ChangeReason.Drag));
        commits.Should().BeEmpty();
        w.Release();
        commits.Should().ContainSingle().Which.Should().Be((75, ChangeReason.Drag));
        s.Dragging.Should().BeFalse();
        w.Get(Role.Slider).Range!.Value.Value.Should().Be(75);
    });

    [Fact]
    public void A_thumb_moves_along_its_track_by_a_translation() => TestWindow.Run(() =>
    {
        var s = new Slider(25);
        Node control = default, thumb = default, indicator = default;
        using var w = new TestWindow(() => s.Root(Div().SizeFull().P(10).Child(
            control = s.Control(Div().W(200).H(20).Child(
                s.Track(Div().W(200).H(20).Children(indicator = s.Indicator(Div().H(4)), thumb = s.Thumb(Div().W(20).H(20)))))))));
        indicator.Layout.Width.Should().Be(50);
        thumb.Layout.X.Should().Be(0);
        var press = control.WindowPosition;
        w.Press(new Point(press.X + 50, press.Y + 10));
        s.Value.Should().Be(25);
        w.Release();
        s.Value.Should().Be(25);
    });

    [Fact]
    public void A_slider_moves_with_the_keys_and_mirrors_them_right_to_left() => TestWindow.Run(() =>
    {
        var s = new Slider(50) { Step = 5, LargeStep = 20 };
        Node thumb = default;
        using var w = new TestWindow(() => Track(s, out _, thumb = s.Thumb(Div().W(20).H(20))));
        thumb.Focus();
        w.Draw().Key(Key.Right);
        s.Value.Should().Be(55);
        w.Key(Key.Up, Modifiers.Shift);
        s.Value.Should().Be(75);
        w.Key(Key.PageDown);
        s.Value.Should().Be(55);
        w.Key(Key.Home);
        s.Value.Should().Be(0);
        w.Key(Key.End);
        s.Value.Should().Be(100);
        w.Key(Key.Left);
        s.Value.Should().Be(95);

        Slider rtl = null!;
        Node rtlThumb = default;
        using var w2 = new TestWindow(() => Provide(ReadingDirection, TextDirection.RightToLeft, () =>
        {
            rtl = new Slider(50);
            return Track(rtl, out _, rtlThumb = rtl.Thumb(Div().W(20).H(20)));
        }));
        rtlThumb.Focus();
        w2.Draw().Key(Key.Left);
        rtl.Value.Should().Be(51);
    });

    [Fact]
    public void A_screen_reader_moves_a_slider_by_its_large_step_and_no_further_than_its_ends() => TestWindow.Run(() =>
    {
        var commits = new List<double>();
        var s = new Slider(75) { LargeStep = 20, OnCommit = (ReadOnlySpan<double> v, in ChangeDetails _) => commits.Add(v[0]) };
        using var w = new TestWindow(() => Track(s, out _, s.Thumb(Div().W(20).H(20))));
        w.Do(w.Get(Role.Slider), AccessAction.Increment).Do(w.Get(Role.Slider), AccessAction.Increment);
        s.Value.Should().Be(100);
        w.Do(w.Get(Role.Slider), AccessAction.Decrement);
        s.Value.Should().Be(80);
        commits.Should().Equal(95, 100, 80);
    });

    /// <summary>It counted a step's decimals from a cast, which from .NET 11 on has the binary number's every digit: 100.30000000000001.</summary>
    [Fact]
    public void A_step_with_decimals_lands_on_the_number_as_it_is_written() => TestWindow.Run(() =>
    {
        var value = Signal(100.0);
        var s = new Slider(value) { Min = 100, Max = 101, Step = 0.1 };
        using var w = new TestWindow(() => Track(s, out _, s.Thumb(Div().W(20).H(20))));
        foreach (double to in (double[])[100.1, 100.2, 100.3, 100.4, 100.5, 100.6, 100.7, 100.8, 100.9, 101])
        {
            w.Do(w.Get(Role.Slider), AccessAction.Increment);
            value.Value.Should().Be(to);
        }
    });

    [Theory]
    [InlineData(1, 12, 1, 6, 7), InlineData(0, 25, 1, 3, 6), InlineData(0, 24, 1, 8, 10), InlineData(0, 1, 0.01, 0.5, 0.6)]
    [InlineData(0, 1, 0, 0.5, 0.6), InlineData(0, 4, 1, 2, 3), InlineData(0, 100, 1, 50, 60), InlineData(-1, 1, 0.25, 0, 0.25)]
    public void Without_a_large_step_it_is_a_tenth_of_the_range_in_whole_steps(double min, double max, double step, double from, double to) => TestWindow.Run(() =>
    {
        var value = Signal(from);
        Node thumb = default;
        var s = new Slider(value) { Min = min, Max = max, Step = step };
        using var w = new TestWindow(() => Track(s, out _, thumb = s.Thumb(Div().W(20).H(20))));
        w.Do(w.Get(Role.Slider), AccessAction.Increment);
        value.Value.Should().Be(to);
        w.Do(w.Get(Role.Slider), AccessAction.Decrement);
        value.Value.Should().Be(from);
        thumb.Focus();
        w.Key(Key.PageUp);
        value.Value.Should().Be(to);
    });

    [Fact]
    public void A_range_slider_pushes_a_thumb_it_meets_and_lets_it_back() => TestWindow.Run(() =>
    {
        var s = new Slider(20, 40);
        Node control = default;
        using var w = new TestWindow(() => Track(s, out control, s.Thumb(Div().W(20).H(20)), s.Thumb(Div().W(20).H(20))));
        var at = control.WindowPosition;
        w.Press(new Point(at.X + 40, at.Y + 10));
        w.Hover(new Point(at.X + 120, at.Y + 10));
        s[0].Should().Be(60);
        s[1].Should().Be(60);
        w.Hover(new Point(at.X + 60, at.Y + 10));
        s[0].Should().Be(30);
        s[1].Should().Be(40);
        w.Release();
    });

    [Fact]
    public void A_range_slider_keeps_its_thumbs_apart_and_keys_never_pass_a_neighbour() => TestWindow.Run(() =>
    {
        var s = new Slider(Signal(20.0), Signal(30.0)) { MinStepsBetweenValues = 5, Collision = ThumbCollision.None };
        Node control = default, first = default;
        using var w = new TestWindow(() => Track(s, out control, first = s.Thumb(Div().W(20).H(20)), s.Thumb(Div().W(20).H(20))));
        var at = control.WindowPosition;
        w.Press(new Point(at.X + 40, at.Y + 10)).Hover(new Point(at.X + 100, at.Y + 10)).Release();
        s[0].Should().Be(25);
        first.Focus();
        w.Draw().Key(Key.Right);
        s[0].Should().Be(25);
        w.Key(Key.End);
        s[0].Should().Be(25);
        w.QueryAll(Role.Slider).Count.Should().Be(2);
    });

    [Fact]
    public void A_swapping_range_slider_trades_thumbs_and_focus_when_one_passes_the_other() => TestWindow.Run(() =>
    {
        var s = new Slider(Signal(20.0), Signal(40.0)) { Collision = ThumbCollision.Swap };
        Node control = default, first = default, second = default;
        using var w = new TestWindow(() => Track(s, out control, first = s.Thumb(Div().W(20).H(20)), second = s.Thumb(Div().W(20).H(20))));
        var at = control.WindowPosition;
        w.Press(new Point(at.X + 40, at.Y + 10)).Hover(new Point(at.X + 120, at.Y + 10));
        s[0].Should().Be(40);
        s[1].Should().Be(60);
        second.IsFocused.Should().BeTrue();
        w.Hover(new Point(at.X + 140, at.Y + 10));
        s[1].Should().Be(70);
        w.Release();
    });

    [Fact]
    public void A_vertical_slider_runs_up() => TestWindow.Run(() =>
    {
        var s = new Slider(0) { Orientation = Orientation.Vertical };
        Node control = default, thumb = default;
        using var w = new TestWindow(() => s.Root(Div().SizeFull().P(10).Child(
            control = s.Control(Div().W(20).H(200).Child(s.Track(Div().W(20).H(200).Child(thumb = s.Thumb(Div().W(20).H(20)))))))));
        var at = control.WindowPosition;
        w.Press(new Point(at.X + 10, at.Y + 150)).Release();
        s.Value.Should().Be(25);
        thumb.Focus();
        w.Draw().Key(Key.Up);
        s.Value.Should().Be(26);
    });

    [Fact]
    public void A_slider_value_text_shows_a_range_joined() => TestWindow.Run(() =>
    {
        var s = new Slider(Signal(20.0), Signal(80.5)) { Format = new NumberFormat { Symbols = DeSymbols } };
        Node text = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(text = s.ValueText()));
        text.Text.Should().Be("20 – 80,5");
    });

    [Fact]
    public void Slider_thumbs_tell_screen_readers_their_value_in_its_format_and_which_end_of_a_range_they_are() => TestWindow.Run(() =>
    {
        var plain = new Slider(50);
        var percent = new Slider(0.25) { Max = 1, Step = 0.05, Format = new NumberFormat { Style = NumberStyle.Percent, Symbols = UsSymbols } };
        var range = new Slider(20, 80);
        var told = new Slider(3) { Max = 5, ThumbValueText = static (t, v, _) => t.Append(v, "0").Append(" of 5 stars") };
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Track(plain, out _, plain.Thumb(Div().W(20).H(20).Label("Plain"))),
            Track(percent, out _, percent.Thumb(Div().W(20).H(20).Label("Percent"))),
            Track(range, out _, range.Thumb(Div().W(20).H(20).Label("Low")), range.Thumb(Div().W(20).H(20).Label("High"))),
            Track(told, out _, told.Thumb(Div().W(20).H(20).Label("Rating")))));
        w.Get(Role.Slider, "Plain").Value.Should().BeNull();
        w.Get(Role.Slider, "Percent").Value.Should().Be("25%");
        w.Get(Role.Slider, "Low").Value.Should().Be("20 start range");
        w.Get(Role.Slider, "High").Value.Should().Be("80 end range");
        w.Get(Role.Slider, "Rating").Value.Should().Be("3 of 5 stars");

        w.Get(Role.Slider, "Percent").Node.Focus();
        w.Key(Key.Right);
        w.Get(Role.Slider, "Percent").Value.Should().Be("30%");
        w.Get(Role.Slider, "High").Node.Focus();
        w.Key(Key.Left);
        w.Get(Role.Slider, "High").Value.Should().Be("79 end range");
    });

    [Fact]
    public void Steppers_keep_the_names_an_app_gives_them() => TestWindow.Run(() =>
    {
        var number = new NumberField(Signal<double?>(3));
        using var w = new TestWindow(() => Div().Children(
            number.Root(Div()).Children(
                number.Decrement(Div().Label("One day less").Child(Text("−"))),
                number.Input(TextField()),
                number.Increment(Div().Child(Text("+"))))));
        w.QueryAll(Role.Button).Select(static b => b.Name).Should().Equal("One day less", "Increase");
        w.QueryAll(Role.Button).Should().AllSatisfy(b => b.Controls!.Role.Should().Be(Role.TextField));
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>
        /// Stepping a number field with keys, a held button, the wheel and a scrub, typing into it, and dragging and
        /// stepping sliders (a range pushing) allocate nothing: frames included.
        /// </summary>
        [Theory]
        [InlineData("number keys"), InlineData("number hold"), InlineData("number wheel"), InlineData("number scrub"), InlineData("number type")]
        [InlineData("slider drag"), InlineData("slider keys"), InlineData("range drag")]
        public void Stepping_typing_and_dragging_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var f = new Field_(0, wheel: true);
            var slider = new Slider(50);
            var range = new Slider(20, 40);
            Node control = default, rangeControl = default, thumb = default;
            using var w = new TestWindow(() => Div().SizeFull().FlexCol().Gap(8).Children(
                f.Build().H(30),
                Track(slider, out control, thumb = slider.Thumb(Div().W(20).H(20))),
                Track(range, out rangeControl, range.Thumb(Div().W(20).H(20)), range.Thumb(Div().W(20).H(20)))));
            var at = control.WindowPosition;
            var rangeAt = rangeControl.WindowPosition;
            var scrub = f.Scrub.WindowPosition;
            Action<int> step;
            switch (scenario)
            {
                case "number keys":
                    w.Click(f.Input);
                    step = i => w.Key(i % 2 == 0 ? Key.Up : Key.Down);
                    break;
                case "number hold":
                    step = i => { w.Press(i % 2 == 0 ? f.Up : f.Down); w.Advance(TimeSpan.FromMilliseconds(460)); w.Release(); };
                    break;
                case "number wheel":
                    w.Click(f.Input);
                    step = i => w.Wheel(f.Input, i % 2 == 0 ? -20 : 20);
                    break;
                case "number scrub":
                    w.Press(new Point(scrub.X + 50, scrub.Y + 10));
                    step = i => w.Hover(new Point(scrub.X + 50 + (i % 10) * 4, scrub.Y + 10));
                    break;
                case "number type":
                    w.Click(f.Input).Key("secondary-a").Key(Key.Backspace);
                    step = i =>
                    {
                        if (i % 2 == 0)
                        {
                            w.Type("7");
                        }
                        else
                        {
                            w.Key(Key.Backspace);
                        }
                    };
                    break;
                case "slider drag":
                    w.Press(new Point(at.X + 100, at.Y + 10));
                    step = i => w.Hover(new Point(at.X + 20 + (i % 16) * 10, at.Y + 10));
                    break;
                case "slider keys":
                    thumb.Focus();
                    step = i => w.Key(i % 2 == 0 ? Key.Right : Key.Left);
                    break;
                default:
                    w.Press(new Point(rangeAt.X + 40, rangeAt.Y + 10));
                    step = i => w.Hover(new Point(rangeAt.X + 40 + (i % 16) * 8, rangeAt.Y + 10));
                    break;
            }
            int n = Allocation.WarmUp(step, 60);
            f.Changes.Clear();
            f.Commits.Clear();
            f.Changes.EnsureCapacity(4096);
            f.Commits.EnsureCapacity(4096);
            long bytes = Allocation.Measure(step, n, 60);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 60 steps");
        });
    }
}
