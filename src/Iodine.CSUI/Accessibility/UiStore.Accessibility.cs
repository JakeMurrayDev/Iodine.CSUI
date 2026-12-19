using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>What an app said about a node for assistive technology; everything else is worked out from the node.</summary>
internal sealed class AccessInfo
{
    string? _label, _value;
    char[]? _written;
    int _writtenLength;

    public Role Role;

    /// <summary>The name a library gave the node, for when the app gives none.</summary>
    public string? DefaultLabel;

    public string? Description, PartDescription;

    /// <summary>How many nodes say they control this one, which keeps it in the accessibility tree for them to point at.</summary>
    public ushort ControlledBy;

    /// <summary>The node's value in words. One that was written makes its string when it is first asked for.</summary>
    public string? Value
    {
        get => _value ??= _written is { } chars ? new string(chars, 0, _writtenLength) : null;
        set => (_value, _written) = (value, null);
    }

    /// <summary>Whether the value was written, and as these characters.</summary>
    public bool Wrote(ReadOnlySpan<char> value) => _written is { } chars && value.SequenceEqual(chars.AsSpan(0, _writtenLength));

    /// <summary>Keeps a value that was written, without making a string of it.</summary>
    public void Write(ReadOnlySpan<char> value)
    {
        if (_written is null || _written.Length < value.Length)
        {
            _written = new char[Math.Max(16, System.Numerics.BitOperations.RoundUpToPowerOf2((uint)value.Length))];
        }

        value.CopyTo(_written);
        (_value, _writtenLength) = (null, value.Length);
    }

    /// <summary>The name the node was given: the app's, or else its library's.</summary>
    public string? Label
    {
        get => _label ?? DefaultLabel;
        set => _label = value;
    }

    public sbyte Checked = -1;
    public sbyte Expanded = -1;
    public sbyte Selected = -1;
    public int Level;
    public AccessRange? Range;
    public LiveRegion Live;
    public bool Hidden;
    public bool Inert;
    public bool Unheard => Hidden || Inert;
    public bool Modal;
    public sbyte Orientation = -1;
    public AccessPopup Popup;
    public bool Current;
    public bool Multiselectable;

    /// <summary>Whether the node whose text names this one is the framework's choice, which a <see cref="Label"/> of its own wins over.</summary>
    public bool NamedByDefault;
    public List<(AccessAction Action, Action<string?> Run)>? Handlers;
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, AccessInfo> _access = new();

    /// <summary>A text node's characters, without making a string.</summary>
    internal ReadOnlySpan<char> TextChars(int id)
    {
        ref readonly var run = ref Fresh(id);
        return Arena.Chars.AsSpan(run.Offset, run.Length);
    }

    /// <summary>Whether text with this role is read as the parts it is made of, each a node, rather than as one.</summary>
    internal bool ReadInParts(int id, Role role) => role == Role.Group && InlineOf(id) != null;

    /// <summary>
    /// A text field's text, as <see cref="GetText"/> gives it, without making a string: an input method's text in
    /// progress is left out, copied around through <paramref name="scratch"/>.
    /// </summary>
    internal ReadOnlySpan<char> FieldChars(int id, ref char[] scratch)
    {
        ref var ed = ref EditorRef(id);
        if (ed.Secret is { Revealed: true } secret)
        {
            int count = SecretText.Graphemes(secret.Text);
            if (scratch.Length < count)
            {
                scratch = new char[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)count)];
            }

            scratch.AsSpan(0, count).Fill(secret.Mask);
            return scratch.AsSpan(0, count);
        }

        var chars = TextChars(ed.Line);
        if (!ed.Composing)
        {
            return chars;
        }
        var held = ed.Held.AsSpan(0, ed.HeldLength);
        int n = chars.Length - ed.ComposeLength + held.Length;
        if (scratch.Length < n)
        {
            scratch = new char[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n)];
        }

        chars[..ed.ComposeStart].CopyTo(scratch);
        held.CopyTo(scratch.AsSpan(ed.ComposeStart));
        chars[(ed.ComposeStart + ed.ComposeLength)..].CopyTo(scratch.AsSpan(ed.ComposeStart + held.Length));
        return scratch.AsSpan(0, n);
    }

    /// <summary>
    /// How far a node's children are scrolled, if it is a scroll container: what <see cref="PlaceOf"/> takes off below it. It
    /// is the offset paint shows, which keeps to the content where the one that was set goes past it or the content shrank.
    /// </summary>
    internal Point ScrollShift(int id) =>
        (Ui[id].Flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(Tree.StyleOf(id)) ? Tree.ClampScroll(id, _scroll[id]) : default;

    /// <summary>Counts changes to what apps said about nodes.</summary>
    internal int AccessVersion;

    internal AccessInfo AccessRef(Node n)
    {
        int id = Check(n);
        AccessVersion++;
        Tree.MarkChanged(id);
        if ((Ui[id].Flags & UiFlags.Access) != 0)
        {
            return _access[id];
        }

        Ui[id].Flags |= UiFlags.Access;
        return _access[id] = new AccessInfo();
    }

    /// <summary>Run <paramref name="write"/> into the scratch buffer, then keep what it wrote as the node's value.</summary>
    internal void WriteAccessValue(Node n, Action<TextBuilder> write)
    {
        int start = _scratchLength;
        try
        {
            write(new TextBuilder(this));
            if (Tree.IsLive(n.Id, n.Gen) && _scratch.AsSpan(start, _scratchLength - start) is var value && AccessOf(n.Id)?.Wrote(value) != true)
            {
                AccessRef(n).Write(value);
            }
        }
        finally { _scratchLength = start; }
    }

    internal AccessInfo? AccessOf(int id) => (Ui[id].Flags & UiFlags.Access) != 0 ? _access[id] : null;

    /// <summary>Whether any node has been named by another's text: changes in a label then rename what it labels.</summary>
    internal bool AnyLabels;

    Dictionary<int, Node>? _labelledBy;
    Dictionary<int, List<Node>>? _labelFor;

    /// <summary>The node whose text names <paramref name="id"/>, or default.</summary>
    internal Node LabelledByOf(int id) => _labelledBy is { } d && d.TryGetValue(id, out var by) ? by : default;

    /// <summary>The nodes <paramref name="id"/> is the label of.</summary>
    internal ReadOnlySpan<Node> LabelForOf(int id) => _labelFor is { } d && d.TryGetValue(id, out var of) ? CollectionsMarshal.AsSpan(of) : default;

    /// <summary>Names <paramref name="node"/> by the text of <paramref name="label"/>.</summary>
    /// <param name="node">The node to name.</param>
    /// <param name="label">The node whose text names it.</param>
    /// <param name="byDefault">Whether a <see cref="AccessInfo.Label"/> the node has, or is given later, wins.</param>
    internal void Link(Node node, Node label, bool byDefault = false)
    {
        AccessRef(node).NamedByDefault = byDefault;
        AccessRef(label);
        Relate(_labelledBy ??= new(), _labelFor ??= new(), node, label);
        _describedBy ??= new();
        _describedFor ??= new();
        AnyLabels = true;
    }

    static void Relate(Dictionary<int, Node> by, Dictionary<int, List<Node>> of, Node node, Node text)
    {
        Unrelate(by, of, node.Id);
        by[node.Id] = text;
        if (!of.TryGetValue(text.Id, out var all))
        {
            of.Add(text.Id, all = new List<Node>(1));
        }

        all.Add(node);
    }

    static void Unrelate(Dictionary<int, Node> by, Dictionary<int, List<Node>> of, int id)
    {
        if (by.Remove(id, out var text) && of.TryGetValue(text.Id, out var all))
        {
            all.RemoveAll(n => n.Id == id);
        }
    }

    /// <summary>Describes <paramref name="node"/> by the texts of <paramref name="descriptions"/>, in their order, and by no other node's.</summary>
    internal void LinkDescriptions(Node node, ReadOnlySpan<Node> descriptions)
    {
        AccessRef(node);
        _describedBy ??= new();
        _describedFor ??= new();
        _labelledBy ??= new();
        _labelFor ??= new();
        AnyLabels = true;
        UnlinkDescriptions(node.Id);
        if (descriptions.IsEmpty)
        {
            return;
        }

        _describedBy[node.Id] = descriptions.ToArray();
        foreach (var description in descriptions)
        {
            AccessRef(description);
            if (!_describedFor.TryGetValue(description.Id, out var all))
            {
                _describedFor.Add(description.Id, all = new List<Node>(1));
            }

            all.Add(node);
        }
    }

    void UnlinkDescriptions(int id)
    {
        if (!_describedBy!.Remove(id, out var descriptions))
        {
            return;
        }

        foreach (var description in descriptions)
        {
            if (_describedFor!.TryGetValue(description.Id, out var all))
            {
                all.RemoveAll(n => n.Id == id);
            }
        }
    }

    Dictionary<int, Node[]>? _describedBy;
    Dictionary<int, List<Node>>? _describedFor;

    /// <summary>The nodes whose text describes <paramref name="id"/>, some of which may be gone.</summary>
    internal ReadOnlySpan<Node> DescribedByOf(int id) => _describedBy is { } d && d.TryGetValue(id, out var by) ? by : default;

    /// <summary>The nodes <paramref name="id"/> describes.</summary>
    internal ReadOnlySpan<Node> DescriptionForOf(int id) => _describedFor is { } d && d.TryGetValue(id, out var of) ? CollectionsMarshal.AsSpan(of) : default;

    Dictionary<int, Node>? _activeDescendant;
    Dictionary<int, Node>? _controls;

    internal void Announce(int id, string message, LiveRegion priority)
    {
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.Announce(message, priority);
        }
    }

    /// <summary>The descendant <paramref name="id"/> has highlighted while it keeps focus, or default.</summary>
    internal Node ActiveDescendantOf(int id) =>
        _activeDescendant is { } d && d.TryGetValue(id, out var to) && to.IsAlive ? to : default;

    internal void SetActiveDescendant(Node node, Node descendant)
    {
        var was = ActiveDescendantOf(node.Id);
        if (was == descendant)
        {
            return;
        }

        AccessRef(node);
        if (descendant.IsAlive)
        {
            (_activeDescendant ??= new())[node.Id] = descendant;
        }
        else
        {
            _activeDescendant?.Remove(node.Id);
        }
    }

    /// <summary>The node whose content or presence <paramref name="id"/> controls, or default.</summary>
    internal Node ControlsOf(int id) =>
        _controls is { } c && c.TryGetValue(id, out var to) && to.IsAlive ? to : default;

    internal void SetControls(Node node, Node controlled)
    {
        var was = _controls is { } c && c.TryGetValue(node.Id, out var w) ? w : default;
        if (was == controlled)
        {
            return;
        }

        AccessRef(node);
        Untarget(was);
        if (controlled.IsAlive)
        {
            (_controls ??= new())[node.Id] = controlled;
            AccessRef(controlled).ControlledBy++;
        }
        else
        {
            _controls?.Remove(node.Id);
        }
    }

    void Untarget(Node controlled)
    {
        if (controlled.IsAlive && AccessRef(controlled) is { ControlledBy: > 0 } info)
        {
            info.ControlledBy--;
        }
    }

    void FreeAccess(int id)
    {
        _access.Remove(id);
        _activeDescendant?.Remove(id);
        if (_controls is { } controls && controls.Remove(id, out var target))
        {
            Untarget(target);
        }

        if (!AnyLabels)
        {
            return;
        }

        Unrelate(_labelledBy!, _labelFor!, id);
        _labelFor!.Remove(id);
        UnlinkDescriptions(id);
        _describedFor!.Remove(id);
    }

    /// <summary>Let windows drop the accessibility trees they keep, where nothing is reading them (idle trim).</summary>
    void TrimAccess()
    {
        foreach (var window in _windows.Values)
        {
            window.TrimAccess();
        }
    }

    /// <summary>Replace all of an editor's text, as one undo step that its bindings hear of.</summary>
    internal void ReplaceAll(int box, ReadOnlySpan<char> text)
    {
        EndComposition(box);
        ref var ed = ref EditorRef(box);
        Replace(box, 0, LineChars(ed.Line).Length, text, EditKind.Other, EditSource.Assistive);
    }
}
