using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class Welcome
{
    public static Node Build(PlaygroundApp app)
    {
        Node Shortcut(string keys, string what) =>
            Div().Flex().ItemsCenter().Gap(10).Children(Kit.Kbd(keys).FlexNone(), Text(what).TextSm().Flex1().MinW(0));

        Node Card(int page)
        {
            var info = PlaygroundApp.Pages[page];
            return Div().FlexCol().Gap(4).P(14).Rounded(8).Border(1).Cursor(CursorStyle.Pointer)
                .Bg(static t => t.Surface).BorderColor(static t => t.Border)
                .Hover(static s => s.BorderColor(static t => t.Accent))
                .Transition(StyleProps.BorderColor, 120)
                .OnClick(_ => app.Go(page))
                .Children(
                    Text(info.Title).SemiBold(),
                    Text(info.Hint).TextSm().TextColor(static t => t.TextMuted));
        }

        var framework = Kit.Grid(220);
        var components = Kit.Grid(220);
        for (int i = 1; i < PlaygroundApp.Pages.Length; i++)
        {
            (PlaygroundApp.Pages[i].Group == "Framework" ? framework : components).Child(Card(i));
        }

        return Kit.Page("Iodine Playground",
            "Everything Iodine.CSUI and Iodine.Headless.CSUI can do, in one window, to try by hand. Every page is live: " +
            "change a control and the page answers at once. The status bar below shows what each frame cost.",
            Kit.Section("Getting around", null,
                Div().GridCols(2).GapX(32).GapY(10).Children(
                    Shortcut(Kit.Keys("secondary-k"), "Go to any page by name"),
                    Shortcut($"{Kit.Keys("alt-1")} … {Kit.Keys("alt-9")}", "Jump to the first nine pages"),
                    Shortcut($"{Kit.Keys("secondary-[")}  {Kit.Keys("secondary-]")}", "Previous and next page"),
                    Shortcut(Kit.Keys("secondary-shift-l"), "System, light, then dark theme"),
                    Shortcut(Kit.Keys("secondary-alt-i"), "DevTools: the tree, styles and the reactive graph"),
                    Shortcut("F6", "Focus the toasts, when there are some"),
                    Shortcut($"Tab  {Kit.Keys("shift-tab")}", "Move focus; the ring shows only for the keyboard"),
                    Shortcut("Esc", "Close what is open: a menu, a popup, the inspector")),
                Kit.Note("The sidebar is one Tab stop: the arrow keys move through it. The menu bar's View and Go menus " +
                    "do the same as the keys, and show them.")),
            Kit.Section("The framework", "Signals, text, drawing, layout, motion and the services and tools around them.",
                framework),
            Kit.Section("The components", "The headless primitives, a port of Base UI's behaviour, given a look here " +
                "from the theme's tokens. The look is this playground's; the keys, focus and screen-reader roles are the " +
                "library's.", components),
            Kit.Section("Tips", null,
                Kit.Column(
                    Kit.Note("• Run with `dotnet watch run --project samples/Iodine.CSUI.Playground` and save an edit to a " +
                        "page: the window rebuilds in place and stays on the page you were on."),
                    Kit.Note("• Run with IODINE_DEVTOOLS=1 to have DevTools' graph know where every signal was made, from the start."),
                    Kit.Note("• Notifications show only from an app bundle: publish with " +
                        "`dotnet publish samples/Iodine.CSUI.Playground -c Release -r osx-arm64 -p:PublishAot=true -o out/playground` " +
                        "and open out/playground/Iodine Playground.app."))));
    }
}
