using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class WindowsPage
{
    static Node PopupsSection()
    {
        var answer = Signal("No answer yet");
        var name = Signal("Untitled");
        Signal<bool> info = Signal(true), success = Signal(true), warning = Signal(true), error = Signal(true);
        return Kit.Section("Tooltips, flyouts, dialogs and info bars",
            "Rest the pointer on Info for a tooltip. Sound opens a flyout that takes focus; Escape or a click outside closes " +
            "it. Replace opens a dialog: Enter presses Replace, Escape presses Cancel. Rename opens one that holds a box.",
            Both(() =>
            {
                Signal<bool> replace = Signal(false), rename = Signal(false);
                return Div().FlexCol().Gap(18).Children(
                    Row(
                        Win.ToolTip(Win.Button("Info"), "Shows what this button does"),
                        Win.Flyout(Win.Button("Sound"), () => Win.Slider(Signal(30.0), header: "Volume"), Side.Bottom),
                        Win.Button("Replace…").OnClick(_ => replace.Value = true),
                        Win.Button("Rename…").OnClick(_ => rename.Value = true)),
                    Text(t => t.Append(answer.Value)).TextColor(static t => t.TextMuted),
                    Div().FlexCol().Gap(8).Children(
                        Win.InfoBar(info, "Update", "A new version is ready.", action: static () => Win.HyperlinkButton("See more")),
                        Win.InfoBar(success, "Saved", "Everything is up to date.", WinSeverity.Success),
                        Win.InfoBar(warning, "Low on space", "Less than 1 GB is left.", WinSeverity.Warning),
                        Win.InfoBar(error, "Offline", "Changes are kept until you connect.", WinSeverity.Error, closable: false),
                        Win.HyperlinkButton("Show them again").OnClick(_ => info.Value = success.Value = warning.Value = true)),
                    Win.ContentDialog(replace, "Replace the file?",
                        "A file named Report.pdf is already in Documents. Replacing it overwrites what it holds.",
                        [
                            new WinDialogButton("Replace", () => answer.Value = "Replaced", IsDefault: true),
                            new WinDialogButton("Keep both", () => answer.Value = "Kept both"),
                            new WinDialogButton("Cancel", () => answer.Value = "Cancelled"),
                        ]),
                    Win.ContentDialog(rename, "Rename", () => Win.TextBox(name, header: "Name"),
                        [
                            new WinDialogButton("Rename", () => answer.Value = $"Renamed to {name.Peek()}", IsDefault: true),
                            new WinDialogButton("Cancel"),
                        ]));
            }));
    }
}
