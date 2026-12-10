using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

/// <summary>Undo and redo, an input method's text in progress, the text area, the caret's blink and where the input method is told the caret is.</summary>
public class TextInputTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    static readonly Modifiers Primary = ModifierKeys.Primary;

    static void Type(SignalWindow w, string s)
    {
        foreach (var r in s.EnumerateRunes()) Assert.True(w.Dispatch(new TextInputEvent(r)));
    }

    static bool Press(SignalWindow w, Key key, Modifiers m = Modifiers.None) => w.Dispatch(new KeyDownEvent(key, m));
    static void Undo(SignalWindow w) => Assert.True(Press(w, Key.Z, Primary));
    static void Redo(SignalWindow w) => Assert.True(Press(w, Key.Z, Primary | Modifiers.Shift));

    static SignalWindow Mount(IRenderHost host, Func<Node> editor, out Node node)
    {
        Node made = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().FlexCol().P(20).Child(made = editor()));
        made.Focus();
        window.Draw();
        node = made;
        return window;
    }

    static SignalWindow Mount(Func<Node> editor, out Node node) => Mount(Host, editor, out node);

    // ---------------------------------------------------------------- undo

    [Fact]
    public void A_run_of_typing_undoes_as_one_step_and_redoes_with_its_corrections()
    {
        var value = Signal("");
        var w = Mount(() => TextField(value), out var field);
        Type(w, "helo");
        Press(w, Key.Backspace);          // erasing what was just typed stays in the step
        Type(w, "lo world");
        Assert.Equal("hello world", value.Value);
        Undo(w);
        Assert.Equal("", value.Value);    // the binding hears undo like any edit
        Redo(w);
        Assert.Equal("hello world", value.Value);
        Assert.Equal((11, 11), field.Selection);
        Assert.True(Press(w, Key.Z, Primary | Modifiers.Shift));   // nothing more to redo: still taken
        Assert.Equal("hello world", field.Text);
        w.Dispose();
    }

    [Fact]
    public void A_caret_move_starts_a_new_step_and_undo_puts_the_caret_back()
    {
        var w = Mount(() => TextField(), out var field);
        Type(w, "ab");
        Press(w, Key.Left);
        Type(w, "x");
        Assert.Equal("axb", field.Text);
        Undo(w);
        Assert.Equal("ab", field.Text);
        Assert.Equal((1, 1), field.Selection);
        Undo(w);
        Assert.Equal("", field.Text);
        Redo(w);
        Redo(w);
        Assert.Equal("axb", field.Text);
        // A new edit after undoing drops what could have been redone.
        Undo(w);
        Type(w, "z");
        Redo(w);
        Assert.Equal("azb", field.Text);
        w.Dispose();
    }

    [Fact]
    public void Undo_restores_a_replaced_selection_and_selects_it_again()
    {
        var w = Mount(() => TextField(), out var field);
        Type(w, "hello");
        Press(w, Key.A, Primary);
        Type(w, "x");
        Assert.Equal("x", field.Text);
        Undo(w);
        Assert.Equal("hello", field.Text);
        Assert.Equal((0, 5), field.Selection);
        w.Dispose();
    }

    [Fact]
    public void Erasing_in_a_row_undoes_as_one_step_each_way()
    {
        var w = Mount(() => TextField("hello world"), out var field);
        for (int i = 0; i < 3; i++) Press(w, Key.Backspace);
        Assert.Equal("hello wo", field.Text);
        Undo(w);
        Assert.Equal("hello world", field.Text);
        field.Select(0, 0);
        for (int i = 0; i < 6; i++) Press(w, Key.Delete);
        Assert.Equal("world", field.Text);
        Undo(w);
        Assert.Equal("hello world", field.Text);
        // Cut and paste are steps of their own.
        field.Select(0, 5);
        Press(w, Key.X, Primary);
        Press(w, Key.End);
        Press(w, Key.V, Primary);
        Assert.Equal(" worldhello", field.Text);
        Undo(w);
        Assert.Equal(" world", field.Text);
        Undo(w);
        Assert.Equal("hello world", field.Text);
        w.Dispose();
    }

    [Fact]
    public void Setting_the_text_from_outside_starts_the_history_over()
    {
        var value = Signal("");
        var w = Mount(() => TextField(value), out var field);
        Type(w, "draft");
        value.Value = "loaded";
        w.Draw();
        Assert.False(UiStore.Current.CanUndo(field));
        Press(w, Key.Z, Primary);
        Assert.Equal("loaded", field.Text);
        w.Dispose();
    }

    [Fact]
    public void The_history_keeps_its_newest_steps()
    {
        var h = new UndoHistory();
        for (int i = 0; i < UndoHistory.MaxSteps + 50; i++)
        {
            h.Record(i, default, "x", i, i, EditKind.Other);
        }
        Assert.Equal(UndoHistory.MaxSteps, h.Steps);
        var e = h.Undo();
        Assert.Equal(UndoHistory.MaxSteps + 49, e.Start);
        Assert.Equal("x", h.InsertedOf(e).ToString());
        // One edit larger than the cap is still kept, alone.
        h.Record(0, default, new string('y', UndoHistory.MaxChars + 10), 0, 0, EditKind.Other);
        Assert.Equal(1, h.Steps);
        Assert.Equal(UndoHistory.MaxChars + 10, h.InsertedOf(h.Undo()).Length);
    }

    // ---------------------------------------------------------------- input method

    [Fact]
    public void Composing_shows_in_place_but_is_not_the_text_until_the_input_method_commits()
    {
        var value = Signal("ab");
        var heard = new List<string>();
        var w = Mount(() => TextField(value).OnKeyDown(k => { heard.Add(k.Key.ToString()); return false; }), out var field);
        Press(w, Key.Left);
        Assert.True(w.Dispatch(new CompositionEvent("かn", 2, 0)));
        Assert.Equal("aかnb", LineText(field));    // shown in place
        Assert.Equal("ab", field.Text);            // but not the text
        Assert.Equal("ab", value.Value);
        Assert.Equal((3, 3), field.Selection);     // the caret where the input method has it
        // Its keys are its own while it composes.
        Assert.True(Press(w, Key.Backspace));
        Assert.True(Press(w, Key.Enter));
        Assert.Empty(heard);
        Assert.True(w.Dispatch(new CompositionEvent("かな", 0, 2)));
        Assert.Equal("aかなb", LineText(field));
        // The result arrives as typed text, which replaces the text in progress.
        Type(w, "仮名");
        Assert.Equal("a仮名b", field.Text);
        Assert.Equal("a仮名b", value.Value);
        Undo(w);
        Assert.Equal("ab", field.Text);
        w.Dispose();
    }

    [Fact]
    public void Composing_replaces_the_selection_and_an_empty_composition_cancels()
    {
        var w = Mount(() => TextField("hello"), out var field);
        Press(w, Key.A, Primary);
        w.Dispatch(new CompositionEvent("x"));
        Assert.Equal("x", LineText(field));
        w.Dispatch(new CompositionEvent(""));
        Assert.Equal("", field.Text);
        Assert.Equal("", LineText(field));
        Undo(w);
        Assert.Equal("hello", field.Text);
        w.Dispose();
    }

    [Fact]
    public void Losing_focus_keeps_what_was_composed()
    {
        var w = Mount(() => TextField("a"), out var field);
        w.Dispatch(new CompositionEvent("é"));
        w.ClearFocus();
        Assert.Equal("aé", field.Text);
        w.Dispose();
    }

    [Fact]
    public void Text_in_progress_is_drawn_underlined()
    {
        var w = Mount(() => TextField(), out _);
        w.Draw();
        int before = w.Scene.QuadCount;
        w.Dispatch(new CompositionEvent("かな", 0, 1));
        w.Draw();
        // The whole of it underlined thinly, the clause being converted thickly, and the caret.
        Assert.Equal(before + 2, w.Scene.QuadCount);
        w.Dispose();
    }

    static string LineText(Node editor) => editor.ChildNodes.First().Text;

    // ---------------------------------------------------------------- text area

    [Fact]
    public void A_text_area_starts_new_lines_and_wraps_at_its_width()
    {
        var value = Signal("");
        var w = Mount(() => TextArea(value).W(200), out var area);
        Type(w, "one");
        Assert.True(Press(w, Key.Enter));
        Type(w, "two words that run on past the edge of the area");
        Assert.Equal("one\ntwo words that run on past the edge of the area", value.Value);
        w.Draw();
        var line = area.ChildNodes.First();
        float lineHeight = TextStyle.Default.LineBoxHeight;
        Assert.True(line.Layout.Height >= 3 * lineHeight, $"{line.Layout.Height}");
        Assert.True(line.Layout.Width <= 200);
        // Pasted line breaks become line feeds; tabs stay.
        UiStore.Current.Insert(area.Id, "\r\na\rb\tc");
        Assert.EndsWith("\na\nb\tc", value.Value);
        w.Dispose();
    }

    [Fact]
    public void Up_and_down_keep_the_caret_column_across_short_lines()
    {
        var w = Mount(() => TextArea("abcdef\nab\nabcdef").W(300), out var area);
        area.Select(5, 5);
        Press(w, Key.Down);
        Assert.Equal((9, 9), area.Selection);       // the short line's end, before its break
        Press(w, Key.Down);
        Assert.Equal((15, 15), area.Selection);     // back in the fifth column
        Press(w, Key.Up, Modifiers.Shift);
        Assert.Equal((15, 9), area.Selection);
        Press(w, Key.Up);
        Assert.Equal((5, 5), area.Selection);
        Press(w, Key.Up);
        Assert.Equal((0, 0), area.Selection);       // above the first line: the start
        Press(w, Key.Down, ModifierKeys.Word);
        Assert.Equal((6, 6), area.Selection);       // the paragraph's end
        Press(w, Key.End, Primary);
        Assert.Equal((16, 16), area.Selection);
        w.Dispose();
    }

    [Fact]
    public void Home_and_end_go_to_the_ends_of_the_visual_line()
    {
        var w = Mount(() => TextArea("alpha beta gamma delta epsilon zeta eta theta").W(120), out var area);
        w.Draw();
        area.Select(0, 0);
        Press(w, Key.End);
        int end = area.Selection.Caret;
        Assert.True(end > 0 && end < area.Text.Length, $"{end}");
        Assert.Equal(' ', area.Text[end - 1]);       // after the space the line hangs past its edge
        Press(w, Key.Home);                           // the caret showed on the first line, so its start
        Assert.Equal(0, area.Selection.Caret);
        Press(w, Key.Down);
        Press(w, Key.Home);                           // the second line's start is the first's end
        Assert.Equal(end, area.Selection.Caret);
        Press(w, Key.End, Modifiers.Shift);
        Assert.True(area.Selection.Caret > end);
        Assert.Equal(end, area.Selection.Anchor);
        w.Dispose();
    }

    [Fact]
    public void Text_ending_in_a_line_break_ends_on_an_empty_line()
    {
        var w = Mount(() => TextArea("ab\n").W(300), out var area);
        var line = area.ChildNodes.First();
        Assert.Equal(2 * TextStyle.Default.LineBoxHeight, line.Layout.Height, 1);
        Press(w, Key.Up);
        Assert.Equal((0, 0), area.Selection);      // from the empty line, the column is 0
        Press(w, Key.Down);
        Assert.Equal((3, 3), area.Selection);
        w.Dispose();
    }

    [Fact]
    public void A_click_places_the_caret_on_the_line_under_the_pointer()
    {
        var w = Mount(() => TextArea("first\nsecond\nthird").W(300), out var area);
        var at = area.ChildNodes.First().WindowPosition;
        float lineHeight = TextStyle.Default.LineBoxHeight;
        w.Dispatch(new MouseDownEvent(new Point(at.X + 200, at.Y + lineHeight * 1.5f), MouseButton.Left));
        w.Dispatch(new MouseUpEvent(new Point(at.X + 200, at.Y + lineHeight * 1.5f), MouseButton.Left));
        Assert.Equal((12, 12), area.Selection);       // the end of "second"
        w.Dispatch(new MouseDownEvent(new Point(at.X + 2, at.Y + lineHeight * 2.5f), MouseButton.Left, ClickCount: 3));
        Assert.Equal((13, 18), area.Selection);       // a triple click: the paragraph
        w.Dispose();
    }

    [Fact]
    public void The_wheel_scrolls_a_text_area_and_typing_brings_the_caret_back_into_view()
    {
        var text = string.Join("\n", Enumerable.Range(1, 30).Select(i => $"line {i}"));
        var w = Mount(() => TextArea(text, rows: 4).W(300), out var area);
        ref var ed = ref UiStore.Current.EditorRef(area.Id);
        float lineHeight = TextStyle.Default.LineBoxHeight;
        Assert.True(ed.ScrollY > 20 * lineHeight, $"{ed.ScrollY}");   // the caret starts at the end, in view
        var inside = new Point(area.WindowPosition.X + 20, area.WindowPosition.Y + 20);
        Assert.True(w.Dispatch(new ScrollWheelEvent(inside, new Point(0, 10 * lineHeight))));
        w.Draw();
        ed = ref UiStore.Current.EditorRef(area.Id);
        float scrolled = ed.ScrollY;
        Assert.True(scrolled < 20 * lineHeight, $"{scrolled}");
        w.Draw();                                                       // a repaint leaves it where the wheel put it
        Assert.Equal(scrolled, UiStore.Current.EditorRef(area.Id).ScrollY);
        Type(w, "!");
        w.Draw();
        Assert.True(UiStore.Current.EditorRef(area.Id).ScrollY > 20 * lineHeight);
        // At the top the wheel goes on to what holds the area.
        Assert.True(w.Dispatch(new ScrollWheelEvent(inside, new Point(0, 1000 * lineHeight))));
        w.Draw();
        Assert.False(w.Dispatch(new ScrollWheelEvent(inside, new Point(0, lineHeight))));
        w.Dispose();
    }

    // ---------------------------------------------------------------- caret

    [Fact]
    public void The_caret_blinks_by_restyling_one_quad_and_shows_again_after_a_key()
    {
        var d = Dispatcher.Current;
        d.UseManualTime();
        try
        {
            var w = Mount(() => TextField("blink"), out _);
            w.CaretBlinkInterval = TimeSpan.FromMilliseconds(40);
            Press(w, Key.Left);
            w.Draw();
            int version = w.Scene.Version;
            var caret = FindCaret(w.Scene);
            Assert.True(w.Scene.Quad(caret).Background.A > 0);
            Assert.True(d.NextDue <= d.Now + Dispatcher.Ticks(TimeSpan.FromMilliseconds(40)));   // a timer wakes the loop for it
            Assert.False(w.IsDirty);
            d.AdvanceTime(TimeSpan.FromMilliseconds(45));
            Assert.True(w.IsDirty);
            w.Draw();
            Assert.Equal(version, w.Scene.Version);       // no repaint: the caret's quad was restyled
            Assert.Equal(0, w.Scene.Quad(caret).Background.A);
            d.AdvanceTime(TimeSpan.FromMilliseconds(40));
            w.Draw();
            Assert.True(w.Scene.Quad(caret).Background.A > 0);
            d.AdvanceTime(TimeSpan.FromMilliseconds(40));
            w.Draw();
            Press(w, Key.Right);
            w.Draw();
            Assert.True(w.Scene.Quad(FindCaret(w.Scene)).Background.A > 0);   // a key shows it again
            // Zero keeps it solid.
            w.CaretBlinkInterval = TimeSpan.Zero;
            d.AdvanceTime(TimeSpan.FromMilliseconds(60));
            Assert.False(w.IsDirty);
            w.Dispose();
        }
        finally { d.UseRealTime(); }
    }

    static (QuadPrim[] Quads, SpritePrim[] Sprites, PrimitiveBatch[] Batches) Tables(Scene s) =>
        (s.SortedQuads[..s.QuadCount], s.SortedSprites[..s.SpriteCount], [.. s.Batches]);

    /// <summary>Press <paramref name="key"/>, draw, and check the caret moved in place to where a repaint puts it.</summary>
    static void MovesInPlace(SignalWindow w, Key key, Modifiers m = Modifiers.None)
    {
        int version = w.Scene.Version;
        var before = w.Scene.Quad(FindCaret(w.Scene)).Bounds;
        Assert.True(Press(w, key, m));
        w.Draw();
        Assert.Equal(version, w.Scene.Version);                  // no repaint
        var moved = Tables(w.Scene);
        Assert.NotEqual(before, w.Scene.Quad(FindCaret(w.Scene)).Bounds);
        w.InvalidatePaint();
        w.Draw();
        Assert.NotEqual(version, w.Scene.Version);
        var painted = Tables(w.Scene);
        Assert.Equal(painted.Quads, moved.Quads);
        Assert.Equal(painted.Sprites, moved.Sprites);
        Assert.Equal(painted.Batches, moved.Batches);
    }

    [Fact]
    public void A_caret_move_moves_its_quad_in_place_where_a_repaint_would_draw_it()
    {
        var host = new WindowHostTests.RecordingHost(TextSystem.CreateDefault());
        var w = Mount(host, () => TextArea("first line\nsecond line, which is longer\nthird", rows: 4).W(300), out var area);
        area.Select(3, 3);
        w.Draw();
        float cursor = host.TextCursor;
        MovesInPlace(w, Key.Right);
        Assert.True(host.TextCursor > cursor);                     // the input method follows the caret
        MovesInPlace(w, Key.Down);
        MovesInPlace(w, Key.End);
        MovesInPlace(w, Key.Up);
        MovesInPlace(w, Key.Left, Modifiers.Alt);                  // a word back

        // Selecting, and a move that ends a selection, repaint: the highlight changes.
        int version = w.Scene.Version;
        Press(w, Key.Right, Modifiers.Shift);
        w.Draw();
        Assert.NotEqual(version, w.Scene.Version);
        version = w.Scene.Version;
        Press(w, Key.Left);
        w.Draw();
        Assert.NotEqual(version, w.Scene.Version);
        w.Dispose();
    }

    [Fact]
    public void A_caret_move_that_scrolls_its_field_repaints()
    {
        var w = Mount(() => TextField(string.Concat(Enumerable.Repeat("a long line in a short field ", 6))).W(120), out var field);
        field.Select(0, 0);
        w.Draw();
        MovesInPlace(w, Key.Right);
        int version = w.Scene.Version;
        Press(w, Key.End);                                         // far past the right edge: the line scrolls
        w.Draw();
        Assert.NotEqual(version, w.Scene.Version);
        w.Dispose();
    }

    [Fact]
    public void A_caret_moved_across_lines_of_different_heights_takes_each_lines_height()
    {
        var w = Mount(() => RichTextArea(rows: 6).W(300), out var area);
        area.Formatting.SetText("Big\nsmall", [new FormatRun(0, 3, new TextFormat(Size: 30))]);
        area.Select(9, 9);
        w.Draw();
        float small = w.Scene.Quad(FindCaret(w.Scene)).Bounds.Height;
        MovesInPlace(w, Key.Up);
        Assert.True(w.Scene.Quad(FindCaret(w.Scene)).Bounds.Height > small * 1.5f);
        w.Dispose();
    }

    [Fact]
    public void An_inactive_window_draws_no_caret()
    {
        var w = Mount(() => TextField("x"), out _);
        int quads = w.Scene.QuadCount;
        w.Dispatch(new WindowFocusEvent(false));
        w.Draw();
        Assert.Equal(quads - 1, w.Scene.QuadCount);
        w.Dispatch(new WindowFocusEvent(true));
        w.Draw();
        Assert.Equal(quads, w.Scene.QuadCount);
        w.Dispose();
    }

    /// <summary>The caret: the last quad one device pixel... two at @2x, wide.</summary>
    static int FindCaret(Scene scene)
    {
        for (int i = scene.QuadCount - 1; i >= 0; i--)
            if (scene.Quad(i).Bounds.Width == 2) return i;
        throw new InvalidOperationException("no caret");
    }

    [Fact]
    public void The_input_method_is_told_where_the_caret_is_on_every_line()
    {
        var host = new WindowHostTests.RecordingHost(TextSystem.CreateDefault());
        var w = Mount(host, () => TextArea().W(240), out var area);
        w.Draw();
        float start = host.TextCursor;
        Type(w, "hello");
        w.Draw();
        Assert.True(host.TextCursor > start + 20, $"{host.TextCursor}");
        float top = host.TextArea.Y;
        Press(w, Key.Enter);
        w.Draw();
        Assert.Equal(top + TextStyle.Default.LineBoxHeight, host.TextArea.Y, 1);   // the next line down
        w.Dispose();
    }
}
