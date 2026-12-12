using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Where a <see cref="Progress"/> is: not knowing how far, on its way, or done.</summary>
public enum ProgressStatus : byte { Indeterminate, Progressing, Complete }

/// <summary>
/// How far a task has gone: a download, an install. Its value is yours, read as a signal; null (or NaN or infinity)
/// means it can't say how far, and it is indeterminate. Its parts carry <see cref="NodeStates.Indeterminate"/> or
/// <see cref="NodeStates.Complete"/> (at its maximum), and the indicator's width is the share done.
/// <code>
/// var upload = new Progress(() => sent.Value);
/// upload.Root(Div().Children(upload.Label(Text("Uploading")),
///     upload.Track(Div().H(4).Bg(t => t.Border).Child(upload.Indicator(Div().HFull().Bg(t => t.Accent)))),
///     upload.Value()));
/// </code>
/// </summary>
public sealed class Progress
{
    readonly Func<double?> _value;
    readonly Memo<Reading> _reading;
    readonly RangeText _text = new();
    Node _root, _label;

    readonly record struct Reading(ProgressStatus Status, double Clamped, double Percent);

    /// <summary>Follow <paramref name="value"/>, read as a signal; null when it can't say how far.</summary>
    public Progress(Func<double?> value)
    {
        _value = value;
        _reading = Memo(Read);
    }

    /// <summary>The value at nothing done. 0 by default.</summary>
    public double Min { get; init; }

    /// <summary>The value when done. 100 by default.</summary>
    public double Max { get; init; } = 100;

    /// <summary>
    /// The text for a value (given clamped to the range). By default, the share done as a whole percentage in
    /// <see cref="Culture"/>: 30 between 20 and 40 reads "50%".
    /// </summary>
    public Func<double, string>? Format { get; init; }

    /// <summary>The culture the default text is written in; the current culture when null.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>
    /// What a screen reader says for it, given the text and the raw value (null when indeterminate). By default the
    /// text, or "indeterminate progress".
    /// </summary>
    public Func<string, double?, string>? ValueText { get; init; }

    /// <summary>Where it is. Read as a signal.</summary>
    public ProgressStatus Status => _reading.Value.Status;

    /// <summary>The share done, 0 to 100; null while indeterminate. Read as a signal.</summary>
    public double? Percent => _reading.Value is { Status: not ProgressStatus.Indeterminate } r ? r.Percent : null;

    /// <summary>The value as text; empty while indeterminate. Read as a signal.</summary>
    public string Text
    {
        get
        {
            var r = _reading.Value;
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

    NodeStates States() => _reading.Value.Status switch
    {
        ProgressStatus.Indeterminate => NodeStates.Indeterminate,
        ProgressStatus.Complete => NodeStates.Complete,
        _ => NodeStates.None,
    };

    const NodeStates Mask = NodeStates.Indeterminate | NodeStates.Complete;

    /// <summary>Make <paramref name="node"/> the progress bar a screen reader reads.</summary>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.ProgressBar)
            .Range(() => _reading.Value is { Status: not ProgressStatus.Indeterminate } r ? r.Clamped : double.NaN, Min, Max)
            .AccessValue(() =>
            {
                var text = Text;
                return ValueText is { } f ? f(text, Raw())
                    : _reading.Value.Status == ProgressStatus.Indeterminate ? "indeterminate progress" : text;
            })
            .State(Mask, States);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node;
    }

    double? Raw() => _value();

    /// <summary>Make <paramref name="node"/> the track the indicator fills: it has the bar's states.</summary>
    public Node Track(Node node) => node.State(Mask, States);

    /// <summary>
    /// Make <paramref name="node"/> the part that fills: as wide as the share done, with the bar's states. While
    /// indeterminate its width is left to its styles (<c>.When(NodeStates.Indeterminate, …)</c>).
    /// </summary>
    public Node Indicator(Node node) =>
        node.State(Mask, States).Bind(() => Percent, static (n, p) =>
            n.StyleRef.Width = p is { } share ? Length.Percent((float)(share / 100)) : Length.Auto);

    /// <summary>The value as text, with the bar's states; <paramref name="render"/> writes it from the text and the raw value. Screen readers skip it: the bar says it.</summary>
    public Node Value(Func<string, double?, string>? render = null) =>
        UI.Text(render is null ? () => Text : () => render(_reading.Value.Status == ProgressStatus.Indeterminate ? "indeterminate" : Text, Raw()))
            .AccessibilityHidden().State(Mask, States);

    /// <summary>Make <paramref name="node"/> the bar's label: its text names the bar.</summary>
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
/// it always has a value (NaN reads as the minimum), and a screen reader hears a meter.
/// <code>
/// var battery = new Meter(() => charge.Value) { Max = 1 };
/// battery.Root(Div().FlexRow().Children(battery.Label(Text("Battery")),
///     battery.Track(Div().W(80).H(6).Child(battery.Indicator(Div().HFull()))), battery.Value()));
/// </code>
/// </summary>
public sealed class Meter
{
    readonly Func<double> _value;
    readonly Memo<double> _clamped;
    readonly RangeText _text = new();
    Node _root, _label;

    /// <summary>Follow <paramref name="value"/>, read as a signal.</summary>
    public Meter(Func<double> value)
    {
        _value = value;
        _clamped = Memo(() =>
        {
            double v = _value();
            return Math.Max(Min, Math.Min(double.IsNaN(v) ? Min : v, Max));
        });
    }

    /// <summary>The lowest value. 0 by default.</summary>
    public double Min { get; init; }

    /// <summary>The highest value. 100 by default.</summary>
    public double Max { get; init; } = 100;

    /// <summary>The text for a value (given clamped to the range). By default, its place in the range as a whole percentage.</summary>
    public Func<double, string>? Format { get; init; }

    /// <summary>The culture the default text is written in; the current culture when null.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>What a screen reader says for it, given the text and the raw value. By default the text.</summary>
    public Func<string, double, string>? ValueText { get; init; }

    /// <summary>Its place in the range, 0 to 100. Read as a signal.</summary>
    public double Percent => RangeText.Percent(_value(), Min, Max);

    /// <summary>The value as text. Read as a signal.</summary>
    public string Text => _text.Of(_clamped.Value, Percent, Format, Culture);

    /// <summary>Make <paramref name="node"/> the meter a screen reader reads.</summary>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.Meter).Range(() => _clamped.Value, Min, Max)
            .AccessValue(() => ValueText is { } f ? f(Text, _value()) : Text);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return node;
    }

    /// <summary>Make <paramref name="node"/> the track the indicator fills.</summary>
    public Node Track(Node node) => node;

    /// <summary>Make <paramref name="node"/> the part that fills: as wide as the value's place in the range.</summary>
    public Node Indicator(Node node) =>
        node.Bind(() => Percent, static (n, p) => n.StyleRef.Width = Length.Percent((float)(p / 100)));

    /// <summary>The value as text; <paramref name="render"/> writes it from the text and the raw value. Screen readers skip it: the meter says it.</summary>
    public Node Value(Func<string, double, string>? render = null) =>
        UI.Text(render is null ? () => Text : () => render(Text, _value())).AccessibilityHidden();

    /// <summary>Make <paramref name="node"/> the meter's label: its text names the meter.</summary>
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
    /// <summary>Make <paramref name="node"/> a separator laid out across (the default) or down.</summary>
    public static Node Root(Node node, Orientation orientation = Orientation.Horizontal) =>
        node.Role(Role.Separator).AccessOrientation(orientation);
}

// The text of a value in a range. The default, a whole percentage, comes from a table made once per culture, so a
// value that moves every frame writes no new strings once each percentage has been seen.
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
        // The invariant culture writes "50 %"; with no language to follow, it reads as English does.
        return _percents![whole] ??= culture.Name.Length == 0
            ? whole.ToString(CultureInfo.InvariantCulture) + "%"
            : (whole / 100.0).ToString("P0", culture);
    }
}
