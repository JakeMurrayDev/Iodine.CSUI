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
/// Nothing is remembered as chosen, and closing the list never changes the text.
/// <code>
/// var search = new Autocomplete&lt;string&gt;();
/// Div().Children(
///     search.Input(TextField()),
///     search.Portal(() => search.Positioner(Div()).Child(search.Popup(Div().Child(
///         search.List(Div().Children(Suggestion("Apple"), Suggestion("Apricot"))))))));
/// Node Suggestion(string text) =&gt; search.Item(text).Root(Div().Child(Text(text)));
/// </code>
/// </summary>
/// <remarks>
/// <para>Typing narrows the list and opens it; Up and Down move the highlight, and Enter or a press writes the option's
/// text into the field and closes the list. Escape on the closed field clears it. Pressing the field doesn't open the
/// list (<see cref="ComboboxBase{T}.OpenOnInputClick"/>).</para>
/// <para>In <see cref="AutocompleteMode.Both"/> and <see cref="AutocompleteMode.Inline"/> the field shows the text of the
/// option the keyboard highlights, until the user types on (editing that text) or moves back off the list.</para>
/// </remarks>
/// <typeparam name="T">The type of the options' values.</typeparam>
public sealed class Autocomplete<T> : ComboboxBase<T>
{
    readonly Signal<string?> _completion = Signal<string?>(null);

    /// <summary>Initializes a new instance of the <see cref="Autocomplete{T}"/> class.</summary>
    /// <param name="text">The text it starts with.</param>
    /// <remarks>The autocomplete keeps its text itself.</remarks>
    public Autocomplete(string text = "") : this(Signal(text)) { }

    /// <summary>Initializes a new instance of the <see cref="Autocomplete{T}"/> class.</summary>
    /// <param name="text">The signal holding the text, which the autocomplete reads and sets.</param>
    public Autocomplete(Signal<string> text) : base(text) => Effect(HighlightAlways);

    /// <summary>
    /// Gets or initializes what the list does as the user types: whether it narrows, and whether the field completes with
    /// the highlighted option.
    /// </summary>
    /// <value>The mode. The default is <see cref="AutocompleteMode.List"/>.</value>
    public AutocompleteMode Mode { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the first option is highlighted whenever the list is open with none
    /// highlighted, not only as the user types (<see cref="ComboboxBase{T}.AutoHighlight"/>).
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

    private protected override void Closed() => _completion.Value = null;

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
