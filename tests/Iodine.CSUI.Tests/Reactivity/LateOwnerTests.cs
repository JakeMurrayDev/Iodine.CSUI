using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Parts and collections an app keeps in its own fields are made outside every owner. What they run must still go
/// when the window that used them goes: otherwise each window opened and closed leaves effects behind that keep the
/// app's whole model alive. The reference app's soak found this, growing by its model on every cycle.
/// </summary>
public class LateOwnerTests
{
    sealed class Follower
    {
        readonly LateStart _start;
        public readonly List<string> Seen = [];

        public Follower(Func<string> source) => _start = new LateStart(() => Effect(() => Seen.Add(Prefix + source())));

        public string Prefix { get; init; } = "";

        public void Use() => _start.Ensure();
    }

    [Fact]
    public void A_part_starts_once_its_properties_are_set_and_ends_with_the_owner_it_was_made_under()
    {
        var source = Signal("one");
        Follower? part = null;
        var owner = Root(owner =>
        {
            part = new Follower(() => source.Value) { Prefix = "said " };
            return owner;
        });
        part!.Seen.Should().BeEmpty("a constructor runs before the properties are set");
        part.Use();
        part.Use();
        part.Seen.Should().Equal(["said one"]);
        source.Value = "two";
        part.Seen.Should().Equal(["said one", "said two"]);
        owner.Dispose();
        source.Value = "three";
        part.Use();
        part.Seen.Should().Equal(["said one", "said two"], "what it made belonged to the owner that is gone");
    }

    [Fact]
    public void Dialogs_made_outside_every_owner_leave_nothing_once_their_window_is_gone() => TestWindow.Run(() =>
    {
        (int, int, int) first = default;
        for (int round = 0; round < 4; round++)
        {
            var dialog = new Dialog();
            var alert = new AlertDialog();
            using (var w = new TestWindow(() => Div().FlexCol().Children(
                dialog.Trigger(Div().W(80).H(20).Label("Edit")),
                alert.Trigger(Div().W(80).H(20).Label("Delete")),
                dialog.Portal(() => dialog.Popup(Div().W(200).H(100).Children(
                    Div().W(60).H(20).Label("Name").Focusable(),
                    dialog.Close(Div().W(60).H(20).Label("Done"))))),
                alert.Portal(() => alert.Popup(Div().W(200).H(100).Child(alert.Close(Div().W(60).H(20).Label("Keep"))))))))
            {
                w.Click(w.Get(Role.Button, "Edit"));
                w.Advance(TimeSpan.FromMilliseconds(300));
                dialog.Open.Should().BeTrue();
                w.Query(Role.Dialog).Should().NotBeNull("a dialog made outside every owner still opens");
                w.Key(Key.Escape);
                w.Advance(TimeSpan.FromMilliseconds(300));
                dialog.Open.Should().BeFalse();
                w.Query(Role.Dialog).Should().BeNull("and closes, its exit finished");

                alert.Show();
                w.Advance(TimeSpan.FromMilliseconds(300));
                w.Query(Role.AlertDialog).Should().NotBeNull();
            }

            if (round == 0)
            {
                first = Reactive.LiveCounts;
            }
            else
            {
                Reactive.LiveCounts.Should().Be(first, $"round {round}: nothing the dialogs ran outlives their window");
            }
        }
    });

    [Fact]
    public void Collections_made_outside_every_owner_leave_nothing_once_their_window_is_gone() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Apple", "Banana", "Cherry"]);
        (int, int, int) first = default;
        for (int round = 0; round < 4; round++)
        {
            var list = new ListCollection<string, string>(() => items.Value, static s => s, static s => s);
            var selectable = new SelectableList<string>(list);
            using (var w = new TestWindow(() => selectable.Root(Div().FlexCol().Label("Fruit")
                .For<string>(() => list.Items, s => selectable.Row(Div().H(20).Child(Text(s)), s)))))
            {
                w.QueryAll(Role.Option).Should().HaveCount(3);
                items.Value = ["Apple", "Banana", "Cherry", "Damson"];
                w.Draw();
                w.QueryAll(Role.Option).Should().HaveCount(4, "a collection made outside every owner still follows its items");
                items.Value = ["Apple", "Banana", "Cherry"];
                w.Draw();
            }

            if (round == 0)
            {
                first = Reactive.LiveCounts;
            }
            else
            {
                Reactive.LiveCounts.Should().Be(first, $"round {round}: the collection's index went with its window");
            }
        }
    });

    [Fact]
    public void Every_part_made_outside_every_owner_leaves_no_computation_behind() => TestWindow.Run(() =>
    {
        var items = new ListCollection<string, string>(() => ["Apple", "Banana"], static s => s, static s => s);
        var tree = new TreeCollection<string, string>(() => ["Fruit"], static _ => null, static s => s, static s => s);
        var left = new List<string>();
        void Make(string name, Func<object> make)
        {
            var before = Reactive.LiveCounts;
            make();
            if (Reactive.LiveCounts != before)
            {
                left.Add(name + " " + before + " -> " + Reactive.LiveCounts);
            }
        }

        Make("FilteredCollection", () => new FilteredCollection<string>(items, () => "a"));
        Make("KeySet", () => new KeySet<string>());
        Make("SelectionModel", () => new SelectionModel<string>(SelectionMode.Multiple));
        Make("SelectableList", () => new SelectableList<string>(items));
        Make("Composite", () => new Composite());
        Make("Typeahead", () => new Typeahead(() => 2, i => i.ToString()));
        Make("Presence", () => new Presence(() => true));
        Make("Popup", () => new Popup(Signal(false)));
        Make("PopupGroup", () => new PopupGroup());
        Make("Form", () => new Form());
        Make("Accordion", () => new Accordion<string>("a"));
        Make("Button", () => new Button());
        Make("Avatar", () => new Avatar());
        Make("Autocomplete", () => new Autocomplete<string>(items));
        Make("Checkbox", () => new Checkbox());
        Make("CheckboxGroup", () => new CheckboxGroup<string>("a"));
        Make("Combobox", () => new Combobox<string>(items));
        Make("Collapsible", () => new Collapsible(true));
        Make("Dialog", () => new Dialog(true));
        Make("AlertDialog", () => new AlertDialog(true));
        Make("Drawer", () => new Drawer(true));
        Make("DrawerProvider", () => new DrawerProvider());
        Make("ListBox", () => new ListBox<string>(items));
        Make("Input", () => new Input("a"));
        Make("MenuFilter", () => new MenuFilter("a"));
        Make("Menu", () => new Menu<string>(items, true));
        Make("ContextMenu", () => new ContextMenu<string>(items));
        Make("Menubar", () => new Menubar());
        Make("NavigationMenu", () => new NavigationMenu());
        Make("OtpField", () => new OtpField(4));
        Make("NumberField", () => new NumberField(1));
        Make("PreviewCard", () => new PreviewCard(true));
        Make("Progress", () => new Progress(() => 40));
        Make("Meter", () => new Meter(() => 40));
        Make("Popover", () => new Popover(true));
        Make("RadioGroup", () => new RadioGroup<string>("a"));
        Make("Select", () => new Select<string>(items));
        Make("Slider", () => new Slider(10));
        Make("ScrollArea", () => new ScrollArea());
        Make("Switch", () => new Switch());
        Make("Tabs", () => new Tabs<string>("a"));
        Make("Table", () => new Table<string>(items));
        Make("Toasts", () => new Toasts());
        Make("Toggle", () => new Toggle());
        Make("ToggleGroup", () => new ToggleGroup<string>("a"));
        Make("Tooltip", () => new Tooltip(true));
        Make("TooltipGroup", () => new TooltipGroup());
        Make("Toolbar", () => new Toolbar());
        Make("Tree", () => new Tree<string, string>(tree));

        string.Join(", ", left).Should().BeEmpty(
            "a part an app keeps in a field is made outside every owner; whatever it runs must wait for the window that uses it, and go with it");
    });

    [Fact]
    public void A_collection_read_outside_every_owner_still_follows_its_items() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Apple", "Banana"]);
        var list = new ListCollection<string, string>(() => items.Value, static s => s);
        list.Count.Should().Be(2);
        items.Value = ["Apple", "Banana", "Cherry"];
        list.Count.Should().Be(3);
    });

    /// <summary>What lives after each of four windows that <paramref name="use"/> gets was closed.</summary>
    static List<(int, int, int)> LeftAfterWindows(Func<(Func<Node> App, Action<TestWindow> Use)> make)
    {
        var left = new List<(int, int, int)>();
        for (int round = 0; round < 4; round++)
        {
            var (app, use) = make();
            using (var w = new TestWindow(app))
            {
                use(w);
            }

            left.Add(Reactive.LiveCounts);
        }

        return left;
    }

    [Fact]
    public void A_collection_first_read_in_a_handler_goes_with_the_window_that_ran_it() => TestWindow.Run(() =>
    {
        var before = Reactive.LiveCounts;
        LeftAfterWindows(() =>
        {
            var items = new ListCollection<string, string>(static () => ["Apple", "Banana"], static s => s);
            int found = -1;
            return (() => Div().Child(Div().W(80).H(20).Role(Role.Button).Label("Find").OnClick(_ => found = items.IndexOf("Banana"))), w =>
            {
                w.Click(w.Get(Role.Button, "Find"));
                found.Should().Be(1);
            });
        }).Should().AllBeEquivalentTo(before, "a model's index would keep the whole model in memory, for each window that closed");
    });

    [Fact]
    public void A_collection_two_windows_show_still_follows_its_items_once_the_first_is_closed() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Apple"]);
        var list = new ListCollection<string, string>(() => items.Value, static s => s);
        Node App() => Div().FlexCol().For<string>(() => list.Items, static s => Div().H(20).Role(Role.ListItem).Label(s)).Child(Div().H(20).Role(Role.Button).Label(() => $"{list.Count} in all"));
        var first = new TestWindow(App);
        using var second = new TestWindow(App);
        first.Dispose();
        items.Value = ["Apple", "Banana"];
        second.Draw();
        second.QueryAll(Role.ListItem).Should().HaveCount(2);
        second.Query(Role.Button, "2 in all").Should().NotBeNull();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_menu_leaves_nothing_once_its_window_is_gone(bool made) => TestWindow.Run(() =>
    {
        var items = new ListCollection<string, string>(static () => ["Cut", "Copy"], static s => s, static s => s);
        var before = Reactive.LiveCounts;
        LeftAfterWindows(() =>
        {
            Node Build(Menu<string> menu) => Div().Children(
                menu.Trigger(Div().W(80).H(20).Label("Edit")),
                menu.Popover(() => menu.List(Div().FlexCol().Children([.. items.Items.Select(s => menu.Item(Div().H(20).Label(s), s))]))));
            Func<Menu<string>> menu = () => new Menu<string>(items) { Filter = new MenuFilter("") };
            var outside = made ? menu() : null;
            return (() => Build(outside ?? menu()), w =>
            {
                w.Click(w.Get(Role.Button, "Edit"));
                w.Advance(TimeSpan.FromMilliseconds(300));
                w.Query(Role.MenuItem, "Copy").Should().NotBeNull();
            });
        }).Should().AllBeEquivalentTo(before);
    });

    [Fact]
    public void A_menu_an_app_keeps_opens_and_filters_in_the_next_window_too() => TestWindow.Run(() =>
    {
        var items = new ListCollection<string, string>(static () => ["Cut", "Copy"], static s => s, static s => s);
        var query = Signal("");
        var menu = new Menu<string>(items) { Filter = new MenuFilter(query) };
        for (int round = 0; round < 3; round++)
        {
            using var w = new TestWindow(() => Div().Children(
                menu.Trigger(Div().W(80).H(20).Label("Edit")),
                menu.Popover(() => menu.List(Div().FlexCol().For<string>(() => [.. Enumerable.Range(0, menu.Shown.Count).Select(menu.Shown.KeyAt)], s => menu.Item(Div().H(20).Label(s), s))))));
            query.Value = "";
            w.Click(w.Get(Role.Button, "Edit"));
            w.Advance(TimeSpan.FromMilliseconds(300));
            w.QueryAll(Role.MenuItem).Should().HaveCount(2);
            query.Value = "co";
            w.Draw();
            w.QueryAll(Role.MenuItem).Should().ContainSingle().Which.Name.Should().Be("Copy");
            menu.Hide();
            w.Advance(TimeSpan.FromMilliseconds(300));
        }
    });

    [Fact]
    public void A_menu_made_in_a_row_goes_with_the_row() => TestWindow.Run(() =>
    {
        var items = new ListCollection<string, string>(static () => ["Cut", "Copy"], static s => s, static s => s);
        var shown = Signal(0);
        using var w = new TestWindow(() => Div().Show(() => (int?)shown.Value, _ =>
        {
            var menu = new Menu<string>(items) { Filter = new MenuFilter("") };
            return Div().Children(
                menu.Trigger(Div().W(80).H(20).Label("Edit")),
                menu.Popover(() => menu.List(Div().FlexCol().Children([.. items.Items.Select(s => menu.Item(Div().H(20).Label(s), s))]))));
        }));
        var left = new List<(int, int, int)>();
        for (int round = 0; round < 4; round++)
        {
            w.Click(w.Get(Role.Button, "Edit"));
            w.Advance(TimeSpan.FromMilliseconds(300));
            w.Key(Key.Escape);
            w.Advance(TimeSpan.FromMilliseconds(300));
            shown.Value++;
            w.Advance(TimeSpan.FromMilliseconds(300));
            left.Add(Reactive.LiveCounts);
        }

        left.Skip(1).Should().AllBeEquivalentTo(left[0]);
    });

    [Fact]
    public void A_cleanup_reads_the_memos_made_around_it_which_go_after_it()
    {
        var source = Signal(2);
        List<int> read = [];
        var began = Reactive.LiveCounts;
        var owner = Root(owner =>
        {
            var doubled = Memo(() => source.Value * 2);
            OnCleanup(() => read.Add(doubled.Value));
            Effect(() =>
            {
                var more = Memo(() => doubled.Value + 1);
                OnCleanup(() => read.Add(more.Value));
            });
            OnCleanup(() =>
            {
                source.Value = 5;
                read.Add(doubled.Value);
            });
            return owner;
        });
        owner.Dispose();
        read.Should().Equal([5, 10, 10], "what was typed may be saved as a window closes, with what the window computed");
        Reactive.LiveCounts.Should().Be(began);
        Graph.Current.Validate();
    }

    [Fact]
    public void What_a_cleanup_was_first_to_read_goes_though_it_throws_as_it_does()
    {
        var began = Reactive.LiveCounts;
        var late = new LateMemo<int>(static () =>
        {
            OnCleanup(static () => throw new InvalidOperationException("It can't go"));
            return 1;
        });
        int read = 0;
        var owner = Root(owner =>
        {
            OnCleanup(() => read = late.Value);
            return owner;
        });
        FluentActions.Invoking(owner.Dispose).Should().Throw<InvalidOperationException>().WithMessage("It can't go");
        read.Should().Be(1);
        Graph.Current.IsDisposing.Should().BeFalse("what goes later would otherwise never tell its readers");
        Reactive.LiveCounts.Should().Be(began);
        Graph.Current.Validate();
    }
}
