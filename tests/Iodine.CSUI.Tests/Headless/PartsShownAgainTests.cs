using AwesomeAssertions;

using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.Tests.TeardownTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A headless part an app keeps works as it did at first once its page, or its window, has gone and come back, in two windows
/// at once, and leaves nothing each time.
/// </summary>
public class PartsShownAgainTests
{
    static ((int, int, int) Graph, int Nodes, int Boundaries) Counts() =>
        (Reactive.LiveCounts, UiStore.Current.LiveCounts.Nodes, UiStore.Current.Boundaries.Count);

    static ListCollection<string, string> Names(params string[] names) => new(() => names, static n => n, static n => n);

    static Node Row(string text) => Div().W(120).H(24).Child(Text(text));

    public static TheoryData<string> Kinds => ["menu", "filter", "select", "combobox", "tabs", "table", "calendar", "nav", "dialog", "accordion", "meter", "toasts", "list"];

    static Func<Node> Part(string kind)
    {
        switch (kind)
        {
            case "menu":
                {
                    var menu = new Menu<string>(Names("Cut", "Copy", "Share"));
                    var share = new Menu<string>(Names("Email", "Link")) { Parent = menu };
                    return () => Div().FlexCol().Children(
                        menu.Trigger(Div().W(80).H(30).Label("Edit")),
                        menu.Popover(() => Div().W(160).FlexCol().Children(
                            menu.Item(Row("Cut"), "Cut"),
                            menu.Item(Row("Copy"), "Copy"),
                            share.Trigger(menu.Item(Row("Share"), "Share")),
                            share.Popover(() => Div().W(140).FlexCol().Children(share.Item(Row("Email"), "Email"), share.Item(Row("Link"), "Link"))))));
                }

            case "filter":
                {
                    string[] names = ["Cut", "Copy", "Paste"];
                    var menu = new Menu<string>(Names(names)) { Filter = new MenuFilter() };
                    return () => Div().FlexCol().Children(
                        menu.Trigger(Div().W(80).H(30).Label("Commands")),
                        menu.Popover(() => Div().W(220).FlexCol().Children(
                            menu.Input(TextField()).H(24).Label("Search"),
                            menu.Empty(Div().H(24).Child(Text("None"))),
                            menu.List(Div().FlexCol().Children([.. names.Select(n => menu.Item(Row(n), n))])))));
                }

            case "select":
                {
                    string[] names = ["Apple", "Banana", "Cherry"];
                    var select = new Select<string>(Names(names));
                    return () => Div().FlexCol().Children(
                        select.Label(Div().Child(Text("Fruit"))),
                        select.Trigger(Div().W(160).H(30).Child(select.ValueText(Div(), placeholder: "Pick"))),
                        select.Popover(() => Div().W(180).FlexCol().Children(
                            select.List(Div().MaxH(600).FlexCol().Children([.. names.Select(n => select.Item(Div().W(140).H(24).Child(select.ItemText(Div().Child(Text(n)))), n))])))));
                }

            case "combobox":
                {
                    string[] names = ["Apple", "Apricot", "Banana"];
                    var box = new Combobox<string>(Names(names));
                    return () => Div().FlexCol().Children(
                        box.Label(Div().Child(Text("Fruit"))),
                        box.InputGroup(Div().W(260).H(32).FlexRow().Children(
                            box.Input(TextField()).Flex1().H(24),
                            box.Clear(Div().W(20).H(20).Child(Text("x"))),
                            box.Trigger(Div().W(20).H(20).Child(Text("v"))))),
                        box.Popover(() => Div().W(220).FlexCol().Children(
                            box.Empty(Div().H(24).Child(Text("None"))),
                            box.List(Div().MaxH(400).FlexCol().Children([.. names.Select(n => box.Item(Row(n), n))])))));
                }

            case "tabs":
                {
                    var tabs = new Tabs<string>("a");
                    return () =>
                    {
                        var list = tabs.List(Div().FlexRow().H(20));
                        var body = Div().FlexCol().H(40);
                        foreach (string v in new[] { "a", "b", "c" })
                        {
                            list.Child(tabs.Tab(Div().Size(20).Label(v), v));
                            tabs.Panel(body, v, () => TextField().H(20).Label("in " + v), v == "b" ? PanelMount.OnceSelected : PanelMount.WhileSelected);
                        }

                        return tabs.Root(Div().FlexCol().Children(list.Child(tabs.Indicator(Div().Bottom(0).H(2))), body));
                    };
                }

            case "table":
                {
                    var people = Signal<IReadOnlyList<string>>(["Ann", "Bob", "Cid"]);
                    var rows = new ListCollection<string, string>(() => people.Value, static n => n, static n => n);
                    var table = new Table<string>(rows, new SelectionModel<string>(SelectionMode.Multiple));
                    table.Editable("name", id =>
                    {
                        var draft = Signal(id);
                        return new TableCellEditor(TextField(draft).Label("Editor"), () => null);
                    });
                    return () => table.Root(Div().W(300).FlexCol().Children(
                        table.Header(Div().FlexRow().H(20)).Children(
                            table.Column(Div().W(30), "box").Child(table.SelectAllBox(Div().Size(16))),
                            table.Column(Div().W(100), "name").Child(Text("Name"))),
                        Div().FlexCol().H(80).For(() => people.Value, p => table.Row(Div().H(20).FlexRow().Children(
                            table.Cell(Div().W(30), "box").Child(table.SelectionBox(Div().Size(16), p)),
                            table.RowHeader(Div().W(100), "name").Child(Text(p))), p)),
                        table.Editor(static () => Div(), () => Text(() => table.EditProblem ?? ""))).Label("People"));
                }

            case "calendar":
                {
                    var calendar = new Calendar(Signal<DateOnly?>(new DateOnly(2027, 1, 13)));
                    return () => calendar.Root(Div().FlexCol().W(280)).Children(
                        calendar.Previous(Div().Size(24).Label("Back")),
                        calendar.Title(Div().Child(Text(calendar.WriteTitle)), zooms: true),
                        calendar.Next(Div().Size(24).Label("On")),
                        calendar.Days(Div().FlexCol(), static d => Div().Size(20).Child(Text(d.WriteNumber))));
                }

            case "nav":
                {
                    var nav = new NavigationMenu();
                    return () =>
                    {
                        var products = nav.Item(() => Div().W(300).H(60).FlexCol().Child(nav.Link(Div().W(100).H(24).Label("Phones"), static _ => { })));
                        var docs = nav.Item(() => Div().W(200).H(40).FlexCol().Child(nav.Link(Div().W(100).H(24).Label("Guides"), static _ => { })));
                        return nav.Root(Div().FlexCol().Child(nav.List(Div().FlexRow().Children(
                            products.Root(Div().Child(products.Trigger(Div().W(100).H(30).Label("Products")))),
                            docs.Root(Div().Child(docs.Trigger(Div().W(100).H(30).Label("Docs"))))))));
                    };
                }

            case "dialog":
                {
                    var dialog = new Dialog();
                    return () => Div().FlexCol().Children(
                        dialog.Trigger(Div().W(80).H(30).Label("Ask")),
                        dialog.Portal(() => dialog.Popup(Div().Fixed().Left(100).Top(100).W(240).FlexCol().Children(
                            dialog.Title(Text("Sure")), TextField().H(20).Label("Why"), dialog.Close(Div().W(40).H(20).Label("Done"))))));
                }

            case "accordion":
                {
                    var faq = new Accordion<string>();
                    return () =>
                    {
                        var root = faq.Root(Div().W(200).FlexCol());
                        foreach (string v in new[] { "a", "b" })
                        {
                            var item = faq.Item(v);
                            root.Child(item.Root(Div().Children(item.Header(Div().Child(item.Trigger(Div().W(40).H(20).Label(v)))), item.Panel(Div(), () => Div().Child(Row("in " + v))))));
                        }

                        return root;
                    };
                }

            case "meter":
                {
                    var level = Signal(3.0);
                    var meter = new Meter(() => level.Value) { Max = 10 };
                    var progress = new Progress(() => level.Value);
                    return () => Div().FlexCol().Children(
                        meter.Root(Div().W(50).H(10)).Label("Level"),
                        progress.Root(Div().W(50).H(10)).Label("Done"),
                        Text(() => meter.Text + progress.Text),
                        Div().W(50).H(20).Label("More").OnClick(_ => level.Value++));
                }

            case "toasts":
                {
                    var toasts = new Toasts();
                    int n = 0;
                    return () => Div().FlexCol().Children(
                        Div().W(50).H(20).Label("Say").OnClick(_ => toasts.Add(new ToastOptions { Title = $"Said {++n}" })),
                        toasts.Viewport(Div().Fixed().Left(300).Top(100).W(300).FlexCol(), t => toasts.Root(t, Div().W(300).H(60).FlexRow().Children(
                            toasts.Title(t), toasts.Close(t, Div().W(20).H(20).Label("Close"))))));
                }

            default:
                {
                    string[] names = ["One", "Two", "Three"];
                    var list = new SelectableList<string>(Names(names), new SelectionModel<string>(SelectionMode.Multiple));
                    return () => list.Root(Div().W(100).FlexCol().Children([.. names.Select(n => list.Row(Row(n), n))])).Label("Names");
                }
        }
    }

    static readonly Key[] Pressed = [Key.Down, Key.Up, Key.Enter, Key.Escape, Key.Tab, Key.Space, Key.Right, Key.Left, Key.Home, Key.End, Key.F2, Key.Backspace];

    static void Use(TestWindow w, Random random, bool tabs = true)
    {
        switch (random.Next(7))
        {
            case 0 or 1 or 2:
                List<Node> nodes = [];
                void Walk(AccessNode at)
                {
                    if (at.Node.IsAlive && at.Role is not (Role.Window or Role.Group))
                    {
                        nodes.Add(at.Node);
                    }

                    foreach (var child in at.Children)
                    {
                        Walk(child);
                    }
                }

                Walk(w.Tree.Root);
                if (nodes.Count > 0)
                {
                    var b = nodes[random.Next(nodes.Count)].WindowBounds().Box;
                    _ = w.Click(new Point(b.X + b.Width / 2, b.Y + b.Height / 2));
                }

                break;
            case 3 or 4:
                var key = Pressed[random.Next(Pressed.Length)];
                _ = w.Key(tabs || key != Key.Tab ? key : Key.Down);
                break;
            case 5:
                _ = w.Type("a");
                break;
            default:
                _ = w.Advance(TimeSpan.FromMilliseconds(random.Next(700)));
                break;
        }
    }

    static string At(Exception e) => e.ToString() is var t && t.Length > 1500 ? t[..1500] : e.ToString();

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_part_made_in_a_branch_switched_off_and_on_leaves_nothing(string kind)
    {
        List<string> wrong = [];
        for (int seed = 0; seed < 4 && wrong.Count < 3; seed++)
        {
            int of = seed;
            var error = Caught(() => Ends(() =>
            {
                var random = new Random(of);
                var before = Counts();
                var on = Signal(true);
                int where = random.Next(3);
                var kept = where == 2 ? Part(kind) : null;
                var w = new TestWindow(() =>
                {
                    var around = where == 1 ? Part(kind) : kept;
                    return Div().SizeFull().P(40).FlexCol().Children(Div().H(20).Focusable().Label("Before"))
                        .Show(() => on.Value, () => (around ?? Part(kind))());
                }, new Size(800, 600));
                List<int> sizes = [], trees = [];
                for (int round = 0; round < 40; round++)
                {
                    on.Value = true;
                    w.Draw();
                    for (int i = random.Next(8); i > 0; i--)
                    {
                        Use(w, random);
                        w.Window.CheckInvariants();
                    }

                    on.Value = false;
                    w.Draw().Advance(TimeSpan.FromSeconds(20)).Draw();
                    w.Window.CheckInvariants();
                    var now = (Reactive.LiveCounts.Nodes, UiStore.Current.LiveCounts.Nodes);
                    sizes.Add(now.Item1);
                    trees.Add(now.Item2);
                    if (round == 39 && (sizes.Skip(30).Min() > sizes.Take(20).Max() + 8 || trees.Skip(30).Min() > trees.Take(20).Max() + 8))
                    {
                        throw new InvalidOperationException($"grows, made {where}: to {now}: {string.Join(" ", sizes)}");
                    }
                }

                on.Value = random.Next(2) == 0;
                w.Draw();
                w.Dispose();
                Graph.Current.Validate();
                if (Counts() != before)
                {
                    throw new InvalidOperationException($"leaves, made {where}: {before} to {Counts()}");
                }
            }));
            if (error is not null)
            {
                wrong.Add($"seed {of}: {At(error)}");
            }
        }

        wrong.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_part_shown_in_two_windows_works_on_in_the_one_left(string kind)
    {
        List<string> wrong = [];
        for (int seed = 0; seed < 12 && wrong.Count < 3; seed++)
        {
            int of = seed;
            var error = Caught(() => Ends(() =>
            {
                var random = new Random(of);
                var before = Counts();
                var build = Part(kind);
                List<TestWindow> open = [];
                for (int step = 0; step < 40; step++)
                {
                    int what = random.Next(12);
                    if (open.Count == 0 || (what == 0 && open.Count < 3))
                    {
                        open.Add(new TestWindow(() => Div().SizeFull().P(40).FlexCol().Child(build()), new Size(800, 600)));
                    }
                    else if (what == 1)
                    {
                        int at = random.Next(open.Count);
                        open[at].Dispose();
                        open.RemoveAt(at);
                    }
                    else if (what == 2)
                    {
                        open[random.Next(open.Count)].Window.Rebuild();
                    }
                    else
                    {
                        Use(open[random.Next(open.Count)], random);
                    }

                    foreach (var w in open)
                    {
                        w.Draw();
                        w.Window.CheckInvariants();
                    }
                }

                foreach (var w in open)
                {
                    w.Dispose();
                }

                Graph.Current.Validate();
                if (Counts() != before)
                {
                    throw new InvalidOperationException($"leaves: {before} to {Counts()}");
                }
            }));
            if (error is not null)
            {
                wrong.Add($"seed {of}: {At(error)}");
            }
        }

        wrong.Should().BeEmpty();
    }

    public static TheoryData<string, string> Shows
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (string kind in new[] { "menu", "filter", "select", "combobox", "table", "calendar", "nav", "dialog", "accordion", "meter", "toasts", "list" })
            {
                foreach (string how in new[] { "branch", "window", "rebuild", "second window", "model and branch", "branch in window" })
                {
                    data.Add(kind, how);
                }
            }

            return data;
        }
    }

    static List<string> Played(string kind, string how, int seed, bool again)
    {
        var random = new Random(seed);
        List<string> seen = [];
        var on = Signal(true);
        Func<Node>? kept = how is "branch in window" ? null : Part(kind);
        Node App()
        {
            var part = kept ?? Part(kind);
            return Div().SizeFull().P(40).FlexCol().Children(Div().H(20).Focusable().Label("Before")).Show(() => on.Value, part);
        }

        TestWindow New() => new(App, new Size(800, 600));
        void Warm(TestWindow at)
        {
            at.Draw();
            if (kind is "menu" or "filter" or "select" or "combobox" or "nav" or "dialog")
            {
                foreach (var role in new[] { Role.Button, Role.ComboBox })
                {
                    if (at.QueryAll(role).FirstOrDefault() is { } trigger)
                    {
                        _ = at.Click(trigger).Advance(TimeSpan.FromSeconds(1)).Key(Key.Escape).Advance(TimeSpan.FromSeconds(1));
                        break;
                    }
                }
            }
        }

        var w = New();
        if (again)
        {
            Warm(w);
            if (how is "branch" or "branch in window" or "model and branch")
            {
                on.Value = false;
                w.Draw().Advance(TimeSpan.FromSeconds(1));
                on.Value = true;
                w.Draw();
            }
            else if (how == "window")
            {
                w.Dispose();
                w = New();
            }
            else if (how == "rebuild")
            {
                w.Window.Rebuild();
                w.Draw();
            }
            else
            {
                var other = New();
                other.Draw();
                w.Dispose();
                other.Window.Rebuild();
                w = other;
            }
        }

        w.Draw();
        w.Advance(TimeSpan.FromSeconds(5));
        for (int i = 0; i < 14; i++)
        {
            Use(w, random, tabs: false);
            w.Draw();
            seen.Add(w.Snapshot());
        }

        w.Dispose();
        return seen;
    }

    [Theory]
    [MemberData(nameof(Shows))]
    public void A_part_shown_again_does_what_it_did_at_first(string kind, string how)
    {
        int odd = 0;
        string? first = null;
        for (int seed = 0; seed < 3; seed++)
        {
            int of = seed;
            List<string> fresh = [], again = [];
            Ends(() => fresh = Played(kind, how, of, again: false));
            var error = Caught(() => Ends(() => again = Played(kind, how, of, again: true)));
            int at = Enumerable.Range(0, fresh.Count).FirstOrDefault(i => i >= again.Count || fresh[i] != again[i], -1);
            if (error is not null || at >= 0)
            {
                odd++;
                first ??= $"seed {of} step {at}: {error?.Message}\nFRESH\n{(at < 0 ? "" : fresh[at])}\nAGAIN\n{(at < 0 || again.Count <= at ? "" : again[at])}";
            }
        }

        if (odd > 0)
        {
            throw new InvalidOperationException($"{odd} of 3 differ; {first}");
        }
    }
}
