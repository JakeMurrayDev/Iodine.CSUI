using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

using Drawn = Iodine.Headless.CSUI.Components.ContextMenu<string>;

namespace Iodine.CSUI.Phone;

/// <summary>What a long press opens: the system's menu, the app's own drawn one, or a menu on something that can be dragged as well.</summary>
static class MenuPage
{
    static readonly Signal<string> s_last = Signal("Hold a finger on a box, or right-click it");
    static readonly Signal<bool> s_favorite = Signal(true);
    static readonly Signal<string> s_order = Signal("Name");

    public static Node Build() =>
        Div().SizeFull().FlexCol().Gap(16).Px(20).Pb(20).OverflowYScroll().Children(
            Text("Menus").TextSize(28).SemiBold().Heading(),
            Text(static () => s_last.Value).Label("Last"),
            Div().FlexRow().FlexWrap().Gap(16).Children(
                Box("The system's menu", static t => t.Accent).NativeContextMenu(Photo()),
                Box("Menu and drag", static t => t.Success).NativeContextMenu(Photo()).Draggable(static () => "photo").DragOut(static (string s) => DragData.Text(s)),
                OwnMenu(),
                Box("A long press of its own", static t => t.Danger).NativeContextMenu(Photo())
                    .OnLongPress(static _ => { s_last.Value = "The box heard the long press"; return true; })));

    static NativeMenu Photo() => new("Photo",
        Does("Share").Symbol("square.and.arrow.up"),
        NativeMenuItem.Run("Favorite", static () => { s_favorite.Value = !s_favorite.Value; s_last.Value = s_favorite.Value ? "A favorite" : "No favorite"; })
            .Checked(static () => s_favorite.Value).Symbol("heart"),
        Does("Edit").Symbol("slider.horizontal.3").Enabled(static () => false),
        NativeMenuItem.Of(new NativeMenu("Sort by", Order("Name"), Order("Date"), Order("Size"))).Symbol("arrow.up.arrow.down"),
        NativeMenuItem.Separator(),
        Does("Delete").Symbol("trash").Destructive());

    static NativeMenuItem Does(string name) => NativeMenuItem.Run(name, () => s_last.Value = name + " chosen");

    static NativeMenuItem Order(string by) =>
        NativeMenuItem.Run(by, () => { s_order.Value = by; s_last.Value = "Sorted by " + by; }).Checked(() => s_order.Value == by);

    static Node Box(string name, Func<Theme, Rgba> color) =>
        Div().FlexRow().FlexNone().ItemsCenter().JustifyCenter().W(220).H(110).Rounded(16).Bg(color).TextColor(static t => t.TextOnAccent)
            .Label(name).Child(Text(name).SemiBold());

    /// <summary>A box whose menu the app draws, from the headless package.</summary>
    static Node OwnMenu()
    {
        string[] all = ["Copy", "Paste", "Select all"];
        return Drawn.Root(new ListCollection<string, string>(() => all, static s => s, static s => s), () => Div().FlexNone().Children(
            Drawn.Trigger(Box("The app's own menu", static t => t.TextMuted).Focusable()),
            Drawn.Popover(() => Div().W(200).P(6).Rounded(12).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Surface).Children(
                [.. all.Select(static s => Drawn.Item(Div().FlexRow().ItemsCenter().H(40).Px(12).Rounded(8)
                    .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Selection)).Child(Text(s)), s))]))),
            onAction: static (key, _) => s_last.Value = key + " chosen");
    }
}
