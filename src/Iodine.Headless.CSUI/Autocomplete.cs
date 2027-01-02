using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies what an <see cref="Autocomplete{T}"/> does with its list as the user types and moves the highlight.</summary>
public enum AutocompleteMode : byte
{
    /// <summary>Specifies that the list narrows to the options matching the text. It is the default.</summary>
    List,

    /// <summary>Specifies that the list narrows, and the field completes: typing adds the rest of the first option that starts with the text, and the arrows show the option they highlight.</summary>
    Both,

    /// <summary>Specifies that the list shows every option, and the field completes, as in <see cref="Both"/>.</summary>
    Inline,

    /// <summary>Specifies that the list shows every option, and the field shows only what was typed.</summary>
    None,
}

/// <summary>
/// A text field with suggestions: the text is the value, whatever it is, and the list below offers options that fill it.
/// Nothing is remembered as chosen, and closing the list keeps the text. The options come from data, by key.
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
/// <para>In <see cref="AutocompleteMode.Both"/> and <see cref="AutocompleteMode.Inline"/> the field completes. What is typed
/// at the end of the text becomes the first enabled option that starts with it, whatever its case and accents, in the option's
/// own spelling; an option typed in full comes before a longer one. The part that was added is selected, so typing on replaces it
/// and Backspace takes it off, and the option is highlighted in the list. Enter closes the list and goes on to the nodes around the
/// field, as the text is the value already. Nothing is completed as text is erased, pasted,
/// composed by an input method or typed before the end.</para>
/// <para>In those modes the field also shows the option the arrows highlight, until the user types on (editing that text) or
/// moves back off the list. Leaving the field keeps what it shows, and Escape goes back to the text from before the arrows.</para>
/// </remarks>
/// <typeparam name="TKey">The type of the options' keys.</typeparam>
public sealed class Autocomplete<TKey> : ComboboxBase<TKey>
    where TKey : notnull
{
    readonly Signal<string?> _completion = Signal<string?>(null);
    readonly Signal<string?> _typedPart = Signal<string?>(null);
    string? _whole, _completed;
    /// <summary>The option the field was completed with. Its key, as its index may be another's once the items follow the text.</summary>
    TKey _wholeKey = default!;
    bool _hasWhole;
    int _typedLength;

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

    /// <summary>Gets the text, which is the value: what was typed, with what completed it, or filled in, but not an option the arrows only highlight.</summary>
    /// <value>The text, read as a signal.</value>
    public string Value => _text.Value;

    /// <summary>Gets what the field shows: the text, or the option the arrows highlighted.</summary>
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

    private protected override void InputMade()
    {
        if (Mode is AutocompleteMode.Both or AutocompleteMode.Inline)
        {
            _input.Completes(Complete);
        }
    }

    /// <summary>The first option that starts with what is typed, or the one that is just that.</summary>
    string? Complete(ReadOnlySpan<char> typed)
    {
        (_whole, _hasWhole) = (null, false);
        if (IsReadOnly || typed.Trim().IsEmpty)
        {
            return null;
        }

        for (int i = 0, n = Items.Count; i < n; i++)
        {
            if (Items.TextAt(i) is not { } text || text.Length < typed.Length || (_whole is not null && text.Length > typed.Length)
                || !Starts(text, typed) || Items.IsDisabled(i))
            {
                continue;
            }

            (_whole, _wholeKey, _hasWhole) = (text, Items.KeyAt(i), true);
            if (text.Length == typed.Length)
            {
                break;
            }
        }

        _typedLength = typed.Length;
        return _whole;
    }

    /// <summary>
    /// Whether an option starts with what was typed, character by character: the same one, or a letter that differs in case, accents or
    /// width. Spaces and punctuation, which a search passes over, count here, as the option's are put in place of what was typed.
    /// </summary>
    bool Starts(ReadOnlySpan<char> text, ReadOnlySpan<char> typed)
    {
        for (int i = 0; i < typed.Length; i++)
        {
            if (text[i] != typed[i] && !Alike(text.Slice(i, 1), typed.Slice(i, 1)))
            {
                return false;
            }
        }

        return true;
    }

    bool Alike(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        Span<char> first = stackalloc char[TextFilter.MaxFoldedLength(1)], second = stackalloc char[TextFilter.MaxFoldedLength(1)];
        int n = Matcher.Fold(a, first);
        return n > 0 && first[..n].SequenceEqual(second[..Matcher.Fold(b, second)]);
    }

    private protected override string? Completed(ReadOnlySpan<char> text)
    {
        var whole = _whole;
        _whole = null;
        if (whole is not null && text.SequenceEqual(whole))
        {
            _typedPart.Value = FiltersNow ? text[.._typedLength].ToString() : null;
            return _completed = whole;
        }

        _hasWhole = false;
        _completed = null;
        _typedPart.Value = null;
        return null;
    }

    private protected override bool Holds(TKey key)
    {
        if (_completed is null || _completion.Peek() is not null || !string.Equals(_completed, _text.Peek(), StringComparison.Ordinal)
            || !string.Equals(_completed, TextOf(key), StringComparison.Ordinal))
        {
            return false;
        }

        CaretToEnd();
        return true;
    }

    /// <summary>Nothing is selected any more, so typing adds to the text.</summary>
    void CaretToEnd()
    {
        if (_input.IsAlive && _input.Selection is var (anchor, caret) && anchor != caret)
        {
            _input.Select(int.MaxValue, int.MaxValue);
        }
    }

    private protected override string Narrows()
    {
        string text = base.Narrows();
        return _typedPart.Value is { } typed && string.Equals(text, _completed, StringComparison.Ordinal) ? typed : text;
    }

    private protected override int HighlightOnTyping(bool blank) =>
        _hasWhole ? _filtered.IndexOf(_wholeKey) : base.HighlightOnTyping(blank);

    private protected override void Typed(string text)
    {
        _completion.Value = null;
        base.Typed(text);
        _hasWhole = false;
    }

    private protected override void HighlightChanged(PointerKind? by)
    {
        if (by is PointerKind.Mouse or PointerKind.Pen or PointerKind.Touch || !Completes)
        {
            return;
        }

        using (UntrackScope())
        {
            _completion.Value = by == PointerKind.Keyboard && _list.FocusedIndex >= 0 && _list.TryGetFocused(out var key) ? TextOf(key) : null;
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

        CaretToEnd();
        CloseList(ChangeReason.ItemPress, d.Pointer, d.Trigger);
    }

    private protected override void ClearChoice(ChangeReason reason, PointerKind? by) => _completion.Value = null;

    private protected override void Closing(ChangeReason reason)
    {
        if (reason != ChangeReason.EscapeKey && Completes && _completion.Peek() is { } shown)
        {
            SetText(shown, reason);
        }
    }

    private protected override void Closed()
    {
        _completion.Value = null;
        _typedPart.Value = null;
        _completed = null;
    }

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
