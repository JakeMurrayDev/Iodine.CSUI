using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>What isn't committed: the files not staged, those staged, the commit being written, and the chosen file's diff.</summary>
static class ChangesView
{
    const float LeastPane = 220;

    /// <summary>The least room this fits in: two panes and the line between them.</summary>
    public const float LeastWidth = (2 * LeastPane) + 1;

    public static Node Build(Workspace workspace, Signal<float> filesWidth, Signal<float> unstagedHeight)
    {
        var changes = workspace.Changes;
        return Mac.SplitView(
            Div().Flex1().MinH(0).FlexCol().Children(
                Mac.SplitView(
                    Files(workspace, "Not Staged", changes.Unstaged, "Stage All", changes.StageAll, () => changes.Known.Value ? "Everything is staged or committed" : "",
                        new MenuAction("Stage", changes.StageChosen, "secondary-shift-s", () => changes.Unstaged.Chosen is not null),
                        new MenuAction("Discard Changes…", changes.AskToDiscard, "secondary-backspace", () => changes.CanDiscardChosen)),
                    Files(workspace, "Staged", changes.Staged, "Unstage All", changes.UnstageAll, static () => "Nothing is staged yet. Double-click a file, or press Return on it, to stage it",
                        new MenuAction("Unstage", changes.UnstageChosen, "secondary-shift-u", () => changes.Staged.Chosen is not null)),
                    unstagedHeight, 80, null, "Unstaged files' height", Orientation.Vertical).Flex1(),
                Commit(workspace)),
            DiffView.Build(changes.Diff, changes),
            filesWidth, LeastPane, 700, "Files' width");
    }

    static Node Files(Workspace workspace, string title, FileList files, string all, Action moveAll, Func<string> empty, params MenuAction[] actions) => Div().Flex1().MinH(0).FlexCol().Children(
        Look.Strip(
            Text(title).TextSize(11).SemiBold().TextColor(static t => t.TextMuted),
            Text(b => b.Append(files.Files.Count, "N0")).TextSize(11).TextColor(static t => t.TextMuted),
            Div().Flex1(),
            Mac.Button(all, size: MacControlSize.Small, disabled: () => files.Files.Count == 0).OnClick(_ => moveAll())),
        Div().Flex1().MinH(0).FlexCol().Children(
            Look.Menu(
                Mac.List(files.List, () => files.Files, static f => f.Path, 24, row => Look.File(row)
                    .Draggable(() => Dragged(workspace, files, row.Item), static d => Div().Px(8).Py(3).Rounded(6).Bg(static t => t.Accent).Child(Text(d.Said).TextColor(static t => t.TextOnAccent)))
                    .DragOut(static (DraggedFiles d) => d.Paths.Length > 0 ? DragData.Files(d.Paths) : null))
                    .Flex1().W(Length.Auto).H(Length.Auto).MinH(0).Rounded(0).Border(0).Label(title)
                    .PointsAtRows((VirtualList<FileChange>)files.List.Layout!, i => files.PointAt(files.Files[i].Path)),
                [
                    .. actions,
                    null,
                    new MenuAction("Copy Path", () => workspace.Copy(files.Chosen?.Path), null, () => files.Chosen is not null),
                    new MenuAction("Show in Finder", () => Platform.Reveal(workspace.PathOf(files.Chosen!)!), null, () => files.Chosen is { Kind: not ChangeKind.Deleted } file && workspace.PathOf(file) is not null),
                ]),
            Look.Empty(empty).Hidden(() => files.Files.Count > 0)));

    /// <summary>What dragging a file takes along: all those chosen, if it is one of them. A deleted file has nothing to give another app.</summary>
    static DraggedFiles Dragged(Workspace workspace, FileList files, FileChange file)
    {
        var chosen = files.AllChosen;
        IReadOnlyList<FileChange> dragged = chosen.Contains(file) ? chosen : [file];
        return new DraggedFiles(
            [.. dragged.Select(workspace.PathOf).OfType<string>().Where(File.Exists)],
            dragged.Count == 1 ? file.Name : $"{dragged.Count:N0} files");
    }

    static Node Commit(Workspace workspace)
    {
        var changes = workspace.Changes;
        return Div().FlexNone().FlexCol().Gap(8).P(10).BorderT(1).BorderColor(static t => t.Border).Children(
            Mac.TextArea(changes.Message, "What this commit does, and why", 4).Label("Commit message"),
            Div().FlexRow().ItemsCenter().Gap(8).Children(
                Look.Line(() => workspace.State.Value.Branch is { } branch ? "On " + branch : "Not on a branch").Flex1().TextSize(11).TextColor(static t => t.TextMuted),
                Mac.Button(
                    Text(b =>
                    {
                        int count = changes.Staged.Files.Count;
                        b.Append("Commit");
                        if (count > 0)
                        {
                            b.Append(' ').Append(count, "N0").Append(count == 1 ? " File" : " Files");
                        }
                    }),
                    disabled: () => !changes.CanCommit).OnClick(_ => changes.Commit())));
    }
}
