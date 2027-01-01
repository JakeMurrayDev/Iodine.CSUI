using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

static partial class SkinsBench
{
    delegate void AddRow(string name, (double Us, long Bytes) t, string note = "", long budget = 0);

    /// <summary>The Windows skin's controls, each doing what the Mac one and the headless one under it do in the rows before.</summary>
    static void Windows(AddRow add)
    {
        static Node Root(Func<Node> build) => Win.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8).Child(build()));
        var frame = TimeSpan.FromMilliseconds(1000 / 60.0);

        TestWindow.Run(() =>
        {
            const int Count = 20;
            var shown = Signal(true);
            using var w = new TestWindow(() => Root(() => Div().Show(() => shown.Value, () =>
            {
                var row = Div().FlexRow().FlexWrap().Gap(8);
                for (int i = 0; i < Count; i++)
                {
                    row.Child(Win.Button("Button"));
                }

                return row;
            })));
            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            add($"build and remove {Count} Windows buttons (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "each: a node, its title, its theme bindings, state styles", budget: 60_000);
        });

        TestWindow.Run(() =>
        {
            Signal<bool> box = Signal(false), on = Signal(false);
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Gap(8).Children(Win.CheckBox("Box", box), Win.ToggleSwitch(on, "Switch"))));
            w.Click(w.Get(Role.CheckBox));
            add("Space flips a Windows check box", Micro.Time(() => w.Key(Key.Space), 4000), "box restyled, its mark shown or hidden, frame");
            w.Click(w.Get(Role.Switch));
            add("Space flips a Windows toggle switch", Micro.Time(() => w.Key(Key.Space), 4000), "track restyled, its knob's move started, its word changed, frame");
            Action flip = () =>
            {
                w.Key(Key.Space);
                for (int f = 0; f < 10; f++)
                {
                    w.Advance(frame);
                }
            };
            add("a Windows toggle switch flipped and its knob moved (11 frames)", Micro.Time(flip, 400), "the knob's layer moved in place each frame");
        });

        TestWindow.Run(() =>
        {
            var span = Signal(1);
            var value = Signal(50.0);
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Gap(8).Children(
                Win.SelectorBar(span, [(0, "Day"), (1, "Week"), (2, "Month")]), Win.Slider(value))));
            int i = 0;
            w.Click(w.Get(Role.RadioButton, "Week"));
            add("arrow key through a Windows selector bar of 3", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000),
                "value set, two items' lines shown and hidden, focus moved, frame");
            w.Click(w.Get(Role.Slider));
            add("arrow key steps a Windows slider", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000),
                "value set, thumb moved by a translation, indicator laid out, frame");
        });

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Gap(8).Children(Win.ProgressBar(static () => null), Win.ProgressRing())));
            add("a frame of a sweeping Windows progress bar, with a ring turning", Micro.Time(() => w.Advance(frame), 4000),
                "the sweep's and the ring's layers moved in place");
        });

        TestWindow.Run(() =>
        {
            const int Count = 1000;
            var all = Enumerable.Range(1, Count).Select(static i => new Song(i, "Song " + i)).ToArray();
            var songs = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
            using var w = new TestWindow(() => Root(() => Win.ListView(songs, static s => Text(s.Title), label: "Songs").H(300)));
            int i = 0;
            w.Click(w.Get(Role.Option, "Song 2"));
            add($"arrow key moves a Windows list view of {Count:N0}", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000),
                "selection and focus moved, two rows restyled, their lines shown and hidden, frame");
        });

        TestWindow.Run(() =>
        {
            var open = Signal(false);
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Children(
                Win.Flyout(Win.Button("Open"), static () => Text("Inside")),
                Win.ContentDialog(open, "Replace it?", "A file of that name exists.", [new WinDialogButton("Replace", IsDefault: true), new WinDialogButton("Cancel")]))));
            var trigger = w.Get(Role.Button, "Open");
            Action flyout = () => { w.Click(trigger).Key(Key.Escape); w.Advance(TimeSpan.FromMilliseconds(500)); w.Advance(frame); };
            add("a Windows flyout built on open, closed with Escape and removed (four frames)", Micro.Time(flyout, 400, warmup: 40),
                "positioner, popup and content built, focus in and back", budget: 6_000);
            Action dialog = () =>
            {
                open.Value = true;
                w.Draw();
                w.Key(Key.Enter);
                w.Advance(TimeSpan.FromMilliseconds(500));
                w.Advance(frame);
            };
            add("a Windows content dialog built on show, answered with Enter and removed (four frames)", Micro.Time(dialog, 400, warmup: 40),
                "backdrop, viewport, popup and two buttons built, focus in and back", budget: 12_000);
        });

        TestWindow.Run(() =>
        {
            const int Count = 365;
            using var w = new TestWindow(() => Root(() => Div().H(100).FlexRow().Children(
                [.. Enumerable.Range(0, Count).Select(static i => Win.ToolTip(Div().H(100).Flex1(), static () => "Says"))])));
            int i = 0;
            add($"pointer moved over {Count} bars that each have a Windows tooltip", Micro.Time(() => w.Hover(new Point(40 + i++ * 7 % 900, 80)), 4000),
                "one tooltip for the window, looked up by the bar under the pointer");
        });

        TestWindow.Run(() =>
        {
            var toasts = new Toasts { Timeout = TimeSpan.Zero };
            using var w = new TestWindow(() => Root(() => Win.Toasts(toasts)));
            var action = new ToastAction("Undo", static () => { });
            Action toast = () =>
            {
                toasts.Add(new ToastOptions { Title = "Saved", Description = "Everything is up to date.", Type = "success", Action = action });
                w.Draw();
                w.Advance(TimeSpan.FromMilliseconds(500));
                toasts.Close();
                w.Advance(TimeSpan.FromMilliseconds(500));
                w.Advance(frame);
            };
            add("a Windows toast shown, slid in, closed and gone", Micro.Time(toast, 200, warmup: 20),
                "its mark, texts and two buttons built, its frames drawn", budget: 12_000);
        });

        TestWindow.Run(() =>
        {
            string[] titles = ["Small", "Medium", "Large", "Extra large", "Huge"];
            var items = new ListCollection<string, string>(() => titles, static t => t, static t => t);
            var chosen = new SelectionModel<string>();
            var start = new ChangeDetails(ChangeReason.None);
            chosen.Set(["Medium"], ref start);
            using var w = new TestWindow(() => Root(() => Div().P(80).Child(Win.ComboBox(items, chosen))));
            var box = w.Get(Role.ComboBox);
            Action open = () => { w.Click(box).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            add("a Windows combo box of 5 pressed open and closed with Escape (four frames)", Micro.Time(open, 400, warmup: 40),
                "the list placed over the box by the chosen item, focus in and back");
        });

        TestWindow.Run(() =>
        {
            string[] titles = [.. Enumerable.Range(1, 10_000).Select(static i => $"Item {i}")];
            var items = new ListCollection<string, string>(() => titles, static t => t, static t => t);
            var chosen = new SelectionModel<string>();
            var start = new ChangeDetails(ChangeReason.None);
            chosen.Set([titles[5000]], ref start);
            using var w = new TestWindow(() => Root(() => Div().P(80).Child(Win.ComboBox(items, chosen))));
            var box = w.Get(Role.ComboBox);
            Action open = () => { w.Click(box).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            add("a Windows combo box of 10,000 pressed open and closed with Escape (four frames)", Micro.Time(open, 400, warmup: 40),
                "rows for the items in view alone, the chosen one over the box");
        });

        TestWindow.Run(() =>
        {
            (string Key, string Title)[] entries = [("cut", "Cut"), ("copy", "Copy"), ("paste", "Paste"), ("all", "Select all"), ("find", "Find")];
            var menu = new Menu<string>(new ListCollection<(string Key, string Title), string>(() => entries, static e => e.Key, static e => e.Title));
            using var w = new TestWindow(() => Root(() => Win.DropDownButton("Edit", menu, () =>
            [
                Win.MenuFlyoutItem(menu, "cut", "secondary-x"), Win.MenuFlyoutItem(menu, "copy", "secondary-c"), Win.MenuFlyoutItem(menu, "paste", "secondary-v"),
                Win.MenuFlyoutItem(menu, "all", "secondary-a"), Win.MenuFlyoutItem(menu, "find", "secondary-f"),
            ])));
            var button = w.Get(Role.Button, "Edit");
            Action open = () => { w.Click(button).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            add("a Windows menu of 5 with shortcuts built on open, closed with Escape and removed (four frames)", Micro.Time(open, 400, warmup: 40),
                "menu surface, rows and shortcuts built, focus in and back", budget: 11_000);
            int i = 0;
            w.Click(button);
            w.Key(Key.Down);
            add("arrow key moves a Windows menu's highlight", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000), "focus moved, two rows restyled, frame");
        });

        TestWindow.Run(() =>
        {
            var start = new DateOnly(2027, 1, 13);
            var day = Signal<DateOnly?>(start);
            using var w = new TestWindow(() => Root(() => Div().FlexRow().Gap(8).ItemsStart().Children(
                Win.CalendarView(new Calendar(Signal<DayRange?>(null)) { Today = () => start }),
                Win.CalendarDatePicker(new Calendar(day) { Today = () => start }, header: "Arrival"))), new Size(900, 700));
            int i = 0;
            var days = w.QueryAll(Role.Cell);
            w.Click(days[16]);
            add("the pointer moves over a Windows calendar with a range half picked", Micro.Time(() => w.Hover(days[i++ % 2 == 0 ? 25 : 32]), 4000),
                "a week of days and its band restyled, frame");
            w.Key(Key.Escape);
            add("arrow key to the next day of a Windows calendar", Micro.Time(() => w.Key(i++ % 2 == 0 ? Key.Right : Key.Left), 4000), "focus moved, frame");
            add("Page Down turns a Windows calendar to the next month", Micro.Time(() => w.Key(i++ % 2 == 0 ? Key.PageDown : Key.PageUp), 4000),
                "42 days told their dates and written again, those of other months restyled, frame");
            var button = w.Get(Role.Button, "Arrival");
            Action pick = () =>
            {
                w.Click(button);
                w.Advance(frame);
                w.Key(i++ % 2 == 0 ? Key.Right : Key.Left).Key(Key.Enter);
                w.Advance(TimeSpan.FromMilliseconds(500));
                w.Advance(frame);
            };
            add("a Windows date picker's calendar built on open, a day picked with Enter and removed (five frames)", Micro.Time(pick, 200, warmup: 20),
                "positioner, popup, the header and 42 days with their styles, focus in and back", budget: 45_000);
        });

        TestWindow.Run(() =>
        {
            string[] cities = ["Amsterdam", "Berlin", "Lisbon", "London", "Osaka", "Paris", "Seoul", "Zürich"];
            using var w = new TestWindow(() => Root(() => Win.EditableComboBox(new ListCollection<string, string>(() => cities, static c => c, static c => c), Signal(""), "City", completes: false)));
            int i = 0;
            w.Click(w.Get(Role.ComboBox, "City"));
            Action type = () => { if (i++ % 2 == 0) { w.Type("a"); } else { w.Key(Key.Backspace); } };
            add("a letter typed into a Windows editable combo box of 8, or erased", Micro.Time(type, 4000), "one string for the text, the list opened, frame", budget: 64);
        });

        TestWindow.Run(() =>
        {
            string[] cities = ["Amsterdam", "Berlin", "Lisbon", "London", "Osaka", "Paris", "Seoul", "Zürich"];
            using var w = new TestWindow(() => Root(() => Win.EditableComboBox(new ListCollection<string, string>(() => cities, static c => c, static c => c), Signal(""), "City")));
            int i = 0;
            w.Click(w.Get(Role.ComboBox, "City"));
            Action type = () => w.Key(Key.A, ModifierKeys.Primary).Type(i++ % 2 == 0 ? "a" : "b");
            add("a letter typed over a Windows editable combo box's text, and completed (two frames)", Micro.Time(type, 4000),
                "the item found and its own title shown, the rest of it selected, its row highlighted");
        });
    }
}
