using Iodine.CSUI;

using Select = Iodine.Headless.CSUI.Components.Select<string>;
using Rows = Iodine.CSUI.Components.VirtualList<string>;
using static Iodine.CSUI.UI;

namespace Audit;

// The application owns the selection, the surfaces, and the shape of the field.
// Only this recipe knows how a delayed list wires its reusable rows to a select.
static class Picker
{
    public static Node Root(IReadOnlyList<string> items, SelectionModel<string> selected, Func<Node> build) =>
        Select.Root(new ListCollection<string, string>(() => items, static s => s, static s => s), build, selected);

    public static Node Trigger(Node button, Node value, Node icon, string? placeholder = null) =>
        Select.Trigger(button.Children(Select.ValueText(value, placeholder), Select.Icon(icon)));

    public static Node VirtualPopup(IReadOnlyList<string> items, Func<Node> surface, Func<Node> row, float height) =>
        Select.Popover(() =>
        {
            var view = Rows.Root(() => items, height, () => Select.Item(
                row().Child(Select.ItemText(Text(static () => Rows.Required.Item))), static (string key) => key));
            Select.Current!.Layout = view;
            return surface().Child(Select.List(view.Node).H(240));
        });

    public static Node Popup(IReadOnlyList<string> items, Func<Node> surface, Func<string, Node> row,
        Func<AnchorPlacement, Length> room) => Select.Popover(() =>
    {
        var picker = Select.Current!;
        return surface().Child(Select.List(Div().FlexCol().OverflowYScroll())
            .MaxH(() => room(picker.Placement))
            .Children([.. items.Select(key => Select.Item(row(key), key))]));
    }, new PositionerOptions { Align = Alignment.Start, SideOffset = 4 });
}
