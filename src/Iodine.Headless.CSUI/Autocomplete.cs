using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies what an <see cref="Autocomplete{T}"/> does with its list as the user types and moves the highlight.</summary>
public enum AutocompleteMode : byte
{
    /// <summary>Specifies that the list narrows to the options matching the text. It is the default.</summary>
    List,

    /// <summary>Specifies that the list narrows, and the field shows the option the keyboard highlights, completing what was typed.</summary>
    Both,

    /// <summary>Specifies that the list shows every option, and the field shows the option the keyboard highlights.</summary>
    Inline,

    /// <summary>Specifies that the list shows every option, and the field shows only what was typed.</summary>
    None,
}

/// <summary>
/// A text field with suggestions: the text is the value, whatever it is, and the list below offers options that fill it.
/// Nothing is remembered as chosen, and closing the list never changes the text. The options come from data, by key.
/// <code>
/// var words = new ListCollection&lt;string, string&gt;(() =&gt; all.Value, w =&gt; w, w =&gt; w);
/// var search = new Autocomplete&lt;string&gt;(words);
/// Div().Children(
///     search.Input(TextField()),
///     search.Popover(() =&gt; Div().For(() =&gt; words.Items, w =&gt; search.Item(Div().Child(Text(w)), w))));
/// </code>
/// </summary>
/// <remarks>
/// <para>Typing narrows the list and opens it; Up and Down move the highlight, and Enter or a press writes the option's
/// text into the field and closes the list. Escape on the closed field clears it, outside a popup or dialog that Escape
/// closes. Pressing the field doesn't open the list (<see cref="ComboboxBase{TKey}.OpenOnInputClick"/>).</para>
/// <para>In <see cref="AutocompleteMode.Both"/> and <see cref="AutocompleteMode.Inline"/> the field shows the text of the
/// option the keyboard highlights, until the user types on (editing that text) or moves back off the list.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the options' keys.</typeparam>
public sealed class Autocomplete<TKey> : ComboboxBase<TKey>
    where TKey : notnull
{
    readonly Signal<string?> _completion = Signal<string?>(null);

    /// <summary>Initializes a new instance of the <see cref="Autocomplete{TKey}"/> class.</summary>
    /// <param name="items">The options: their keys, their text (what typing matches and fills the field) and which are
    /// disabled.</param>
    /// <param name="text">The text it starts with.</param>
    /// <remarks>The autocomplete keeps its text itself.</remarks>
    public Autocomplete(IKeyedCollection<TKey> items, string text = "") : this(items, Signal(text)) { }

    /// <summary>Initializes a new instance of the <see cref="Autocomplete{TKey}"/> class.</summary>
    /// <param name="items">The options.</param>
    /// <param name="text">The signal holding the text, which the autocomplete reads and sets.</param>
    public Autocomplete(IKeyedCollection<TKey> items, Signal<string> text)
        : base(items, new SelectionModel<TKey>(SelectionMode.None), text) => _more = new LateStart(() => Effect(HighlightAlways));

    /// <summary>
    /// Gets or initializes what the list does as the user types: whether it narrows, and whether the field completes with
    /// the highlighted option.
    /// </summary>
    /// <value>The mode. The default is <see cref="AutocompleteMode.List"/>.</value>
    public AutocompleteMode Mode { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the first option is highlighted whenever the list is open with none
    /// highlighted, not only as the user types (<see cref="ComboboxBase{TKey}.AutoHighlight"/>).
    /// </summary>
    /// <value><see langword="true"/> if the first option is always highlighted; otherwise, <see langword="false"/>.</value>
    /// <remarks>Enter then always fills the first match.</remarks>
    public bool AlwaysHighlight { get; init; }

    /// <summary>Gets or initializes a value indicating whether the highlight stays as the pointer leaves the list.</summary>
    /// <value>
    /// <see langword="true"/> if the highlight stays; otherwise, <see langword="false"/>, and it clears. The default is
    /// <see langword="false"/>.
    /// </value>
    public bool KeepHighlight { get; init; }

    /// <inheritdoc />
    /// <remarks>Off by default for an autocomplete: typing and the arrow keys open the list.</remarks>
    public override bool OpenOnInputClick { get; init; }

    /// <summary>Gets the text, which is the value: what was typed or filled in, not an option the keyboard is completing with.</summary>
    /// <value>The text, read as a signal.</value>
    public string Value => _text.Value;

    /// <summary>Gets what the field shows: the text, or the option the keyboard highlighted, completing it.</summary>
    /// <value>The text shown, read as a signal.</value>
    public string Shown => Displayed();

    bool Completes => Mode is AutocompleteMode.Both or AutocompleteMode.Inline && !IsReadOnly;

    private protected override bool FiltersNow => Filters && Mode is AutocompleteMode.List or AutocompleteMode.Both;

    private protected override string Displayed() => _completion.Value is { } c && Completes ? c : _text.Value;

    private protected override bool AutoHighlightNow => AutoHighlight || AlwaysHighlight;

    private protected override bool HighlightsAlways => AlwaysHighlight;

    private protected override bool StopsBetweenEnds => !(AutoHighlight || AlwaysHighlight);

    private protected override bool KeepsHighlight => KeepHighlight;

    private protected override int ArrowOpening(bool up) =>
        AutoHighlight || AlwaysHighlight ? (up ? PendChosenLast : PendChosenFirst) : PendNone;

    private protected override void Typed(string text)
    {
        _completion.Value = null;
        base.Typed(text);
    }

    private protected override void HighlightChanged(PointerKind? by)
    {
        if (by is PointerKind.Mouse or PointerKind.Pen or PointerKind.Touch || !Completes)
        {
            return;
        }

        using (UntrackScope())
        {
            _completion.Value = _list.FocusedIndex >= 0 && _list.TryGetFocused(out var key) ? TextOf(key) : null;
        }
    }

    private protected override void Activate(TKey key, ChangeDetails d)
    {
        if (IsReadOnly)
        {
            return;
        }

        _completion.Value = null;
        if (!SetText(TextOf(key), ChangeReason.ItemPress, d.Pointer))
        {
            return;
        }

        CloseList(ChangeReason.ItemPress, d.Pointer, d.Trigger);
    }

    private protected override void Closed() => _completion.Value = null;

    void HighlightAlways()
    {
        if (!_store.Mounted)
        {
            return;
        }

        _ = QueryNow;
        bool highlighted = _list.FocusedIndex >= 0;
        if (!AlwaysHighlight || highlighted)
        {
            return;
        }

        using (UntrackScope())
        {
            HighlightIndex(Edge(last: false), null, reveal: false);
        }
    }
}
