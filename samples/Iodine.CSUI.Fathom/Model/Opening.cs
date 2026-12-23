namespace Iodine.CSUI.Fathom;

/// <summary>What a window shows of a repository first: where it stands, and its newest commits.</summary>
/// <param name="State">Its names, as they were when the commits were listed.</param>
/// <param name="Newest">Its newest commits, by when they were made: git gives those at once, and must walk a long way for their order.</param>
sealed record FirstLook(RepositoryState State, CommitLog Newest);

/// <summary>
/// A repository on its way to a window. It is read from the moment it is asked for, while the window is still being made,
/// so that its newest commits are in the first frame.
/// </summary>
sealed class Opening
{
    /// <summary>How many commits the first look takes: more than a window shows.</summary>
    const int Most = 1000;

    public Opening(string folder)
    {
        Folder = folder;
        Repository = Task.Run(() => Fathom.Repository.Open(folder));
        First = Look();
    }

    public string Folder { get; }

    /// <summary>The repository, or git's complaint that there is none.</summary>
    public Task<Repository> Repository { get; }

    public Task<FirstLook> First { get; }

    async Task<FirstLook> Look()
    {
        var repository = await Repository.ConfigureAwait(false);
        var state = repository.ReadState();
        CommitLog newest = new();
        repository.ReadLog(state, newest.Parse, inOrder: false, most: Most);
        return new FirstLook(state, newest);
    }
}
