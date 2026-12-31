using System.Numerics;

namespace Iodine.CSUI;

/// <summary>
/// Text editing on Android, on the app's side: it follows the text that has the focus, has the keyboard begin and end with it,
/// and does to it what the keyboard did to its copy (<see cref="TextMirror"/>). The framework draws the caret and the selection.
/// </summary>
internal sealed class AndroidTextInput
{
    readonly AndroidKeyboard _keyboard;
    readonly Action _requestFrame, _follow, _late;
    readonly Action<Action> _post;
    readonly TextMirror _mirror;
    ITextInputClient? _client;
    TextSession _session;
    CaretPlace _caret;
    TimerHandle _timer;
    float _scale = 1;
    int _posted;

    /// <param name="keyboard">Android's keyboard.</param>
    /// <param name="requestFrame">Has the window draw soon.</param>
    /// <param name="post">Runs something on the app's thread. It is called on the keyboard's.</param>
    /// <param name="now">The time in milliseconds, or null for the system's.</param>
    public AndroidTextInput(AndroidKeyboard keyboard, Action requestFrame, Action<Action> post, Func<long>? now = null)
    {
        (_keyboard, _requestFrame, _post) = (keyboard, requestFrame, post);
        _follow = FollowKeyboard;
        _late = FollowLate;
        _mirror = new TextMirror(Wake, now);
        keyboard.Mirror = _mirror;
    }

    /// <summary>Whether something that takes text has the focus.</summary>
    public bool Active => _client != null;

    void Wake()
    {
        if (Interlocked.Exchange(ref _posted, 1) == 0)
        {
            _post(_follow);
        }
    }

    /// <summary>
    /// Follows what has the focus, and tells the keyboard what the app changed in it. The window calls it after each frame while
    /// there is text to edit, so it does nothing if nothing did.
    /// </summary>
    /// <param name="client">The text, or null if nothing that takes any has the focus.</param>
    /// <param name="scale">Device pixels to a logical one.</param>
    public void Follow(ITextInputClient? client, float scale)
    {
        _scale = scale;
        if (client is null or { Kind: TextClientKind.Selectable })
        {
            if (_client != null)
            {
                Finish();
                _mirror.Stop();
                _keyboard.End();
            }

            return;
        }

        var session = new TextSession(client);
        if (_client == null || session.Id != _session.Id || session.Kind != _session.Kind)
        {
            Finish();
            (_client, _session) = (client, session);
            _mirror.Start(client);
            _keyboard.Begin(session, opens: true);
        }
        else
        {
            _client = client;
            _mirror.Continue(client);
            Sync();
            if (session != _session)
            {
                bool opens = session.Keyboard && !_session.Keyboard;
                _session = session;
                _keyboard.Begin(session, opens);
            }
        }

        Place(client);
    }

    /// <summary>The person tapped the text that has the focus.</summary>
    public void Tapped()
    {
        if (_client != null && _session.Keyboard)
        {
            _keyboard.Show();
        }
    }

    /// <summary>Lets go of the keyboard, as the window closes.</summary>
    public void Close()
    {
        Follow(null, 1);
        _keyboard.Mirror = null;
    }

    /// <summary>Finishes with the text followed so far: what the keyboard still did to it is done.</summary>
    void Finish()
    {
        if (_client is not { } client)
        {
            return;
        }

        _client = null;
        _caret = default;
        _mirror.Sync();
        client.Underline(-1, -1);
    }

    void FollowKeyboard()
    {
        Volatile.Write(ref _posted, 0);
        if (_client == null)
        {
            return;
        }

        Sync();
        if (_client is { } client)
        {
            Place(client);
        }

        _requestFrame();
    }

    void Sync()
    {
        var news = _mirror.Sync();
        if (news != TextNews.None)
        {
            _keyboard.Tell(news);
        }

        if (_mirror.IsHeld && !_timer.IsActive)
        {
            _timer = Dispatcher.Current.After(TimeSpan.FromMilliseconds(TextMirror.LongestBatchMs + 1), _late);
        }
    }

    void FollowLate()
    {
        _timer = default;
        FollowKeyboard();
    }

    void Place(ITextInputClient client)
    {
        if (!_keyboard.AsksCaret || _session.Kind != TextClientKind.Editable)
        {
            return;
        }

        int index = client.Selection.Caret;
        var place = client.Place;
        var caret = client.CaretAt(new TextSpot(index, client.Upstream));
        Vector2 top = Vector2.Transform(new(caret.X, caret.Y), place.ToWindow) * _scale, bottom = Vector2.Transform(new(caret.X, caret.Bottom), place.ToWindow) * _scale;
        var shown = place.Shown;
        bool isShown = caret.Bottom > shown.Y && caret.Y < shown.Bottom && caret.X >= shown.X - 1 && caret.X <= shown.Right + 1;
        var now = new CaretPlace(top.X, top.Y, bottom.Y, isShown, client.RightToLeft(index));
        if (now != _caret)
        {
            _caret = now;
            _keyboard.Place(now);
        }
    }
}
