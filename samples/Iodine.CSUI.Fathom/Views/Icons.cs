namespace Iodine.CSUI.Fathom;

/// <summary>The icons, drawn on a 16 by 16 grid in the color of the text around them.</summary>
static class Icons
{
    public static readonly SvgDocument Changes = Stroke("M9.2 2.5 H4.5 A1 1 0 0 0 3.5 3.5 V12.5 A1 1 0 0 0 4.5 13.5 H11.5 A1 1 0 0 0 12.5 12.5 V8 M7 9.4 L7.2 7.6 L12 2.8 L13.4 4.2 L8.7 9 Z");
    public static readonly SvgDocument History = Stroke("M8 4.6 V8 L10.4 9.4 M2.6 8 A5.4 5.4 0 1 0 4.4 4 M4.6 1.9 L4.2 4.3 L6.6 4.6");
    public static readonly SvgDocument Branch = Stroke("M5 5.8 V10.2 M5 9 C5 7.4 11 9 11 5.8 M6.6 4.2 A1.6 1.6 0 1 1 3.4 4.2 A1.6 1.6 0 1 1 6.6 4.2 Z M12.6 4.2 A1.6 1.6 0 1 1 9.4 4.2 A1.6 1.6 0 1 1 12.6 4.2 Z M6.6 11.8 A1.6 1.6 0 1 1 3.4 11.8 A1.6 1.6 0 1 1 6.6 11.8 Z");
    public static readonly SvgDocument Remote = Stroke("M4.8 12 A2.6 2.6 0 0 1 4.4 6.9 A3.7 3.7 0 0 1 11.5 6.4 A2.9 2.9 0 0 1 11.4 12 Z");
    public static readonly SvgDocument Tag = Stroke("M2.8 3.8 A1 1 0 0 1 3.8 2.8 H7.6 L13.2 8.4 L8.4 13.2 L2.8 7.6 Z M5.4 5.4 H5.5");
    public static readonly SvgDocument Folder = Stroke("M2.5 4.5 A1 1 0 0 1 3.5 3.5 H6.2 L7.6 5 H12.5 A1 1 0 0 1 13.5 6 V11.5 A1 1 0 0 1 12.5 12.5 H3.5 A1 1 0 0 1 2.5 11.5 Z");
    public static readonly SvgDocument Refresh = Stroke("M13 8 A5 5 0 1 1 11.3 4.2 M11.6 1.9 L11.6 4.5 L9 4.5");
    public static readonly SvgDocument Finder = Stroke("M6 10 L12.5 3.5 M8.5 3.5 H12.5 V7.5 M10.5 9.8 V12 A1 1 0 0 1 9.5 13 H4 A1 1 0 0 1 3 12 V6.5 A1 1 0 0 1 4 5.5 H6.2");

    static SvgDocument Stroke(string path) => SvgDocument.Parse(
        $"""<svg viewBox="0 0 16 16"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linecap="round" stroke-linejoin="round"/></svg>""");
}
