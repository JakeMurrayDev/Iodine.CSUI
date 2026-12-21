using Iodine.CSUI;
using Iodine.CSUI.Testing;

using Bridge = Iodine.CSUI.Bridge;
using Charter = Iodine.CSUI.Charter;

static class Samples
{
    static void Require(bool passed, string what)
    {
        if (!passed) throw new InvalidOperationException(what);
    }

    static void Main(string[] args)
    {
        var output = args.Length == 1 ? Directory.CreateDirectory(args[0]).FullName : null;
        TestWindow.Run(() => Workspace(output));
        TestWindow.Run(() => Booking(output));
    }

    static void Settle(TestWindow w) => w.Draw().Advance(TimeSpan.FromMilliseconds(500)).Draw();

    static bool Visible(TestWindow w, string item)
    {
        var list = w.Get(Role.ListBox).Bounds;
        var lit = w.QueryAll(Role.Option).Single(o => (o.Node.States & NodeStates.Highlighted) != 0);
        Require(lit.Node.IsFocused, "highlight holds focus");
        Require(lit.Name == item, $"highlight expected {item}, got {lit.Name}");
        Console.WriteLine($"{item} list {list.Y}..{list.Bottom}, highlighted {lit.Bounds.Y}..{lit.Bounds.Bottom}, focused={lit.Node.IsFocused}");
        return lit.Bounds.Y >= list.Y - 1 && lit.Bounds.Bottom <= list.Bottom + 1;
    }

    static void Capture(TestWindow w, string? output, string key)
    {
        var box = w.Get(Role.ListBox);
        Require(box.Name == "" && box.Parent?.Name == (key.StartsWith("boat-", StringComparison.Ordinal) ? "Boat" : "Berth"),
            "CHANGED: review popup and list names");
        if (output is null) return;
        File.WriteAllText(Path.Combine(output, key + ".txt"), w.Snapshot());
        w.Picture().Save(Path.Combine(output, key + ".png"));
        w.CheckContrast();
    }

    static void Workspace(string? output)
    {
        var app = new Bridge.BridgeApp();
        using var w = new TestWindow(app.Build, new Size(1200, 760), 1);
        void Pick(int id)
        {
            var change = new ChangeDetails(ChangeReason.None);
            app.Selection.Replace(id, ref change);
            w.Draw();
        }

        Pick(4);
        var first = app[4].Berth;
        var combo = w.Get(Role.ComboBox, "Berth").Node;
        w.Click(combo).Key(Key.End);
        Settle(w);
        Require(Visible(w, "48"), "End reaches last option");
        foreach (var look in new[] { Bridge.Treatments.Desk, Bridge.Treatments.Night, Bridge.Treatments.Deck })
        {
            app.Treatment.Value = look;
            Settle(w);
            bool visible = Visible(w, "48");
            if (look == Bridge.Treatments.Deck)
            {
                Require(!visible, "CHANGED: check whether Deck now keeps focus in view");
                Console.WriteLine("GAP berth.focus-after-density");
            }
            else Require(visible, "highlight clipped after colour change");
            Capture(w, output, "berth-" + look.Name);
        }
        w.Key(Key.Enter);
        Settle(w);
        Require(app[4].Berth == 48 && combo.IsFocused, "commit berth and return focus");
        Pick(5);
        Require(!combo.IsAlive, "old picker released");
        w.Click(w.Get(Role.ComboBox, "Berth")).Key(Key.Home).Key(Key.Enter);
        Settle(w);
        Require(app[5].Berth == 1 && app[4].Berth == 48, "independent ships");
        Console.WriteLine($"Bridge berth {first} -> 48, second ship -> 1");
        app.Treatment.Value = Bridge.Treatments.Desk;
        Settle(w);
        Measure("rebuild ship details", i => Pick(4 + i % 2));
        w.CheckAllocations(i => w.Resize(new Size(i % 2 == 0 ? 700 : 820, 760)), steps: 200);
        Console.WriteLine("Bridge resize 0 B");
    }

    static void Booking(string? output)
    {
        var app = new Charter.CharterApp(today: static () => new DateOnly(2027, 4, 1));
        app.Open.Value = ["Voyage", "Skipper"];
        using var w = new TestWindow(app.Build, new Size(1080, 800), 1);
        Settle(w);
        var boat = app.Form.FieldNamed("boat")!;
        Require(boat.Focus(), "focus boat");
        Settle(w);
        w.Key(Key.Down).Key(Key.End);
        Settle(w);
        Require(Visible(w, "Albatross sleeps 12, €720"), "boat in view");
        foreach (var look in new[] { Charter.Treatments.Chart, Charter.Treatments.Watch })
        {
            app.Treatment.Value = look;
            Settle(w);
            Require(Visible(w, "Albatross sleeps 12, €720"), "boat in view");
            Capture(w, output, "boat-" + look.Name);
        }
        w.Key(Key.Enter);
        Settle(w);
        Require(app.Answers.Chosen?.Name == "Albatross" && w.Get(Role.ComboBox, "Boat").Node.IsFocused, "boat commit");
        var previous = app.Form.FieldNamed("certificate")!;
        app.Answers.Skippers.Value = false;
        Settle(w);
        Require(app.Form.FieldNamed("certificate") is null, "field detached");
        app.Answers.Skippers.Value = true;
        Settle(w);
        var current = app.Form.FieldNamed("certificate")!;
        Require(current != previous && current.Focus(), "new field");
        Settle(w);
        w.Key(Key.Down).Key(Key.End);
        Settle(w);
        Require(Visible(w, "Yachtmaster Ocean"), "certificate in view");
        w.Key(Key.Enter);
        Settle(w);
        Require(Charter.Answers.Picked(app.Answers.Certificate) == "Yachtmaster Ocean", "certificate commit");
        Console.WriteLine("Charter boat and remounted certificate selected");
        Measure("remount certificate section", _ =>
        {
            app.Answers.Skippers.Value = false;
            w.Draw();
            app.Answers.Skippers.Value = true;
            w.Draw();
        });
        w.CheckAllocations(i => app.Treatment.Value = i % 2 == 0 ? Charter.Treatments.Chart : Charter.Treatments.Watch, steps: 200);
        Console.WriteLine("Charter theme 0 B");
    }

    static void Measure(string what, Action<int> step)
    {
        const int steps = 100;
        for (int i = 0; i < steps; i++) step(i);
        for (int batch = 0; batch < 3; batch++)
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < steps; i++) step(i);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Console.WriteLine($"{what} {bytes / (double)steps:F1} B/op");
        }
    }
}
