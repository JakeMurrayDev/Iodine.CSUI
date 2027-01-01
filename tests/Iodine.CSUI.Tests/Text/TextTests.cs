using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Text kept in the store's arena, written by a <see cref="TextBuilder"/>, and the arena itself.</summary>
public class TextTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());

    [Fact]
    public void Arena_sizes_runs_two_classes_per_power_of_two_from_four()
    {
        static int Cap(int length) => TextArena.CapacityOf(TextArena.ClassFor(length));
        Cap(0).Should().Be(4);
        Cap(4).Should().Be(4);
        Cap(5).Should().Be(6);
        Cap(6).Should().Be(6);
        Cap(7).Should().Be(8);
        Cap(9).Should().Be(12);
        Cap(13).Should().Be(16);
        Cap(700).Should().Be(768);
        Cap(1000).Should().Be(1024);
        for (int n = 5; n <= 5000; n++)
        {
            (Cap(n) >= n && 3 * (Cap(n) - n) < Cap(n)).Should().BeTrue($"length {n}: {Cap(n)}");
        }
    }

    /// <summary>A helper formats on the stack and hands the builder back, as the builder's own methods do. That it compiles is most of the test.</summary>
    static TextBuilder Dashed(TextBuilder text, int value)
    {
        Span<char> digits = stackalloc char[16];
        value.TryFormat(digits, out int length, default, System.Globalization.CultureInfo.InvariantCulture);
        return text.Append(digits[..length]).Append($"-{digits[..length]}");
    }

    [Fact]
    public void A_helper_can_write_what_it_formatted_on_the_stack_and_return_the_builder() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(static () => Div().Child(Div().Role(Role.Button).Child(Text(static t => Dashed(t, 42).Append("!")))));
        w.Get(Role.Button).Name.Should().Be("42-42!");
    });

    [Fact]
    public void Arena_hands_a_freed_run_to_the_next_text_of_its_size()
    {
        var arena = new TextArena(64);
        int a = arena.Alloc(6, out int ca);
        int b = arena.Alloc(6, out _);
        int big = arena.Alloc(20, out int cbig);
        arena.Free(a, ca);
        arena.Alloc(5, out _).Should().Be(a);
        arena.Free(big, cbig);
        arena.Alloc(6, out _).Should().NotBe(big);
        arena.Alloc(17, out _).Should().Be(big);
        arena.LiveRuns.Should().Be(4);
        b.Should().NotBe(a);
    }

    [Fact]
    public void Memory_that_was_outgrown_is_kept_until_the_last_hold_ends()
    {
        var chars = new NativeBuffer<char>(4);
        "abcd".CopyTo(chars.AsSpan());
        var given = chars.AsSpan();
        chars.Hold();
        chars.Resize(8);
        chars.Hold();
        chars.Resize(4_096);
        chars.Resize(6);
        chars.Release();
        chars.Outgrown.Should().Be(3);
        chars[0] = 'z';
        new string(given).Should().Be("abcd");
        new string(chars.AsSpan()).Should().Be("zbcd\0\0");
        chars.Release();
        chars.Outgrown.Should().Be(0);

        chars.Resize(4_096);
        chars.Outgrown.Should().Be(0, "nothing holds it");
        chars.Hold();
        given = chars.AsSpan(0, 4);
        chars.Dispose();
        (chars.Outgrown, new string(given)).Should().Be((1, "zbcd"));
        chars.Release();
        chars.Outgrown.Should().Be(0);
    }

    [Fact]
    public void Arena_keeps_runs_in_place_when_it_grows_and_starts_over_once_empty()
    {
        var arena = new TextArena(8);
        int a = arena.Alloc(4, out int ca);
        "abcd".CopyTo(arena.Chars.AsSpan(a));
        var runs = Enumerable.Range(0, 50).Select(_ => (Offset: arena.Alloc(30, out int c), Class: c)).ToList();
        (arena.Capacity >= 4 + 50 * 32).Should().BeTrue();
        new string(arena.Chars.AsSpan(a, 4)).Should().Be("abcd");

        arena.Free(a, ca);
        foreach (var r in runs)
        {
            arena.Free(r.Offset, r.Class);
        }

        arena.LiveRuns.Should().Be(0);
        arena.LiveSlots.Should().Be(0);
        arena.Alloc(100, out _).Should().Be(0);
    }

    [Fact]
    public void Text_nodes_measure_as_wide_as_a_freshly_shaped_line_through_every_change()
    {
        string[] texts = ["Hello", "Hello, world", "Hi", "", "a😀b", "AVAWAY kerned", "x", "a much longer line of text than any before it"];
        var node = default(Node);
        var window = SignalWindow.Mount(Host, () => Div().ItemsStart().Child(node = Text(texts[0])));
        foreach (var s in texts)
        {
            node.Text = s;
            window.Draw();
            var expected = Host.Text.ShapeUncached(s, TextStyle.Default.FontSize);
            node.Text.Should().Be(s);
            node.Layout.Width.Should().BeApproximately(expected.Width, MathF.Pow(10, -3));
            node.Layout.Height.Should().Be(expected.LineHeight);
        }
        window.Dispose();
    }

    [Fact]
    public void Formatted_values_go_straight_into_the_node()
    {
        var window = SignalWindow.Mount(Host, () => Div().Children(Text(42), Text(1234.5, "N1"), Text(-7L), Text('x', null)));
        window.Root.ChildNodes.Select(n => n.Text).Should().Equal(["42", "1,234.5", "-7", "x"]);
        window.Dispose();
    }

    [Fact]
    public void A_builder_text_follows_its_signals_and_an_identical_result_changes_nothing()
    {
        var count = Signal(9);
        var unit = Signal("item");
        int runs = 0;
        Node node = default;
        var window = SignalWindow.Mount(Host, () => Div().Child(node = Text(t =>
        {
            runs++;
            t.Append($"{count.Value / 10} ten").Append(count.Value / 10 == 1 ? " " : "s ").Append(unit.Value);
        })));
        window.Draw();
        node.Text.Should().Be("0 tens item");

        count.Value = 15;
        node.Text.Should().Be("1 ten item");
        window.IsDirty.Should().BeTrue();
        window.Draw();

        count.Value = 17;
        runs.Should().Be(3);
        window.IsDirty.Should().BeFalse();

        unit.Value = "row";
        node.Text.Should().Be("1 ten row");
        window.Dispose();
    }

    /// <summary>
    /// Builder texts share the store's scratch buffer. When one's function writes a signal outside a
    /// flush (as on mount), another builder text runs inside it and writes above it in the buffer.
    /// </summary>
    [Fact]
    public void A_builder_text_written_while_another_is_being_written_keeps_both()
    {
        var count = Signal(3);
        var echo = Signal(0);
        Node inner = default, outer = default;
        var window = SignalWindow.Mount(Host, () => Div().Children(
            inner = Text(t => t.Append($"inner {echo.Value}")),
            outer = Text(t =>
            {
                t.Append("before ");
                echo.Value = count.Value * 2;
                t.Append($"after {count.Value}");
            })));
        outer.Text.Should().Be("before after 3");
        inner.Text.Should().Be("inner 6");
        count.Value = 12;
        outer.Text.Should().Be("before after 12");
        inner.Text.Should().Be("inner 24");
        window.Dispose();
    }

    [Fact]
    public void Freed_text_returns_its_runs()
    {
        var before = LiveCounts;
        var items = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        var window = SignalWindow.Mount(Host, () => Div().For(items, i => Div().Children(Text(i), Text(t => t.Append($"row {i} of {items.Value.Count}")))));
        window.Draw();
        (LiveCounts.TextRuns - before.TextRuns).Should().Be(200);
        items.Value = [.. Enumerable.Range(0, 100).Where(i => i % 3 != 0)];
        (LiveCounts.TextRuns - before.TextRuns).Should().Be(2 * 66);
        window.Dispose();
        LiveCounts.Should().Be(before);
    }

    /// <summary>
    /// Keyed lists of one item type share a thread's diff scratch. Here a new row's map function reorders
    /// a second list of the same type while the first list's diff holds the scratch: the graph queues
    /// that second diff until the first ends, and both lists must come out right.
    /// </summary>
    [Fact]
    public void A_list_diff_that_reorders_another_list_keeps_both_correct()
    {
        var outer = Signal<IReadOnlyList<int>>([1, 2, 3]);
        var other = Signal<IReadOnlyList<int>>([10, 20, 30, 40]);
        Node a = default, b = default;
        var window = SignalWindow.Mount(Host, () => Div().Children(
            a = Div().For(outer, i =>
            {
                if (i > 3)
                {
                    other.Value = [.. other.Peek().Reverse()];
                }

                return Text(i);
            }),
            b = Div().For(other, i => Text(i))));
        Texts(a).Should().Be("123");
        Texts(b).Should().Be("10203040");

        outer.Value = [3, 5, 1, 4, 2];
        Texts(a).Should().Be("35142");
        Texts(b).Should().Be("10203040");
        outer.Value = [9, 3, 1];
        Texts(a).Should().Be("931");
        Texts(b).Should().Be("40302010");
        window.Dispose();

        static string Texts(Node parent) => string.Concat(parent.ChildNodes.Select(c => c.Text));
    }

    /// <summary>
    /// Text inherits size, family, weight and slant from its ancestors, so a change on any of them shapes and
    /// measures the text below again: through a node's own style, a state style, or one set while it was detached.
    /// </summary>
    [Fact]
    public void Text_shapes_and_measures_again_when_an_ancestor_changes_its_font() => Iodine.CSUI.Testing.TestWindow.Run(() =>
    {
        Node outer = default, inner = default, word = default, hovered = default, hoverWord = default;
        using var w = new Iodine.CSUI.Testing.TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            outer = Div().ItemsStart().TextSize(14).Child(inner = Div().ItemsStart().Child(word = Text("Hello there"))),
            hovered = Div().W(300).H(40).ItemsStart().Hover(static s => s.Bold().TextSize(28)).Child(hoverWord = Text("Hover me"))));
        float Width(Node n) { w.Draw(); return n.Layout.Width; }
        float Height(Node n) { w.Draw(); return n.Layout.Height; }

        float small = Height(word), narrow = Width(word);
        outer.TextSize(28);
        Height(word).Should().BeApproximately(2 * small, 1f);
        float regular = Width(word);
        (regular > 1.5f * narrow).Should().BeTrue("larger text is wider");

        outer.Bold();
        (Width(word) > regular).Should().BeTrue("bold text is wider");

        float plainWidth = Width(hoverWord), plainHeight = Height(hoverWord);
        w.Hover(hovered);
        (Height(hoverWord) > 1.8f * plainHeight && Width(hoverWord) > 1.5f * plainWidth).Should().BeTrue("a state style's size and weight reach the text");

        var tree = outer.Store.Tree;
        tree.RemoveAllChildren(outer.Id);
        inner.TextSize(10).Weight(FontWeight.Normal);
        tree.AppendChild(outer.Id, inner.Id);
        outer.InvalidateLayout();
        (Height(word) < small && Width(word) < narrow).Should().BeTrue("smaller, regular text after reattaching");
    });
}
