using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

static partial class SkinsBench
{
    /// <summary>The Linux skin's controls, each doing what the Mac, the Windows and the headless ones do in the rows before.</summary>
    static void Linux(AddRow add)
    {
        static Node Root(Func<Node> build) => Adw.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8).Child(build()));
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
                    row.Child(Adw.Button("Button"));
                }

                return row;
            })));
            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            add($"build and remove {Count} Linux buttons (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "each: a node, its title, its theme bindings, state styles, its fade", budget: 6_000);
        });

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Root(() => Div().FlexRow().Gap(8).Children(Adw.Button("One"), Adw.Button("Two"))));
            Target one = w.Get(Role.Button, "One"), two = w.Get(Role.Button, "Two");
            void Fade()
            {
                for (int f = 0; f < 13; f++)
                {
                    w.Advance(frame);
                }
            }

            int i = 0;
            Action hover = () => { w.Hover(i++ % 2 == 0 ? one : two); Fade(); };
            add("the pointer moved from one Linux button to another, and their fades drawn (14 frames)", Micro.Time(hover, 400),
                "two buttons restyled, their backgrounds mixed each frame");
            Action press = () => { w.Press(one); Fade(); w.Release(); Fade(); };
            add("a Linux button pressed and let go, and its fades drawn (28 frames)", Micro.Time(press, 400),
                "restyled twice, its background mixed each frame");
        });

        TestWindow.Run(() =>
        {
            Signal<bool> box = Signal(false), on = Signal(false);
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Gap(8).Children(Adw.CheckButton("Box", box), Adw.Switch(on, "Switch"))));
            w.Click(w.Get(Role.CheckBox));
            add("Space flips a Linux check button", Micro.Time(() => w.Key(Key.Space), 4000), "box restyled, its mark shown or hidden, frame");
            w.Click(w.Get(Role.Switch));
            add("Space flips a Linux switch", Micro.Time(() => w.Key(Key.Space), 4000), "track restyled, its fade and its knob's move started, frame");
            Action flip = () =>
            {
                w.Key(Key.Space);
                for (int f = 0; f < 10; f++)
                {
                    w.Advance(frame);
                }
            };
            add("a Linux switch flipped and its knob moved (11 frames)", Micro.Time(flip, 400), "the knob's layer moved in place and the track's color mixed each frame");
        });

        TestWindow.Run(() =>
        {
            var span = Signal(1);
            var value = Signal(50.0);
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Gap(8).Children(
                Adw.ToggleGroup(span, [(0, "Day"), (1, "Week"), (2, "Month")]), Adw.Scale(value))));
            int i = 0;
            w.Click(w.Get(Role.RadioButton, "Week"));
            add("arrow key through a Linux toggle group of 3", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000),
                "value set, two toggles restyled, the lines beside them faded, focus moved, frame");
            w.Click(w.Get(Role.Slider));
            add("arrow key steps a Linux scale", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000),
                "value set, knob moved by a translation, indicator laid out, frame");
        });

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Gap(8).Children(Adw.ProgressBar(static () => null), Adw.Spinner())));
            add("a frame of a Linux progress bar moving to and fro, with a spinner turning", Micro.Time(() => w.Advance(frame), 4000),
                "the block's and the spinner's layers moved in place");
        });

        TestWindow.Run(() =>
        {
            const int Count = 1000;
            var all = Enumerable.Range(1, Count).Select(static i => new Song(i, "Song " + i)).ToArray();
            var songs = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
            using var w = new TestWindow(() => Root(() => Adw.ListView(songs, static s => Text(s.Title), label: "Songs").H(300)));
            int i = 0;
            w.Click(w.Get(Role.Option, "Song 2"));
            add($"arrow key moves a Linux list view of {Count:N0}", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000),
                "selection and focus moved, two rows restyled, frame");
        });

        TestWindow.Run(() =>
        {
            var open = Signal(false);
            using var w = new TestWindow(() => Root(() => Div().FlexCol().Children(
                Adw.Popover(Adw.Button("Open"), static () => Text("Inside")),
                Adw.AlertDialog(open, "Replace it?", "A file of that name exists.", [new AdwResponse("Cancel"), new AdwResponse("Replace", IsDefault: true)]))));
            var trigger = w.Get(Role.Button, "Open");
            Action popover = () => { w.Click(trigger).Key(Key.Escape); w.Advance(TimeSpan.FromMilliseconds(500)); w.Advance(frame); };
            add("a Linux popover built on open, closed with Escape and removed (four frames)", Micro.Time(popover, 400, warmup: 40),
                "positioner, popup, arrow and content built, focus in and back", budget: 1_000);
            Action dialog = () =>
            {
                open.Value = true;
                w.Draw();
                w.Key(Key.Enter);
                w.Advance(TimeSpan.FromMilliseconds(500));
                w.Advance(frame);
            };
            add("a Linux alert dialog built on show, answered with Enter and removed (four frames)", Micro.Time(dialog, 400, warmup: 40),
                "backdrop, viewport, popup and two buttons built, focus in and back", budget: 1_500);
        });

        TestWindow.Run(() =>
        {
            string[] titles = ["Small", "Medium", "Large", "Extra large", "Huge"];
            var items = new ListCollection<string, string>(() => titles, static t => t, static t => t);
            var chosen = new SelectionModel<string>();
            var start = new ChangeDetails(ChangeReason.None);
            chosen.Set(["Medium"], ref start);
            using var w = new TestWindow(() => Root(() => Div().P(80).Child(Adw.DropDown(items, chosen))));
            var box = w.Get(Role.ComboBox);
            Action open = () => { w.Click(box).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            add("a Linux drop-down of 5 pressed open and closed with Escape (four frames)", Micro.Time(open, 400, warmup: 40),
                "the list placed under the button, focus in and back");
        });

        TestWindow.Run(() =>
        {
            (string Key, string Title)[] entries = [("cut", "Cut"), ("copy", "Copy"), ("paste", "Paste"), ("all", "Select all"), ("find", "Find")];
            var menu = new Menu<string>(new ListCollection<(string Key, string Title), string>(() => entries, static e => e.Key, static e => e.Title));
            using var w = new TestWindow(() => Root(() => Adw.MenuButton("Edit", menu, () =>
            [
                Adw.MenuItem(menu, "cut", "secondary-x"), Adw.MenuItem(menu, "copy", "secondary-c"), Adw.MenuItem(menu, "paste", "secondary-v"),
                Adw.MenuItem(menu, "all", "secondary-a"), Adw.MenuItem(menu, "find", "secondary-f"),
            ])));
            var button = w.Get(Role.Button, "Edit");
            Action open = () => { w.Click(button).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            add("a Linux menu of 5 with shortcuts built on open, closed with Escape and removed (four frames)", Micro.Time(open, 400, warmup: 40),
                "menu surface, arrow, rows and shortcuts built, focus in and back", budget: 3_000);
            int i = 0;
            w.Click(button);
            w.Key(Key.Down);
            add("arrow key moves a Linux menu's highlight", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000), "focus moved, two rows restyled, frame");
        });

        TestWindow.Run(() =>
        {
            string[] cities = ["Amsterdam", "Berlin", "Lisbon", "London", "Osaka", "Paris", "Seoul", "Zürich"];
            using var w = new TestWindow(() => Root(() => Adw.SuggestionEntry(new ListCollection<string, string>(() => cities, static c => c, static c => c), Signal(""), "City", arrow: true)));
            int i = 0;
            w.Click(w.Get(Role.ComboBox, "City"));
            Action type = () => { if (i++ % 2 == 0) { w.Type("a"); } else { w.Key(Key.Backspace); } };
            add("a letter typed into a Linux suggestion entry of 8, or erased", Micro.Time(type, 4000), "one string for the text, the list opened, frame", budget: 64);
        });
    }
}
