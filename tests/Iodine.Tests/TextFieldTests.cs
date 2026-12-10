using System.Text;
using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

/// <summary>The single-line text field, driven the way a window drives it: key, text and pointer events.</summary>
public class TextFieldTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    const string Family = "\U0001F468‍\U0001F469‍\U0001F467";

    static void Type(SignalWindow w, string s)
    {
        foreach (var r in s.EnumerateRunes()) Assert.True(w.Dispatch(new TextInputEvent(r)));
    }

    static bool Press(SignalWindow w, Key key, Modifiers m = Modifiers.None) => w.Dispatch(new KeyDownEvent(key, m));

    /// <summary>One field, focused and drawn, in a window that logs keys reaching its root.</summary>
    static SignalWindow Mount(Func<Node> field, out Node node, List<string>? log = null)
    {
        Node made = default;
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol().P(20)
            .OnKeyDown(k => { log?.Add($"root {k.Key}"); return false; })
            .Child(made = field()));
        made.Focus();
        window.Draw();
        node = made;
        return window;
    }

    [Fact]
    public void Typing_sets_the_bound_signal_and_setting_the_signal_replaces_the_text()
    {
        var name = Signal("");
        var window = Mount(() => TextField(name, "Your name"), out var field);
        var placeholder = field.ChildNodes.ElementAt(1);
        Assert.False(placeholder.Style.Hidden);

        Type(window, "Ada");
        Assert.Equal("Ada", name.Value);
        Assert.Equal("Ada", field.Text);
        Assert.Equal((3, 3), field.Selection);
        Assert.True(placeholder.Style.Hidden);

        name.Value = "Grace Hopper";
        Assert.Equal("Grace Hopper", field.Text);
        Assert.Equal((12, 12), field.Selection);

        for (int i = 0; i < 12; i++) Press(window, Key.Backspace);
        Assert.Equal("", name.Value);
        Assert.False(placeholder.Style.Hidden);
        Assert.True(Press(window, Key.Backspace));   // at the start: taken, and nothing happens
        window.Dispose();
    }

    [Fact]
    public void An_unbound_field_reports_each_edit_as_a_span_and_code_changes_are_not_reported()
    {
        var seen = new List<string>();
        var window = Mount(() => TextField("ab", changed: s => seen.Add(s.ToString())), out var field);
        Type(window, "c");
        Press(window, Key.Backspace);
        Press(window, Key.Backspace);
        Assert.Equal(["abc", "ab", "a"], seen);
        field.Text = "set by code";
        Assert.Equal(["abc", "ab", "a"], seen);
        Assert.Equal((11, 11), field.Selection);
        window.Dispose();
    }

    [Fact]
    public void The_caret_and_deletion_move_over_whole_graphemes()
    {
        var window = Mount(() => TextField(), out var field);
        Type(window, "a" + Family + "éb");
        Assert.Equal("a" + Family + "éb", field.Text);
        Press(window, Key.Left);                     // before b
        Press(window, Key.Left);                     // before é (two chars)
        Assert.Equal(1 + Family.Length, field.Selection.Caret);
        Press(window, Key.Backspace);                // the whole family
        Assert.Equal("aéb", field.Text);
        Press(window, Key.Delete);                   // é, accent and all
        Assert.Equal("ab", field.Text);
        Press(window, Key.Right, Modifiers.Shift);
        Assert.Equal((1, 2), field.Selection);
        field.Select(0, 99);
        Assert.Equal((0, 2), field.Selection);
        window.Dispose();
    }

    [Fact]
    public void Word_and_line_keys_move_select_and_delete()
    {
        var w = ModifierKeys.Word;
        var window = Mount(() => TextField("hello brave new world").W(400), out var field);
        Assert.Equal((21, 21), field.Selection);

        Press(window, Key.Left, w);
        Assert.Equal((16, 16), field.Selection);
        Press(window, Key.Right, w | Modifiers.Shift);
        Assert.Equal((16, 21), field.Selection);
        Type(window, "there");
        Assert.Equal("hello brave new there", field.Text);

        Press(window, Key.Home);
        Assert.Equal((0, 0), field.Selection);
        Press(window, Key.End, Modifiers.Shift);
        Assert.Equal((0, 21), field.Selection);
        Press(window, Key.Left);                     // collapses to the selection's start
        Assert.Equal((0, 0), field.Selection);
        Press(window, Key.Right, w);
        Press(window, Key.Right, w | Modifiers.Shift);
        Press(window, Key.Right);                    // collapses to its end
        Assert.Equal((11, 11), field.Selection);

        Press(window, Key.Backspace, w);
        Assert.Equal("hello  new there", field.Text);
        Press(window, Key.Delete, w);
        Assert.Equal("hello  there", field.Text);
        if (ModifierKeys.Line != Modifiers.None)
        {
            Press(window, Key.Right, ModifierKeys.Line);
            Assert.Equal(12, field.Selection.Caret);
            Press(window, Key.Backspace, ModifierKeys.Line);
            Assert.Equal("", field.Text);
        }
        window.Dispose();
    }

    [Fact]
    public void Select_all_copy_cut_and_paste_go_through_the_windows_clipboard()
    {
        var p = ModifierKeys.Primary;
        var window = Mount(() => TextField("copy me"), out var field);
        var clipboard = new LocalClipboard();
        window.Clipboard = clipboard;

        Press(window, Key.A, p);
        Assert.Equal((0, 7), field.Selection);
        Press(window, Key.C, p);
        Assert.Equal("copy me", clipboard.GetText());
        Press(window, Key.X, p);
        Assert.Equal("", field.Text);
        Press(window, Key.V, p);
        Press(window, Key.V, p);
        Assert.Equal("copy mecopy me", field.Text);

        // One line: pasted line breaks and tabs become spaces.
        clipboard.SetText("one\ntwo\r\nthree\tfour");
        Press(window, Key.A, p);
        Press(window, Key.V, p);
        Assert.Equal("one two three four", field.Text);
        window.Dispose();
    }

    [Fact]
    public void Keys_a_field_does_not_use_go_on_to_its_handlers_and_ancestors()
    {
        var log = new List<string>();
        Node second = default;
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol()
            .OnKeyDown(k => { log.Add($"root {k.Key}"); return false; })
            .Child(TextField("one").OnKeyDown(k => { log.Add($"field {k.Key}"); return k.Key == Key.Enter; }))
            .Child(second = TextField("two")));
        window.Draw();
        Press(window, Key.Tab);                      // nothing focused yet: the root hears Tab, then focus moves
        Assert.Equal(["root Tab"], log);
        log.Clear();
        Assert.True(Press(window, Key.Enter));
        Assert.False(Press(window, Key.Escape));
        Assert.True(Press(window, Key.Left));        // the field's own: nobody else hears it
        Assert.False(Press(window, Key.F5, ModifierKeys.Primary));
        Assert.Equal(["field Enter", "field Escape", "root Escape", "field F5", "root F5"], log);
        Press(window, Key.Tab);
        Assert.Equal(second, window.Focused);
        window.Dispose();
    }

    [Fact]
    public void Pointer_presses_place_the_caret_select_words_and_drag_selections()
    {
        Node probe = default;
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol().P(20)
            .Child(TextField("alpha beta gamma").W(400))
            .Child(Div().Flex().Child(probe = Text("alpha "))));   // same font, sized to fit: its width is where "beta" starts
        window.Draw();
        var field = window.Root.ChildNodes.First();
        var line = field.ChildNodes.First();
        var origin = line.WindowPosition;
        float beta = probe.Layout.Width;
        float y = origin.Y + 4;

        void Down(float x, int clicks = 1, Modifiers m = Modifiers.None) =>
            window.Dispatch(new MouseDownEvent(new Point(origin.X + x, y), MouseButton.Left, m, clicks));
        void Up(float x) => window.Dispatch(new MouseUpEvent(new Point(origin.X + x, y), MouseButton.Left));

        Down(-3); Up(-3);
        Assert.Equal(field, window.Focused);
        Assert.Equal((0, 0), field.Selection);
        Down(beta + 0.5f); Up(beta + 0.5f);
        Assert.Equal((6, 6), field.Selection);
        Down(beta + 3, clicks: 2); Up(beta + 3);
        Assert.Equal((6, 10), field.Selection);
        Down(beta + 3, clicks: 3); Up(beta + 3);
        Assert.Equal((0, 16), field.Selection);

        Down(300); Up(300);                          // past the text
        Assert.Equal((16, 16), field.Selection);
        Down(beta + 0.5f, m: Modifiers.Shift); Up(beta + 0.5f);
        Assert.Equal((16, 6), field.Selection);

        // A drag extends from the press, and keeps extending outside the field until release.
        Down(-3);
        window.Dispatch(new MouseMoveEvent(new Point(origin.X + beta + 0.5f, y)));
        Assert.Equal((0, 6), field.Selection);
        window.Dispatch(new MouseMoveEvent(new Point(origin.X + 2000, y + 200)));
        Assert.Equal((0, 16), field.Selection);
        Up(2000);
        window.Dispatch(new MouseMoveEvent(new Point(origin.X - 50, y)));
        Assert.Equal((0, 16), field.Selection);
        window.Dispose();
    }

    [Fact]
    public void A_long_line_scrolls_to_keep_the_caret_in_view()
    {
        var window = Mount(() => TextField(new string('m', 200)).W(120), out var field);
        var line = field.ChildNodes.First();
        var box = field.WindowPosition;
        float left = box.X + 10;   // inside the border and padding
        window.Draw();

        // Scrolled to the end: the field's left edge shows a character far into the line.
        window.Dispatch(new MouseDownEvent(new Point(left, box.Y + 10), MouseButton.Left));
        window.Dispatch(new MouseUpEvent(new Point(left, box.Y + 10), MouseButton.Left));
        Assert.InRange(field.Selection.Caret, 150, 199);

        Press(window, Key.Home);
        window.Draw();
        window.Dispatch(new MouseDownEvent(new Point(left, box.Y + 10), MouseButton.Left));
        window.Dispatch(new MouseUpEvent(new Point(left, box.Y + 10), MouseButton.Left));
        Assert.Equal(0, field.Selection.Caret);
        Assert.True(line.Layout.Width > 120);
        window.Dispose();
    }

    [Fact]
    public void Removing_a_focused_field_drops_focus_and_its_edits_go_nowhere()
    {
        var show = Signal<IReadOnlyList<int>>([1]);
        var made = new Dictionary<int, Node>();
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol()
            .For(show, i => made[i] = TextField("x")));
        window.Draw();
        made[1].Focus();
        Type(window, "y");
        show.Value = [];
        Assert.False(window.Focused.IsAlive);
        Assert.False(window.Dispatch(new TextInputEvent(new Rune('z'))));
        Assert.False(Press(window, Key.Backspace));
        window.Draw();
        window.Dispose();
    }

    [Fact]
    public void Disposing_a_window_frees_its_fields()
    {
        var before = LiveCounts;
        var name = Signal("ada");
        var window = Mount(() => TextField(name, "placeholder"), out _);
        Type(window, " lovelace");
        window.Dispose();
        Assert.Equal(before, LiveCounts);
    }
}
