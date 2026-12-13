using System.Globalization;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The seeds and lengths of the randomized suites. A run on a developer's machine or in CI uses the same seeds every
/// time. The nightly job sets <c>IODINE_FUZZ_SEED</c> to a new number each night, which moves every suite to seeds no
/// run has tried, <c>IODINE_FUZZ_SCALE</c>, which multiplies how many seeds each suite runs, and
/// <c>IODINE_FUZZ_LENGTH</c>, which multiplies how many steps each walk takes. A failure names its seed in the test's
/// name and in its message; setting <c>IODINE_FUZZ_ONLY</c> to that seed, with the same length, runs that seed alone.
/// </summary>
static class FuzzSeeds
{
    /// <summary>Gets the number added to every seed.</summary>
    public static int Offset { get; } = Read("IODINE_FUZZ_SEED", 0);

    /// <summary>Gets the factor applied to how many seeds run.</summary>
    public static int Scale { get; } = Math.Clamp(Read("IODINE_FUZZ_SCALE", 1), 1, 1000);

    /// <summary>Gets the factor applied to how many steps each walk takes.</summary>
    public static int Length { get; } = Math.Clamp(Read("IODINE_FUZZ_LENGTH", 1), 1, 1000);

    /// <summary>Gets the one seed to run, or zero to run them all.</summary>
    public static int Only { get; } = Read("IODINE_FUZZ_ONLY", 0);

    /// <summary>Gets the seeds of a suite that runs <paramref name="count"/> of them in an ordinary run.</summary>
    public static TheoryData<int> Range(int count)
    {
        var seeds = new TheoryData<int>();
        foreach (int seed in Each(count))
        {
            seeds.Add(seed);
        }

        return seeds;
    }

    /// <summary>Lists the seeds of a suite that runs <paramref name="count"/> of them in an ordinary run.</summary>
    public static IEnumerable<int> Each(int count)
    {
        if (Only != 0)
        {
            yield return Only;
            yield break;
        }

        for (int i = 1; i <= count * Scale; i++)
        {
            yield return Offset + i;
        }
    }

    /// <summary>Gets how many steps a walk of <paramref name="steps"/> takes at this scale.</summary>
    public static int Steps(int steps) => steps * Length;

    static int Read(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;
}
