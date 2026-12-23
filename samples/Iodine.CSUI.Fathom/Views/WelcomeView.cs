using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>What shows while no repository is open: a button to choose one, and those opened last.</summary>
static class WelcomeView
{
    public static Node Build(Recent recent, Signal<string?> problem, Action<string> open, Action choose)
    {
        var folders = new ListCollection<string, string>(() => recent.Folders, static f => f, static f => f);
        var list = Mac.List(folders, static f => Div().Flex1().MinW(0).FlexCol().Py(4).Children(
            Look.Line(() => Path.GetFileName(f)).SemiBold(),
            Look.Line(() => Recent.Short(f)).TextSize(11).Opacity(0.7f)), label: "Recent repositories", onAction: open, rowHeight: 42);
        return Mac.Root(Div().SizeFull().FlexCol().ItemsCenter().WindowDrag().Pt(46).Px(30).Pb(24).Gap(10)).Children(
            Text("Fathom").TextSize(26).Bold(),
            Text("Open a folder with a Git repository, or drop one here").TextColor(static t => t.TextMuted),
            Mac.Button("Open Repository…", MacButtonRole.Default).OnClick(_ => choose()),
            Text(() => problem.Value ?? "").TextColor(static t => t.Danger).TextCenter().Hidden(() => problem.Value is null),
            list.WFull().Flex1().MinH(0).H(Length.Auto).Hidden(() => recent.Folders.Count == 0));
    }
}
