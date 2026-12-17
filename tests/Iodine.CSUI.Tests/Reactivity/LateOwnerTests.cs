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
}
