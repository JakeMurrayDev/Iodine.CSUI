using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class WindowsPage
{
    static Node FieldsSection()
    {
        var name = Signal("Text box");
        var empty = Signal("");
        var notes = Signal("Several lines wrap,\nscroll, and start a new one on Enter.");
        var search = Signal("");
        var count = Signal<double?>(4);
        var volume = Signal(40.0);
        var steps = Signal(2.0);
        var busy = Signal(true);
        return Kit.Section("Boxes, sliders and progress",
            "A box with focus has a line in the accent color along its bottom. Escape clears the search box. The number box " +
            "takes only digits and steps with Up, Down and its buttons. The bar sweeps and the ring turns while Busy is on.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Row(
                    Win.TextBox(name, header: "Name").W(140),
                    Win.TextBox(empty, "Placeholder", "Empty").W(140),
                    Win.TextBox(Signal("Disabled"), header: "Disabled", disabled: static () => true).W(140)),
                Row(Win.SearchBox(search).W(220), Win.NumberBox(count, 0, 99, header: "Count")),
                Win.TextBox(notes, header: "Notes", rows: 3).W(360),
                Row(
                    Win.Slider(volume, header: "Volume").W(140),
                    Win.Slider(steps, 0, 4, 1, tickMarks: 5, header: "Steps").W(140),
                    Win.Slider(volume, header: "Disabled", disabled: static () => true).W(140)),
                Row(
                    Win.ProgressBar(() => volume.Value).W(110),
                    Win.ProgressBar(() => busy.Value ? null : volume.Value).W(110),
                    Win.ProgressRing(() => busy.Value ? null : volume.Value),
                    Win.ProgressRing(size: 16),
                    Win.ToggleSwitch(busy, on: "Busy", off: "Busy").Label("Busy")))));
    }
}
