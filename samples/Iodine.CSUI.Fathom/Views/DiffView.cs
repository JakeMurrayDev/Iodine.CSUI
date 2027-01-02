using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// One file's diff: line numbers on both sides, colored code, and text that is selected and copied across lines. In the
/// working copy a hunk's button, or the one over the diff once lines are selected, stages just those.
/// </summary>
static class DiffView
{
    const float NumberWidth = 46, MarkWidth = 18;

    /// <summary>The numbers and the mark, which stay in view as long lines scroll sideways.</summary>
    const float GutterWidth = (NumberWidth * 2) + MarkWidth;

    /// <param name="diff">The diff.</param>
    /// <param name="changes">The working copy, when its parts can be staged; <see langword="null"/> for a commit's diff.</param>
    public static Node Build(DiffModel diff, Changes? changes)
    {
        var rows = Memo<IReadOnlyList<int>>(() => new EveryRow(diff.Read));
        var width = Memo(() => Length.Characters(diff.Read > 0 ? diff.Document!.Widest : 0));
        var list = VirtualList(() => rows.Value, Look.CodeRow, row => Row(row, diff, changes, width)).StartsOverWith(() => diff.Document);
        diff.Selection.Layout = list;
        var view = Div().Flex1().MinH(0).FlexCol();
        if (changes is not null)
        {
            view.OnAction<StageLines>(_ => changes.MoveLinesChosen(), () => changes.CanMoveLinesChosen);
        }

        return view.Children(
            Head(diff, changes),
            Div().Flex1().MinH(0).FlexCol().Children(
                diff.Selection.Root(list.Node.Flex1().OverflowScroll().Label("Diff").Bg(static t => t.Background)),
                Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexCol().ItemsCenter().JustifyCenter().P(20).Hidden(() => What(diff).Length == 0)
                    .Child(Text(() => What(diff)).TextColor(static t => t.TextMuted).TextCenter())));
    }

    static string What(DiffModel diff) => diff switch
    {
        { File.Value: null } => "No file selected",
        { Read: > 0 } or { Reading.Value: true } => "",
        _ => "Nothing to compare: the file is empty, or only its place changed",
    };

    static Node Head(DiffModel diff, Changes? changes)
    {
        var head = Look.Strip(
            Look.Line(() => diff.File.Value is { } f ? f.OldPath is { } old ? $"{old} → {f.Path}" : f.Path : "").SemiBold().FlexShrink(1),
            Text(b => Count(b, diff, '+')).FlexNone().TextColor(static t => Look.Kind(t, ChangeKind.Added)),
            Text(b => Count(b, diff, '−')).FlexNone().TextColor(static t => t.Danger),
            Div().Flex1());
        if (changes is not null)
        {
            string Verb() => diff.Source == DiffSource.Staged ? "Unstage" : "Stage";
            head.Child(Mac.Button(Text(() => Verb() + " Selected Lines"), size: MacControlSize.Small).FlexNone()
                .Hidden(() => !changes.CanMoveLinesChosen)
                .OnClick(_ => changes.MoveLinesChosen()));
        }

        return head;
    }

    static void Count(TextBuilder b, DiffModel diff, char sign)
    {
        if (diff.Read > 0 && diff.Document is { } d)
        {
            b.Append(sign).Append(sign == '+' ? d.Added : d.Removed, "N0");
        }
    }

    static Node Row(VirtualRow<int> row, DiffModel diff, Changes? changes, Memo<Length> width)
    {
        // read over for each line, so what a binding reads first is the memo, which differs for another line or another document
        var text = new CodeText();
        var line = Memo(() =>
        {
            int at = row.Item;
            if (diff.Document is not { } document || at >= diff.Read)
            {
                return default;
            }

            text.Read(document, at);
            return (Document: document, Line: document[at]);
        });
        var code = Text(b =>
        {
            bool muted = line.Value.Line.Kind is DiffLineKind.Hunk or DiffLineKind.Note or DiffLineKind.NoNewline;
            var theme = Themes.Current;
            foreach (var run in text.Runs)
            {
                b.Append(text.Shown.Slice(run.Start, run.Length), muted ? theme.TextMuted : Look.Code(theme, run.Kind));
            }
        });

        Node Number(Func<DiffLine, int> of) => Text(b =>
        {
            if (line.Value.Line is { Kind: DiffLineKind.Added or DiffLineKind.Removed or DiffLineKind.Context } l && of(l) is > 0 and var n)
            {
                b.Append(n);
            }
        }).W(NumberWidth).H(Look.CodeRow).FlexNone().TextEnd().TextColor(static t => t.TextMuted);

        var gutter = Div().Sticky(left: 0).W(GutterWidth).H(Look.CodeRow).FlexNone().FlexRow().ItemsCenter().Bg(static t => t.Background).Children(
            Div().Absolute().Start(0).End(0).Top(0).Bottom(0).Bg(t => Look.LineOf(t, line.Value.Line.Kind)),
            Number(static l => l.Old),
            Number(static l => l.New),
            Text(() => line.Value.Line.Kind switch { DiffLineKind.Added => "+", DiffLineKind.Removed => "−", _ => "" }).W(MarkWidth).H(Look.CodeRow).FlexNone().TextCenter()
                .TextColor(static t => t.TextMuted));
        if (changes is not null)
        {
            gutter.Child(Mac.Button(Text(() => diff.Source == DiffSource.Staged ? "Unstage Hunk" : "Stage Hunk").Font(FontFamily.SystemUI), size: MacControlSize.Mini)
                .Absolute().Start(6).Top(1)
                .DefaultLabel(b => b.Append(diff.Source == DiffSource.Staged ? "Unstage Hunk" : "Stage Hunk").Append(" at Line ").Append(line.Value.Line.New))
                .Hidden(() => line.Value.Line.Kind != DiffLineKind.Hunk || !changes.TakesParts)
                .OnClick(_ => changes.MoveHunk(row.Item)));
        }

        return Div().H(Look.CodeRow).Pr(24).FlexRow().ItemsCenter().FixedTextSize().FontMono().TextSize(Look.CodeSize)
            .Bg(t => Look.LineOf(t, line.Value.Line.Kind))
            .Children(gutter, diff.Selection.Line(code.H(Look.CodeRow).MinW(() => width.Value).NoWrap().Flex1(), row));
    }
}
