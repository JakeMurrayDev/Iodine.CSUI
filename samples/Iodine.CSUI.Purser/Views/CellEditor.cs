using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

enum Cell
{
    Category,
    Memo,
    Amount,
}

/// <summary>
/// The editor that stands in a cell's place: Enter keeps what was typed, Escape leaves it, and going elsewhere keeps it if
/// it is valid.
/// </summary>
/// <remarks>
/// It is a popup laid over its cell rather than a field in the row. A press inside a row selects the row and takes focus to
/// it, so a field there can't be clicked into, and the list hears the field's Enter and Escape. It is the framework's
/// <see cref="Popup"/> and not the headless popover, whose triggers open at a single click.
/// </remarks>
sealed class CellEditor
{
    public const string Context = "cell";

    readonly PurserApp _app;
    readonly Signal<bool> _open = Signal(false);
    readonly Signal<string> _draft = Signal("");
    readonly ListCollection<string, string> _categories = new(static () => Categories.All, static c => c, static c => c);
    readonly Popup _popup;
    Form _form = null!;
    Cell _cell;
    int _id;

    /// <param name="app">Whose transactions are edited.</param>
    /// <param name="back">What takes focus when the editor closes: the row of a transaction.</param>
    public CellEditor(PurserApp app, Func<int, Node> back)
    {
        _app = app;
        _popup = new Popup(_open)
        {
            TakesFocus = true,
            ClosesOnClickOutside = true,
            FinalFocusTo = _ => back(_id),
            OnChange = (open, ref details) =>
            {
                if (!open && details.Reason is not (ChangeReason.EscapeKey or ChangeReason.ImperativeAction))
                {
                    Keep();
                }
            },
        };
    }

    public bool IsOpen => _open.Value;

    /// <summary>Lets the editor open over a cell.</summary>
    public void Over(Node cell) => _popup.AddTrigger(cell);

    /// <summary>Opens the editor over a cell, one of those given to <see cref="Over"/>.</summary>
    public void Edit(Node over, Transaction transaction, Cell cell)
    {
        (_id, _cell) = (transaction.Id, cell);
        _draft.Value = cell switch
        {
            Cell.Category => transaction.Category,
            Cell.Memo => transaction.Memo,
            _ => Money.Typed(transaction.Amount),
        };
        _popup.Show(over);
    }

    public Node Build()
    {
        // the cell scrolled out of sight is soon another transaction's, as rows are reused
        Effect(() =>
        {
            if (_open.Value && _popup.Placement.AnchorHidden)
            {
                Untrack(() =>
                {
                    Keep();
                    _popup.Hide();
                });
            }
        });
        return _popup.Portal(() => _popup.Positioner(
            Div(), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffsetBy = static cell => -cell.Anchor.Height }).Child(
            _popup.Surface(Div().W(() => MathF.Max(_popup.AnchorBox.Width, 180)).Rounded(4).ShadowMd().Bg(static t => t.SurfaceRaised).Label($"Edit {Name}"), Role.Dialog)
                .Child(Fields())));
    }

    string Name => _cell switch { Cell.Category => "category", Cell.Memo => "memo", _ => "amount" };

    Node Fields()
    {
        _form = new Form
        {
            Timing = FormValidationTiming.OnChange,
            OnSubmit = _ =>
            {
                Keep();
                _popup.Hide();
                return default;
            },
        };
        return _form.Root(Div().FlexCol().KeyContext(Context).OnAction<Leave>(_ => _popup.Hide()), () =>
        {
            var field = new FormField(Name) { Validate = () => Problem(_draft.Value) };
            var box = _cell == Cell.Category ? Win.EditableComboBox(_categories, _draft, "Category").WFull() : Win.TextBox(_draft);
            return Div().FlexCol().Children(
                Look.Invalid(Look.Control(field, box, () => _draft.Value)).Label(char.ToUpperInvariant(Name[0]) + Name[1..]),
                field.ErrorText(Look.Problem(Div().Px(10).Py(4))));
        }).OnKeyDown(k =>
        {
            if (k.Key != Key.Enter)
            {
                return false;
            }

            _form.RequestSubmit();
            return true;
        });
    }

    /// <summary>What is wrong with what was typed, or null.</summary>
    string? Problem(string text)
    {
        if (!_app.Book.ById.TryGet(_id, out var t))
        {
            return null;
        }

        return _cell switch
        {
            Cell.Memo => text.Length > Categories.LongestMemo ? $"Use {Categories.LongestMemo} characters at most" : null,
            _ when t.IsSplit => "It is split: change its lines beside the table",
            Cell.Category => Categories.Named(text) is null ? $"There is no category “{text.Trim()}”" : null,
            _ => Money.Problem(text),
        };
    }

    void Keep()
    {
        string text = _draft.Peek();
        if (!_app.Book.ById.TryGet(_id, out var t) || Untrack(() => Written(t, text)) is not { } now || now == t)
        {
            return;
        }

        if (Untrack(() => Problem(text)) is { } problem)
        {
            _app.Say($"The {Name} wasn’t changed", problem, "warning");
            return;
        }

        _app.Book.Edit($"{t.Payee}: {Name} changed", now);
        _app.Changed();
    }

    /// <summary>The transaction with what was typed in it. Text that can't be read gives one that differs, so that it is refused.</summary>
    Transaction Written(Transaction t, string text) => _cell switch
    {
        Cell.Memo => t with { Memo = text.Trim() },
        Cell.Category => t with { Category = Categories.Named(text) ?? text },
        _ => t with { Amount = Money.Read(text, out var amount) ? amount : 0 },
    };
}
