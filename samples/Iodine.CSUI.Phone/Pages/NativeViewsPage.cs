using CoreGraphics;

using CoreLocation;

using MapKit;

using UIKit;

using WebKit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>
/// Views of UIKit's own in the screen: a map, a web view, a switch and a field that scroll with the rest, with things of ours
/// over them and beside them. The page has continuous corners, so UIKit rounds its views as the framework rounds its boxes.
/// </summary>
static class NativeViewsPage
{
    static readonly Signal<bool> s_faded = Signal(false), s_turned = Signal(false), s_there = Signal(true), s_covered = Signal(true);
    static readonly Signal<int> s_taps = Signal(0);
    static readonly Signal<string> s_ours = Signal("");

    public static Node Build() =>
        Div().SizeFull().Relative().CornerCurve(CornerCurve.Continuous).Children(
            Div().SizeFull().OverflowYScroll().FlexCol().Gap(16).Px(20).Pt(72).Pb(40).Children(
                Text("Native views").TextSize(32).SemiBold().Heading(),
                Div().FlexRow().FlexWrap().FlexNone().Gap(8).Children(
                    Toggle("Fade", s_faded), Toggle("Turn", s_turned), Toggle("Show the map", s_there), Toggle("Badge", s_covered)),
                Div().FlexCol().FlexNone().Relative().Child(
                    Div().FlexCol().Show(static () => s_there.Value, Map)),
                Div().FlexRow().ItemsCenter().FlexNone().Gap(12).Children(
                    TextField(s_ours, "A field of ours").Flex1().H(40).Px(10).Rounded(8).Border(1).BorderColor(static t => t.Border).Label("Our field"),
                    NativeView(new UITextField { Placeholder = "One of UIKit's", BorderStyle = UITextBorderStyle.RoundedRect }.Handle).Flex1().H(40).Label("UIKit's field"),
                    Div().W(56).H(40).FlexNone().Rounded(8).FlexRow().ItemsCenter().JustifyCenter().Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
                        .Label("Paste text").Child(Text("Paste")).PasteButton(static item => s_ours.Value = item.GetString() ?? "", new() { Label = PasteButtonLabel.Icon })),
                Div().FlexRow().ItemsCenter().FlexNone().Gap(12).Children(
                    Text("A switch, in the size it asks for"), NativeView(new UISwitch { On = true }.Handle).Label("Switch")),
                Text("A web view, which scrolls by itself").SemiBold(),
                NativeView(Web()).H(220).Rounded(20).FlexNone().Label("Web view"),
                Text("The same corners, drawn by us and by UIKit").SemiBold(),
                Div().FlexRow().FlexNone().Gap(12).Children(
                    Div().Flex1().H(100).Rounded(36).Bg(Rgba.Hex(0x2563EB)),
                    NativeView(new UIView { BackgroundColor = UIColor.FromRGB(0x25, 0x63, 0xEB) }.Handle).Flex1().H(100).Rounded(36).Label("Plain view")),
                Div().FlexCol().FlexNone().Children(
                    [.. Enumerable.Range(1, 40).Select(static i => Div().Py(12).FlexNone().BorderT(1).BorderColor(static t => t.Border).Child(Text("Row " + i)))])),
            Div().Absolute().Top(12).Left(20).Right(20).H(48).Px(20).Rounded(24).FlexRow().ItemsCenter().JustifyBetween().Glass().Children(
                Text("A bar of glass").SemiBold(),
                Text(static t => t.Append("Tapped ").Append(s_taps.Value)).TabularNums()));

    static Node Map()
    {
        var map = new MKMapView(new CGRect(0, 0, 320, 260));
        map.SetRegion(MKCoordinateRegion.FromDistance(new CLLocationCoordinate2D(50.1503, -5.0697), 6000, 6000), false);
        return Div().Relative().FlexNone().H(260).Children(
            NativeView(map.Handle).SizeFull().Rounded(28).Label("Map")
                .Opacity(static () => s_faded.Value ? 0.4f : 1).Transform(static () => Transform.Rotate(s_turned.Value ? 8 : 0)),
            Div().Absolute().Left(16).Bottom(16).Show(static () => s_covered.Value, static () =>
                Div().Role(Role.Button).Focusable().H(44).Px(18).Rounded(22).FlexRow().ItemsCenter().Glass(Glass.Regular with { Interactive = true })
                    .OnClick(static _ => s_taps.Value++).Child(Text("Over the map").SemiBold())));
    }

    static nint Web()
    {
        const string Page = """
            <meta name="viewport" content="width=device-width">
            <body style="font: 17px -apple-system; margin: 16px; background: #fdf6e3; color: #333">
            <h2>Falmouth</h2><p>Written in HTML, laid out by WebKit.</p>
            <p><input placeholder="Type here"></p>
            <p>The third deepest natural harbour in the world.</p><p>Carrick Roads</p><p>Pendennis</p><p>St Mawes</p><p>Flushing</p><p>Mylor</p>
            """;
        var web = new WKWebView(new CGRect(0, 0, 320, 220), new WKWebViewConfiguration());
        web.LoadHtmlString(Page, null!);
        return web.Handle;
    }

    static Node Toggle(string name, Signal<bool> on) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(36).Px(14).Rounded(18).Border(1).BorderColor(static t => t.Border)
            .Bg(t => on.Value ? t.Accent : t.Background).TextColor(t => on.Value ? t.TextOnAccent : t.Text)
            .OnClick(_ => on.Value = !on.Value).Child(Text(name).SemiBold());
}
