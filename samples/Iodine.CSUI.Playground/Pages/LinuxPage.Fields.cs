using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class LinuxPage
{
    static Node FieldsSection()
    {
        var name = Signal("Entry");
        var empty = Signal("");
        var notes = Signal("Several lines wrap,\nscroll, and start a new one on Enter.");
        var search = Signal("");
        var count = Signal<double?>(4);
        var volume = Signal(40.0);
        var steps = Signal(2.0);
        var busy = Signal(true);
        return Kit.Section("Entries, scales and progress",
            "An entry with focus has a ring in the accent color inside its edge. Escape clears the search entry. The spin " +
            "button takes only digits and steps with Up, Down and its buttons. The bar moves to and fro while Busy is on.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Row(
                    Adw.Entry(name, label: "Name").W(140),
                    Adw.Entry(empty, "Placeholder", "Empty").W(140),
                    Adw.Entry(Signal("Disabled"), label: "Disabled", disabled: static () => true).W(140)),
                Row(Adw.SearchEntry(search).W(220), Adw.SpinButton(count, 0, 99, label: "Count")),
                Adw.TextView(notes, label: "Notes", rows: 3).W(360),
                Row(
                    Adw.Scale(volume, label: "Volume").W(140),
                    Adw.Scale(steps, 0, 4, 1, marks: 5, label: "Steps").W(140),
                    Adw.Scale(volume, label: "Disabled", disabled: static () => true).W(140)),
                Row(
                    Adw.ProgressBar(() => volume.Value, label: "Volume").W(120),
                    Adw.ProgressBar(() => busy.Value ? null : volume.Value, label: "Busy").W(120),
                    Adw.Spinner(),
                    Adw.Spinner(16),
                    Adw.CheckButton("Busy", busy)))));
    }
}
