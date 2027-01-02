using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class MacPage
{
    static Node PopupsSection()
    {
        var replace = Signal<string?>(null);
        var answer = Signal("No answer yet");
        var name = Signal("Untitled");
        Node Theme()
        {
            var button = Mac.Button("Theme");
            return Mac.Tooltip(button.OnClick(_ => button.DispatchAction(new CycleTheme())), "Switch the theme", new CycleTheme());
        }

        return Kit.Section("Tooltips, popovers and alerts",
            "Rest the pointer on Info for a tooltip, and on Theme for one that ends with the keys that do the same. Rename " +
            "opens a popover that takes focus; Escape or a click outside closes it. The Replace buttons open an alert about " +
            "the file each names: Return presses Replace, Escape presses Cancel.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Row(
                    Mac.Tooltip(Mac.Button("Info"), "Shows what this button does"),
                    Theme(),
                    Mac.Popover(Mac.Button("Rename…"), () => Div().FlexCol().Gap(8).W(220).Children(
                        Text("Name").TextColor(static t => t.TextMuted),
                        Mac.TextField(name).WFull())),
                    Mac.Button("Replace Report…").OnClick(_ => replace.Value = "Report.pdf"),
                    Mac.Button("Replace Notes…").OnClick(_ => replace.Value = "Notes.txt"),
                    Text(t => t.Append(answer.Value)).TextColor(static t => t.TextMuted)),
                Mac.Alert(replace, static file => $"“{file}” already exists. Do you want to replace it?",
                    static _ => "A file with the same name already exists in Documents. Replacing it will overwrite its contents.",
                    [
                        new MacAlertButton<string>("Replace", MacButtonRole.Default, file => answer.Value = $"Replaced {file}"),
                        new MacAlertButton<string>("Cancel", MacButtonRole.Cancel, _ => answer.Value = "Cancelled"),
                    ]))));
    }
}
