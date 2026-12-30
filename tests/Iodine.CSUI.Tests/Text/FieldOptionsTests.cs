using System.Text;

using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Read-only fields, length limits, password fields and the edit actions, driven as a person would.</summary>
public class FieldOptionsTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    const string Family = "\U0001F468‍\U0001F469‍\U0001F467";
    static readonly Modifiers P = ModifierKeys.Primary;

    static void Type(SignalWindow w, string s)
    {
        foreach (var r in s.EnumerateRunes())
        {
            w.Dispatch(new TextInputEvent(r));
        }
    }

    static bool Press(SignalWindow w, Key key, Modifiers m = Modifiers.None) => w.Dispatch(new KeyDownEvent(key, m));

    static SignalWindow Mount(Func<Node> field, out Node node, IRenderHost? host = null)
    {
        Node made = default;
        var window = SignalWindow.Mount(host ?? Host, () => Div().SizeFull().FlexCol().P(20).Child(made = field()));
        window.Clipboard = new LocalClipboard();
        made.Focus();
        window.Draw();
        node = made;
        return window;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_fields_filter_and_listeners_are_given_stays_put_while_they_make_the_text_store_grow(bool rich) => TestWindow.Run(() =>
    {
        Node other = default;
        var heard = new List<string>();
        var window = Mount(() =>
        {
            other = Text("");
            return (rich ? RichTextArea("abc") : TextField("abc"))
                .FilterEdits((text, _, _, _, _) => { Hear(text); return true; })
                .OnTextChange(Hear);
        }, out var field);
        field.Select(3, 3);

        Type(window, "d");
        Press(window, Key.Z, P);
        Press(window, Key.Z, P | Modifiers.Shift);
        heard.Should().Equal("abc", "abcd", "abcd", "abc", "abc", "abcd");
        window.Dispose();

        void Hear(ReadOnlySpan<char> text)
        {
            var arena = other.Store.Arena;
            text.Overlaps(arena.Chars.AsSpan()).Should().BeFalse("the store moves as it grows");
            int length = arena.Chars.Length;
            other.Text = new string('x', length + 1);
            arena.Chars.Length.Should().BeGreaterThan(length);
            heard.Add(text.ToString());
        }
    });

    [Fact]
    public void A_key_acts_on_the_text_as_it_is_once_the_field_was_asked_whether_to_pass_it() => TestWindow.Run(() =>
    {
        Node made = default;
        var window = Mount(() => made = TextField("short").PassKeys((in KeyDownEvent _, int _, int _, int _) =>
        {
            made.Text = "a much longer text";
            return false;
        }), out var field);
        Press(window, Key.Left, ModifierKeys.Word);
        field.Selection.Should().Be((14, 14));
        window.Dispose();
    });

    [Fact]
    public void A_read_only_field_selects_and_copies_but_changes_nothing()
    {
        var text = Signal("fixed text");
        var window = Mount(() => TextField(text).ReadOnly(), out var field);
        field.States.HasFlag(NodeStates.ReadOnly).Should().BeTrue();

        Type(window, "x");
        Press(window, Key.Backspace);
        Press(window, Key.Enter);
        text.Value.Should().Be("fixed text");

        Press(window, Key.Left, Modifiers.Shift);
        Press(window, Key.Left, Modifiers.Shift);
        field.Selection.Should().Be((10, 8));
        Press(window, Key.C, P);
        window.Clipboard.GetText().Should().Be("xt");
        Press(window, Key.X, P);
        Press(window, Key.V, P);
        window.Dispatch(new CompositionEvent("か", 0, 1));
        field.Text.Should().Be("fixed text");

        Press(window, Key.A, P);
        field.Selection.Should().Be((0, 10));
        window.Accessibility().Get(Role.TextField).States.HasFlag(AccessStates.ReadOnly).Should().BeTrue();
        window.Dispose();
    }

    [Fact]
    public void A_bound_read_only_state_follows_its_signal_and_takes_text_input_away_while_on()
    {
        var host = new WindowHostTests.RecordingHost(TextSystem.CreateDefault());
        var locked = Signal(true);
        var window = Mount(() => TextField("abc").ReadOnly(() => locked.Value), out var field, host);
        host.TextInput.Should().BeFalse();
        Type(window, "d");
        field.Text.Should().Be("abc");

        locked.Value = false;
        window.Draw();
        host.TextInput.Should().BeTrue();
        Type(window, "d");
        field.Text.Should().Be("abcd");
        field.States.HasFlag(NodeStates.ReadOnly).Should().BeFalse();
        Press(window, Key.Z, P);
        field.Text.Should().Be("abc");

        locked.Value = true;
        window.Draw();
        host.TextInput.Should().BeFalse();
        Press(window, Key.Z, P | Modifiers.Shift);
        field.Text.Should().Be("abc");
        window.Dispose();
    }

    [Fact]
    public void A_length_limit_counts_graphemes_refuses_typing_past_it_and_cuts_a_paste_to_fit()
    {
        var window = Mount(() => TextField("ab").MaxLength(4), out var field);
        Type(window, "c" + Family + "de");
        field.Text.Should().Be("abc" + Family);

        Press(window, Key.Backspace);
        Press(window, Key.Backspace);
        window.Clipboard.SetText("xyz");
        Press(window, Key.V, P);
        field.Text.Should().Be("abxy");

        Press(window, Key.A, P);
        window.Clipboard.SetText("123456");
        Press(window, Key.V, P);
        field.Text.Should().Be("1234");

        field.Text = "longer than four";
        field.Text.Should().Be("longer than four");
        Press(window, Key.Backspace);
        field.Text.Should().Be("longer than fou");
        Type(window, "r");
        field.Text.Should().Be("longer than fou");
        window.Dispose();
    }

    [Fact]
    public void A_password_field_shows_a_mask_tells_its_listeners_the_text_and_never_copies_it()
    {
        char mask = PlatformConventions.Current.MaskCharacter;
        var password = Signal("");
        var heard = new List<string>();
        var window = Mount(() => SecureField(password, "Password").FilterEdits((text, _, _, _, _) => { heard.Add(text.ToString()); return true; }), out var field);

        Type(window, "pa" + Family + "s");
        password.Value.Should().Be("pa" + Family + "s");
        field.Text.Should().Be(new string(mask, 4));
        field.Selection.Should().Be((4, 4));
        heard.Take(3).Should().Equal(["", "p", "pa"]);
        heard.Should().OnlyContain(h => !h.Contains(mask));

        Press(window, Key.Left);
        Press(window, Key.Backspace);
        password.Value.Should().Be("pas");
        field.Text.Should().Be(new string(mask, 3));

        Press(window, Key.A, P);
        Press(window, Key.C, P);
        Press(window, Key.X, P);
        window.Clipboard.GetText().Should().BeNull();
        password.Value.Should().Be("pas");
        window.CanDispatch<Edit.Copy>().Should().BeFalse();
        window.CanDispatch<Edit.Cut>().Should().BeFalse();

        window.Clipboard.SetText("s3cret");
        Press(window, Key.V, P);
        password.Value.Should().Be("s3cret");
        Press(window, Key.Z, P);
        password.Value.Should().Be("s3cret");

        window.Dispatch(new CompositionEvent("か", 0, 1));
        field.Text.Should().Be(new string(mask, 6));

        var access = window.Accessibility().Get(Role.PasswordField);
        access.Value.Should().Be(new string(mask, 6));

        password.Value = "new";
        field.Text.Should().Be(new string(mask, 3));
        window.Dispose();
    }

    [Fact]
    public void Revealing_a_password_shows_its_text_and_keeps_the_caret_where_it_was_in_it()
    {
        char mask = PlatformConventions.Current.MaskCharacter;
        var shown = Signal(false);
        var window = Mount(() => SecureField(Family + "ab").Revealed(() => shown.Value), out var field);
        Press(window, Key.Left);
        field.Selection.Should().Be((2, 2));

        shown.Value = true;
        field.Text.Should().Be(Family + "ab");
        field.Selection.Should().Be((Family.Length + 1, Family.Length + 1));
        Type(window, "X");
        field.Text.Should().Be(Family + "aXb");

        shown.Value = false;
        field.Text.Should().Be(new string(mask, 4));
        field.Selection.Should().Be((3, 3));
        window.Dispose();
    }

    [Fact]
    public void A_revealed_password_stays_out_of_the_word_cache_and_is_cleared_where_it_lay_once_hidden()
    {
        const string Secret = "zqxjvkwb";
        char mask = PlatformConventions.Current.MaskCharacter;
        var shown = Signal(false);
        var window = Mount(() => SecureField(Secret).Revealed(() => shown.Value), out var field);
        var store = field.Store;
        int words = Host.Text.Shaper.CacheStats.Words;

        shown.Value = true;
        window.Draw();
        new string(store.Arena.Chars.AsSpan()).Should().Contain(Secret);
        Host.Text.Shaper.CacheStats.Words.Should().Be(words);
        Host.Text.Shaper.Glyphs.AsSpan(0, Secret.Length).IndexOfAnyExcept(default(Iodine.CSUI.Typography.ShapedGlyph)).Should().Be(-1);
        window.Accessibility().Get(Role.PasswordField).Value.Should().Be(new string(mask, Secret.Length));

        Type(window, "q");
        window.Draw();
        shown.Value = false;
        window.Draw();
        new string(store.Arena.Chars.AsSpan()).Should().NotContain(Secret[..4]);
        field.Text.Should().Be(new string(mask, Secret.Length + 1));

        shown.Value = true;
        window.Draw();
        window.Dispose();
        new string(store.Arena.Chars.AsSpan()).Should().NotContain(Secret[..4]);
    }

    [Fact]
    public void A_password_field_asks_for_password_input_and_a_plain_field_for_text()
    {
        var host = new WindowHostTests.RecordingHost(TextSystem.CreateDefault());
        Node plain = default;
        var window = Mount(() => Div().FlexCol().Children(SecureField("x"), plain = TextField("y")), out _, host);
        window.Dispatch(new KeyDownEvent(Key.Tab));
        window.Draw();
        host.TextKind.Should().Be(TextInputKind.Password);
        window.Dispatch(new KeyDownEvent(Key.Tab));
        window.Draw();
        window.Focused.Should().Be(plain);
        host.TextKind.Should().Be(TextInputKind.Text);
        window.Dispose();
    }

    [Fact]
    public void A_password_field_freed_with_its_window_clears_its_characters()
    {
        var window = Mount(() => SecureField("hunter2"), out var field);
        var secret = field.Store.EditorRef(field.Id).Secret!;
        window.Dispose();
        secret.Text.Length.Should().Be(0);
    }

    [Fact]
    public void Edit_actions_say_whether_they_apply_and_do_what_the_keys_do()
    {
        var window = Mount(() => TextField("hello"), out var field);
        window.CanDispatch<Edit.Copy>().Should().BeFalse();
        window.CanDispatch<Edit.Undo>().Should().BeFalse();
        window.CanDispatch<Edit.SelectAll>().Should().BeTrue();
        window.CanDispatch<Edit.Paste>().Should().BeFalse();

        window.DispatchAction(new Edit.SelectAll()).Should().BeTrue();
        field.Selection.Should().Be((0, 5));
        window.CanDispatch<Edit.Copy>().Should().BeTrue();
        window.DispatchAction(new Edit.Copy()).Should().BeTrue();
        window.Clipboard.GetText().Should().Be("hello");
        window.DispatchAction(new Edit.Cut()).Should().BeTrue();
        field.Text.Should().Be("");
        window.CanDispatch<Edit.Undo>().Should().BeTrue();
        window.DispatchAction(new Edit.Paste()).Should().BeTrue();
        window.DispatchAction(new Edit.Paste()).Should().BeTrue();
        field.Text.Should().Be("hellohello");
        window.DispatchAction(new Edit.Undo()).Should().BeTrue();
        field.Text.Should().Be("hello");
        window.DispatchAction(new Edit.Redo()).Should().BeTrue();
        field.Text.Should().Be("hellohello");

        Press(window, Key.Left, Modifiers.Shift);
        window.DispatchAction(new Edit.Delete()).Should().BeTrue();
        field.Text.Should().Be("hellohell");
        window.Clipboard.GetText().Should().Be("hello");

        field.ReadOnly();
        window.CanDispatch<Edit.Paste>().Should().BeFalse();
        window.CanDispatch<Edit.Undo>().Should().BeFalse();
        window.DispatchAction(new Edit.Paste()).Should().BeFalse();
        Press(window, Key.A, P);
        window.CanDispatch<Edit.Copy>().Should().BeTrue();
        window.CanDispatch<Edit.Cut>().Should().BeFalse();
        window.Dispose();
    }

    [Fact]
    public void Selectable_text_and_a_list_of_several_take_select_all_and_copy_as_actions()
    {
        Node label = default;
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().P(20).Child(label = Text("Read me").Selectable()));
        window.Clipboard = new LocalClipboard();
        label.Focus();
        window.Draw();
        window.CanDispatch<Edit.Copy>().Should().BeFalse();
        window.DispatchAction(new Edit.SelectAll()).Should().BeTrue();
        window.DispatchAction(new Edit.Copy()).Should().BeTrue();
        window.Clipboard.GetText().Should().Be("Read me");
        window.CanDispatch<Edit.Paste>().Should().BeFalse();
        window.Dispose();

        var items = new ListCollection<string, string>(() => ["a", "b", "c"], s => s, s => s);
        var chosen = new SelectionModel<string>(SelectionMode.Multiple);
        var list = new SelectableList<string>(items, chosen);
        var window2 = SignalWindow.Mount(Host, () => list.Root(Div().FlexCol())
            .For<string>(() => ["a", "b", "c"], s => list.Row(Div().H(20).Child(Text(s)), s)));
        window2.Draw();
        list.RowOf("a").Focus();
        window2.CanDispatch<Edit.SelectAll>().Should().BeTrue();
        window2.DispatchAction(new Edit.SelectAll()).Should().BeTrue();
        chosen.Count.Should().Be(3);
        window2.Dispose();
    }

    [Fact]
    public void The_edit_menu_enables_its_items_by_what_applies_where_focus_is()
    {
        var window = Mount(() => TextField("menu"), out _);
        var items = NativeMenuBar.Edit().Items;
        bool Enabled(string label) => items.First(i => i.Text == label).StateIn(window).Enabled;
        Enabled("Copy").Should().BeFalse();
        Enabled("Select All").Should().BeTrue();
        Enabled("Undo").Should().BeFalse();
        Press(window, Key.A, P);
        Enabled("Copy").Should().BeTrue();
        Enabled("Cut").Should().BeTrue();
        Type(window, "x");
        Enabled("Undo").Should().BeTrue();
        window.Dispose();
    }

    [Fact]
    public void Typing_erasing_and_moving_in_a_password_field_and_a_limited_field_allocate_nothing()
    {
        var shown = Signal(false);
        var window = Mount(() => SecureField("", changed: static _ => { }).Revealed(() => shown.Value), out _);
        long bytes = Allocation.Steady(i =>
        {
            switch (i & 7)
            {
                case 0 or 1 or 2: window.Dispatch(new TextInputEvent(new Rune('a' + (i & 7)))); break;
                case 3: window.Dispatch(new KeyDownEvent(Key.Left)); break;
                case 4: window.Dispatch(new KeyDownEvent(Key.Backspace)); break;
                case 5: shown.Value = !shown.Value; break;
                default: window.Dispatch(new KeyDownEvent(Key.Backspace)); window.Dispatch(new KeyDownEvent(Key.End)); break;
            }

            window.Draw();
        }, 80, 80);
        bytes.Should().Be(0);
        window.Dispose();

        var limited = Mount(() => TextField("abc", changed: static _ => { }).MaxLength(3), out _);
        bytes = Allocation.Steady(i =>
        {
            limited.Dispatch(new TextInputEvent(new Rune('x')));
            if ((i & 1) == 0)
            {
                limited.Dispatch(new KeyDownEvent(Key.Backspace));
            }

            limited.Draw();
        }, 80, 80);
        bytes.Should().Be(0);
        limited.Dispose();
    }

    [Fact]
    public void Keymap_files_name_the_edit_actions()
    {
        var keymap = new Keymap();
        keymap.Load("""[{ "bindings": { "ctrl-shift-x": "edit::Cut", "f2": "edit::SelectAll" } }]""").Should().BeEmpty();
        keymap.BindingsFor<Edit.Cut>().Should().HaveCount(1);
        keymap.BindingsFor<Edit.SelectAll>().Should().HaveCount(1);
    }
}
