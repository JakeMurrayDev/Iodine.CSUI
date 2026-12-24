using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Windows;

/// <summary>The few marks the controls draw, in thin lines as those of Windows's icon font, which other systems don't have.</summary>
internal static class Glyphs
{
    public static readonly SvgDocument Check = Line("M2.2 6.4 L4.7 8.9 L9.8 3.4", 1.2f);

    public static readonly SvgDocument Dash = Line("M3 6 L9 6", 1.2f);

    public static readonly SvgDocument Dot = SvgDocument.Parse("""<svg viewBox="0 0 12 12"><circle cx="6" cy="6" r="2.5" fill="currentColor"/></svg>""");

    public static readonly SvgDocument Down = Line("M2 4.2 L6 8.2 L10 4.2");

    public static readonly SvgDocument Up = Line("M2 7.8 L6 3.8 L10 7.8");

    public static readonly SvgDocument Right = Line("M4.2 2 L8.2 6 L4.2 10");

    public static readonly SvgDocument Close = Line("M2.4 2.4 L9.6 9.6 M9.6 2.4 L2.4 9.6");

    public static readonly SvgDocument Menu = Line("M1 2.75 L11 2.75 M1 6 L11 6 M1 9.25 L11 9.25", 0.8f);

    public static readonly SvgDocument Maximize = SvgDocument.Parse(
        """<svg viewBox="0 0 12 12"><rect x="1.5" y="1.5" width="9" height="9" rx="1" fill="none" stroke="currentColor"/></svg>""");

    public static readonly SvgDocument Restore = SvgDocument.Parse(
        """<svg viewBox="0 0 12 12"><rect x="1.5" y="3.5" width="7" height="7" rx="1" fill="none" stroke="currentColor"/><path d="M3.5 1.5 L9.5 1.5 A1 1 0 0 1 10.5 2.5 L10.5 8.5" fill="none" stroke="currentColor" stroke-linecap="round"/></svg>""");

    public static readonly SvgDocument Search = SvgDocument.Parse(
        """<svg viewBox="0 0 12 12"><circle cx="7" cy="5" r="3.6" fill="none" stroke="currentColor"/><path d="M4.4 7.6 L1.2 10.8" stroke="currentColor" stroke-linecap="round"/></svg>""");

    public static readonly SvgDocument Info = Line("M6 5.4 L6 9 M6 3.1 L6 3.2", 1.3f);

    public static readonly SvgDocument Alert = Line("M6 2.8 L6 6.6 M6 8.8 L6 8.9", 1.3f);

    public static readonly SvgDocument Ring = SvgDocument.Parse(
        """<svg viewBox="0 0 32 32"><path d="M16 2 A14 14 0 0 1 28.124 23" fill="none" stroke="currentColor" stroke-width="4" stroke-linecap="round"/></svg>""");

    static SvgDocument Line(string path, float width = 1) => SvgDocument.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"""<svg viewBox="0 0 12 12"><path d="{path}" fill="none" stroke="currentColor" stroke-width="{width}" stroke-linecap="round" stroke-linejoin="round"/></svg>"""));
}
