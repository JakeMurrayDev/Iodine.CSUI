using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>How a field's parts meet its control, whatever order they are built in and whatever the control is.</summary>
public sealed class FormFieldTests
{
    static void Show(Func<Node> build, Action<TestWindow> check) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(build()), new Size(500, 600));
        w.Draw();
        check(w);
        return Task.CompletedTask;
    });

    [Fact]
    public void A_label_and_an_error_built_before_the_control_are_its_own()
    {
        var value = Signal("");
        Form form = null!;
        Show(() => (form = new Form()).Root(Div(), () =>
        {
            var field = new FormField("email") { Validate = () => value.Value.Length == 0 ? "Enter an address" : null };
            return Div().FlexCol().Children(
                field.Label(Text("Email")),
                field.Description(Text("We write once a month.")),
                field.ErrorText(Div()),
                field.Control(TextField(value), () => value.Value));
        }), w =>
        {
            w.Get(Role.TextField, "Email").Description.Should().Be("We write once a month.");
            _ = form.SubmitAsync();
            w.Draw();
            w.Get(Role.TextField, "Email").Description.Should().Be("We write once a month. Enter an address");
        });
    }

    [Fact]
    public void Pressing_the_label_focuses_the_control()
    {
        var value = Signal("");
        Node label = default, control = default;
        Show(() => new Form().Root(Div(), () =>
        {
            var field = new FormField("email");
            return Div().FlexCol().Children(label = field.Label(Text("Email")), control = field.Control(TextField(value), () => value.Value));
        }), w =>
        {
            w.Click(label);
            control.IsFocused.Should().BeTrue();
        });
    }

    [Fact]
    public void A_failed_submit_focuses_the_first_invalid_field_on_the_page_not_the_first_built()
    {
        var abroad = Signal(false);
        var country = Signal("");
        var name = Signal("");
        Form form = null!;
        Node first = default, last = default;
        Show(() => (form = new Form()).Root(Div(), () =>
        {
            var field = new FormField("name") { Validate = () => "Enter a name" };
            return Div().FlexCol()
                .Show(() => abroad.Value, () => first = new FormField("country") { Validate = () => "Choose a country" }.Control(TextField(country), () => country.Value))
                .Child(last = field.Control(TextField(name), () => name.Value));
        }), w =>
        {
            _ = form.SubmitAsync();
            last.IsFocused.Should().BeTrue();
            abroad.Value = true;
            w.Draw();
            _ = form.SubmitAsync();
            first.IsFocused.Should().BeTrue();
        });
    }

    [Fact]
    public void Whether_a_form_is_valid_follows_fields_that_come_and_go()
    {
        var shown = Signal(true);
        Form form = null!;
        bool valid = false;
        Show(() => (form = new Form()).Root(Div().Hidden(() => { valid = form.IsValid; return false; }), () => Div()
            .Show(() => shown.Value, () => new FormField("name") { Validate = () => "Enter a name" }.Control(Div().Size(10).Focusable(), () => 0))), w =>
        {
            valid.Should().BeTrue();
            _ = form.SubmitAsync();
            valid.Should().BeFalse();
            shown.Value = false;
            w.Draw();
            valid.Should().BeTrue();
        });
    }

    [Fact]
    public void A_group_of_radios_is_one_field()
    {
        var berth = Signal("");
        var note = Signal("");
        Form form = null!;
        FormField field = null!;
        Node group = default, inner = default, outer = default, after = default;
        Show(() => (form = new Form()).Root(Div(), () =>
        {
            field = new FormField("berth") { Validate = () => berth.Value.Length == 0 ? "Choose a berth" : null };
            var radios = new RadioGroup<string>(berth);
            return Div().FlexCol().Children(
                field.Label(Text("Berth")),
                group = field.Control(radios.Root(Div().FlexCol().Children(
                    inner = radios.Radio("inner").Root(Div().Size(20).Label("Inner")),
                    outer = radios.Radio("outer").Root(Div().Size(20).Label("Outer")))), () => berth.Value),
                field.ErrorText(Div()),
                after = TextField(note));
        }), w =>
        {
            w.Key(Key.Tab);
            inner.IsFocused.Should().BeTrue("the group is not a stop of its own");
            w.Key(Key.Tab);
            after.IsFocused.Should().BeTrue();
            field.IsTouched.Should().BeTrue("focus left the group");
            form.Reset();
            _ = form.SubmitAsync();
            w.Draw();
            inner.IsFocused.Should().BeTrue("the group itself doesn't take focus");
            w.Get(Role.RadioGroup, "Berth").Description.Should().Be("Choose a berth");
            form.Reset();
            w.Key(Key.Down);
            outer.IsFocused.Should().BeTrue();
            field.IsTouched.Should().BeFalse("focus is still in the group");
        });
    }

    [Fact]
    public void Opening_a_fields_own_list_is_not_leaving_it()
    {
        var berth = new SelectionModel<string>();
        var note = Signal("");
        FormField field = null!;
        Node after = default;
        Show(() => new Form { Timing = FormValidationTiming.OnBlur }.Root(Div(), () =>
        {
            field = new FormField("berth") { Validate = () => berth.Count == 0 ? "Choose a berth" : null };
            var select = new Select<string>(new ListCollection<string, string>(static () => ["inner", "outer"], static b => b, static b => b), berth);
            return Div().FlexCol().Children(
                field.Label(Text("Berth")),
                field.Control(select.Trigger(Div().W(120).H(24)), () => berth.Count),
                select.Popover(() => Div().Children(select.Item(Div().Child(Text("Inner")), "inner"), select.Item(Div().Child(Text("Outer")), "outer"))),
                field.ErrorText(Div()),
                after = TextField(note));
        }), w =>
        {
            w.Key(Key.Tab).Key(Key.Down);
            w.Advance(TimeSpan.FromMilliseconds(500));
            w.Focused.Should().Be(w.Get(Role.Option, "Inner").Node);
            field.IsTouched.Should().BeFalse("the list is the field's own");
            field.Error.Should().BeNull();
            w.Key(Key.Escape);
            w.Advance(TimeSpan.FromMilliseconds(500));
            field.IsTouched.Should().BeFalse();
            w.Key(Key.Tab);
            after.IsFocused.Should().BeTrue();
            field.IsTouched.Should().BeTrue();
            field.Error.Should().Be("Choose a berth");
        });
    }
}
