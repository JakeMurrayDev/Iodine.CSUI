using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class MacPage
{
    static Node FieldsSection()
    {
        var name = Signal("Text field");
        var empty = Signal("");
        var notes = Signal("A text area wraps,\nscrolls, and starts a new line on Return.");
        var search = Signal("");
        var count = Signal<double?>(4);
        var volume = Signal(40.0);
        var steps = Signal(2.0);
        var busy = Signal(true);
        return Kit.Section("Fields, sliders and progress",
            "Fields show the focus ring whenever they have focus. Escape clears the search field. The number field takes " +
            "only digits and steps with Up, Down and its stepper. The bar sweeps while Busy is on; the spinner turns on a " +
            "timer, waking the window eight times a second.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Row(Mac.TextField(name).Label("Name"), Mac.TextField(empty, "Placeholder").W(160).Label("Empty"), Mac.SearchField(search)),
                Row(
                    Mac.TextField(Signal("Small"), size: MacControlSize.Small).W(120).Label("Small"),
                    Mac.TextField(Signal("Mini"), size: MacControlSize.Mini).W(100).Label("Mini"),
                    Mac.TextField(Signal("Disabled"), disabled: static () => true).W(120).Label("Disabled"),
                    Mac.NumberField(count, 0, 99).Label("Count")),
                Mac.TextArea(notes, rows: 3).W(320).Label("Notes"),
                Row(
                    Mac.Slider(volume),
                    Mac.Slider(steps, 0, 4, 1, tickMarks: 5),
                    Mac.Slider(volume, size: MacControlSize.Small).W(120)),
                Row(
                    Mac.ProgressBar(() => volume.Value),
                    Mac.ProgressBar(() => busy.Value ? null : volume.Value),
                    Mac.Switch(busy, "Busy", MacControlSize.Small),
                    Mac.Spinner(MacControlSize.Small),
                    Mac.Spinner()))));
    }
}
