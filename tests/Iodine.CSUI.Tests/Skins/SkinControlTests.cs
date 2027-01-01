using System.Reflection;

using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Every control of every skin, as its method returns it: in a form's field, named by the app, disabled, focused and left, and
/// in little room. What a method returns may be a box around the control, and an app shouldn't have to know.
/// </summary>
public sealed class SkinControlTests
{
    public static TheoryData<string> Every => SkinControl.Names();

    public static TheoryData<string> Singles => SkinControl.Names(static c => c.Kind == ControlKind.Single);

    public static TheoryData<string> Fields => SkinControl.Names(static c => c.IsField);

    public static TheoryData<string> Windows => SkinControl.Names(static c => c.Skin == nameof(Win));

    /// <summary>All but the slider, whose dot and fill follow the method's own argument: a disabled box fades its control, not each part of it.</summary>
    public static TheoryData<string> Fading => SkinControl.Names(static c => c.Skin == nameof(Win) && c.Method != nameof(Win.Slider));

    public static TheoryData<string> Titled => SkinControl.Names(static c => c.Titled is not null);

    static void Show(string name, Func<SkinControl, Node> build, Action<TestWindow> check) => TestWindow.Run(() =>
    {
        var control = SkinControl.Named(name);
        control.UseThemes();
        using var w = new TestWindow(() => control.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(20).Child(build(control))), new Size(600, 700));
        check(w);
    });

    static AccessNode Told(TestWindow w, Node node) => w.Tree.Find(node) ?? throw new InvalidOperationException($"The accessibility tree has no node for {node}.");

    /// <summary>What is the control to assistive technology: what took focus, or the group around it.</summary>
    static AccessNode Control(TestWindow w, string name, Node returned) =>
        SkinControl.Named(name).Kind == ControlKind.Single ? Told(w, w.Focused) : Told(w, returned.Control);

    [Fact]
    public void The_table_holds_every_method_of_a_skin_that_takes_a_value()
    {
        foreach (var (skin, type) in ((string, Type)[])[(nameof(Win), typeof(Win)), (nameof(Mac), typeof(Mac)), (nameof(Adw), typeof(Adw)), (nameof(Ios), typeof(Ios))])
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                bool holds = method.ReturnType == typeof(Node) && method.GetParameters().Any(static p => p.ParameterType.IsGenericType
                    && p.ParameterType.GetGenericTypeDefinition() is var g && (g == typeof(Signal<>) || g == typeof(SelectionModel<>)));
                string name = $"{skin}.{method.Name}";
                if (holds && !SkinControl.NotControls.Contains(name))
                {
                    SkinControl.All.Should().Contain(c => c.Skin == skin && c.Method == method.Name, $"{name} takes a value, so a form may hold it");
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void In_a_form_the_control_is_named_required_invalid_and_described_by_its_error(string name)
    {
        Form form = null!;
        Node returned = default;
        Show(name, control => (form = new Form()).Root(Div().FlexCol(), () =>
        {
            var field = new FormField("field") { Required = true, Validate = static () => "Choose one" };
            return Div().FlexCol().Children(
                field.Label(Text("Label")),
                returned = field.Control(control.Build(), static () => 0),
                field.Description(Text("Hint")),
                field.ErrorText(Div()));
        }), w =>
        {
            _ = form.SubmitAsync();
            w.Draw();
            w.Focused.IsAlive.Should().BeTrue("a failed submit focuses the first invalid field");
            returned.Contains(w.Focused).Should().BeTrue();
            var told = Control(w, name, returned);
            told.Name.Should().Be("Label");
            told.Has(AccessStates.Required).Should().BeTrue();
            told.Has(AccessStates.Invalid).Should().BeTrue();
            told.Description.Should().Be("Hint Choose one");
            if (told.Node != returned && w.Tree.Find(returned) is { } around)
            {
                (around.States & (AccessStates.Required | AccessStates.Invalid)).Should().Be(AccessStates.None, "the control says so, and not the box around it too");
                around.Name.Should().NotBe("Label");
            }
        });
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void The_app_names_the_control_by_what_the_method_returned(string name)
    {
        Node returned = default;
        var label = Signal("First");
        Show(name, control => Div().FlexCol().Children(returned = control.Build().Label(() => label.Value)), w =>
        {
            FocusIn(w, returned);
            Control(w, name, returned).Name.Should().Be("First");
            label.Value = "Second";
            w.Draw();
            Control(w, name, returned).Name.Should().Be("Second");
            returned.Label("Third");
            w.Draw();
            Control(w, name, returned).Name.Should().Be("Third");
        });
    }

    static void FocusIn(TestWindow w, Node returned)
    {
        if (returned.CanFocus)
        {
            returned.Focus();
        }
        else
        {
            returned.FocusFirst().Should().BeTrue();
        }

        w.Draw();
        returned.Contains(w.Focused).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Singles))]
    public void Focus_goes_to_the_control_and_is_told_of_by_what_the_method_returned(string name)
    {
        Node returned = default;
        var told = new List<bool>();
        Show(name, control => returned = control.Build().OnFocus(told.Add), w =>
        {
            returned.CanFocus.Should().BeTrue();
            returned.IsFocused.Should().BeFalse();
            returned.Focus();
            w.Draw();
            w.Focused.IsAlive.Should().BeTrue();
            returned.Contains(w.Focused).Should().BeTrue();
            returned.IsFocused.Should().BeTrue();
            w.Window.ClearFocus();
            returned.IsFocused.Should().BeFalse();
            told.Should().Equal(true, false);
        });
    }

    [Theory]
    [MemberData(nameof(Singles))]
    public void Disabling_what_the_method_returned_disables_the_control_and_its_look(string name)
    {
        Node returned = default, control = default;
        var off = Signal(false);
        Show(name, c => returned = c.Build(), w =>
        {
            FocusIn(w, returned);
            control = w.Focused;
            w.Window.ClearFocus();
            returned.Disabled(() => off.Value);
            bool styled = (control.Store.Ui[control.Id].Flags & UiFlags.StateStyled) != 0;
            off.Value = true;
            w.Draw();
            control.States.HasFlag(NodeStates.Disabled).Should().Be(styled, "only a node with styles of its own for states keeps them");
            returned.CanFocus.Should().BeFalse();
            Told(w, control).Has(AccessStates.Disabled).Should().BeTrue();
            off.Value = false;
            w.Draw();
            control.States.HasFlag(NodeStates.Disabled).Should().BeFalse();
            returned.CanFocus.Should().BeTrue();
        });
    }

    [Theory]
    [MemberData(nameof(Fading))]
    public void A_control_of_the_Windows_skin_fades_when_what_the_method_returned_is_disabled(string name)
    {
        Node returned = default;
        var off = Signal(false);
        Show(name, control => returned = control.Build().Disabled(() => off.Value), w =>
        {
            var before = Looks(returned);
            off.Value = true;
            w.Advance(TimeSpan.FromSeconds(1));
            Now(before).Should().NotEqual(before.Select(static b => b.Look));
            off.Value = false;
            w.Advance(TimeSpan.FromSeconds(1));
            Now(before).Should().Equal(before.Select(static b => b.Look));
        });
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void A_control_looks_the_same_once_focus_has_come_and_gone(string name)
    {
        Node returned = default;
        Show(name, control => returned = control.Build(), w =>
        {
            w.Advance(TimeSpan.FromSeconds(1));
            var before = Looks(returned);
            FocusIn(w, returned);
            w.Advance(TimeSpan.FromSeconds(1));
            w.Window.ClearFocus();
            w.Advance(TimeSpan.FromSeconds(1));
            Now(before).Should().Equal(before.Select(static b => b.Look), "a control may build more, such as its list, and what it had is as it was");
        });
    }

    static List<(Node Node, Style Look)> Looks(Node node)
    {
        List<(Node, Style)> looks = [];
        Add(node, looks);
        return looks;

        static void Add(Node at, List<(Node, Style)> looks)
        {
            looks.Add((at, at.Style));
            for (var child = at.FirstChild; child.IsAlive; child = child.NextSibling)
            {
                Add(child, looks);
            }
        }
    }

    static IEnumerable<Style> Now(List<(Node Node, Style Look)> looks) => looks.Select(static l => l.Node.Style);

    [Theory]
    [MemberData(nameof(Windows))]
    public void An_invalid_control_of_the_Windows_skin_is_drawn_in_the_color_for_errors(string name)
    {
        Node returned = default;
        var invalid = Signal(false);
        Show(name, control => returned = control.Build().State(NodeStates.Invalid, () => invalid.Value), w =>
        {
            var danger = Themes.App.Danger;
            Uses(returned, danger).Should().BeFalse();
            invalid.Value = true;
            w.Draw();
            Uses(returned, danger).Should().BeTrue();
            FocusIn(w, returned);
            Uses(returned, danger).Should().BeTrue();
            invalid.Value = false;
            w.Window.ClearFocus();
            w.Advance(TimeSpan.FromSeconds(1));
            Uses(returned, danger).Should().BeFalse();
        });

        static bool Uses(Node node, Rgba color) => Looks(node).Any(l => l.Look.BorderColor == color || l.Look.TextColor == color);
    }

    [Theory]
    [MemberData(nameof(Titled))]
    public void Long_words_wrap_in_a_narrow_place(string name)
    {
        const string Words = "Warn me before a payment is made from an account that has too little in it";
        Node returned = default, narrow = default;
        Show(name, control => narrow = Div().W(180).FlexCol().Child(returned = control.Titled!(Words)), w =>
        {
            float right = narrow.WindowPosition.X + 180;
            int lines = 0;
            Check(returned);
            lines.Should().BePositive("the words need more than one line");

            void Check(Node node)
            {
                var box = node.WindowBounds().Box;
                box.Right.Should().BeLessThanOrEqualTo(right + 0.5f);
                if (box.Height > 30 && (node.Store.Ui[node.Id].Flags & UiFlags.Text) != 0)
                {
                    lines++;
                }

                for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
                {
                    Check(child);
                }
            }
        });
    }
}
