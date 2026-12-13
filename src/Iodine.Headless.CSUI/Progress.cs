using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies where a <see cref="Progress"/> is: not knowing how far, on its way, or done.</summary>
public enum ProgressStatus : byte
{
    /// <summary>Specifies that the task can't say how far it has gone.</summary>
    Indeterminate,

    /// <summary>Specifies that the task is on its way.</summary>
    Progressing,

    /// <summary>Specifies that the task is done: its value is at the maximum.</summary>
    Complete,
}

/// <summary>
/// How far a task has gone: a download, an install. Its value is yours, read as a signal.
/// <code>
/// var upload = new Progress(() => sent.Value);
/// upload.Root(Div().Children(upload.Label(Text("Uploading")),
///     upload.Track(Div().H(4).Bg(t => t.Border).Child(upload.Indicator(Div().HFull().Bg(t => t.Accent)))),
///     upload.Value()));
/// </code>
/// </summary>
/// <remarks>
/// A value of <see langword="null"/> (or NaN or infinity) means it can't say how far, and it is indeterminate. Its
/// parts carry <see cref="NodeStates.Indeterminate"/> or <see cref="NodeStates.Complete"/> (at its maximum), and the
/// indicator's width is the share done. The default text comes from a table of percentages made once per culture, so a
/// value that moves every frame writes no new strings once each percentage has been seen.
/// </remarks>
public sealed class Progress
{
    readonly Func<double?> _value;
    readonly LateStart _start;
    Memo<Reading> _reading;
    readonly RangeText _text = new();
    Node _root, _label;

    readonly record struct Reading(ProgressStatus Status, double Clamped, double Percent);

    /// <summary>Initializes a new instance of the <see cref="Progress"/> class.</summary>
    /// <param name="value">A function, read as a signal, that gives the value, or <see langword="null"/> when the task can't say how far it has gone.</param>
    public Progress(Func<double?> value)
    {
        _value = value;
        _start = new LateStart(() => _reading = Memo(Read));
    }

    Memo<Reading> Readings
    {
        get
        {
            _start.Ensure();
            return _reading;
        }
    }

    /// <summary>Gets or initializes the value at nothing done.</summary>
    /// <value>The minimum. The default is 0.</value>
    public double Min { get; init; }

    /// <summary>Gets or initializes the value when done.</summary>
    /// <value>The maximum. The default is 100.</value>
    public double Max { get; init; } = 100;

    /// <summary>Gets or initializes the function that writes the text for a value, given clamped to the range.</summary>
    /// <value>The function, or <see langword="null"/> for the share done as a whole percentage in <see cref="Culture"/>: 30 between 20 and 40 reads "50%".</value>
    public Func<double, string>? Format { get; init; }

    /// <summary>Gets or initializes the culture the default text is written in.</summary>
    /// <value>The culture, or <see langword="null"/> for the current culture.</value>
    /// <remarks>The invariant culture writes the percentage as English does ("50%"), not as .NET's invariant format
    /// does ("50 %").</remarks>
    public CultureInfo? Culture { get; init; }

    /// <summary>Gets or initializes the function that gives what a screen reader says for the bar, from the text and the raw value.</summary>
    /// <value>The function, given <see langword="null"/> as the raw value while indeterminate, or <see langword="null"/>
    /// for the text, or "indeterminate progress".</value>
    public Func<string, double?, string>? ValueText { get; init; }

    /// <summary>Gets where the task is, read as a signal.</summary>
    /// <value>The progress status.</value>
    public ProgressStatus Status => Readings.Value.Status;

    /// <summary>Gets the share done, read as a signal.</summary>
    /// <value>The share done, 0 to 100, or <see langword="null"/> while indeterminate.</value>
    public double? Percent => Readings.Value is { Status: not ProgressStatus.Indeterminate } r ? r.Percent : null;

    /// <summary>Gets the value as text, read as a signal.</summary>
    /// <value>The value as text, or empty while indeterminate.</value>
    public string Text
    {
        get
        {
            var r = Readings.Value;
            return r.Status == ProgressStatus.Indeterminate ? "" : _text.Of(r.Clamped, r.Percent, Format, Culture);
        }
    }

    Reading Read()
    {
        var raw = _value();
        if (raw is not { } v || !double.IsFinite(v))
        {
            return new(ProgressStatus.Indeterminate, Min, 0);
        }

        double clamped = Math.Max(Min, Math.Min(v, Max));
        return new(clamped == Max ? ProgressStatus.Complete : ProgressStatus.Progressing, clamped, RangeText.Percent(v, Min, Max));
    }

    NodeStates States() => Readings.Value.Status switch
    {
        ProgressStatus.Indeterminate => NodeStates.Indeterminate,
        ProgressStatus.Complete => NodeStates.Complete,
        _ => NodeStates.None,
    };

    const NodeStates Mask = NodeStates.Indeterminate | NodeStates.Complete;

    /// <summary>Makes a node the progress bar a screen reader reads.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.ProgressBar)
            .Range(() => Readings.Value is { Status: not ProgressStatus.Indeterminate } r ? r.Clamped : double.NaN, Min, Max)
            .AccessValue(() =>
            {
                var text = Text;
                return ValueText is { } f ? f(text, Raw())
                    : Readings.Value.Status == ProgressStatus.Indeterminate ? "indeterminate progress" : text;
            })
            .State(Mask, States);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node;
    }

    double? Raw() => _value();

    /// <summary>Makes a node the track the indicator fills: it has the bar's states.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Track(Node node) => node.State(Mask, States);

    /// <summary>Makes a node the part that fills: as wide as the share done, with the bar's states.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>While indeterminate its width is left to its styles (<c>.When(NodeStates.Indeterminate, …)</c>).</remarks>
    public Node Indicator(Node node) =>
        node.State(Mask, States).Bind(() => Percent, static (n, p) =>
            n.StyleRef.Width = p is { } share ? Length.Percent((float)(share / 100)) : Length.Auto);

    /// <summary>Makes a text node showing the value, with the bar's states.</summary>
    /// <param name="render">The function that writes the text from the text and the raw value, or <see langword="null"/> for the text as it is. It is given "indeterminate" as the text while indeterminate.</param>
    /// <returns>The text node.</returns>
    /// <remarks>Screen readers skip it: the bar says the value.</remarks>
    public Node Value(Func<string, double?, string>? render = null) =>
        UI.Text(render is null ? () => Text : () => render(Readings.Value.Status == ProgressStatus.Indeterminate ? "indeterminate" : Text, Raw()))
            .AccessibilityHidden().State(Mask, States);

    /// <summary>Makes a node the bar's label: its text names the bar.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node)
    {
        _label = node;
        node.State(Mask, States);
        if (_root.IsAlive)
        {
            _root.LabelledBy(node);
        }

        return node;
    }
}

/// <summary>
/// A measurement within a known range: battery charge, disk use, a password's strength. Unlike <see cref="Progress"/>
/// it always has a value, and a screen reader hears a meter.
/// <code>
/// var battery = new Meter(() => charge.Value) { Max = 1 };
/// battery.Root(Div().FlexRow().Children(battery.Label(Text("Battery")),
///     battery.Track(Div().W(80).H(6).Child(battery.Indicator(Div().HFull()))), battery.Value()));
/// </code>
/// </summary>
/// <remarks>A value of NaN reads as the minimum.</remarks>
public sealed class Meter
{
    readonly Func<double> _value;
    readonly LateStart _start;
    Memo<double> _clamped;
    readonly RangeText _text = new();
    Node _root, _label;

    /// <summary>Initializes a new instance of the <see cref="Meter"/> class.</summary>
    /// <param name="value">A function, read as a signal, that gives the value.</param>
    public Meter(Func<double> value)
    {
        _value = value;
        _start = new LateStart(() => _clamped = Memo(() =>
        {
            double v = _value();
            return Math.Max(Min, Math.Min(double.IsNaN(v) ? Min : v, Max));
        }));
    }

    Memo<double> Clamped
    {
        get
        {
            _start.Ensure();
            return _clamped;
        }
    }

    /// <summary>Gets or initializes the lowest value.</summary>
    /// <value>The minimum. The default is 0.</value>
    public double Min { get; init; }

    /// <summary>Gets or initializes the highest value.</summary>
    /// <value>The maximum. The default is 100.</value>
    public double Max { get; init; } = 100;

    /// <summary>Gets or initializes the function that writes the text for a value, given clamped to the range.</summary>
    /// <value>The function, or <see langword="null"/> for the value's place in the range as a whole percentage.</value>
    public Func<double, string>? Format { get; init; }

    /// <summary>Gets or initializes the culture the default text is written in.</summary>
    /// <value>The culture, or <see langword="null"/> for the current culture.</value>
    /// <remarks>The invariant culture writes the percentage as English does ("50%"), not as .NET's invariant format
    /// does ("50 %").</remarks>
    public CultureInfo? Culture { get; init; }

    /// <summary>Gets or initializes the function that gives what a screen reader says for the meter, from the text and the raw value.</summary>
    /// <value>The function, or <see langword="null"/> for the text.</value>
    public Func<string, double, string>? ValueText { get; init; }

    /// <summary>Gets the value's place in the range, read as a signal.</summary>
    /// <value>The place in the range, 0 to 100.</value>
    public double Percent => RangeText.Percent(_value(), Min, Max);

    /// <summary>Gets the value as text, read as a signal.</summary>
    /// <value>The value as text.</value>
    public string Text => _text.Of(Clamped.Value, Percent, Format, Culture);

    /// <summary>Makes a node the meter a screen reader reads.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.Meter).Range(() => Clamped.Value, Min, Max)
            .AccessValue(() => ValueText is { } f ? f(Text, _value()) : Text);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node;
    }

    /// <summary>Makes a node the track the indicator fills.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Track(Node node) => node;

    /// <summary>Makes a node the part that fills: as wide as the value's place in the range.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Indicator(Node node) =>
        node.Bind(() => Percent, static (n, p) => n.StyleRef.Width = Length.Percent((float)(p / 100)));

    /// <summary>Makes a text node showing the value.</summary>
    /// <param name="render">The function that writes the text from the text and the raw value, or <see langword="null"/> for the text as it is.</param>
    /// <returns>The text node.</returns>
    /// <remarks>Screen readers skip it: the meter says the value.</remarks>
    public Node Value(Func<string, double, string>? render = null) =>
        UI.Text(render is null ? () => Text : () => render(Text, _value())).AccessibilityHidden();

    /// <summary>Makes a node the meter's label: its text names the meter.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node)
    {
        _label = node;
        if (_root.IsAlive)
        {
            _root.LabelledBy(node);
        }

        return node;
    }
}

/// <summary>A line between groups of content. It takes no focus; a screen reader hears a separator and its orientation.</summary>
public static class Separator
{
    /// <summary>Makes a node a separator.</summary>
    /// <param name="node">The node.</param>
    /// <param name="orientation">Whether the separator is laid out across (horizontal) or down (vertical).</param>
    /// <returns>The node.</returns>
    public static Node Root(Node node, Orientation orientation = Orientation.Horizontal) =>
        node.Role(Role.Separator).AccessOrientation(orientation);
}

sealed class RangeText
{
    string?[]? _percents;
    CultureInfo? _culture;

    /// <summary>Where <paramref name="value"/> is in the range, 0 to 100 (0 for an empty range).</summary>
    internal static double Percent(double value, double min, double max)
    {
        double p = (value - min) * 100 / (max - min);
        return double.IsNaN(p) ? 0 : Math.Clamp(p, 0, 100);
    }

    internal string Of(double clamped, double percent, Func<double, string>? format, CultureInfo? culture)
    {
        if (format is not null)
        {
            return format(clamped);
        }

        culture ??= CultureInfo.CurrentCulture;
        if (!ReferenceEquals(culture, _culture))
        {
            (_percents, _culture) = (new string?[101], culture);
        }

        int whole = (int)Math.Round(percent, MidpointRounding.AwayFromZero);
        return _percents![whole] ??= culture.Name.Length == 0
            ? whole.ToString(CultureInfo.InvariantCulture) + "%"
            : (whole / 100.0).ToString("P0", culture);
    }
}
