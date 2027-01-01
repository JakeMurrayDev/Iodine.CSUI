using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

/// <summary>
/// The skins: each interaction on a Mac, a Windows, a Linux or an iPhone control beside the same interaction on the headless control under it with
/// a plain style, so the difference is what the look costs. Each operation includes the frame it causes, drawn by the
/// test host (layout and the scene, no GPU). Medians of many runs on one thread; allocation is managed bytes per
/// operation. With <see cref="Options.AllocCheck"/> it fails when a row allocated more than its budget.
/// </summary>
static partial class SkinsBench
{
    sealed record Song(int Id, string Title);

    public static bool Run(Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, long Bytes, string Note)>();
        var over = new List<string>();
        void Add(string name, (double Us, long Bytes) t, string note = "", long budget = 0)
        {
            rows.Add((name, t.Us, t.Bytes, note));
            if (Micro.LastTotalBytes > budget * Micro.LastOps)
            {
                over.Add($"{name}: {Micro.LastTotalBytes} B over {Micro.LastOps} calls (budget {budget} B per call)");
            }
        }

        static Node Mac(Func<Node> build) => Iodine.CSUI.Skins.Mac.Mac.Root(Div().SizeFull().FlexCol().Gap(8).P(8).Child(build()));

        TestWindow.Run(() =>
        {
            const int Count = 20;
            var shown = Signal(true);
            using var w = new TestWindow(() => Div().SizeFull().Children(
                Div().Show(() => shown.Value, () =>
                {
                    var row = Div().FlexRow().FlexWrap().Gap(8);
                    for (int i = 0; i < Count; i++)
                    {
                        row.Child(new Iodine.Headless.CSUI.Button().Root(Div().H(24).Px(12).Rounded(6).Child(Text("Button"))));
                    }

                    return row;
                })));
            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            while (System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(3))
            {
                rebuild();
            }

            Add($"build and remove {Count} headless buttons, plainly styled (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "for comparison", budget: 40_000);
        });

        TestWindow.Run(() =>
        {
            const int Count = 20;
            var shown = Signal(true);
            using var w = new TestWindow(() => Mac(() => Div().Show(() => shown.Value, () =>
            {
                var row = Div().FlexRow().FlexWrap().Gap(8);
                for (int i = 0; i < Count; i++)
                {
                    row.Child(Skins.Mac.Mac.Button("Button"));
                }

                return row;
            })));
            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            Add($"build and remove {Count} Mac push buttons (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "each: a node, its title, three theme bindings, state styles", budget: 60_000);
        });

        TestWindow.Run(() =>
        {
            var box = new Checkbox();
            var on = new Switch();
            using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
                box.Root(Div().Size(16).Label("Box")),
                on.Root(Div().W(54).H(24).Label("On").Child(on.Thumb(Div().Size(20))))));
            w.Click(w.Get(Role.CheckBox));
            Add("Space flips a headless check box", Micro.Time(() => w.Key(Key.Space), 4000), "for comparison");
            w.Click(w.Get(Role.Switch));
            Add("Space flips a headless switch", Micro.Time(() => w.Key(Key.Space), 4000), "for comparison");
        });

        TestWindow.Run(() =>
        {
            var box = Signal(false);
            var on = Signal(false);
            using var w = new TestWindow(() => Mac(() => Div().FlexCol().Gap(8).Children(
                Skins.Mac.Mac.Checkbox("Box", box),
                Skins.Mac.Mac.Switch(on, "On"))));
            w.Click(w.Get(Role.CheckBox));
            Add("Space flips a Mac check box", Micro.Time(() => w.Key(Key.Space), 4000), "box restyled, its mark shown or hidden, frame");
            w.Click(w.Get(Role.Switch));
            Add("Space flips a Mac switch", Micro.Time(() => w.Key(Key.Space), 4000), "track's color and knob's move start, frame");
            Action flip = () =>
            {
                w.Key(Key.Space);
                for (int f = 0; f < 10; f++)
                {
                    w.Advance(TimeSpan.FromMilliseconds(1000 / 60.0));
                }
            };
            Add("a Mac switch flipped and its knob moved (11 frames)", Micro.Time(flip, 400), "the knob's layer moved in place each frame");
        });

        TestWindow.Run(() =>
        {
            var plain = Signal(1);
            var span = Signal(1);
            var group = new RadioGroup<int>(plain) { Orientation = Orientation.Horizontal };
            using var w = new TestWindow(() => Mac(() => Div().FlexCol().Gap(8).Children(
                group.Root(Div().FlexRow().Children(
                    group.Radio(0).Root(Div().W(60).H(24).Label("A")),
                    group.Radio(1).Root(Div().W(60).H(24).Label("B")),
                    group.Radio(2).Root(Div().W(60).H(24).Label("C")))),
                Skins.Mac.Mac.Segmented(span, [(0, "Day"), (1, "Week"), (2, "Month")]))));
            int i = 0;
            w.Click(w.Get(Role.RadioButton, "B"));
            Add("arrow key through a headless radio group of 3", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000), "for comparison");
            w.Click(w.Get(Role.RadioButton, "Week"));
            Add("arrow key through a Mac segmented control of 3", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000),
                "value set, two segments restyled, focus moved, frame");
        });

        TestWindow.Run(() =>
        {
            var value = Signal(50.0);
            var slider = new Iodine.Headless.CSUI.Slider(Signal(50.0));
            using var w = new TestWindow(() => Mac(() => Div().FlexCol().Gap(8).Children(
                slider.Root(Div().W(160).Child(slider.Control(Div().H(18).Child(slider.Track(Div().H(6).Children(
                    slider.Indicator(Div().H(6)), slider.Thumb(Div().W(20).H(16)))))))),
                Skins.Mac.Mac.Slider(value))));
            int i = 0;
            w.Click(w.QueryAll(Role.Slider)[0]);
            Add("arrow key steps a headless slider", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000), "for comparison");
            w.Click(w.QueryAll(Role.Slider)[1]);
            Add("arrow key steps a Mac slider", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Right : Key.Left), 4000),
                "value set, knob moved by a translation, indicator laid out, frame");
        });

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Mac(() => Div().FlexCol().Gap(8).Children(
                Skins.Mac.Mac.ProgressBar(static () => null),
                Skins.Mac.Mac.Spinner())));
            Action frame = () => w.Advance(TimeSpan.FromMilliseconds(1000 / 60.0));
            Add("a frame of a sweeping Mac progress bar, with a spinner turning", Micro.Time(frame, 4000),
                "the sweep's layer moved in place; the spinner turns every 7.5 frames");
        });

        TestWindow.Run(() =>
        {
            const int Count = 1000;
            var all = Enumerable.Range(1, Count).Select(static i => new Song(i, "Song " + i)).ToArray();
            var songs = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
            var plainSongs = new ListCollection<Song, int>(() => all, static s => s.Id, static s => s.Title);
            var plain = new ListBox<int>(plainSongs);
            using var w = new TestWindow(() => Mac(() => Div().FlexRow().Gap(8).Children(
                plain.Root(Div().W(200).H(300).OverflowYScroll().FlexCol()
                    .For(() => all, s => plain.Item(Div().H(24).Child(Text(s.Title)), s.Id))),
                Skins.Mac.Mac.List(songs, static s => Text(s.Title), label: "Songs").H(300))));
            int i = 0;
            w.Click(w.QueryAll(Role.Option, "Song 2")[0]);
            Add($"arrow key moves a headless list box of {Count:N0}, plainly styled", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000), "for comparison");
            w.Click(w.QueryAll(Role.Option, "Song 2")[1]);
            Add($"arrow key moves a Mac list of {Count:N0}", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000),
                "selection and focus moved, two rows restyled, frame");
        });

        TestWindow.Run(() =>
        {
            var open = Signal(false);
            using var w = new TestWindow(() => Mac(() => Div().FlexCol().Children(
                Skins.Mac.Mac.Popover(Skins.Mac.Mac.Button("Open"), static () => Text("Inside")),
                Skins.Mac.Mac.Alert(open, "Replace it?", "A file of that name exists.", [
                    new MacAlertButton("Replace", MacButtonRole.Default),
                    new MacAlertButton("Cancel", MacButtonRole.Cancel),
                ]))));
            var trigger = w.Get(Role.Button, "Open");
            var frame = TimeSpan.FromMilliseconds(1000 / 60.0);
            Action popover = () => { w.Click(trigger).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            Add("a Mac popover built on open, closed with Escape and removed (four frames)", Micro.Time(popover, 400, warmup: 40),
                "positioner, popup, arrow and content built, focus in and back", budget: 5_000);
            Action alert = () =>
            {
                open.Value = true;
                w.Draw();
                w.Key(Key.Enter);
                w.Advance(frame);
                w.Advance(frame);
            };
            Add("a Mac alert built on show, answered with Return and removed (four frames)", Micro.Time(alert, 400, warmup: 40),
                "backdrop, viewport, popup and two Mac buttons built, focus in and back", budget: 9_000);
        });

        TestWindow.Run(() =>
        {
            string[] titles = ["Small", "Medium", "Large", "Extra large", "Huge"];
            var plainItems = new ListCollection<string, string>(() => titles, static t => t, static t => t);
            var macItems = new ListCollection<string, string>(() => titles, static t => t, static t => t);
            var plainChosen = new SelectionModel<string>();
            var macChosen = new SelectionModel<string>();
            var start = new ChangeDetails(ChangeReason.None);
            plainChosen.Set(["Medium"], ref start);
            macChosen.Set(["Medium"], ref start);
            var select = new Select<string>(plainItems, plainChosen);
            using var w = new TestWindow(() => Mac(() => Div().FlexRow().Gap(8).Children(
                Div().Children(
                    select.Trigger(Div().H(24).Px(12).Label("Plain").Child(select.ValueText(Div()))),
                    select.Popover(() => Div().FlexCol().Py(5).For(() => titles, t => select.Item(Div().H(24).Px(12).Child(Text(t)), t)))),
                Skins.Mac.Mac.PopUpButton(macItems, macChosen))));
            var frame = TimeSpan.FromMilliseconds(1000 / 60.0);
            var plain = w.Get(Role.ComboBox, "Plain");
            Action open = () => { w.Click(plain).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            Add("a headless select of 5 pressed open and closed with Escape (four frames)", Micro.Time(open, 400, warmup: 40),
                "for comparison; its options are built as the trigger first takes focus, and kept");
            var mac = w.QueryAll(Role.ComboBox)[1];
            open = () => { w.Click(mac).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            Add("a Mac pop-up button of 5 pressed open and closed with Escape (four frames)", Micro.Time(open, 400, warmup: 40),
                "the menu placed over the button by the chosen title, focus in and back");
        });

        TestWindow.Run(() =>
        {
            (string Key, string Title)[] entries = [("cut", "Cut"), ("copy", "Copy"), ("paste", "Paste"), ("all", "Select All"), ("find", "Find")];
            var plainMenu = new Menu<string>(new ListCollection<(string Key, string Title), string>(() => entries, static e => e.Key, static e => e.Title));
            var macMenu = new Menu<string>(new ListCollection<(string Key, string Title), string>(() => entries, static e => e.Key, static e => e.Title));
            using var w = new TestWindow(() => Mac(() => Div().FlexRow().Gap(8).Children(
                Div().Children(
                    plainMenu.Trigger(Div().H(24).Px(12).Label("Plain").Child(Text("Plain"))),
                    plainMenu.Popover(() => Div().FlexCol().Py(5).For(() => entries, e => plainMenu.Item(Div().H(24).Px(12).Child(Text(e.Title)), e.Key)))),
                Skins.Mac.Mac.PullDownButton("Edit", macMenu, () =>
                [
                    Skins.Mac.Mac.MenuItem(macMenu, "cut", "secondary-x"), Skins.Mac.Mac.MenuItem(macMenu, "copy", "secondary-c"),
                    Skins.Mac.Mac.MenuItem(macMenu, "paste", "secondary-v"), Skins.Mac.Mac.MenuItem(macMenu, "all", "secondary-a"),
                    Skins.Mac.Mac.MenuItem(macMenu, "find", "secondary-f"),
                ]))));
            var frame = TimeSpan.FromMilliseconds(1000 / 60.0);
            var plain = w.Get(Role.Button, "Plain");
            var mac = w.Get(Role.Button, "Edit");
            Action open = () => { w.Click(plain).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            Add("a headless menu of 5 built on open, closed with Escape and removed (four frames)", Micro.Time(open, 400, warmup: 40),
                "for comparison", budget: 6_000);
            open = () => { w.Click(mac).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            Add("a Mac pull-down of 5 with shortcuts built on open, closed with Escape and removed (four frames)", Micro.Time(open, 400, warmup: 40),
                "menu surface, rows and shortcut glyphs built, focus in and back", budget: 10_000);
            int i = 0;
            w.Click(plain);
            w.Key(Key.Down);
            Add("arrow key moves a headless menu's highlight", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000), "for comparison");
            w.Key(Key.Escape);
            w.Advance(frame);
            w.Click(mac);
            w.Key(Key.Down);
            Add("arrow key moves a Mac menu's highlight", Micro.Time(() => w.Key(i++ % 4 < 2 ? Key.Down : Key.Up), 4000),
                "focus moved, two rows restyled in the accent color, frame");
        });

        TestWindow.Run(() =>
        {
            (string Key, string Title)[] entries = [("new", "New Card"), ("paste", "Paste"), ("all", "Select All"), ("delete", "Delete")];
            var board = new ContextMenu<string>(new ListCollection<(string Key, string Title), string>(() => entries, static e => e.Key, static e => e.Title));
            using var w = new TestWindow(() => Mac(() => Skins.Mac.Mac.ContextMenu(Div().Size(200).Label("Board").Focusable(), board, () =>
            [
                Skins.Mac.Mac.MenuItem(board, "new", "secondary-n"), Skins.Mac.Mac.MenuItem(board, "paste", "secondary-v"),
                Skins.Mac.Mac.MenuSeparator(board), Skins.Mac.Mac.MenuItem(board, "all", "secondary-a"),
                Skins.Mac.Mac.MenuItem(board, "delete", "backspace"),
            ])));
            var frame = TimeSpan.FromMilliseconds(1000 / 60.0);
            var area = w.Get(Role.Group, "Board");
            Action open = () => { w.Click(area, MouseButton.Right).Key(Key.Escape); w.Advance(frame); w.Advance(frame); };
            Add("a Mac context menu of 4 built on a right press, closed with Escape and removed (four frames)", Micro.Time(open, 400, warmup: 40),
                "placed at the pointer, holding the window while open", budget: 9_000);
        });

        TestWindow.Run(() =>
        {
            string[] cities = ["Amsterdam", "Berlin", "Lisbon", "London", "Osaka", "Paris", "Seoul", "Zürich"];
            var plainItems = new ListCollection<string, string>(() => cities, static c => c, static c => c);
            var macItems = new ListCollection<string, string>(() => cities, static c => c, static c => c);
            var ac = new Autocomplete<string>(plainItems) { Mode = AutocompleteMode.None };
            var city = Signal("");
            using var w = new TestWindow(() => Mac(() => Div().FlexRow().Gap(8).Children(
                Div().Children(
                    ac.Input(TextField().W(200).Label("Plain")),
                    ac.Popover(() => Div().FlexCol().Py(5).For(() => cities, c => ac.Item(Div().H(24).Px(12).Child(Text(c)), c)), keepMounted: true)),
                Skins.Mac.Mac.ComboBox(macItems, city, "City"))));
            int i = 0;
            w.Click(w.Get(Role.ComboBox, "Plain"));
            Action type = () => { if (i++ % 2 == 0) { w.Type("a"); } else { w.Key(Key.Backspace); } };
            Add("a letter typed into a headless autocomplete of 8, or erased", Micro.Time(type, 4000), "for comparison", budget: 64);
            w.Click(w.Get(Role.ComboBox, "City"));
            Add("a letter typed into a Mac combo box of 8, or erased", Micro.Time(type, 4000),
                "one string for the text, the list opened, frame", budget: 64);
        });

        Windows(Add);
        WindowsTables(Add);
        Linux(Add);
        Phone(Add);
        Screens(Add);

        var md = new System.Text.StringBuilder();
        md.AppendLine($"Skins · .NET {Environment.Version}");
        md.AppendLine();
        md.AppendLine("| operation | median µs | allocated per op | note |");
        md.AppendLine("|---|---:|---:|---|");
        foreach (var r in rows)
        {
            md.AppendLine($"| {r.Name} | {r.Us:0.000} | {r.Bytes} B | {r.Note} |");
        }

        Console.WriteLine();
        Console.Write(md);
        Directory.CreateDirectory(o.OutDir);
        File.WriteAllText(Path.Combine(o.OutDir, "skins.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "skins.md")}");
        if (!o.AllocCheck)
        {
            return true;
        }

        foreach (var line in over)
        {
            Console.WriteLine("ALLOCATED " + line);
        }

        Console.WriteLine(over.Count == 0 ? $"alloc-check: {rows.Count} rows within budget" : $"alloc-check: {over.Count} rows over budget");
        return over.Count == 0;
    }
}
