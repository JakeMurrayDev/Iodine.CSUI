using System.Collections.Immutable;

using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>The transaction chosen, beside the ledger: what the bank knows of it, what it was for, and notes on it.</summary>
sealed class Inspector(PurserApp app, LedgerPage ledger)
{
    public Node Build() => Div().FlexCol().MinH(0).OverflowYScroll().Role(Role.Region).Label("Details").Child(
        Div().FlexCol().P(20).Gap(20).Show<int>(() => ledger.Chosen.Count, count => count switch
        {
            0 => Look.Muted(Text("Select a transaction to see its details.")),
            // its id alone, so that an edit doesn't rebuild what is being typed in
            1 => Div().FlexCol().Show<int>(() => ledger.Chosen is [{ } one] ? one.Id : 0, One),
            _ => Many(),
        }));

    Node Many() => Div().FlexCol().Gap(12).Children(
        Win.TextBlock(() => $"{ledger.Chosen.Count:N0} transactions", WinTextStyle.Subtitle),
        Fact("Total", () => Money.Signed(ledger.Chosen.Sum(static t => t.Amount))),
        Fact("Earliest", () => DateRange.Day(ledger.Chosen.Select(static t => t.Date).DefaultIfEmpty().Min())),
        Fact("Latest", () => DateRange.Day(ledger.Chosen.Select(static t => t.Date).DefaultIfEmpty().Max())),
        Look.Muted(Text("Select a single one to split it or to write notes.")));

    Node One(int id)
    {
        Transaction? last = null;
        Transaction Now() => last = app.Book.ById.TryGet(id, out var t) ? t : last!;
        return Div().FlexCol().Gap(20).Children(
            Div().FlexCol().Gap(4).Children(
                Win.TextBlock(() => Now().Payee, WinTextStyle.Subtitle),
                Look.Tinted(Win.TextBlock(() => Money.Signed(Now().Amount), WinTextStyle.BodyLarge), () => Now().Amount)),
            Div().FlexCol().Gap(8).Children(
                Fact("Date", () => DateRange.Day(Now().Date)),
                Fact("Account", () => Now().Account),
                Fact("Category", () => Now().IsSplit ? "Split" : Now().Category),
                Fact("Status", () => Now().Clearing.ToString()),
                Fact("Reference", () => Now().Reference),
                Div().FlexRow().FlexWrap().Gap(6).Hidden(() => Now().Tags.IsEmpty).For(() => Now().Tags, Look.Chip)),
            new SplitEditor(app, Now).Build(),
            Notes(id, Now));
    }

    static Node Fact(string name, Func<string> value) => Div().FlexRow().FlexWrap().GapX(12).Children(
        Look.Wide(Look.Muted(Text(name)), 84), Text(value).Flex1().MinW(() => 80 * Preferences.TextSizeOf(14) / 14));

    /// <summary>Notes, kept as the field is left.</summary>
    /// <remarks>A text box binds to a <c>Signal&lt;string&gt;</c> and a transaction isn't one, so a draft stands between them.</remarks>
    Node Notes(int id, Func<Transaction> now)
    {
        var draft = Signal(Untrack(() => now().Notes));
        Effect(() => draft.Value = now().Notes);
        var title = Text("Notes").SemiBold();
        var box = Win.TextBox(draft, "Add a note", rows: 4).LabelledBy(title);
        return Div().FlexCol().Gap(8).Children(title, box.OnFocus(focused =>
        {
            if (!focused && app.Book.ById.TryGet(id, out var t) && t.Notes != draft.Peek())
            {
                app.Book.Edit($"{t.Payee}: notes saved", t with { Notes = draft.Peek() });
                app.Changed();
            }
        }));
    }
}

/// <summary>The parts of a transaction that was for several things, which come to its amount.</summary>
sealed class SplitEditor(PurserApp app, Func<Transaction> now)
{
    sealed class Line
    {
        public Line(string category, decimal amount, string memo)
        {
            Category = new SelectionModel<string>(SelectionMode.Single) { DisallowEmpty = true };
            var byCode = new ChangeDetails(ChangeReason.Initial);
            Category.Replace(category, ref byCode);
            (Amount, Memo) = (new(Money.Typed(amount)), new(memo));
        }

        public SelectionModel<string> Category { get; }

        public Signal<string> Amount { get; }

        public Signal<string> Memo { get; }
    }

    readonly Signal<IReadOnlyList<Line>?> _lines = Signal<IReadOnlyList<Line>?>(null);
    Node _begin;

    /// <summary>What the lines leave of the amount, or null while one of them can't be read.</summary>
    decimal? Left
    {
        get
        {
            decimal left = Math.Abs(now().Amount);
            foreach (var line in _lines.Value ?? [])
            {
                if (!Money.Read(line.Amount.Value, out var amount))
                {
                    return null;
                }

                left -= amount;
            }

            return left;
        }
    }

    public Node Build() => Div().FlexCol().Gap(10).Role(Role.Group).Label("Split").Children(
        Div().FlexRow().ItemsCenter().MinH(32).Children(
            Text("Split").SemiBold().Flex1(),
            _begin = Win.Button(Text(() => now().IsSplit ? "Change" : "Split it"), WinButtonStyle.Subtle, null).Hidden(() => _lines.Value is not null).OnClick(_ => Begin())))
        .Show(() => _lines.Value is not null, Editing, () => Div().FlexCol().Gap(8).Children(
            Look.Muted(Text("All of it is in one category.")).Hidden(() => now().IsSplit),
            Div().FlexCol().Gap(8).For(() => now().Splits, static s => Div().FlexRow().Gap(8).Children(
                Div().FlexCol().Flex1().MinW(0).Children(Text(s.Category), Look.Caption(s.Memo).Hidden(s.Memo.Length == 0)),
                Text(Money.Signed(s.Amount)).NoWrap()))));

    void Begin()
    {
        var t = now();
        _lines.Value = t.IsSplit
            ? [.. t.Splits.Select(static s => new Line(s.Category, Math.Abs(s.Amount), s.Memo))]
            : [new Line(t.Category, Math.Abs(t.Amount), t.Memo), new Line(Categories.None, 0, "")];
    }

    /// <summary>Goes back to the lines as they are, and gives focus to the button that changes them.</summary>
    void End()
    {
        _lines.Value = null;
        _begin.Focus();
    }

    Node Editing()
    {
        var categories = new ListCollection<string, string>(static () => Categories.All, static c => c, static c => c);
        var form = new Form { Timing = FormValidationTiming.OnBlur, OnSubmit = _ => { Save(); return default; } };
        return form.Root(Div().FlexCol().Gap(12), () => Div().FlexCol().Gap(12).Children(
            Div().FlexCol().Gap(12).For(() => _lines.Value ?? [], line => LineFields(line, categories)),
            Win.Button("Add a line", WinButtonStyle.Subtle, icon: Look.Plus).SelfStart().OnClick(_ => _lines.Value = [.. _lines.Peek()!, new Line(Categories.None, Math.Max(Left ?? 0, 0), "")]),
            Text(() => Left switch
            {
                null => "Each line needs an amount",
                0 => "The lines come to the whole amount",
                > 0 and var left => $"{Money.Plain(left)} still to place",
                var over => $"{Money.Plain(-over.Value)} too much",
            }).TextSize(12).TextColor(t => Left == 0 ? t.TextMuted : t.Danger).Live(),
            Div().FlexRow().FlexWrap().Gap(8).Children(
                // not the form's SubmitButton: outside a modal dialog that would be Enter's button for the whole window
                Win.Button("Save the split", WinButtonStyle.Accent, () => Left != 0).OnClick(_ => form.RequestSubmit()),
                Win.Button("Cancel").OnClick(_ => End()),
                Win.Button("Remove", WinButtonStyle.Subtle).Hidden(() => !now().IsSplit).OnClick(_ => Write([])))));
    }

    Node LineFields(Line line, ListCollection<string, string> categories)
    {
        int At() => _lines.Value is { } lines ? lines.ToList().IndexOf(line) + 1 : 0;
        var amount = new FormField("amount")
        {
            Validate = () => Money.Problem(line.Amount.Value) ?? (Money.Read(line.Amount.Value, out var a) && a < 0 ? "Leave the minus sign out" : null),
        };
        var box = Look.Invalid(amount.Control(Win.TextBox(line.Amount), () => line.Amount.Value));
        if (_lines.Peek()?[0] == line)
        {
            // the button that began this is hidden by now, and would keep focus
            box.Focus();
        }

        return Div().FlexCol().Gap(6).Role(Role.Group).Label(() => $"Line {At()}").Children(
            Div().FlexRow().FlexWrap().Gap(6).ItemsEnd().Children(
                Win.ComboBox(categories, line.Category, header: "Category").Flex1().MinW(static () => 110 * Preferences.TextSizeOf(14) / 14),
                Look.Wide(Div().FlexCol().Gap(8), 88).Children(amount.Label(Text("Amount")), box),
                Look.IconButton(Look.Cross, "Remove the line", () => _lines.Value = [.. _lines.Peek()!.Where(l => l != line)], () => _lines.Value is not { Count: > 2 })),
            amount.ErrorText(Look.Problem(Div())),
            Win.TextBox(line.Memo, "What it was for"));
    }

    void Save()
    {
        int sign = Math.Sign(now().Amount);
        Write([.. _lines.Peek()!.Select(line =>
        {
            _ = Money.Read(line.Amount.Peek(), out var amount);
            return new SplitLine(line.Category.TryGetFirst(out var category) ? category : Categories.None, amount * sign, line.Memo.Peek().Trim());
        })]);
    }

    void Write(ImmutableArray<SplitLine> splits)
    {
        var t = now();
        app.Book.Edit(splits.IsEmpty ? $"{t.Payee} is in one category again" : $"{t.Payee} split in {splits.Length}", t with { Splits = splits });
        End();
        app.Changed();
    }
}
