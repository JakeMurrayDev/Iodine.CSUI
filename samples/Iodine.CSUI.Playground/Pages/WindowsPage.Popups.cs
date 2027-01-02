using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class WindowsPage
{
    static Node PopupsSection()
    {
        var answer = Signal("No answer yet");
        var name = Signal("Untitled");
        Signal<bool> info = Signal(true), success = Signal(true), warning = Signal(true), error = Signal(true);
        var toasts = new Toasts();
        return Kit.Section("Tooltips, flyouts, dialogs, info bars and toasts",
            "Rest the pointer on Info for a tooltip. Sound opens a flyout that takes focus; Escape or a click outside closes " +
            "it. The Replace buttons open a dialog about the file each names: Enter presses Replace, Escape presses Cancel. " +
            "Rename opens one that holds a form: it stays while the name is empty and for the second that renaming takes. The " +
            "last row's buttons show toasts in the window's corner, which a drag to the right closes.",
            ProvideTheme(static () => Themes.Current.IsDark ? Win.Dark : Win.Light, () => Win.Toasts(toasts)),
            Both(() =>
            {
                var replace = Signal<string?>(null);
                var rename = Signal(false);
                return Div().FlexCol().Gap(18).Children(
                    Row(
                        Win.ToolTip(Win.Button("Info"), "Shows what this button does"),
                        Win.Flyout(Win.Button("Sound"), () => Win.Slider(Signal(30.0), header: "Volume"), Side.Bottom),
                        Win.Button("Replace Report…").OnClick(_ => replace.Value = "Report.pdf"),
                        Win.Button("Replace Notes…").OnClick(_ => replace.Value = "Notes.txt"),
                        Win.Button("Rename…").OnClick(_ => rename.Value = true)),
                    Text(t => t.Append(answer.Value)).TextColor(static t => t.TextMuted),
                    Row(
                        Win.Button("Done").OnClick(_ => toasts.Add(new ToastOptions { Title = "Moved to Archive", Type = "success", Action = new ToastAction("Undo", () => answer.Value = "Undone") })),
                        Win.Button("Low space").OnClick(_ => toasts.Add(new ToastOptions { Title = "Low on space", Description = "Less than 1 GB is left on this drive. Empty the recycle bin to make room.", Type = "warning" })),
                        Win.Button("Export").OnClick(_ => Export(toasts))),
                    Div().FlexCol().Gap(8).Children(
                        Win.InfoBar(info, "Update", "A new version is ready.", action: static () => Win.HyperlinkButton("See more")),
                        Win.InfoBar(success, "Saved", "Everything is up to date.", WinSeverity.Success),
                        Win.InfoBar(warning, "Low on space", "Less than 1 GB is left.", WinSeverity.Warning),
                        Win.InfoBar(error, "Offline", "Changes are kept until you connect.", WinSeverity.Error, closable: false),
                        Win.HyperlinkButton("Show them again").OnClick(_ => info.Value = success.Value = warning.Value = true)),
                    Win.ContentDialog(replace, static _ => "Replace the file?",
                        static file => $"A file named {file} is already in Documents. Replacing it overwrites what it holds.",
                        [
                            new WinDialogButton<string>("Replace", file => answer.Value = $"Replaced {file}", IsDefault: true),
                            new WinDialogButton<string>("Keep both", file => answer.Value = $"Kept both, the new one as a copy of {file}"),
                            new WinDialogButton<string>("Cancel", _ => answer.Value = "Cancelled"),
                        ]),
                    Win.ContentDialog(rename, "Rename", () => NameForm(name),
                        [
                            new WinDialogButton("Rename", () => answer.Value = $"Renamed to {name.Peek()}", IsDefault: true),
                            new WinDialogButton("Cancel"),
                        ], width: 400));
            }));
    }

    static void Export(Toasts toasts) => _ = toasts.Promise(Task.Delay(2000), new ToastPromiseOptions
    {
        Loading = "Exporting 12 pages",
        Success = new ToastOptions { Title = "Exported", Description = "Report.pdf is in Documents" },
        Error = static e => new ToastOptions { Title = "Not exported", Description = e.Message },
    });

    static Node NameForm(Signal<string> name)
    {
        var form = new Form { OnSubmit = static async stop => await Task.Delay(1000, stop) };
        return form.Root(Div().FlexCol(), () =>
        {
            var field = new FormField("name") { Validate = () => name.Value.Length == 0 ? "Enter a name" : null };
            return Div().FlexCol().Gap(4).Children(
                field.Control(Win.TextBox(name, header: "Name"), () => name.Value), field.ErrorText(Div().TextColor(static t => t.Danger)));
        });
    }
}
