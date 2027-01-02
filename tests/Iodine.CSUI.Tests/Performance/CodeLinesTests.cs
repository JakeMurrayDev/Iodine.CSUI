using System.Diagnostics;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Code in colours, as a diff or an editor shows it: 5,000 lines in a list with 40 in view. Each line is one text with its
/// colours, which is held against the way an app had before it: a line of 24 parts, a colour each, most of them empty.
/// </summary>
[Collection(AllocationBudgets.Name)]
public sealed class CodeLinesTests(ITestOutputHelper output)
{
    const int Lines = 5000, InView = 40, MostParts = 24;
    const float Row = 18;

    enum Kind : byte
    {
        Plain,
        Keyword,
        Number,
        Words,
        Note,
    }

    readonly record struct Run(int Start, int Length, Kind Kind);

    sealed record Line(string Text, Run[] Runs);

    static readonly Line[] s_lines = [.. Enumerable.Range(0, Lines).Select(Make)];

    /// <summary>A line of code of 1 to 20 stretches, which are in the order of the text and cover all of it.</summary>
    static Line Make(int line)
    {
        var random = new Random(line);
        var text = new System.Text.StringBuilder(new string(' ', line % 4 * 4));
        var runs = new List<Run>();
        if (text.Length > 0)
        {
            runs.Add(new Run(0, text.Length, Kind.Plain));
        }

        for (int i = random.Next(1, 20); i > 0; i--)
        {
            var kind = (Kind)random.Next(5);
            string word = kind switch
            {
                Kind.Keyword => "return ",
                Kind.Number => $"{random.Next(1000)}",
                Kind.Words => $"\"s{random.Next(100)}\"",
                Kind.Note => "/* so */",
                _ => $"value{random.Next(50)} = ",
            };
            runs.Add(new Run(text.Length, word.Length, kind));
            text.Append(word);
        }

        return new Line(text.ToString(), [.. runs]);
    }

    static Rgba Color(Theme theme, Kind kind) => kind switch
    {
        Kind.Keyword => theme.Accent,
        Kind.Number => theme.Danger,
        Kind.Words => theme.Success,
        Kind.Note => theme.TextMuted,
        _ => theme.Text,
    };

    static Node Colored(VirtualRow<Line> row) => Text(t =>
    {
        var (line, theme) = (row.Item, Themes.Current);
        foreach (var run in line.Runs)
        {
            t.Append(line.Text.AsSpan(run.Start, run.Length), Color(theme, run.Kind));
        }
    });

    static Node InParts(VirtualRow<Line> row)
    {
        var parts = new TextPart[MostParts];
        for (int i = 0; i < parts.Length; i++)
        {
            int at = i;
            parts[i] = Text(t =>
            {
                var line = row.Item;
                t.Append(at < line.Runs.Length ? line.Text.AsSpan(line.Runs[at].Start, line.Runs[at].Length) : default);
            }).TextColor(t => Color(t, at < row.Item.Runs.Length ? row.Item.Runs[at].Kind : Kind.Plain));
        }

        return Text(parts);
    }

    static TestWindow Open(Func<VirtualRow<Line>, Node> text, out Node view, TextSystem? shaped = null)
    {
        VirtualList<Line> list = null!;
        var w = new TestWindow(() => Div().SizeFull().FixedTextSize().FontMono().TextSize(12).Child(
            (list = VirtualList(static () => s_lines, Row, row => Div().H(Row).FlexRow().ItemsCenter().MinW(Length.Characters(200)).Child(
                text(row).H(Row).NoWrap().Flex1()))).W(900).H(Row * InView)), new Size(900, Row * InView), text: shaped);
        w.Draw();
        view = list.Node;
        return w;
    }

    static void Scroll(Node view, int step) => view.ScrollOffset = new Point(0, step * 7 % (Lines - InView) * Row);

    [Fact]
    public void Scrolling_lines_with_colors_allocates_nothing() => TestWindow.Run(() =>
    {
        using var w = Open(Colored, out var view);
        w.CheckAllocations(i => Scroll(view, i), steps: 600);
        w.CheckAllocations(i => view.ScrollOffset = new Point(0, i % 3000 * 7), steps: 600);
    });

    [Fact]
    public void A_new_theme_on_lines_with_colors_allocates_nothing_and_shapes_nothing() => TestWindow.Run(() =>
    {
        Themes.Mode = ThemeMode.Light;
        using var w = Open(Colored, out _);
        w.CheckAllocations(static i => Themes.Mode = i % 2 == 0 ? ThemeMode.Dark : ThemeMode.Light, steps: 100);
        var shaped = w.Window.Host.Text.Shaper.CacheStats;
        Themes.Mode = Themes.Mode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
        w.Draw();
        w.Window.Host.Text.Shaper.CacheStats.Should().Be(shaped);
        Themes.Mode = ThemeMode.System;
    });

    [Fact]
    public void A_line_with_colors_draws_what_its_parts_did() => TestWindow.Run(() =>
    {
        using var one = Open(Colored, out var view);
        using var other = Open(InParts, out var partsView);
        for (int step = 0; step < 40; step++)
        {
            Scroll(view, step * 37);
            Scroll(partsView, step * 37);
            Glyphs(one).Should().Equal(Glyphs(other));
        }

        static IEnumerable<(Bounds, Rgba, uint)> Glyphs(TestWindow w)
        {
            w.Draw();
            var scene = w.Window.Scene;
            return scene.SortedSprites.Take(scene.SpriteCount).Select(static s => (s.Bounds, s.Color, s.UvSize)).OrderBy(static s => s.Bounds.Y).ThenBy(static s => s.Bounds.X);
        }
    });

    /// <summary>
    /// What one window of each costs beside one of plain text, which the test's output holds: nodes, managed bytes to build
    /// and draw it once the code is warm, what the characters and colours take, and the median frame that shows other lines.
    /// Most of the bytes are the scene's glyphs, which all three have. Times are only printed.
    /// </summary>
    [Fact]
    public void A_line_with_colors_takes_a_fraction_of_the_nodes_and_bytes_its_parts_did() => TestWindow.Run(() =>
    {
        var plain = Cost("one text of one colour", static row => Text(t => t.Append(row.Item.Text)));
        var colored = Cost("one text", Colored);
        var parts = Cost($"{MostParts} parts", InParts);
        (parts.Nodes - colored.Nodes).Should().BeGreaterThanOrEqualTo(MostParts * InView);
        colored.Nodes.Should().Be(plain.Nodes);
        (colored.Built - plain.Built).Should().BeLessThan((parts.Built - plain.Built) / 20);
        colored.Frame.Should().Be(0);
        parts.Frame.Should().Be(0);
    });

    (int Nodes, long Built, long Frame) Cost(string name, Func<VirtualRow<Line>, Node> text)
    {
        using var system = TextSystem.CreateDefault();
        for (int i = 0; i < 40; i++)
        {
            Open(text, out _, system).Dispose();
        }

        long start = GC.GetAllocatedBytesForCurrentThread();
        using var w = Open(text, out var view, system);
        long built = GC.GetAllocatedBytesForCurrentThread() - start;
        int nodes = UiStore.Current.LiveCounts.Nodes;
        var arena = UiStore.Current.Arena;
        var (blocks, chars) = (arena.LiveRuns, arena.LiveSlots * sizeof(char));
        int step = Allocation.WarmUp(i => { Scroll(view, i); w.Window.Draw(); }, 600);
        long frame = Allocation.Measure(i => { Scroll(view, i); w.Window.Draw(); }, step, 300);
        var times = new double[301];
        for (int i = 0; i < times.Length; i++)
        {
            long from = Stopwatch.GetTimestamp();
            Scroll(view, step + i);
            w.Window.Draw();
            times[i] = Stopwatch.GetElapsedTime(from).TotalMicroseconds;
        }

        Array.Sort(times);
        output.WriteLine(FormattableString.Invariant(
            $"{name}: {nodes:N0} nodes, {built:N0} B to build, {blocks:N0} blocks of {chars:N0} B of characters and colours, {frame / 300.0:N0} B and {times[times.Length / 2]:N1} µs a frame that shows other lines"));
        return (nodes, built, frame);
    }
}
