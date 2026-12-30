using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>Where a selectable text node's selection runs, in UTF-16 offsets, and whether a drag is extending it.</summary>
internal struct SelectionState
{
    public int Anchor, Caret;

    /// <summary>Moves with each change of the text.</summary>
    public int Version;
    public bool Dragging;
    public Rgba Color;
    public readonly int Start => Math.Min(Anchor, Caret);
    public readonly int End => Math.Max(Anchor, Caret);
}

/// <summary>
/// Selectable text: a text node that takes focus when pressed, selects by dragging (a double press selects
/// a word, a triple press a paragraph), and copies with the platform's copy shortcut. The selection shows
/// while the node has focus and is dropped when focus moves on.
/// </summary>
internal sealed partial class UiStore
{
    readonly Dictionary<int, SelectionState> _selections = new();

    public static readonly Rgba DefaultSelectionColor = Rgba.Hex(0x2D4F80);

    internal void MakeSelectable(Node n, Rgba color)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        if (Runs[Tree.Payload(id)].Part)
        {
            ThrowPartSelectable();
        }

        _selections[id] = new SelectionState { Color = color };
        Ui[id].Flags |= UiFlags.Selectable;
        GainHandler(id, UiFlags.Focusable);
    }

    internal Rgba SelectionColorOf(int id) => SelectionRef(id).Color;

    ref SelectionState SelectionRef(int id) => ref CollectionsMarshal.GetValueRefOrNullRef(_selections, id);

    internal (int Anchor, int Caret) TextSelectionOf(Node n)
    {
        ref var s = ref SelectionRef(Check(n));
        return (s.Anchor, s.Caret);
    }

    internal void SelectText(Node n, int anchor, int caret)
    {
        int id = Check(n);
        ref var s = ref SelectionRef(id);
        if (Unsafe.IsNullRef(ref s))
        {
            return;
        }

        var text = TextChars(id);
        s.Anchor = TextBoundaries.Floor(text, Math.Clamp(anchor, 0, text.Length));
        s.Caret = TextBoundaries.Floor(text, Math.Clamp(caret, 0, text.Length));
        InvalidatePaint(id);
    }

    /// <summary>A text change moves the selection back inside the text.</summary>
    void ClampSelection(int id, int length)
    {
        ref var s = ref SelectionRef(id);
        if (Unsafe.IsNullRef(ref s))
        {
            return;
        }

        s.Version++;
        s.Anchor = Math.Min(s.Anchor, length);
        s.Caret = Math.Min(s.Caret, length);
    }

    /// <summary>The caret stop nearest window point <paramref name="at"/> in a text node's lines.</summary>
    internal int ParagraphIndexAt(int id, Point at)
    {
        ref var run = ref Shaped(id, Tree.Payload(id));
        ref readonly var st = ref Tree.StyleOf(id);
        float boxWidth = Tree.Box(id).Width - st.Padding.Horizontal - st.BorderWidths.Horizontal;
        Wrap(ref run, boxWidth);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        at = PlaceOf(id).ToLocal(at);
        float x = at.X - st.Padding.Left - st.BorderWidths.Left;
        float y = at.Y - st.Padding.Top - st.BorderWidths.Top;
        if (y < 0)
        {
            return 0;
        }

        if (y >= view.Height(run.LineHeight))
        {
            return run.Length;
        }

        var line = view.Lines[view.LineAt(y, run.LineHeight)];
        x -= TextLayout.AlignOffset(line, boxWidth, ResolveTextStyle(id).Align, run.BaseLevel);
        return TextLayout.HitTest(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, x);
    }

    internal void SelectablePointerDown(int id, Point at, int clickCount, bool extend)
    {
        int i = ParagraphIndexAt(id, at);
        ref var s = ref SelectionRef(id);
        var text = Arena.Chars.AsSpan(Runs[Tree.Payload(id)].Offset, Runs[Tree.Payload(id)].Length);
        if (clickCount == 2)
        {
            (s.Anchor, s.Caret) = TextBoundaries.WordAt(text, i);
        }
        else if (clickCount >= 3)
        {
            (s.Anchor, s.Caret) = ParagraphAt(text, i);
        }
        else
        {
            s.Caret = i;
            if (!extend)
            {
                s.Anchor = i;
            }
        }
        s.Dragging = clickCount == 1;
        InvalidatePaint(id);
    }

    /// <summary>The hard-break paragraph around <paramref name="index"/>, without its line break.</summary>
    static (int Start, int End) ParagraphAt(ReadOnlySpan<char> text, int index)
    {
        int start = Math.Min(index, text.Length), end = start;
        while (start > 0 && !TextLayout.IsHardBreak(text[start - 1]))
        {
            start--;
        }

        while (end < text.Length && !TextLayout.IsHardBreak(text[end]))
        {
            end++;
        }

        return (start, end);
    }

    internal void SelectablePointerMove(int id, Point at)
    {
        ref var s = ref SelectionRef(id);
        if (!s.Dragging)
        {
            return;
        }

        int i = ParagraphIndexAt(id, at);
        s = ref SelectionRef(id);
        if (i == s.Caret)
        {
            return;
        }

        s.Caret = i;
        InvalidatePaint(id);
    }

    internal void SelectablePointerUp(int id) => SelectionRef(id).Dragging = false;

    /// <summary>Select all and copy; other keys are left to handlers further up.</summary>
    internal bool SelectableKeyDown(int id, in KeyDownEvent k, IClipboard clipboard)
    {
        if (!k.Modifiers.Has(ModifierKeys.Primary))
        {
            return false;
        }

        switch (k.Key)
        {
            case Key.A:
                SelectableCommand(id, EditCommand.SelectAll, clipboard, run: true);
                return true;
            case Key.C:
                SelectableCommand(id, EditCommand.Copy, clipboard, run: true);
                return true;
        }
        return false;
    }

    /// <summary>Select all and copy, for selectable text: whether they apply now, and with <paramref name="run"/>, done.</summary>
    internal bool SelectableCommand(int id, EditCommand command, IClipboard clipboard, bool run)
    {
        ref var s = ref SelectionRef(id);
        ref readonly var text = ref Fresh(id);
        switch (command)
        {
            case EditCommand.SelectAll when text.Length > 0:
                if (run)
                {
                    s.Anchor = 0;
                    s.Caret = text.Length;
                    InvalidatePaint(id);
                }

                return true;
            case EditCommand.Copy when s.Start != s.End:
                if (run)
                {
                    clipboard.SetText(WordsIn(id, s.Start, s.End));
                }

                return true;
        }
        return false;
    }

    void SelectableFocusChanged(int id, bool focused)
    {
        if (focused)
        {
            return;
        }

        ref var s = ref SelectionRef(id);
        s.Dragging = false;
        if (s.Anchor == s.Caret)
        {
            return;
        }

        s.Anchor = s.Caret;
        InvalidatePaint(id);
    }

    /// <summary>The selection's highlight, a rectangle per line it touches, inserted before the glyphs so they draw over it.</summary>
    void PaintSelection(int id, ref TextRun run, in ParagraphView view, float boxWidth, TextAlign align, Point content, Scene scene, in Bounds mask, float scale)
    {
        if ((Ui[id].Flags & (UiFlags.Selectable | UiFlags.Focused)) != (UiFlags.Selectable | UiFlags.Focused))
        {
            return;
        }

        ref var s = ref SelectionRef(id);
        if (Unsafe.IsNullRef(ref s) || s.Anchor == s.Caret || _windows.TryGetValue(RootOf(id), out var window) && window.HostEdits(id))
        {
            return;
        }

        PaintRange(ref run, view, boxWidth, align, content, s.Start, s.End, s.Color, scene, mask, scale);
    }

    /// <summary>
    /// Mark [start, end) of a paragraph: a rectangle per line it touches, or with <paramref name="underline"/>
    /// above 0, a bar that thick along the bottom of each line. A range that runs on past a line's end covers
    /// the line's trailing whitespace too.
    /// </summary>
    static void PaintRange(ref TextRun run, in ParagraphView view, float boxWidth, TextAlign align, Point content,
        int start, int end, Rgba color, Scene scene, in Bounds mask, float scale, float underline = 0)
    {
        if (end <= start)
        {
            return;
        }

        int first = TextLayout.LineOf(view.Lines, start);
        for (int i = first; i < view.Lines.Length; i++)
        {
            if (end <= view.Lines[i].TextStart)
            {
                break;
            }

            if (!LineRange(ref run, view, boxWidth, align, i, start, end, toLineEnd: underline <= 0, out var part))
            {
                continue;
            }

            float top = content.Y + part.Y, height = part.Height;
            if (underline > 0) { top += height - underline - 1; height = underline; }
            scene.InsertQuad(new QuadPrim
            {
                Bounds = new Bounds(content.X + part.X, top, part.Width, height).Scale(scale),
                ContentMask = mask,
                Background = color,
            });
        }
    }

    /// <summary>
    /// The rectangle over what of [start, end) is on line <paramref name="i"/>, from where the first line starts. With
    /// <paramref name="toLineEnd"/>, a range that runs on past the line covers its trailing whitespace too.
    /// </summary>
    static bool LineRange(ref TextRun run, in ParagraphView view, float boxWidth, TextAlign align, int i, int start, int end, bool toLineEnd, out Bounds part)
    {
        ref readonly var line = ref view.Lines[i];
        bool last = i == view.Lines.Length - 1;
        part = default;
        if (start >= line.TextEnd && !last)
        {
            return false;
        }

        int a = Math.Max(start, line.TextStart), b = Math.Min(end, line.TextEnd);
        float x0 = TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, a);
        float x1 = toLineEnd && (end > line.TextEnd || (b == line.TextEnd && !last))
            ? ((run.BaseLevel & 1) != 0 ? 0 : line.PenEnd - line.PenStart)
            : TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, b);
        float left = MathF.Min(x0, x1), right = MathF.Max(x0, x1);
        part = new Bounds(TextLayout.AlignOffset(line, boxWidth, align, run.BaseLevel) + left, view.LineTop(i, run.LineHeight), right - left, view.LineHeightOf(i, run.LineHeight));
        return right > left;
    }
}
