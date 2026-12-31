using Iodine.CSUI;

namespace Iodine.CSUI.Tests;

/// <summary>What Android's keyboards are told of a field and what their keys are, as Android's own numbers.</summary>
public class AndroidKeyboardTests
{
    static TextSession Session(TextTraits traits = default, bool secret = false, bool multiline = false, TextClientKind kind = TextClientKind.Editable) =>
        new(1, kind, Keyboard: true, secret, multiline, traits.Resolved(secret));

    [Fact]
    public void A_fields_kind_chooses_the_keyboard()
    {
        const int Sentences = 0x4000, Words = 0x2000, Corrects = 0x8000, Lines = 0x20000, NoSuggestions = 0x80000;
        AndroidEditorTraits.InputType(Session()).Should().Be(1 | Sentences | Corrects);
        AndroidEditorTraits.InputType(Session(multiline: true)).Should().Be(1 | Sentences | Corrects | Lines);
        AndroidEditorTraits.InputType(Session(secret: true)).Should().Be(1 | 0x80);
        AndroidEditorTraits.InputType(Session(new(Keyboard: TextKeyboard.Digits), secret: true)).Should().Be(2 | 0x10);
        AndroidEditorTraits.InputType(Session(new(TextContent.Password))).Should().Be(1 | 0x90 | NoSuggestions, "one that shows is still no word to learn");
        AndroidEditorTraits.InputType(Session(new(TextContent.Name))).Should().Be(1 | 0x60 | Words);
        AndroidEditorTraits.InputType(Session(new(TextContent.Email))).Should().Be(1 | 0x20 | NoSuggestions);
        AndroidEditorTraits.InputType(Session(new(TextContent.Url))).Should().Be(1 | 0x10 | NoSuggestions);
        AndroidEditorTraits.InputType(Session(new(TextContent.Phone))).Should().Be(3);
        AndroidEditorTraits.InputType(Session(new(TextContent.OneTimeCode))).Should().Be(2);
        AndroidEditorTraits.InputType(Session(new(Keyboard: TextKeyboard.Decimal))).Should().Be(2 | 0x2000);
        AndroidEditorTraits.InputType(Session(new(TextContent.CardExpiration))).Should().Be(4 | 0x10, "digits and a slash");
        AndroidEditorTraits.InputType(Session(new(TextContent.PostalCode))).Should().Be(1 | 0x1000 | NoSuggestions, "some have letters");
        AndroidEditorTraits.InputType(Session(new(TextContent.StreetAddress), multiline: true)).Should().Be(1 | 0x70 | Words | Lines | NoSuggestions);
        AndroidEditorTraits.InputType(Session(new(Capitalization: TextCapitalization.None, Correction: TextCorrection.Off))).Should().Be(1 | NoSuggestions);
        AndroidEditorTraits.InputType(Session(kind: TextClientKind.Keys)).Should().Be(1 | 0x90 | NoSuggestions);
    }

    [Fact]
    public void The_return_key_says_what_it_does_and_nothing_is_learnt_from_a_secret()
    {
        const int NotFullScreen = 0x2000000, LearnsNothing = 0x1000000, EnterIsEnter = 0x40000000;
        AndroidEditorTraits.Options(Session()).Should().Be(NotFullScreen | 6);
        AndroidEditorTraits.Options(Session(multiline: true)).Should().Be(NotFullScreen | EnterIsEnter | 1);
        AndroidEditorTraits.Options(Session(new(ReturnKey: ReturnKey.Send), multiline: true)).Should().Be(NotFullScreen | 4);
        AndroidEditorTraits.Options(Session(secret: true)).Should().Be(NotFullScreen | LearnsNothing | 6);
        AndroidEditorTraits.Options(Session(kind: TextClientKind.Keys)).Should().Be(NotFullScreen | LearnsNothing | EnterIsEnter | 1);
        foreach (var (key, action) in (ReadOnlySpan<(ReturnKey, int)>)[(ReturnKey.Go, 2), (ReturnKey.Search, 3), (ReturnKey.Send, 4), (ReturnKey.Next, 5), (ReturnKey.Done, 6),
            (ReturnKey.Continue, 5), (ReturnKey.Join, 2), (ReturnKey.Route, 2)])
        {
            AndroidEditorTraits.Options(Session(new(ReturnKey: key))).Should().Be(NotFullScreen | action, "{0}", key);
        }

        foreach (var content in Enum.GetValues<TextContent>())
        {
            bool secret = content is TextContent.Password or TextContent.NewPassword or TextContent.OneTimeCode or TextContent.CardNumber or TextContent.CardName
                or TextContent.CardExpiration or TextContent.CardSecurityCode;
            (AndroidEditorTraits.Options(Session(new(content))) & LearnsNothing).Should().Be(secret ? LearnsNothing : 0, "{0}", content);
        }
    }

    [Fact]
    public void Every_key_of_androids_has_its_place_on_the_keyboard()
    {
        foreach (var (code, key) in (ReadOnlySpan<(int, Key)>)[(7, Key.D0), (16, Key.D9), (29, Key.A), (54, Key.Z), (19, Key.Up), (20, Key.Down), (21, Key.Left), (22, Key.Right),
            (66, Key.Enter), (67, Key.Backspace), (112, Key.Delete), (131, Key.F1), (142, Key.F12), (144, Key.Numpad0), (153, Key.Numpad9), (160, Key.Enter), (61, Key.Tab),
            (111, Key.Escape), (4, Key.Unknown), (24, Key.Unknown), (0, Key.Unknown)])
        {
            AndroidKeys.Of(code).Should().Be(key, "KEYCODE {0}", code);
        }

        var made = Enumerable.Range(0, 320).Select(AndroidKeys.Of).Where(static k => k != Key.Unknown).ToHashSet();
        Enum.GetValues<Key>().Where(k => k != Key.Unknown && !made.Contains(k)).Should().BeEmpty("Android has them all");
    }

    [Fact]
    public void Keys_held_with_others_and_the_devices_own_arent_typed()
    {
        const int Volume = 24, Shift = 59, Control = 113, CapsLock = 115, At = 77, A = 29, Escape = 111;
        AndroidKeys.IsTyped(A, types: true).Should().BeTrue();
        AndroidKeys.IsTyped(A, types: false).Should().BeTrue("a shortcut");
        AndroidKeys.IsTyped(At, types: true).Should().BeTrue("a key the framework has no name for, that types");
        AndroidKeys.IsTyped(Escape, types: false).Should().BeTrue();
        AndroidKeys.IsTyped(Volume, types: false).Should().BeFalse();
        AndroidKeys.IsTyped(Shift, types: false).Should().BeFalse();
        AndroidKeys.IsTyped(Control, types: false).Should().BeFalse();
        AndroidKeys.IsTyped(CapsLock, types: false).Should().BeFalse();
        AndroidKeys.Modifiers(0x1 | 0x40).Should().Be(Modifiers.Shift);
        AndroidKeys.Modifiers(0x1000 | 0x2 | 0x10000 | 0x100000).Should().Be(Modifiers.Control | Modifiers.Alt | Modifiers.Super);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_text_edited_in_one_place_at_a_time_is_the_text_a_string_would_be(int seed)
    {
        var random = new Random(seed);
        var buffer = new TextBuffer();
        string text = "";
        for (int step = 0; step < FuzzSeeds.Steps(500); step++)
        {
            int start = random.Next(text.Length + 1), end = Math.Min(text.Length, start + (random.Next(4) == 0 ? random.Next(300) : random.Next(3)));
            string by = new((char)('a' + (step % 26)), random.Next(6) == 0 ? random.Next(700) : random.Next(4));
            buffer.Replace(start, end, by);
            text = string.Concat(text.AsSpan(0, start), by, text.AsSpan(end));
            buffer.Length.Should().Be(text.Length);
            buffer.Holds(text).Should().BeTrue();
            int from = random.Next(text.Length + 1), to = random.Next(from, text.Length + 1);
            buffer.Read(from, to).Should().Be(text[from..to]);
            if (from < text.Length)
            {
                buffer[from].Should().Be(text[from]);
            }

            string other = string.Concat(text.AsSpan(0, from), "?", text.AsSpan(to));
            buffer.Holds(other).Should().BeFalse();
            int shared = buffer.SharedStart(other);
            shared.Should().Be(text.AsSpan().CommonPrefixLength(other));
            int most = Math.Min(text.Length, other.Length) - shared, same = 0;
            while (same < most && text[^(same + 1)] == other[^(same + 1)])
            {
                same++;
            }

            buffer.SharedEnd(other, most).Should().Be(same);
        }

        buffer.Clear();
        (buffer.Length, buffer.Holds("")).Should().Be((0, true));
    }

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(6);
}
