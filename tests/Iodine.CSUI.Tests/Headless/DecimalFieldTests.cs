using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Number fields that hold a decimal, which stays exact from the keyboard to the value and back, and how formats read money.</summary>
public class DecimalFieldTests
{
    static readonly NumberFormat s_dollars = new() { Style = NumberStyle.Currency, Currency = "$", MaximumFractionDigits = 2 };

    static NumberFormatInfo Euros(int positive, int negative) => new()
    {
        CurrencySymbol = "€",
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
        CurrencyDecimalSeparator = ",",
        CurrencyGroupSeparator = ".",
        CurrencyPositivePattern = positive,
        CurrencyNegativePattern = negative,
    };

    static string Show(NumberFormat format, decimal value)
    {
        Span<char> text = stackalloc char[128];
        return format.TryFormat(value, text, out int n) ? text[..n].ToString() : "?";
    }

    /// <summary>A double as it is written. A cast gives the binary number's every digit from .NET 11 on.</summary>
    static decimal AsWritten(double number) =>
        decimal.Parse(number.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

    static decimal? Read(NumberFormat format, string text) => format.TryParse(text, out decimal value) ? value : null;

    sealed class Money
    {
        public readonly DecimalField Number;
        public readonly List<(decimal? Value, ChangeReason Reason)> Changes = [], Commits = [];
        public Node Input, Up, Down, Scrub;

        public Money(decimal? value, decimal? min = null, decimal? max = null, decimal step = 1, bool snap = false, NumberFormat? format = null) =>
            Number = new DecimalField(value)
            {
                Min = min,
                Max = max,
                Step = step,
                SnapOnStep = snap,
                AllowWheelScrub = true,
                Format = format ?? NumberFormat.Decimal,
                OnChange = (v, ref d) => Changes.Add((v, d.Reason)),
                OnCommit = (v, in d) => Commits.Add((v, d.Reason)),
            };

        public Node Build() => Number.Root(Div().SizeFull().FlexRow().Gap(4).Children(
            Down = Number.Decrement(Div().Size(24)),
            Input = Number.Input(TextField().W(260).H(24)),
            Up = Number.Increment(Div().Size(24)),
            Scrub = Number.ScrubArea(Div().W(100).H(24)),
            Div().Size(24).Focusable()));
    }

    [Fact]
    public void A_step_adds_exactly() => TestWindow.Run(() =>
    {
        var f = new Money(0.1m, step: 0.2m);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key(Key.Up);
        f.Number.Value.Should().Be(0.3m);
        f.Input.Text.Should().Be("0.3");
        for (int i = 0; i < 1000; i++)
        {
            w.Key(Key.Up);
        }

        f.Number.Value.Should().Be(200.3m);
    });

    [Theory]
    [InlineData("79228162514264337593543950335")]
    [InlineData("-79228162514264337593543950335")]
    [InlineData("0.1234567890123456789")]
    [InlineData("90071992547409.93")]
    public void A_typed_number_keeps_every_digit(string typed) => TestWindow.Run(() =>
    {
        decimal exact = decimal.Parse(typed, CultureInfo.InvariantCulture);
        var f = new Money(null, format: new NumberFormat { MaximumFractionDigits = 20 });
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Type(typed);
        f.Number.Value.Should().Be(exact);
        w.Tab();
        f.Number.Value.Should().Be(exact);
        f.Commits[^1].Should().Be((exact, ChangeReason.InputBlur));
        f.Input.Text.Should().Be(exact.ToString(typed.Contains('.') ? "#,##0.####################" : "N0", CultureInfo.InvariantCulture));
    });

    [Fact]
    public void A_step_stops_at_the_ends_of_what_a_decimal_holds() => TestWindow.Run(() =>
    {
        var f = new Money(decimal.MaxValue - 1, step: decimal.MaxValue);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key(Key.Up);
        f.Number.Value.Should().Be(decimal.MaxValue);
        w.Key(Key.Down).Key(Key.Down).Key(Key.Down);
        f.Number.Value.Should().Be(decimal.MinValue);
        f.Input.Text.Should().Be("-79,228,162,514,264,337,593,543,950,335");
        var percent = new NumberFormat { Style = NumberStyle.Percent, MaximumFractionDigits = 2 };
        Read(percent, Show(percent, 123456789012345678901234567.89m)).Should().Be(123456789012345678901234567.89m);
        Show(percent, decimal.MaxValue).Should().StartWith("7,922,816,251,426,433,759,354,395,033,500");
    });

    [Theory]
    [InlineData(0.05, null, 0.12, 1, 0.15)]
    [InlineData(0.05, null, 0.12, -1, 0.1)]
    [InlineData(0.05, null, 0.15, 1, 0.2)]
    [InlineData(0.05, null, -0.12, 1, -0.1)]
    [InlineData(0.05, null, -0.12, -1, -0.15)]
    [InlineData(0.05, null, 0.15, -1, 0.1)]
    [InlineData(0.3, 0.1, 0.2, 1, 0.4)]
    public void A_snapping_step_lands_on_a_multiple_from_the_least_value(double step, double? min, double from, int direction, double to) => TestWindow.Run(() =>
    {
        var f = new Money(AsWritten(from), min: min is { } least ? AsWritten(least) : null, step: AsWritten(step), snap: true);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Key(direction > 0 ? Key.Up : Key.Down);
        f.Number.Value.Should().Be(AsWritten(to));
    });

    [Fact]
    public void The_range_and_rounding_are_exact() => TestWindow.Run(() =>
    {
        var f = new Money(null, min: 0.01m, max: 999_999.99m, step: 0.01m, format: s_dollars);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input).Type("1.005").Tab();
        f.Number.Value.Should().Be(1.01m);
        f.Input.Text.Should().Be("$1.01");
        w.Click(f.Input).Key("secondary-a").Type("5000000").Tab();
        f.Number.Value.Should().Be(999_999.99m);
        f.Input.Text.Should().Be("$999,999.99");
        f.Up.IsDisabled.Should().BeTrue();
        w.Click(f.Down);
        f.Number.Value.Should().Be(999_999.98m);
        w.Click(f.Input).Key(Key.Home);
        f.Number.Value.Should().Be(0.01m);
        f.Down.IsDisabled.Should().BeTrue();
    });

    /// <summary>It cast to a decimal, which from .NET 11 on is 1.00499999999999989… for 1.005.</summary>
    [Theory]
    [InlineData(1.005, 2, "1.01")]
    [InlineData(-1.005, 2, "-1.01")]
    [InlineData(2.675, 2, "2.68")]
    [InlineData(0.1, 20, "0.1")]
    [InlineData(1e-9, 20, "0.000000001")]
    [InlineData(123456789012345678, 2, "123,456,789,012,346,000")]
    public void A_double_rounds_and_shows_as_it_is_written(double value, int decimals, string shown)
    {
        Span<char> text = stackalloc char[64];
        var format = new NumberFormat { MaximumFractionDigits = decimals, Culture = CultureInfo.InvariantCulture };
        format.TryFormat(value, text, out int length).Should().BeTrue();
        text[..length].ToString().Should().Be(shown);
    }

    [Theory]
    [InlineData("1250", 1250)]
    [InlineData("1,250", 1250)]
    [InlineData("1,250.5", 1250.5)]
    [InlineData("$1,250.50", 1250.5)]
    [InlineData("$ 1250", 1250)]
    [InlineData("1250$", 1250)]
    [InlineData(" 42.10 ", 42.1)]
    [InlineData("-42.10", -42.1)]
    [InlineData("−42.10", -42.1)]
    [InlineData("-$42.10", -42.1)]
    [InlineData("−$42.10", -42.1)]
    [InlineData("$-42.10", -42.1)]
    [InlineData("$−42.10", -42.1)]
    [InlineData("- 42", -42)]
    [InlineData("42-", -42)]
    [InlineData("($42.10)", -42.1)]
    public void Money_reads_with_or_without_its_symbol_and_separators_and_with_either_minus(string text, double expected)
    {
        Read(s_dollars, text).Should().Be(AsWritten(expected));
        s_dollars.TryParse(text, out double value).Should().BeTrue();
        value.Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("$")]
    [InlineData("-")]
    [InlineData("1 2")]
    [InlineData("1-2")]
    [InlineData("(-5)")]
    [InlineData("(5")]
    [InlineData("5 dollars")]
    [InlineData("79228162514264337593543950336")]
    public void Text_that_is_no_decimal_number_is_not_read(string text) => Read(s_dollars, text).Should().BeNull();

    [Fact]
    public void A_format_reads_back_every_way_money_is_written()
    {
        for (int pattern = 0; pattern <= 16; pattern++)
        {
            var format = new NumberFormat { Style = NumberStyle.Currency, Symbols = Euros(pattern % 4, pattern) };
            foreach (decimal amount in (ReadOnlySpan<decimal>)[1234.5m, -1234.5m, 0.01m, -0.01m, 1234567.89m])
            {
                string text = Show(format, amount);
                Read(format, text).Should().Be(amount, $"the field shows {text}");
                format.TryParse(text, out double value).Should().BeTrue($"the field shows {text}");
                value.Should().Be((double)amount);
            }
        }
    }

    [Fact]
    public void Money_takes_the_separators_money_has_where_they_differ_from_other_numbers()
    {
        var symbols = Euros(2, 9);
        (symbols.CurrencyDecimalSeparator, symbols.CurrencyGroupSeparator) = (".", "’");
        var format = new NumberFormat { Style = NumberStyle.Currency, Symbols = symbols };
        Show(format, 1234.5m).Should().Be("€ 1’234.50");
        Read(format, "€ 1’234.50").Should().Be(1234.5m);
        Read(format, "1234,50").Should().Be(1234.5m, "a comma is how people there write other decimals");
        Read(new NumberFormat { Grouping = false }, "1,234.5").Should().Be(1234.5m, "separators are read though none are shown");
    }

    /// <summary>The point of <c>Rs.</c> was taken for the number's, so none could be typed: 1250 and then .75 became 125075.</summary>
    [Theory]
    [InlineData("Rs.", ".", ",", 0, "1,250.75", 1250.75)]
    [InlineData("B/.", ".", ",", 2, "-1,250.75", -1250.75)]
    [InlineData("د.إ.\u200f", ".", ",", 3, "1,250.75", 1250.75)]
    [InlineData("kr.", ",", ".", 3, "1.250,75", 1250.75)]
    [InlineData("a,b", ".", ",", 0, "1,250.75", 1250.75)]
    [InlineData("a,b", ",", ".", 0, "1.250,75-", -1250.75)]
    [InlineData("F CFA", ",", " ", 3, "1 250,75", 1250.75)]
    [InlineData("F CFA", ",", "\u202f", 3, "-1 250,75", -1250.75)]
    [InlineData("U-$", ".", ",", 0, "-1,250.75", -1250.75)]
    public void A_currency_symbol_keeps_its_points_signs_and_spaces_to_itself(string symbol, string point, string group, int pattern, string typed, double expected) => TestWindow.Run(() =>
    {
        var symbols = new NumberFormatInfo
        {
            CurrencySymbol = symbol,
            CurrencyDecimalSeparator = point,
            CurrencyGroupSeparator = group,
            NumberDecimalSeparator = point,
            NumberGroupSeparator = group,
            CurrencyPositivePattern = pattern,
            CurrencyNegativePattern = pattern == 3 ? 8 : 1,
        };
        var format = new NumberFormat { Style = NumberStyle.Currency, Symbols = symbols, MinimumFractionDigits = 0, MaximumFractionDigits = 2 };
        var f = new Money(5, format: format);
        using var w = new TestWindow(f.Build);
        w.Click(f.Input);
        int digit = f.Input.Text.IndexOf('5', StringComparison.Ordinal);
        f.Input.Select(digit, digit + 1);
        w.Type(typed);
        f.Number.Value.Should().Be(AsWritten(expected));
        string before = f.Input.Text;
        w.Type(point).Type(symbol[..1]);
        if (expected < 0)
        {
            w.Type("-");
        }

        f.Input.Text.Should().Be(before, "a second point, sign or symbol is refused");
        w.Tab();
        f.Number.Value.Should().Be(AsWritten(expected));
        string shown = f.Input.Text;
        shown.Should().Be(Show(format, AsWritten(expected)));

        Read(format, shown).Should().Be(AsWritten(expected));
        Read(format, shown.Replace("\u200f", "", StringComparison.Ordinal)).Should().Be(AsWritten(expected), "another app may leave the mark out");
        w.Host.ClipboardText = shown;
        w.Click(f.Input).Key("secondary-a").Key(Key.Backspace);
        f.Number.Value.Should().BeNull();
        w.Key("secondary-v");
        f.Number.Value.Should().Be(AsWritten(expected), "what the field shows can be pasted into it");
    });

    /// <summary>It was held in the range as the field was left, which no one had asked for.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void A_typed_value_outside_the_range_stays_as_the_field_is_left_where_that_is_allowed(bool allowed, bool rounds) => TestWindow.Run(() =>
    {
        var format = rounds ? s_dollars : NumberFormat.Decimal;
        var exact = Signal<decimal?>(5);
        var number = Signal<double?>(5);
        List<decimal?> commits = [];
        var money = new DecimalField(exact) { Min = 0, Max = 10, AllowOutOfRange = allowed, Format = format, OnCommit = (v, in _) => commits.Add(v) };
        var plain = new NumberField(number) { Min = 0, Max = 10, AllowOutOfRange = allowed, Format = format };
        Node one = default, other = default, down = default;
        using var w = new TestWindow(() => Div().FlexRow().Children(
            one = money.Input(TextField().W(90)), other = plain.Input(TextField().W(90)), down = money.Decrement(Div().Size(20)), Div().Size(20).Focusable()));
        w.Click(one).Key("secondary-a").Type("50").Tab().Key("secondary-a").Type("-50").Tab();
        exact.Value.Should().Be(allowed ? 50 : 10);
        number.Value.Should().Be(allowed ? -50 : 10, "a minus can be typed only where the value may be negative");
        commits.Should().Equal(exact.Value);

        (exact.Value, number.Value) = (70, 70);
        w.Click(one).Tab().Tab();
        exact.Value.Should().Be(70, "nobody edited it");
        number.Value.Should().Be(70);

        w.Click(one).Key("secondary-a").Type("50");
        w.Click(down);
        exact.Value.Should().Be(allowed ? 10 : 9, "a step stops at the greatest value");
        w.Key("secondary-a").Type("50").Key(Key.Down);
        exact.Value.Should().Be(10);
    });

    [Fact]
    public void A_currency_is_shown_as_it_is_written_and_a_code_is_not_looked_up()
    {
        Show(s_dollars, 5).Should().Be("$5.00");
        Show(new NumberFormat { Style = NumberStyle.Currency, Currency = "USD" }, 5).Should().Be("USD5.00");
        Read(new NumberFormat { Style = NumberStyle.Currency, Currency = "USD" }, "USD 5").Should().Be(5);
    }

    [Fact]
    public void A_number_without_a_type_of_its_own_is_still_a_double()
    {
        Span<char> text = stackalloc char[32];
        NumberFormat.Decimal.TryFormat(5, text, out int n).Should().BeTrue();
        text[..n].ToString().Should().Be("5");
        NumberFormat.Decimal.TryParse("5", out var value).Should().BeTrue();
        value.GetType().Should().Be<double>();
    }

    [Fact]
    public void A_field_says_apart_that_it_is_empty_and_that_it_cannot_be_read() => TestWindow.Run(() =>
    {
        var f = new Money(null, format: s_dollars);
        Node says = default;
        using var w = new TestWindow(() => Div().Children(f.Build().H(40),
            says = Text(() => f.Number.IsUnreadable ? "Enter a number" : f.Number.Value is null ? "Enter an amount" : "")));
        says.Text.Should().Be("Enter an amount");
        w.Click(f.Input).Type("-");
        says.Text.Should().Be("Enter a number");
        w.Tab();
        f.Input.Text.Should().Be("-");
        says.Text.Should().Be("Enter a number");
        f.Commits.Should().BeEmpty();
        w.Click(f.Input).Type("5");
        says.Text.Should().Be("");
        w.Key("secondary-a").Key(Key.Backspace);
        says.Text.Should().Be("Enter an amount");
        w.Type("$");
        says.Text.Should().Be("Enter a number");
        w.Key(Key.Up);
        says.Text.Should().Be("", "a step writes the value again");
    });

    [Fact]
    public void A_value_set_from_code_replaces_text_left_that_cannot_be_read() => TestWindow.Run(() =>
    {
        var value = Signal<decimal?>(3);
        var number = new DecimalField(value);
        Node input = default;
        using var w = new TestWindow(() => Div().Children(input = number.Input(TextField().W(90)), Div().Size(20).Focusable()));
        w.Click(input).Key("secondary-a").Type("-");
        value.Set(4);
        w.Draw();
        input.Text.Should().Be("-", "the person is still typing");
        w.Tab();
        number.IsUnreadable.Should().BeTrue();
        value.Set(5);
        w.Draw();
        input.Text.Should().Be("5");
        number.IsUnreadable.Should().BeFalse();
    });

    [Fact]
    public void A_scrub_steps_whole_steps_and_keeps_the_rest_of_a_pixel_for_the_next() => TestWindow.Run(() =>
    {
        var f = new Money(0, step: 0.01m);
        using var w = new TestWindow(f.Build);
        var from = f.Scrub.WindowPosition + new Point(10, 10);
        w.Press(from);
        for (int i = 1; i <= 20; i++)
        {
            w.Hover(from + new Point(i * 1.25f, 0));
            decimal value = f.Number.Value!.Value;
            decimal.Round(value, 2).Should().Be(value);
        }

        f.Number.Value.Should().Be(0.25m);
        w.Release();
        f.Commits[^1].Should().Be((0.25m, ChangeReason.Scrub));
    });

    [Theory]
    [InlineData("Windows"), InlineData("Mac"), InlineData("Linux"), InlineData("parts")]
    public void Every_skins_number_box_takes_a_field_that_holds_money(string skin) => TestWindow.Run(() =>
    {
        var amount = new DecimalField(0.1m) { Min = 0, Step = 0.2m, Format = s_dollars };
        using var w = new TestWindow(() => Div().Child(skin switch
        {
            "Windows" => Win.NumberBox(amount, "Amount"),
            "Mac" => Mac.NumberField(amount),
            "Linux" => Adw.SpinButton(amount, "Amount"),
            _ => Headless.CSUI.Components.DecimalField.Root(amount, static () => Div().Children(
                Headless.CSUI.Components.NumberField.Input(TextField()),
                Headless.CSUI.Components.DecimalField.Increment(Div().Size(20)),
                Headless.CSUI.Components.DecimalField.Decrement(Div().Size(20)))),
        }));
        var box = w.Get(Role.TextField);
        box.Node.Text.Should().Be("$0.10");
        w.Click(w.Get(Role.Button, "Increase"));
        amount.Value.Should().Be(0.3m);
        w.Click(box).Key("secondary-a").Type("$1,250.10");
        amount.Value.Should().Be(1250.10m);
        w.Key("secondary-a").Type("$");
        amount.IsUnreadable.Should().BeTrue();
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>A decimal field types, steps and scrubs without allocating, as the other number field does.</summary>
        [Theory]
        [InlineData("keys"), InlineData("hold"), InlineData("wheel"), InlineData("scrub"), InlineData("type"), InlineData("unreadable")]
        public void Typing_and_stepping_money_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            var f = new Money(1250.5m, min: 0, step: 0.01m, format: s_dollars);
            bool unreadable = false;
            using var w = new TestWindow(() =>
            {
                Effect(() => unreadable = f.Number.IsUnreadable);
                return f.Build();
            });
            w.Click(f.Input);
            var scrub = f.Scrub.WindowPosition;
            if (scenario == "scrub")
            {
                w.Press(new Point(scrub.X + 50, scrub.Y + 10));
            }
            else if (scenario is "type" or "unreadable")
            {
                w.Key("secondary-a").Key(Key.Backspace);
            }

            Action<int> step = scenario switch
            {
                "keys" => i => w.Key(i % 2 == 0 ? Key.Up : Key.Down),
                "hold" => i => { w.Press(i % 2 == 0 ? f.Up : f.Down); w.Advance(TimeSpan.FromMilliseconds(460)); w.Release(); },
                "wheel" => i => w.Wheel(f.Input, i % 2 == 0 ? -20 : 20),
                "scrub" => i => w.Hover(new Point(scrub.X + 50 + i % 10 * 4, scrub.Y + 10)),
                "type" => i => { if (i % 2 == 0) { w.Type("7"); } else { w.Key(Key.Backspace); } },
                _ => i => { if (i % 2 == 0) { w.Type("."); } else { w.Key(Key.Backspace); } },
            };
            f.Changes.EnsureCapacity(65536);
            f.Commits.EnsureCapacity(65536);
            int n = Allocation.WarmUp(step, 60);
            long bytes = Allocation.Measure(step, n, 60);
            bytes.Should().Be(0, scenario);
            unreadable.Should().Be(scenario == "unreadable" && (n + 60) % 2 != 0);
        });
    }
}
