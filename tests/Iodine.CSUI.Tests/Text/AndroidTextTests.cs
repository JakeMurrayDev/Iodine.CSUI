using System.Collections.Concurrent;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Typing on Android: a keyboard on another thread edits its own copy of the field's text, and the two are kept the same. The
/// keyboard here stands in for Android's side, and what goes between the threads waits until a test lets it through.
/// </summary>
public class AndroidTextTests
{
    sealed class PhoneKeyboard : AndroidKeyboard
    {
        public readonly List<string> Heard = [];
        public TextSession? Session;
        public CaretPlace? Caret;
        public int Number;

        /// <summary>Whether what the app says of its text hasn't reached the keyboard yet.</summary>
        public bool IsBehind;

        internal override void Begin(TextSession session, bool opens)
        {
            Session = session;
            Heard.Add(opens ? "begin" : "anew");
            Number = Mirror!.Open();
        }

        internal override void End()
        {
            Session = null;
            Heard.Add("end");
        }

        internal override void Show() => Heard.Add("show");

        internal override void Tell(TextNews news)
        {
            Heard.Add(news.ToString());
            if (news == TextNews.Rewritten && !IsBehind)
            {
                Number = Mirror!.Open();
            }
        }

        internal override void Place(in CaretPlace caret) => Caret = caret;
    }

    sealed class PhoneHost : IRenderHost, IWindowHost, IClipboard
    {
        readonly ConcurrentQueue<Action> _posted = new();

        public PhoneHost() => Input = new AndroidTextInput(Keyboard, static () => { }, _posted.Enqueue, () => Now);

        public long Now;
        public PhoneKeyboard Keyboard { get; } = new();
        public AndroidTextInput Input { get; }
        public Size LogicalSize => new(400, 800);
        public float ScaleFactor => 2f;
        public TextSystem Text { get; } = TextSystem.CreateDefault();
        GpuFrameStats IRenderHost.Present(Scene scene) => default;

        public bool EditsText => true;
        public bool CoversText => false;
        public string? Copied;
        public void EditText(ITextInputClient? client) => Input.Follow(client, ScaleFactor);
        public void TextTapped() => Input.Tapped();
        public void SetCursor(CursorStyle cursor) { }
        public void StartTextInput(Bounds area, float cursor = 0) => throw new InvalidOperationException("The keyboard types through the client.");
        public void StopTextInput() { }
        public void RequestFrame() { }
        public string? GetText() => Copied;
        public void SetText(string text) => Copied = text;

        /// <summary>Lets the app's thread do what was sent to it.</summary>
        public void Pass()
        {
            while (_posted.TryDequeue(out var action))
            {
                action();
            }
        }
    }

    /// <summary>A window on a phone, with the calls a keyboard makes.</summary>
    sealed class Phone : IDisposable
    {
        public readonly PhoneHost Host = new();
        public readonly SignalWindow Window;
        public Node Field;

        public Phone(Func<Phone, Node> view, bool focuses = true)
        {
            Window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol().Gap(10).P(20).Child(view(this)));
            Window.Draw();
            if (focuses)
            {
                Field.Focus();
                Window.Draw();
            }
        }

        public PhoneKeyboard Keyboard => Host.Keyboard;
        public TextMirror Mirror => Host.Keyboard.Mirror!;
        public int Number => Host.Keyboard.Number;

        public bool Commit(string text, int cursor = 1) => Mirror.Commit(Number, text, cursor);
        public bool Compose(string text, int cursor = 1) => Mirror.Compose(Number, text, cursor);
        public bool Mark(int start, int end) => Mirror.Mark(Number, start, end);
        public bool Keep() => Mirror.Keep(Number);
        public bool Erase(int before, int after = 0) => Mirror.Erase(Number, before, after, codePoints: false);
        public bool ErasePoints(int before, int after = 0) => Mirror.Erase(Number, before, after, codePoints: true);
        public bool Select(int start, int end) => Mirror.Select(Number, start, end);
        public bool Press(Key key, Modifiers modifiers = Modifiers.None, string text = "") => Mirror.KeyDown(key, modifiers, repeat: false, text);

        /// <summary>The app's thread does what waits for it, and draws.</summary>
        public void Pass()
        {
            Host.Pass();
            Window.Draw();
            Host.Pass();
        }

        public string Copy => TextOf(Mirror);

        public TextMarks Marks => Mirror.Read(out _);

        /// <summary>After all has gone through, the keyboard's copy is the field's text, with the same selection.</summary>
        public void Settles(string text, int caret, int? anchor = null)
        {
            Pass();
            Field.Text.Should().Be(text);
            Copy.Should().Be(text);
            var marks = Marks;
            (marks.Anchor, marks.Caret).Should().Be((anchor ?? caret, caret));
            Field.Selection.Should().Be((anchor ?? caret, caret));
        }

        public void Dispose() => Window.Dispose();
    }

    static string TextOf(TextMirror mirror)
    {
        var part = mirror.Around(TextMirror.LongestPart, TextMirror.LongestPart)!.Value;
        part.Offset.Should().Be(0);
        return part.Text;
    }

    static Phone Typing(string text = "", Func<Node, Node>? with = null, bool area = false)
    {
        var phone = new Phone(p => p.Field = (with ?? (static n => n))(area ? TextArea(text) : TextField(text)));
        return phone;
    }

    [Fact]
    public void A_word_a_keyboard_composes_is_the_fields_text_at_each_letter()
    {
        var heard = new List<string>();
        using var phone = Typing(with: n => n.OnTextChange(t => heard.Add(t.ToString())));
        phone.Compose("h").Should().BeTrue();
        phone.Copy.Should().Be("h", "a keyboard reads back what it did at once");
        phone.Field.Text.Should().BeEmpty("the app's thread hasn't had its turn");
        phone.Settles("h", 1);
        phone.Compose("he");
        phone.Compose("hel");
        phone.Settles("hel", 3);
        phone.Marks.Should().Be(new TextMarks(3, 3, 0, 3));
        phone.Commit("hello ");
        phone.Settles("hello ", 6);
        phone.Marks.HasMark.Should().BeFalse();
        heard.Should().Equal("h", "he", "hel", "hello ");
        phone.Keyboard.Heard.Should().Equal("begin");
    }

    [Fact]
    public void A_words_letters_are_undone_together_though_they_were_composed()
    {
        using var phone = Typing("Say ");
        phone.Select(4, 4);
        foreach (string word in (string[])["h", "he", "hel", "help"])
        {
            phone.Compose(word);
            phone.Pass();
        }

        phone.Commit("help");
        phone.Settles("Say help", 8);
        phone.Mirror.Do(phone.Number, TextClientCommand.Undo);
        phone.Settles("Say ", 4);
    }

    [Fact]
    public void A_correction_replaces_what_differs_and_leaves_the_caret_after_it()
    {
        var edits = new List<(int, int, string)>();
        using var phone = Typing(with: n => n.FilterEdits((_, start, end, insert, _) =>
        {
            edits.Add((start, end, insert.ToString()));
            return true;
        }));
        phone.Compose("teh");
        phone.Pass();
        edits.Clear();
        phone.Mirror.Begin(phone.Number);
        phone.Commit("the");
        phone.Commit(" ");
        phone.Mirror.End(phone.Number).Should().BeFalse();
        phone.Settles("the ", 4);
        edits.Should().Equal((1, 3, "he"), (3, 3, " "));
    }

    [Fact]
    public void The_caret_goes_where_a_keyboard_puts_it_around_the_text_it_types()
    {
        using var phone = Typing("ab");
        phone.Select(1, 1);
        phone.Commit("()", 0);
        phone.Settles("a()b", 1);
        phone.Commit("[]", -1);
        phone.Settles("a[]()b", 0);
        phone.Commit("x", 3);
        phone.Settles("xa[]()b", 3);
        phone.Commit("y", int.MaxValue);
        phone.Settles("xa[y]()b", 8);
        phone.Commit("z", int.MinValue);
        phone.Settles("xa[y]()bz", 0);
    }

    [Fact]
    public void Text_that_is_there_can_be_worked_on_again()
    {
        using var phone = Typing("one two");
        phone.Select(7, 7);
        phone.Mark(7, 4);
        phone.Pass();
        phone.Marks.Should().Be(new TextMarks(7, 7, 4, 7));
        phone.Compose("twenty");
        phone.Settles("one twenty", 10);
        phone.Mark(3, 3);
        phone.Marks.HasMark.Should().BeFalse("nothing between two places is nothing to work on");
        phone.Mark(-5, 99);
        phone.Marks.Should().Be(new TextMarks(10, 10, 0, 10));
        phone.Compose("");
        phone.Settles("", 0);
        phone.Marks.HasMark.Should().BeFalse();
    }

    [Fact]
    public void A_place_outside_the_text_selects_nothing()
    {
        using var phone = Typing("abc");
        phone.Select(3, 1);
        phone.Settles("abc", 1, 3);
        phone.Select(0, 4).Should().BeTrue();
        phone.Select(-1, 2).Should().BeTrue();
        phone.Settles("abc", 1, 3);
        phone.Mirror.Selected(phone.Number).Should().Be("bc");
        phone.Mirror.Before(phone.Number, 10).Should().Be("a");
        phone.Mirror.After(phone.Number, 10).Should().BeEmpty();
        phone.Commit("-");
        phone.Settles("a-", 2);
        phone.Mirror.Selected(phone.Number).Should().BeNull();
    }

    [Fact]
    public void Erasing_around_the_caret_spares_what_is_worked_on_and_never_halves_a_character()
    {
        using var phone = Typing("ab😀cd😀ef");
        phone.Select(6, 6);
        phone.Erase(3, 1);
        phone.Settles("abef", 2);

        phone.Commit("👍🏽");
        phone.ErasePoints(1);
        phone.Settles("ab👍ef", 4);
        phone.ErasePoints(9, 1);
        phone.Settles("f", 0);

        phone.Commit("one two");
        phone.Mark(1, 3);
        phone.Select(2, 2);
        phone.Erase(1, 2);
        phone.Settles("newof", 1);
        phone.Marks.Should().Be(new TextMarks(1, 1, 0, 2));
    }

    [Fact]
    public void A_character_erased_before_the_caret_is_backspace_to_the_app()
    {
        var keys = new List<Key>();
        using var phone = Typing("a👨‍👩‍👧", with: n => n.PassKeys((in KeyDownEvent k, int _, int _, int _) =>
        {
            keys.Add(k.Key);
            return false;
        }));
        phone.Select(9, 9);
        phone.Erase(8);
        phone.Settles("a", 1);
        phone.Erase(1);
        phone.Settles("", 0);
        phone.Erase(1);
        phone.Settles("", 0);
        keys.Should().Equal(Key.Backspace, Key.Backspace, Key.Backspace);
    }

    [Fact]
    public void Half_of_an_edit_of_several_parts_isnt_shown()
    {
        var heard = new List<string>();
        using var phone = Typing("teh", with: n => n.OnTextChange(t => heard.Add(t.ToString())));
        phone.Select(3, 3);
        phone.Mirror.Begin(phone.Number).Should().BeTrue();
        phone.Mirror.Begin(phone.Number);
        phone.Erase(3);
        phone.Mirror.End(phone.Number).Should().BeTrue("one more is open");
        phone.Pass();
        phone.Field.Text.Should().Be("teh");
        phone.Copy.Should().BeEmpty();
        phone.Commit("the");
        phone.Mirror.End(phone.Number).Should().BeFalse();
        phone.Settles("the", 3);
        heard.Should().HaveCountLessThanOrEqualTo(2).And.EndWith("the");
        phone.Mirror.End(phone.Number).Should().BeFalse("no more were begun");
    }

    [Fact]
    public void An_edit_a_keyboard_never_ends_is_made_all_the_same() => TestWindow.Run(() =>
    {
        using var phone = Typing();
        phone.Mirror.Begin(phone.Number);
        phone.Commit("lost?");
        phone.Pass();
        phone.Field.Text.Should().BeEmpty();
        phone.Host.Now += TextMirror.LongestBatchMs;
        Dispatcher.Current.AdvanceTime(TimeSpan.FromMilliseconds(TextMirror.LongestBatchMs + 1));
        phone.Settles("lost?", 5);
    });

    [Fact]
    public void The_apps_own_change_waits_for_the_end_of_a_keyboards_edit_and_is_told_then() => TestWindow.Run(() =>
    {
        var value = Signal("one");
        using var phone = new Phone(p => p.Field = TextField(value));
        phone.Mirror.Begin(phone.Number);
        value.Value = "one, two";
        phone.Pass();
        phone.Copy.Should().Be("one", "the keyboard counts on what it read until it is done");
        phone.Mirror.End(phone.Number);
        phone.Settles("one, two", 8);
    });

    [Fact]
    public void The_app_rewrites_what_is_typed_while_a_word_is_composed()
    {
        using var phone = new Phone(p =>
        {
            var value = Signal("");
            Effect(() =>
            {
                if (value.Value is var now && now != now.ToUpperInvariant())
                {
                    value.Value = now.ToUpperInvariant();
                }
            });
            return p.Field = TextField(value);
        });
        phone.Compose("h");
        phone.Settles("H", 1);
        phone.Marks.HasMark.Should().BeFalse("what the keyboard worked on isn't there any more");
        phone.Keyboard.Heard.Should().Equal("begin", "Rewritten");
        phone.Commit("i");
        phone.Settles("HI", 2);
    }

    [Fact]
    public void A_keyboard_that_hasnt_heard_of_a_rewritten_word_cant_double_it()
    {
        var value = Signal("");
        using var phone = new Phone(p => p.Field = TextField(value));
        phone.Compose("hel");
        phone.Pass();
        phone.Keyboard.IsBehind = true;
        value.Value = "HEL";
        phone.Pass();
        phone.Compose("hell").Should().BeFalse("it is to begin anew first");
        phone.Commit("hello").Should().BeFalse();
        phone.Mirror.Before(phone.Number, 9).Should().BeNull();
        phone.Settles("HEL", 3);
    }

    [Fact]
    public void A_letter_typed_as_the_app_clears_the_field_begins_the_next_text()
    {
        var value = Signal("");
        using var phone = new Phone(p => p.Field = TextField(value));
        phone.Commit("sent");
        phone.Pass();
        value.Value = "";
        phone.Commit("n");
        phone.Copy.Should().Be("sentn", "the keyboard hasn't heard yet");
        phone.Settles("n", 1);
    }

    [Fact]
    public void A_late_edit_goes_where_its_place_went_and_leaves_what_the_app_changed()
    {
        var value = Signal("one two six");
        using var phone = new Phone(p => p.Field = TextField(value));
        value.Value = "zero one two six";
        phone.Mirror.Replace(phone.Number, 4, 7, "ten", 1);
        phone.Pass();
        phone.Field.Text.Should().Be("zero one ten six");
        phone.Copy.Should().Be("zero one ten six");

        value.Value = "zero one 10 six";
        phone.Mirror.Replace(phone.Number, 9, 12, "twelve", 1);
        phone.Pass();
        phone.Field.Text.Should().Be("zero one 10 six", "the app has put something else there");
        phone.Copy.Should().Be("zero one 10 six");
    }

    [Fact]
    public void A_tap_elsewhere_isnt_undone_by_a_letter_that_was_on_its_way()
    {
        using var phone = Typing("say ");
        phone.Select(4, 4);
        phone.Compose("hel");
        phone.Pass();
        phone.Field.Select(0, 0);
        phone.Compose("hell");
        phone.Settles("say hell", 0);
        phone.Marks.Should().Be(new TextMarks(0, 0, 4, 8));
    }

    [Fact]
    public void What_the_app_writes_around_a_word_in_progress_doesnt_end_it()
    {
        var value = Signal("");
        using var phone = new Phone(p => p.Field = TextField(value));
        phone.Compose("hel");
        phone.Pass();
        value.Value = "@hel";
        phone.Pass();
        phone.Marks.HasMark.Should().BeFalse("it may be part of the word");

        phone.Commit(" yes");
        phone.Pass();
        phone.Mark(5, 8);
        phone.Pass();
        value.Value = "@help yes";
        phone.Pass();
        (phone.Marks.MarkStart, phone.Marks.MarkEnd).Should().Be((6, 9));
        phone.Keyboard.Heard[^1].Should().Be("Moved");
    }

    [Fact]
    public void A_change_the_caret_doesnt_show_has_the_keyboard_read_the_text_again()
    {
        var value = Signal("a b");
        using var phone = new Phone(p => p.Field = TextField(value));
        phone.Select(3, 3);
        phone.Pass();
        phone.Keyboard.Heard.Clear();
        value.Value = "c b";
        phone.Settles("c b", 3);
        phone.Keyboard.Heard.Should().Equal("Rewritten");
    }

    [Fact]
    public void What_a_field_refuses_goes_from_the_keyboards_copy_too()
    {
        using var phone = Typing(with: static n => n.MaxLength(5).FilterEdits(static (_, _, _, insert, _) => !insert.Contains('x')));
        phone.Commit("abc");
        phone.Commit("x");
        phone.Commit("de");
        phone.Copy.Should().Be("abcxde");
        phone.Settles("abcde", 5);
        phone.Commit("f");
        phone.Settles("abcde", 5);
        phone.Compose("a longer one");
        phone.Settles("abcde", 5);
        phone.Erase(5);
        phone.Commit("🙂🙂🙂🙂🙂🙂");
        phone.Settles("🙂🙂🙂🙂🙂", 10);
    }

    [Fact]
    public void The_return_key_goes_to_the_field_and_moves_on_if_nothing_takes_it()
    {
        Node next = default;
        var keys = new List<Key>();
        using var phone = new Phone(p => Div().FlexCol().OnKeyDown(e =>
        {
            keys.Add(e.Key);
            return false;
        }).Children(p.Field = TextField("Ada").Traits(returnKey: ReturnKey.Next), next = TextField("Oslo")));
        phone.Mark(0, 3);
        phone.Compose("Adam");
        phone.Mirror.Return(phone.Number);
        phone.Commit("lost").Should().BeTrue();
        phone.Pass();
        keys.Should().Equal(Key.Enter);
        next.IsFocused.Should().BeTrue();
        phone.Field.Text.Should().Be("Adam", "the word was done, and what came after was for neither field");
        next.Text.Should().Be("Oslo");
        phone.Copy.Should().Be("Oslo");
        phone.Keyboard.Heard.Should().StartWith("begin").And.EndWith("begin").And.NotContain("end");
        phone.Mirror.Return(phone.Number);
        phone.Pass();
        next.IsFocused.Should().BeFalse();
        phone.Keyboard.Heard.Should().EndWith("end");
        phone.Commit("nowhere").Should().BeFalse();
    }

    [Fact]
    public void A_field_that_gets_the_focus_back_at_once_is_typed_in_as_before()
    {
        using var phone = Typing("Ada");
        phone.Mirror.Return(phone.Number);
        phone.Host.Pass();
        phone.Field.IsFocused.Should().BeFalse();
        phone.Field.Focus();
        phone.Pass();
        phone.Commit("!").Should().BeTrue();
        phone.Pass();
        phone.Field.Text.Should().Contain("!");
        phone.Copy.Should().Be(phone.Field.Text);
    }

    [Fact]
    public void Enter_in_a_text_area_is_a_line_and_a_handler_can_have_it()
    {
        var sends = false;
        using var phone = Typing("one", area: true, with: n => n.PassKeys((in KeyDownEvent k, int _, int _, int _) => k.Key == Key.Enter && sends)
            .OnKeyDown(static e => e.Key == Key.Enter));
        phone.Select(3, 3);
        phone.Commit("\n");
        phone.Copy.Should().Be("one\n");
        phone.Commit("two");
        phone.Settles("one\ntwo", 7);
        phone.Commit("three\nfour");
        phone.Settles("one\ntwothree\nfour", 17);
        sends = true;
        phone.Press(Key.Enter);
        phone.Settles("one\ntwothree\nfour", 17);
    }

    [Fact]
    public void Keys_come_in_their_turn_among_what_is_typed_and_type_once()
    {
        var keys = new List<string>();
        using var phone = Typing(with: n => n.PassKeys((in KeyDownEvent k, int _, int _, int _) =>
        {
            keys.Add(k.Key.ToString());
            return false;
        }).OnKeyUp(e =>
        {
            keys.Add("-" + e.Key);
            return false;
        }));
        phone.Compose("a");
        phone.Press(Key.B, text: "b");
        phone.Mirror.KeyUp(Key.B, Modifiers.None);
        phone.Press(Key.Left);
        phone.Commit("c");
        phone.Settles("acb", 2);
        phone.Marks.HasMark.Should().BeFalse();
        phone.Press(Key.Delete);
        phone.Copy.Should().Be("ac");
        phone.Settles("ac", 2);
        phone.Press(Key.A, ModifierKeys.Primary);
        phone.Settles("ac", 2, 0);
        phone.Press(Key.D, text: "d");
        phone.Settles("d", 1);
        phone.Press(Key.Backspace);
        phone.Settles("", 0);
        keys.Where(static k => k is not "A" and not "D").Should().Equal("B", "-B", "Left", "Delete", "Backspace");
    }

    [Fact]
    public void What_a_shortcut_takes_isnt_typed()
    {
        using var phone = Typing("a", with: static n => n.OnKeyDown(static e => e.Key == Key.Q));
        phone.Press(Key.Tab);
        phone.Pass();
        phone.Field.Text.Should().Be("a");
    }

    [Fact]
    public void Commands_of_a_keyboards_own_menu_work_on_the_field()
    {
        using var phone = Typing("one two");
        phone.Select(4, 7);
        phone.Mirror.Do(phone.Number, TextClientCommand.Cut);
        phone.Settles("one ", 4);
        phone.Host.Copied.Should().Be("two");
        phone.Mirror.Do(phone.Number, TextClientCommand.Paste);
        phone.Mirror.Do(phone.Number, TextClientCommand.Paste);
        phone.Settles("one twotwo", 10);
        phone.Mirror.Do(phone.Number, TextClientCommand.Undo);
        phone.Settles("one two", 7);
        phone.Mirror.Do(phone.Number, TextClientCommand.Redo);
        phone.Settles("one twotwo", 10);
        phone.Mirror.Do(phone.Number, TextClientCommand.SelectAll);
        phone.Settles("one twotwo", 10, 0);
    }

    [Fact]
    public void A_password_is_edited_by_its_own_characters()
    {
        using var phone = new Phone(static p => p.Field = SecureField("se😀cret"));
        phone.Keyboard.Session!.Value.Secret.Should().BeTrue();
        phone.Copy.Should().Be("se😀cret");
        phone.Select(4, 4);
        phone.Commit("!");
        phone.Erase(3);
        phone.Pass();
        phone.Copy.Should().Be("secret");
        phone.Marks.Should().Be(new TextMarks(2, 2));
        phone.Mirror.Replace(phone.Number, 2, 6, "a", 1);
        phone.Pass();
        phone.Copy.Should().Be("sea");
    }

    [Fact]
    public void A_field_left_in_the_middle_of_a_word_gets_the_word_and_the_next_field_none_of_it()
    {
        Node next = default;
        using var phone = new Phone(p => Div().FlexCol().Children(p.Field = TextField(""), next = TextField("Oslo")));
        phone.Compose("Ad");
        phone.Pass();
        int before = phone.Number;
        next.Focus();
        phone.Compose("Ada");
        phone.Erase(0);
        phone.Pass();
        phone.Field.Text.Should().Be("Ada");
        next.Text.Should().Be("Oslo");
        phone.Copy.Should().Be("Oslo");
        phone.Mirror.Commit(before, "late", 1).Should().BeFalse();
        phone.Mirror.Close(before);
        phone.Commit("!").Should().BeTrue("the one before closes after the next has begun");
        phone.Pass();
        next.Text.Should().Contain("!");
    }

    [Fact]
    public void A_backspace_on_its_way_as_the_focus_moves_erases_in_the_field_it_was_for()
    {
        Node next = default;
        using var phone = new Phone(p => Div().FlexCol().Children(p.Field = TextField("Ada"), next = TextField("Oslo")));
        phone.Select(3, 3);
        phone.Pass();
        next.Focus();
        phone.Erase(1);
        phone.Pass();
        (phone.Field.Text, next.Text).Should().Be(("Ad", "Oslo"));
    }

    [Fact]
    public void Something_that_takes_typing_and_shows_no_text_gets_whole_words()
    {
        var typed = new System.Text.StringBuilder();
        using var phone = new Phone(p => p.Field = Div().W(200).H(100).Focusable().OnTextInput(e =>
        {
            typed.Append(e.Text.ToString());
            return true;
        }).OnKeyDown(e =>
        {
            typed.Append($"[{e.Key}]");
            return true;
        }));
        phone.Keyboard.Session!.Value.Kind.Should().Be(TextClientKind.Keys);
        phone.Compose("l");
        phone.Compose("ls");
        phone.Pass();
        typed.ToString().Should().BeEmpty();
        phone.Mirror.Before(phone.Number, 9).Should().Be("ls");
        phone.Commit("ls ");
        phone.Commit("-é😀");
        phone.Erase(2);
        phone.Commit("\n");
        phone.Press(Key.C, Modifiers.Control);
        phone.Pass();
        typed.ToString().Should().Be("ls -é😀[Backspace][Backspace][Enter][C]");
        phone.Copy.Should().BeEmpty();
    }

    [Fact]
    public void Text_that_is_only_read_brings_up_no_keyboard()
    {
        Node read = default, chosen = default, off = default;
        using var phone = new Phone(p => Div().FlexCol().Children(read = TextField("read").ReadOnly(), chosen = Text("chosen").Selectable(),
            off = TextField("off").Disabled(), p.Field = TextField("Ada")), focuses: false);
        foreach (var node in (Node[])[read, chosen, off])
        {
            node.Focus();
            phone.Window.Draw();
        }

        phone.Keyboard.Heard.Should().BeEmpty();
        phone.Mirror.IsLive.Should().BeFalse();
        phone.Press(Key.A, text: "a").Should().BeFalse("its keys are the window's");
        phone.Field.Focus();
        phone.Window.Draw();
        phone.Keyboard.Heard.Should().Equal("begin");
        read.Focus();
        phone.Window.Draw();
        phone.Keyboard.Heard.Should().Equal("begin", "end");
    }

    [Fact]
    public void A_field_that_becomes_of_another_kind_has_the_keyboard_begin_anew()
    {
        var digits = Signal(false);
        var fixedNow = Signal(false);
        using var phone = Typing("12", with: n => n.ReadOnly(() => fixedNow.Value));
        phone.Field.Traits(keyboard: TextKeyboard.Digits);
        phone.Window.Draw();
        phone.Pass();
        fixedNow.Value = true;
        phone.Pass();
        phone.Keyboard.Heard[^1].Should().Be("end");
        phone.Commit("3").Should().BeFalse();
        fixedNow.Value = false;
        phone.Pass();
        phone.Keyboard.Heard[^1].Should().Be("begin");
        phone.Commit("3").Should().BeTrue();
        digits.Value.Should().BeFalse();
        phone.Pass();
        phone.Field.Text.Should().Contain("3");
    }

    static void Tap(Phone phone, Node node, float x = 30)
    {
        var box = node.WindowBounds().Box;
        var at = new Point(box.X + x, box.Y + (box.Height / 2));
        phone.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });
        phone.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
        phone.Pass();
    }

    [Fact]
    public void A_tap_on_the_field_that_has_the_focus_moves_the_caret_and_brings_the_keyboard_back() => TestWindow.Run(() =>
    {
        using var phone = new Phone(static p => p.Field = TextField("a few words to tap on").W(300), focuses: false);
        Tap(phone, phone.Field);
        phone.Keyboard.Heard.Should().Equal("begin");
        int first = phone.Marks.Caret;
        first.Should().BeInRange(1, 10);
        Dispatcher.Current.AdvanceTime(TimeSpan.FromSeconds(1));
        Tap(phone, phone.Field, 90);
        phone.Marks.Caret.Should().BeGreaterThan(first);
        phone.Keyboard.Heard.Should().Equal("begin", "show", "Moved");
    });

    [Fact]
    public void A_finger_held_on_the_field_that_has_the_focus_selects_the_word_there() => TestWindow.Run(() =>
    {
        using var phone = Typing("several words here", with: static n => n.W(300));
        var box = phone.Field.WindowBounds().Box;
        var at = new Point(box.X + 30, box.Y + (box.Height / 2));
        phone.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });
        Dispatcher.Current.AdvanceTime(TimeSpan.FromSeconds(1));
        phone.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
        phone.Settles("several words here", 7, 0);
        phone.Commit("some");
        phone.Settles("some words here", 4);
    });

    [Fact]
    public void The_keyboard_learns_where_the_caret_is_if_it_asks()
    {
        using var phone = Typing("ab");
        phone.Keyboard.Caret.Should().BeNull();
        phone.Keyboard.AsksCaret = true;
        phone.Mirror.Nudge();
        phone.Pass();
        var first = phone.Keyboard.Caret!.Value;
        first.IsShown.Should().BeTrue();
        first.Bottom.Should().BeGreaterThan(first.Top + 20, "it counts device pixels, two to a logical one here");
        var box = phone.Field.WindowBounds().Box;
        first.Top.Should().BeInRange(box.Y * 2, box.Bottom * 2);
        phone.Commit("wide");
        phone.Pass();
        phone.Keyboard.Caret!.Value.X.Should().BeGreaterThan(first.X + 20);
    }

    [Fact]
    public void A_window_that_closes_lets_go_of_the_keyboard()
    {
        var phone = Typing("ab");
        phone.Host.Input.Close();
        phone.Keyboard.Heard.Should().Equal("begin", "end");
        phone.Keyboard.Mirror.Should().BeNull();
        phone.Dispose();
    }

    /// <summary>What the fields and the app do between a keyboard's calls, in any order, leaves both with the same text.</summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Whatever_order_things_happen_in_both_end_with_the_same_text(int seed)
    {
        string[] words = ["a", "he", "hello", "😀", "👨‍👩‍👧", "é", " ", "x", "\n", ""];
        var random = new Random(seed);
        var value = Signal("start 😀 here");
        using var phone = new Phone(p => p.Field = (seed % 2 == 0 ? TextArea(value) : TextField(value)).MaxLength(60)
            .FilterEdits(static (_, _, _, insert, _) => !insert.Contains('x')));
        string Word() => words[random.Next(words.Length)];
        for (int step = 0; step < FuzzSeeds.Steps(400); step++)
        {
            int length = phone.Mirror.IsLive ? phone.Copy.Length : 0;
            int Place() => random.Next(-1, length + 2);
            switch (random.Next(18))
            {
                case 0 or 1 or 2:
                    phone.Compose(Word(), random.Next(-3, 4));
                    break;
                case 3 or 4:
                    phone.Commit(Word(), random.Next(-3, 4));
                    break;
                case 5:
                    phone.Mark(Place(), Place());
                    break;
                case 6:
                    phone.Keep();
                    break;
                case 7:
                    phone.Erase(random.Next(4), random.Next(3));
                    break;
                case 8:
                    phone.ErasePoints(random.Next(3), random.Next(3));
                    break;
                case 9:
                    phone.Select(Place(), Place());
                    break;
                case 10:
                    phone.Mirror.Begin(phone.Number);
                    break;
                case 11 or 12:
                    phone.Mirror.End(phone.Number);
                    break;
                case 13:
                    phone.Press(random.Next(4) switch { 0 => Key.Backspace, 1 => Key.Delete, 2 => Key.Left, _ => Key.Enter });
                    break;
                case 14:
                    string now = value.Peek();
                    int at = random.Next(now.Length + 1), to = random.Next(at, now.Length + 1);
                    value.Value = string.Concat(now.AsSpan(0, at), Word().Replace("\n", "", StringComparison.Ordinal), now.AsSpan(to));
                    break;
                case 15:
                    phone.Field.Select(random.Next(phone.Field.Text.Length + 1), random.Next(phone.Field.Text.Length + 1));
                    break;
                default:
                    phone.Host.Pass();
                    break;
            }

            if (step % 20 == 19)
            {
                while (phone.Mirror.End(phone.Number))
                {
                }

                phone.Pass();
                if (!phone.Field.IsFocused)
                {
                    phone.Field.Focus();
                    phone.Pass();
                }

                phone.Copy.Should().Be(phone.Field.Text, "seed {0}, step {1}", seed, step);
                var marks = phone.Marks;
                (marks.Anchor, marks.Caret).Should().Be(phone.Field.Selection, "seed {0}, step {1}", seed, step);
            }
        }
    }

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(24);

    /// <summary>The keyboard's thread and the app's at once, neither waiting for the other to have its turn.</summary>
    [Fact]
    public void A_keyboard_on_its_own_thread_and_the_app_end_with_the_same_text() => TestWindow.Run(() =>
    {
        var value = Signal("");
        using var phone = new Phone(p => p.Field = TextArea(value).MaxLength(200));
        int typed = 0;
        var keyboard = new Thread(() =>
        {
            var random = new Random(7);
            for (int i = 0; i < FuzzSeeds.Steps(20_000); i++)
            {
                switch (random.Next(8))
                {
                    case 0 or 1 or 2:
                        phone.Compose(((char)('a' + (i % 26))).ToString());
                        break;
                    case 3:
                        phone.Commit("word ");
                        break;
                    case 4:
                        phone.Erase(random.Next(3));
                        break;
                    case 5:
                        phone.Mirror.Begin(phone.Number);
                        phone.Keep();
                        phone.Commit("😀");
                        phone.Mirror.End(phone.Number);
                        break;
                    case 6:
                        phone.Select(random.Next(9), random.Next(9));
                        break;
                    default:
                        phone.Mirror.Before(phone.Number, 50);
                        phone.Mirror.Around(20, 20);
                        break;
                }

                Volatile.Write(ref typed, i);
            }
        });
        keyboard.Start();
        for (int turn = 0; keyboard.IsAlive; turn++)
        {
            phone.Host.Pass();
            if (turn % 50 == 0)
            {
                value.Value = value.Peek() is { Length: > 100 } ? "" : value.Peek() + "!";
                phone.Window.Draw();
            }
        }

        keyboard.Join();
        phone.Pass();
        phone.Pass();
        typed.Should().Be(FuzzSeeds.Steps(20_000) - 1);
        phone.Copy.Should().Be(phone.Field.Text);
        value.Peek().Should().Be(phone.Field.Text);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Typing_in_a_very_long_text_copies_none_of_it() => TestWindow.Run(() =>
        {
            using var phone = Typing(string.Concat(Enumerable.Repeat("a line of words\n", 12_000)), area: true, with: static n => n.H(100));
            phone.Select(96_000, 96_000);
            phone.Pass();
            string[] word = ["w", "wo", "wor", "word"];
            long bytes = Allocation.Steady(i =>
            {
                if (i % 5 < 4)
                {
                    phone.Compose(word[i % 5]);
                }
                else
                {
                    phone.Commit("");
                }

                phone.Host.Pass();
            }, 60, 60);
            bytes.Should().Be(0);
            phone.Mirror.Before(phone.Number, 5).Should().HaveLength(5);
            phone.Mirror.Before(phone.Number, int.MaxValue)!.Length.Should().BeLessThanOrEqualTo(TextMirror.LongestPart, "Android passes it between processes");
            phone.Mirror.Around(int.MaxValue, int.MaxValue)!.Value.Offset.Should().Be(0);
        });
    }
}
