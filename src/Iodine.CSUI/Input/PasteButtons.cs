namespace Iodine.CSUI;

/// <summary>Represents what a paste button takes from the clipboard, and what the system's own shows.</summary>
/// <remarks>Make one with <c>new()</c>, so that its defaults apply.</remarks>
public sealed record PasteButtonOptions
{
    /// <summary>Initializes a new instance of the <see cref="PasteButtonOptions"/> record.</summary>
    public PasteButtonOptions()
    {
    }

    /// <summary>Gets or initializes the kinds of data the button takes, the one it likes best first.</summary>
    /// <value>MIME types, such as <c>image/png</c>. The default is plain text alone.</value>
    public IReadOnlyList<string> MimeTypes { get; init; } = Array.AsReadOnly([ClipboardItem.TextType]);

    /// <summary>Gets or initializes what the system's own button shows, where there is one.</summary>
    /// <value>The default is <see cref="PasteButtonLabel.IconAndText"/>.</value>
    public PasteButtonLabel Label { get; init; }
}

public static partial class UI
{
    /// <summary>Makes a node a button that pastes: a press hands over what is on the clipboard.</summary>
    /// <remarks>
    /// <para>
    /// iOS asks the person each time an app reads what another app copied, unless they pressed a button of iOS's own. So on an
    /// iPhone or iPad with iOS 16 or later one lies over the node, in the node's background, text color and corners, with the word
    /// in the person's language; the node's content isn't seen there. Give the node a size that fits the word in other languages, a
    /// background that is opaque, and a text color that is easy to read on it: iOS doesn't take a press on a button it finds hard
    /// to read. Elsewhere the node is an ordinary button, as the app draws it.
    /// </para>
    /// <para>The node gets the button's role, takes focus, and its <see cref="Node.OnClick(Action{ClickEvent})"/> pastes.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// Div().Px(14).H(40).Rounded(10).Bg(t => t.Accent).TextColor(t => t.TextOnAccent)
    ///     .PasteButton(item => address.Value = item.GetString())
    ///     .Child(Text("Paste"))
    /// </code>
    /// </example>
    /// <param name="node">The node.</param>
    /// <param name="pasted">Gets the first of the kinds asked for that the clipboard holds. It isn't called if there is none.</param>
    /// <param name="options">What the button takes and shows, or <see langword="null"/> for text.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node PasteButton(this Node node, Action<ClipboardItem> pasted, PasteButtonOptions? options = null)
    {
        node.Store.AddPasteButton(node, new PasteButton(node, pasted, options ?? new PasteButtonOptions()));
        return node.Role(CSUI.Role.Button).Focusable();
    }
}

/// <summary>A node that pastes, and the system's button over it, where the system has one.</summary>
internal sealed class PasteButton(Node node, Action<ClipboardItem> pasted, PasteButtonOptions options) : IFreeWatcher
{
    IPasteControl? _control;
    bool _asked, _covered;

    public Node Node => node;

    /// <summary>A press on the node itself: where the system has no button of its own, or from the keyboard.</summary>
    public void Press()
    {
        if (node.Store.WindowOf(node.Id)?.Clipboard is not { } clipboard)
        {
            return;
        }

        foreach (var mimeType in options.MimeTypes)
        {
            if (ClipboardItem.IsText(mimeType))
            {
                if (clipboard.GetText() is { Length: > 0 } text)
                {
                    pasted(ClipboardItem.Text(text));
                    return;
                }
            }
            else if (clipboard.Get(mimeType) is { Length: > 0 } data)
            {
                pasted(new ClipboardItem(mimeType, data));
                return;
            }
        }
    }

    /// <summary>After a frame: the system's button goes where the node was drawn.</summary>
    /// <param name="host">The window's host.</param>
    /// <param name="onTop">Whether nothing lies over the node, which would lie under the system's button.</param>
    public void Place(IWindowHost host, bool onTop)
    {
        if (!_asked)
        {
            _asked = true;
            _control = host.NewPasteControl(options.MimeTypes, options.Label, item => Reactive.Batch(() => pasted(item)));
        }

        if (_control == null)
        {
            return;
        }

        var store = node.Store;
        int id = node.Id;
        var place = store.PlaceOf(id);
        bool shown = onTop && !store.IsDisabled(id);
        float radius = Math.Min(store.Tree.StyleOf(id).CornerRadii.TopLeft, Math.Min(place.Drawn.Width, place.Drawn.Height) / 2);
        _control.Place(new PastePlace(place.Drawn, place.Clip, shown, radius, store.BackgroundOf(id), store.InheritedTextColor(id)));
        if (shown != _covered)
        {
            _covered = shown;
            store.AccessRef(node).Hidden = shown;
        }
    }

    void IFreeWatcher.Freed(Node freed)
    {
        node.Store.RemovePasteButton(this);
        _control?.Dispose();
        _control = null;
    }
}

internal sealed partial class UiStore
{
    readonly List<PasteButton> _pasteButtons = [];

    internal IReadOnlyList<PasteButton> PasteButtons => _pasteButtons;

    internal SignalWindow? WindowOf(int id) => _windows.GetValueOrDefault(RootOf(id));

    internal void AddPasteButton(Node node, PasteButton button)
    {
        if (_pasteButtons.Exists(b => b.Node == node))
        {
            throw new InvalidOperationException("Iodine: The node is a paste button already. Give everything it takes in one call's options.");
        }

        _pasteButtons.Add(button);
        Watch(node, button);
        SetClick(node, _ => button.Press());
    }

    internal void RemovePasteButton(PasteButton button) => _pasteButtons.Remove(button);

    /// <summary>The color a node's text is in: its own, or what is set nearest above it.</summary>
    internal Rgba? InheritedTextColor(int id)
    {
        for (; id != 0; id = Tree.Parent(id))
        {
            if (TextColorOf(id) is { } color)
            {
                return color;
            }
        }

        return null;
    }
}

public sealed partial class SignalWindow
{
    /// <summary>The system's paste buttons go where their nodes were just drawn.</summary>
    void PlacePasteButtons()
    {
        if (_windowHost is not { } host)
        {
            return;
        }

        var buttons = _store.PasteButtons;
        for (int i = 0; i < buttons.Count; i++)
        {
            if (_store.WindowOf(buttons[i].Node.Id) == this)
            {
                buttons[i].Place(host, OnTop(buttons[i].Node.Id));
            }
        }
    }

    /// <summary>Whether a press on the middle of a node, or near a corner of what shows of it, is on the node or something in it.</summary>
    bool OnTop(int id)
    {
        var place = _store.PlaceOf(id);
        var seen = place.Drawn.Intersect(place.Clip);
        if (seen.Width <= 0 || seen.Height <= 0)
        {
            return false;
        }

        ReadOnlySpan<(float X, float Y)> spots = [(0.5f, 0.5f), (0.15f, 0.15f), (0.85f, 0.15f), (0.15f, 0.85f), (0.85f, 0.85f)];
        foreach (var (x, y) in spots)
        {
            HitTest(new Point(seen.X + (seen.Width * x), seen.Y + (seen.Height * y)), _coverPath);
            bool found = false;
            foreach (var (hit, _) in _coverPath)
            {
                found |= hit == id;
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    readonly List<(int Id, int Gen)> _coverPath = [];
}
