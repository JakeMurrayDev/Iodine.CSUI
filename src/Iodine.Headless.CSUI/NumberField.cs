using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A field for a number: a text field that takes only what could be a number in its format, with
/// buttons that step it up and down, the arrow keys, optionally the wheel, and an area that scrubs it.
/// <code>
/// var qty = new NumberField(1) { Min = 0, Max = 99 };
/// qty.Root(Div().FlexRow().Children(
///     qty.Decrement(Box(24).Child(Text("−"))),
///     qty.Input(TextField()),
///     qty.Increment(Box(24).Child(Text("+")))));
/// </code>
/// </summary>
/// <remarks>
/// <para>Its value is a <c>double?</c>, <see langword="null"/> when empty. For money, and whatever else must add up to the
/// last digit, there is <see cref="DecimalField"/>. The stepper buttons repeat while held, and
/// the scrub area steps the value as the pointer drags across it.</para>
/// <para>Each change is asked of <see cref="NumberFieldBase{T}.OnChange"/> first, with its cause, and can be refused.
/// <see cref="NumberFieldBase{T}.OnCommit"/> hears the value an interaction settled on: when the field is left, after a key's
/// or a click's step, and when a hold or a scrub is let go; never while typing.</para>
/// <para>Typed text stays as typed while the field has focus (the value follows it when it reads as a number); leaving
/// the field, or a step, shows the value in the format again.</para>
/// <para>Without a least or a greatest value, values stay within 2^53 - 1 of 0, past which a double can't hold every
/// integer. A sum that only binary fractions make inexact comes back to the decimal it stands for: 0.1 + 0.7 gives 0.8.</para>
/// </remarks>
public sealed class NumberField : NumberFieldBase<double>
{
    const double SafeInteger = 9007199254740991;

    /// <summary>Initializes a new instance of the <see cref="NumberField"/> class.</summary>
    /// <param name="defaultValue">The value the field starts with, or <see langword="null"/> for empty.</param>
    /// <remarks>The field keeps its own value.</remarks>
    public NumberField(double? defaultValue = null) : this(Signal(defaultValue)) { }

    /// <summary>Initializes a new instance of the <see cref="NumberField"/> class.</summary>
    /// <param name="value">The signal holding the field's value, which the field reads and sets.</param>
    public NumberField(Signal<double?> value) : base(value) { }

    private protected override bool TryFormat(double value, Span<char> text, out int written) => Format.TryFormat(value, text, out written);

    private protected override bool TryParse(ReadOnlySpan<char> text, out double value) => Format.TryParse(text, out value);

    private protected override double Validate(double value, bool clamp)
    {
        if (clamp)
        {
            value = Clamp(value);
        }

        value = Format.Rounds ? Round(value) : Clean(value);
        return clamp ? Clamp(value) : value;
    }

    double Clamp(double value) => Math.Clamp(value, Min ?? -SafeInteger, Math.Max(Min ?? -SafeInteger, Max ?? SafeInteger));

    double Round(double value)
    {
        Span<char> text = stackalloc char[NumberFormat.MaxTyped];
        return Format.TryFormat(value, text, out int n) && Format.TryParse(text[..n], out var shown) ? shown : value;
    }

    static double Clean(double value)
    {
        Span<char> text = stackalloc char[32];
        if (!double.IsFinite(value) || !value.TryFormat(text, out int n, "G15", CultureInfo.InvariantCulture))
        {
            return value;
        }

        double near = double.Parse(text[..n], CultureInfo.InvariantCulture);
        return Math.Abs(near - value) <= Math.Min(2.220446049250313e-16 * Math.Max(1, Math.Abs(value)), 1e-10) ? near : value;
    }

    private protected override double Next(double value, int steps, double amount)
    {
        double next = value + steps * amount;
        if (!SnapOnStep || amount == 0)
        {
            return next;
        }

        double grid = Math.Abs(amount), from = Min ?? 0, slack = grid * 1e-10;
        return from + grid * (steps > 0 ? Math.Floor((next - from + slack) / grid) : Math.Ceiling((next - from - slack) / grid));
    }
}

/// <summary>
/// A field for a number that must be exact, such as an amount of money: a <see cref="NumberField"/> whose value, range and
/// steps are <see cref="decimal"/>.
/// <code>
/// var amount = new DecimalField(42.50m)
/// {
///     Min = 0,
///     Step = 0.01m,
///     Format = new NumberFormat { Style = NumberStyle.Currency, Currency = "$", MaximumFractionDigits = 2 },
/// };
/// </code>
/// </summary>
/// <remarks>
/// <para>What is typed is read straight to a decimal, and steps, rounding and formatting are decimal too, so no amount ever
/// passes through a binary fraction: 0.1 and a step of 0.2 make 0.3, and every digit of the greatest decimal stays.</para>
/// <para>Everything else is as in a <see cref="NumberField"/>. Without a least or a greatest value, a step stops at the ends
/// of what a decimal holds, and a longer number typed can't be read.</para>
/// </remarks>
public sealed class DecimalField : NumberFieldBase<decimal>
{
    /// <summary>Initializes a new instance of the <see cref="DecimalField"/> class.</summary>
    /// <remarks>The field starts empty and keeps its own value.</remarks>
    public DecimalField() : this(Signal<decimal?>(null)) { }

    /// <summary>Initializes a new instance of the <see cref="DecimalField"/> class.</summary>
    /// <param name="defaultValue">The value the field starts with, or <see langword="null"/> for empty.</param>
    /// <remarks>The field keeps its own value.</remarks>
    public DecimalField(decimal? defaultValue) : this(Signal(defaultValue)) { }

    /// <summary>Initializes a new instance of the <see cref="DecimalField"/> class.</summary>
    /// <param name="value">The signal holding the field's value, which the field reads and sets.</param>
    public DecimalField(Signal<decimal?> value) : base(value) { }

    private protected override bool TryFormat(decimal value, Span<char> text, out int written) => Format.TryFormat(value, text, out written);

    private protected override bool TryParse(ReadOnlySpan<char> text, out decimal value) => Format.TryParse(text, out value);

    private protected override decimal Validate(decimal value, bool clamp)
    {
        if (clamp)
        {
            value = Clamp(value);
        }

        if (Format.Rounds)
        {
            value = Format.Round(value);
        }

        return clamp ? Clamp(value) : value;
    }

    decimal Clamp(decimal value)
    {
        decimal least = Min ?? decimal.MinValue;
        return Math.Clamp(value, least, Math.Max(least, Max ?? decimal.MaxValue));
    }

    private protected override decimal Next(decimal value, int steps, decimal amount)
    {
        decimal next = Add(value, Times(amount, steps));
        if (!SnapOnStep || amount == 0)
        {
            return next;
        }

        decimal grid = Math.Abs(amount), from = Min ?? 0, over = Add(next, -from) % grid;
        return over == 0 ? next : Add(next, -over + (steps > 0 ? over < 0 ? -grid : 0 : over > 0 ? grid : 0));
    }

    /// <summary>The sum, or the end of what a decimal holds that it would pass.</summary>
    static decimal Add(decimal a, decimal b) =>
        b > 0 ? a > decimal.MaxValue - b ? decimal.MaxValue : a + b : a < decimal.MinValue - b ? decimal.MinValue : a + b;

    static decimal Times(decimal amount, int steps) =>
        Math.Abs(amount) <= decimal.MaxValue / Math.Max(Math.Abs((decimal)steps), 1) ? amount * steps
        : amount > 0 == steps > 0 ? decimal.MaxValue : decimal.MinValue;
}
