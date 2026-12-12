using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class MacPage
{
    static Node PopupsSection()
    {
        var replace = Signal(false);
        var answer = Signal("No answer yet");
        var name = Signal("Untitled");
        return Kit.Section("Tooltips, popovers and alerts",
            "Rest the pointer on Info for a tooltip. Rename opens a popover that takes focus; Escape or a click outside " +
            "closes it. Replace opens an alert: Return presses Replace, Escape presses Cancel.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Row(
                    Mac.Tooltip(Mac.Button("Info"), "Shows what this button does"),
                    Mac.Popover(Mac.Button("Rename…"), () => Div().FlexCol().Gap(8).W(220).Children(
                        Text("Name").TextColor(static t => t.TextMuted),
                        Mac.TextField(name).WFull())),
                    Mac.Button("Replace…").OnClick(_ => replace.Value = true),
                    Text(t => t.Append(answer.Value)).TextColor(static t => t.TextMuted)),
                Mac.Alert(replace, "“Report.pdf” already exists. Do you want to replace it?",
                    "A file with the same name already exists in Documents. Replacing it will overwrite its contents.",
                    [
                        new MacAlertButton("Replace", MacButtonRole.Default, () => answer.Value = "Replaced"),
                        new MacAlertButton("Cancel", MacButtonRole.Cancel, () => answer.Value = "Cancelled"),
                    ]))));
    }
}
