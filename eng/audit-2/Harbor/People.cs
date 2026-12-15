using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor;

public sealed class People
{
    public required Signal<IReadOnlyList<Berth>> Items { get; init; }
    public SelectionModel<int> Selection { get; } = new(SelectionMode.Multiple);
    public Signal<string> Query { get; } = Signal("");
    public Signal<bool> AsGrid { get; } = Signal(false);
    public SelectableList<int>? List { get; private set; }
    public VirtualList<Berth>? Rows { get; private set; }
    public bool BoundAlt { get; init; }

    public Node Build()
    {
        var shown = Memo<IReadOnlyList<Berth>>(() => Query.Value.Length == 0 ? Items.Value : [.. Items.Value.Where(b => b.Name.Contains(Query.Value, StringComparison.OrdinalIgnoreCase))]);
        return Div().SizeFull().FlexCol().Bg(static t => t.Background).TextColor(static t => t.Text).Set(static t => t.Unit, static (n, u) => n.P(u * 3).Gap(u * 2)).Children(
            Div().Flex().ItemsCenter().Set(static t => t.Unit, static (n, u) => n.Gap(u * 2)).Children(
                TextField(Query, "Find a keeper").FieldLook().Flex1().Label("Find a keeper"),
                Recipes.Button("Toggle layout", () => AsGrid.Value = !AsGrid.Peek())),
            Div().Flex1().MinH(0).FlexCol().Show(() => AsGrid.Value, () => Grid(shown), () => Column(shown)));
    }

    SelectableList<int> Select(Memo<IReadOnlyList<Berth>> shown) =>
        List = new(new ListCollection<Berth, int>(() => shown.Value, static b => b.Id, static b => b.Name), Selection);

    Node Column(Memo<IReadOnlyList<Berth>> shown)
    {
        var list = Select(shown);
        Rows = VirtualList<Berth>(() => shown.Value, 56, row => list.Row(Div().Flex().ItemsCenter().Set(static t => (t.RowHeight, t.Unit), static (n, v) => n.H(v.RowHeight).Gap(v.Unit * 2).Px(v.Unit))
            .When(NodeStates.Selected, static s => s.Bg(static t => t.Selection))
            .Children(Picture(() => row.Item), Text(() => row.Item.Name).Body(), Text(() => row.Item.Owner).Soft()), row, static b => b.Id));
        list.Layout = Rows;
        return list.Root(Rows.Node).Flex1().Label("Keepers");
    }

    Node Grid(Memo<IReadOnlyList<Berth>> shown)
    {
        var list = Select(shown);
        Rows = null;
        return list.Root(Div().Flex1().OverflowYScroll().GridColsFill(150).Set(static t => t.Unit, static (n, u) => n.Gap(u * 2))).Label("Keepers")
            .For(() => shown.Value, b => list.Row(Div().PanelBox().ItemsCenter().Border(2)
                .When(NodeStates.Selected, static s => s.BorderColor(static t => t.Accent))
                .Children(Picture(() => b), Text(b.Name).Body(), Text(b.Owner).Soft()), b.Id));
    }

    public Node Picture(Func<Berth> berth)
    {
        var avatar = new Avatar();
        string alt = Untrack(() => berth().Name);
        var image = avatar.Image(Div().Absolute().SizeFull(), () => berth().Photo, BoundAlt ? null : alt);
        return avatar.Root(Div().Relative().FlexNone().OverflowHidden().Set(static t => t.RowHeight, static (n, h) => n.Size(h * 0.7f).Rounded(h * 0.35f)).Bg(static t => t.Selection))
            .Children(image, avatar.Fallback(Div().Absolute().SizeFull().Flex().ItemsCenter().JustifyCenter(), () => Text(() => berth().Name[^1..]).Soft()));
    }
}
