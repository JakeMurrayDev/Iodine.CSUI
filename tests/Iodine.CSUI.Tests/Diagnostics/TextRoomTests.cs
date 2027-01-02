using System.Reflection;
using System.Runtime.CompilerServices;

using Iodine.CSUI.Testing;
using Iodine.CSUI.Typography;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What text in many colours and lengths in characters keep room for is counted in <see cref="UI.ReservedBytes"/>, and given back.</summary>
public class TextRoomTests
{
    const int Runs = 20_000, Rows = 5_000;

    static void Write(TextBuilder t, int runs)
    {
        for (int i = 0; i < runs; i++)
        {
            t.Append((char)('a' + i % 26), new Rgba(i % 7 / 7f, 0, 0, 1)).Append(' ');
        }
    }

    [Fact]
    public void A_text_in_very_many_colours_is_counted_and_its_room_given_back() => TestWindow.Run(() =>
    {
        var runs = Signal(1);
        using var w = new TestWindow(() => Div().Size(300).Child(Text(t => Write(t, runs.Value))));
        UI.TrimExcess();
        long few = UI.ReservedBytes;

        runs.Value = Runs;
        w.Draw();
        long kept = Runs * 2 * (sizeof(char) + Unsafe.SizeOf<ShapedGlyph>()) + Runs * Unsafe.SizeOf<ColorRun>();
        long gathered = Runs * (Unsafe.SizeOf<ColorRun>() + Unsafe.SizeOf<RunPaint>() + 2 * sizeof(int));
        (UI.ReservedBytes - few).Should().BeGreaterThan(kept + gathered);

        runs.Value = 1;
        w.Draw();
        UI.TrimExcess();
        UI.ReservedBytes.Should().BeLessThanOrEqualTo(few + 4096);
        Largest().Bytes.Should().BeLessThan(64 * 1024, Largest().Field);

        runs.Value = 300;
        w.Draw();
        w.Window.Scene.SpriteCount.Should().Be(300);
    });

    [Fact]
    public void Room_for_lengths_in_characters_is_counted_and_goes_with_the_last_of_them() => TestWindow.Run(() =>
    {
        var rows = Signal(0);
        var wide = Signal(false);
        Node last = default;
        using var w = new TestWindow(() => Div().Size(300).FontMono().FlexCol().ItemsStart().Children(
            Div().FlexCol().Show(() => rows.Value > 0, () => Div().FlexCol().Children(
                [.. Enumerable.Range(0, rows.Peek()).Select(_ => wide.Peek() ? Div().H(1).W(Length.Characters(3)) : Div().H(1).W(3))])),
            last = Div().H(1).W(() => wide.Value ? Length.Characters(10) : Length.Px(10))));
        var tree = UiStore.Current.Tree;
        rows.Value = Rows;
        w.Draw();
        long plain = tree.ReservedBytes;
        rows.Value = 0;
        w.Draw();
        UI.TrimExcess();
        long few = UI.ReservedBytes;

        wide.Value = true;
        rows.Value = Rows;
        w.Draw();
        (tree.ReservedBytes - plain).Should().Be(tree.Capacity * sizeof(float));

        float width = last.Layout.Width;
        width.Should().BeGreaterThan(40);
        rows.Value = 0;
        w.Draw();
        UI.TrimExcess();
        UI.ReservedBytes.Should().BeLessThanOrEqualTo(few + 4096);
        w.Resize(new Size(250, 250));
        last.Layout.Width.Should().Be(width);

        wide.Value = false;
        w.Draw();
        long one = tree.ReservedBytes;
        UI.TrimExcess();
        (one - tree.ReservedBytes).Should().Be(tree.Capacity * sizeof(float));
    });

    /// <summary>The largest array the thread's store holds in a field of its own or of its tree, so that one nobody counts is found too.</summary>
    static (string Field, long Bytes) Largest()
    {
        var store = UiStore.Current;
        (string Field, long Bytes) largest = ("", 0);
        foreach (object owner in (object[])[store, store.Tree, store.Tree.Styles, store.Arena])
        {
            foreach (var field in owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (field.GetValue(owner) is Array array && Size(array) is var bytes && bytes > largest.Bytes)
                {
                    largest = ($"{owner.GetType().Name}.{field.Name}", bytes);
                }
            }
        }

        return largest;

        static long Size(Array array) => array.LongLength * (int)typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!
            .MakeGenericMethod(array.GetType().GetElementType()!).Invoke(null, null)!;
    }
}
