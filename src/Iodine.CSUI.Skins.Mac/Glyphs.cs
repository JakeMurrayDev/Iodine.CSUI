using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Mac;

internal static class Glyphs
{
    public static readonly SvgDocument Check = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><path d="M4.2 8.4 L6.9 11.1 L11.9 5.1" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    public static readonly SvgDocument Dash = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><path d="M4.6 8 L11.4 8" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round"/></svg>""");

    public static readonly SvgDocument UpDown = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><path d="M5 6.4 L8 3.6 L11 6.4 M5 9.6 L8 12.4 L11 9.6" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    public static readonly SvgDocument Up = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><path d="M4.8 9.6 L8 6.4 L11.2 9.6" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    public static readonly SvgDocument Spinner = SvgDocument.Parse(Spokes());

    public static readonly SvgDocument Down = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><path d="M4.8 6.4 L8 9.6 L11.2 6.4" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    public static readonly SvgDocument Right = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><path d="M6.4 4.6 L9.8 8 L6.4 11.4" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    public static readonly SvgDocument Search = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><circle cx="7" cy="7" r="4.2" fill="none" stroke="currentColor" stroke-width="1.5"/><path d="M10.2 10.2 L13.2 13.2" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/></svg>""");

    public static readonly SvgDocument Clear = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><circle cx="8" cy="8" r="6.5" fill="currentColor"/><path d="M5.8 5.8 L10.2 10.2 M10.2 5.8 L5.8 10.2" stroke="white" stroke-width="1.4" stroke-linecap="round"/></svg>""");

    static string Spokes()
    {
        var svg = new System.Text.StringBuilder("""<svg viewBox="0 0 32 32">""");
        for (int k = 0; k < 8; k++)
        {
            double a = -k * Math.PI / 4;
            double sin = Math.Sin(a), cos = Math.Cos(a);
            svg.Append(System.Globalization.CultureInfo.InvariantCulture,
                $"""<path d="M{16 + 7 * sin:0.###} {16 - 7 * cos:0.###} L{16 + 13 * sin:0.###} {16 - 13 * cos:0.###}" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-opacity="{1 - k * 0.1:0.##}"/>""");
        }

        return svg.Append("</svg>").ToString();
    }
}
