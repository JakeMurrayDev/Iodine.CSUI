using Iodine.CSUI;
using Iodine.Headless.CSUI;
using Iodine.Validation;
using Iodine.Validation.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.BuildingBlocks;

sealed record Fruit(int Id, string Name, bool OutOfStock);

sealed record Folder(string Path, string Name, Folder[]? Children);

sealed record Person(int Id, string Name, int Commits);

public sealed class Account
{
    public string Email { get; set; } = "";
    public int Age { get; set; }
}

[Validator]
public sealed partial class AccountValidator : Validator<Account>
{
    static void Rules(RuleSet<Account> r)
    {
        r.RuleFor(x => x.Email).NotEmpty().EmailAddress();
        r.RuleFor(x => x.Age).InclusiveBetween(13, 120);
    }
}

static class BuildingBlocks_
{
    static void Open(int id) { }

    static void Conventions()
    {
        #region conventions
        var here = PlatformConventions.Default;              // the running platform's, read from the OS
        PlatformConventions.Current = PlatformConventions.Windows;   // this thread follows Windows from now on
        PlatformConventions.Current = here with { TooltipDelay = TimeSpan.FromMilliseconds(300) };
        #endregion
    }

    static Node List(Signal<IReadOnlyList<Fruit>> fruits)
    {
        #region selectable-list
        var fruit = new ListCollection<Fruit, int>(() => fruits.Value, f => f.Id, f => f.Name, f => f.OutOfStock);
        var chosen = new SelectionModel<int>(SelectionMode.Multiple);
        var list = new SelectableList<int>(fruit, chosen) { OnAction = id => Open(id) };   // Enter, or a double click

        return list.Root(Div().FlexCol().Label("Fruit"))
            .For(() => fruits.Value, f => list.Row(Div().Px(8).Py(4).Child(Text(f.Name))
                .When(NodeStates.Selected, s => s.Bg(t => t.Accent).TextColor(t => t.TextOnAccent))
                .When(NodeStates.Disabled, s => s.TextColor(t => t.TextDisabled)), f.Id));
        #endregion
    }

    static void Selection()
    {
        #region selection
        var chosen = new SelectionModel<int>(SelectionMode.Multiple)
        {
            DisallowEmpty = true,                                   // the last key can't be taken away
            OnChange = (keys, ref details) =>                       // the keys it would hold, as a span
            {
                if (keys.Length > 3)
                {
                    details.Cancel();                               // never more than three
                }
            },
        };
        var details = new ChangeDetails(ChangeReason.None);       // what caused it: code, here
        chosen.Replace(1, ref details);
        chosen.Toggle(4, ref details);
        bool four = chosen.IsSelected(4);                           // a binding re-runs only when key 4 changes
        #endregion
    }

    static Node ListBoxOf(Fruit[] items)
    {
        #region listbox
        var fruit = new ListCollection<Fruit, int>(() => items, f => f.Id, f => f.Name, f => f.OutOfStock);
        var box = new ListBox<int>(fruit);
        return Div().Children(
            box.Label(Text("Fruit")),
            box.Root(Div().FlexCol().H(200).OverflowYScroll())
                .Children(items.Select(f => box.Item(Div().Px(8).Py(4).Child(Text(f.Name)), f.Id)).ToArray()));
        #endregion
    }

    static Node LongList(Fruit[] items)
    {
        #region listbox-virtual
        var fruit = new ListCollection<Fruit, int>(() => items, f => f.Id, f => f.Name);
        var box = new ListBox<int>(fruit, new SelectionModel<int>(SelectionMode.Multiple));
        var view = VirtualList<Fruit>(() => items, 30, row =>
            box.Item(Div().Px(8).Child(Text(() => row.Item.Name)), row, f => f.Id));
        box.Layout = view;                                          // paging by what shows; End reaches the last
        return box.Root(view.Node).H(300);
        #endregion
    }

    static Node TreeOf(Folder[] roots)
    {
        #region tree-view
        var folders = new TreeCollection<Folder, string>(() => roots, f => f.Children, f => f.Path, f => f.Name);
        var tree = new Tree<Folder, string>(folders);
        return tree.Root(Div().FlexCol().Label("Files")).For(() => folders.Items, f => tree.Item(
            Div().Flex().Gap(4).Children(
                tree.Toggle(Div().W(14).Child(Text(() => folders.IsExpanded(f.Path) ? "▾" : "▸")), f.Path),
                Text(f.Name)), f.Path));
        #endregion
    }

    static Node TableOf(Person[] people)
    {
        #region table
        var sort = Signal<SortDescriptor?>(null);
        var sorted = Memo<IReadOnlyList<Person>>(() => sort.Value switch
        {
            { Column: "commits", Direction: SortDirection.Descending } => people.OrderByDescending(p => p.Commits).ToArray(),
            { Column: "commits" } => people.OrderBy(p => p.Commits).ToArray(),
            _ => people,
        });
        var rows = new ListCollection<Person, int>(() => sorted.Value, p => p.Id, p => p.Name);
        var table = new Table<int>(rows, sort: sort);
        return table.Root(Div().FlexCol().Label("Contributors")).Children(
            table.Header(Div().FlexRow().Children(
                table.Column(Div().W(160).Child(Text("Name")), "name"),
                table.Column(Div().W(100).Child(Text(() => Arrow(table.DirectionOf("commits")))), "commits", sortable: true))),
            Div().FlexCol().For(() => sorted.Value, p => table.Row(Div().FlexRow().Children(
                table.RowHeader(Div().W(160).Child(Text(p.Name))),
                table.Cell(Div().W(100).Child(Text(p.Commits)))), p.Id)));
        #endregion
    }

    static string Arrow(SortDirection? direction) => direction switch
    {
        SortDirection.Ascending => "Commits ▲",
        SortDirection.Descending => "Commits ▼",
        _ => "Commits",
    };

    static Node Dialog(Action save, Action close, Action discard)
    {
        #region dialog-buttons
        return DialogButtons(
            confirm: Div().OnClick(_ => save()).AccessKey('s').Child(Text("Save")),
            cancel: Div().OnClick(_ => close()).Child(Text("Cancel")),
            alternative: Div().OnClick(_ => discard()).AccessKey('d').Child(Text("Don't Save")));
        #endregion
    }

    static Node SignUp(Signal<string> address, Signal<string> age)
    {
        #region form
        var form = new Form
        {
            Timing = FormValidationTiming.OnBlur,          // messages show once a field is left
            OnSubmit = ct => ValueTask.CompletedTask,      // called only when every validator passed
        };
        var email = new FormField("Email") { Required = true, Validate = () => address.Value.Length == 0 ? "Enter your email address" : null };
        return form.Root(Div().FlexCol().Gap(12), () => Div().FlexCol().Gap(4).Children(
            email.Label(Text("Email")),
            email.Control(TextField(address, "ada@example.org")
                .When(NodeStates.Invalid, s => s.BorderColor(t => t.Danger)), () => address.Value),
            email.ErrorText(Div().TextColor(t => t.Danger)),
            form.SubmitButton(Div().Child(Text("Create account")))));
        #endregion
    }

    static Node Trip(Signal<string> name, Signal<double?> guests, Signal<double?> beds, Signal<bool> open)
    {
        #region form-summary
        var form = new Form();
        return form.Root(Div().FlexCol().Gap(12), () => Div().FlexCol().Gap(12).Children(
            form.ErrorSummary(Div().FlexCol()).Children(
                form.ErrorSummaryTitle(Text(() => $"{form.Errors.Length} left to put right")),
                Div().FlexCol().For(() => form.Errors, error => form.ErrorLink(Text(error.Text).Underline(), error))),
            Who(),
            form.SubmitButton(Div().Child(Text("Book")))));

        Node Who()
        {
            var group = new FormGroup { Reveal = () => open.Value = true };     // a link to a field in here opens it
            var party = new FormField("guests")
            {
                Validate = () => guests.Value > beds.Value ? "More guests than beds" : null,     // follows both
            };
            return group.Root(Div().FlexCol(), () => Div().FlexCol().Children(
                group.Legend(Text("Who is coming?").OnClick(_ => open.Value = !open.Peek())),
                Div().FlexCol().Hidden(() => !open.Value).Children(
                    party.Label(Text("Guests")),
                    party.Control(new NumberField(guests).Input(TextField()), () => guests.Value),
                    party.ErrorText(Div()))));
        }
        #endregion
    }

    static Form Sending(Func<CancellationToken, ValueTask<string?>> book)
    {
        #region form-report
        Form form = null!;
        form = new Form
        {
            OnSubmit = async ct =>
            {
                if (await book(ct) is { } refusal)
                {
                    var said = new FormValidationResult();
                    said.Add("guests", refusal);                // AddFormMessage for the form as a whole
                    form.Report(said);
                }
            },
        };
        #endregion
        return form;
    }

    static void Validate(Form form, Signal<string> address, Signal<string> age)
    {
        #region validate-with
        var rules = form.ValidateWith(
            () => new Account { Email = address.Value, Age = int.TryParse(age.Value, out int a) ? a : 0 },
            AccountValidator.Instance);                    // a path such as "Email" names the field
        OnCleanup(rules.Dispose);
        #endregion
    }
}
