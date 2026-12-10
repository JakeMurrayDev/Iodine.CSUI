using Iodine;
using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Docs.Overview;

#region hero-row
public sealed class Row(int id, string label)
{
    public readonly int Id = id;                              // never changes
    public readonly Signal<string> Label = new(label);        // changes in place
}
#endregion

static class Hero
{
    static readonly Rgba RowHover = Rgba.Hex(0x232731), Selected = Rgba.Hex(0x23395C), Muted = Rgba.Hex(0x8A90A0);

    #region hero
    static Node Table(Signal<IReadOnlyList<Row>> rows)
    {
        var selected = Signal(-1);
        var isSelected = new Selector<int>(selected);

        Node RowView(Row row) =>
            Div().Flex().ItemsCenter().H(28).Px(16).HoverBg(RowHover)
                .Bg(() => isSelected.IsSelected(row.Id) ? Selected : Rgba.Transparent)
                .OnClick(_ => selected.Value = row.Id)
                .Child(Div().W(72).TextColor(Muted).Child(Text(row.Id)))   // an int, formatted in place
                .Child(Div().Flex1().Child(Text(row.Label)));              // a signal, bound directly

        return Div().Flex1().FlexCol().OverflowYScroll().For(rows, RowView);
    }
    #endregion

    public static Node Build(Signal<IReadOnlyList<Row>> rows) => Table(rows);
}
