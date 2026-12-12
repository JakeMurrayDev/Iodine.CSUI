using System.Globalization;
using System.IO.Compression;
using System.Text;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The text algorithms against the Unicode Consortium's own test files (Unicode 17): every case in
/// LineBreakTest.txt and BidiCharacterTest.txt.
/// </summary>
public class UnicodeConformanceTests
{
    internal static IEnumerable<string> DataLines(string name)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "data", name + ".txt.gz"));
        using var gz = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.UTF8);
        while (reader.ReadLine() is string line)
        {
            int hash = line.IndexOf('#');
            if (hash >= 0)
            {
                line = line[..hash];
            }

            line = line.Trim();
            if (line.Length > 0)
            {
                yield return line;
            }
        }
    }

    [Fact]
    public void Line_breaks_match_every_case_in_LineBreakTest()
    {
        int cases = 0;
        var failures = new List<string>();
        var text = new StringBuilder();
        var expected = new List<(int Index, bool Break)>();
        var breaks = new LineBreakKind[64];
        foreach (var line in DataLines("LineBreakTest"))
        {
            text.Clear();
            expected.Clear();
            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // tokens: mark cp mark cp ... mark; the first mark is sot, the last eot.
            for (int t = 1; t + 1 < tokens.Length; t += 2)
            {
                text.Append(char.ConvertFromUtf32(Convert.ToInt32(tokens[t], 16)));
                if (t + 2 < tokens.Length - 1)
                {
                    expected.Add((text.Length, tokens[t + 1] == "÷"));
                }
            }
            var s = text.ToString();
            if (breaks.Length < s.Length)
            {
                breaks = new LineBreakKind[s.Length * 2];
            }

            LineBreaker.Compute(s, breaks);
            cases++;
            foreach (var (index, brk) in expected)
            {
                if ((breaks[index] != LineBreakKind.None) != brk)
                {
                    failures.Add(line);
                    break;
                }
            }
        }
        (cases > 10_000).Should().BeTrue($"only {cases} cases read");
        (failures.Count == 0).Should().BeTrue($"{failures.Count} of {cases} cases fail, e.g.\n" + string.Join("\n", failures.Take(15)));
    }

    [Fact]
    public void Grapheme_clusters_match_every_case_in_GraphemeBreakTest()
    {
        int cases = 0;
        var failures = new List<string>();
        var text = new StringBuilder();
        var expected = new List<int>();
        foreach (var line in DataLines("GraphemeBreakTest"))
        {
            text.Clear();
            expected.Clear();
            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int t = 1; t + 1 < tokens.Length; t += 2)
            {
                text.Append(char.ConvertFromUtf32(Convert.ToInt32(tokens[t], 16)));
                if (tokens[t + 1] == "÷")
                {
                    expected.Add(text.Length);
                }
            }
            var s = text.ToString();
            var actual = new List<int>();
            for (int i = 0; i < s.Length;)
            {
                i = TextBoundaries.NextGrapheme(s, i);
                actual.Add(i);
            }
            cases++;
            if (!actual.SequenceEqual(expected))
            {
                failures.Add(line);
            }
        }
        (cases > 500).Should().BeTrue($"only {cases} cases read");
        (failures.Count == 0).Should().BeTrue($"{failures.Count} of {cases} cases fail, e.g.\n" + string.Join("\n", failures.Take(15)));
    }

    [Fact]
    public void Bidi_levels_and_order_match_every_case_in_BidiCharacterTest()
    {
        var bidi = new BidiResolver();
        int cases = 0;
        var failures = new List<string>();
        var text = new StringBuilder();
        var starts = new List<int>();
        var levels = new byte[256];
        foreach (var line in DataLines("BidiCharacterTest"))
        {
            var fields = line.Split(';');
            text.Clear();
            starts.Clear();
            foreach (var hex in fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                starts.Add(text.Length);
                text.Append(char.ConvertFromUtf32(Convert.ToInt32(hex, 16)));
            }
            var s = text.ToString();
            var direction = fields[1] switch { "0" => TextDirection.LeftToRight, "1" => TextDirection.RightToLeft, _ => TextDirection.Auto };
            if (levels.Length < s.Length)
            {
                levels = new byte[s.Length * 2];
            }

            byte paragraph = bidi.Resolve(s, direction, levels);
            BidiResolver.ApplyLineRules(s, levels.AsSpan(0, s.Length), paragraph);
            cases++;

            var expectedLevels = fields[3].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool ok = paragraph == int.Parse(fields[2]);
            var kept = new List<int>();
            for (int i = 0; ok && i < expectedLevels.Length; i++)
            {
                if (expectedLevels[i] == "x")
                {
                    continue;
                }

                kept.Add(i);
                ok = levels[starts[i]] == int.Parse(expectedLevels[i]);
            }
            if (ok)
            {
                var keptLevels = kept.Select(i => levels[starts[i]]).ToArray();
                var order = new int[keptLevels.Length];
                BidiResolver.Reorder(keptLevels, order);
                var visual = string.Join(" ", order.Select(o => kept[o]));
                ok = visual == fields[4].Trim();
            }
            if (!ok)
            {
                failures.Add(line + "  got " + paragraph + ": " + string.Join(" ", starts.Select(st => levels[st])));
            }
        }
        (cases > 90_000).Should().BeTrue($"only {cases} cases read");
        (failures.Count == 0).Should().BeTrue($"{failures.Count} of {cases} cases fail, e.g.\n" + string.Join("\n", failures.Take(15)));
    }

    [Fact]
    public void The_plain_text_shortcut_breaks_where_the_rules_do()
    {
        const string alphabet = "aZ09 .,:;";
        var rng = new Random(7);
        var fast = new Iodine.CSUI.Typography.LineBreakKind[16];
        var full = new Iodine.CSUI.Typography.LineBreakKind[16];
        var buffer = new char[12];
        for (int t = 0; t < 200_000; t++)
        {
            int n = rng.Next(1, 12);
            var s = buffer.AsSpan(0, n);
            for (int i = 0; i < n; i++)
            {
                s[i] = alphabet[rng.Next(alphabet.Length)];
            }

            Iodine.CSUI.Typography.LineBreaker.Compute(s, fast);
            Iodine.CSUI.Typography.LineBreaker.ComputeByRules(s, full);
            fast.AsSpan(0, n).SequenceEqual(full.AsSpan(0, n)).Should().BeTrue($"\"{s.ToString()}\"");
        }
    }
}
