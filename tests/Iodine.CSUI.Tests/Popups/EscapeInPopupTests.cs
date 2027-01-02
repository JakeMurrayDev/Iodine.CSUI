using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What Escape does in a control that has a use for it: on a page the control takes it, and in something Escape closes it
/// closes that, leaving what the person chose or typed as it is.
/// </summary>
public class EscapeInPopupTests
{
    static readonly string[] s_fruit = ["Apple", "Banana", "Cherry"];

    static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(600);

    /// <summary>A control with something in it, and whether that is still there.</summary>
    sealed record Made(Node Node, Func<bool> Holds);

    static ListCollection<string, string> Fruit() => new(static () => s_fruit, static f => f, static f => f);

    static SelectionModel<string> Chosen(SelectionMode mode = SelectionMode.Multiple)
    {
        var chosen = new SelectionModel<string>(mode);
        var d = new ChangeDetails(ChangeReason.None);
        chosen.Set(mode == SelectionMode.Multiple ? ["Apple", "Banana"] : ["Apple"], ref d);
        return chosen;
    }

    static Node Cell(string fruit) => Div().H(20).Child(Text(fruit));

    /// <summary>Every control that takes Escape for itself: the combo boxes that clear their text, and the lists that clear a selection of several.</summary>
    static readonly Dictionary<string, Func<Made>> s_controls = new()
    {
        ["Combobox"] = () => Choosing(SelectionMode.Single),
        ["Combobox of several"] = () => Choosing(SelectionMode.Multiple),
        ["Autocomplete"] = () => Typing(text =>
        {
            var box = new Autocomplete<string>(Fruit(), text);
            return Div().Children(box.Input(TextField()), box.Popover(() => box.List(Div()).Children([.. s_fruit.Select(f => box.Item(Cell(f), f))])));
        }),
        ["SelectableList"] = () => Several(chosen =>
        {
            var list = new SelectableList<string>(Fruit(), chosen);
            return list.Root(Div()).Children([.. s_fruit.Select(f => list.Row(Cell(f), f))]);
        }),
        ["ListBox"] = () => Several(chosen =>
        {
            var list = new ListBox<string>(Fruit(), chosen);
            return list.Root(Div()).Children([.. s_fruit.Select(f => list.Item(Cell(f), f))]);
        }),
        ["Table"] = () => Several(chosen =>
        {
            var table = new Table<string>(Fruit(), chosen);
            return table.Root(Div()).Children([.. s_fruit.Select(f => table.Row(Div().Child(table.Cell(Cell(f))), f))]);
        }),
        ["Tree"] = () => Several(chosen =>
        {
            var tree = new Tree<string, string>(new TreeCollection<string, string>(static () => s_fruit, static _ => null, static f => f), chosen);
            return tree.Root(Div()).Children([.. s_fruit.Select(f => tree.Item(Cell(f), f))]);
        }),
        ["Win.EditableComboBox"] = () => Typing(static text => Win.EditableComboBox(Fruit(), text)),
        ["Win.AutoSuggestBox"] = () => Typing(static text => Win.AutoSuggestBox(Fruit(), text)),
        ["Win.ListView"] = () => Several(static chosen => Win.ListView(Fruit(), Cell, chosen)),
        ["Win.Table"] = () => Several(static chosen => Win.Table(Fruit(), [new WinColumn<string>("Name", Cell)], chosen)),
        ["Mac.ComboBox"] = () => Typing(static text => Mac.ComboBox(Fruit(), text)),
        ["Mac.List"] = () => Several(static chosen => Mac.List(Fruit(), Cell, chosen)),
        ["Mac.Table"] = () => Several(static chosen => Mac.Table(Fruit(), [new MacColumn<string>("Name", Cell)], chosen)),
        ["Adw.SuggestionEntry"] = () => Typing(static text => Adw.SuggestionEntry(Fruit(), text)),
        ["Adw.ListView"] = () => Several(static chosen => Adw.ListView(Fruit(), Cell, chosen)),
        ["Adw.ColumnView"] = () => Several(static chosen => Adw.ColumnView(Fruit(), [new AdwColumn<string>("Name", Cell)], chosen)),
    };

    static Made Several(Func<SelectionModel<string>, Node> build)
    {
        var chosen = Chosen();
        return new(build(chosen), () => chosen.Count == 2);
    }

    static Made Typing(Func<Signal<string>, Node> build)
    {
        var text = Signal("Appl");
        return new(build(text), () => text.Peek() == "Appl");
    }

    static Made Choosing(SelectionMode mode)
    {
        var chosen = Chosen(mode);
        int count = chosen.Count;
        var box = new Combobox<string>(Fruit(), chosen);
        return new(Div().Children(box.Input(TextField()), box.Popover(() => box.List(Div()).Children([.. s_fruit.Select(f => box.Item(Cell(f), f))]))),
            () => chosen.Count == count);
    }

    /// <summary>Everything that Escape closes around a control.</summary>
    static readonly Dictionary<string, Func<Signal<bool>, Func<Node>, Node>> s_places = new()
    {
        ["a popover"] = (open, build) =>
        {
            var popover = new Popover(open);
            return Div().Children(popover.Trigger(Div().H(20).Label("Open")),
                popover.Portal(() => popover.Positioner(Div()).Child(popover.Popup(Div().W(300).Label("In it")).Child(build()))));
        },
        ["a dialog"] = (open, build) =>
        {
            var dialog = new Dialog(open);
            return dialog.Portal(() => dialog.Popup(Div().W(300).Label("In it")).Child(build()));
        },
        ["Windows' flyout"] = (open, build) => Win.ContentDialog(open, "In it", build, [new("OK", IsDefault: true), new("Cancel")]),
        ["a sheet of the app's with a Cancel button"] = (open, build) => Div().Show(() => open.Value, () => Div().W(300).Modal(static () => ModalMode.BlockPointer | ModalMode.TrapFocus).Children(
            build(), Div().H(20).Label("Cancel").CancelButton().OnClick(_ => open.Value = false))),
    };

    public static TheoryData<string> Controls => [.. s_controls.Keys];

    public static TheoryData<string, string> ControlsInPlaces()
    {
        var data = new TheoryData<string, string>();
        foreach (string control in s_controls.Keys)
        {
            foreach (string place in s_places.Keys)
            {
                data.Add(control, place);
            }
        }

        return data;
    }

    static Node Page(params Node[] parts) => Win.Root(Div().SizeFull().FlexCol().Children(parts));

    [Theory]
    [MemberData(nameof(ControlsInPlaces))]
    public void In_something_Escape_closes_a_control_leaves_it_Escape(string control, string place) => TestWindow.Run(() =>
    {
        var open = Signal(false);
        Made made = null!;
        using var w = new TestWindow(() => Page(s_places[place](open, () => (made = s_controls[control]()).Node)));
        open.Value = true;
        w.Advance(Settled);
        made.Node.FocusFirst().Should().BeTrue();
        w.Draw();
        made.Node.EscapeClosesAround().Should().BeTrue();
        w.Key(Key.Escape).Advance(Settled);
        open.Value.Should().BeFalse("one Escape closes it");
        made.Holds().Should().BeTrue("what was chosen or typed stays");
    });

    [Theory]
    [MemberData(nameof(Controls))]
    public void On_a_page_a_control_takes_Escape_itself(string control) => TestWindow.Run(() =>
    {
        Made made = null!;
        using var w = new TestWindow(() => Page((made = s_controls[control]()).Node, TextField("").Label("other")));
        w.Draw();
        made.Node.FocusFirst().Should().BeTrue();
        made.Node.EscapeClosesAround().Should().BeFalse();
        made.Holds().Should().BeTrue();
        w.Key(Key.Escape);
        made.Holds().Should().BeFalse();
    });

    [Theory]
    [InlineData("Combobox"), InlineData("Autocomplete"), InlineData("Win.EditableComboBox"), InlineData("Mac.ComboBox"), InlineData("Adw.SuggestionEntry")]
    public void An_open_list_of_suggestions_closes_before_the_popup_it_is_in(string control) => TestWindow.Run(() =>
    {
        foreach (string place in s_places.Keys)
        {
            var open = Signal(false);
            Made made = null!;
            using var w = new TestWindow(() => Page(s_places[place](open, () => (made = s_controls[control]()).Node)));
            open.Value = true;
            w.Advance(Settled);
            made.Node.FocusFirst();
            w.Key(Key.Down).Advance(Settled);
            w.Query(Role.ListBox).Should().NotBeNull(place);
            w.Key(Key.Escape).Advance(Settled);
            w.Query(Role.ListBox).Should().BeNull(place);
            open.Value.Should().BeTrue(place);
            w.Key(Key.Escape).Advance(Settled);
            open.Value.Should().BeFalse(place);
        }
    });

    [Fact]
    public void A_search_fields_own_clear_goes_before_the_popup() => TestWindow.Run(() =>
    {
        foreach (var build in new Func<Signal<string>, Node>[] { static t => Win.SearchBox(t), static t => Mac.SearchField(t), static t => Adw.SearchEntry(t) })
        {
            var open = Signal(false);
            var text = Signal("pear");
            Node field = default;
            using var w = new TestWindow(() => Page(s_places["a popover"](open, () => field = build(text))));
            open.Value = true;
            w.Advance(Settled);
            field.FocusFirst();
            w.Key(Key.Escape).Advance(Settled);
            (text.Value, open.Value).Should().Be(("", true));
            w.Key(Key.Escape).Advance(Settled);
            open.Value.Should().BeFalse();
        }
    });

    [Fact]
    public void A_control_beside_a_popup_isnt_in_it() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        Made made = null!;
        Node inside = default;
        using var w = new TestWindow(() => Page(s_places["a popover"](open, () => inside = Div().H(20)), (made = s_controls["ListBox"]()).Node));
        made.Node.EscapeClosesAround().Should().BeFalse();
        open.Value = true;
        w.Draw();
        (inside.EscapeClosesAround(), made.Node.EscapeClosesAround()).Should().Be((true, false));
        open.Value = false;
        w.Draw();
        (!inside.IsAlive || !inside.EscapeClosesAround()).Should().BeTrue("a popup that is going isn't closed again");
        default(Node).EscapeClosesAround().Should().BeFalse();
    });

    [Fact]
    public void A_list_told_not_to_clear_leaves_Escape_alone_on_a_page_too() => TestWindow.Run(() =>
    {
        foreach (var build in new Func<SelectionModel<string>, Node>[]
        {
            static chosen =>
            {
                var list = new ListBox<string>(Fruit(), chosen) { EscapeClears = false };
                return list.Root(Div()).Children([.. s_fruit.Select(f => list.Item(Cell(f), f))]);
            },
            static chosen =>
            {
                var table = new Table<string>(Fruit(), chosen) { EscapeClears = false };
                return table.Root(Div()).Children([.. s_fruit.Select(f => table.Row(Div().Child(table.Cell(Cell(f))), f))]);
            },
            static chosen =>
            {
                var tree = new Tree<string, string>(new TreeCollection<string, string>(static () => s_fruit, static _ => null, static f => f), chosen) { EscapeClears = false };
                return tree.Root(Div()).Children([.. s_fruit.Select(f => tree.Item(Cell(f), f))]);
            },
            static chosen => Win.ListView(Fruit(), Cell, chosen, escapeClears: false),
            static chosen => Mac.List(Fruit(), Cell, chosen, escapeClears: false),
            static chosen => Adw.ListView(Fruit(), Cell, chosen, escapeClears: false),
        })
        {
            var chosen = Chosen();
            Node list = default;
            using var w = new TestWindow(() => Page(list = build(chosen)));
            w.Draw();
            list.FocusFirst().Should().BeTrue();
            w.Window.Dispatch(new KeyDownEvent(Key.Escape)).Should().BeFalse();
            chosen.Count.Should().Be(2);
        }
    });

    /// <summary>Asking costs nothing, as it is asked on a key.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Asking_what_Escape_closes_allocates_nothing() => TestWindow.Run(() =>
        {
            var open = Signal(false);
            Node inside = default;
            using var w = new TestWindow(() => Page(s_places["a popover"](open, () => inside = Div().H(20))));
            open.Value = true;
            w.Advance(Settled);
            w.CheckAllocations(_ => inside.EscapeClosesAround());
        });
    }
}
