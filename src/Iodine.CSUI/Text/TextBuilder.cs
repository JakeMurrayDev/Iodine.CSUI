using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Writes a text node's characters without making a string.</summary>
/// <remarks>
/// <para><c>Text(t => t.Append($"Clicks: {n.Value}"))</c> hands one to its function; what is appended goes into a
/// buffer on the node store, which is then compared with the node's text and copied in only if it differs.</para>
/// <para>Values are formatted through <see cref="ISpanFormattable"/>, so numbers, dates and the like never box or
/// allocate. Only those, strings, spans and characters can be appended: anything else needs an explicit
/// <c>ToString()</c>, which makes the allocation visible where it happens.</para>
/// <para>A builder is valid only while the function it was passed to runs.</para>
/// </remarks>
public readonly ref struct TextBuilder
{
    internal readonly UiStore Store;

    internal TextBuilder(UiStore store) => Store = store;

    /// <summary>Appends the characters of <paramref name="text"/>.</summary>
    /// <param name="text">The characters to append.</param>
    /// <returns>The builder, to append more.</returns>
    public TextBuilder Append(scoped ReadOnlySpan<char> text) { Store.ScratchAppend(text); return this; }

    /// <summary>Appends <paramref name="text"/>.</summary>
    /// <param name="text">The text to append; <see langword="null"/> appends nothing.</param>
    /// <returns>The builder, to append more.</returns>
    public TextBuilder Append(string? text) { Store.ScratchAppend(text); return this; }

    /// <summary>Appends the character <paramref name="c"/>.</summary>
    /// <param name="c">The character to append.</param>
    /// <returns>The builder, to append more.</returns>
    public TextBuilder Append(char c) { Store.ScratchAppend(new ReadOnlySpan<char>(in c)); return this; }

    /// <summary>Appends <paramref name="value"/>, formatted in place.</summary>
    /// <typeparam name="T">The type of the value, which formats itself into a span.</typeparam>
    /// <param name="value">The value to append.</param>
    /// <param name="format">The format string, or <see langword="null"/> for the value's default.</param>
    /// <returns>The builder, to append more.</returns>
    public TextBuilder Append<T>(T value, string? format = null) where T : ISpanFormattable
    {
        Store.ScratchFormat(value, format);
        return this;
    }

    /// <summary>
    /// Appends an interpolated string, formatting each hole in place: <c>t.Append($"{n:N0} rows")</c>.
    /// </summary>
    /// <param name="text">The interpolated string, which writes into the builder's buffer as it is built.</param>
    /// <returns>The builder, to append more.</returns>
    public TextBuilder Append([InterpolatedStringHandlerArgument("")] scoped ref TextInterpolationHandler text) => this;
}

/// <summary>
/// Represents the C# interpolated-string handler behind <see cref="TextBuilder.Append(ref TextInterpolationHandler)"/>.
/// </summary>
/// <remarks>
/// The compiler turns <c>$"Clicks: {n}"</c> into calls on this, which write into the builder's buffer.
/// </remarks>
[InterpolatedStringHandler]
public ref struct TextInterpolationHandler
{
    readonly UiStore _store;

    /// <summary>Initializes a new instance of the <see cref="TextInterpolationHandler"/> structure.</summary>
    /// <param name="literalLength">The number of literal characters in the interpolated string.</param>
    /// <param name="formattedCount">The number of holes in the interpolated string.</param>
    /// <param name="builder">The builder to write into.</param>
    public TextInterpolationHandler(int literalLength, int formattedCount, TextBuilder builder)
    {
        _store = builder.Store;
        _store.ScratchReserve(literalLength + formattedCount * 11);
    }

    /// <summary>Appends a literal part of the interpolated string.</summary>
    /// <param name="value">The literal text.</param>
    public void AppendLiteral(string value) => _store.ScratchAppend(value);

    /// <summary>Appends a hole holding a string.</summary>
    /// <param name="value">The string; <see langword="null"/> appends nothing.</param>
    public void AppendFormatted(string? value) => _store.ScratchAppend(value);

    /// <summary>Appends a hole holding a span of characters.</summary>
    /// <param name="value">The characters.</param>
    public void AppendFormatted(scoped ReadOnlySpan<char> value) => _store.ScratchAppend(value);

    /// <summary>Appends a hole holding a character.</summary>
    /// <param name="value">The character.</param>
    public void AppendFormatted(char value) => _store.ScratchAppend(new ReadOnlySpan<char>(in value));

    /// <summary>Appends a hole holding a value, formatted in place.</summary>
    /// <typeparam name="T">The type of the value, which formats itself into a span.</typeparam>
    /// <param name="value">The value.</param>
    public void AppendFormatted<T>(T value) where T : ISpanFormattable => _store.ScratchFormat(value, null);

    /// <summary>Appends a hole holding a value with a format string, formatted in place.</summary>
    /// <typeparam name="T">The type of the value, which formats itself into a span.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="format">The format string, or <see langword="null"/> for the value's default.</param>
    public void AppendFormatted<T>(T value, string? format) where T : ISpanFormattable => _store.ScratchFormat(value, format);
}
