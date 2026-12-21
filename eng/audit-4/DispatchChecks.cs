using Iodine.CSUI;
using Iodine.CSUI.Testing;

using C = Iodine.CSUI.Components;
using Select = Iodine.Headless.CSUI.Components.Select<string>;
using Rows = Iodine.CSUI.Components.VirtualList<string>;
using static Iodine.CSUI.UI;

namespace Audit;

static class DispatchChecks
{
    static void Require(bool passed, string what)
    {
        if (!passed) throw new InvalidOperationException(what);
    }

    public static int Run(string[] args)
    {
        if (args is not ["check"] and not ["check", _]) throw new ArgumentException("Use check [output-folder]");
        var output = args.Length == 2 ? Directory.CreateDirectory(args[1]).FullName : null;
        Journey(output);
        TestWindow.Run(() => Layout(output));
        TestWindow.Run(() => LargeText(output));
        TestWindow.Run(Keys);
        TestWindow.Run(Reset);
        foreach (bool recycle in new[] { false, true })
        foreach (bool align in new[] { false, true })
        {
            TestWindow.Run(() => Popup(recycle, align, reopen: false));
            TestWindow.Run(() => Popup(recycle, align, reopen: true));
        }
        return 0;
    }

    static void Settle(TestWindow w) => w.Draw().Advance(TimeSpan.FromMilliseconds(500)).Draw();

    static TestWindow Open() => new(new Dispatch().Build, new Size(850, 580), 1);

    static void Journey(string? output)
    {
        var story = new TestScenario("dispatch-v1") { IncludeAccessibility = true }
            .Step("submit", w => w.Click(w.Get(Role.Button, "Assign berth")))
            .Step("errors", w =>
            {
                var field = w.Get(Role.TextField, "Duty officer");
                Require(field.Node.IsFocused && field.Description == "Enter your name", "error and focus");
                Require(w.Get(Role.ComboBox, "Destination").Description == "Choose a berth", "picker error");
            })
            .Step("officer", w => w.Type("Ada").Tab())
            .Step("open", w =>
            {
                Require(w.Get(Role.ComboBox, "Destination").Node.IsFocused, "Tab to picker");
                w.Key(Key.Down).Key(Key.End);
                Settle(w);
                var list = w.Get(Role.ListBox, "Destination");
                var option = w.Get(Role.Option, "Pier 1000");
                Require(w.Get(Role.ComboBox, "Destination").Controls?.Node == list.Node, "list relation");
                Require(option.Node.IsFocused && option.Bounds.Bottom <= list.Bounds.Bottom + 1, "End reveals last");
                Require(w.QueryAll(Role.Option).Count < 50, "windowed options");
            })
            .Step("cancel", w =>
            {
                w.Key(Key.Escape);
                Settle(w);
                var box = w.Get(Role.ComboBox, "Destination");
                Require(box.Node.IsFocused && box.Value == "Choose a berth" && w.Query(Role.ListBox) is null, "cancel");
            })
            .Step("choose", w =>
            {
                w.Key(Key.Down);
                Settle(w);
                Require(w.Get(Role.ComboBox, "Destination").Node.IsFocused, "CHANGED: remove the extra Down if reopen is fixed");
                w.Key(Key.Down).Key(Key.End).Key(Key.Enter);
                Settle(w);
                var box = w.Get(Role.ComboBox, "Destination");
                Require(box.Node.IsFocused && box.Value == "Pier 1000" && !box.Has(AccessStates.Invalid), "selection");
            })
            .Step("assign", w =>
            {
                w.Click(w.Get(Role.Button, "Assign berth"));
                Settle(w);
                w.Get(Role.Status, "Pier 1000 / Ada");
            })
            .Step("reset", w =>
            {
                w.Click(w.Get(Role.Button, "Reset"));
                Require(w.Get(Role.TextField, "Duty officer").Value == "", "clear officer");
                Require(w.Get(Role.ComboBox, "Destination").Value == "Choose a berth", "clear picker");
                w.Get(Role.Status, "Pier 1000 / Ada");
            });
        string report = "";
        story.Run(Open, json =>
        {
            report = json;
            if (output != null) File.WriteAllText(Path.Combine(output, "run.json"), json);
        });
        story.Replay(Open, report, json =>
        {
            if (output != null) File.WriteAllText(Path.Combine(output, "replay.json"), json);
        });
        Console.WriteLine("Dispatch assign, reset and replay");
    }

    static void Layout(string? output)
    {
        using var w = Open();
        var officer = w.Get(Role.TextField, "Duty officer").Node;
        var heading = w.Get(Role.Heading, "Silver Petrel").Node;
        var night = w.Get(Role.Button, "Night watch").Node;
        void Capture(string name)
        {
            if (output is null) return;
            w.CheckContrast();
            w.Picture().Save(Path.Combine(output, name + ".png"));
        }
        Capture("day");
        w.Click(night);
        Settle(w);
        Capture("night");
        w.Click(officer).Type("Rina");
        officer.Select(1, 3);
        for (int i = 0; i <= 108; i++)
        {
            int width = 320 + Math.Abs(i - 54) * 10;
            w.Resize(new Size(width, 940));
            var box = officer.WindowBounds().Box;
            Require(officer.IsFocused && officer.Selection == (1, 3), $"selection at {width}");
            Require(box.X >= 0 && box.Right <= width, $"input at {width}");
            Require((box.X > heading.WindowBounds().Box.X + 80) == (width >= 680), $"columns at {width}");
            if (i == 54) Capture("narrow");
        }
        w.CheckAllocations(i => w.Resize(new Size(i % 2 == 0 ? 640 : 740, 940)), steps: 200);
        Console.WriteLine("Dispatch width sweep and breakpoint 0 B");
    }

    static void LargeText(string? output)
    {
        Preferences.TextScale = 2;
        Preferences.IncreaseContrast = true;
        Preferences.ReduceMotion = true;
        using var w = new TestWindow(() => Provide(ReadingDirection, TextDirection.RightToLeft, new Dispatch().Build),
            new Size(360, 1250), 1);
        w.Click(w.Get(Role.Button, "Assign berth"));
        Settle(w);
        foreach (var control in w.Tree.All.Where(n => n.Role is Role.ComboBox or Role.Button or Role.TextField))
        {
            Require(control.Name.Length > 0 && control.Bounds.X >= 0 && control.Bounds.Right <= 360,
                $"large RTL {control.Role} {control.Name} {control.Bounds}");
        }
        Require(w.Get(Role.TextField, "Duty officer").Node.IsFocused, "large text validation");
        if (output != null)
        {
            w.Picture().Save(Path.Combine(output, "large.png"));
            w.CheckContrast();
        }
        Console.WriteLine("Dispatch large text, RTL, high contrast and reduced motion");
    }

    static void Keys()
    {
        using var w = Open();
        w.Get(Role.ComboBox, "Destination").Node.Focus();
        w.Key(Key.Down);
        Settle(w);
        var first = w.Get(Role.Option, "Pier 001").Node;
        var second = w.Get(Role.Option, "Pier 002").Node;
        Require(first.IsFocused, "first option initially focused");
        w.CheckAllocations(i =>
        {
            bool down = i % 2 == 0;
            w.Key(down ? Key.Down : Key.Up);
            Require((down ? second : first).IsFocused, "arrow did not move focus");
        }, steps: 200);
        Console.WriteLine("Dispatch open-list arrows 0 B");
    }

    static void Reset()
    {
        var value = Signal("");
        Form form = null!;
        using var w = new TestWindow(() => C.Form.Root(Div().FlexCol(), () =>
        {
            form = C.Form.Current!;
            return C.FormField.Root("name", () => C.FormField.Control(TextField(value), () => value.Value));
        }));
        w.Click(w.Get(Role.TextField)).Type("Ada");
        var field = form.FieldNamed("name")!;
        Require(field.IsDirty, "typed value dirty");
        form.Reset();
        w.Draw();
        Require(!field.IsDirty && value.Value == "Ada", "verify guide if reset starts restoring values");
        Console.WriteLine("GAP reset without OnReset keeps the new value and clears dirty");
    }

    static void Popup(bool recycle, bool align, bool reopen)
    {
        string[] names = [.. Enumerable.Range(1, 48).Select(i => i.ToString())];
        var data = new ListCollection<string, string>(() => names, s => s, s => s);
        var height = Signal(28f);
        var width = Signal(160f);
        Node Row() => Div().MinH(() => height.Value).FlexRow().ItemsCenter();
        Node List()
        {
            if (!recycle)
            {
                return Select.List(Div().H(240).FlexCol().OverflowYScroll().Children(
                    [.. names.Select(s => Select.Item(Row().FlexNone().Child(Select.ItemText(Text(s))), s))]));
            }
            var view = Rows.Root(() => names, 28, () =>
                Select.Item(Row().Child(Select.ItemText(Text(() => Rows.Required.Item))), static (string n) => n));
            Select.Current!.Layout = view;
            return Select.List(view.Node).H(240);
        }
        using var w = new TestWindow(() => Select.Root(data, () => Div().FlexCol().P(100).Children(
            Select.Trigger(Div().Label("Number").W(160).H(36).Child(Select.ValueText(Div(), "Pick"))),
            Select.Popover(() => Div().W(() => width.Value).Child(List()))), alignItemWithTrigger: align), new Size(760, 600), 1);
        bool Visible()
        {
            var box = w.Get(Role.ListBox).Bounds;
            var last = w.Get(Role.Option, "48");
            Require(last.Node.IsFocused, "focus on last row");
            return last.Bounds.Y >= box.Y - 1 && last.Bounds.Bottom <= box.Bottom + 1;
        }
        string id = $"virtual={recycle} align={align}";
        if (reopen)
        {
            var trigger = w.Get(Role.ComboBox).Node;
            trigger.Focus();
            w.Key(Key.Down);
            Settle(w);
            Require(w.Get(Role.Option, "1").Node.IsFocused, "first open");
            w.Key(Key.Escape);
            Settle(w);
            Require(trigger.IsFocused && w.Query(Role.ListBox) is null, "closed");
            w.Key(Key.Down);
            Settle(w);
            Require(w.Query(Role.ListBox) != null && trigger.IsFocused, $"CHANGED: reopen focus {id}");
            w.Key(Key.End);
            Settle(w);
            Require(trigger.IsFocused, "CHANGED: End on reopen");
            width.Value = 164;
            Settle(w);
            Require(w.Get(Role.Option, "1").Node.IsFocused, "width control");
            Console.WriteLine($"GAP reopen {id} focus moves only after the width changes");
            return;
        }
        w.Click(w.Get(Role.ComboBox)).Key(Key.End);
        Settle(w);
        Require(Visible(), "last row initially visible");
        height.Value = 48;
        Settle(w);
        bool after = Visible();
        w.Key(Key.Up).Key(Key.End);
        Settle(w);
        Require(!after, $"CHANGED: focus after density change {id}");
        Require(Visible(), "navigation restores visibility");
        Console.WriteLine($"GAP density {id} focused option outside list after growth");
    }
}
