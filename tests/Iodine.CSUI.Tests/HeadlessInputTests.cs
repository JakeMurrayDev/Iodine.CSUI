using System.Globalization;
using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The headless families that take a value typed or dragged: inputs, number fields and sliders, driven as a person would.</summary>
public class HeadlessInputTests
{
    // The repo runs in invariant globalization mode, so cultures' symbols are given by hand.
    static readonly NumberFormatInfo UsSymbols = new() { CurrencySymbol = "$", PercentPositivePattern = 1, PercentNegativePattern = 1 };
    static readonly NumberFormatInfo DeSymbols = new()
    {
        NumberDecimalSeparator = ",", NumberGroupSeparator = ".", CurrencyDecimalSeparator = ",", CurrencyGroupSeparator = ".",
        PercentDecimalSeparator = ",", PercentGroupSeparator = ".", CurrencySymbol = "\u20AC", CurrencyPositivePattern = 3,
    };
    static readonly NumberFormatInfo FrSymbols = new()
    {
        NumberDecimalSeparator = ",", NumberGroupSeparator = "\u202F", CurrencyDecimalSeparator = ",", CurrencyGroupSeparator = "\u202F",
    };
    static readonly NumberFormat Us = new() { Symbols = UsSymbols };

    static NumberFormatInfo SymbolsOf(string culture) => culture switch { "de-DE" => DeSymbols, "fr-FR" => FrSymbols, _ => UsSymbols };

    static Node Field() => TextField().W(120).H(24);

    // ---------------------------------------------------------------- input

    [Fact]
    public void An_input_sets_its_value_as_typed_and_shows_a_value_set_from_code() => TestWindow.Run(() =>
    {
        var name = new Input("Ada");
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = name.Root(Field())));
        Assert.Equal("Ada", field.Text);
        w.Click(field).Type("m");
        Assert.Equal("Adam", name.Value);
        var signal = Signal("x");
        var bound = new Input(signal);
        Node other = default;
        using var w2 = new TestWindow(() => Div().SizeFull().Child(other = bound.Root(Field())));
        signal.Set("from code");
        w2.Draw();
        Assert.Equal("from code", other.Text);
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
                if (v.Length > 4) d.Cancel();
            },
        };
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = code.Root(Field())));
        w.Click(field).Type("abcde");
        Assert.Equal("abcd", code.Value);
        Assert.Equal("abcd", field.Text);
        Assert.Equal(("abcde", ChangeReason.InputChange), reasons[^1]);
        w.Key("secondary-a").Key(Key.Backspace);
        Assert.Equal(("", ChangeReason.InputClear), reasons[^1]);
        w.Host.ClipboardText = "xy";
        w.Key("secondary-v");
        Assert.Equal(("xy", ChangeReason.InputPaste), reasons[^1]);
        Assert.Equal("xy", code.Value);
        field.Text = "set";                       // from code: not asked
        Assert.Equal(("xy", ChangeReason.InputPaste), reasons[^1]);
    });

    [Fact]
    public void A_disabled_input_takes_no_focus_or_typing() => TestWindow.Run(() =>
    {
        var off = Signal(true);
        var input = new Input("a") { Disabled = () => off.Value };
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(field = input.Root(Field())));
        w.Click(field).Type("b");
        Assert.Equal("a", input.Value);
        Assert.True(field.IsDisabled);
        off.Set(false);
        w.Click(field).Type("b");
        Assert.Equal("ab", input.Value);
    });

    // ---------------------------------------------------------------- number format

    [Theory]
    [InlineData("en-US", "1,234.5", 1234.5)]
    [InlineData("de-DE", "1.234,5", 1234.5)]
    [InlineData("en-US", "1.234.567.89", 1234567.89)]   // only the last point counts
    [InlineData("de-DE", "1.234.567,89", 1234567.89)]
    [InlineData("en-US", "٣٤", 34)]          // Arabic-Indic digits
    [InlineData("en-US", "一二", 12)]          // Han numerals
    [InlineData("en-US", "１２", 12)]          // full-width digits
    [InlineData("en-US", "−5", -5)]               // a minus sign
    [InlineData("en-US", "12-", -12)]                  // a sign after
    [InlineData("en-US", "12%", 0.12)]
    [InlineData("en-US", "5‰", 0.005)]
    [InlineData("en-US", "1e3", 1000)]
    [InlineData("fr-FR", "1 234,5", 1234.5)]      // a narrow space groups
    public void A_number_format_reads_numbers_written_many_ways(string culture, string text, double expected)
    {
        var format = new NumberFormat { Symbols = SymbolsOf(culture) };
        Assert.True(format.TryParse(text, out var value));
        Assert.Equal(expected, value, 9);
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
        Assert.False(Us.TryParse(text, out _));

    [Fact]
    public void A_number_format_shows_decimals_percent_and_currency_in_its_culture()
    {
        static string Show(NumberFormat f, double v)
        {
            Span<char> buffer = stackalloc char[64];
            return f.TryFormat(v, buffer, out int n) ? buffer[..n].ToString() : "?";
        }
        Assert.Equal("1,234.568", Show(Us, 1234.5678));
        Assert.Equal("1,234.5", Show(Us, 1234.5));
        Assert.Equal("7%", Show(new NumberFormat { Style = NumberStyle.Percent, Symbols = UsSymbols }, 0.07));
        Assert.Equal("$1,234.50", Show(new NumberFormat { Style = NumberStyle.Currency, Symbols = UsSymbols }, 1234.5));
        Assert.Equal("1.234,5", Show(new NumberFormat { Symbols = DeSymbols }, 1234.5));
        Assert.Equal("1234.50", Show(new NumberFormat { Symbols = UsSymbols, Grouping = false, MinimumFractionDigits = 2 }, 1234.5));
    }

    // ---------------------------------------------------------------- number field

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
                Min = min, Max = max, SnapOnStep = snap, AllowWheelScrub = wheel, Format = format ?? Us,
                OnChange = (v, ref d) =>
                {
                    Changes.Add((v, d.Reason, d.Direction));
                    if (refuse?.Invoke(v) == true) d.Cancel();
                },
                OnCommit = (v, in d) => Commits.Add((v, d.Reason)),
            };
        }

        public Node Build() => Number.Root(Div().SizeFull().FlexRow().Gap(4).Children(
            Down = Number.Decrement(Div().W(24).H(24)),
            Input = Number.Input(Field()),
            Up = Number.Increment(Div().W(24).H(24)),
            Scrub = Number.ScrubArea(Div().W(100).H(24)),
            Div().W(24).H(24).Focusable()));   // somewhere for Tab to go
    }

    [Fact]
    public void A_number_field_takes_digits_refuses_letters_and_shows_the_value_formatted_when_left() => TestWindow.Run(() =>
    {
        var f = new Field_(null);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Type("12a34.5");
        Assert.Equal("1234.5", f.Input.Text);   // the letter was refused; the typed text stays as typed
        Assert.Equal(1234.5, f.Number.Value);
        Assert.Equal(ChangeReason.InputChange, f.Changes[^1].Reason);
        Assert.Empty(f.Commits);                // never while typing
        w.Type("..");                           // a second point is refused
        Assert.Equal("1234.5", f.Input.Text);
        w.Tab();
        Assert.Equal("1,234.5", f.Input.Text);
        Assert.Equal((1234.5, ChangeReason.InputBlur), f.Commits[^1]);
    });

    [Fact]
    public void A_number_field_steps_with_the_arrow_keys_by_its_small_and_large_steps_and_stops_at_its_ends() => TestWindow.Run(() =>
    {
        var f = new Field_(5, min: 0, max: 20);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key(Key.Up);
        Assert.Equal(6, f.Number.Value);
        Assert.Equal((6, ChangeReason.Keyboard, 1), f.Changes[^1]);
        Assert.Equal((6, ChangeReason.Keyboard), f.Commits[^1]);
        w.Key(Key.Up, Modifiers.Shift);
        Assert.Equal(16, f.Number.Value);
        w.Key(Key.Down, Modifiers.Alt);
        Assert.Equal(15.9, f.Number.Value);
        Assert.Equal("15.9", f.Input.Text);
        w.Key(Key.Up, Modifiers.Shift);
        Assert.Equal(20, f.Number.Value);       // clamped
        int changes = f.Changes.Count;
        w.Key(Key.Up);
        Assert.Equal(changes, f.Changes.Count); // a step that changes nothing asks nothing
        w.Key(Key.Home);
        Assert.Equal(0, f.Number.Value);
        Assert.Equal(0, f.Changes[^1].Direction);
        w.Key(Key.End);
        Assert.Equal(20, f.Number.Value);
    });

    [Fact]
    public void A_number_field_steps_from_what_was_typed_and_cleans_up_binary_fractions() => TestWindow.Run(() =>
    {
        var f = new Field_(0.1);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key("secondary-a").Type("0.7");
        w.Key(Key.Up, Modifiers.Alt);
        Assert.Equal(0.8, f.Number.Value);      // 0.7 + 0.1, not 0.7999999999999999
        Assert.Equal("0.8", f.Input.Text);
    });

    [Fact]
    public void A_snapping_number_field_steps_onto_the_grid() => TestWindow.Run(() =>
    {
        var f = new Field_(5.5, snap: true);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key(Key.Up);
        Assert.Equal(6, f.Number.Value);
        f.Number.Decrease();
        Assert.Equal(5, f.Number.Value);
        var g = new Field_(5.5, snap: true);
        using var w2 = new TestWindow(g.Build);
        w2.Click(g.Input).Key(Key.Down);
        Assert.Equal(5, g.Number.Value);
    });

    [Fact]
    public void A_refused_typed_change_refuses_the_edit() => TestWindow.Run(() =>
    {
        var f = new Field_(null, refuse: v => v > 500);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Type("1234");
        Assert.Equal("123", f.Input.Text);
        Assert.Equal(123, f.Number.Value);
    });

    [Fact]
    public void A_stepper_button_steps_once_when_clicked_and_keeps_the_caret_in_the_field() => TestWindow.Run(() =>
    {
        var f = new Field_(1, max: 3);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Type("0");             // "10" typed: held at 3 while typing
        Assert.Equal(3, f.Number.Value);
        Assert.True(f.Up.IsDisabled);           // at its end
        w.Click(f.Down);                        // takes what was typed first, then steps down from it
        Assert.True(f.Input.IsFocused);
        Assert.Equal(2, f.Number.Value);
        Assert.Equal("2", f.Input.Text);
        Assert.Equal((2, ChangeReason.DecrementPress, -1), f.Changes[^1]);
        Assert.Equal((2, ChangeReason.DecrementPress), Assert.Single(f.Commits));
        Assert.False(f.Up.IsDisabled);
        w.Click(f.Up);
        Assert.Equal(3, f.Number.Value);
        Assert.Equal(Role.TextField, w.Tree.Focus!.Role);
    });

    [Fact]
    public void A_held_stepper_repeats_after_a_pause_and_commits_once_when_let_go() => TestWindow.Run(() =>
    {
        var f = new Field_(0);
        using var w = new TestWindow(f.Build);
        w.Press(f.Up);
        Assert.Equal(1, f.Number.Value);        // at once
        w.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(1, f.Number.Value);
        w.Advance(TimeSpan.FromMilliseconds(110));
        Assert.Equal(2, f.Number.Value);        // after 400 ms
        w.Advance(TimeSpan.FromMilliseconds(130));
        Assert.Equal(4, f.Number.Value);        // then every 60 ms
        Assert.Empty(f.Commits);
        w.Release();
        Assert.Equal((4, ChangeReason.IncrementPress), Assert.Single(f.Commits));
        w.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(4, f.Number.Value);
    });

    [Fact]
    public void A_number_field_steps_with_the_wheel_only_when_asked_and_focused() => TestWindow.Run(() =>
    {
        var f = new Field_(0, wheel: true);
        using var w = new TestWindow(f.Build);
        w.Wheel(f.Input, -20);                  // not focused: the wheel goes by
        Assert.Equal(0, f.Number.Value);
        w.Click(f.Input).Wheel(f.Input, -20);
        Assert.Equal(1, f.Number.Value);
        Assert.Equal((1, ChangeReason.Wheel), f.Commits[^1]);
        w.Wheel(f.Input, 20);
        Assert.Equal(0, f.Number.Value);
    });

    [Fact]
    public void A_scrub_area_steps_by_the_pixels_dragged_and_commits_once() => TestWindow.Run(() =>
    {
        var f = new Field_(0);
        using var w = new TestWindow(f.Build);
        var from = f.Scrub.WindowPosition;
        w.Press(new Point(from.X + 10, from.Y + 10));
        Assert.True(f.Number.Scrubbing);
        Assert.True(f.Scrub.States.HasFlag(NodeStates.Dragging));
        w.Hover(new Point(from.X + 40, from.Y + 10));
        Assert.Equal(30, f.Number.Value);
        Assert.Equal((30, ChangeReason.Scrub, 1), f.Changes[^1]);
        w.Hover(new Point(from.X + 30, from.Y + 10));
        Assert.Equal(20, f.Number.Value);
        w.Release();
        Assert.False(f.Number.Scrubbing);
        Assert.Equal((20, ChangeReason.Scrub), Assert.Single(f.Commits));
    });

    [Fact]
    public void A_percent_field_reads_typed_percent_and_shows_it_back() => TestWindow.Run(() =>
    {
        var f = new Field_(0.5, format: new NumberFormat { Style = NumberStyle.Percent, Symbols = UsSymbols });
        using var w = new TestWindow(f.Build);
        Assert.Equal("50%", f.Input.Text);
        w.Click(f.Input).Key("secondary-a").Type("25");
        Assert.Equal(0.25, f.Number.Value);
        w.Tab();
        Assert.Equal("25%", f.Input.Text);
    });

    // ---------------------------------------------------------------- slider

    // A 200-wide track with 20-wide thumbs, from 0 to 100: a pixel is half a step.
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
        Assert.Equal(50, s.Value);
        Assert.Equal((50, ChangeReason.TrackPress), changes[^1]);
        Assert.True(s.Dragging);
        Assert.True(thumb.IsFocused);
        w.Hover(new Point(at.X + 150, at.Y + 10));
        Assert.Equal(75, s.Value);
        Assert.Equal((75, ChangeReason.Drag), changes[^1]);
        Assert.Empty(commits);
        w.Release();
        Assert.Equal((75, ChangeReason.Drag), Assert.Single(commits));
        Assert.False(s.Dragging);
        Assert.Equal(75, w.Get(Role.Slider).Range!.Value.Value);
    });

    [Fact]
    public void A_thumb_moves_along_its_track_by_a_translation() => TestWindow.Run(() =>
    {
        var s = new Slider(25);
        Node control = default, thumb = default, indicator = default;
        using var w = new TestWindow(() => s.Root(Div().SizeFull().P(10).Child(
            control = s.Control(Div().W(200).H(20).Child(
                s.Track(Div().W(200).H(20).Children(indicator = s.Indicator(Div().H(4)), thumb = s.Thumb(Div().W(20).H(20)))))))));
        Assert.Equal(50, indicator.Layout.Width);
        Assert.Equal(0, thumb.Layout.X);        // placed at the start; the translation moves it
        var press = control.WindowPosition;
        w.Press(new Point(press.X + 50, press.Y + 10));   // the thumb's centre, where it is drawn
        Assert.Equal(25, s.Value);                         // pressing the thumb itself doesn't move it
        w.Release();
        Assert.Equal(25, s.Value);
    });

    [Fact]
    public void A_slider_moves_with_the_keys_and_mirrors_them_right_to_left() => TestWindow.Run(() =>
    {
        var s = new Slider(50) { Step = 5, LargeStep = 20 };
        Node thumb = default;
        using var w = new TestWindow(() => Track(s, out _, thumb = s.Thumb(Div().W(20).H(20))));
        thumb.Focus();
        w.Draw().Key(Key.Right);
        Assert.Equal(55, s.Value);
        w.Key(Key.Up, Modifiers.Shift);
        Assert.Equal(75, s.Value);
        w.Key(Key.PageDown);
        Assert.Equal(55, s.Value);
        w.Key(Key.Home);
        Assert.Equal(0, s.Value);
        w.Key(Key.End);
        Assert.Equal(100, s.Value);
        w.Key(Key.Left);
        Assert.Equal(95, s.Value);

        Slider rtl = null!;
        Node rtlThumb = default;
        using var w2 = new TestWindow(() => Provide(Primitives.Direction, TextDirection.RightToLeft, () =>
        {
            rtl = new Slider(50);
            return Track(rtl, out _, rtlThumb = rtl.Thumb(Div().W(20).H(20)));
        }));
        rtlThumb.Focus();
        w2.Draw().Key(Key.Left);
        Assert.Equal(51, rtl.Value);
    });

    [Fact]
    public void A_range_slider_pushes_a_thumb_it_meets_and_lets_it_back() => TestWindow.Run(() =>
    {
        var s = new Slider(20, 40);
        Node control = default;
        using var w = new TestWindow(() => Track(s, out control, s.Thumb(Div().W(20).H(20)), s.Thumb(Div().W(20).H(20))));
        var at = control.WindowPosition;
        w.Press(new Point(at.X + 40, at.Y + 10));        // on the first thumb
        w.Hover(new Point(at.X + 120, at.Y + 10));       // to 60: past the second
        Assert.Equal(60, s[0]);
        Assert.Equal(60, s[1]);
        w.Hover(new Point(at.X + 60, at.Y + 10));        // back to 30: the second goes back to 40
        Assert.Equal(30, s[0]);
        Assert.Equal(40, s[1]);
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
        Assert.Equal(25, s[0]);                          // stops 5 steps short of the other
        first.Focus();
        w.Draw().Key(Key.Right);
        Assert.Equal(25, s[0]);                          // refused: too close
        w.Key(Key.End);
        Assert.Equal(25, s[0]);                          // its end is the other's value less the gap
        Assert.Equal(2, w.QueryAll(Role.Slider).Count);
    });

    [Fact]
    public void A_swapping_range_slider_trades_thumbs_and_focus_when_one_passes_the_other() => TestWindow.Run(() =>
    {
        var s = new Slider(Signal(20.0), Signal(40.0)) { Collision = ThumbCollision.Swap };
        Node control = default, first = default, second = default;
        using var w = new TestWindow(() => Track(s, out control, first = s.Thumb(Div().W(20).H(20)), second = s.Thumb(Div().W(20).H(20))));
        var at = control.WindowPosition;
        w.Press(new Point(at.X + 40, at.Y + 10)).Hover(new Point(at.X + 120, at.Y + 10));
        Assert.Equal(40, s[0]);
        Assert.Equal(60, s[1]);
        Assert.True(second.IsFocused);
        w.Hover(new Point(at.X + 140, at.Y + 10));
        Assert.Equal(70, s[1]);                          // the dragged one is the second now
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
        Assert.Equal(25, s.Value);
        thumb.Focus();
        w.Draw().Key(Key.Up);
        Assert.Equal(26, s.Value);
    });

    [Fact]
    public void A_slider_value_text_shows_a_range_joined() => TestWindow.Run(() =>
    {
        var s = new Slider(Signal(20.0), Signal(80.5)) { Format = new NumberFormat { Symbols = DeSymbols } };
        Node text = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(text = s.ValueText()));
        Assert.Equal("20 – 80,5", text.Text);
    });

    // ---------------------------------------------------------------- allocation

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
                step = i => { if (i % 2 == 0) w.Type("7"); else w.Key(Key.Backspace); };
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
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < 60 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(400)) step(n++);
        // The test's own record of changes grows with every step; a fast machine warms up for long enough that the
        // list doubles inside the measured steps. Room for them now, so only the field's own allocations count.
        f.Changes.Clear();
        f.Commits.Clear();
        f.Changes.EnsureCapacity(4096);
        f.Commits.EnsureCapacity(4096);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + 60; i++) step(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over 60 steps");
    });
}
