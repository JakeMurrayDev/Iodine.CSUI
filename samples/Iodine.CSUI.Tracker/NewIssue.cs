using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tracker;

/// <summary>
/// Checks a new issue's title against the store: present, and not one another issue has. The lookup takes the store's
/// latency, and a newer check cancels it.
/// </summary>
sealed class TitleCheck(IssueStore store, Func<string> title) : IFormValidator
{
    public const string Field = "title";

    public async ValueTask<FormValidationResult> ValidateAsync(FormValidationRequest request, CancellationToken cancellationToken)
    {
        var result = new FormValidationResult();
        if (request.IsFieldScoped && request.FieldName != Field)
        {
            return result;
        }

        string t = title().Trim();
        if (t.Length == 0)
        {
            result.Add(Field, "Give the issue a title.");
            return result;
        }

        if (await store.TitleTakenAsync(t, 0, cancellationToken))
        {
            result.Add(Field, $"An issue is already called “{t}”.");
        }

        return result;
    }
}

public sealed partial class TrackerApp
{
    /// <summary>Gets the form of the new issue dialog while it is open.</summary>
    internal Form? NewIssueForm { get; private set; }

    /// <summary>Opens the dialog for a new issue.</summary>
    public void ShowNewIssue() => _newIssue.Show();

    Node NewIssueDialog() => _newIssue.Portal(() =>
    {
        var title = Signal("");
        var status = Signal(IssueStatus.Todo);
        var form = new Form
        {
            Timing = FormValidationTiming.OnChange,
            OnSubmit = async cancel =>
            {
                var issue = Store.New(title.Peek(), status.Peek());
                await Store.PutAsync(issue, cancel);
                Created(issue);
            },
        };
        var check = form.AddValidator(new TitleCheck(Store, () => title.Peek()));
        NewIssueForm = form;
        OnCleanup(() =>
        {
            form.Reset();
            check.Dispose();
            NewIssueForm = null;
        });
        return Div().Children(
            _newIssue.Backdrop(Look.Backdrop(Div())),
            _newIssue.Viewport(Look.Centered(Div()).Child(_newIssue.Popup(Look.DialogBox(Div()).Child(
                form.Root(Div().FlexCol().Gap(12).Label("New issue"), () => Fields(form, title, status)))))));
    });

    // The field joins the form only if it is made while the form builds its content.
    Node Fields(Form form, Signal<string> title, Signal<IssueStatus> status)
    {
        var field = new FormField(TitleCheck.Field) { Required = true };
        return Div().FlexCol().Gap(12).Children(
            _newIssue.Title(Text("New issue").TextLg().SemiBold()),
            Div().FlexCol().Gap(4).Children(
                field.Label(Look.Muted(Text("Title").TextXs().SemiBold())),
                field.Control(Look.Field(TextField(title, "What needs doing?")).WFull()
                    .When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger)), () => title.Value),
                field.ErrorText(Div().TextXs().TextColor(static t => t.Danger))),
            Look.Labelled("Status", Look.Segmented("Status", status, Names.Statuses, Names.Of)),
            Div().Flex().ItemsCenter().Gap(8).Children(
                Look.Muted(Text(() => form.IsSubmitting ? "Saving…" : "")),
                Div().Flex1(),
                _newIssue.Close(Look.ButtonBox(Div()).Focusable().Label("Cancel").Child(Text("Cancel"))),
                form.SubmitButton(Look.ButtonBox(Div()).Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
                    .Focusable().Label("Create issue").Child(Text("Create issue")))));
    }

    void Created(Issue issue)
    {
        _newIssue.Hide();
        var details = new ChangeDetails(ChangeReason.None);
        Selection.Replace(issue.Id, ref details);
        _status.Value = $"Made {issue.Key}";
        After(TimeSpan.Zero, () =>
        {
            if (View.Peek() == TrackerView.Inbox && _list is not null)
            {
                _list.SetCurrent(issue.Id);
            }
        });
    }
}
