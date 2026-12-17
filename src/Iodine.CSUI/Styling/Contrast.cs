namespace Iodine.CSUI;

/// <summary>How well colours stand out from each other, as WCAG 2 measures it, and moving one until it stands out enough.</summary>
internal static class Contrast
{
    /// <summary>What WCAG asks of text (AA), of text for people who see less (AAA), and of what isn't text.</summary>
    public const double Reads = 4.5, ReadsWell = 7, Shows = 3;

    /// <summary>The contrast between two opaque colours: 1 for the same colour, up to 21 for black on white.</summary>
    public static double Between(Rgba a, Rgba b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>The least contrast a colour has with any of several it may lie on.</summary>
    public static double Least(Rgba color, ReadOnlySpan<Rgba> under)
    {
        double least = double.PositiveInfinity;
        foreach (var u in under)
        {
            least = Math.Min(least, Between(color, u));
        }

        return least;
    }

    public static double Luminance(Rgba c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);

    static double Linear(float v) => v <= 0.04045f ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    /// <summary><paramref name="top"/> as it shows over an opaque colour.</summary>
    public static Rgba Over(Rgba top, Rgba under) => top.A >= 1 ? top : Mix(under, top with { A = 1 }, top.A);

    /// <summary>Part of the way from one opaque colour to another.</summary>
    public static Rgba Mix(Rgba from, Rgba to, float part) =>
        new(from.R + (to.R - from.R) * part, from.G + (to.G - from.G) * part, from.B + (to.B - from.B) * part, 1);

    /// <summary>The first of several colours that reads on all of <paramref name="under"/>, or the one that reads best there.</summary>
    public static Rgba Pick(ReadOnlySpan<Rgba> colors, ReadOnlySpan<Rgba> under)
    {
        var best = colors[0];
        foreach (var c in colors)
        {
            if (Least(c, under) >= Reads)
            {
                return c;
            }

            if (Least(c, under) > Least(best, under))
            {
                best = c;
            }
        }

        return best;
    }

    /// <summary>How far, from 0 to 1, to go before <paramref name="enough"/> holds, if going further only helps; 1 if it never does.</summary>
    public static float Reach(Func<float, bool> enough)
    {
        if (enough(0))
        {
            return 0;
        }

        float lo = 0, hi = 1;
        for (int i = 0; i < 12; i++)
        {
            float mid = (lo + hi) / 2;
            if (enough(mid))
            {
                hi = mid;
            }
            else
            {
                lo = mid;
            }
        }

        return hi;
    }
}
