using System.Globalization;

using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>
/// The few pictures the skin's controls have in them, drawn as strokes in the text's color. Apple's symbols may not be shipped
/// in an app for another system, so these are the skin's own, at the sizes and places UIKit has its symbols in.
/// </summary>
internal static class Glyphs
{
    public static readonly SvgDocument Minus = Stroke("M4.33 10 H15.67", 1.9f);
    public static readonly SvgDocument Plus = Stroke("M10 4.33 V15.67 M4.33 10 H15.67", 1.9f);
    public static readonly SvgDocument Check = Stroke("M3.6 10.9 L7.9 15.6 L16.4 4.6", 2);
    public static readonly SvgDocument Cross = Stroke("M6.4 6.4 L13.6 13.6 M13.6 6.4 L6.4 13.6", 1.7f);
    public static readonly SvgDocument Search = Stroke("M12.4 12.4 L17.2 17.2 M14 8.2 A5.9 5.9 0 1 1 2.2 8.2 A5.9 5.9 0 1 1 14 8.2 Z", 1.8f);
    public static readonly SvgDocument UpDown = Stroke("M5.6 7.6 L10 3.2 L14.4 7.6 M5.6 12.4 L10 16.8 L14.4 12.4", 2);
    public static readonly SvgDocument Down = Stroke("M3.4 6.8 L10 13.4 L16.6 6.8", 2.2f);
    public static readonly SvgDocument Left = Stroke("M13.2 2.8 L6 10 L13.2 17.2", 2.2f);
    public static readonly SvgDocument Right = Stroke("M6.8 2.8 L14 10 L6.8 17.2", 2.2f);
    public static readonly SvgDocument LeftBold = Stroke("M13.5 2.8 L6.2 10 L13.5 17.2", 2.6f);
    public static readonly SvgDocument RightBold = Stroke("M6.5 2.8 L13.8 10 L6.5 17.2", 2.6f);

    /// <summary>The indicator at one of the eight turns, and half a turn on: its darkest spoke is the top one, and the four after it are the faintest.</summary>
    public static readonly SvgDocument Spokes = Spinner([0.85f, 0.275f, 0.275f, 0.275f, 0.275f, 0.418f, 0.562f, 0.707f]);

    public static readonly SvgDocument HalfSpokes = Spinner([0.778f, 0.275f, 0.275f, 0.275f, 0.275f, 0.347f, 0.49f, 0.633f]);

    static SvgDocument Stroke(string path, float width) => SvgDocument.Parse(string.Create(CultureInfo.InvariantCulture,
        $"""<svg viewBox="0 0 20 20"><path d="{path}" fill="none" stroke="currentColor" stroke-width="{width}" stroke-linecap="round" stroke-linejoin="round"/></svg>"""));

    static SvgDocument Spinner(ReadOnlySpan<float> strengths)
    {
        var svg = new System.Text.StringBuilder("""<svg viewBox="0 0 60 60">""");
        for (int k = 0; k < strengths.Length; k++)
        {
            double sin = Math.Sin(k * Math.PI / 4), cos = Math.Cos(k * Math.PI / 4);
            svg.Append(CultureInfo.InvariantCulture,
                $"""<path d="M{30 + 14 * sin:0.###} {30 - 14 * cos:0.###} L{30 + 26 * sin:0.###} {30 - 26 * cos:0.###}" stroke="currentColor" stroke-width="8" stroke-linecap="round" stroke-opacity="{strengths[k]:0.###}"/>""");
        }

        return SvgDocument.Parse(svg.Append("</svg>").ToString());
    }
}
