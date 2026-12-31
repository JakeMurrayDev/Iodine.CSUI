using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    static (string Page, (string Name, Func<Node> Build)[] Items)[] SheetPages =>
    [
        ("sheet-low", [("sheet-low", static () => Sheeted(IosDetent.Height(200)))]),
        ("sheet-medium", [("sheet-medium", static () => Sheeted(IosDetent.Medium))]),
        ("sheet-large", [("sheet-large", static () => Sheeted(IosDetent.Large))]),
        ("refresh", [("refresh", static () => Refreshing())]),
    ];

    /// <summary>A page that is loading again and never done, begun by the comparison with Command-R.</summary>
    static Node Refreshing() => Div().W(402).H(500).Child(Ios.Page(new() { Title = static () => "Title", Large = true, Refresh = static () => new TaskCompletionSource().Task }, static () =>
    {
        var content = Bands();
        After(TimeSpan.FromMilliseconds(1), () => content.Parent.Focus());
        return content;
    }));

    /// <summary>A sheet with the three detents that UIKit's was given, at one of them.</summary>
    static Node Sheeted(IosDetent at) => Div().W(402).H(874).Children(
        Ios.Page(new() { Title = static () => "Behind" }, Bands),
        Ios.Sheet(Signal(true), static () => Ios.Page(new()
        {
            Title = static () => "Sheet",
            Leading = static () => [Ios.BarClose("Close", Nothing)],
            Trailing = static () => [Ios.BarDone("Done", Nothing)],
        }, static () => Div()), new() { Detents = [IosDetent.Height(200), IosDetent.Medium, IosDetent.Large], Detent = Signal(at) }));
}
