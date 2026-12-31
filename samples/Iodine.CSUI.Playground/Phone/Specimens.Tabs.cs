using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    static (string Page, (string Name, Func<Node> Build)[] Items)[] TabPages =>
    [
        ("tabs-three", [("tabs-three", static () => Tabbed(3))]),
        ("tabs-five", [("tabs-five", static () => Tabbed(5))]),
        ("tabs-search", [("tabs-search", static () => Tabbed(3, search: true))]),
        ("tabs-searching", [("tabs-searching", static () => Tabbed(3, search: true, chosen: 3))]),
    ];

    static Node Tabbed(int count, bool search = false, int chosen = 0) => Div().W(402).H(874).Child(Ios.Tabs(new(Signal(chosen), [.. s_tabs[..count]])
    {
        Search = search ? new(Signal(""), static () => Ios.Page(new() { Title = static () => "Search" }, Bands)) : null,
    }));

    static readonly IosTab[] s_tabs =
    [
        Tab("Library", InBar("M3.4 4.6 H7.4 V21.6 H3.4 Z M7.4 7 H11.6 V21.6 H7.4 Z M13.4 7.6 L17.3 6.6 L21.4 21 L17.5 22 Z"),
            Filled("M1 3.6 H5.6 A0.7 0.7 0 0 1 6.3 4.3 V21.7 A0.7 0.7 0 0 1 5.6 22.4 H1.7 A0.7 0.7 0 0 1 1 21.7 Z M7.8 5.8 H12.8 A0.7 0.7 0 0 1 13.5 6.5 V21.7 A0.7 0.7 0 0 1 12.8 22.4 H8.5 A0.7 0.7 0 0 1 7.8 21.7 Z M14.7 7 L18.9 5.9 A0.7 0.7 0 0 1 19.7 6.4 L24.2 20.6 A0.7 0.7 0 0 1 23.7 21.5 L20.3 22.4 A0.7 0.7 0 0 1 19.4 21.9 Z")),
        Tab("Browse", InBar("M4.6 5 H11 V11.4 H4.6 Z M15 5 H21.4 V11.4 H15 Z M4.6 15.4 H11 V21.8 H4.6 Z M15 15.4 H21.4 V21.8 H15 Z"),
            Filled("M5.4 4 H10.2 A1.6 1.6 0 0 1 11.8 5.6 V10.4 A1.6 1.6 0 0 1 10.2 12 H5.4 A1.6 1.6 0 0 1 3.8 10.4 V5.6 A1.6 1.6 0 0 1 5.4 4 Z M15.8 4 H20.6 A1.6 1.6 0 0 1 22.2 5.6 V10.4 A1.6 1.6 0 0 1 20.6 12 H15.8 A1.6 1.6 0 0 1 14.2 10.4 V5.6 A1.6 1.6 0 0 1 15.8 4 Z M5.4 14.4 H10.2 A1.6 1.6 0 0 1 11.8 16 V20.8 A1.6 1.6 0 0 1 10.2 22.4 H5.4 A1.6 1.6 0 0 1 3.8 20.8 V16 A1.6 1.6 0 0 1 5.4 14.4 Z M15.8 14.4 H20.6 A1.6 1.6 0 0 1 22.2 16 V20.8 A1.6 1.6 0 0 1 20.6 22.4 H15.8 A1.6 1.6 0 0 1 14.2 20.8 V16 A1.6 1.6 0 0 1 15.8 14.4 Z"))
            with { Badge = static () => "3" },
        Tab("Radio", InBar("M9 9.2 A5.6 5.6 0 0 0 9 16.8 M17 9.2 A5.6 5.6 0 0 1 17 16.8 M5.4 5.8 A10.4 10.4 0 0 0 5.4 20.2 M20.6 5.8 A10.4 10.4 0 0 1 20.6 20.2 M13 13 h0.01")),
        Tab("Shared", InBar("M12.4 9.4 A3.4 3.4 0 1 1 5.6 9.4 A3.4 3.4 0 1 1 12.4 9.4 Z M2.6 20.6 C2.6 17 5.4 15.2 9 15.2 C12.6 15.2 15.4 17 15.4 20.6 Z M16 6.6 A3 3 0 1 1 17 12.2 M18 15 C21.2 15 23.6 16.8 23.6 20.6 H18.4")),
        Tab("Profile", InBar("M23 13 A10 10 0 1 1 3 13 A10 10 0 1 1 23 13 Z M16.4 10.6 A3.4 3.4 0 1 1 9.6 10.6 A3.4 3.4 0 1 1 16.4 10.6 Z M6.2 19.8 C7.6 17.6 10 16.6 13 16.6 C16 16.6 18.4 17.6 19.8 19.8")),
    ];

    static IosTab Tab(string title, SvgDocument icon, SvgDocument? chosen = null) =>
        new(() => title, icon, () => Ios.Page(new() { Title = () => title, Large = true }, Bands)) { ChosenIcon = chosen };

    static SvgDocument Filled(string path) => SvgDocument.Parse($"""<svg viewBox="0 0 26 26"><path d="{path}" fill="currentColor"/></svg>""");
}
