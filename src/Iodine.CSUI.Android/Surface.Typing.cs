using Android.Views;
using Android.Views.InputMethods;

using Covered = Android.Views.WindowInsets;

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

    /// <summary>
    /// What SDL is to hear of what Android covers: all but the keyboard. It takes any that shows for its own, and when the
    /// surface changes, as when the phone is turned, brings it up again for a hidden field of its own, which takes the focus
    /// from this view.
    /// </summary>
    static Covered? WithoutKeyboard(Covered? insets)
    {
        if (insets is null || !OperatingSystem.IsAndroidVersionAtLeast(30) || !insets.IsVisible(Covered.Type.Ime()))
        {
            return insets;
        }

        using var builder = new Covered.Builder(insets);
        return builder.SetVisible(Covered.Type.Ime(), false).Build();
    }

    bool Types(KeyEvent? e) => e is not null && _keyboard is { } keyboard && keyboard.Types(e);
}
