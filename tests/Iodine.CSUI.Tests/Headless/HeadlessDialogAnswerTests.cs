using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Buttons of a dialog that do something before it closes: one that refuses or waits, and one that submits the form in it.
/// Whatever ends the dialog first wins, and what was under way is told to stop if the person ended it.
/// </summary>
public class HeadlessDialogAnswerTests
{
    static Node Button(string name) => Div().W(80).H(30).Label(name);

    sealed class Asking
    {
        public readonly Signal<bool> Open = Signal(true);
        public readonly List<TaskCompletionSource<bool>> Asked = [];
        public readonly List<CancellationToken> Stops = [];
        public readonly Dialog Dialog;
        public Exception? Failed;

        public Asking() => Dialog = new Dialog(Open);

        public ValueTask<bool> Save(CancellationToken stop)
        {
            Asked.Add(new TaskCompletionSource<bool>());
            Stops.Add(stop);
            return new ValueTask<bool>(Asked[^1].Task);
        }

        public TestWindow Show(Func<Node> inside) => new(() => Div().SizeFull().ErrorBoundary(
            () => Div().Children(
                Button("Behind").OnClick(static _ => { }),
                Dialog.Portal(() => Dialog.Popup(Div().W(400).P(20).FlexCol().Children(Dialog.Title(Text("Edit")), inside())))),
            (e, _) =>
            {
                Failed = e;
                return Text("failed");
            }));
    }

    [Fact]
    public void A_button_refuses_or_lets_the_dialog_close() => TestWindow.Run(() =>
    {
        var ask = new Asking();
        bool ready = false;
        using var w = ask.Show(() => ask.Dialog.Answer(Button("Save"), _ => ValueTask.FromResult(ready)));
        w.Click(w.Get(Role.Button, "Save")).Draw();
        ask.Open.Value.Should().BeTrue();
        ask.Dialog.Waiting.Should().BeFalse();
        ready = true;
        w.Click(w.Get(Role.Button, "Save")).Draw();
        ask.Open.Value.Should().BeFalse();
        ask.Dialog.Reason.Should().Be(ChangeReason.ClosePress);
    });

    [Fact]
    public void A_button_that_waits_keeps_the_dialog_and_its_focus_and_is_pressed_once() => TestWindow.Run(() =>
    {
        var ask = new Asking();
        using var w = ask.Show(() => ask.Dialog.Answer(Button("Save"), ask.Save));
        w.Draw().Key(Key.Enter).Draw();
        ask.Dialog.Waiting.Should().BeTrue();
        ask.Open.Value.Should().BeTrue();
        var save = w.Get(Role.Button, "Save");
        save.States.Should().HaveFlag(AccessStates.Disabled);
        w.Tree.Focus!.Name.Should().Be("Save");
        w.Click(save).Key(Key.Enter).Draw();
        ask.Asked.Should().ContainSingle();
        ask.Asked[0].SetResult(false);
        w.Draw().Draw();
        (ask.Open.Value, ask.Dialog.Waiting).Should().Be((true, false));
        w.Get(Role.Button, "Save").States.Should().NotHaveFlag(AccessStates.Disabled);
        w.Key(Key.Enter).Draw();
        ask.Asked[1].SetResult(true);
        w.Draw().Draw();
        ask.Open.Value.Should().BeFalse();
    });

    [Fact]
    public void Closing_it_meanwhile_stops_the_work_which_then_closes_nothing() => TestWindow.Run(() =>
    {
        var ask = new Asking();
        using var w = ask.Show(() => Div().Children(ask.Dialog.Answer(Button("Save"), ask.Save), ask.Dialog.Close(Button("Cancel"))));
        w.Draw().Click(w.Get(Role.Button, "Save")).Draw();
        w.Click(w.Get(Role.Button, "Cancel")).Draw();
        ask.Open.Value.Should().BeFalse("the other button is not held up");
        ask.Stops[0].IsCancellationRequested.Should().BeTrue();
        ask.Open.Value = true;
        w.Draw();
        ask.Asked[0].SetResult(true);
        w.Draw().Draw();
        ask.Open.Value.Should().BeTrue("that was the last opening's answer");

        w.Click(w.Get(Role.Button, "Save")).Draw();
        ask.Open.Value = false;
        w.Draw().Draw();
        ask.Stops[1].IsCancellationRequested.Should().BeFalse("the app closed it, and lets the work go on");
    });

    [Fact]
    public void Another_answer_takes_over_from_the_one_that_waits() => TestWindow.Run(() =>
    {
        var ask = new Asking();
        bool dropped = false;
        using var w = ask.Show(() => Div().Children(
            ask.Dialog.Answer(Button("Save"), ask.Save),
            ask.Dialog.Answer(Button("Drop"), _ => ValueTask.FromResult(dropped = true))));
        w.Draw().Click(w.Get(Role.Button, "Save")).Draw();
        w.Click(w.Get(Role.Button, "Drop")).Draw();
        (dropped, ask.Open.Value, ask.Stops[0].IsCancellationRequested).Should().Be((true, false, true));
    });

    [Fact]
    public void An_error_goes_to_the_boundary_around_the_button() => TestWindow.Run(() =>
    {
        var ask = new Asking();
        using var w = ask.Show(() => ask.Dialog.Answer(Button("Save"), ask.Save));
        w.Draw().Click(w.Get(Role.Button, "Save")).Draw();
        ask.Asked[0].SetException(new IOException("disk full"));
        w.Draw().Draw();
        ask.Failed.Should().BeOfType<IOException>();
        ask.Dialog.Waiting.Should().BeFalse();
    });

    sealed class Naming
    {
        public readonly Signal<string> Name = Signal("");
        public readonly List<string> Saved = [];
        public TaskCompletionSource? Wait;
        public CancellationToken Stop;
        public Form Form = null!;

        public Node Build(bool two = false)
        {
            Form = new Form
            {
                OnSubmit = async stop =>
                {
                    Stop = stop;
                    if (Wait is { } wait)
                    {
                        await wait.Task.WaitAsync(stop);
                    }

                    Saved.Add(Name.Peek());
                },
            };
            return Form.Root(Div().FlexCol(), () =>
            {
                var field = new FormField("name") { Validate = () => Name.Value.Length == 0 ? "Enter a name" : null };
                var fields = Div().FlexCol().Children(field.Label(Text("Name")), field.Control(TextField(Name).W(200), () => Name.Value), field.ErrorText(Div()));
                return two ? fields.Child(TextField(Signal("")).W(200).Label("Note")) : fields;
            });
        }
    }

    static (Asking Ask, Naming Naming, TestWindow Window) Form(bool two = false, Func<CancellationToken, ValueTask<bool>>? closing = null)
    {
        var ask = new Asking();
        var naming = new Naming();
        var w = ask.Show(() => Div().Children(naming.Build(two), ask.Dialog.Submit(Button("Rename"), closing), ask.Dialog.Close(Button("Cancel"))));
        return (ask, naming, w.Draw());
    }

    [Fact]
    public void Its_button_submits_the_form_and_the_dialog_stays_while_a_field_is_wrong() => TestWindow.Run(() =>
    {
        var (ask, naming, w) = Form();
        using var _ = w;
        w.Tree.Focus!.Name.Should().Be("Name");
        w.Click(w.Get(Role.Button, "Rename")).Draw();
        ask.Open.Value.Should().BeTrue();
        w.GetByText("Enter a name").Should().NotBeNull();
        w.Tree.Focus!.Name.Should().Be("Name", "focus goes to what is wrong");
        naming.Saved.Should().BeEmpty();
        w.Type("Report").Click(w.Get(Role.Button, "Rename")).Draw();
        naming.Saved.Should().Equal("Report");
        ask.Open.Value.Should().BeFalse();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Enter_in_a_field_submits_once_and_closes(bool two) => TestWindow.Run(() =>
    {
        var (ask, naming, w) = Form(two);
        using var _ = w;
        w.Type("Report").Key(Key.Enter).Draw();
        naming.Saved.Should().Equal("Report");
        ask.Open.Value.Should().BeFalse();
    });

    [Fact]
    public void It_stays_while_the_submit_runs_and_Escape_stops_it() => TestWindow.Run(() =>
    {
        var (ask, naming, w) = Form();
        using var _ = w;
        naming.Wait = new TaskCompletionSource();
        w.Type("Report").Click(w.Get(Role.Button, "Rename")).Draw();
        (ask.Open.Value, ask.Dialog.Waiting).Should().Be((true, true));
        w.Get(Role.Button, "Rename").States.Should().HaveFlag(AccessStates.Disabled);
        w.Get(Role.Button, "Cancel").States.Should().NotHaveFlag(AccessStates.Disabled);
        w.Key(Key.Escape).Draw();
        ask.Open.Value.Should().BeFalse();
        naming.Stop.IsCancellationRequested.Should().BeTrue();
        naming.Wait = null;
        ask.Open.Value = true;
        w.Draw().Draw();
        ask.Dialog.Waiting.Should().BeFalse();
        w.Key(Key.Enter).Draw();
        naming.Saved.Should().Equal("Report");
        ask.Open.Value.Should().BeFalse();
    });

    [Fact]
    public void What_its_button_does_then_can_still_keep_the_dialog() => TestWindow.Run(() =>
    {
        int asked = 0;
        var (ask, naming, w) = Form(closing: _ => ValueTask.FromResult(++asked == 2));
        using var _ = w;
        w.Type("Report").Click(w.Get(Role.Button, "Rename")).Draw();
        (asked, ask.Open.Value, naming.Saved.Count).Should().Be((1, true, 1));
        w.Click(w.Get(Role.Button, "Rename")).Draw();
        (asked, ask.Open.Value, naming.Saved.Count).Should().Be((2, false, 2));
    });

    [Fact]
    public void Without_a_form_the_submit_button_closes_the_dialog() => TestWindow.Run(() =>
    {
        var ask = new Asking();
        using var w = ask.Show(() => ask.Dialog.Submit(Button("Done")));
        w.Draw().Click(w.Get(Role.Button, "Done")).Draw();
        ask.Open.Value.Should().BeFalse();
    });

    [Fact]
    public void A_form_behind_the_dialog_is_not_its_form() => TestWindow.Run(() =>
    {
        var ask = new Asking();
        var behind = new Naming();
        using var w = new TestWindow(() => Div().SizeFull().Children(behind.Build(),
            ask.Dialog.Portal(() => ask.Dialog.Popup(Div().Children(ask.Dialog.Title(Text("Sure?")), ask.Dialog.Submit(Button("Yes")))))));
        w.Draw().Click(w.Get(Role.Button, "Yes")).Draw();
        ask.Open.Value.Should().BeFalse();
        behind.Form.Errors.Should().BeEmpty();
    });
}
