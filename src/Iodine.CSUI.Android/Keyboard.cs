using System.Text;

using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;

namespace Iodine.CSUI;

/// <summary>
/// Android's keyboard for the framework's text fields: it comes up and goes with the text that has the focus, hears of what the
/// app changes there, and has a hardware keyboard's keys among what it types. Everything here runs on the main thread but what
/// <see cref="AndroidKeyboard"/> asks, which is passed on to it.
/// </summary>
internal sealed class Keyboard : AndroidKeyboard
{
    readonly Surface _view;
    readonly InputMethodManager _manager;
    readonly Handler _main = new(Looper.MainLooper!);
    readonly Java.Lang.Runnable _hear, _raise;
    readonly HashSet<int> _down = [];
    TextSession? _session;
    Connection? _connection;
    TextMarks _told;
    CaretPlace? _caret;
    int _news, _accent, _revision;
    bool _comesBack;

    public Keyboard(Surface view)
    {
        _view = view;
        _manager = (InputMethodManager)view.Context!.GetSystemService(Context.InputMethodService)!;
        _hear = new Java.Lang.Runnable(Hear);
        _raise = new Java.Lang.Runnable(Raise);
    }

    /// <summary>Whether what has the focus takes text from a keyboard on the screen.</summary>
    public bool TakesText => _session is { Keyboard: true };

    internal override void Begin(TextSession session, bool opens) => _main.Post(() =>
    {
        _session = session;
        _caret = null;
        _manager.RestartInput(_view);
        if (!session.Keyboard)
        {
            Hide();
        }
        else if (opens)
        {
            Raise();
        }
    });

    internal override void End() => _main.Post(() =>
    {
        _session = null;
        _caret = null;
        Hide();
        _manager.RestartInput(_view);
    });

    internal override void Show() => _main.Post(_raise);

    internal override void Tell(TextNews news)
    {
        if (Interlocked.Or(ref _news, (int)news) == 0)
        {
            _main.Post(_hear);
        }
    }

    internal override void Place(in CaretPlace caret)
    {
        var at = caret;
        _main.Post(() =>
        {
            _caret = at;
            TellCaret();
        });
    }

    /// <summary>
    /// Has the keyboard come up. Android does nothing if the window hasn't the focus, as while the app starts, so it is asked
    /// again then.
    /// </summary>
    void Raise()
    {
        if (!TakesText)
        {
            return;
        }

        _view.RequestFocus();
        _comesBack = !_manager.ShowSoftInput(_view, 0);
    }

    void Hide()
    {
        _comesBack = false;
        _manager.HideSoftInputFromWindow(_view.WindowToken, 0);
    }

    /// <summary>
    /// The person went to another app, or came back. The keyboard is up again then if it was, which not every version of Android
    /// sees to for a view of the app's own.
    /// </summary>
    public void WindowFocused(bool focused)
    {
        if (!focused)
        {
            _comesBack = TakesText && AndroidShell.Insets.Keyboard > 0;
            _down.Clear();
        }
        else if (_comesBack)
        {
            _main.Post(_raise);
        }
    }

    /// <summary>A keyboard asks for the text: it is told what that is, and gets what it reads and edits it through.</summary>
    public IInputConnection? Connect(EditorInfo info)
    {
        AsksCaret = false;
        _connection = null;
        if (_session is not { Keyboard: true } session || Mirror is not { } mirror || mirror.Open() is not (> 0 and var number))
        {
            return null;
        }

        info.InputType = (Android.Text.InputTypes)AndroidEditorTraits.InputType(session);
        info.ImeOptions = (ImeFlags)AndroidEditorTraits.Options(session);
        info.FieldId = (int)(session.Id & int.MaxValue);
        _told = mirror.Read(out _revision);
        (info.InitialSelStart, info.InitialSelEnd) = (_told.Start, _told.End);
        _connection = new Connection(_view, this, mirror, number);
        info.InitialCapsMode = _connection.GetCursorCapsMode((Android.Text.CapitalizationMode)info.InputType);
        if (OperatingSystem.IsAndroidVersionAtLeast(30) && mirror.Around(Connection.Near, Connection.Near) is { } near)
        {
            info.SetInitialSurroundingSubText(near.Text, near.Offset);
        }

        return _connection;
    }

    /// <summary>The app changed the text, or what is selected of it.</summary>
    void Hear()
    {
        var news = (TextNews)Interlocked.Exchange(ref _news, 0);
        if (news >= TextNews.Rewritten)
        {
            _manager.RestartInput(_view);
        }
        else
        {
            Report();
        }
    }

    /// <summary>Tells the keyboard where the selection is, and what it works on, if it did more than it was told of. In the middle of an edit of several parts it waits.</summary>
    public void Report()
    {
        if (_connection is not { } connection || Mirror is not { } mirror || !connection.IsCurrent || connection.IsOpen)
        {
            return;
        }

        var marks = mirror.Read(out int revision);
        if (marks != _told)
        {
            _told = marks;
            _manager.UpdateSelection(_view, marks.Start, marks.End, marks.MarkStart, marks.MarkEnd);
        }

        if (revision != _revision)
        {
            _revision = revision;
            if (connection.Watched is { } token && connection.Extract() is { } text)
            {
                _manager.UpdateExtractedText(_view, token, text);
            }
        }
    }

    /// <summary>The keyboard wants to know where the caret is: now, if that is known, or as it moves.</summary>
    public void AskCaret(bool now, bool follows)
    {
        AsksCaret = now || follows;
        if (now && _caret is not null)
        {
            _main.Post(TellCaret);
        }
        else if (AsksCaret)
        {
            Mirror?.Nudge();
        }
    }

    void TellCaret()
    {
        if (_caret is not { } caret || !AsksCaret || Mirror is not { } mirror)
        {
            return;
        }

        var marks = mirror.Read(out _);
        var at = new int[2];
        _view.GetLocationOnScreen(at);
        using var toScreen = new Matrix();
        toScreen.SetTranslate(at[0], at[1]);
        using var builder = new CursorAnchorInfo.Builder();
        builder.SetMatrix(toScreen);
        builder.SetSelectionRange(marks.Start, marks.End);
        if (mirror.Marked(out int start) is { } marked)
        {
            builder.SetComposingText(start, marked);
        }

        var flags = (caret.IsShown ? CursorAnchorFlags.HasVisibleRegion : CursorAnchorFlags.HasInvisibleRegion) | (caret.RightToLeft ? CursorAnchorFlags.IsRtl : 0);
        builder.SetInsertionMarkerLocation(caret.X, caret.Top, caret.Bottom, caret.Bottom, flags);
        _manager.UpdateCursorAnchorInfo(_view, builder.Build());
    }

    /// <summary>
    /// A key of a hardware keyboard, or one that a keyboard on the screen sends as such. While there is a text to type in it is
    /// heard among what else is typed, in order, with what it types; otherwise it is SDL's. It comes up where it went down.
    /// </summary>
    /// <returns><see langword="true"/> if it was heard here; <see langword="false"/> to leave it to SDL.</returns>
    public bool Types(KeyEvent e)
    {
        if (Mirror is not { } mirror)
        {
            return false;
        }

        int code = (int)e.KeyCode;
        var key = AndroidKeys.Of(code);
        var held = AndroidKeys.Modifiers((int)e.MetaState);
        if (e.Action == KeyEventActions.Up)
        {
            return _down.Remove(code) && mirror.KeyUp(key, held);
        }

        if (e.Action != KeyEventActions.Down || e.IsFromSource(InputSourceType.Gamepad) || e.IsFromSource(InputSourceType.Joystick) || !mirror.IsLive)
        {
            return false;
        }

        Span<char> typed = stackalloc char[2];
        var text = typed[..TypedBy(e, held, typed)];
        if (!AndroidKeys.IsTyped(code, !text.IsEmpty) || !mirror.KeyDown(key, held, e.RepeatCount > 0, text))
        {
            return false;
        }

        _down.Add(code);
        Report();
        return true;
    }

    /// <summary>What a key types, with an accent typed before it. Held with Control or Meta it is a shortcut and types nothing.</summary>
    int TypedBy(KeyEvent e, Modifiers held, Span<char> into)
    {
        int typed = (held & (Modifiers.Control | Modifiers.Super)) != 0 ? 0 : e.UnicodeChar;
        if ((typed & KeyCharacterMap.CombiningAccent) != 0)
        {
            _accent = typed & KeyCharacterMap.CombiningAccentMask;
            return 0;
        }

        if (typed != 0 && _accent != 0)
        {
            typed = KeyCharacterMap.GetDeadChar(_accent, typed) is not 0 and var joined ? joined : typed;
            _accent = 0;
        }

        return Rune.TryCreate(typed, out var rune) && !Rune.IsControl(rune) ? rune.EncodeToUtf16(into) : 0;
    }
}
