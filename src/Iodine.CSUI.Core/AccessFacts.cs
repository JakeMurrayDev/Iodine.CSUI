namespace Iodine.CSUI;

/// <summary>What a node is or has, as Android is told it.</summary>
[Flags]
internal enum AccessTraits
{
    None = 0,
    Disabled = 1,
    Mixed = 1 << 1,
    Expanded = 1 << 2,
    Collapsed = 1 << 3,
    Editor = 1 << 4,
    Required = 1 << 6,
    Invalid = 1 << 7,
    Selected = 1 << 8,
    Multiselectable = 1 << 9,
    Horizontal = 1 << 10,

    /// <summary>What is in the node shows only inside its bounds.</summary>
    Clips = 1 << 11,

    /// <summary>An editor holds text, so its placeholder doesn't show.</summary>
    HasText = 1 << 12,

    /// <summary>The node has a number in a range, which AccessKit tells of as it changes.</summary>
    HasRange = 1 << 13,

    /// <summary>Some of an editor's text is selected.</summary>
    HasSelection = 1 << 14,
}

/// <summary>Where a node's content is scrolled to and how far it goes, in the window's pixels from the left and the top.</summary>
internal readonly record struct AccessScroll(float X, float Y, float MaxX, float MaxY, bool RightToLeft)
{
    /// <summary>How near an end counts as there.</summary>
    const float Near = 0.5f;

    public bool Up => Y > Near;
    public bool Down => Y < MaxY - Near;
    public bool Left => X > Near;
    public bool Right => X < MaxX - Near;
}

/// <summary>
/// What Android is told of a node that AccessKit's Android adapter leaves out or says otherwise, such as a placeholder, an
/// error or its place in a list. It is made on the app's thread and read on Android's main thread, so nothing changes it.
/// </summary>
internal sealed record AccessFacts(ulong Id, byte Role)
{
    public AccessTraits Traits { get; init; }

    /// <summary>Gets where the node is in the window, in the window's pixels.</summary>
    public Bounds Bounds { get; init; }

    /// <summary>Gets the ids of the nodes in it, in reading order.</summary>
    public ulong[] Kids { get; init; } = [];

    public string Name { get; init; } = "";
    public string? Value { get; init; }
    public string? Placeholder { get; init; }
    public string? Description { get; init; }

    /// <summary>Gets whether what changes in it is said: 0 for not, 1 for when the reader pauses and 2 for at once.</summary>
    public byte Live { get; init; }

    /// <summary>Gets the actions it offers, one bit for each of AccessKit's numbers.</summary>
    public uint Actions { get; init; }

    /// <summary>Gets the names of the actions it offers by name.</summary>
    public string[] Named { get; init; } = [];

    /// <summary>Gets how it is scrolled, or <see langword="null"/> if it doesn't scroll.</summary>
    public AccessScroll? Scroll { get; init; }

    /// <summary>Gets how many items a list has whose rows are made as they show, or -1 if all its items are nodes.</summary>
    public int SetSize { get; init; } = -1;

    /// <summary>Gets which of those items the node is, or -1.</summary>
    public int SetIndex { get; init; } = -1;

    /// <summary>Gets the bounds of what the node belongs to that is drawn over the nodes beside it, such as a bar, or <see langword="null"/>.</summary>
    public Bounds? Over { get; init; }

    public bool Is(AccessTraits trait) => (Traits & trait) != 0;

    /// <summary>Whether it offers one of AccessKit's actions.</summary>
    public bool Can(byte action) => (Actions & (1u << action)) != 0;
}

/// <summary>One update for Android: AccessKit's own, and with it what AccessKit leaves out.</summary>
internal sealed class AccessNews
{
    IntPtr _update;

    /// <summary>Gets a value indicating whether it has the whole tree, not only what changed.</summary>
    public required bool IsFull { get; init; }

    public List<AccessFacts> Nodes { get; } = [];

    /// <summary>Gets or sets the id of the node with the keyboard's focus.</summary>
    public ulong Focus { get; set; } = WindowAccessibility.RootId;

    /// <summary>Gets or sets how many of the screen's pixels one of the window's is.</summary>
    public float Scale { get; set; } = 1;

    /// <summary>Gets or sets a message to say, or <see langword="null"/>.</summary>
    public string? Announcement { get; set; }

    /// <summary>Gets or sets the nodes that were clicked for assistive technology since the last update, or <see langword="null"/>.</summary>
    public ulong[]? Clicked { get; set; }

    /// <summary>Notes the update written with it, which is freed unless it is taken.</summary>
    public void Hold(IntPtr update) => _update = update;

    /// <summary>Hands over AccessKit's update, for the adapter to free.</summary>
    public IntPtr Take() => Interlocked.Exchange(ref _update, 0);

    /// <summary>Frees AccessKit's update, if no adapter took it.</summary>
    public void Drop()
    {
        if (Take() is var update and not 0)
        {
            AccessKit.TreeUpdateFree(update);
        }
    }
}
