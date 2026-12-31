using Android.Content;
using Android.Views;

using Org.Libsdl.App;

using Covered = Android.Views.WindowInsets;
using Sides = Android.Graphics.Insets;

namespace Iodine.CSUI;

/// <summary>
/// The view the window draws on: SDL's, which passes on touches and keys, with what SDL leaves to an app. The surface is let
/// go of before Android takes it, and what Android covers is told apart: its bars and the screen's cutouts, the keyboard as it
/// slides, and how round the screen's corners are.
/// </summary>
internal sealed partial class Surface(Context context, Shell shell) : SDLSurface(context)
{
    bool _slides;

    public override void SurfaceChanged(ISurfaceHolder? holder, Android.Graphics.Format format, int width, int height)
    {
        base.SurfaceChanged(holder, format, width, height);
        AndroidSurface.Came();
    }

    public override void SurfaceDestroyed(ISurfaceHolder? holder)
    {
        AndroidSurface.Goes(() => shell.IsAppRunning);
        base.SurfaceDestroyed(holder);
    }

    /// <summary>What is in the window, for TalkBack.</summary>
    public override Android.Views.Accessibility.AccessibilityNodeProvider? AccessibilityNodeProvider => shell.Reader.Provider ?? base.AccessibilityNodeProvider;

    protected override bool DispatchHoverEvent(MotionEvent? e) => (e is not null && shell.Reader.Hover(e)) || base.DispatchHoverEvent(e);

    /// <summary>Back is the activity's to hear: SDL would take it for a key. What is typed into a text goes there in its turn.</summary>
    public override bool OnKey(View? v, Keycode keyCode, KeyEvent? e) => keyCode != Keycode.Back && (Types(e) || base.OnKey(v, keyCode, e));

    public override Covered? OnApplyWindowInsets(View? v, Covered? insets)
    {
        if (insets is not null)
        {
            Cover(insets);
        }

        base.OnApplyWindowInsets(v, WithoutKeyboard(insets));
        return insets;
    }

    /// <summary>Follows the keyboard as it slides, which Android 11 and later tell of frame by frame.</summary>
    internal void FollowKeyboard()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            SetWindowInsetsAnimationCallback(new Slide(this));
        }
    }

    /// <summary>
    /// Tells the window what is covered. Before Android 11 the keyboard and the bar under it are one number, and the bar's own
    /// is the stable one: a view is given insets without it, so it is read from the root's.
    /// </summary>
    void Cover(Covered insets)
    {
        Edges safe;
        float keyboard;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            safe = ToEdges(insets.GetInsets(Covered.Type.SystemBars() | Covered.Type.DisplayCutout()));
            keyboard = insets.GetInsets(Covered.Type.Ime()).Bottom;
        }
        else
        {
            var all = RootWindowInsets ?? insets;
            safe = new Edges(all.SystemWindowInsetTop, all.SystemWindowInsetRight, all.StableInsetBottom, all.SystemWindowInsetLeft);
            keyboard = all.SystemWindowInsetBottom > all.StableInsetBottom ? all.SystemWindowInsetBottom : 0;
            if (OperatingSystem.IsAndroidVersionAtLeast(28) && all.DisplayCutout is { } cutout)
            {
                safe = new Edges(Math.Max(safe.Top, cutout.SafeInsetTop), Math.Max(safe.Right, cutout.SafeInsetRight),
                    Math.Max(safe.Bottom, cutout.SafeInsetBottom), Math.Max(safe.Left, cutout.SafeInsetLeft));
            }
        }

        if (_slides)
        {
            keyboard = AndroidShell.Insets.Keyboard;
        }

        AndroidShell.Cover(new WindowInsets(safe, keyboard) { CornerRadius = Corner(insets) }, _slides);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
    static Edges ToEdges(Sides insets) => new(insets.Top, insets.Right, insets.Bottom, insets.Left);

    static float Corner(Covered insets) =>
        OperatingSystem.IsAndroidVersionAtLeast(31) ? insets.GetRoundedCorner((int)RoundedCornerPosition.BottomLeft)?.Radius ?? 0 : 0;

    [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
    sealed class Slide(Surface surface) : WindowInsetsAnimation.Callback((int)WindowInsetsAnimationDispatchMode.Stop)
    {
        static bool IsKeyboard(WindowInsetsAnimation animation) => (animation.TypeMask & Covered.Type.Ime()) != 0;

        public override void OnPrepare(WindowInsetsAnimation animation) => surface._slides |= IsKeyboard(animation);

        public override Covered OnProgress(Covered insets, IList<WindowInsetsAnimation> runningAnimations)
        {
            if (surface._slides)
            {
                AndroidShell.Cover(AndroidShell.Insets with { Keyboard = insets.GetInsets(Covered.Type.Ime()).Bottom }, sliding: true);
            }

            return insets;
        }

        public override void OnEnd(WindowInsetsAnimation animation)
        {
            if (IsKeyboard(animation))
            {
                surface._slides = false;
                surface.RequestApplyInsets();
            }
        }
    }
}
