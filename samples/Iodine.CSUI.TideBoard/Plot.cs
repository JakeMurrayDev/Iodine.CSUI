using static Iodine.CSUI.UI;

namespace Iodine.CSUI.TideBoard;

/// <summary>The numbers up the side of a plot.</summary>
/// <param name="From">The number at its foot.</param>
/// <param name="To">The number at its top.</param>
/// <param name="Step">How far apart those between are.</param>
public readonly record struct Scale(float From, float To, float Step);

/// <summary>One gauge, or two that measure alike, over the last hours. Its first gauge's limits are drawn across it.</summary>
/// <remarks>It draws again whenever time passes, which is ten times a second, and makes nothing as it does.</remarks>
public sealed class Plot
{
    const int Times = 8;

    static readonly Point[] s_points = new Point[2048];

    readonly Harbour _harbour;
    readonly Func<int> _hours;
    readonly Gauge[] _gauges;
    readonly Scale _scale;
    readonly Signal<float> _at = Signal(-1f);
    readonly bool _mirrored = ReadingDirection.Value == TextDirection.RightToLeft;
    readonly Memo<float> _width;
    readonly Node _field = Div();
    readonly Memo<double> _now;

    /// <summary>Make a plot of one gauge or two.</summary>
    /// <param name="harbour">The harbour, for the time.</param>
    /// <param name="hours">How many hours it goes back.</param>
    /// <param name="scale">The numbers up its side.</param>
    /// <param name="gauges">The gauges.</param>
    public Plot(Harbour harbour, Func<int> hours, Scale scale, params Gauge[] gauges)
    {
        (_harbour, _hours, _scale, _gauges) = (harbour, hours, scale, gauges);
        _width = Memo(() => _field.BoundsIn().Width);
        _now = Memo(() => Preferences.ReduceMotion ? Math.Floor(harbour.Minute) : harbour.Minute);
    }

    /// <summary>What the pointer or the arrow keys are at, as a part of the plot's width. Less than 0 for nothing.</summary>
    public float At => _at.Value;

    /// <summary>Point at a part of the plot's width, or at nothing with less than 0.</summary>
    public void Point(float part) => _at.Value = part;

    /// <summary>The minute pointed at.</summary>
    public int Minute => Math.Clamp((int)Math.Round(Start + _at.Value * Span), _gauges[0].Past.First, _gauges[0].Past.Next - 1);

    double Span => _hours() * 60;

    double Start => _now.Value - Span;

    /// <summary>The plot, with its numbers, its times and what is pointed at.</summary>
    public Node Root() => Div().FlexCol().MinW(0).Children(
        Div().FlexRow().Set(static t => t.Plot, static (n, height) => n.H(height)).Children(
            Numbers(),
            _field.Flex1().MinW(0).Relative().Focusable().Cursor(CursorStyle.Crosshair)
                .Role(Role.Slider).Label(() => $"{string.Join(" and ", _gauges.Select(static g => g.Name))}, last {_hours()} hours")
                .Range(() => At < 0 ? 1 : At, 0, 1).AccessValue(Spoken)
                .OnMouseMove(e => _at.Value = Part(e.LocalPosition.X))
                .OnHover(over => _at.Value = over ? _at.Peek() : -1)
                .OnMouseUp(e => _at.Value = e.Pointer == PointerKind.Touch ? -1 : _at.Peek())
                .OnKeyDown(Step)
                .Children(
                    Canvas(() => new View(_now.Value, Span, At, Themes.Current, Treatments.Tokens), Draw).Absolute().AccessibilityHidden()
                        .Set(static t => t.DotRoom, static (n, room) => n.Start(-room).End(-room).Top(-room).Bottom(-room)),
                    Named(),
                    Pointed())),
        TimesBelow());

    float Part(float x) => _width.Peek() is > 0 and var width ? Math.Clamp(_mirrored ? 1 - x / width : x / width, 0, 1) : -1;

    bool Step(KeyDownEvent k)
    {
        float at = _at.Peek() < 0 ? 1 : _at.Peek(), step = k.Modifiers == Modifiers.Shift ? 0.1f : 1 / 60f;
        float? to = k.Key switch
        {
            Key.Left => at + (_mirrored ? step : -step),
            Key.Right => at + (_mirrored ? -step : step),
            Key.Home => 0,
            Key.End => 1,
            Key.Escape when _at.Peek() >= 0 => -1,
            _ => null,
        };
        if (to is { } next)
        {
            _at.Value = next == -1 ? -1 : Math.Clamp(next, 0, 1);
        }

        return to is not null;
    }

    void Spoken(TextBuilder t)
    {
        bool now = At < 0;
        int minute = now ? _gauges[0].Past.Next - 1 : Minute;
        _ = now ? t.Append("Now") : t.Append(Harbour.At(minute), "HH:mm");
        foreach (var gauge in _gauges)
        {
            t.Append(", ").Append(gauge.Name).Append(' ').Append(gauge.Past[minute], gauge.Format).Append(' ').Append(gauge.Unit);
        }
    }

    Node Numbers()
    {
        var all = Div().FlexNone().Relative().AccessibilityHidden().Set(static t => Preferences.TextSizeOf(t.Small), static (n, size) => n.W(size * 2.2f));
        int count = (int)MathF.Round((_scale.To - _scale.From) / _scale.Step);
        return all.Children([.. Enumerable.Range(0, count + 1).Select(i => Div().Absolute().Start(0).End(0).H(0).FlexRow().ItemsCenter()
            .Set(static t => t.Plot, (n, height) => n.Top(height * (1 - i / (float)count)))
            .Child(Text($"{_scale.From + i * _scale.Step:0.#}").Soft().TabularNums().NoWrap()))]);
    }

    /// <summary>What each limit drawn across the plot is, above its line.</summary>
    Node Named() => Div().Absolute().Top(0).Start(0).End(0).PointerPassThrough().AccessibilityHidden().Children([.. _gauges[0].Limits.Select(limit => Div().Absolute().Start(0)
        .Set(static t => (t.Plot, Small: Preferences.TextSizeOf(t.Small)), (n, t) => n.MaxW(Length.Full).Top(t.Plot * Down(limit.At) + (limit.Below ? 2 : -t.Small * 1.3f - 2)))
        .Child(Text($"{limit.Name}, {limit.At:0.#} {_gauges[0].Unit}").Soft().LineClamp(1).Px(4).Rounded(4).Bg(static t => t.Surface.WithAlpha(0.8f))))]);

    /// <summary>How far down the plot a value is, from 0 at its top to 1.</summary>
    float Down(float value) => 1 - (value - _scale.From) / (_scale.To - _scale.From);

    /// <summary>The whole hours or quarters below the plot, which pass with the time.</summary>
    Node TimesBelow() => Div().FlexRow().Children(
        Div().FlexNone().Set(static t => Preferences.TextSizeOf(t.Small), static (n, size) => n.W(size * 2.2f)),
        Div().Flex1().MinW(0).Relative().AccessibilityHidden().Set(static t => Preferences.TextSizeOf(t.Small), static (n, size) => n.H(size * 1.8f))
            .Children([.. Enumerable.Range(0, Times).Select(i => Div().Absolute().Top(4).W(0).FlexRow().JustifyCenter()
                .Hidden(() => Place(i) is var x && (x < 24 * Preferences.TextScale || x > _width.Value - 24 * Preferences.TextScale))
                .Bind(() => Place(i), static (n, x) => n.Start(x))
                .Child(Text(t => t.Append($"{Harbour.At(Round(i)):HH:mm}")).Soft().TabularNums().NoWrap()))]));

    /// <summary>The minutes between the times written below.</summary>
    int Every => _hours() switch { 1 => 15, <= 6 => 60, _ => 240 };

    /// <summary>The minute, whole on the clock, that a time below stands at.</summary>
    double Round(int i)
    {
        int every = Every, clock = Harbour.Opened.Hour * 60 + Harbour.Opened.Minute;
        return (Math.Floor((Start + clock) / every) + 1 + i) * every - clock;
    }

    float Place(int i) => (float)((Round(i) - Start) / Span) * _width.Value;

    /// <summary>What was read at the time pointed at, beside it.</summary>
    Node Pointed() => Div().Absolute().Top(0).FlexCol().Border().ShadowLg().PointerPassThrough().AccessibilityHidden().Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong)
        .Hidden(() => At < 0)
        .Bind(() => (At, _width.Value, Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) =>
        {
            _ = t.At <= 0.5f ? n.Start(t.At * t.Value + t.Unit * 3).End(float.NaN) : n.Start(float.NaN).End((1 - t.At) * t.Value + t.Unit * 3);
            n.Px(t.Unit * 2).Py(t.Unit).Rounded(t.RadiusMd);
        })
        .Children(
        [
            Text(t => t.Append($"{Harbour.At(Minute):HH:mm}")).Soft().TabularNums().NoWrap(),
            .. _gauges.Select((g, i) => Div().FlexRow().ItemsCenter().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                Swatch(i),
                Text(t => t.Append(g.Past[Minute], g.Format).Append(' ').Append(g.Unit)).SemiBold().TabularNums().NoWrap(),
                Text(g.Name).Soft())),
        ]);

    /// <summary>A short piece of a line, beside its name.</summary>
    public static Node Swatch(int i) => Div().FlexNone().Set(t => (t.Stroke, Ink: i == 0 ? t.First : t.Second), static (n, t) => n.W(t.Stroke * 6).H(t.Stroke).Rounded(t.Stroke).Bg(t.Ink));

    readonly record struct View(double Now, double Span, float At, Theme Theme, BoardTokens Tokens);

    void Draw(Canvas c, View v)
    {
        float room = v.Tokens.DotRoom, width = c.Size.Width - 2 * room, height = c.Size.Height - 2 * room;
        double start = v.Now - v.Span;
        for (float number = _scale.From; number <= _scale.To; number += _scale.Step)
        {
            c.FillRect(new Bounds(room, MathF.Round(Y(number)), width, 1), number == _scale.From ? v.Theme.BorderStrong : v.Tokens.Grid);
        }

        if (v.At >= 0)
        {
            c.FillRect(new Bounds(X(v.Now - v.Span * (1 - v.At)) - 0.5f, room, 1, height), v.Theme.BorderStrong);
        }

        for (int i = _gauges.Length - 1; i >= 0; i--)
        {
            var gauge = _gauges[i];
            var ink = i == 0 ? v.Tokens.First : v.Tokens.Second;
            var points = Points(gauge);
            if (_gauges.Length == 1)
            {
                c.FillArea(points, room + height, ink.WithAlpha(0.1f));
            }

            for (int l = 0; i == 0 && l < gauge.Limits.Count; l++)
            {
                for (float x = 0; x < width; x += 10)
                {
                    c.FillRect(new Bounds(room + x, Y(gauge.Limits[l].At) - 0.75f, Math.Min(6, width - x), 1.5f), v.Theme.TextMuted);
                }
            }

            c.StrokeLine(points, v.Tokens.Stroke, ink);
            Dot(points[^1], ink);
            if (v.At >= 0)
            {
                int minute = Math.Clamp((int)Math.Round(start + v.At * v.Span), gauge.Past.First, gauge.Past.Next - 1);
                Dot(new Point(X(minute), Y(gauge.Past[minute])), ink);
            }
        }

        float X(double minute) => (float)((minute - start) / v.Span) is var part && _mirrored ? room + (1 - part) * width : room + part * width;

        float Y(float value) => room + height * Down(value);

        void Dot(Point at, Rgba ink) => c.Dot(at, v.Tokens.Stroke * 2, ink, v.Theme.Surface);

        ReadOnlySpan<Point> Points(Gauge gauge)
        {
            int step = Math.Max(1, (int)Math.Ceiling(v.Span / Math.Min(width / 2, s_points.Length - 2))), n = 0;
            for (int minute = Math.Max(gauge.Past.First, (int)Math.Floor(start / step) * step); minute < gauge.Past.Next; minute += step)
            {
                s_points[n++] = new Point(X(minute), Y(gauge.Past[minute]));
            }

            s_points[n++] = new Point(X(v.Now), Y(gauge.Now));
            return s_points.AsSpan(0, n);
        }
    }
}
