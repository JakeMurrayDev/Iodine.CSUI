using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class LinuxPage
{
    static Node PopupsSection()
    {
        var answer = Signal("No answer yet");
        var name = Signal("Untitled");
        var metered = Signal(true);
        return Kit.Section("Tooltips, popovers, alert dialogs and banners",
            "Rest the pointer on Info for a tooltip. Sound opens a popover that takes focus; Escape or a click outside closes " +
            "it. The Replace buttons open a dialog about the file each names, whose default is Replace: Enter presses it, and " +
            "Escape gives Cancel. Rename opens one that holds an entry, and Save changes one whose buttons are one over the other.",
            Both(() =>
            {
                var replace = Signal<string?>(null);
                Signal<bool> rename = Signal(false), save = Signal(false);
                return Div().FlexCol().Gap(18).Children(
                    Row(
                        Adw.Tooltip(Adw.Button("Info"), "Shows what this button does"),
                        Adw.Popover(Adw.Button("Sound"), () => Adw.Scale(Signal(30.0), label: "Volume").W(180)),
                        Adw.Button("Replace Report…").OnClick(_ => replace.Value = "Report.pdf"),
                        Adw.Button("Replace Notes…").OnClick(_ => replace.Value = "Notes.txt"),
                        Adw.Button("Rename…").OnClick(_ => rename.Value = true),
                        Adw.Button("Save changes…").OnClick(_ => save.Value = true)),
                    Text(t => t.Append(answer.Value)).TextColor(static t => t.TextMuted),
                    Adw.Banner(metered, "Updates wait: the connection is metered", "Update anyway"),
                    Adw.LinkButton("Show the banner again").OnClick(_ => metered.Value = true),
                    Adw.AlertDialog(replace, static _ => "Replace the File?",
                        static file => $"A file named {file} is already in Documents. Replacing it overwrites what it holds.",
                        [
                            new AdwResponse<string>("Cancel", _ => answer.Value = "Cancelled"),
                            new AdwResponse<string>("Replace", file => answer.Value = $"Replaced {file}", AdwButtonStyle.Destructive, IsDefault: true),
                        ]),
                    Adw.AlertDialog(rename, "Rename", () => Adw.Entry(name, label: "Name"),
                        [
                            new AdwResponse("Cancel"),
                            new AdwResponse("Rename", () => answer.Value = $"Renamed to {name.Peek()}", AdwButtonStyle.Suggested, IsDefault: true),
                        ]),
                    Adw.AlertDialog(save, "Save Changes?", "Changes that aren't saved are lost for good.",
                        [
                            new AdwResponse("Cancel", () => answer.Value = "Cancelled"),
                            new AdwResponse("Discard the changes", () => answer.Value = "Discarded", AdwButtonStyle.Destructive),
                            new AdwResponse("Save", () => answer.Value = "Saved", AdwButtonStyle.Suggested, IsDefault: true),
                        ]));
            }));
    }
}
