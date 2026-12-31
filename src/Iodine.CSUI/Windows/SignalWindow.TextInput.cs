namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>
    /// A text field or text area: its line drawn scrolled to keep the caret in view, over the selection and
    /// under the input method's underline and the caret (each primitive draws above what it overlaps and was
    /// inserted before it).
    /// </summary>
    void PaintField(int id, in LayoutBox box, in Style st, bool focused, Point origin, Bounds cmask, TextStyle cts, float scale)
    {
        var tree = _store.Tree;
        ref var ed = ref _store.EditorRef(id);
        int line = ed.Line;
        var lineBox = tree.Box(line);
        const float caretWidth = UiStore.CaretWidth;
        var (visibleWidth, visibleHeight) = _store.EditorView(id);
        var g = _store.LayoutEditor(id, visibleWidth, visibleHeight, caretWidth);
        ed = ref _store.EditorRef(id);
        var colors = ed.Colors;
        bool selection = ed.HasSelection;
        int lo = ed.SelectionStart, hi = ed.SelectionEnd;
        int composeStart = ed.ComposeStart, composeEnd = ed.ComposeStart + ed.ComposeLength;
        int markStart = composeStart + ed.ComposeMarkStart, markEnd = markStart + ed.ComposeMarkLength;
        var text = new Point(origin.X + lineBox.X - g.ScrollX, origin.Y + lineBox.Y - g.ScrollY);
        bool ours = !HostDraws(id);
        if (focused && selection && ours)
        {
            _store.PaintEditorRange(id, lo, hi, colors.Selection, text, _scene, cmask, scale);
        }

        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            PaintNode(c, c == line ? new Point(origin.X - g.ScrollX, origin.Y - g.ScrollY) : origin, cmask, cts, scale);
        }

        if (composeStart >= 0)
        {
            _store.PaintEditorRange(id, composeStart, composeEnd, colors.Caret, text, _scene, cmask, scale, underline: 1);
            if (markEnd > markStart)
            {
                _store.PaintEditorRange(id, markStart, markEnd, colors.Caret, text, _scene, cmask, scale, underline: 2);
            }
        }
        if (ed.Underlined is { End: > 0 } worked)
        {
            int length = _store.TextChars(line).Length;
            _store.PaintEditorRange(id, Math.Min(worked.Start, length), Math.Min(worked.End, length), colors.Caret, text, _scene, cmask, scale, underline: 1);
        }

        if (focused && IsWindowFocused && !selection && ours)
        {
            bool show = CaretShows(_dispatcher.Now);
            _caretColor = colors.Caret;
            _caretShown = show;
            var inside = Painter.Inner(st, new Bounds(origin.X, origin.Y, box.Width, box.Height)).Scale(scale);
            _caretQuad = _scene.InsertMovableQuad(new QuadPrim
            {
                Bounds = CaretBounds(text, g, caretWidth, scale),
                ContentMask = cmask,
                Background = show ? colors.Caret : default,
            }, inside);
            if (_caretQuad >= 0)
            {
                _caretEditor = _store.NodeOf(id);
                _caretText = text;
                (_caretScrollX, _caretScrollY) = (g.ScrollX, g.ScrollY);
                (_caretVisibleWidth, _caretVisibleHeight) = (visibleWidth, visibleHeight);
                (_caretFieldX, _caretFieldWidth) = (origin.X, box.Width);
            }
        }
        if (focused)
        {
            TellInputMethod(id, origin.X, box.Width, text, g);
        }
    }

    static Bounds CaretBounds(Point text, in EditorGeometry g, float caretWidth, float scale) =>
        new(MathF.Round((text.X + g.CaretX) * scale), (text.Y + g.CaretY) * scale, MathF.Max(1, MathF.Round(caretWidth * scale)), g.LineHeight * scale);

    /// <summary>The input method's candidate window goes under the caret's line.</summary>
    void TellInputMethod(int id, float fieldX, float fieldWidth, Point text, in EditorGeometry g)
    {
        if (_textInputTarget != id || _windowHost == null)
        {
            return;
        }

        var area = new Bounds(fieldX, text.Y + g.CaretY, fieldWidth, g.LineHeight);
        float cursor = text.X + g.CaretX - fieldX;
        if (_store.HasTransforms && _store.PlaceOf(id) is { Transformed: true } place)
        {
            var caret = place.Around(new Bounds(text.X + g.CaretX, area.Y, 0, area.Height));
            area = place.Around(area);
            cursor = caret.X - area.X;
        }

        if (area != _imeArea || cursor != _imeCursor)
        {
            _imeArea = area;
            _imeCursor = cursor;
            _windowHost.StartTextInput(new TextInputArea(area, cursor, _textInputKind) { Traits = _textInputTraits });
        }
    }

    /// <summary>
    /// The caret of <paramref name="box"/> moved and nothing else changed: move its quad where a repaint would put
    /// it. False if a repaint is needed instead: no caret was drawn for it, or the field must scroll to show it.
    /// </summary>
    bool MoveCaretInPlace(int box, float scale)
    {
        if (_caretQuad < 0 || _caretEditor.Id != box || !_caretEditor.IsAlive)
        {
            return false;
        }

        ref var ed = ref _store.EditorRef(box);
        if (ed.HasSelection || ed.ComposeStart >= 0)
        {
            return false;
        }

        const float caretWidth = UiStore.CaretWidth;
        var g = _store.LayoutEditor(box, _caretVisibleWidth, _caretVisibleHeight, caretWidth);
        if (g.ScrollX != _caretScrollX || g.ScrollY != _caretScrollY)
        {
            return false;
        }

        bool show = CaretShows(_dispatcher.Now);
        var q = _scene.Quad(_caretQuad);
        q.Bounds = CaretBounds(_caretText, g, caretWidth, scale);
        q.Background = show ? _caretColor : default;
        _scene.MoveQuad(_caretQuad, q);
        _caretShown = show;
        TellInputMethod(box, _caretFieldX, _caretFieldWidth, _caretText, g);
        return true;
    }
}
