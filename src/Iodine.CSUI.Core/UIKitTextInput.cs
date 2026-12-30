using System.Numerics;

namespace Iodine.CSUI;

/// <summary>
/// Text editing on iOS: a view with nothing in it over the text that has the focus, which speaks UIKit's <c>UITextInput</c> for
/// it. UIKit's keyboard, dictation, autocorrection, selection handles, loupe and menus work on the framework's own text through it,
/// as they do on a text view of the system's. One view serves the window, moving with the focus and with what scrolls it.
/// </summary>
/// <remarks>
/// This half keeps the view where the text is and tells UIKit of changes it didn't make. The other half, in
/// UIKitTextView.cs, is what UIKit asks of the view.
/// </remarks>
internal sealed unsafe partial class UIKitTextInput : IDisposable
{
    static readonly List<UIKitTextInput> s_all = [];

    readonly PlatformWindow _window;

    /// <summary>The view the framework draws in, whose subview the text's view is.</summary>
    readonly IntPtr _root;

    readonly IntPtr _view, _tokenizer, _undo, _noKeyboard;
    readonly List<Bounds> _covered = [];
    readonly KeyEcho _echo = new();

    /// <summary>Shows the edit menu where the framework asks for it, or 0 before iOS 16.</summary>
    readonly IntPtr _menu;

    IntPtr _interaction;

    /// <summary>The groups of the shortcuts bar, held while it shows none.</summary>
    IntPtr _leading, _trailing;

    bool _shortcutsGone;

    /// <summary>What draws the caret, the highlight and the handles for <see cref="_interaction"/>, which holds it, or 0 before iOS 17.</summary>
    IntPtr _display;

    /// <summary>What was drawn last: UIKit is told of it whoever changed it.</summary>
    (Seen Text, Bounds Shown) _drawn;

    /// <summary>Who UIKit wants told of changes. The view holds it weakly, and UIKit sets it to nil before it goes.</summary>
    IntPtr _listener;

    ITextInputClient? _client;
    ulong _id;
    TextClientKind _kind;
    TextTraits _traits;
    bool _secret, _multiline;

    /// <summary>What UIKit was last told, or did itself.</summary>
    Seen _known;

    /// <summary>What the field's text is to UIKit, one of its constants, or 0.</summary>
    IntPtr _content;

    TextClientPlace _place;
    Rgba _tint;
    double _points = 1;

    /// <summary>Whether the view was put anywhere since it took the keyboard. A text can begin with no place, on a screen that moves.</summary>
    bool _placed;

    /// <summary>Whether the view lets go of the keyboard because the framework said so.</summary>
    bool _leaving;

    /// <summary>
    /// Whether UIKit is being told that something will change. It has changed already, and UIKit takes the word for a chance to put a
    /// correction it had in mind in place, at a selection that isn't the one it knew: what it asks for meanwhile isn't done.
    /// </summary>
    bool _telling;

    /// <summary>
    /// The last place UIKit was given for a point or a line's end, which says which end of a wrapped line it meant. It is for what
    /// UIKit does next with that place: once the caret or the text moved, the field knows the caret's side itself.
    /// </summary>
    TextSpot _pointed = s_nowhere;

    static readonly TextSpot s_nowhere = new(-1);

    /// <summary>The text as UIKit saw it: which it was, what was selected and in progress, and where that was drawn.</summary>
    readonly record struct Seen(int Version, int Anchor, int Caret, int MarkStart, int MarkEnd, int Layout);

    public UIKitTextInput(PlatformWindow window, IntPtr root)
    {
        _window = window;
        _root = root;
        var pool = ObjC.PoolPush();
        try
        {
            _view = UIKit.New(ViewClass());
            s_all.Add(this);
            _tokenizer = ObjC.Send(ObjC.Send(s_tokenizerClass, "alloc"), ObjC.Selector("initWithTextInput:"), _view);
            _undo = UIKit.New(UndoClass());
            _noKeyboard = UIKit.New(ObjC.Class("UIView"));
            ObjC.SendBool(_view, ObjC.Selector("setClipsToBounds:"), 1);
            ObjC.SendBool(_view, ObjC.Selector("setMultipleTouchEnabled:"), 1);
            ObjC.SendBool(_view, ObjC.Selector("setHidden:"), 1);
            ObjC.Send(root, ObjC.Selector("addSubview:"), _view);
            if (ObjC.Class("UIEditMenuInteraction") is var menus and not 0)
            {
                _menu = ObjC.Send(ObjC.Send(menus, "alloc"), ObjC.Selector("initWithDelegate:"), 0);
                ObjC.Send(_view, ObjC.Selector("addInteraction:"), _menu);
            }
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Whether the view has the keyboard, on the screen or off it.</summary>
    public bool Active => _client != null;

    /// <summary>Whether UIKit gives the view what is typed: not if something else took the keyboard since.</summary>
    public bool HasKeyboard => ObjC.GetBool(_view, s_isFirstResponder) != 0;

    /// <summary>Whether a key SDL heard is one the view hears too: a hardware keyboard's keys go to both.</summary>
    public bool Hears(int scancode, bool down) => _echo.Repeats(scancode, down, Active);

    /// <summary>
    /// Follows what has the focus: takes the keyboard for it or lets go, puts the view where the text is, and tells UIKit what
    /// changed in it. The window calls it after each frame while there is text to edit, so it does nothing if nothing did.
    /// </summary>
    /// <param name="client">The text, or null if nothing that takes any has the focus.</param>
    /// <param name="points">UIKit's points to the framework's logical pixel.</param>
    public void Follow(ITextInputClient? client, double points)
    {
        if (client == null)
        {
            Leave();
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            bool other = _client == null || client.Id != _id;
            _content = other || client.Traits.Content != _traits.Content ? ContentTypeOf(client.Traits.Content) : _content;
            bool rebuild = other || client.Kind != _kind || client.Secret != _secret || client.Multiline != _multiline || client.Traits != _traits;
            var kind = _kind;
            if (other && _client != null)
            {
                Finish();
            }

            (_client, _id, _kind, _traits, _secret, _multiline) = (client, client.Id, client.Kind, client.Traits, client.Secret, client.Multiline);
            if (_interaction == 0 || kind != _kind)
            {
                Interact();
            }

            Move(points);
            Tint(client);
            if (ObjC.GetBool(_view, s_isFirstResponder) == 0)
            {
                Known();
                _echo.Clear();
                ObjC.GetBool(_view, s_becomeFirstResponder);
                _window.Accessibility?.Editing(_view, _id);
                Display(anew: true);
                return;
            }

            if (rebuild)
            {
                Tell(text: true, selection: true);
                ObjC.Send(_view, s_reloadInputViews);
                if (other)
                {
                    _window.Accessibility?.Editing(_view, _id);
                }

                Display(anew: true);
                return;
            }

            if (_known != State())
            {
                Tell(text: _known.Version != client.Version, selection: true);
            }

            Display(anew: false);
        }
        finally
        {
            ObjC.PoolPop(pool);
        }
    }

    /// <summary>Shows the menu with Cut, Copy and Paste over the selection, as a long press that began before the view was there asks for.</summary>
    public void ShowMenu()
    {
        if (_client is not { } client)
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var over = Chosen(client);
            if (_menu != 0)
            {
                var at = new ObjC.CGPoint(over.X + (over.Width / 2), over.Y);
                ObjC.Send(_menu, ObjC.Selector("presentEditMenuWithConfiguration:"),
                    UIKit.AtPoint(ObjC.Class("UIEditMenuConfiguration"), ObjC.Selector("configurationWithIdentifier:sourcePoint:"), 0, at));
                return;
            }

            UIKit.InRect(ObjC.Send(ObjC.Class("UIMenuController"), "sharedMenuController"), ObjC.Selector("showMenuFromView:rect:"), _view, over);
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>The rectangle around the selection, or the caret, in the view.</summary>
    UIKit.Rect Chosen(ITextInputClient client)
    {
        var (anchor, caret) = client.Selection;
        if (anchor == caret)
        {
            return UIKit.Rect.Of(client.CaretAt(Spot(caret)), _points);
        }

        _covered.Clear();
        client.Cover(Math.Min(anchor, caret), Math.Max(anchor, caret), _covered);
        if (_covered.Count == 0)
        {
            return UIKit.Rect.Of(client.CaretAt(Spot(caret)), _points);
        }

        var all = _covered[0];
        foreach (var r in _covered)
        {
            float x = MathF.Min(all.X, r.X), y = MathF.Min(all.Y, r.Y);
            all = new Bounds(x, y, MathF.Max(all.Right, r.Right) - x, MathF.Max(all.Bottom, r.Bottom) - y);
        }

        var shown = all.Intersect(_place.Shown);
        return UIKit.Rect.Of(shown.Width > 0 && shown.Height > 0 ? shown : all, _points);
    }

    void Leave()
    {
        if (_client == null)
        {
            return;
        }

        var pool = ObjC.PoolPush();
        _leaving = true;
        try
        {
            _window.Accessibility?.NotEditing();
            ObjC.GetBool(_view, ObjC.Selector("resignFirstResponder"));
            ObjC.SendBool(_view, ObjC.Selector("setHidden:"), 1);
            _client = null;
            _place = default;
            _placed = false;
            _enter = default;
        }
        finally
        {
            _leaving = false;
            ObjC.PoolPop(pool);
        }
    }

    /// <summary>
    /// The view let go of the keyboard. If the framework didn't ask for that, the person put the keyboard away, or the system
    /// took it for something it shows: the text loses the focus, so that a tap brings the keyboard back.
    /// </summary>
    void Resigned()
    {
        if (_leaving || _client is not { } client)
        {
            return;
        }

        Leave();
        Platform.Post(client.Ended);
    }

    /// <summary>
    /// Has UIKit's own interaction for text on the view: the taps, the loupe, the handles, the caret, the highlight and the
    /// menu. Something that takes keys and shows no text of its own gets none.
    /// </summary>
    void Interact()
    {
        if (_interaction != 0)
        {
            ObjC.Send(_view, ObjC.Selector("removeInteraction:"), _interaction);
            ObjC.Release(_interaction);
            _interaction = _display = 0;
        }

        ShortcutsBar(_kind != TextClientKind.Keys);
        if (_kind == TextClientKind.Keys)
        {
            return;
        }

        _interaction = UIKit.Retain(ObjC.SendInt(ObjC.Class("UITextInteraction"), ObjC.Selector("textInteractionForMode:"), _kind == TextClientKind.Editable ? 0 : 1));
        ObjC.Send(_interaction, ObjC.Selector("setTextInput:"), _view);
        ObjC.Send(_view, ObjC.Selector("addInteraction:"), _interaction);
        if (ObjC.Class("UITextSelectionDisplayInteraction") is var displays and not 0)
        {
            var all = ObjC.Send(_view, "interactions");
            for (nint i = 0, count = ObjC.GetInt(all, ObjC.Selector("count")); i < count && _display == 0; i++)
            {
                var one = ObjC.SendInt(all, ObjC.Selector("objectAtIndex:"), i);
                _display = UIKit.Yes(ObjC.Send(one, ObjC.Selector("isKindOfClass:"), displays)) ? one : 0;
            }
        }
    }

    /// <summary>
    /// Shows an iPad's bar with undo, paste and dictation for text, and none for what only takes keys, as a menu that goes to
    /// the item typed. With no on-screen keyboard the bar would stand alone at the bottom of the window.
    /// </summary>
    void ShortcutsBar(bool shows)
    {
        if (shows != _shortcutsGone)
        {
            return;
        }

        var bar = ObjC.Send(_view, "inputAssistantItem");
        if (!shows)
        {
            (_leading, _trailing) = (UIKit.Retain(ObjC.Send(bar, "leadingBarButtonGroups")), UIKit.Retain(ObjC.Send(bar, "trailingBarButtonGroups")));
        }

        var none = shows ? 0 : ObjC.Send(ObjC.Class("NSArray"), "array");
        ObjC.Send(bar, ObjC.Selector("setLeadingBarButtonGroups:"), shows ? _leading : none);
        ObjC.Send(bar, ObjC.Selector("setTrailingBarButtonGroups:"), shows ? _trailing : none);
        if (shows)
        {
            ObjC.Release(_leading);
            ObjC.Release(_trailing);
            _leading = _trailing = 0;
        }

        _shortcutsGone = !shows;
    }

    /// <summary>
    /// Has UIKit draw the caret, or the highlight and the handles, where they are now. From iOS 17 it starts to by itself only once a
    /// finger has chosen something, and a field that took the focus by itself, or from another, would show no caret.
    /// </summary>
    void Display(bool anew)
    {
        if (_display == 0)
        {
            return;
        }

        var now = (State(), _place.Shown);
        if (!anew && now == _drawn)
        {
            return;
        }

        _drawn = now;
        if (ObjC.GetBool(_display, s_isActivated) == 0)
        {
            ObjC.SendBool(_display, s_setActivated, 1);
        }

        ObjC.Send(_display, s_setNeedsSelectionUpdate);
        ObjC.Send(_display, s_layoutManagedSubviews);
    }

    /// <summary>
    /// Puts the view over the part of the text that shows. Its own coordinates are the text's, so what UIKit draws in it stays
    /// at its characters as the text scrolls, without being asked for again.
    /// </summary>
    void Move(double points)
    {
        var place = _client!.Place;
        if (_placed && place == _place && points == _points)
        {
            return;
        }

        bool shows = place.Around is { Width: > 0, Height: > 0 };
        if (shows)
        {
            var b = place.Around;
            var middle = Vector2.Transform(new Vector2(b.X + (b.Width / 2), b.Y + (b.Height / 2)), place.ToWindow);
            UIKit.SetAffine(_view, s_setTransform, UIKit.Affine.Of(place.ToWindow));
            UIKit.SetRect(_view, s_setBounds, UIKit.Rect.Of(b, points));
            UIKit.SetPoint(_view, s_setCenter, new ObjC.CGPoint(middle.X * points, middle.Y * points));
        }

        ObjC.SendBool(_view, s_setHidden, 0);
        UIKit.SetDouble(_view, s_setAlpha, shows ? 1 : 0);
        (_place, _points, _placed) = (place, points, true);
    }

    /// <summary>
    /// UIKit draws the caret, or else the highlight, fainter, and the handles, all in the view's tint: each gets the colour the
    /// framework would draw it in, as they never show together.
    /// </summary>
    void Tint(ITextInputClient client)
    {
        var (anchor, caret) = client.Selection;
        var tint = anchor == caret ? client.Caret : client.Tint;
        if (tint != _tint)
        {
            _tint = tint;
            ObjC.Send(_view, s_setTintColor, UIKit.Color(tint));
        }
    }

    Seen State()
    {
        var c = _client!;
        var (anchor, caret) = c.Selection;
        var (start, end) = c.Marked ?? (-1, -1);
        return new Seen(c.Version, anchor, caret, start, end, c.Layout);
    }

    void Known() => (_known, _pointed) = (State(), s_nowhere);

    /// <summary>
    /// Tells UIKit that the text or the selection isn't what it was: it asks again for what it needs. That is also how it learns
    /// that the caret is drawn elsewhere, as it asks for its place at no other time.
    /// </summary>
    void Tell(bool text, bool selection)
    {
        Known();
        if (_listener == 0)
        {
            return;
        }

        _telling = true;
        try
        {
            if (text)
            {
                ObjC.Send(_listener, s_textWillChange, _view);
            }

            if (selection)
            {
                ObjC.Send(_listener, s_selectionWillChange, _view);
            }
        }
        finally { _telling = false; }

        if (selection)
        {
            ObjC.Send(_listener, s_selectionDidChange, _view);
        }

        if (text)
        {
            ObjC.Send(_listener, s_textDidChange, _view);
        }
    }

    /// <summary>
    /// The focus went from one text to another, which UIKit hears of while the view still stands for the first: a correction it
    /// had in mind for a word there is made there.
    /// </summary>
    void Finish()
    {
        if (_listener != 0)
        {
            ObjC.Send(_listener, s_selectionWillChange, _view);
        }
    }

    /// <summary>
    /// One of UIKit's edits was made. UIKit takes it that the text is now what it asked for, so it hears of the change only if a
    /// filter, a limit or the app's own code made something else of it.
    /// </summary>
    void Made(bool asAsked)
    {
        if (_client == null)
        {
            return;
        }

        if (asAsked)
        {
            Known();
        }
        else
        {
            Tell(text: true, selection: true);
        }

        UndoChanged();
        Changed();
    }

    /// <summary>UIKit's calls come while the loop sleeps, some from its own timers: what they change shows with the next frame.</summary>
    void Changed()
    {
        _window.RequestFrame();
        MainRunLoop.Wake();
    }

    /// <summary>The undo keys over an iPad's keyboard look again at whether there is anything to undo when their manager says something happened.</summary>
    void UndoChanged() => ObjC.Send(s_center, s_post, s_undoGroupClosed, _undo);

    public void Dispose()
    {
        Leave();
        if (!s_all.Remove(this))
        {
            return;
        }

        ObjC.Send(_view, "removeFromSuperview");
        ObjC.Release(_interaction);
        ObjC.Release(_menu);
        ObjC.Release(_tokenizer);
        ObjC.Release(_undo);
        ObjC.Release(_noKeyboard);
        ObjC.Release(_leading);
        ObjC.Release(_trailing);
        ObjC.Release(_floating);
        ObjC.Release(_view);
    }

    static readonly IntPtr s_isFirstResponder = ObjC.Selector("isFirstResponder"), s_setTransform = ObjC.Selector("setTransform:"),
        s_setBounds = ObjC.Selector("setBounds:"), s_setCenter = ObjC.Selector("setCenter:"), s_textWillChange = ObjC.Selector("textWillChange:"),
        s_textDidChange = ObjC.Selector("textDidChange:"), s_selectionWillChange = ObjC.Selector("selectionWillChange:"),
        s_selectionDidChange = ObjC.Selector("selectionDidChange:"), s_isActivated = ObjC.Selector("isActivated"),
        s_setActivated = ObjC.Selector("setActivated:"), s_setNeedsSelectionUpdate = ObjC.Selector("setNeedsSelectionUpdate"),
        s_layoutManagedSubviews = ObjC.Selector("layoutManagedSubviews"), s_becomeFirstResponder = ObjC.Selector("becomeFirstResponder"),
        s_reloadInputViews = ObjC.Selector("reloadInputViews"), s_setHidden = ObjC.Selector("setHidden:"), s_setAlpha = ObjC.Selector("setAlpha:"),
        s_setTintColor = ObjC.Selector("setTintColor:"), s_post = ObjC.Selector("postNotificationName:object:");

    static readonly IntPtr s_center = ObjC.Send(ObjC.Class("NSNotificationCenter"), "defaultCenter"),
        s_undoGroupClosed = ObjC.NewString("NSUndoManagerDidCloseUndoGroupNotification");
}

/// <summary>
/// Enter on a hardware keyboard. UIKit tells of it twice, as a key with what is held with it, and as the text it types, without;
/// held down, it goes on as the text alone. The text of a quick press may come when the key is up already.
/// </summary>
internal struct HeldEnter
{
    Modifiers _with;
    bool _down, _due;

    /// <summary>The key went down.</summary>
    public void Down(Modifiers with) => (_with, _down, _due) = (with, true, true);

    /// <summary>The key came up, or the system took it.</summary>
    public void Up() => _down = false;

    /// <summary>Its text came, or that of the return key on the screen, which has nothing held with it.</summary>
    /// <param name="repeat">Whether the key is held down and its text came before.</param>
    /// <returns>What is held with it.</returns>
    public Modifiers Typed(out bool repeat)
    {
        repeat = _down && !_due;
        var with = _down || _due ? _with : Modifiers.None;
        _due = false;
        return with;
    }
}

/// <summary>
/// Which of the keys SDL hears the text's view hears as well. A hardware keyboard's keys reach SDL from a system framework of
/// their own and the view through UIKit, in either order. A key the view handled may have moved the focus out of the text by the
/// time SDL tells of it, and must not act twice.
/// </summary>
internal sealed class KeyEcho
{
    readonly sbyte[] _ahead = new sbyte[512];
    readonly bool[] _held = new bool[512], _said = new bool[512];

    /// <summary>The view heard a key go down. Returns whether the framework has heard it from SDL, before the view had the keyboard.</summary>
    public bool Heard(int scancode)
    {
        if ((uint)scancode >= (uint)_ahead.Length)
        {
            return false;
        }

        _ahead[scancode]++;
        _held[scancode] = true;
        return _said[scancode];
    }

    /// <summary>SDL heard a key. Returns whether it is the view's, now or when the key went down.</summary>
    public bool Repeats(int scancode, bool down, bool active)
    {
        if ((uint)scancode >= (uint)_ahead.Length)
        {
            return active;
        }

        ref sbyte ahead = ref _ahead[scancode];
        if (!down)
        {
            bool held = _held[scancode];
            (ahead, _held[scancode], _said[scancode]) = (0, false, false);
            return held && active;
        }

        bool heard = active || ahead > 0;
        if (heard)
        {
            ahead--;
        }

        _said[scancode] = !heard;
        return heard;
    }

    public void Clear()
    {
        Array.Clear(_ahead);
        Array.Clear(_held);
    }
}
