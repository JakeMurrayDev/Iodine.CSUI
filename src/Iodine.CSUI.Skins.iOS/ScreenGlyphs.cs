using System.Globalization;

using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>The pictures in rows and bars, the skin's own as those in its controls are, at the sizes UIKit has its symbols in.</summary>
internal static class ScreenGlyphs
{
    public static readonly SvgDocument Forward = Stroke("M7.6 2.9 L14.7 10 L7.6 17.1", 2.8f);
    public static readonly SvgDocument Back = Stroke("M13.2 1.6 L4.8 10 L13.2 18.4", 2.1f);
    public static readonly SvgDocument Check = Stroke("M2.3 10.5 L8.1 17.3 L17.7 2.7", 2.6f);
    public static readonly SvgDocument Minus = Stroke("M5.4 10 H14.6", 2);
    public static readonly SvgDocument Lines = Stroke("M2.5 6.5 H17.5 M2.5 10 H17.5 M2.5 13.5 H17.5", 1.05f);
    public static readonly SvgDocument Search = Stroke("M12.6 12.6 L18 18 M14.6 8.2 A6.4 6.4 0 1 1 1.8 8.2 A6.4 6.4 0 1 1 14.6 8.2 Z", 1.8f);
    public static readonly SvgDocument Cross = Stroke("M3.4 3.4 L16.6 16.6 M16.6 3.4 L3.4 16.6", 1.9f);
    public static readonly SvgDocument Sidebar = Stroke("M3.6 3 H16.4 A2.4 2.4 0 0 1 18.8 5.4 V14.6 A2.4 2.4 0 0 1 16.4 17 H3.6 A2.4 2.4 0 0 1 1.2 14.6 V5.4 A2.4 2.4 0 0 1 3.6 3 Z M7.4 3 V17", 1.5f);

    public static readonly SvgDocument Info = SvgDocument.Parse("""
        <svg viewBox="0 0 20 20"><circle cx="10" cy="10" r="9.25" fill="none" stroke="currentColor" stroke-width="1.45"/>
        <circle cx="9.9" cy="5.3" r="1.3" fill="currentColor"/>
        <path d="M8 8.9 H10.3 V14.6 M7.8 14.6 H12.6" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>
        """);

    static SvgDocument Stroke(string path, float width) => SvgDocument.Parse(string.Create(CultureInfo.InvariantCulture,
        $"""<svg viewBox="0 0 20 20"><path d="{path}" fill="none" stroke="currentColor" stroke-width="{width}" stroke-linecap="round" stroke-linejoin="round"/></svg>"""));
}
