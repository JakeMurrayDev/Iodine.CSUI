using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// What bindings that read a node's text were told: its selection and formats, and where its characters are. Both are
/// looked at once a frame, and after each layout, and only for the nodes a binding read.
/// </summary>
internal sealed partial class UiStore
{
    /// <summary>A node's selection, and how many times its characters or formats changed.</summary>
    readonly record struct TextSaid(int Changes, int Anchor, int Caret);

    /// <summary>What places a node's characters in its box.</summary>
    readonly record struct TextPlace(int Changes, Point Start, float Width, float WrapWidth, float LineHeight, float FontSize, int Lines);

    sealed class TextWatch(Node node)
    {
        public readonly Node Node = node;
        public readonly Signal<int> Said = UI.Signal(0), Moved = UI.Signal(0);
        public TextSaid LastSaid;
        public TextPlace LastPlace;

        /// <summary>How many times the characters or formats changed since a binding first read them.</summary>
        public int Changes;

        /// <summary>Whether a binding reads any of it. What none does isn't kept up.</summary>
        public bool HasReaders => Said.HasReaders || Moved.HasReaders;
    }

    Dictionary<int, TextWatch>? _textWatches;
    readonly List<TextWatch> _textWatchList = new();

    internal bool HasTextWatches => _textWatchList.Count != 0;

    TextWatch WatchText(Node node)
    {
        int id = Check(node);
        if (!(_textWatches ??= new()).TryGetValue(id, out var w) || w.Node != node)
        {
            if (w is not null)
            {
                _textWatchList.Remove(w);
            }

            w = new TextWatch(node);
            _textWatches[id] = w;
            _textWatchList.Add(w);
        }

        if (!w.HasReaders)
        {
            w.LastSaid = SaidBy(w);
            w.LastPlace = PlaceOfText(w);
        }

        return w;
    }

    /// <summary>The running binding read the node's selection or formats: it runs again when they change.</summary>
    internal void ReadsText(Node node)
    {
        if (Graph.Listener != 0)
        {
            _ = WatchText(node).Said.Value;
        }
    }

    /// <summary>A text node's characters, or their formats, changed.</summary>
    void TextTouched(int text)
    {
        if (_textWatches is null)
        {
            return;
        }

        int box = IsEditorLine(text) ? Tree.Parent(text) : text;
        if (_textWatches.TryGetValue(box, out var w))
        {
            w.Changes++;
        }
    }

    TextSaid SaidBy(TextWatch w)
    {
        int id = w.Node.Id;
        if ((Ui[id].Flags & (UiFlags.Editor | UiFlags.Selectable)) == 0)
        {
            return new TextSaid(w.Changes, 0, 0);
        }

        var (anchor, caret) = SelectionOf(w.Node);
        return new TextSaid(w.Changes, anchor, caret);
    }

    TextPlace PlaceOfText(TextWatch w)
    {
        int id = w.Node.Id;
        if (!HasPlace(id))
        {
            return default;
        }

        var start = TextStart(id, out _, out _);
        ref readonly var run = ref Runs[Tree.Payload(TextNodeOf(id))];
        return new TextPlace(w.Changes, start, run.Width, run.WrapWidth, run.LineHeight, run.FontSize, run.LineCount);
    }

    /// <summary>Whether a node was laid out with its text, so its characters are somewhere.</summary>
    bool HasPlace(int id) => Text is not null && Tree.Box(id).Width > 0;

    /// <summary>
    /// Tell the bindings that read a node's text what changed: its selection and formats, and, for one whose layout
    /// stands, where its characters are. Returns whether any were told.
    /// </summary>
    internal bool UpdateTextWatches()
    {
        if (_textWatchList.Count == 0)
        {
            return false;
        }

        using var _ = Reactive.BatchScope();
        bool told = false;
        for (int i = _textWatchList.Count - 1; i >= 0; i--)
        {
            var w = _textWatchList[i];
            if (!w.Node.IsAlive)
            {
                if (_textWatches!.TryGetValue(w.Node.Id, out var held) && held == w)
                {
                    _textWatches.Remove(w.Node.Id);
                }

                _textWatchList.RemoveAt(i);
                continue;
            }

            if (!w.HasReaders)
            {
                continue;
            }

            var said = SaidBy(w);
            if (said != w.LastSaid)
            {
                w.LastSaid = said;
                w.Said.Value = w.Said.Peek() + 1;
                told = true;
            }

            if (!Tree.IsLayoutValid(w.Node.Id))
            {
                continue;
            }

            var place = PlaceOfText(w);
            if (place != w.LastPlace)
            {
                w.LastPlace = place;
                w.Moved.Value = w.Moved.Peek() + 1;
                told = true;
            }
        }

        return told;
    }

    /// <summary>
    /// Where a node's first line starts in its border box, its own scroll applied, with the width its lines are aligned in
    /// and how.
    /// </summary>
    Point TextStart(int id, out float width, out TextAlign align)
    {
        ref readonly var st = ref Tree.StyleOf(id);
        if ((Ui[id].Flags & UiFlags.Editor) == 0)
        {
            width = Tree.Box(id).Width - st.Padding.Horizontal - st.BorderWidths.Horizontal;
            align = ResolveTextStyle(id).Align;
            return new Point(st.Padding.Left + st.BorderWidths.Left, st.Padding.Top + st.BorderWidths.Top);
        }

        if (Tree.IsLayoutValid(id))
        {
            LayoutEditor(id);
        }

        ref var ed = ref EditorRef(id);
        ref var run = ref EditorRun(ed.Line);
        var line = Tree.Box(ed.Line);
        width = ed.Multiline ? run.WrapWidth : 0;
        align = TextAlign.Start;
        return new Point(line.X - ed.ScrollX, line.Y - ed.ScrollY);
    }

    /// <summary>Where an editor's caret is drawn in its own laid out box, scrolled to show it.</summary>
    EditorGeometry LayoutEditor(int box)
    {
        var (width, height) = EditorView(box);
        return LayoutEditor(box, width, height, CaretWidth);
    }

    /// <summary>How wide an editor's caret is drawn.</summary>
    internal const float CaretWidth = 1;

    /// <summary>The part of an editor's box its text shows in.</summary>
    internal (float Width, float Height) EditorView(int box)
    {
        ref readonly var st = ref Tree.StyleOf(box);
        var bounds = Tree.Box(box);
        var line = Tree.Box(EditorRef(box).Line);
        return (bounds.Width - line.X - st.Padding.Right - st.BorderWidths.Right, bounds.Height - line.Y - st.Padding.Bottom - st.BorderWidths.Bottom);
    }

    /// <summary>The caret's box in its editor's border box.</summary>
    internal Bounds CaretBox(int box)
    {
        var g = LayoutEditor(box);
        var line = Tree.Box(EditorRef(box).Line);
        return new Bounds(line.X + g.CaretX - g.ScrollX, line.Y + g.CaretY - g.ScrollY, CaretWidth, g.LineHeight);
    }

    /// <summary>Whether the caret of the editor with focus moved by its user since this was last asked, so the views around it show it.</summary>
    internal bool TakeCaretToShow(int box)
    {
        if ((Ui[box].Flags & UiFlags.Editor) == 0)
        {
            return false;
        }

        ref var ed = ref EditorRef(box);
        bool show = ed.ShowCaret;
        ed.ShowCaret = false;
        return show;
    }

    /// <summary>
    /// Has the next frame show a text field's or area's caret, as after its user moved it: in the area, and in the views around
    /// it. Returns whether the node is one.
    /// </summary>
    internal bool AskToShowCaret(int box)
    {
        if ((Ui[box].Flags & UiFlags.Editor) == 0)
        {
            return false;
        }

        ref var ed = ref EditorRef(box);
        ed.FollowCaret = ed.ShowCaret = true;
        return true;
    }

    /// <summary>
    /// The box around [<paramref name="start"/>, start + <paramref name="length"/>) of a node's text, within
    /// <paramref name="ancestor"/>; the caret's place there, with no width, when the range is empty. The text an input
    /// method is composing counts as none.
    /// </summary>
    internal Bounds BoundsOfText(Node node, int start, int length, Node ancestor)
    {
        int id = Check(node);
        int text = TextNodeOf(id);
        if ((Ui[text].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        var box = WatchBounds(node, ancestor);
        if (Graph.Listener != 0)
        {
            _ = WatchText(node).Moved.Value;
        }

        if (!HasPlace(id))
        {
            return new Bounds(box.X, box.Y, 0, 0);
        }

        var origin = TextStart(id, out float width, out var align);
        ref var run = ref (Ui[id].Flags & UiFlags.Editor) != 0 ? ref EditorRun(text) : ref Shaped(text, Tree.Payload(text));
        if (id == text)
        {
            Wrap(ref run, width);
        }

        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        int from = Shown(id, Math.Max(0, start), starts: true), to = Shown(id, Math.Max(0, start) + Math.Max(0, length), starts: false);
        from = Math.Min(from, run.Length);
        to = Math.Clamp(to, from, run.Length);

        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        int at = CaretLine(view.Lines, from, upstream: false);
        for (int i = at; i < view.Lines.Length && (i == at || view.Lines[i].TextStart < to); i++)
        {
            ref readonly var line = ref view.Lines[i];
            float a = TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, Math.Max(from, line.TextStart));
            float b = TextLayout.CaretX(view.Text, view.Glyphs, run.Width, line, run.BaseLevel, Math.Min(to, line.TextEnd));
            float x = origin.X + TextLayout.AlignOffset(line, width, align, run.BaseLevel), y = origin.Y + view.LineTop(i, run.LineHeight);
            (left, right) = (MathF.Min(left, x + MathF.Min(a, b)), MathF.Max(right, x + MathF.Max(a, b)));
            (top, bottom) = (MathF.Min(top, y), MathF.Max(bottom, y + view.LineHeightOf(i, run.LineHeight)));
        }

        return new Bounds(box.X + left, box.Y + top, right - left, bottom - top);
    }

    /// <summary>
    /// An offset into a node's text, as one into the characters it shows, which hold what an input method is composing too.
    /// A range that starts where the composed text stands starts after it, and one that ends there ends before it.
    /// </summary>
    int Shown(int id, int index, bool starts)
    {
        if ((Ui[id].Flags & UiFlags.Editor) == 0 || EditorRef(id) is not { Composing: true } ed)
        {
            return index;
        }

        return index > ed.ComposeStart || starts && index == ed.ComposeStart ? index + ed.ComposeLength : index;
    }
}
