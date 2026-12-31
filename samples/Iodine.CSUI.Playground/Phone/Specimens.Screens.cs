using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    /// <summary>What <c>eng/ios/uikit/Screens.m</c> has: rows, bars and sheets.</summary>
    static (string Page, (string Name, Func<Node> Build)[] Items)[] ScreenPages => [.. RowPages, .. BarPages, .. TabPages, .. SheetPages];

    /// <summary>Whether a page's specimens are whole screens, with a status bar over them.</summary>
    public static bool IsScreen(string page) => page is "bar" or "tabs" or "sheet" or "refresh";

    static (string Page, (string Name, Func<Node> Build)[] Items)[] BarPages =>
    [
        ("bar-large", [("bar-large", () => Under(400, 1, Titled(large: true)))]),
        ("bar-large-subtitle", [("bar-large-subtitle", () => Under(400, 1, Titled(large: true) with { Subtitle = static () => "Subtitle" }))]),
        ("bar-large-scrolled", [("bar-large-scrolled", () => Under(400, 1, Titled(large: true), scrolled: 252))]),
        ("bar-inline", [("bar-inline", static () => Under(400, 1, new() { Title = static () => "Title", Trailing = static () => [Ios.BarButton("Edit", Nothing)] }))]),
        ("bar-back", [("bar-back", static () => Under(400, 2, new() { Title = static () => "Title", Trailing = static () => [Ios.BarButton("Add", Nothing, Plus)] }, scrolled: 200))]),
        ("bar-back-large", [("bar-back-large", () => Under(400, 2, Titled(large: true)))]),
        ("bar-groups", [("bar-groups", static () => Under(400, 1, new()
        {
            Title = static () => "Title",
            Subtitle = static () => "Subtitle",
            Leading = static () => [Ios.BarClose("Close", Nothing)],
            Trailing = static () => [Ios.BarGroup(Ios.BarButton("Folder", Nothing, Folder), Ios.BarButton("Favorite", Nothing, Heart), Ios.BarButton("Share", Nothing, Share)), Ios.BarDone("Done", Nothing)],
        }))]),
        ("bar-disabled", [("bar-disabled", static () => Under(400, 1, new()
        {
            Title = static () => "Title",
            Leading = static () => [Ios.BarButton("Edit", Nothing, disabled: static () => true)],
            Trailing = static () => [Ios.BarButton("Favorite", Nothing, Heart, static () => true), Ios.BarDone("Done", Nothing, disabled: static () => true)],
        }))]),
        ("bar-search", [("bar-search", () => Under(874, 1, Titled(large: true) with { Search = new(Signal("")) }))]),
        ("bar-search-stacked", [("bar-search-stacked", () => Under(874, 1, Titled(large: true) with { Search = new(Signal("")) { Stacked = true } }))]),
        ("bar-toolbar", [("bar-toolbar", static () => Under(874, 1, new()
        {
            Title = static () => "Title",
            Toolbar = static () => [Ios.BarGroup(Ios.BarButton("Archive", Nothing, Archive), Ios.BarButton("Move", Nothing, Folder)), Ios.BarSpacer(), Ios.BarButton("Select", Nothing), Ios.BarSpacer(), Ios.BarButton("Compose", Nothing, Compose)],
        }))]),
    ];

    static readonly Action Nothing = static () => { };

    static IosBar Titled(bool large) => new()
    {
        Title = static () => "Title",
        Large = large,
        Trailing = static () => [Ios.BarGroup(Ios.BarButton("More", Nothing, BarEllipsis), Ios.BarButton("Add", Nothing, Plus))],
    };

    static readonly SvgDocument Plus = InBar("M13 4 V22 M4 13 H22");
    static readonly SvgDocument Folder = InBar("M2.5 18.9 V7.1 A2 2 0 0 1 4.5 5.1 H9 L11 7 H21.5 A2 2 0 0 1 23.5 9 V18.9 A2 2 0 0 1 21.5 20.9 H4.5 A2 2 0 0 1 2.5 18.9 Z M2.7 10.8 H23.3");
    static readonly SvgDocument Heart = InBar("M13 21.6 C5.4 16.4 3.4 13.2 3.4 9.8 C3.4 6.8 5.6 4.7 8.2 4.7 C10.3 4.7 12 5.9 13 7.8 C14 5.9 15.7 4.7 17.8 4.7 C20.4 4.7 22.6 6.8 22.6 9.8 C22.6 13.2 20.6 16.4 13 21.6 Z");
    static readonly SvgDocument Share = InBar("M9 10 H6.6 A1.9 1.9 0 0 0 4.7 11.9 V21 A1.9 1.9 0 0 0 6.6 22.9 H19.4 A1.9 1.9 0 0 0 21.3 21 V11.9 A1.9 1.9 0 0 0 19.4 10 H17 M13 16 V2 M9 5.6 L13 1.8 L17 5.6");
    static readonly SvgDocument Archive = InBar("M3 4.6 H23 V9 H3 Z M4.6 9 V20 A1.8 1.8 0 0 0 6.4 21.8 H19.6 A1.8 1.8 0 0 0 21.4 20 V9 M10 13 H16");
    static readonly SvgDocument Compose = InBar("M14 4 H6.4 A3 3 0 0 0 3.4 7 V19.6 A3 3 0 0 0 6.4 22.6 H19 A3 3 0 0 0 22 19.6 V12 M9.6 16.6 L10.4 13.2 L20.8 2.8 A1.6 1.6 0 0 1 23.2 5.2 L12.8 15.6 Z");
    static readonly SvgDocument BarEllipsis = SvgDocument.Parse(
        """<svg viewBox="0 0 26 26"><path d="M5.6 13 h0.01 M13 13 h0.01 M20.4 13 h0.01" fill="none" stroke="currentColor" stroke-width="4" stroke-linecap="round"/></svg>""");

    static SvgDocument InBar(string path) => SvgDocument.Parse(
        $"""<svg viewBox="0 0 26 26"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    /// <summary>The page UIKit's bars were measured over: bands of color, so that what a bar does to them can be read.</summary>
    static Node Bands()
    {
        var bands = Div().H(2400).WFull().FlexNone().Relative();
        for (int i = 0; i < 100; i++)
        {
            bands.Child(Div().Absolute().Left(0).Right(0).Top(i * 24).H(12).Bg(i % 2 == 1 ? IosColors.SystemOrange : static t => t.Text));
        }

        return bands;
    }

    /// <summary>A stack so many screens deep, as high as UIKit's was.</summary>
    static Node Under(float height, int deep, IosBar bar, float scrolled = 0)
    {
        var path = new ScreenPath<int>([.. Enumerable.Range(1, deep)]);
        var stack = new ScreenStack<int>(path, screen => Ios.Page(bar, () =>
        {
            var bands = Bands();
            if (scrolled > 0)
            {
                After(TimeSpan.FromMilliseconds(1), () =>
                {
                    var page = bands.Parent;
                    page.ScrollOffset = new(0, scrolled);
                });
            }

            return bands;
        })) { Title = n => n == deep ? "Title" : "Before" };
        return Div().W(402).H(height).Child(Ios.NavigationStack(stack));
    }
}
