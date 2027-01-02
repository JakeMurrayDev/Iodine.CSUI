using Iodine.CSUI.Skins.Mac;
using Iodine.Headless.CSUI;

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
                    Files(workspace, "Not Staged", changes.Unstaged, () => changes.Known.Value ? "Everything is staged or committed" : "", "Stage All", changes.StageAll, changes.StageChosen,
                        NativeMenuItem.For("Stage", new StageChosen()),
                        NativeMenuItem.For("Discard Changes…", new DiscardChosen())),
                    Files(workspace, "Staged", changes.Staged, static () => "Nothing is staged yet. Double-click a file, or press Return on it, to stage it", "Unstage All", changes.UnstageAll, changes.UnstageChosen,
                        NativeMenuItem.For("Unstage", new UnstageChosen())),
                    unstagedHeight, 80, null, "Unstaged files' height", Orientation.Vertical).Flex1(),
                Commit(workspace)),
            DiffView.Build(changes.Diff, changes),
            filesWidth, LeastPane, 700, "Files' width");
    }

    /// <param name="workspace">The repository.</param>
    /// <param name="title">What the files are.</param>
    /// <param name="files">The files.</param>
    /// <param name="empty">Says why there are none.</param>
    /// <param name="all">The title of the button that moves all of them to the other list.</param>
    /// <param name="moveAll">Moves them.</param>
    /// <param name="moveChosen">Moves those chosen, as Return or a double click does.</param>
    /// <param name="actions">What a file's menu starts with.</param>
    static Node Files(Workspace workspace, string title, FileList files, Func<string> empty, string all, Action moveAll, Action moveChosen, params NativeMenuItem[] actions)
    {
        var list = new ListBox<FileKey>(files.Items, files.Selection)
        {
            SelectOnRemoval = true,
            OnAction = _ => moveChosen(),
            RowMenu = key => files.Find(key) is not { } file ? null : new NativeMenu("",
            [
                .. actions,
                NativeMenuItem.Separator(),
                NativeMenuItem.Run("Copy Path", () => workspace.Copy(file.Path)),
                NativeMenuItem.Run("Show in Finder", () => Platform.Reveal(workspace.PathOf(file)!)).Enabled(() => file.Kind != ChangeKind.Deleted && workspace.PathOf(file) is not null),
            ]),
        };
        return Div().Flex1().MinH(0).FlexCol().Children(
            Look.Strip(
                Text(title).TextSize(11).SemiBold().TextColor(static t => t.TextMuted),
                Text(b => b.Append(files.Files.Count, "N0")).TextSize(11).TextColor(static t => t.TextMuted),
                Div().Flex1(),
                Mac.Button(all, size: MacControlSize.Small, disabled: () => files.Files.Count == 0).OnClick(_ => moveAll())),
            Mac.List(
                list, () => files.Files, files.KeyOf,
                row => Look.File(row)
                    .Draggable(() => Dragged(workspace, files, row.Item), static d => Div().Px(8).Py(3).Rounded(6).Bg(static t => t.Accent).Child(Text(d.Said).TextColor(static t => t.TextOnAccent)))
                    .DragOut(static (DraggedFiles d) => d.Paths.Length > 0 ? DragData.Files(d.Paths) : null),
                new MacListOptions { Label = title, Fills = true, Empty = () => Text(empty) }));
    }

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
