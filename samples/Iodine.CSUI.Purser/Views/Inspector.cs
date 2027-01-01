using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>The transaction chosen, beside the ledger: what the bank knows of it, what it was for, and notes on it.</summary>
/// <remarks>Going from one transaction to the next changes what these nodes say, and makes none.</remarks>
sealed class Inspector(PurserApp app, LedgerPage ledger)
{
    public Node Build() => Div().FlexCol().MinH(0).OverflowYScroll().BorderS(1).BorderColor(static t => t.Border).Role(Role.Region).Label("Details").Child(
        Div().FlexCol().P(20).Gap(20).Show<int>(() => Math.Min(ledger.Chosen.Count, 2), many => many switch
        {
            0 => Look.Muted(Text("Select a transaction to see its details.")),
            1 => One(),
            _ => Many(),
        }));

    Node Many()
    {
        DateOnly Day(bool latest)
        {
            var day = ledger.Chosen.Count == 0 ? default : ledger.Chosen[0].Date;
            for (int i = 1; i < ledger.Chosen.Count; i++)
            {
                var other = ledger.Chosen[i].Date;
                day = other > day == latest ? other : day;
            }

            return day;
        }

        return Div().FlexCol().Gap(12).Children(
            Win.TextBlock(() => $"{ledger.Chosen.Count:N0} transactions", WinTextStyle.Subtitle),
            Fact("Total", text => text.Signed(ledger.Total())),
            Fact("Earliest", text => text.Day(Day(latest: false))),
            Fact("Latest", text => text.Day(Day(latest: true))),
            Look.Muted(Text("Select a single one to split it or to write notes.")));
    }

    Node One()
    {
        // the last one stays while the pane goes, when none is chosen any more
        var last = ledger.Chosen[0];
        var now = Memo(() => last = ledger.Chosen.Count == 1 ? ledger.Chosen[0] : last);
        return Div().FlexCol().Gap(20).Children(
            Div().FlexCol().Gap(4).Children(
                Win.TextBlock(() => now.Value.Payee, WinTextStyle.Subtitle),
                Look.Tinted(Text(text => text.Signed(now.Value.Amount)).TextSize(18), () => now.Value.Amount)),
            Div().FlexCol().Gap(8).Children(
                Fact("Date", text => text.Day(now.Value.Date)),
                Fact("Account", text => text.Append(now.Value.Account)),
                Fact("Category", text => text.Append(now.Value.IsSplit ? "Split" : now.Value.Category)),
                Fact("Status", text => text.Append(now.Value.Clearing switch { Clearing.Pending => "Pending", Clearing.Cleared => "Cleared", _ => "Reconciled" })),
                Fact("Reference", text => text.Append(now.Value.Reference)),
                Div().FlexRow().FlexWrap().Gap(6).Hidden(() => now.Value.Tags.Count == 0).For(() => now.Value.Tags, Look.Chip)),
            new SplitEditor(app, now).Build(),
            Notes(now));
    }

    static Node Fact(string name, Action<TextBuilder> value) => Div().FlexRow().FlexWrap().GapX(12).Children(
        Look.Muted(Text(name)).W(Length.Text(84)).FlexNone(), Text(value).Flex1().MinW(Length.Text(80)));

    /// <summary>Notes, kept as the field is left, which is before another transaction is chosen.</summary>
    Node Notes(Memo<Transaction> now)
    {
        var title = Text("Notes").SemiBold();
        return Div().FlexCol().Gap(8).Children(title, Win.TextBox(() => now.Value.Notes, Save, "Add a note", rows: 4).LabelledBy(title));

        void Save(string notes)
        {
            var t = now.Peek();
            if (app.Book.Edit($"{t.Payee}: notes saved", t with { Notes = notes }))
            {
                app.Changed();
            }
        }
    }
}

/// <summary>The parts of a transaction that was for several things, which come to its amount.</summary>
sealed class SplitEditor(PurserApp app, Memo<Transaction> now)
{
    sealed class Line
    {
        public Line(string category, decimal amount, string memo)
        {
            Category = new SelectionModel<string>(SelectionMode.Single) { DisallowEmpty = true };
            var byCode = new ChangeDetails(ChangeReason.Initial);
            Category.Replace(category, ref byCode);
            (Amount, Memo) = (new(amount), new(memo));
        }

        public SelectionModel<string> Category { get; }

        public Signal<decimal?> Amount { get; }

        public Signal<string> Memo { get; }
    }

    readonly Signal<IReadOnlyList<Line>?> _lines = Signal<IReadOnlyList<Line>?>(null);
    Node _begin;

    /// <summary>What the lines leave of the amount, or null while one of them has none.</summary>
    decimal? Left
    {
        get
        {
            decimal? left = Math.Abs(now.Value.Amount);
            foreach (var line in _lines.Value ?? [])
            {
                left -= line.Amount.Value;
            }

            return left;
        }
    }

    public Node Build()
    {
        // lines half written belong to the transaction they were begun for
        var id = Memo(() => now.Value.Id);
        Effect(() =>
        {
            _ = id.Value;
            _lines.Value = null;
        });
        return Div().FlexCol().Gap(10).Role(Role.Group).Label("Split").Children(Title())
            .Show(() => _lines.Value is not null, Editing, Lines);
    }

    Node Title() => Div().FlexRow().ItemsCenter().MinH(32).Children(
        Text("Split").SemiBold().Flex1(),
        _begin = Win.Button(Text(() => now.Value.IsSplit ? "Change" : "Split it"), WinButtonStyle.Subtle, null).Hidden(() => _lines.Value is not null).OnClick(_ => Begin()));

    Node Lines() => Div().FlexCol().Gap(8).Children(
        Look.Muted(Text("All of it is in one category.")).Hidden(() => now.Value.IsSplit),
        Div().FlexCol().Gap(8).For(() => now.Value.Splits, static s => Div().FlexRow().Gap(8).Children(
            Div().FlexCol().Flex1().MinW(0).Children(Text(s.Category), Look.Caption(s.Memo).Hidden(s.Memo.Length == 0)),
            Text(Money.Signed(s.Amount)).NoWrap())));

    void Begin()
    {
        var t = now.Value;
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
                form.SubmitButton(Win.Button("Save the split", WinButtonStyle.Accent, () => Left != 0)),
                Win.Button("Cancel").OnClick(_ => End()),
                Win.Button("Remove", WinButtonStyle.Subtle).Hidden(() => !now.Value.IsSplit).OnClick(_ => Write([])))));
    }

    Node LineFields(Line line, ListCollection<string, string> categories)
    {
        int At() => _lines.Value is { } lines ? lines.ToList().IndexOf(line) + 1 : 0;
        var paid = Money.Field(line.Amount, least: 0);
        var amount = new FormField("amount") { Validate = () => Money.Problem(paid) };
        var box = amount.Control(Win.NumberBox(paid, "Amount"), () => line.Amount.Value);
        if (_lines.Peek()?[0] == line)
        {
            // the amounts are what there is to do here
            box.Focus();
        }

        return Div().FlexCol().Gap(6).Role(Role.Group).Label(() => $"Line {At()}").Children(
            Div().FlexRow().FlexWrap().Gap(6).ItemsEnd().Children(
                Win.ComboBox(categories, line.Category, header: "Category").Flex1().MinW(Length.Text(110)),
                box.W(Length.Text(112)).FlexNone(),
                Look.IconButton(Look.Cross, "Remove the line", () => _lines.Value = [.. _lines.Peek()!.Where(l => l != line)], () => _lines.Value is not { Count: > 2 })),
            amount.ErrorText(Look.Problem(Div())),
            Win.TextBox(line.Memo, "What it was for"));
    }

    void Save()
    {
        int sign = Math.Sign(now.Value.Amount);
        Write([.. _lines.Peek()!.Select(line => new SplitLine(
            line.Category.TryGetFirst(out var category) ? category : Categories.None, line.Amount.Peek()!.Value * sign, line.Memo.Peek().Trim()))]);
    }

    void Write(IReadOnlyList<SplitLine> splits)
    {
        var t = now.Value;
        bool made = app.Book.Edit(splits.Count == 0 ? $"{t.Payee} is in one category again" : $"{t.Payee} split in {splits.Count}", t with { Splits = splits });
        End();
        if (made)
        {
            app.Changed();
        }
    }
}
