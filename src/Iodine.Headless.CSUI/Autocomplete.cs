using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>What an <see cref="Autocomplete{T}"/> does with its list as the user types and moves the highlight.</summary>
public enum AutocompleteMode : byte
{
    /// <summary>The list narrows to the options matching the text. The default.</summary>
    List,
    /// <summary>The list narrows, and the field shows the option the keyboard highlights, completing what was typed.</summary>
    Both,
    /// <summary>The list shows every option, and the field shows the option the keyboard highlights.</summary>
    Inline,
    /// <summary>The list shows every option, and the field shows only what was typed.</summary>
    None,
}

/// <summary>
/// A text field with suggestions: the text is the value, whatever it is, and the list below offers options that fill it.
/// Typing narrows the list and opens it; Up and Down move the highlight, and Enter or a press writes the option's text
/// into the field and closes the list. Nothing is remembered as chosen, and closing the list never changes the text.
/// Escape on the closed field clears it. Pressing the field doesn't open the list (<see cref="ComboboxBase{T}.OpenOnInputClick"/>).
/// <para>In <see cref="AutocompleteMode.Both"/> and <see cref="AutocompleteMode.Inline"/> the field shows the text of the
/// option the keyboard highlights, until the user types on (editing that text) or moves back off the list.</para>
/// <code>
/// var search = new Autocomplete&lt;string&gt;();
/// Div().Children(
///     search.Input(TextField()),
///     search.Portal(() => search.Positioner(Div()).Child(search.Popup(Div().Child(
///         search.List(Div().Children(Suggestion("Apple"), Suggestion("Apricot"))))))));
/// Node Suggestion(string text) =&gt; search.Item(text).Root(Div().Child(Text(text)));
/// </code>
/// </summary>
public sealed class Autocomplete<T> : ComboboxBase<T>
{
    readonly Signal<string?> _completion = Signal<string?>(null);

    /// <summary>An autocomplete whose text starts as <paramref name="text"/> and is kept by it.</summary>
    public Autocomplete(string text = "") : this(Signal(text)) { }

    /// <summary>An autocomplete whose text is <paramref name="text"/>: it reads and sets that signal.</summary>
    public Autocomplete(Signal<string> text) : base(text) => Effect(HighlightAlways);

    /// <summary>Whether the list narrows as the user types, and whether the field completes with the highlighted option.</summary>
    public AutocompleteMode Mode { get; init; }

    /// <summary>
    /// Whether the first option is highlighted whenever the list is open with none highlighted, not only as the user
    /// types (<see cref="ComboboxBase{T}.AutoHighlight"/>): Enter then always fills the first match.
    /// </summary>
    public bool AlwaysHighlight { get; init; }

    /// <summary>Whether the highlight stays as the pointer leaves the list. Off by default: it clears.</summary>
    public bool KeepHighlight { get; init; }

    /// <summary>Whether pressing the field opens the list. Off by default: typing and the arrow keys open it.</summary>
    public override bool OpenOnInputClick { get; init; }

    /// <summary>The text, which is the value: what was typed or filled in, not an option the keyboard is completing with. Read as a signal.</summary>
    public string Value => _text.Value;

    /// <summary>What the field shows: the text, or the option the keyboard highlighted, completing it. Read as a signal.</summary>
    public string Shown => Displayed();

    bool Completes => Mode is AutocompleteMode.Both or AutocompleteMode.Inline && !IsReadOnly;

    private protected override bool FiltersNow => Filters && Mode is AutocompleteMode.List or AutocompleteMode.Both;

    private protected override string Displayed() => _completion.Value is { } c && Completes ? c : _text.Value;

    private protected override bool AutoHighlightNow => AutoHighlight || AlwaysHighlight;

    private protected override bool HighlightsAlways => AlwaysHighlight;

    private protected override bool StopsBetweenEnds => !(AutoHighlight || AlwaysHighlight);

    private protected override bool KeepsHighlight => KeepHighlight;

    // Without an automatic highlight, the arrow that opens the list highlights nothing; the next one starts it.
    private protected override int ArrowOpening(bool up) =>
        AutoHighlight || AlwaysHighlight ? (up ? PendChosenLast : PendChosenFirst) : PendNone;

    private protected override void Typed(string text)
    {
        _completion.Value = null;
        base.Typed(text);
    }

    // The keyboard (or the list changing) moved the highlight: the field completes with it. The pointer doesn't.
    private protected override void HighlightChanged(Node node, PointerKind? by)
    {
        if (by is PointerKind.Mouse or PointerKind.Pen or PointerKind.Touch || !Completes)
        {
            return;
        }

        _completion.Value = node.IsAlive && _items.TryGetValue(node, out var item) ? ItemText(item) : null;
    }

    string ItemText(ComboboxItem<T> item) => ItemLabel?.Invoke(item.Value) ?? item.LabelNow;

    internal override void Activate(ComboboxItem<T> item, in ClickEvent click)
    {
        if (IsDisabledNow(item) || IsReadOnly)
        {
            return;
        }

        _completion.Value = null;
        if (!SetText(ItemText(item), ChangeReason.ItemPress, click.Pointer))
        {
            return;
        }

        CloseList(ChangeReason.ItemPress, click.Pointer, item.Node);
    }

    // Closed: a completion shown goes; the text stays as it was.
    private protected override void Closed() => _completion.Value = null;

    // Always highlighted: whenever the open list has none highlighted, the first match.
    void HighlightAlways()
    {
        _ = QueryNow;
        _ = ItemsNow;
        bool mounted = _store.Mounted;
        var highlighted = _nav.Highlighted;
        if (!AlwaysHighlight || !mounted || highlighted.IsAlive)
        {
            return;
        }

        using (UntrackScope())
        {
            var first = _nav.Edge(false);
            if (first.IsAlive)
            {
                _nav.Highlight(first);
            }
        }
    }
}
