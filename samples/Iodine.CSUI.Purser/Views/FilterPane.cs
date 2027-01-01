using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>What narrows the ledger. It scrolls where the window is short, and what its buttons open follows them.</summary>
sealed class FilterPane(Filter filter)
{
    /// <param name="search">The box that searches, which the page makes, as a shortcut goes to it.</param>
    public Node Build(Node search) =>
        Div().W(Length.Text(232)).MaxW(320).FlexNone().OverflowYScroll().BorderR(1).BorderColor(static t => t.Border).Role(Role.Region).Label("Filters").Child(
            Div().FlexCol().Gap(18).P(16).Children(
                search,
                DateFields.Range(filter),
                Win.RadioButtons(filter.Flow, [(Flow.Both, "In and out"), (Flow.In, "Money in"), (Flow.Out, "Money out")], header: "Show"),
                Win.CheckBox("Without a category", filter.OnlyUncategorised),
                Named("Tags", Tags()),
                Win.NumberBox(Money.Field(filter.AtLeast, least: 0, step: 10), "At least").WFull(),
                Win.NumberBox(Money.Field(filter.AtMost, least: 0, step: 10), "At most").WFull(),
                Win.Button("Clear the filters", disabled: () => filter.IsEmpty).OnClick(_ => filter.Clear())));

    static Node Named(string title, Node control) => Div().FlexCol().Gap(8).Role(Role.Group).Label(title).Children(Text(title), control);

    Node Tags()
    {
        var tags = new ListCollection<string, string>(static () => Categories.Tags, static t => t, static t => t);
        var button = Win.Button(Div().FlexRow().ItemsCenter().Gap(8).Flex1().Children(
            Text(Says).NoWrap().Truncate().Flex1(), Look.Icon(Look.Down, 10)), WinButtonStyle.Standard, null).WFull();
        return Win.Flyout(button, () => Div().W(220).FlexCol().Gap(8).Children(
            Win.TextBlock("With any of these tags", WinTextStyle.BodyStrong),
            Win.ListView(tags, static tag => Text(tag), filter.Tags, label: "Tags", rowHeight: 34, selectionBoxes: true).WFull().H(Length.Auto),
            Win.Button("Any tag", WinButtonStyle.Subtle, () => filter.Tags.IsEmpty).OnClick(_ =>
            {
                var byPress = new ChangeDetails(ChangeReason.ClearPress);
                filter.Tags.Clear(ref byPress);
            })), Side.Bottom, align: Alignment.Start);
    }

    string Says() => filter.Tags.Count switch
    {
        0 => "Any tag",
        1 or 2 => string.Join(", ", filter.Tags.ToImmutableArray()),
        int many => $"{many} tags",
    };
}
