using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI.Components;

using C = Iodine.CSUI.Components;
using H = Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class ComponentScopeTests
{
    static Node Box(string label) => Div().W(100).H(28).Label(label);

    static Node TabList() => Tabs.List(Div().FlexRow().Children(
        Tabs.Tab(Box("One"), 1), Tabs.Tab(Box("Two"), 2), Tabs.Indicator(Div().H(2))));

    [Fact]
    public void Tabs_select_by_keyboard_and_a_late_panel_builds_its_own_independent_tabs() => TestWindow.Run(() =>
    {
        var outer = Signal(1);
        var inner = Signal(1);
        H.Tabs<int>? panelOwner = null;
        Node Panel()
        {
            panelOwner = Tabs.Current<int>();
            var nested = Tabs.Root(inner, TabList);
            Tabs.Current<int>().Should().BeSameAs(panelOwner);
            return nested;
        }

        using var w = new TestWindow(() => Tabs.Root(outer, () => Div().SizeFull().FlexCol().Children(
            TabList(), Tabs.Panel(Div(), 2, Panel))));
        panelOwner.Should().BeNull();
        Tabs.Current<int>().Should().BeNull();
        w.Tab().Key(Key.Right).Key(Key.Enter);
        outer.Value.Should().Be(2);
        panelOwner!.Value.Should().BeSameAs(outer);
        var second = w.QueryAll(Role.Tab).Where(t => t.Name == "Two").ToArray();
        second.Length.Should().Be(2);
        second[0].Controls!.Node.Should().Be(w.Get(Role.TabPanel).Node);
        w.Click(second[1]);
        inner.Value.Should().Be(2);
        w.Click(w.QueryAll(Role.Tab).First(t => t.Name == "One"));
        outer.Value.Should().Be(1);
        inner.Value.Should().Be(2);
        Tabs.Current<int>().Should().BeNull();
    });

    [Fact]
    public void A_different_value_type_does_not_fall_through_to_an_outer_root_and_errors_restore_the_scope() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Tabs.Root(() =>
        {
            var outer = Tabs.Current<int>();
            outer.Should().NotBeNull();
            Action build = () => Tabs.Root<string>(() => Tabs.Tab(Box("Wrong type"), 1));
            build.Should().Throw<InvalidOperationException>().WithMessage("Iodine:*Tabs.Root*");
            Tabs.Current<int>().Should().BeSameAs(outer);
            return TabList();
        }));
        Tabs.Current<int>().Should().BeNull();
        Action orphan = () => Tabs.List(default);
        orphan.Should().Throw<InvalidOperationException>().WithMessage("Iodine:*Tabs.Root*");
        Action missing = () => Toast.Title();
        missing.Should().Throw<InvalidOperationException>().WithMessage("Iodine:*Toast.Viewport*");
    });

    [Fact]
    public void Core_composite_items_in_separate_helpers_use_the_nearest_group() => TestWindow.Run(() =>
    {
        static Node Item(string name) => C.Composite.Item(Box(name).OnClick(static _ => { }));
        static Node Inner() => C.Composite.Root(() => Div().FlexRow().Children(Item("Three"), Item("Four")));
        using var w = new TestWindow(() => C.Composite.Root(() =>
            Div().FlexCol().Children(Item("One"), Inner(), Item("Two"))));
        w.Tab().Key(Key.Right);
        w.Tree.Focus!.Name.Should().Be("Two");
        w.Click(w.Get(Role.Button, "Three")).Key(Key.Right);
        w.Tree.Focus!.Name.Should().Be("Four");
        C.Composite.Current.Should().BeNull();
    });

    [Fact]
    public void A_field_finds_its_form_and_group_and_leaves_them_when_its_branch_closes() => TestWindow.Run(() =>
    {
        var shown = Signal(false);
        var email = Signal("");
        Form? form = null;
        FormGroup? group = null;
        Node Field() => C.FormField.Root("Email", () => Div().FlexCol().Children(
            C.FormField.Label(Text("Address")),
            C.FormField.Description(Text("For receipts.")),
            C.FormField.ErrorText(Div()),
            C.FormField.Control(TextField(email), () => email.Value)), validate: () => "Enter an address");

        using var w = new TestWindow(() => C.Form.Root(Div(), () => C.FormGroup.Root(Div(), () =>
        {
            form = Form.Current;
            group = FormGroup.Current;
            return Div().FlexCol().Children(C.FormGroup.Legend(Text("Contact")), Div().Show(() => shown.Value, Field),
                C.Form.SubmitButton(Box("Submit")));
        })));
        shown.Value = true;
        w.Draw();
        form!.FieldNamed("Email")!.Group.Should().BeSameAs(group);
        w.Get(Role.TextField, "Address").Description.Should().Be("For receipts.");
        w.Click(w.Get(Role.Button, "Submit"));
        group!.IsInvalid.Should().BeTrue();
        w.Get(Role.TextField, "Address").Description.Should().Be("For receipts. Enter an address");
        shown.Value = false;
        w.Draw();
        form.FieldNamed("Email").Should().BeNull();
        C.FormField.Current.Should().BeNull();
    });

    [Fact]
    public void A_portal_builds_under_the_dialog_that_declared_it_each_time_it_opens() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        static Node Popup() => Dialog.Popup(Div().Fixed().Left(100).Top(100).W(240).FlexCol().Children(
            Dialog.Title(Text("Settings")), Dialog.Description(Text("Change preferences")), Dialog.Close(Box("Done"))));
        using var w = new TestWindow(() => Dialog.Root(() => Div().SizeFull().Children(
            Dialog.Trigger(Box("Edit")), Dialog.Portal(Popup)), open));
        for (int i = 0; i < 2; i++)
        {
            w.Click(w.Get(Role.Button, "Edit"));
            open.Value.Should().BeTrue();
            w.Get(Role.Dialog, "Settings").Description.Should().Be("Change preferences");
            w.Click(w.Get(Role.Button, "Done")).Advance(TimeSpan.FromMilliseconds(100));
            open.Value.Should().BeFalse();
        }
        Dialog.Current.Should().BeNull();
    });

    [Fact]
    public void A_date_picker_opens_its_calendar_and_both_find_their_own_parts() => TestWindow.Run(() =>
    {
        var day = Signal<DateOnly?>(new DateOnly(2027, 1, 13));
        H.DatePicker? picker = null;
        H.Calendar? calendar = null;
        static Node Month() => Div().FlexCol().Children(
            Calendar.Title(Text("Month")),
            Div().FlexRow().Children(Calendar.Previous(Box("Back")), Calendar.Next(Box("On"))),
            Calendar.WeekDays(Div().FlexRow(), static name => Text(name.ToString())),
            Calendar.Days(Div().FlexCol(), static d => Div().Size(20).Child(Text(d.WriteNumber))));
        Node Popup()
        {
            picker = DatePicker.Current;
            return DatePicker.Popup(Div()).Child(Calendar.Root(picker!.Calendar, () =>
            {
                calendar = Calendar.Current;
                return Month();
            }));
        }

        using var w = new TestWindow(() => DatePicker.Root(new H.Calendar(day), () => Div().SizeFull().Children(
            DatePicker.Trigger(Box("Arrival")).Child(DatePicker.ValueText(Div())),
            DatePicker.Portal(() => DatePicker.Current!.Popover.Positioner(Div()).Child(Popup())))));
        w.Click(w.Get(Role.Button, "Arrival"));
        calendar.Should().BeSameAs(picker!.Calendar);
        w.Click(w.Get(Role.Button, "On"));
        calendar!.Month.Value.Should().Be(new DateOnly(2027, 2, 1));
        w.QueryAll(Role.ColumnHeader).Should().HaveCount(7);
        w.Key(Key.Escape);
        (Calendar.Current, DatePicker.Current).Should().Be((null, null));
        Action outside = static () => Calendar.Title(Div());
        outside.Should().Throw<InvalidOperationException>().WithMessage("Iodine: Build Calendar parts inside a matching Calendar.Root.");
    });

    [Fact]
    public void Two_toasts_keep_their_own_names_and_close_buttons() => TestWindow.Run(() =>
    {
        H.Toasts? manager = null;
        using var w = new TestWindow(() => Toast.Provider(() =>
        {
            manager = Toast.Manager;
            return Toast.Viewport(Div().Fixed().Top(10).Left(10).W(300).FlexCol(),
                () => Toast.Root(Div().H(60).FlexRow().Children(Toast.Title(), Toast.Close(Box(Toast.Current!.Id)))));
        }));
        manager!.Add(new H.ToastOptions { Id = "first", Title = "First" });
        manager.Add(new H.ToastOptions { Id = "second", Title = "Second" });
        w.Draw();
        w.Hover(w.Get(Role.Dialog, "Second"));
        w.Click(w.Get(Role.Button, "first")).Advance(TimeSpan.FromMilliseconds(100));
        manager.Find("first").Should().BeNull();
        manager.Find("second").Should().NotBeNull();
        Toast.Current.Should().BeNull();
        Toast.Manager.Should().BeNull();
    });

    [Fact]
    public void A_virtual_item_finds_its_row_and_selection_after_recycling() => TestWindow.Run(() =>
    {
        var values = Enumerable.Range(0, 100).Select(i => $"Row {i}").ToArray();
        var collection = new ListCollection<string, string>(() => values, static s => s, static s => s);
        var selection = new SelectionModel<string>();
        var saved = RowState(false, static (string s) => s);
        VirtualList<string> list = null!;
        Node Row()
        {
            var visited = C.VirtualList<string>.State(saved);
            return ListBox<string>.Item(Div().H(24).OnClick(_ => visited.Value = true)
                .Child(Text(static () => C.VirtualList<string>.Required.Item)), static (string item) => item);
        }
        using var w = new TestWindow(() => ListBox<string>.Root(collection, () =>
        {
            list = C.VirtualList<string>.Root(() => values, 24, Row);
            ListBox<string>.Current!.Layout = list;
            return list.Node.W(200).H(120);
        }, selection));
        w.Click(w.Get(Role.Option, "Row 0"));
        saved["Row 0"].Should().BeTrue();
        list.ScrollToIndex(70, ScrollAlign.Start);
        w.Draw();
        saved["Row 70"].Should().BeFalse();
        w.Click(w.Get(Role.Option, "Row 70"));
        selection.IsSelected("Row 70").Should().BeTrue();
        saved["Row 70"].Should().BeTrue();
        C.VirtualList<string>.Current.Should().BeNull();
    });

    [Fact]
    public void Accordion_items_keep_their_own_triggers_and_rebuild_panels_under_their_item() => TestWindow.Run(() =>
    {
        var seen = new List<int>();
        Node Section(int id, string name) => Accordion<int>.Item(id, () => Div().FlexCol().Children(
            AccordionItem<int>.Header(Div().Child(AccordionItem<int>.Trigger(Box(name)))),
            AccordionItem<int>.Panel(Div(), () =>
            {
                seen.Add(AccordionItem<int>.Current!.Value);
                return Div().H(30);
            })));
        using var w = new TestWindow(() => Accordion<int>.Root(() => Div().FlexCol().Children(
            Section(1, "First"), Section(2, "Second"))));
        w.Click(w.Get(Role.Button, "Second")).Click(w.Get(Role.Button, "First"));
        seen.Should().Equal(2, 1);
    });

    [Fact]
    public void A_parent_checkbox_and_its_children_read_their_own_check_state() => TestWindow.Run(() =>
    {
        static Node Check(string name) => Box(name).Child(Checkbox.Indicator(Div(), static () => Text("Yes")));
        using var w = new TestWindow(() => CheckboxGroup<int>.Root(() => Div().FlexCol().Children(
            CheckboxGroup<int>.Parent(() => Check("All")),
            CheckboxGroup<int>.Checkbox(1, () => Check("One")),
            CheckboxGroup<int>.Checkbox(2, () => Check("Two"))), allValues: [1, 2]));
        w.Click(w.Get(Role.CheckBox, "One"));
        w.Get(Role.CheckBox, "All").Has(AccessStates.Mixed).Should().BeTrue();
        w.Get(Role.CheckBox, "Two").Has(AccessStates.Checked).Should().BeFalse();
        w.Click(w.Get(Role.CheckBox, "All"));
        w.Get(Role.CheckBox, "Two").Has(AccessStates.Checked).Should().BeTrue();
    });

    [Fact]
    public void Declaring_components_does_not_infer_parent_or_group_options() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Toolbar.Root(() => ToggleGroup<int>.Root(() =>
        {
            ToggleGroup<int>.Current!.Toolbar.Should().BeNull();
            return Div().Child(ToggleGroup<int>.Toggle(Box("One"), 1));
        })));
    });
}

[Collection(AllocationBudgets.Name)]
public sealed class ComponentScopeAllocationTests
{
    [Fact]
    public void Providing_a_component_costs_one_link_and_releases_its_owner() => TestWindow.Run(() =>
    {
        var dialog = new H.Dialog();
        var before = Reactive.LiveCounts;
        void Step(int index)
        {
            var scope = Reactive.Root(static owner => owner);
            Reactive.RunWithOwner(scope, dialog, static d => Dialog.Root(d, static () => default));
            scope.Dispose();
        }

        const int reps = 256;
        var bytes = Allocation.Steady(Step, 100, reps, reps * 40);
        bytes.Should().BeInRange(1, reps * 40);
        Reactive.LiveCounts.Should().Be(before);
    });

    [Fact]
    public void Reusing_virtual_rows_with_a_scoped_binding_allocates_nothing() => TestWindow.Run(() =>
    {
        var items = Enumerable.Range(0, 200).Select(i => $"Item {i}").ToArray();
        VirtualList<string> list = null!;
        static Node Row() => Div().H(24).Child(Text(static () => C.VirtualList<string>.Required.Item));
        using var w = new TestWindow(() =>
        {
            list = C.VirtualList<string>.Root(() => items, 24, Row);
            return list.Node.W(200).H(120);
        });
        w.CheckAllocations(i => list.ScrollToIndex(10 + i % 100, ScrollAlign.Start), steps: 200);
    });

    [Fact]
    public void Repeated_lookup_and_tab_changes_with_kept_panels_allocate_nothing() => TestWindow.Run(() =>
    {
        var selected = Signal(1);
        int reads = 0;
        using var w = new TestWindow(() => Tabs.Root(selected, () =>
        {
            Effect(() =>
            {
                _ = Tabs.Current<int>()!.Value.Value;
                reads++;
            });
            return Div().SizeFull().Children(
                Tabs.List(Div().FlexRow().Children(Tabs.Tab(Div().W(30).H(20).Label("One"), 1),
                    Tabs.Tab(Div().W(30).H(20).Label("Two"), 2))),
                Tabs.Panel(Div(), 1, static () => Text("First"), Iodine.Headless.CSUI.PanelMount.Always),
                Tabs.Panel(Div(), 2, static () => Text("Second"), Iodine.Headless.CSUI.PanelMount.Always));
        }, activateOnFocus: true));
        w.Tab();
        long bytes = Allocation.Steady(_ => w.Key(Key.Right), 100, 100);
        reads.Should().BeGreaterThan(100);
        bytes.Should().Be(0);
    });
}
