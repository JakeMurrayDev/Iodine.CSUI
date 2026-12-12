using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Performance;

static class Frames
{
    static readonly Rgba Selected = Rgba.Hex(0x23395C);

    static Node Counter(Signal<IReadOnlyList<int>> rows, int id)
    {
        #region no-strings
        return Div().Children(
            // An int, formatted into the node's own storage.
            Text(id),
            // Written in place: no string per change.
            Text(t => t.Append($"{rows.Value.Count:N0} rows")));
        #endregion
    }

    static void Clock(Node clock, TimeSpan elapsed)
    {
        #region set-text
        Span<char> buffer = stackalloc char[16];
        if (elapsed.TryFormat(buffer, out int written, @"mm\:ss"))
        {
            clock.SetText(buffer[..written]);   // the same characters again change nothing
        }
        #endregion
    }

    static Node Bindings(Signal<bool> selected, Signal<float> density)
    {
        #region three-paths
        return Div()
            // Restyle: the box's rectangle is rewritten in place.
            .Bg(() => selected.Value ? Selected : Rgba.Transparent)
            // Restyle: the glyphs of the text inside take the new colour where they lie.
            .TextColor(() => selected.Value ? Rgba.White : Rgba.Hex(0xE6E6E6))
            // Layout, then repaint: a new height moves everything after it.
            .Bind(() => density.Value, static (n, d) => n.StyleRef.Height = 28 * d)
            // Layout, then repaint: new characters are shaped and measured.
            .Child(Text(() => selected.Value ? "Selected" : "Not selected"));
        #endregion
    }

    static Node StaticLambda(Node node, Signal<float> density)
    {
        #region static-apply
        // The node travels in the binding's own record, so a static apply captures nothing:
        // the binding costs one closure, the compute function's.
        return node.Bind(() => density.Value, static (n, d) => n.StyleRef.Height = 28 * d);
        #endregion
    }

    static void Bulk(Signal<string>[] labels)
    {
        #region bulk
        // Every tenth label changes; effects run once, when the scope ends.
        using (BatchScope())
        {
            for (int i = 0; i < labels.Length; i += 10)
            {
                labels[i].Value += " !!!";
            }
        }
        #endregion
    }
}
