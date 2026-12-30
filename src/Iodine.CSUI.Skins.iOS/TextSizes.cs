using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>
/// UIKit's text styles at each of iOS's twelve text sizes. No rule gives them: a caption grows from 11 points to 40 where a
/// large title goes from 31 to 60. The framework has the person's choice as a factor, which is the body text's size
/// divided by 17, so that finds the column. Between two of iOS's sizes, as on Windows, the size is between theirs.
/// </summary>
internal static class TextSizes
{
    const int Sizes = 12, Usual = 3;

    static ReadOnlySpan<byte> Points =>
    [
        31, 32, 33, 34, 36, 38, 40, 44, 48, 52, 56, 60,
        25, 26, 27, 28, 30, 32, 34, 38, 43, 48, 53, 58,
        19, 20, 21, 22, 24, 26, 28, 34, 39, 44, 50, 56,
        17, 18, 19, 20, 22, 24, 26, 31, 37, 43, 49, 55,
        14, 15, 16, 17, 19, 21, 23, 28, 33, 40, 47, 53,
        14, 15, 16, 17, 19, 21, 23, 28, 33, 40, 47, 53,
        13, 14, 15, 16, 18, 20, 22, 26, 32, 38, 44, 51,
        12, 13, 14, 15, 17, 19, 21, 25, 30, 36, 42, 49,
        12, 12, 12, 13, 15, 17, 19, 23, 27, 33, 38, 44,
        11, 11, 11, 12, 14, 16, 18, 22, 26, 32, 37, 43,
        11, 11, 11, 11, 13, 15, 17, 20, 24, 29, 34, 40,
    ];

    /// <summary>From one line to the next, in points.</summary>
    static ReadOnlySpan<byte> Lines =>
    [
        38, 39, 40, 41, 43, 46, 48, 52, 57, 61, 66, 70,
        31, 32, 33, 34, 36, 38, 41, 46, 51, 57, 61, 68,
        24, 25, 26, 28, 30, 32, 34, 41, 47, 52, 59, 66,
        22, 23, 24, 25, 28, 30, 32, 38, 44, 51, 58, 65,
        19, 20, 21, 22, 24, 26, 29, 34, 40, 48, 51, 62,
        19, 20, 21, 22, 24, 26, 29, 34, 40, 48, 56, 62,
        18, 19, 20, 21, 23, 25, 28, 32, 39, 46, 52, 60,
        16, 18, 19, 20, 22, 24, 26, 31, 36, 43, 50, 58,
        16, 16, 16, 18, 20, 22, 24, 29, 33, 40, 46, 52,
        13, 13, 13, 16, 19, 21, 23, 27, 32, 39, 44, 51,
        13, 13, 13, 13, 18, 20, 22, 25, 29, 35, 41, 48,
    ];

    /// <summary>What San Francisco adds after a letter at each size from 8 points, in thousandths of a point.</summary>
    static ReadOnlySpan<short> Spaces =>
    [
        203, 167, 117, 64, 0, -76, -150, -234, -312, -432, -440, -445, -447, -355, -262, -103, 70, 134, 216, 290, 383, 382, 396, 394, 406,
        387, 382, 376, 369, 361, 371, 362, 371, 360, 369, 357, 365, 352, 359, 344, 352, 335, 342, 324, 330, 310, 316, 295, 301, 278, 283, 259, 264,
    ];

    /// <summary>Whether text is at one of the five sizes above the ordinary ones, where UIKit gives it more of the screen.</summary>
    public static bool Huge(float scale) => scale > 25 / 17f;

    /// <summary>The style's size at a text scale, in points.</summary>
    public static float Of(IosTextStyle style, float scale) => At(Points, style, scale);

    /// <summary>From one line of the style to the next at a text scale, in points.</summary>
    public static float Leading(IosTextStyle style, float scale) => At(Lines, style, scale);

    /// <summary>The height of a single line of the style at a text scale, in points, as a label of UIKit's is high: in whole pixels of an iPhone.</summary>
    public static float Height(IosTextStyle style, float scale) => MathF.Ceiling(Of(style, scale) * 1.193359375f * 3 - 0.01f) / 3;

    /// <summary>What to add after each letter of a size, as a share of it. The framework doesn't read the font's own table of it.</summary>
    public static float Tracking(float size)
    {
        if (!s_apple)
        {
            return 0;
        }

        float at = Math.Clamp(size - 8, 0, Spaces.Length - 1);
        int i = Math.Min((int)at, Spaces.Length - 2);
        return float.Lerp(Spaces[i], Spaces[i + 1], at - i) / 1000 / size;
    }

    /// <summary>Whether the system's font is San Francisco, whose letters these spaces are for.</summary>
    static readonly bool s_apple = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS();

    static float At(ReadOnlySpan<byte> table, IosTextStyle style, float scale)
    {
        var sizes = table.Slice((int)style * Sizes, Sizes);
        if (scale == 1)
        {
            return sizes[Usual];
        }

        var body = Points.Slice((int)IosTextStyle.Body * Sizes, Sizes);
        float asked = scale * body[Usual];
        if (asked <= body[0])
        {
            return sizes[0] * asked / body[0];
        }

        for (int i = 1; i < Sizes; i++)
        {
            if (asked <= body[i])
            {
                return float.Lerp(sizes[i - 1], sizes[i], (asked - body[i - 1]) / (body[i] - body[i - 1]));
            }
        }

        return sizes[Sizes - 1] * asked / body[Sizes - 1];
    }
}
