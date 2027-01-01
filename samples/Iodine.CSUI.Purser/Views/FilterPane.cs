using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>What narrows the ledger. It scrolls where the window is short, and what its buttons open follows them.</summary>
sealed class FilterPane(Filter filter)
{
    public const string TagsContext = "tags";

    static readonly NumberFormat s_dollars = new() { Style = NumberStyle.Currency, Currency = "$", MaximumFractionDigits = 2, MinimumFractionDigits = 0 };

    /// <param name="search">The search box, for a shortcut to go to.</param>
    public Node Build(out Node search)
    {
        search = Win.SearchBox(filter.Search, "Search transactions").WFull();
        return Look.Wide(Div(), 232, 320).OverflowYScroll().BorderR(1).BorderColor(static t => t.Border).Role(Role.Region).Label("Filters").Child(
            Div().FlexCol().Gap(18).P(16).Children(
                search,
                Named("Dates", DateFields.Range(filter)),
                Win.RadioButtons(filter.Flow, [(Flow.Both, "In and out"), (Flow.In, "Money in"), (Flow.Out, "Money out")], header: "Show"),
                Win.CheckBox("No category", filter.OnlyUncategorised),
                Named("Tags", Tags()),
                Win.NumberBox(filter.AtLeast, min: 0, step: 10, format: s_dollars, header: "At least").WFull(),
                Win.NumberBox(filter.AtMost, min: 0, step: 10, format: s_dollars, header: "At most").WFull(),
                Win.Button("Clear the filters", disabled: () => filter.IsEmpty).OnClick(_ => filter.Clear())));
    }

    static Node Named(string title, Node control) => Div().FlexCol().Gap(8).Role(Role.Group).Label(title).Children(Text(title), control);

    Node Tags()
    {
        var open = Signal(false);
        var tags = new ListCollection<string, string>(static () => Categories.Tags, static t => t, static t => t);
        var button = Win.Button(Div().FlexRow().ItemsCenter().Gap(8).Flex1().Children(
            Text(Says).NoWrap().Truncate().Flex1(), Look.Icon(Look.Down, 10)), WinButtonStyle.Standard, null).WFull();
        return Win.Flyout(button, () => Div().W(220).FlexCol().Gap(8).KeyContext(TagsContext).OnAction<Leave>(_ => open.Value = false).Children(
            Win.TextBlock("With any of these tags", WinTextStyle.BodyStrong),
            Win.ListView(tags, tag => Div().FlexRow().ItemsCenter().Gap(10).Children(
                Look.Box(() => filter.Tags.IsSelected(tag), () => tag).AccessibilityHidden(), Text(tag)), filter.Tags, label: "Tags", rowHeight: 34).WFull().H(Length.Auto),
            Win.Button("Any tag", WinButtonStyle.Subtle, () => filter.Tags.IsEmpty).OnClick(_ =>
            {
                var byPress = new ChangeDetails(ChangeReason.ClearPress);
                filter.Tags.Clear(ref byPress);
            })), Side.Bottom, open);
    }

    string Says() => filter.Tags.Count switch
    {
        0 => "Any tag",
        1 or 2 => string.Join(", ", filter.Tags.ToImmutableArray()),
        int many => $"{many} tags",
    };
}
