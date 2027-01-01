using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Random editing of text fields, some of which complete what is typed, and areas: typing, erasing, moving and selecting, an input method composing,
/// committing and cancelling, values set through accessibility, undo, redo, and losing and regaining focus. After every
/// step the window draws and checks its bookkeeping (each editor's caret and text in progress lie within its text), the
/// field's text, its bound value and what accessibility reports agree, and after an undo or a redo the text is one the
/// field has had before. The undo history is also driven on its own, with edits large enough to pass its cap, against
/// a model of the text.
/// </summary>
public class TextEditingFuzzTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    static readonly Modifiers Primary = ModifierKeys.Primary;
    static readonly string[] Typed = ["a", "b", " ", "é", "漢", "😀", "é"];
    static readonly string[] Composed = ["か", "かな", "かなn", "ka", "漢字", "x"];
    static readonly string[] Values = ["", "x", "hello", "かな", "a😀b", "one two three"];

    public static TheoryData<int> FieldSeeds() => FuzzSeeds.Range(8);

    public static TheoryData<int> HistorySeeds() => FuzzSeeds.Range(5);

    [Theory]
    [MemberData(nameof(FieldSeeds))]
    public void Random_editing_keeps_the_field_consistent_and_undo_returns_to_texts_it_had(int seed)
    {
        bool multiline = seed % 2 == 0;
        var value = Signal("start");
        Node field = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol().P(20).Child(field = multiline ? TextArea(value) : TextField(value)));
        if (seed % 4 == 1)
        {
            field.Completes(static typed => typed.Length < 9 ? string.Concat(typed, "ab é") : null);
        }

        field.Focus();
        w.Draw();
        var store = UiStore.Current;
        var role = multiline ? Role.TextArea : Role.TextField;
        var seen = new HashSet<string> { field.Text };
        var rng = new Random(seed);
        bool focused = true;
        int undone = 0, composedSteps = 0, setValues = 0;
        for (int step = 0; step < FuzzSeeds.Steps(600); step++)
        {
            string at = $"seed {seed}, step {step}";
            bool undoOrRedo = false;
            switch (rng.Next(14))
            {
                case 0:
                case 1:
                    foreach (var r in Typed[rng.Next(Typed.Length)].EnumerateRunes())
                    {
                        w.Dispatch(new TextInputEvent(r));
                    }
                    break;
                case 2: w.Dispatch(new KeyDownEvent(Key.Backspace, Modifiers.None)); break;
                case 3: w.Dispatch(new KeyDownEvent(Key.Delete, Modifiers.None)); break;
                case 4: w.Dispatch(new KeyDownEvent(rng.Next(2) == 0 ? Key.Left : Key.Right, rng.Next(3) == 0 ? Modifiers.Shift : Modifiers.None)); break;
                case 5: w.Dispatch(new KeyDownEvent(rng.Next(2) == 0 ? Key.Home : Key.End, Modifiers.None)); break;
                case 6: w.Dispatch(new KeyDownEvent(Key.A, Primary)); break;
                case 7:
                    {
                        string s = Composed[rng.Next(Composed.Length)];
                        int mark = rng.Next(s.Length + 1);
                        w.Dispatch(new CompositionEvent(s, mark, rng.Next(s.Length - mark + 1)));
                        composedSteps++;
                        break;
                    }
                case 8:
                    if (rng.Next(2) == 0)
                    {
                        w.Dispatch(new CompositionEvent(""));
                    }
                    else
                    {
                        foreach (var r in "仮名".EnumerateRunes())
                        {
                            w.Dispatch(new TextInputEvent(r));
                        }
                    }
                    break;
                case 9:
                    w.DoAccessAction(field, AccessAction.SetValue, Values[rng.Next(Values.Length)]);
                    setValues++;
                    break;
                case 10:
                case 11:
                    undoOrRedo = true;
                    undone++;
                    w.Dispatch(new KeyDownEvent(Key.Z, rng.Next(3) == 0 ? Primary | Modifiers.Shift : Primary));
                    break;
                case 12:
                    if (focused)
                    {
                        w.ClearFocus();
                    }
                    else
                    {
                        field.Focus();
                    }

                    focused = !focused;
                    break;
                default:
                    value.Value = Values[rng.Next(Values.Length)];
                    break;
            }

            w.Draw();
            string text = field.Text;
            value.Value.Should().Be(text, at);
            w.Accessibility().Get(role).Value.Should().Be(text, at);
            ref var editor = ref store.EditorRef(field.Id);
            if (!editor.Composing)
            {
                store.LineChars(editor.Line).ToString().Should().Be(text, at);
            }

            if (undoOrRedo)
            {
                seen.Contains(text).Should().BeTrue($"{at}: undo or redo gave \"{text}\", which the field never had");
            }

            seen.Add(text);
        }

        composedSteps.Should().BePositive();
        setValues.Should().BePositive();
        undone.Should().BePositive();
        w.Dispose();
    }

    [Theory]
    [MemberData(nameof(HistorySeeds))]
    public void Random_edits_past_the_history_cap_undo_and_redo_through_texts_the_model_had(int seed)
    {
        var rng = new Random(seed);
        var h = new UndoHistory();
        string text = "";
        int caret = 0;
        var seen = new HashSet<int> { text.GetHashCode() };
        long recorded = 0;
        for (int step = 0; step < FuzzSeeds.Steps(2000); step++)
        {
            string at = $"seed {seed}, step {step}";
            int roll = rng.Next(20);
            if (roll < 7)
            {
                for (int n = rng.Next(4) == 0 ? rng.Next(20, 120) : 1; n > 0; n--)
                {
                    string c = ((char)('a' + rng.Next(26))).ToString();
                    h.Record(caret, default, c, caret, caret, EditKind.Typing);
                    recorded++;
                    text = text.Insert(caret, c);
                    caret++;
                }
            }
            else if (roll < 9)
            {
                for (int n = rng.Next(4) == 0 ? rng.Next(20, 120) : 1; n > 0 && caret > 0; n--)
                {
                    h.Record(caret - 1, text.AsSpan(caret - 1, 1), default, caret, caret, EditKind.Backspace);
                    recorded++;
                    text = text.Remove(caret - 1, 1);
                    caret--;
                }
            }
            else if (roll < 11)
            {
                for (int n = rng.Next(4) == 0 ? rng.Next(20, 120) : 1; n > 0 && caret < text.Length; n--)
                {
                    h.Record(caret, text.AsSpan(caret, 1), default, caret, caret, EditKind.Delete);
                    recorded++;
                    text = text.Remove(caret, 1);
                }
            }
            else if (roll < 12)
            {
                h.Close();
                caret = rng.Next(text.Length + 1);
            }
            else if (roll < 14)
            {
                int size = rng.Next(4);
                int start = rng.Next(text.Length + 1), end = start + rng.Next(Math.Min(text.Length - start, 40) + 1);
                int length = rng.Next(0, 6);
                if (size == 0 && text.Length > 30_000)
                {
                    start = rng.Next(text.Length / 2);
                    end = start + text.Length / 2;
                    length = 0;
                }
                else if (size == 1 && text.Length < 60_000)
                {
                    length = UndoHistory.MaxChars - rng.Next(1, 80) - (end - start);
                }
                else if (size == 2 && text.Length < 40_000)
                {
                    length = rng.Next(8_000, 30_000);
                }

                string insert = new((char)('A' + rng.Next(26)), length);
                h.Record(start, text.AsSpan(start, end - start), insert, caret, caret, EditKind.Other);
                recorded += end - start + insert.Length;
                text = string.Concat(text.AsSpan(0, start), insert, text.AsSpan(end));
                caret = start + insert.Length;
            }
            else if (roll < 17)
            {
                if (!h.CanUndo)
                {
                    continue;
                }

                var e = h.Undo();
                (e.Start + e.Inserted <= text.Length).Should().BeTrue($"{at}: undo of [{e.Start}, +{e.Inserted}) past {text.Length}");
                h.InsertedOf(e).SequenceEqual(text.AsSpan(e.Start, e.Inserted)).Should().BeTrue($"{at}: the text under an undo is not what it inserted");
                var removed = new char[e.Removed];
                h.CopyRemoved(e, removed);
                text = string.Concat(text.AsSpan(0, e.Start), removed, text.AsSpan(e.Start + e.Inserted));
                caret = e.CaretBefore;
                seen.Contains(text.GetHashCode()).Should().BeTrue($"{at}: undo gave a text of {text.Length} characters the model never had");
            }
            else
            {
                if (!h.CanRedo)
                {
                    continue;
                }

                var e = h.Redo();
                (e.Start + e.Removed <= text.Length).Should().BeTrue($"{at}: redo of [{e.Start}, +{e.Removed}) past {text.Length}");
                text = string.Concat(text.AsSpan(0, e.Start), h.InsertedOf(e), text.AsSpan(e.Start + e.Removed));
                caret = e.Start + e.Inserted;
                seen.Contains(text.GetHashCode()).Should().BeTrue($"{at}: redo gave a text of {text.Length} characters the model never had");
            }

            caret = Math.Min(caret, text.Length);
            seen.Add(text.GetHashCode());
        }

        recorded.Should().BeGreaterThan(3L * UndoHistory.MaxChars);
    }
}
