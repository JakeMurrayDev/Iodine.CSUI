using System.Globalization;

using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Linux;

/// <summary>The few marks the controls draw, which are the skin's own: GNOME's icons are not copied here.</summary>
internal static class Glyphs
{
    public static readonly SvgDocument Check = Line("M3.6 8.4 L6.7 11.5 L12.6 4.9");

    /// <summary>A mixed check button's mark: 12 × 4 pixels where it is drawn at 14.</summary>
    public static readonly SvgDocument Mixed = SvgDocument.Parse("""<svg viewBox="0 0 14 14"><rect x="1" y="5" width="12" height="4" rx="2" fill="currentColor"/></svg>""");

    /// <summary>A chosen radio button's mark: 8 pixels across where it is drawn at 14.</summary>
    public static readonly SvgDocument Dot = SvgDocument.Parse("""<svg viewBox="0 0 14 14"><circle cx="7" cy="7" r="4" fill="currentColor"/></svg>""");

    public static readonly SvgDocument Pencil = Line("M2 14 L2 11.5 L11.25 2.25 A1.77 1.77 0 0 1 13.75 4.75 L4.5 14 Z");

    public static readonly SvgDocument Down = Line("M4.2 6.2 L8 10 L11.8 6.2");

    public static readonly SvgDocument Up = Line("M4.2 9.8 L8 6 L11.8 9.8");

    public static readonly SvgDocument Right = Line("M6.2 4.2 L10 8 L6.2 11.8");

    public static readonly SvgDocument Minus = Line("M4 8 L12 8");

    public static readonly SvgDocument Plus = Line("M8 3.5 L8 12.5 M3.5 8 L12.5 8");

    public static readonly SvgDocument Close = Line("M4.6 4.6 L11.4 11.4 M11.4 4.6 L4.6 11.4");

    public static readonly SvgDocument Minimize = Line("M4.5 11 L11.5 11");

    public static readonly SvgDocument Maximize = Line("M4.7 4.7 L11.3 4.7 L11.3 11.3 L4.7 11.3 Z");

    public static readonly SvgDocument Restore = Line("M4.2 6.7 L9.3 6.7 L9.3 11.8 L4.2 11.8 Z M7 4.2 L11.8 4.2 L11.8 9", 1.6f);

    public static readonly SvgDocument Search = SvgDocument.Parse(
        """<svg viewBox="0 0 16 16"><circle cx="7" cy="7" r="4.4" fill="none" stroke="currentColor" stroke-width="2"/><path d="M10.4 10.4 L13.6 13.6" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>""");

    public static readonly SvgDocument Arc = SvgDocument.Parse(
        """<svg viewBox="0 0 32 32"><circle cx="16" cy="16" r="14" fill="none" stroke="currentColor" stroke-opacity="0.15" stroke-width="4"/><path d="M16 2 A14 14 0 0 1 29.86 14.05" fill="none" stroke="currentColor" stroke-width="4" stroke-linecap="round"/></svg>""");

    /// <summary>A popover's arrow, in the upper half of a square whose middle is on the popover's edge.</summary>
    public static readonly SvgDocument Arrow = SvgDocument.Parse("<svg viewBox=\"0 0 24 24\"><path d=\"M0 12.5 L0 12 L12 0 L24 12 L24 12.5 Z\" fill=\"currentColor\"/></svg>");

    public static readonly SvgDocument ArrowEdge = SvgDocument.Parse(
        "<svg viewBox=\"0 0 24 24\"><path d=\"M0 11.5 L11.5 0 L12.5 0 L24 11.5\" fill=\"none\" stroke=\"currentColor\"/></svg>");

    static SvgDocument Line(string path, float width = 2) => SvgDocument.Parse(string.Create(CultureInfo.InvariantCulture,
        $"""<svg viewBox="0 0 16 16"><path d="{path}" fill="none" stroke="currentColor" stroke-width="{width}" stroke-linecap="round" stroke-linejoin="round"/></svg>"""));
}
