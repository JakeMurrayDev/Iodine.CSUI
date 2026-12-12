using System.Text;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The single-line text field, driven the way a window drives it: key, text and pointer events.</summary>
public class TextFieldTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    const string Family = "\U0001F468‍\U0001F469‍\U0001F467";

    static void Type(SignalWindow w, string s)
    {
        foreach (var r in s.EnumerateRunes())
        {
            w.Dispatch(new TextInputEvent(r)).Should().BeTrue();
        }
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
        placeholder.Style.Hidden.Should().BeFalse();

        Type(window, "Ada");
        name.Value.Should().Be("Ada");
        field.Text.Should().Be("Ada");
        field.Selection.Should().Be((3, 3));
        placeholder.Style.Hidden.Should().BeTrue();

        name.Value = "Grace Hopper";
        field.Text.Should().Be("Grace Hopper");
        field.Selection.Should().Be((12, 12));

        for (int i = 0; i < 12; i++)
        {
            Press(window, Key.Backspace);
        }

        name.Value.Should().Be("");
        placeholder.Style.Hidden.Should().BeFalse();
        Press(window, Key.Backspace).Should().BeTrue();   // at the start: taken, and nothing happens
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
        seen.Should().Equal(["abc", "ab", "a"]);
        field.Text = "set by code";
        seen.Should().Equal(["abc", "ab", "a"]);
        field.Selection.Should().Be((11, 11));
        window.Dispose();
    }

    [Fact]
    public void The_caret_and_deletion_move_over_whole_graphemes()
    {
        var window = Mount(() => TextField(), out var field);
        Type(window, "a" + Family + "éb");
        field.Text.Should().Be("a" + Family + "éb");
        Press(window, Key.Left);                     // before b
        Press(window, Key.Left);                     // before é (two chars)
        field.Selection.Caret.Should().Be(1 + Family.Length);
        Press(window, Key.Backspace);                // the whole family
        field.Text.Should().Be("aéb");
        Press(window, Key.Delete);                   // é, accent and all
        field.Text.Should().Be("ab");
        Press(window, Key.Right, Modifiers.Shift);
        field.Selection.Should().Be((1, 2));
        field.Select(0, 99);
        field.Selection.Should().Be((0, 2));
        window.Dispose();
    }

    [Fact]
    public void Word_and_line_keys_move_select_and_delete()
    {
        var w = ModifierKeys.Word;
        var window = Mount(() => TextField("hello brave new world").W(400), out var field);
        field.Selection.Should().Be((21, 21));

        Press(window, Key.Left, w);
        field.Selection.Should().Be((16, 16));
        Press(window, Key.Right, w | Modifiers.Shift);
        field.Selection.Should().Be((16, 21));
        Type(window, "there");
        field.Text.Should().Be("hello brave new there");

        Press(window, Key.Home);
        field.Selection.Should().Be((0, 0));
        Press(window, Key.End, Modifiers.Shift);
        field.Selection.Should().Be((0, 21));
        Press(window, Key.Left);                     // collapses to the selection's start
        field.Selection.Should().Be((0, 0));
        Press(window, Key.Right, w);
        Press(window, Key.Right, w | Modifiers.Shift);
        Press(window, Key.Right);                    // collapses to its end
        field.Selection.Should().Be((11, 11));

        Press(window, Key.Backspace, w);
        field.Text.Should().Be("hello  new there");
        Press(window, Key.Delete, w);
        field.Text.Should().Be("hello  there");
        if (ModifierKeys.Line != Modifiers.None)
        {
            Press(window, Key.Right, ModifierKeys.Line);
            field.Selection.Caret.Should().Be(12);
            Press(window, Key.Backspace, ModifierKeys.Line);
            field.Text.Should().Be("");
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
        field.Selection.Should().Be((0, 7));
        Press(window, Key.C, p);
        clipboard.GetText().Should().Be("copy me");
        Press(window, Key.X, p);
        field.Text.Should().Be("");
        Press(window, Key.V, p);
        Press(window, Key.V, p);
        field.Text.Should().Be("copy mecopy me");

        // One line: pasted line breaks and tabs become spaces.
        clipboard.SetText("one\ntwo\r\nthree\tfour");
        Press(window, Key.A, p);
        Press(window, Key.V, p);
        field.Text.Should().Be("one two three four");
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
        log.Should().Equal(["root Tab"]);
        log.Clear();
        Press(window, Key.Enter).Should().BeTrue();
        Press(window, Key.Escape).Should().BeFalse();
        Press(window, Key.Left).Should().BeTrue();        // the field's own: nobody else hears it
        Press(window, Key.F5, ModifierKeys.Primary).Should().BeFalse();
        log.Should().Equal(["field Enter", "field Escape", "root Escape", "field F5", "root F5"]);
        Press(window, Key.Tab);
        window.Focused.Should().Be(second);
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
        window.Focused.Should().Be(field);
        field.Selection.Should().Be((0, 0));
        Down(beta + 0.5f); Up(beta + 0.5f);
        field.Selection.Should().Be((6, 6));
        Down(beta + 3, clicks: 2); Up(beta + 3);
        field.Selection.Should().Be((6, 10));
        Down(beta + 3, clicks: 3); Up(beta + 3);
        field.Selection.Should().Be((0, 16));

        Down(300); Up(300);                          // past the text
        field.Selection.Should().Be((16, 16));
        Down(beta + 0.5f, m: Modifiers.Shift); Up(beta + 0.5f);
        field.Selection.Should().Be((16, 6));

        // A drag extends from the press, and keeps extending outside the field until release.
        Down(-3);
        window.Dispatch(new MouseMoveEvent(new Point(origin.X + beta + 0.5f, y)));
        field.Selection.Should().Be((0, 6));
        window.Dispatch(new MouseMoveEvent(new Point(origin.X + 2000, y + 200)));
        field.Selection.Should().Be((0, 16));
        Up(2000);
        window.Dispatch(new MouseMoveEvent(new Point(origin.X - 50, y)));
        field.Selection.Should().Be((0, 16));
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
        field.Selection.Caret.Should().BeInRange(150, 199);

        Press(window, Key.Home);
        window.Draw();
        window.Dispatch(new MouseDownEvent(new Point(left, box.Y + 10), MouseButton.Left));
        window.Dispatch(new MouseUpEvent(new Point(left, box.Y + 10), MouseButton.Left));
        field.Selection.Caret.Should().Be(0);
        (line.Layout.Width > 120).Should().BeTrue();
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
        window.Focused.IsAlive.Should().BeFalse();
        window.Dispatch(new TextInputEvent(new Rune('z'))).Should().BeFalse();
        Press(window, Key.Backspace).Should().BeFalse();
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
        LiveCounts.Should().Be(before);
    }
}
