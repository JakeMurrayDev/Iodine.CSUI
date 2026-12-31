using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    const string Foot = "A footer says what the rows above it do, in as many lines as it takes to say it.";

    static readonly SvgDocument Star = SvgDocument.Parse(
        """<svg viewBox="0 0 20 20"><path d="M10 0.9 L12.7 7.1 L19.3 7.7 L14.3 12.1 L15.8 18.7 L10 15.2 L4.2 18.7 L5.7 12.1 L0.7 7.7 L7.3 7.1 Z" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"/></svg>""");

    static readonly SvgDocument Bell = SvgDocument.Parse(
        """<svg viewBox="0 0 20 20"><path d="M10 1.8 C6.7 1.8 5 4.2 5 7.2 C5 11.6 3 12.6 3 14.4 H17 C17 12.6 15 11.6 15 7.2 C15 4.2 13.3 1.8 10 1.8 Z M7.8 17 A2.4 2.4 0 0 0 12.2 17" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round" stroke-linecap="round"/></svg>""");

    /// <summary>A list as high as UIKit's page of it, which begins under the status bar and ends at its toolbar.</summary>
    static Node Lists(IosListStyle style, string? header, string? footer, Func<int, int, bool>? chosen = null) =>
        Ios.Root(Div().W(402).H(804).FlexCol()).Child(Ios.List(style,
            () => Ios.Section(header, footer, Each(0, chosen)),
            () => Ios.Section(header, footer, Each(1, chosen))).Pt(62).Flex1().OverflowHidden());

    static Node[] Each(int section, Func<int, int, bool>? chosen) => [.. Enumerable.Range(0, 4).Select(row => Line(section, row, chosen is null ? null : () => chosen(section, row)))];

    static Node Line(int section, int row, Func<bool>? chosen = null) => (section, row) switch
    {
        (0, 0) => Ios.Row("Title", selected: chosen),
        (0, 1) => Ios.Row("With a chevron", accessory: IosAccessory.Chevron, selected: chosen),
        (0, 2) => Ios.Row("With an image", icon: Star, accessory: IosAccessory.Chevron, selected: chosen),
        (0, _) => Ios.Row("With a value", value: static () => "Value", accessory: IosAccessory.Chevron, selected: chosen),
        (_, 0) => Ios.Row("Two lines", "The second line", selected: chosen),
        (_, 1) => Ios.Row("Image and two lines", "The second line", icon: Star, accessory: IosAccessory.Checkmark, selected: Yes),
        (_, 2) => Ios.Row("Detail", onInfo: static () => { }),
        _ => Ios.Row("Switch", icon: Bell, control: Switched()),
    };

    /// <summary>The place of a switch, which the controls draw.</summary>
    static Node Switched() => Div().W(63).H(28).RoundedFull().Bg(IosColors.SystemGreen).Child(Div().Absolute().Top(2).End(2).W(39).H(24).RoundedFull().Bg(Rgba.White));

    static readonly SvgDocument Trash = Stroke("M3 5 H17 M7.5 5 V3.2 H12.5 V5 M4.6 5 L5.6 18 H14.4 L15.4 5 M8.2 8 L8.5 15 M11.8 8 L11.5 15");
    static readonly SvgDocument Flag = Stroke("M4 18.4 V2.4 C8 0.6 11 5 16 2.8 V11.4 C11 13.6 8 9.4 4 11.2");
    static readonly SvgDocument Ellipsis = SvgDocument.Parse(
        """<svg viewBox="0 0 20 20"><path d="M4 10 h0.01 M10 10 h0.01 M16 10 h0.01" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round"/></svg>""");

    /// <summary>The same lists while they are edited, and with a row whose red button has been pressed.</summary>
    static Node Edited(int section = -1, int row = -1)
    {
        var content = Signal<IReadOnlyList<int>>([0, 1, 2, 3]);
        Node Rows(int s) => Ios.Section(() => content.Value, r =>
        {
            var line = Ios.SwipeActions(Line(s, r), () => Actions(s, r));
            if ((s, r) == (section, row))
            {
                After(TimeSpan.FromMilliseconds(1), () => Press(line));
            }

            return line;
        }, "Header", null, Yes, onMove: static (_, _) => { });

        return Ios.Root(Div().W(402).H(804).FlexCol()).Child(Ios.List(IosListStyle.InsetGrouped, () => Rows(0), () => Rows(1)).Pt(62).Flex1().OverflowHidden());
    }

    static IReadOnlyList<IosSwipeAction> Actions(int section, int row)
    {
        bool drawn = row % 2 == 1;
        IosSwipeAction delete = new(IosStrings.Delete, static () => { }) { Destructive = true, Icon = drawn ? Trash : null };
        IosSwipeAction flag = new("Flag", static () => { }) { Color = IosColors.SystemOrange, Icon = drawn ? Flag : null };
        IosSwipeAction more = new("More", static () => { }) { Icon = drawn ? Ellipsis : null };
        return section == 1 ? [delete] : row == 2 ? [delete, flag] : [delete, flag, more];
    }

    /// <summary>Presses the first button in a node, as a finger would.</summary>
    static bool Press(Node node)
    {
        foreach (var child in node.ChildNodes)
        {
            if (child.CanFocus)
            {
                child.Click();
                return true;
            }

            if (Press(child))
            {
                return true;
            }
        }

        return false;
    }

    static (string Name, Func<Node> Build)[] RowPage(string name, Func<Node> build) => [(name, build)];

    static (string Page, (string Name, Func<Node> Build)[] Items)[] RowPages =>
    [
        ("rows-inset", RowPage("rows-inset", static () => Lists(IosListStyle.InsetGrouped, "Header", Foot))),
        ("rows-grouped", RowPage("rows-grouped", static () => Lists(IosListStyle.Grouped, "Header", Foot))),
        ("rows-plain", RowPage("rows-plain", static () => Lists(IosListStyle.Plain, "Header", Foot))),
        ("rows-sidebar", RowPage("rows-sidebar", static () => Lists(IosListStyle.Sidebar, "Header", null))),
        ("rows-bare", RowPage("rows-bare", static () => Lists(IosListStyle.InsetGrouped, null, null))),
        ("rows-pressed", RowPage("rows-pressed", static () => Lists(IosListStyle.InsetGrouped, "Header", null, static (s, r) => (s, r) is (0, 1) or (0, 3) or (1, 1)))),
        ("rows-editing", RowPage("rows-editing", static () => Edited())),
        ("swiped", RowPage("swiped", static () => Edited(0, 1))),
        ("rows-chosen-sidebar", RowPage("rows-chosen-sidebar", static () => Lists(IosListStyle.Sidebar, "Header", null, static (s, r) => (s, r) is (0, 2)))),
    ];
}
