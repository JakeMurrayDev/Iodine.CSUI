using Android.Views;
using Android.Views.InputMethods;

namespace Iodine.CSUI;

/// <remarks>This half is what Android's keyboards ask of a view that takes text.</remarks>
internal sealed partial class Surface
{
    Keyboard? _keyboard;

    /// <summary>Has the framework's text fields typed in through this view, before the app's thread starts.</summary>
    internal void FollowTyping() => AndroidKeyboard.Current = _keyboard = new Keyboard(this);

    public override bool OnCheckIsTextEditor() => _keyboard is { TakesText: true };

    public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs) => outAttrs is null ? null : _keyboard?.Connect(outAttrs);

    public override void OnWindowFocusChanged(bool hasWindowFocus)
    {
        base.OnWindowFocusChanged(hasWindowFocus);
        _keyboard?.WindowFocused(hasWindowFocus);
    }

    bool Types(KeyEvent? e) => e is not null && _keyboard is { } keyboard && keyboard.Types(e);
}
