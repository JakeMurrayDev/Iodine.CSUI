using static Iodine.CSUI.UI;

namespace Iodine.CSUI.TideBoard;

/// <summary>One gauge's last hours as a line alone, beside the number it leads to. It fills its own range, so it shows a shape and no amounts.</summary>
public sealed class Trace(Harbour harbour, Func<int> hours, Gauge gauge)
{
    static readonly Point[] s_points = new Point[256];

    readonly bool _mirrored = ReadingDirection.Value == TextDirection.RightToLeft;

    /// <summary>The line.</summary>
    public Node Root() => Canvas(() => (Now: (int)harbour.Minute, Span: hours() * 60, Treatments.Tokens, Themes.Current.Surface), (c, v) => Draw(c, v.Now, v.Span, v.Tokens, v.Surface))
        .WFull().AccessibilityHidden().Set(static t => t.Unit, static (n, unit) => n.H(unit * 9));

    void Draw(Canvas c, int now, int span, BoardTokens tokens, Rgba surface)
    {
        float edge = tokens.DotRoom, width = c.Size.Width - edge * 2, height = c.Size.Height - edge * 2;
        int count = Math.Clamp((int)(width / 2), 2, Math.Min(s_points.Length, span + 1)), first = now - span;
        float low = float.MaxValue, high = float.MinValue;
        for (int i = 0; i < count; i++)
        {
            float read = gauge.Past[Math.Max(gauge.Past.First, first + i * span / (count - 1))];
            (low, high) = (MathF.Min(low, read), MathF.Max(high, read));
            float along = i / (float)(count - 1);
            s_points[i] = new Point(edge + (_mirrored ? 1 - along : along) * width, read);
        }

        for (int i = 0; i < count; i++)
        {
            s_points[i] = s_points[i] with { Y = edge + (high > low ? (high - s_points[i].Y) / (high - low) : 0.5f) * height };
        }

        c.StrokeLine(s_points.AsSpan(0, count), tokens.Stroke, tokens.First);
        c.Dot(s_points[count - 1], tokens.Stroke * 2, tokens.First, surface);
    }
}
