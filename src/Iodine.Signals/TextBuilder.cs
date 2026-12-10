using System.Runtime.CompilerServices;

namespace Iodine.Signals;

/// <summary>
/// Writes a text node's characters without making a string. <c>Text(t => t.Append($"Clicks: {n.Value}"))</c>
/// hands one to its function; what is appended goes into a buffer on the node store, which is then
/// compared with the node's text and copied in only if it differs.
/// <para>Values are formatted through <see cref="ISpanFormattable"/>, so numbers, dates and the like
/// never box or allocate. Only those, strings, spans and characters can be appended: anything else
/// needs an explicit <c>ToString()</c>, which makes the allocation visible where it happens.</para>
/// <para>A builder is valid only while the function it was passed to runs.</para>
/// </summary>
public readonly ref struct TextBuilder
{
    internal readonly UiStore Store;

    internal TextBuilder(UiStore store) => Store = store;

    public TextBuilder Append(ReadOnlySpan<char> text) { Store.ScratchAppend(text); return this; }
    public TextBuilder Append(string? text) { Store.ScratchAppend(text); return this; }
    public TextBuilder Append(char c) { Store.ScratchAppend(new ReadOnlySpan<char>(in c)); return this; }

    public TextBuilder Append<T>(T value, string? format = null) where T : ISpanFormattable
    {
        Store.ScratchFormat(value, format);
        return this;
    }

    /// <summary>Append an interpolated string, formatting each hole in place: <c>t.Append($"{n:N0} rows")</c>.</summary>
    public TextBuilder Append([InterpolatedStringHandlerArgument("")] ref TextInterpolationHandler text) => this;
}

/// <summary>
/// The C# interpolated-string handler behind <see cref="TextBuilder.Append(ref TextInterpolationHandler)"/>:
/// the compiler turns <c>$"Clicks: {n}"</c> into calls on this, which write into the builder's buffer.
/// </summary>
[InterpolatedStringHandler]
public ref struct TextInterpolationHandler
{
    readonly UiStore _store;

    public TextInterpolationHandler(int literalLength, int formattedCount, TextBuilder builder)
    {
        _store = builder.Store;
        _store.ScratchReserve(literalLength + formattedCount * 11);
    }

    public void AppendLiteral(string value) => _store.ScratchAppend(value);
    public void AppendFormatted(string? value) => _store.ScratchAppend(value);
    public void AppendFormatted(ReadOnlySpan<char> value) => _store.ScratchAppend(value);
    public void AppendFormatted(char value) => _store.ScratchAppend(new ReadOnlySpan<char>(in value));
    public void AppendFormatted<T>(T value) where T : ISpanFormattable => _store.ScratchFormat(value, null);
    public void AppendFormatted<T>(T value, string? format) where T : ISpanFormattable => _store.ScratchFormat(value, format);
}
