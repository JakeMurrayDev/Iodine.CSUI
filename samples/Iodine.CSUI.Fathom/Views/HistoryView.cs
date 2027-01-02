using System.Text;

using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>The commits with their graph, over the chosen one's message, files and diffs.</summary>
static class HistoryView
{
    const float RowHeight = 24, LaneWidth = 12, LeastPane = 200;

    /// <summary>The least room this fits in: two panes and the line between them.</summary>
    public const float LeastWidth = (2 * LeastPane) + 1;

    /// <summary>The most lanes drawn. Lines further to the side run along the last one.</summary>
    const int MostLanes = 14;

    /// <summary>How many names show on a commit. The last says how many more there are.</summary>
    const int MostNames = 3;

    public static Node Build(Workspace workspace, Signal<float> tableHeight, Signal<float> filesWidth)
    {
        var history = workspace.History;
        return Mac.SplitView(
            Commits(workspace),
            Mac.SplitView(Commit(workspace), DiffView.Build(history.Diff, null), filesWidth, LeastPane, 700, "Files' width"),
            tableHeight, 100, null, "Commits' height", Orientation.Vertical);
    }

    static Node Commits(Workspace workspace)
    {
        var history = workspace.History;
        var names = Memo(() => NamesOf(workspace.State.Value));
        var table = Mac.Table(history.Table, () => history.Rows, static row => row, RowHeight,
        [
            new MacRowColumn<int>("Description", row => Subject(row, workspace, names), 260, Fills: true),
            new MacRowColumn<int>("Author", row => Look.Line(() => history.Log.AuthorOf(row.Item).Name), 130),
            new MacRowColumn<int>("Date", row => Text(b => b.Append(history.Log.TimeOf(row.Item).ToLocalTime(), "d MMM yyyy, HH:mm")).NoWrap(), 140),
            new MacRowColumn<int>("Commit", row => Text(b =>
            {
                Span<char> hash = stackalloc char[8];
                history.Log.WriteHash(row.Item, hash);
                b.Append((ReadOnlySpan<char>)hash);
            }).FontMono().TextSize(11), 80),
        ]);
        return Div().Flex1().MinH(0).FlexCol().Children(
            Look.Menu(
                table.Flex1().H(Length.Auto).MinH(0).Rounded(0).Border(0).Label("Commits")
                    .PointsAtRows((VirtualList<int>)history.Table.Layout!, i => history.PointAt(Untrack(() => history.Rows[i]))),
                new MenuAction("Copy Commit Hash", () => workspace.Copy(history.Selected), "secondary-shift-c"),
                new MenuAction("Copy Description", () => workspace.Copy(history.SelectedSubject))),
            Look.Empty(() => What(workspace)).Hidden(() => What(workspace).Length == 0));
    }

    static string What(Workspace workspace)
    {
        var history = workspace.History;
        return history.Rows.Count > 0 || !workspace.Opened.Value || history.Reading.Value || history.Searching.Value ? ""
            : history.Read == 0 ? "No commits yet" : "No commits match";
    }

    /// <summary>The names on each commit, by its hash, the checked out branch first.</summary>
    static Dictionary<string, Ref[]> NamesOf(RepositoryState state) => state.Refs.GroupBy(static r => r.Hash)
        .ToDictionary(static g => g.Key, g => g.OrderBy(r => r.Kind == RefKind.Branch && r.Name == state.Branch ? -1 : (int)r.Kind).ToArray());

    static Node Subject(VirtualRow<int> row, Workspace workspace, Memo<Dictionary<string, Ref[]>> all)
    {
        var history = workspace.History;
        var names = Memo(() =>
        {
            Span<char> hash = stackalloc char[64];
            hash = hash[..history.Log.HashLength];
            history.Log.WriteHash(row.Item, hash);
            return all.Value.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(hash, out var found) ? found : null;
        });
        var graph = Canvas(() => (history.Log, row.Item, Dark: Themes.Current.IsDark), (canvas, at) => Draw(canvas, history, at.Item));
        var parts = Div().Flex1().MinW(0).FlexRow().ItemsCenter().Gap(5).Child(
            graph.H(RowHeight).FlexNone().W(() => LaneWidth * (Math.Clamp(history.Lanes, 1, MostLanes) + 0.5f)).AccessibilityHidden());
        for (int i = 0; i < MostNames; i++)
        {
            parts.Child(Name(i, names, workspace));
        }

        return parts.Child(Text(b =>
        {
            Span<char> subject = stackalloc char[CommitLog.MostSubject];
            b.Append((ReadOnlySpan<char>)subject[..Encoding.UTF8.GetChars(history.Log.SubjectOf(row.Item), subject)]);
        }).Truncate().Flex1());
    }

    /// <summary>A branch or tag on a commit.</summary>
    static Node Name(int place, Memo<Ref[]?> names, Workspace workspace)
    {
        Ref? At() => names.Value is { } all && place < all.Length ? all[place] : null;
        bool More() => place == MostNames - 1 && names.Value is { Length: > MostNames };
        return Div().H(16).Px(5).FlexNone().MaxW(160).Rounded(4).FlexRow().ItemsCenter()
            .Hidden(() => At() is null)
            .Bg(t => At() switch
            {
                { Kind: RefKind.Branch } r => t.Accent.WithAlpha(r.Name == workspace.State.Value.Branch ? 1 : 0.22f),
                { Kind: RefKind.Tag } => Look.Lane(3).WithAlpha(0.28f),
                _ => t.TextMuted.WithAlpha(0.18f),
            })
            .Child(Text(b =>
            {
                if (More())
                {
                    b.Append('+').Append(names.Value!.Length - place);
                }
                else
                {
                    b.Append(At()?.Name);
                }
            }).Truncate().TextSize(10.5f).Medium()
                .TextColor(t => At() is { Kind: RefKind.Branch } r && r.Name == workspace.State.Value.Branch ? t.TextOnAccent : t.Text));
    }

    /// <summary>One row of the graph: the lines that go through it, those that meet at its commit, and the commit.</summary>
    static void Draw(Canvas canvas, History history, int row)
    {
        var (page, at) = history.GraphAt(row);
        float height = canvas.Size.Height, middle = height / 2;
        static float X(int lane) => LaneWidth * (Math.Min(lane, MostLanes - 1) + 0.75f);
        Span<Point> line = stackalloc Point[9];
        foreach (var edge in page.EdgesOf(at))
        {
            var (from, to) = edge.Kind switch
            {
                EdgeKind.In => (new Point(X(edge.From), 0), new Point(X(edge.To), middle)),
                EdgeKind.Out => (new Point(X(edge.From), middle), new Point(X(edge.To), height)),
                _ => (new Point(X(edge.From), 0), new Point(X(edge.To), height)),
            };
            var color = Look.Lane(edge.Kind == EdgeKind.Out ? edge.To : edge.From);
            if (from.X == to.X)
            {
                canvas.FillRect(new Bounds(from.X - 0.75f, from.Y, 1.5f, to.Y - from.Y), color);
                continue;
            }

            for (int i = 0; i < line.Length; i++)
            {
                float part = i / (float)(line.Length - 1), eased = part * part * (3 - (2 * part));
                line[i] = new Point(from.X + ((to.X - from.X) * eased), from.Y + ((to.Y - from.Y) * part));
            }

            canvas.StrokeLine(line, 1.5f, color);
        }

        int lane = page.LaneOf(at);
        canvas.FillRect(new Bounds(X(lane) - 4, middle - 4, 8, 8), Look.Lane(lane), Corners.All(4), 1.5f, Themes.Current.Background);
    }

    /// <summary>Who made the chosen commit, what they wrote about it, and the files it changed.</summary>
    static Node Commit(Workspace workspace)
    {
        var history = workspace.History;
        static Node Fact(string name, Node value) => Div().FlexRow().Gap(8).Children(
            Text(name).W(52).FlexNone().TextEnd().TextColor(static t => t.TextMuted),
            value.Flex1().MinW(0).Selectable());
        static Node About(Memo<CommitDetails> of)
        {
            var message = Memo(() => Split(of.Value.Message));
            return Div().FlexCol().Gap(8).P(12).MaxH(Length.Fraction(0.55f)).FlexNone().OverflowYScroll().BorderB(1).BorderColor(static t => t.Border).Children(
                Text(() => message.Value.Subject).SemiBold().Selectable(),
                Text(() => message.Value.Body).Selectable().Hidden(() => message.Value.Body.Length == 0),
                Div().FlexCol().Gap(3).TextSize(11).Children(
                    Fact("Author", Text(() => $"{of.Value.Author} <{of.Value.AuthorAddress}>")),
                    Fact("Date", Text(() => of.Value.AuthorTime.ToLocalTime().ToString("d MMMM yyyy, HH:mm", System.Globalization.CultureInfo.CurrentCulture))),
                    Fact("Commit", Text(() => of.Value.Hash).FontMono().TextSize(10.5f))));
        }

        var files = Mac.List(history.Files.List, () => history.Files.Files, static f => f.Path, 24, Look.File);
        return Div().Flex1().MinH(0).FlexCol().ShowFollowing(() => history.Details, About).Children(
            Look.Strip(Text(b =>
            {
                int count = history.Files.Files.Count;
                b.Append(count, "N0").Append(count == 1 ? " file changed" : " files changed");
            }).TextSize(11).SemiBold().TextColor(static t => t.TextMuted)),
            Look.Menu(
                files.Flex1().W(Length.Auto).H(Length.Auto).MinH(0).Rounded(0).Border(0).Label("Files changed")
                    .PointsAtRows((VirtualList<FileChange>)history.Files.List.Layout!, i => history.Files.PointAt(history.Files.Files[i].Path)),
                new MenuAction("Copy Path", () => workspace.Copy(history.Files.Chosen?.Path))));
    }

    static (string Subject, string Body) Split(string message)
    {
        int end = message.IndexOf('\n');
        return end < 0 ? (message, "") : (message[..end], message[end..].Trim());
    }
}
