using System.Text;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The single-line text field, driven the way a window drives it: key, text and pointer events.</summary>
public class TextFieldTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    static readonly Modifiers Primary = ModifierKeys.Primary;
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

    /// <summary>Make text until the memory that holds all of a window's text has moved, twice.</summary>
    static void Outgrow(UiStore store)
    {
        for (int i = 0; i < 2; i++)
        {
            for (int had = store.Arena.Capacity; store.Arena.Capacity == had;)
            {
                Text(new string('.', store.Arena.Capacity / 2));
            }
        }
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("filtered")]
    [InlineData("undone")]
    [InlineData("redone")]
    public void What_a_handler_is_given_stays_readable_while_it_makes_more_text(string when)
    {
        string words = string.Concat(Enumerable.Range(0, 400).Select(static i => $"word {i} "));
        string? seen = null, copied = null;
        bool on = false;
        Node other = default, field = default;
        void Heard(ReadOnlySpan<char> text)
        {
            if (on)
            {
                on = false;
                Outgrow(field.Store);
                field.Store.Arena.Chars.Outgrown.Should().Be(2);
                other.SetText(text);
                (seen, copied) = (text.ToString(), other.Text);
            }
        }

        var window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol().P(20)
            .Child(field = TextArea(words, changed: when == "changed" ? Heard : null))
            .Child(other = Text("")));
        if (when != "changed")
        {
            field.FilterEdits((text, _, _, _, _) =>
            {
                Heard(text);
                return true;
            });
        }

        field.Focus();
        window.Draw();
        field.Select(words.Length, words.Length);
        if (when is "undone" or "redone")
        {
            Type(window, "!");
        }

        if (when == "redone")
        {
            Press(window, Key.Z, Primary);
        }

        on = true;
        switch (when)
        {
            case "undone":
                Press(window, Key.Z, Primary);
                break;
            case "redone":
                Press(window, Key.Z, Primary | Modifiers.Shift);
                break;
            default:
                Type(window, "!");
                break;
        }

        string expected = when is "changed" or "undone" ? words + "!" : words;
        seen.Should().Be(expected);
        copied.Should().Be(expected);
        field.Store.Arena.Chars.Outgrown.Should().Be(0);
        window.Dispose();
    }

    [Fact]
    public void A_handler_that_throws_or_closes_its_window_leaves_no_text_memory_behind()
    {
        SignalWindow? window = null;
        Node field = default;
        bool closes = false;
        window = SignalWindow.Mount(Host, () => Div().Child(field = TextField("words", changed: text =>
        {
            Outgrow(field.Store);
            if (!closes)
            {
                throw new InvalidOperationException("no");
            }

            window!.Dispose();
            text.ToString().Should().Be("!!words");
        })));
        field.Focus();
        window.Draw();
        field.Select(0, 0);
        var chars = field.Store.Arena.Chars;
        FluentActions.Invoking(() => Type(window, "!")).Should().Throw<InvalidOperationException>().WithMessage("no");
        chars.Outgrown.Should().Be(0);
        closes = true;
        Type(window, "!");
        chars.Outgrown.Should().Be(0);
    }

    [Fact]
    public void Text_that_gets_parts_keeps_what_it_said_when_that_makes_the_memory_grow()
    {
        string words = string.Concat(Enumerable.Range(0, 400).Select(static i => $"word {i} "));
        Node text = default;
        using var window = SignalWindow.Mount(Host, () => Div().Child(text = Text(words)));
        var arena = text.Store.Arena;
        while (arena.Used + TextArena.CapacityOf(TextArena.ClassFor(words.Length)) <= arena.Capacity)
        {
            Text(new string('.', 64));
        }

        text.Child(Text("more"));
        text.ChildNodes.First().Text.Should().Be(words);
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
        Press(window, Key.Backspace).Should().BeTrue();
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
        Press(window, Key.Left);
        Press(window, Key.Left);
        field.Selection.Caret.Should().Be(1 + Family.Length);
        Press(window, Key.Backspace);
        field.Text.Should().Be("aéb");
        Press(window, Key.Delete);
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
        Press(window, Key.Left);
        field.Selection.Should().Be((0, 0));
        Press(window, Key.Right, w);
        Press(window, Key.Right, w | Modifiers.Shift);
        Press(window, Key.Right);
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
        Press(window, Key.Tab);
        log.Should().Equal(["root Tab"]);
        log.Clear();
        Press(window, Key.Enter).Should().BeTrue();
        Press(window, Key.Escape).Should().BeFalse();
        Press(window, Key.Left).Should().BeTrue();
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
            .Child(Div().Flex().Child(probe = Text("alpha "))));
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

        Down(300); Up(300);
        field.Selection.Should().Be((16, 16));
        Down(beta + 0.5f, m: Modifiers.Shift); Up(beta + 0.5f);
        field.Selection.Should().Be((16, 6));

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
        float left = box.X + 10;
        window.Draw();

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
