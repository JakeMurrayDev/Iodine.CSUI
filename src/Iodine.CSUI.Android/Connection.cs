using System.Runtime.Versioning;

using Android.OS;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;

using Java.Lang;

namespace Iodine.CSUI;

/// <summary>
/// What a keyboard reads and edits the focused text through. Each answer comes from the keyboard's own copy of it
/// (<see cref="TextMirror"/>), so that Android's main thread never waits for the app's.
/// </summary>
/// <param name="view">The view the text is in.</param>
/// <param name="keyboard">Who tells the keyboard what came of it.</param>
/// <param name="mirror">The copy.</param>
/// <param name="number">The keyboard's number there.</param>
internal sealed class Connection(View view, Keyboard keyboard, TextMirror mirror, int number) : BaseInputConnection(view, true)
{
    /// <summary>How much of the text on either side of the caret a keyboard is given as it begins, in characters.</summary>
    public const int Near = 1024;

    /// <summary>How far back the start of a sentence is looked for.</summary>
    const int Sentence = 256;

    /// <summary>The number a keyboard follows the whole text by, or null if none does.</summary>
    public int? Watched { get; private set; }

    /// <summary>Whether the keyboard is in the middle of an edit of several parts.</summary>
    public bool IsOpen => mirror.IsOpen(number);

    /// <summary>Whether what the keyboard does through this still counts.</summary>
    public bool IsCurrent => mirror.Hears(number);

    bool Told(bool done)
    {
        keyboard.Report();
        return done;
    }

    public override bool CommitText(ICharSequence? text, int newCursorPosition) => Told(mirror.Commit(number, text?.ToString(), newCursorPosition));

    public override bool SetComposingText(ICharSequence? text, int newCursorPosition) => Told(mirror.Compose(number, text?.ToString(), newCursorPosition));

    public override bool SetComposingRegion(int start, int end) => Told(mirror.Mark(number, start, end));

    public override bool FinishComposingText() => Told(mirror.Keep(number));

    public override bool DeleteSurroundingText(int beforeLength, int afterLength) => Told(mirror.Erase(number, beforeLength, afterLength, codePoints: false));

    public override bool DeleteSurroundingTextInCodePoints(int beforeLength, int afterLength) =>
        Told(mirror.Erase(number, beforeLength, afterLength, codePoints: true));

    public override bool SetSelection(int start, int end) => Told(mirror.Select(number, start, end));

    [SupportedOSPlatform("android34.0")]
    public override bool ReplaceText(int start, int end, ICharSequence text, int newCursorPosition, TextAttribute? textAttribute) =>
        Told(mirror.Replace(number, start, end, text.ToString(), newCursorPosition));

    public override bool BeginBatchEdit() => mirror.Begin(number);

    public override bool EndBatchEdit()
    {
        bool open = mirror.End(number);
        keyboard.Report();
        return open;
    }

    public override ICharSequence? GetTextBeforeCursorFormatted(int length, GetTextFlags flags) => ToJava(mirror.Before(number, length));

    public override ICharSequence? GetTextAfterCursorFormatted(int length, GetTextFlags flags) => ToJava(mirror.After(number, length));

    public override ICharSequence? GetSelectedTextFormatted(GetTextFlags flags) => ToJava(mirror.Selected(number));

    static Java.Lang.String? ToJava(string? text) => text is null ? null : new Java.Lang.String(text);

    [SupportedOSPlatform("android31.0")]
    public override SurroundingText? GetSurroundingText(int beforeLength, int afterLength, int flags) =>
        IsCurrent && mirror.Around(beforeLength, afterLength) is { } near ? new SurroundingText(near.Text, near.SelectionStart, near.SelectionEnd, near.Offset) : null;

    [SupportedOSPlatform("android33.0")]
    public override TextSnapshot? TakeSnapshot()
    {
        if (!IsCurrent || mirror.Around(Near, Near) is not { } near)
        {
            return null;
        }

        var marks = mirror.Read(out _);
        var around = new SurroundingText(near.Text, near.SelectionStart, near.SelectionEnd, near.Offset);
        return new TextSnapshot(around, marks.MarkStart, marks.MarkEnd, (int)GetCursorCapsMode(CapitalizationMode.Characters | CapitalizationMode.Words | CapitalizationMode.Sentences));
    }

    public override ExtractedText? GetExtractedText(ExtractedTextRequest? request, GetTextFlags flags)
    {
        const int Monitor = 1;
        if (request is null || !IsCurrent)
        {
            return null;
        }

        if (((int)flags & Monitor) != 0)
        {
            Watched = request.Token;
        }

        return Extract();
    }

    /// <summary>The text for a keyboard that shows all of it: of a very long one, what is around the caret.</summary>
    public ExtractedText? Extract() => mirror.Around(TextMirror.LongestPart / 2, TextMirror.LongestPart / 2) is not { } part ? null : new ExtractedText
    {
        Text = new Java.Lang.String(part.Text),
        StartOffset = part.Offset,
        PartialStartOffset = -1,
        PartialEndOffset = -1,
        SelectionStart = part.SelectionStart,
        SelectionEnd = part.SelectionEnd,
    };

    public override CapitalizationMode GetCursorCapsMode(CapitalizationMode reqModes) =>
        mirror.Around(Sentence, 0) is { } near ? TextUtils.GetCapsMode(near.Text, near.SelectionStart, reqModes) : 0;

    public override bool PerformEditorAction(ImeAction actionCode) => Told(mirror.Return(number));

    public override bool PerformContextMenuAction(int id) => id switch
    {
        Android.Resource.Id.SelectAll => Do(TextClientCommand.SelectAll),
        Android.Resource.Id.Cut => Do(TextClientCommand.Cut),
        Android.Resource.Id.Copy => Do(TextClientCommand.Copy),
        Android.Resource.Id.Paste or Android.Resource.Id.PasteAsPlainText => Do(TextClientCommand.Paste),
        Android.Resource.Id.Undo => Do(TextClientCommand.Undo),
        Android.Resource.Id.Redo => Do(TextClientCommand.Redo),
        _ => false,
    };

    bool Do(TextClientCommand command) => Told(mirror.Do(number, command));

    public override bool SendKeyEvent(KeyEvent? e) => e is not null && IsCurrent && keyboard.Types(e) || base.SendKeyEvent(e);

    /// <summary>A correction the keyboard made, which it has put in the text already: a field may show it, and none does.</summary>
    public override bool CommitCorrection(CorrectionInfo? correctionInfo) => IsCurrent;

    public override bool CommitCompletion(CompletionInfo? text) => false;

    public override bool RequestCursorUpdates(int cursorUpdateMode)
    {
        const int Immediate = 1, Monitor = 2;
        if (!IsCurrent)
        {
            return false;
        }

        keyboard.AskCaret((cursorUpdateMode & Immediate) != 0, (cursorUpdateMode & Monitor) != 0);
        return true;
    }

    public override void CloseConnection()
    {
        mirror.Close(number);
        base.CloseConnection();
    }
}
