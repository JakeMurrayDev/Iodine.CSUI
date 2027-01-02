using System.Collections.Immutable;

using Iodine.CSUI.Skins.Mac;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public partial class GuideTests
{
    sealed record Find;

    sealed record RenameFile;

    sealed record DeleteFiles;

    sealed record ShowPage(string Key);

    sealed record FileItem(string Path, string Name, long Size);

    sealed record Document(string Name, IReadOnlyList<string> Lines);

    sealed record Place(string Key, string Title, Place[]? Children = null);

    #region focus-about-to-show
    static Node Page(Signal<string> query, Signal<bool> searching)
    {
        var field = TextField(query, "Search").Label("Search");
        return Div().FlexCol()
            .OnAction<Find>(_ =>
            {
                searching.Value = true;
                field.Focus();
            })
            .Child(Div().Hidden(() => !searching.Value).Child(field));
    }
    #endregion

    #region line-selection
    static Node Log(Signal<IReadOnlyList<string>> lines)
    {
        var selection = new LineSelection(() => lines.Value.Count, i => lines.Value[i]);
        var list = VirtualList(lines, 20, row =>
            selection.Line(Text(() => row.Item).FontMono().NoWrap().H(20), row));
        selection.Layout = list;
        return selection.Root(list).Flex1().Label("Log");
    }
    #endregion

    #region action-when
    static Node Files(SelectionModel<string> chosen, Action<string> rename) =>
        Div().OnAction<RenameFile>(
            _ =>
            {
                if (chosen.TryGetFirst(out string? path))
                {
                    rename(path);
                }
            },
            when: () => chosen.Count == 1);

    static NativeMenu FileMenu() =>
        new("File", NativeMenuItem.For("Rename…", new RenameFile()));
    #endregion

    static (Node List, Action<int> Reveal) Filtered(string[] lines, Signal<string> query)
    {
        #region scroll-in-handler
        var shown = Memo<IReadOnlyList<string>>(() =>
        {
            string wanted = query.Value;
            return lines.Where(l => l.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        });
        var list = VirtualList(() => shown.Value, 20, row => Text(() => row.Item).H(20));

        void Reveal(int line)
        {
            query.Value = "";
            list.ScrollToIndex(line, ScrollAlign.Center);
        }
        #endregion
        return (list, Reveal);
    }

    static (VirtualList<string> List, Action<Document> Open) Reader(Signal<Document> document)
    {
        #region scroll-start-over
        var list = VirtualList(() => document.Value.Lines, 20, row =>
            Text(() => row.Item).H(20));

        void Open(Document next)
        {
            document.Value = next;
            list.ScrollToIndex(0, ScrollAlign.Start);
        }
        #endregion
        return (list, Open);
    }

    #region show-following
    static Node Details(Signal<FileItem?> selected) =>
        Div().ShowFollowing(() => selected.Value,
            file => Div().FlexCol().Gap(4).Children(
                Text(() => file.Value.Name).SemiBold(),
                Text(t => t.Append(file.Value.Size, "N0").Append(" bytes"))),
            () => Text("Nothing selected"));
    #endregion

    #region row-menu
    static Node FileList(
        ListCollection<FileItem, string> files, SelectionModel<string> chosen)
    {
        var list = new SelectableList<string>(files, chosen);
        return list.Root(Div().FlexCol().Label("Files"))
            .OnMouseDown(e =>
            {
                if (e.Button == MouseButton.Right
                    && list.TryGetPressed(out string path, out _) && !chosen.IsSelected(path))
                {
                    var details = new ChangeDetails(ChangeReason.ImperativeAction);
                    chosen.Replace(path, ref details);
                }
            })
            .NativeContextMenu(new NativeMenu("",
                NativeMenuItem.For("Rename…", new RenameFile()),
                NativeMenuItem.Separator(),
                NativeMenuItem.For("Delete", new DeleteFiles())))
            .For(() => files.Items,
                f => list.Row(Div().H(24).Px(8).Child(Text(f.Name)), f.Path));
    }
    #endregion

    static Node Chosen(Signal<IReadOnlyList<FileItem>> all, SelectionModel<string> chosen,
        Action<ImmutableArray<FileItem>> delete)
    {
        #region selected-items
        var files = new ListCollection<FileItem, string>(
            () => all.Value, f => f.Path, f => f.Name);
        var selected = files.Selected(chosen);

        return Div().FlexRow().Gap(8).Children(
            Text(t => t.Append(selected.Count).Append(" selected")),
            Div().Child(Text("Delete")).Disabled(() => selected.Count == 0)
                .OnClick(_ => delete(selected.ToImmutableArray())));
        #endregion
    }

    static Node Staging(Signal<string[]> staged, Signal<string[]> unstaged,
        SelectionModel<(bool Staged, string Path)> chosen)
    {
        #region shared-selection
        Node Files(string title, bool inStage, Signal<string[]> paths)
        {
            var files = new ListCollection<string, (bool, string)>(
                () => paths.Value, p => (inStage, p), p => p);
            var list = new SelectableList<(bool, string)>(files, chosen);
            return list.Root(Div().FlexCol().Label(title))
                .For(() => paths.Value,
                    p => list.Row(Div().H(24).Child(Text(p)), (inStage, p)));
        }

        return Div().FlexCol().Children(
            Files("Staged", true, staged),
            Files("Not staged", false, unstaged));
        #endregion
    }

    static (SelectionModel<string> Chosen, Action Back) Visits(Stack<string> visited)
    {
        #region change-reason
        var page = new SelectionModel<string>
        {
            OnChange = (keys, ref details) =>
            {
                if (details.Reason != ChangeReason.ImperativeAction && keys.Length > 0)
                {
                    visited.Push(keys[0]);
                }
            },
        };

        void Back()
        {
            if (visited.Count > 1)
            {
                visited.Pop();
                var details = new ChangeDetails(ChangeReason.ImperativeAction);
                page.Replace(visited.Peek(), ref details);
            }
        }
        #endregion
        return (page, Back);
    }

    #region sidebar-page
    static Node Places(
        TreeCollection<Place, string> places, Func<Node> changes, Func<Node> history)
    {
        var page = new SelectionModel<string> { DisallowEmpty = true };
        void Go(string key)
        {
            var details = new ChangeDetails(ChangeReason.ImperativeAction);
            page.Replace(key, ref details);
        }

        Go("changes");
        var sidebar = new Tree<Place, string>(places, page);
        return Div().SizeFull().FlexRow().OnAction<ShowPage>(to => Go(to.Key)).Children(
            Mac.Sidebar(sidebar, row => Text(() => row.Item.Title).Truncate()).W(200),
            changes().Hidden(() => !page.IsSelected("changes")),
            history().Hidden(() => !page.IsSelected("history")));
    }
    #endregion

    #region mac-window
    static Node MailWindow(
        Tree<Place, string> folders, Node messages, SvgDocument icon, Action refresh)
    {
        var width = Signal(220f);
        var bar = new Toolbar();
        return Mac.Root(Div().SizeFull()).Child(Mac.SplitView(
            Mac.Sidebar(folders, row => Text(() => row.Item.Title).Truncate()),
            Div().FlexCol().Children(
                Mac.Toolbar(bar,
                    Text("Inbox").SemiBold(),
                    Div().Flex1(),
                    Mac.ToolbarButton(bar, icon, "Get Mail", refresh)),
                messages.Flex1()),
            width, least: 160, most: 320, "Sidebar's width", leastOther: 400));
    }
    #endregion

    static Node Search(Signal<string> query, Func<string, CancellationToken, Task<string[]>> find)
    {
        #region debounce
        var found = Resource(
            () => query.Value is { Length: > 0 } words ? words : null,
            TimeSpan.FromMilliseconds(200),
            (words, ctx) => find(words, ctx.CancellationToken));

        return Div().FlexCol().Children(
            TextField(query, "Search"),
            Div().FlexCol().For(() => found.Latest ?? [], title => Text(title)));
        #endregion
    }

    static Node Reader(Signal<string?> chosen, Action<string> open, Func<IProgress<int>, CancellationToken, string[]> read)
    {
        #region watch
        Watch(chosen, path =>
        {
            if (path is not null)
            {
                open(path);
            }
        });
        #endregion

        #region work-progress
        var (lines, status) = (Signal<string[]>([]), Signal("Starting…"));
        Spawn(async ctx =>
        {
            var count = ctx.Progress<int>(n => status.Value = $"{n:N0} lines read");
            lines.Value = await ctx.Background(cancel => read(count, cancel));
            status.Value = $"{lines.Value.Length:N0} lines";
        });
        #endregion

        return Text(() => status.Value);
    }

    #region signal-in-place
    sealed class Samples
    {
        readonly Signal<float[]> _levels = new(new float[512]);
        int _next;

        public float Loudest => _levels.Value.Max();

        public void Add(ReadOnlySpan<float> levels)
        {
            foreach (float level in levels)
            {
                _levels.Peek()[_next++ % 512] = level;
            }

            _levels.Notify();
        }
    }
    #endregion

    #region signal-property
    sealed class Library
    {
        public Signal<FileItem[]> Files { get; } = new([]);

        public long TotalSize => Files.Value.Sum(static f => f.Size);
    }

    static Node Total(Library library) =>
        Text(t => t.Append(library.TotalSize, "N0").Append(" bytes"));
    #endregion
}
