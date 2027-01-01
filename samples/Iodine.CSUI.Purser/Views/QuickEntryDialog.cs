using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>A form for a transaction, over the window, from a shortcut or a button.</summary>
sealed class QuickEntryDialog
{
    readonly PurserApp _app;
    readonly Signal<bool> _open = Signal(false);
    readonly ListCollection<string, string> _categories = new(static () => Categories.All, static c => c, static c => c);
    readonly ListCollection<string, string> _accounts = new(static () => Categories.Accounts, static a => a, static a => a);

    /// <summary>Everyone paid, and everyone who paid, most often first.</summary>
    readonly ListCollection<string, string> _payees;

    public QuickEntryDialog(PurserApp app)
    {
        _app = app;
        var payees = Memo<IReadOnlyList<string>>(() => [.. app.Book.All.GroupBy(static t => t.Payee).OrderByDescending(static g => g.Count()).Select(static g => g.Key)]);
        _payees = new(() => payees.Value, static p => p, static p => p);
    }

    public void Show() => _open.Value = true;

    public Node Build() => Win.ContentDialog(_open, "New transaction", Fields, [new WinDialogButton("Add", IsDefault: true), new WinDialogButton("Cancel")], width: 460);

    Node Fields()
    {
        var (payee, amount, memo, flow, date) = (Signal(""), Signal<decimal?>(null), Signal(""), Signal(Flow.Out), Signal(_app.Today));
        var category = new SelectionModel<string>(SelectionMode.Single);
        var account = new SelectionModel<string>(SelectionMode.Single) { DisallowEmpty = true };
        var byCode = new ChangeDetails(ChangeReason.Initial);
        account.Replace(Categories.Accounts[0], ref byCode);
        var paid = Money.Field(amount, least: 0);
        string? Ruled() => category.IsEmpty ? _app.Book.RuleFor(payee.Value.Trim())?.Category : null;
        var form = new Form
        {
            ErrorFocus = FormErrorFocus.FirstInvalid,
            OnSubmit = _ =>
            {
                decimal value = amount.Peek()!.Value;
                var made = new Transaction(_app.Book.NextId, date.Peek(), payee.Peek().Trim(),
                    category.TryGetFirst(out var picked) ? picked : Untrack(Ruled) ?? Categories.None,
                    account.TryGetFirst(out var from) ? from : Categories.Accounts[0], flow.Peek() == Flow.In ? value : -value, memo.Peek().Trim())
                {
                    Clearing = Clearing.Pending,
                };
                _app.Add(made);
                return default;
            },
        };
        return form.Root(Div(), () =>
        {
            var payeeField = new FormField("payee") { Required = true, Validate = () => payee.Value.Trim().Length == 0 ? "Say who it was paid to or came from" : null };
            var amountField = new FormField("amount") { Required = true, Validate = () => Money.Problem(paid) };
            var dateField = new FormField("date") { Validate = () => date.Value > _app.Today.AddYears(1) ? "Choose a day within a year from now" : null };
            var memoField = new FormField("memo") { Validate = () => memo.Value.Length > Categories.LongestMemo ? $"Use {Categories.LongestMemo} characters at most" : null };
            return Div().FlexCol().Gap(16).Children(
                Checked(payeeField, Win.AutoSuggestBox(_payees, payee, "Shop, person or employer", "Payee").WFull(), () => payee.Value),
                Div().FlexRow().FlexWrap().Gap(16).ItemsStart().Children(
                    Checked(amountField, Win.NumberBox(paid, "Amount").WFull(), () => amount.Value).Flex1().MinW(Length.Text(150)),
                    Div().FlexCol().Gap(8).Children(Text("Kind"), Win.SelectorBar(flow, [(Flow.Out, "Money out"), (Flow.In, "Money in")]).Label("Kind"))),
                Div().FlexRow().FlexWrap().Gap(16).ItemsStart().Children(
                    Div().FlexCol().Gap(4).Flex1().MinW(Length.Text(150)).Children(
                        Win.ComboBox(_categories, category, "Choose one", "Category"),
                        Look.Muted(Text(() => $"Your rules say {Ruled()}").TextSize(12)).Hidden(() => Ruled() is null).Live()),
                    Win.ComboBox(_accounts, account, header: "Account").Flex1().MinW(Length.Text(150))),
                Checked(dateField, DateFields.Day(date, _app.Today), () => date.Value),
                Checked(memoField, Win.TextBox(memo, "What it was for", header: "Memo"), () => memo.Value));
        });
    }

    /// <summary>A control with what is wrong with it underneath.</summary>
    static Node Checked<T>(FormField field, Node control, Func<T> value) => Div().FlexCol().Gap(4).MinW(0).Children(
        field.Control(control, value), field.ErrorText(Look.Problem(Div())));
}
