using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Which form Enter submits, and when a form with no button of its own submits itself.</summary>
public sealed class FormEnterTests
{
    /// <summary>A form that counts how often it was submitted, with so many fields and, if asked, a submit button.</summary>
    sealed class Counted(string name, int fields = 1, bool button = true)
    {
        public int Submitted;
        public readonly Signal<bool> ButtonDisabled = Signal(false), SecondShows = Signal(true);

        public Node Build(Func<Node>? more = null)
        {
            var form = new Form
            {
                OnSubmit = _ =>
                {
                    Submitted++;
                    return default;
                },
            };
            return form.Root(Div().FlexCol().Label(name), () =>
            {
                var content = Div().FlexCol();
                for (int i = 0; i < fields; i++)
                {
                    var field = TextField("").Label($"{name} {i}");
                    content.Child(i == 1 ? Div().Hidden(() => !SecondShows.Value).Child(field) : field);
                }

                content.Children(TextArea("").Label($"{name} notes").H(40), Div().H(20).Role(Role.CheckBox).Focusable().Label($"{name} check"));
                if (button)
                {
                    content.Child(form.SubmitButton(Div().H(20).Label($"Send {name}")).Disabled(() => ButtonDisabled.Value));
                }

                return more is null ? content : content.Child(more());
            });
        }
    }

    static void EnterIn(TestWindow w, string name)
    {
        w.GetByText(name).Node.Focus();
        w.Key(Key.Enter);
    }

    [Fact]
    public void A_submit_button_answers_Enter_from_inside_its_own_form_alone() => TestWindow.Run(() =>
    {
        var one = new Counted("one", fields: 2);
        var two = new Counted("two");
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(one.Build(), two.Build(), TextField("").Label("outside")));
        EnterIn(w, "outside");
        (one.Submitted, two.Submitted).Should().Be((0, 0), "the field is in neither form");
        EnterIn(w, "one 0");
        EnterIn(w, "one 1");
        EnterIn(w, "one check");
        (one.Submitted, two.Submitted).Should().Be((3, 0));
        EnterIn(w, "two 0");
        (one.Submitted, two.Submitted).Should().Be((3, 1));
        w.Window.ClearFocus();
        w.Key(Key.Enter);
        EnterIn(w, "one notes");
        (one.Submitted, two.Submitted).Should().Be((3, 1), "Enter is a new line in an area, and nothing at all where nothing has focus");
    });

    [Fact]
    public void A_held_Enter_submits_once() => TestWindow.Run(() =>
    {
        foreach (bool button in new[] { false, true })
        {
            var one = new Counted("one", button: button);
            using var w = new TestWindow(() => Div().SizeFull().Child(one.Build()));
            EnterIn(w, "one 0");
            w.Window.Dispatch(new KeyDownEvent(Key.Enter, IsRepeat: true)).Should().BeTrue();
            one.Submitted.Should().Be(1);
        }
    });

    [Fact]
    public void In_a_modal_dialog_a_submit_button_answers_from_anywhere_in_the_dialog() => TestWindow.Run(() =>
    {
        var form = new Counted("form", fields: 2);
        var behind = new Counted("behind");
        var dialog = new Dialog();
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            behind.Build(),
            dialog.Trigger(Div().H(20).Label("Open")),
            dialog.Portal(() => dialog.Popup(Div().FlexCol()).Children(form.Build(), TextField("").Label("beside")))));
        w.Click(w.GetByText("Open")).Advance(TimeSpan.FromMilliseconds(300));
        EnterIn(w, "beside");
        (form.Submitted, behind.Submitted).Should().Be((1, 0));
        EnterIn(w, "form 1");
        (form.Submitted, behind.Submitted).Should().Be((2, 0));
        w.Window.ClearFocus();
        w.Key(Key.Enter);
        (form.Submitted, behind.Submitted).Should().Be((3, 0));
    });

    [Fact]
    public void Two_forms_in_a_modal_dialog_each_answer_their_own() => TestWindow.Run(() =>
    {
        var one = new Counted("one", fields: 2);
        var two = new Counted("two", fields: 2);
        var three = new Counted("three", fields: 2, button: false);
        var dialog = new Dialog(open: true);
        using var w = new TestWindow(() => Div().SizeFull().Child(
            dialog.Portal(() => dialog.Popup(Div().FlexCol()).Children(one.Build(), two.Build(), three.Build()))));
        w.Advance(TimeSpan.FromMilliseconds(300));
        EnterIn(w, "two 0");
        EnterIn(w, "one 0");
        EnterIn(w, "one 1");
        EnterIn(w, "three 0");
        (one.Submitted, two.Submitted, three.Submitted).Should().Be((2, 1, 0), "a form with no button and two fields doesn't press another's");
    });

    [Fact]
    public void A_form_around_a_modal_dialog_is_submitted_by_its_button_in_the_dialog() => TestWindow.Run(() =>
    {
        int submitted = 0;
        var form = new Form { OnSubmit = _ => { submitted++; return default; } };
        var dialog = new Dialog(open: true);
        using var w = new TestWindow(() => form.Root(Div().SizeFull(), () =>
            dialog.Portal(() => dialog.Popup(Div().FlexCol()).Children(TextField("").Label("name"), form.SubmitButton(Div().H(20).Label("Send"))))));
        w.Advance(TimeSpan.FromMilliseconds(300));
        EnterIn(w, "name");
        submitted.Should().Be(1);
    });

    [Fact]
    public void Enter_in_a_popup_opened_from_a_form_is_the_popups_own() => TestWindow.Run(() =>
    {
        foreach (bool button in new[] { false, true })
        {
            var form = new Counted("form", button: button);
            var popover = new Popover();
            using var w = new TestWindow(() => Div().SizeFull().Child(form.Build(() => Div().Children(
                popover.Trigger(Div().H(20).Label("Open")),
                popover.Portal(() => popover.Positioner(Div()).Child(popover.Popup(Div().W(100).H(40)).Child(TextField("").Label("find"))))))));
            w.Click(w.GetByText("Open")).Advance(TimeSpan.FromMilliseconds(300));
            EnterIn(w, "find");
            form.Submitted.Should().Be(0);
            EnterIn(w, "form 0");
            form.Submitted.Should().Be(1, "the field in the popup isn't one of the form's");
        }
    });

    [Fact]
    public void A_form_with_one_text_field_and_no_submit_button_submits_itself() => TestWindow.Run(() =>
    {
        var one = new Counted("one", fields: 1, button: false);
        var two = new Counted("two", fields: 2, button: false);
        var none = new Counted("none", fields: 0, button: false);
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(one.Build(), two.Build(), none.Build(), TextField("").Label("outside")));
        EnterIn(w, "outside");
        EnterIn(w, "one 0");
        EnterIn(w, "two 0");
        EnterIn(w, "none check");
        (one.Submitted, two.Submitted, none.Submitted).Should().Be((1, 0, 0));
        two.SecondShows.Value = false;
        EnterIn(w, "two 0");
        two.Submitted.Should().Be(1, "only one of its fields shows");
    });

    [Fact]
    public void A_form_whose_submit_button_is_disabled_isnt_submitted() => TestWindow.Run(() =>
    {
        var one = new Counted("one");
        using var w = new TestWindow(() => Div().SizeFull().Child(one.Build()));
        one.ButtonDisabled.Value = true;
        EnterIn(w, "one 0");
        one.Submitted.Should().Be(0);
        one.ButtonDisabled.Value = false;
        EnterIn(w, "one 0");
        one.Submitted.Should().Be(1);
    });

    /// <summary>A button that is disabled says that the form can't be submitted now, whichever key it answers.</summary>
    [Theory]
    [InlineData("submit and default"), InlineData("default"), InlineData("default in a dialog")]
    public void A_form_whose_default_button_is_disabled_isnt_submitted(string which) => TestWindow.Run(() =>
    {
        var off = Signal(true);
        int submitted = 0;
        var form = new Form { OnSubmit = _ => { submitted++; return default; } };
        Node Content() => form.Root(Div().FlexCol(), () =>
        {
            var save = Div().H(20).Label("Save");
            return Div().Children(TextField("").Label("name"),
                (which == "submit and default" ? form.SubmitButton(save) : save.OnClick(_ => form.RequestSubmit())).DefaultButton().Disabled(() => off.Value));
        });
        var dialog = new Dialog(open: true);
        using var w = new TestWindow(() => Div().SizeFull().Child(which == "default in a dialog" ? dialog.Portal(() => dialog.Popup(Div().FlexCol()).Child(Content())) : Content()));
        w.Advance(TimeSpan.FromMilliseconds(300));
        EnterIn(w, "name");
        submitted.Should().Be(0);
        off.Value = false;
        EnterIn(w, "name");
        submitted.Should().Be(1);
    });

    /// <summary>The dialog's button is disabled while the app says whether the dialog may close, so Enter creates nothing twice.</summary>
    [Fact]
    public void Enter_submits_once_while_a_dialog_waits_to_close() => TestWindow.Run(() =>
    {
        int created = 0, asked = 0;
        var may = new TaskCompletionSource<bool>();
        var form = new Form { OnSubmit = _ => { created++; return default; } };
        var dialog = new Dialog(open: true);
        using var w = new TestWindow(() => Div().SizeFull().Child(dialog.Portal(() => dialog.Popup(Div().FlexCol()).Children(
            form.Root(Div().FlexCol(), () => TextField("x").Label("name")),
            dialog.Submit(Div().H(20).Label("Create"), closing: async _ =>
            {
                asked++;
                return await may.Task;
            })))));
        w.Advance(TimeSpan.FromMilliseconds(300));
        EnterIn(w, "name");
        EnterIn(w, "name");
        EnterIn(w, "name");
        (created, asked).Should().Be((1, 1));
    });

    [Fact]
    public void A_default_button_still_answers_for_its_whole_window_but_for_a_form_with_a_button_of_its_own() => TestWindow.Run(() =>
    {
        var with = new Counted("with");
        var without = new Counted("without", button: false);
        int pressed = 0;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            with.Build(), without.Build(), TextField("").Label("outside"), Div().H(20).Label("Save").DefaultButton().OnClick(_ => pressed++)));
        EnterIn(w, "outside");
        pressed.Should().Be(1);
        EnterIn(w, "with 0");
        (pressed, with.Submitted).Should().Be((1, 1), "the form's own button is nearer");
        EnterIn(w, "without 0");
        (pressed, without.Submitted).Should().Be((2, 0), "a form with no button leaves Enter to the default button, which may submit it");
    });

    [Fact]
    public void A_form_in_a_popup_submits_itself_whatever_the_windows_default_button_is() => TestWindow.Run(() =>
    {
        var form = new Counted("form", button: false);
        int pressed = 0;
        var popover = new Popover();
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Div().H(20).Label("Save").DefaultButton().OnClick(_ => pressed++),
            popover.Trigger(Div().H(20).Label("Open")),
            popover.Portal(() => popover.Positioner(Div()).Child(popover.Popup(Div().W(100).H(100)).Child(form.Build())))));
        w.Click(w.GetByText("Open")).Advance(TimeSpan.FromMilliseconds(300));
        EnterIn(w, "form 0");
        (form.Submitted, pressed).Should().Be((1, 0));
    });

    [Fact]
    public void Of_several_submit_buttons_Enter_presses_the_first_on_the_page_that_works() => TestWindow.Run(() =>
    {
        var pressed = new List<string>();
        var first = Signal(false);
        var form = new Form();
        using var w = new TestWindow(() => Div().SizeFull().Child(form.Root(Div().FlexCol(), () =>
        {
            var last = form.SubmitButton(Div().H(20).Label("Last").OnClick(_ => pressed.Add("Last")));
            return Div().FlexCol().Child(TextField("").Label("name"))
                .Show(() => first.Value, () => form.SubmitButton(Div().H(20).Label("First").OnClick(_ => pressed.Add("First"))))
                .Child(last);
        })));
        EnterIn(w, "name");
        first.Value = true;
        EnterIn(w, "name");
        first.Value = false;
        EnterIn(w, "name");
        pressed.Should().Equal("Last", "First", "Last");
    });

    [Fact]
    public void A_submit_button_made_a_default_button_too_answers_for_its_whole_window() => TestWindow.Run(() =>
    {
        int submitted = 0;
        var form = new Form { OnSubmit = _ => { submitted++; return default; } };
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            form.Root(Div().FlexCol(), () => Div().Children(TextField("").Label("name"), form.SubmitButton(Div().H(20).Label("Send")).DefaultButton())),
            TextField("").Label("outside")));
        EnterIn(w, "outside");
        EnterIn(w, "name");
        submitted.Should().Be(2);
    });

    [Fact]
    public void A_field_with_suggestions_submits_once_they_are_closed() => TestWindow.Run(() =>
    {
        int submitted = 0;
        var form = new Form { OnSubmit = _ => { submitted++; return default; } };
        var box = new Combobox<string>(new ListCollection<string, string>(static () => ["Food", "Fuel"], static t => t, static t => t));
        using var w = new TestWindow(() => Div().SizeFull().Child(form.Root(Div(), () => Div().Children(
            box.Input(TextField()).Label("category"),
            box.Popover(() => Div().Child(box.List(Div().W(200)).Children(
                box.Item(Div().H(20).Child(Text("Food")), "Food"), box.Item(Div().H(20).Child(Text("Fuel")), "Fuel"))))))));
        w.GetByText("category").Node.Focus();
        w.Type("fu").Advance(TimeSpan.FromMilliseconds(300));
        w.Key(Key.Down).Key(Key.Enter).Advance(TimeSpan.FromMilliseconds(300));
        submitted.Should().Be(0, "Enter took the suggestion");
        w.Key(Key.Enter);
        submitted.Should().Be(1);
    });

    [Fact]
    public void A_form_removed_is_forgotten() => TestWindow.Run(() =>
    {
        var shows = Signal(true);
        var one = new Counted("one");
        using var w = new TestWindow(() => Div().SizeFull().FlexCol()
            .Show(() => shows.Value, () => one.Build(), () => Div().FlexCol().Children(Div().Child(TextField("").Label("name")), Div().H(20).Focusable().Label("after"))));
        EnterIn(w, "one 0");
        shows.Value = false;
        w.Draw();
        EnterIn(w, "name");
        EnterIn(w, "after");
        one.Submitted.Should().Be(1);
    });

    /// <summary>Enter in a form looks for its button and its fields without making anything.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Enter_that_submits_nothing_allocates_nothing() => TestWindow.Run(() =>
        {
            var two = new Counted("two", fields: 2, button: false);
            using var w = new TestWindow(() => Div().SizeFull().Child(two.Build()));
            w.GetByText("two 0").Node.Focus();
            w.CheckAllocations(_ => w.Window.Dispatch(new KeyDownEvent(Key.Enter)));
        });
    }
}
