namespace Iodine.CSUI;

/// <summary>
/// Provides the size of the focus ring that every focusable node draws while focus on it is visible.
/// </summary>
/// <remarks>
/// <para>The ring is an outline <see cref="Width"/> wide and <see cref="Offset"/> out from the node's border, in its
/// theme's <see cref="Theme.Focus"/> color, drawn while focus on the node came from the keyboard. It needs no setup: a
/// node opts out with <see cref="NodeExtensions.FocusRing(Node, bool)"/>, and one with an outline of its own in its
/// focus styles (<c>.FocusVisible(s =&gt; s.Outline(...))</c>, say) draws that instead. Text fields show focus through
/// their border, so they draw none.</para>
/// <para>While a ring shows in a window, every node in it that could show one draws its quad clear, so Tab moves the
/// ring by restyling two quads in place. While none shows (the pointer is in use), none is drawn, so buttons cost a
/// pointer user nothing: the first ring to show repaints once, and so does the last to go.</para>
/// </remarks>
public static class FocusRing
{
    /// <summary>Represents the ring's width, in logical px.</summary>
    public const float Width = 2;

    /// <summary>Represents how far out from the node's border the ring is drawn, in logical px.</summary>
    public const float Offset = 2;
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, Memo<Theme>> _ringThemes = new();
    readonly List<(int Id, int Gen)> _ringsShown = new();

    /// <summary>Whether a node has an outline: one of its own, or a focus ring.</summary>
    internal static bool HasOutline(UiFlags flags, in Style st) =>
        !st.Outline.IsNone || (flags & (UiFlags.Focusable | UiFlags.NoFocusRing | UiFlags.Editor)) == UiFlags.Focusable;

    /// <summary>
    /// Whether a repaint draws the node's outline quad: one of its own always; a focus ring's while some ring shows
    /// in its window (<paramref name="rings"/>).
    /// </summary>
    internal static bool DrawsOutline(UiFlags flags, in Style st, bool rings) =>
        !st.Outline.IsNone || rings && (flags & (UiFlags.Focusable | UiFlags.NoFocusRing | UiFlags.Editor)) == UiFlags.Focusable;

    /// <summary>The nodes whose rings show, in every window of the store, with those that died or hid dropped.</summary>
    internal List<(int Id, int Gen)> RingsShown()
    {
        for (int i = _ringsShown.Count - 1; i >= 0; i--)
        {
            var (id, gen) = _ringsShown[i];
            if (!Tree.IsLive(id, gen) || (Ui[id].Flags & UiFlags.RingShown) == 0)
            {
                _ringsShown.RemoveAt(i);
            }
        }
        return _ringsShown;
    }

    /// <summary>The outline a node draws now: its own, else its focus ring, clear while focus on it is not visible.</summary>
    internal Outline OutlineOf(int id, UiFlags flags, in Style st)
    {
        if (!st.Outline.IsNone)
        {
            return st.Outline;
        }

        if ((flags & UiFlags.RingShown) == 0)
        {
            return new Outline(FocusRing.Width, FocusRing.Offset, default);
        }

        var theme = _ringThemes.TryGetValue(id, out var m) && !m.IsDisposed ? m.Peek() : Themes.AppNow;
        return new Outline(FocusRing.Width, FocusRing.Offset, theme.Focus);
    }

    /// <summary>Show or hide the node's focus ring (focus on it became visible, or went).</summary>
    internal void ShowRing(int id, bool shown)
    {
        ref var ui = ref Ui[id];
        if (((ui.Flags & UiFlags.RingShown) != 0) == shown)
        {
            return;
        }

        ui.Flags ^= UiFlags.RingShown;
        if (shown)
        {
            _ringsShown.Add((id, Tree.Generation(id)));
        }
        else
        {
            int gen = Tree.Generation(id);
            for (int i = _ringsShown.Count - 1; i >= 0; i--)
            {
                if (_ringsShown[i] == (id, gen))
                {
                    _ringsShown.RemoveAt(i);
                }
            }
        }
        if (HasOutline(ui.Flags, Tree.StyleOf(id)))
        {
            InvalidateBox(id);
        }
    }

    void RestyleRings()
    {
        for (int i = _ringsShown.Count - 1; i >= 0; i--)
        {
            var (id, gen) = _ringsShown[i];
            if (Tree.IsLive(id, gen) && (Ui[id].Flags & UiFlags.RingShown) != 0)
            {
                InvalidateBox(id);
            }
            else
            {
                _ringsShown.RemoveAt(i);
            }
        }
    }

    internal void SetFocusRing(Node n, bool on)
    {
        int id = Check(n);
        ref var ui = ref Ui[id];
        if (((ui.Flags & UiFlags.NoFocusRing) == 0) == on)
        {
            return;
        }

        ui.Flags ^= UiFlags.NoFocusRing;
        if (ui.PaintStamp != 0)
        {
            InvalidatePaint(id);
        }
    }
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Sets whether the node draws a focus ring while focus on it is visible.
    /// </summary>
    /// <param name="node">The node to set.</param>
    /// <param name="on"><see langword="true"/> to draw the ring, as a focusable node does by default; <see langword="false"/> for none.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// Turn it off for a node that shows focus some other way. See <see cref="Iodine.CSUI.FocusRing"/> for the ring
    /// itself.
    /// </remarks>
    public static Node FocusRing(this Node node, bool on = true)
    {
        node.Store.SetFocusRing(node, on);
        return node;
    }
}
