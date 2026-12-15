using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor;

public sealed record Berth(int Id, string Name, string Owner, string? Photo);

public sealed class Workspace
{
    public Signal<float> InspectorWidth { get; } = Signal(320f);
    public Signal<string> Note { get; } = Signal("Arrives on the evening tide");
    public SelectionModel<int> Selection { get; } = new(SelectionMode.Single);
    public Node Inspector { get; private set; }
    public Node Grid { get; private set; }
    public Node Field { get; private set; }
    public Node Log { get; private set; }
    public Node Handle { get; private set; }
    public int BreakpointRuns { get; private set; }
    public bool Rebuilds { get; init; }

    readonly IReadOnlyList<Berth> _berths = [.. Enumerable.Range(1, 24).Select(i => new Berth(i, "Berth " + i, "Keeper " + (i % 5), null))];

    public Node Build()
    {
        var list = new SelectableList<int>(new ListCollection<Berth, int>(() => _berths, static b => b.Id, static b => b.Name), Selection);
        var sidebar = list.Root(Div().W(180).FlexNone().OverflowYScroll().PanelBox().Label("Berths"))
            .For(() => _berths, b => list.Row(Div().Flex().ItemsCenter().FlexNone()
                .Set(static t => t.RowHeight, static (n, h) => n.H(h))
                .When(NodeStates.Selected, static s => s.Bg(static t => t.Selection))
                .Child(Text(b.Name).Body()), b.Id));
        return Div().SizeFull().Flex().Bg(static t => t.Background).TextColor(static t => t.Text).Set(static t => t.Unit, static (n, u) => n.P(u * 2).Gap(u * 2)).Children(
            sidebar,
            Div().Flex1().MinW(0).PanelBox().Child(Text("Harbour plan").Heading()),
            MakeHandle(),
            MakeInspector());
    }

    Node MakeHandle()
    {
        float startX = 0, startWidth = 0;
        Handle = Div().W(8).FlexNone().Rounded(4).Cursor(CursorStyle.ResizeEW).Focusable().Role(Role.Slider).Label("Inspector width")
            .Range(() => InspectorWidth.Value, 200, 700)
            .Hover(static s => s.Bg(static t => t.Accent))
            .OnMouseDown(e => (startX, startWidth) = (e.Position.X, InspectorWidth.Peek()))
            .OnMouseMove(e =>
            {
                if (Handle.States().HasFlag(NodeStates.Active))
                {
                    InspectorWidth.Value = Math.Clamp(startWidth + startX - e.Position.X, 200, 700);
                }
            })
            .OnKeyDown(k =>
            {
                float step = k.Key switch { Key.Left => 20, Key.Right => -20, _ => 0 };
                InspectorWidth.Value = Math.Clamp(InspectorWidth.Peek() + step, 200, 700);
                return step != 0;
            });
        return Handle;
    }

    Node MakeInspector()
    {
        var panel = Inspector = Div().FlexNone().PanelBox().Label("Inspector").Role(Role.Region).Bind(() => InspectorWidth.Value, static (n, w) => n.W(w));
        var wide = Memo(() =>
        {
            BreakpointRuns++;
            return panel.BoundsIn(panel).Width >= Tokens.Current.SplitAt;
        });
        if (Rebuilds)
        {
            return panel.Show(() => wide.Value, () => Details(2), () => Details(1));
        }

        return panel.Child(Grid = Details(1).Bind(() => wide.Value ? 2 : 1, static (n, columns) => n.GridCols(columns)));
    }

    Node Details(int columns) => Div().Flex1().MinH(0).Grid().GridCols(columns).Set(static t => t.Unit, static (n, u) => n.Gap(u * 2)).Children(
        Div().FlexCol().Set(static t => t.Unit, static (n, u) => n.Gap(u)).Children(
            Text("Note").Soft(),
            Field = TextArea(Note, rows: 3).WFull().Label("Note").Set(static t => t.Body, static (n, v) => n.TextSize(v))),
        Log = Div().H(160).OverflowYScroll().Children([.. Enumerable.Range(1, 30).Select(i => Text("Entry " + i).Soft().FlexNone())]));
}
