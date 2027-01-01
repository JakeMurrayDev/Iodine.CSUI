using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>A form for a transaction, over the window, from a shortcut or a button.</summary>
/// <remarks>
/// The skin's <c>ContentDialog</c> closes on every one of its buttons, whatever the form in it says, so this is the headless
/// dialog in the same look. The dialog gives focus back by itself: to the button, or to what had it when the shortcut came.
/// </remarks>
sealed class QuickEntryDialog
{
    const int Suggestions = 8;

    static readonly TextFilter s_text = new();

    readonly PurserApp _app;
    readonly Dialog _dialog = new(false) { DisablePointerDismissal = true };
    readonly ListCollection<string, string> _categories = new(static () => Categories.All, static c => c, static c => c);
    readonly ListCollection<string, string> _accounts = new(static () => Categories.Accounts, static a => a, static a => a);
    readonly Memo<IReadOnlyList<string>> _payees;

    public QuickEntryDialog(PurserApp app)
    {
        _app = app;
        _payees = Memo<IReadOnlyList<string>>(() => [.. app.Book.All.GroupBy(static t => t.Payee).OrderByDescending(static g => g.Count()).Select(static g => g.Key)]);
    }

    public Node Trigger(Node button) => _dialog.Trigger(button);

    public void Show() => _dialog.Show();

    public Node Build() => _dialog.Portal(() => Div().Children(
        _dialog.Backdrop(Div().Bg(static t => t.Overlay)),
        _dialog.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().P(24).Child(
            _dialog.Popup(Div().W(460).MaxH(Length.Full).FlexCol().Rounded(8).OverflowHidden().Border(1).BorderColor(static t => t.BorderStrong)
                .Bg(static t => t.Background).TextColor(static t => t.Text).TextSize(14).ShadowLg()).Child(Fields())))));

    Node Fields()
    {
        var (payee, amount, memo, flow, date) = (Signal(""), Signal(""), Signal(""), Signal(Flow.Out), Signal(_app.Today));
        var category = new SelectionModel<string>(SelectionMode.Single);
        var account = new SelectionModel<string>(SelectionMode.Single) { DisallowEmpty = true };
        var byCode = new ChangeDetails(ChangeReason.Initial);
        account.Replace(Categories.Accounts[0], ref byCode);
        // the skin's lists are as tall as what they hold, past the window's edge, so only the payees paid most are suggested
        var payees = new ListCollection<string, string>(
            () => [.. _payees.Value.Where(p => s_text.Contains(p, payee.Value.Trim())).Take(Suggestions)], static p => p, static p => p);
        string? Ruled() => category.IsEmpty ? _app.Book.RuleFor(payee.Value.Trim())?.Category : null;
        var form = new Form
        {
            ErrorFocus = FormErrorFocus.FirstInvalid,
            OnSubmit = stop =>
            {
                _ = Money.Read(amount.Peek(), out var value);
                var made = new Transaction(_app.Book.NextId, date.Peek(), payee.Peek().Trim(),
                    category.TryGetFirst(out var picked) ? picked : Untrack(Ruled) ?? Categories.None,
                    account.TryGetFirst(out var from) ? from : Categories.Accounts[0], flow.Peek() == Flow.In ? value : -value, memo.Peek().Trim())
                {
                    Clearing = Clearing.Pending,
                };
                _dialog.Hide();
                _app.Add(made);
                return default;
            },
        };
        return form.Root(Div().FlexCol().MinH(0).FlexShrink(1), () =>
        {
            var payeeField = new FormField("payee") { Required = true, Validate = () => payee.Value.Trim().Length == 0 ? "Say who it was paid to or came from" : null };
            var amountField = new FormField("amount")
            {
                Required = true,
                Validate = () => Money.Problem(amount.Value) ?? (Money.Read(amount.Value, out var a) && a < 0 ? "Leave the minus sign out, and choose Money out" : null),
            };
            var dateField = new FormField("date") { Validate = () => date.Value > _app.Today.AddYears(1) ? "Choose a day within a year from now" : null };
            var memoField = new FormField("memo") { Validate = () => memo.Value.Length > Categories.LongestMemo ? $"Use {Categories.LongestMemo} characters at most" : null };
            return Div().FlexCol().MinH(0).FlexShrink(1).Children(
                Div().FlexCol().Gap(16).P(24).MinH(0).FlexShrink(1).OverflowYScroll().Children(
                    _dialog.Title(Win.TextBlock("New transaction", WinTextStyle.Subtitle)),
                    Div().FlexCol().Gap(8).Children(
                        Look.Control(payeeField, Win.AutoSuggestBox(payees, payee, "Shop, person or employer", "Payee").WFull(), () => payee.Value),
                        payeeField.ErrorText(Look.Problem(Div()))),
                    Div().FlexRow().FlexWrap().Gap(16).ItemsStart().Children(
                        Labelled(amountField, "Amount", Win.TextBox(amount, "0.00"), () => amount.Value).Flex1().MinW(static () => Half()),
                        Div().FlexCol().Gap(8).Children(Text("Kind"), Win.SelectorBar(flow, [(Flow.Out, "Money out"), (Flow.In, "Money in")]).Label("Kind"))),
                    Div().FlexRow().FlexWrap().Gap(16).ItemsStart().Children(
                        Div().FlexCol().Gap(4).Flex1().MinW(static () => Half()).Children(
                            Win.ComboBox(_categories, category, "Choose one", "Category"),
                            Look.Muted(Text(() => $"Your rules say {Ruled()}").TextSize(12)).Hidden(() => Ruled() is null).Live()),
                        Win.ComboBox(_accounts, account, header: "Account").Flex1().MinW(static () => Half())),
                    Labelled(dateField, "Date", DateFields.Day(date, _app.Today), () => date.Value),
                    Labelled(memoField, "Memo", Win.TextBox(memo, "What it was for"), () => memo.Value)),
                Div().FlexRow().FlexNone().JustifyEnd().Gap(8).P(24).BorderT(1).BorderColor(static t => t.Border).Bg(static t => t.Surface).Child(
                    DialogButtons(
                        form.SubmitButton(Win.Button("Add", WinButtonStyle.Accent)).MinW(120),
                        _dialog.Close(Win.Button("Cancel")).MinW(120)).Gap(8)));
        });
    }

    /// <summary>The least width of a field beside another. Larger text needs more, and puts one under the other.</summary>
    static float Half() => 150 * Preferences.TextSizeOf(14) / 14;

    static Node Labelled<T>(FormField field, string title, Node control, Func<T> value) => Div().FlexCol().Gap(8).MinW(0).Children(
        field.Label(Text(title)),
        Look.Invalid(Look.Control(field, control, value)),
        field.ErrorText(Look.Problem(Div())));
}
