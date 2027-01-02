using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>How wide a character is in a font and a size is remembered for as many of them as a window uses, whichever they are.</summary>
public class CharacterWidthTests
{
    static TextStyle Mono(float size) => TextStyle.Default with { Family = FontFamily.Monospace, FontSize = size };

    public static TheoryData<float, float> Pairs => new() { { 12, 16 }, { 10, 14 }, { 14, 20 }, { 12, 13 }, { 11, 22 }, { 12, 24 }, { 16, 32 } };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Rows_in_two_sizes_shape_nothing_once_both_were_measured(float one, float other) => TestWindow.Run(() =>
    {
        var tall = Signal(10f);
        using var w = new TestWindow(() => Div().SizeFull().FontMono().FlexCol().Children(
            [.. Enumerable.Range(0, 40).Select(i => Div().H(() => tall.Value).TextSize(i % 2 == 0 ? one : other).W(Length.Characters(30)))]));
        var shaper = w.Window.Text.Shaper;
        var before = shaper.CacheStats;
        for (int i = 1; i <= 8; i++)
        {
            tall.Value = 10 + i;
            w.Draw();
        }

        shaper.CacheStats.Should().Be(before);
    });

    [Fact]
    public void As_many_fonts_as_are_remembered_shape_nothing_in_any_order_and_one_more_is_still_right() => TestWindow.Run(() =>
    {
        using var text = TextSystem.CreateDefault();
        TextStyle[] styles = [.. Enumerable.Range(0, TextSystem.CharacterSlots).Select(static i => (i % 4) switch
        {
            0 => Mono(8 + i),
            1 => Mono(8 + i) with { Weight = FontWeight.Bold },
            2 => Mono(8 + i) with { LetterSpacing = 0.1f },
            _ => TextStyle.Default with { FontSize = 8 + i },
        })];
        float[] widths = [.. styles.Select(s => text.CharacterWidth(s))];
        var before = text.Shaper.CacheStats;
        for (int i = 0; i < 500; i++)
        {
            int at = i * 7 % styles.Length;
            text.CharacterWidth(styles[at]).Should().Be(widths[at]);
        }

        text.Shaper.CacheStats.Should().Be(before);
        for (int i = 0; i < 100; i++)
        {
            var style = Mono(30 + i);
            text.CharacterWidth(style).Should().Be(text.Shaper.Shape("0", style.Font, style.ShownSize).Width);
            text.CharacterWidth(styles[i % styles.Length]).Should().Be(widths[i % styles.Length]);
        }
    });
}
