using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

static partial class SkinsBench
{
    /// <summary>The iPhone skin's controls, each doing what the Mac one and the headless one under it do in the rows before.</summary>
    static void Phone(AddRow add)
    {
        static Node Root(Func<Node> build) => Ios.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8).Child(build()));

        TestWindow.Run(() =>
        {
            const int Count = 20;
            var shown = Signal(true);
            using var w = new TestWindow(() => Root(() => Div().Show(() => shown.Value, () =>
            {
                var row = Div().FlexRow().FlexWrap().Gap(8);
                for (int i = 0; i < Count; i++)
                {
                    row.Child(Ios.Button("Button", IosButtonStyle.Filled));
                }

                return row;
            })));
            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            add($"build and remove {Count} iPhone buttons (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "each: a node, its title, its theme and text size bindings, state styles", budget: 60_000);
        });

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Root(static () => Ios.Button("Save", IosButtonStyle.Filled)));
            var save = w.Get(Iodine.CSUI.Role.Button, "Save");
            add("an iPhone button pressed and let go (two frames)", Micro.Time(() => { w.Press(save); w.Release(); }, 4000), "fill and title restyled, twice");
        });

        var frame = TimeSpan.FromMilliseconds(1000 / 60.0);
        TestWindow.Run(() =>
        {
            Signal<bool> on = Signal(false);
            var span = Signal(1);
            var volume = Signal(50.0);
            var fruit = Signal(3);
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Gap(8).W(360).Children(
                Ios.Switch(on, "On"),
                Ios.Segmented(span, [(0, "Day"), (1, "Week"), (2, "Month")]),
                Ios.Slider(volume),
                Ios.Picker(fruit, [(0, "Apple"), (1, "Banana"), (2, "Cherry"), (3, "Damson"), (4, "Fig"), (5, "Grape")], "Fruit"))));
            int i = 0;
            void Frames(int count)
            {
                for (int f = 0; f < count; f++)
                {
                    w.Advance(frame);
                }
            }

            w.Click(w.Get(Iodine.CSUI.Role.Switch));
            add("an iPhone switch flipped and its knob moved (11 frames)", Micro.Time(() => { w.Key(Key.Space); Frames(10); }, 400), "the knob moved and the track's color mixed each frame");
            w.Click(w.Get(Iodine.CSUI.Role.RadioButton, "Week"));
            add("arrow key through an iPhone segmented control of 3, its thumb moved (11 frames)", Micro.Time(() => { w.Key(i++ % 4 < 2 ? Key.Right : Key.Left); Frames(10); }, 400), "the thumb moved each frame");
            w.Click(w.Get(Iodine.CSUI.Role.Slider));
            add("arrow key steps an iPhone slider", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000), "track, knob and value, frame");
            w.Get(Iodine.CSUI.Role.SpinButton).Node.Focus();
            add("an iPhone wheel turned by a row (21 frames)", Micro.Time(() => { w.Key(i++ % 4 < 2 ? Key.Down : Key.Up); Frames(20); }, 400), "nine rows moved, turned and faded each frame");
        });

        TestWindow.Run(() =>
        {
            var when = Signal(new DateTime(2026, 12, 15));
            var shown = Signal(true);
            using var w = new TestWindow(() => Root(() => Div().Show(() => shown.Value, () => Ios.DatePicker(when, style: IosDatePickerStyle.Inline))));
            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            add("build and remove an iPhone calendar (two frames)", Micro.Time(rebuild, 200, warmup: 20), "42 days, each a button that says its date", budget: 150_000);
        });

        TestWindow.Run(() =>
        {
            string[] titles = ["Cut", "Copy", "Paste", "Select All", "Find"];
            var open = Signal(false);
            var menu = new Menu<string>(new ListCollection<string, string>(() => titles, static t => t, static t => t));
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Children(
                Ios.PullDownButton("Edit", menu, () => [Ios.MenuItem(menu, "Cut"), Ios.MenuItem(menu, "Copy"), Ios.MenuItem(menu, "Paste"), Ios.MenuItem(menu, "Select All"), Ios.MenuItem(menu, "Find")]),
                Ios.Alert(open, "Replace it?", "A file of that name exists.", [new IosAlertButton("Cancel", IosButtonRole.Cancel), new IosAlertButton("Replace", IosButtonRole.Primary)]))));
            var edit = w.Get(Iodine.CSUI.Role.Button, "Edit");
            var gone = TimeSpan.FromMilliseconds(400);
            Action opened = () => { w.Click(edit).Key(Key.Escape); w.Advance(gone); w.Advance(frame); };
            add("an iPhone pull-down of 5 built on open, closed with Escape and removed (four frames)", Micro.Time(opened, 400, warmup: 40),
                "glass surface and rows built, focus in and back", budget: 14_000);
            Action asked = () => { open.Value = true; w.Draw(); w.Key(Key.Enter); w.Advance(gone); w.Advance(frame); };
            add("an iPhone alert built on show, answered with Return and removed (four frames)", Micro.Time(asked, 400, warmup: 40),
                "backdrop, glass panel and two buttons built, focus in and back", budget: 14_000);
            w.Click(edit).Advance(gone);
            w.Key(Key.Down);
            int i = 0;
            add("arrow key moves an iPhone menu's highlight", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000), "focus moved, two rows restyled, frame");
        });
    }
}
