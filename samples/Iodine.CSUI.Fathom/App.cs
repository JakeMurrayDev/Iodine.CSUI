using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

sealed record OpenRepository;
sealed record CloseWindow;
sealed record RevealRepository;

/// <summary>The app: a window for each repository open, and one to open the first from. It ends with its last window.</summary>
/// <param name="text">The fonts every window draws with.</param>
/// <param name="dataFolder">Where the app keeps what it remembers, or <see langword="null"/> to remember nothing.</param>
sealed class App(TextSystem text, string? dataFolder)
{
    readonly List<AppWindow> _windows = [];
    AppWindow? _welcome;

    public Recent Recent { get; } = new(dataFolder is null ? null : Path.Combine(dataFolder, "recent.txt"));

    public IReadOnlyList<AppWindow> Windows => _windows;

    /// <summary>Opens the repository a folder is in, in a window of its own, or brings its window forward.</summary>
    /// <returns>What went wrong, or <see langword="null"/>.</returns>
    public string? Open(string folder) => Open(new Opening(folder));

    /// <inheritdoc cref="Open(string)"/>
    public string? Open(Opening opening)
    {
        Workspace workspace;
        try
        {
            workspace = new Workspace(opening);
        }
        catch (GitException e)
        {
            Recent.Forget(opening.Folder);
            return e.Message;
        }

        var repository = workspace.Repository;
        if (_windows.Find(w => w.Workspace?.Repository.Root == repository.Root) is { } open)
        {
            open.Platform.Activate();
            return null;
        }

        Recent.Add(repository.Root);
        var window = Show(new WindowOptions
        {
            Title = repository.Name,
            Size = new Size(1280, 820),
            MinimumSize = new Size(760, 420),
            TitleBar = TitleBarStyle.Hidden,
        }, () => new RepositoryView(workspace).Build(), workspace);
        workspace.Start(window.Page);
        _welcome?.Platform.Close();
        return null;
    }

    /// <summary>Shows the window that opens a repository, with why the last try failed.</summary>
    public void Welcome(string? problem = null)
    {
        if (_welcome is not null)
        {
            _welcome.Platform.Activate();
            return;
        }

        var said = Signal(problem);
        _welcome = Show(new WindowOptions { Title = "Fathom", Size = new Size(560, 420), TitleBar = TitleBarStyle.Hidden, Resizable = false },
            () => WelcomeView.Build(Recent, said, folder => said.Value = Open(folder), Choose), null);
    }

    AppWindow Show(WindowOptions options, Func<Node> build, Workspace? workspace)
    {
        var platform = new PlatformWindow(options, text);
        var page = SignalWindow.Mount(platform, () => build()
            .OnAction<OpenRepository>(_ => Choose())
            .OnAction<CloseWindow>(_ => platform.Close())
            .OnAction<RevealRepository>(_ => Finder.Reveal(workspace?.Repository.Root))
            .OnDrop<DroppedFile>((dropped, _) => Report(Open(Directory.Exists(dropped.Path) ? dropped.Path : Path.GetDirectoryName(dropped.Path)!), workspace)));
        page.Keymap = RepositoryView.Keys().Bind("secondary-o", new OpenRepository()).Bind("secondary-w", new CloseWindow());
        page.MenuBar = Menus(workspace);
        var window = new AppWindow(platform, page, workspace);
        _windows.Add(window);
        platform.Input += e => page.Dispatch(e);
        platform.Frame += () => page.Draw();
        platform.Closed += () =>
        {
            _windows.Remove(window);
            if (_welcome == window)
            {
                _welcome = null;
            }

            workspace?.Dispose();
            page.Dispose();
            Platform.Post(platform.Dispose);
        };
        return window;
    }

    static void Report(string? problem, Workspace? workspace)
    {
        if (problem is not null && workspace is not null)
        {
            workspace.Problem.Value = problem;
        }
    }

    async void Choose()
    {
        var owner = _windows.Find(static w => w.Platform.IsActive) ?? _windows[0];
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (await Dialogs.OpenFolder(home + Path.DirectorySeparatorChar, owner: owner.Platform, title: "Open a repository") is [{ } folder, ..] && Open(folder) is { } problem)
        {
            if (owner.Workspace is null)
            {
                _welcome?.Platform.Close();
                Welcome(problem);
            }

            Report(problem, owner.Workspace);
        }
    }

    NativeMenuBar Menus(Workspace? workspace)
    {
        var file = new NativeMenu("File",
            NativeMenuItem.For("Open Repository…", new OpenRepository()),
            NativeMenuItem.Of(new NativeMenu("Open Recent", [.. Recent.Folders.Select(folder => NativeMenuItem.Run(Recent.Short(folder), () => Report(Open(folder), workspace)))])),
            NativeMenuItem.Separator(),
            NativeMenuItem.For("Show in Finder", new RevealRepository()).Enabled(() => workspace is not null),
            NativeMenuItem.For("Close Window", new CloseWindow()));
        if (workspace is null)
        {
            return new NativeMenuBar(NativeMenuBar.App("Fathom"), file, NativeMenuBar.Edit(), NativeMenuBar.Window());
        }

        return new NativeMenuBar(
            NativeMenuBar.App("Fathom"),
            file,
            NativeMenuBar.Edit(),
            new NativeMenu("View",
                NativeMenuItem.For("Changes", new ShowPage(Page.Changes)).Checked(() => workspace.Page.Value == Page.Changes),
                NativeMenuItem.For("History", new ShowPage(Page.History)).Checked(() => workspace.Page.Value == Page.History),
                NativeMenuItem.Separator(),
                NativeMenuItem.For("Find Commits", new FindCommit()),
                NativeMenuItem.For("Read Again", new ReadAgain())),
            new NativeMenu("Repository",
                NativeMenuItem.For("Stage Selected Files", new StageChosen()).Enabled(() => workspace.Changes.Unstaged.Chosen is not null),
                NativeMenuItem.For("Unstage Selected Files", new UnstageChosen()).Enabled(() => workspace.Changes.Staged.Chosen is not null),
                NativeMenuItem.For("Discard Changes…", new DiscardChosen()).Enabled(() => workspace.Changes.Unstaged.AllChosen.Any(Changes.CanDiscard)),
                NativeMenuItem.Separator(),
                NativeMenuItem.For("Commit", new CommitStaged()).Enabled(() => workspace.Changes.CanCommit),
                NativeMenuItem.Separator(),
                NativeMenuItem.For("Copy Commit Hash", new CopyHash()).Enabled(() => workspace.History.Selected is not null)),
            NativeMenuBar.Window());
    }
}

/// <summary>A window of the app's, and the repository it shows, if it shows one.</summary>
sealed record AppWindow(PlatformWindow Platform, SignalWindow Page, Workspace? Workspace);

/// <summary>Shows files where they are.</summary>
static class Finder
{
    public static void Reveal(string? path)
    {
        if (path is not null && OperatingSystem.IsMacOS())
        {
            using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-R", path } });
        }
    }
}

/// <summary>The repositories opened last, the newest first, kept in a file.</summary>
sealed class Recent(string? file)
{
    const int Most = 10;

    readonly Signal<IReadOnlyList<string>> _folders = Signal(Load(file));

    public IReadOnlyList<string> Folders => _folders.Value;

    static IReadOnlyList<string> Load(string? file)
    {
        try
        {
            return file is null ? [] : [.. File.ReadAllLines(file).Where(Directory.Exists).Take(Most)];
        }
        catch (IOException)
        {
            return [];
        }
    }

    public void Add(string folder) => Keep([folder, .. _folders.Peek().Where(f => f != folder).Take(Most - 1)]);

    public void Forget(string folder) => Keep([.. _folders.Peek().Where(f => f != folder)]);

    void Keep(IReadOnlyList<string> folders)
    {
        _folders.Value = folders;
        if (file is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllLines(file, folders);
        }
        catch (IOException)
        {
            // the list is a convenience: without a place to keep it, it lasts until the app ends
        }
    }

    /// <summary>A folder as people write it, from their home.</summary>
    public static string Short(string folder)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return folder.StartsWith(home + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? "~" + folder[home.Length..] : folder;
    }
}
