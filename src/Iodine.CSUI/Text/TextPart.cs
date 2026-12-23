namespace Iodine.CSUI;

/// <summary>Represents one of the parts <see cref="UI.Text(ReadOnlySpan{TextPart})"/> makes text of: a string, a text node with a style of its own, or a drawing.</summary>
/// <remarks>A string and a <see cref="Node"/> convert to it, so code rarely names it.</remarks>
public readonly record struct TextPart
{
    readonly string? _text;
    readonly Node _node;

    /// <summary>Initializes a new instance of the <see cref="TextPart"/> record.</summary>
    /// <param name="text">The text. It looks like the text around it.</param>
    public TextPart(string text) => _text = text ?? throw new ArgumentNullException(nameof(text));

    /// <summary>Initializes a new instance of the <see cref="TextPart"/> record.</summary>
    /// <param name="node">The text node, image, SVG drawing or canvas. It has no parent yet.</param>
    public TextPart(Node node) => _node = node;

    /// <summary>Converts a string to a part that looks like the text around it.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The part.</returns>
    public static implicit operator TextPart(string text) => new(text);

    /// <summary>Converts a text node or a drawing to a part.</summary>
    /// <param name="node">The text node, image, SVG drawing or canvas.</param>
    /// <returns>The part.</returns>
    public static implicit operator TextPart(Node node) => new(node);

    internal Node ToNode(UiStore store) => _text is null ? _node : store.NewText(_text);
}
