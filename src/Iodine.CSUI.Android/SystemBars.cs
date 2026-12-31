using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;

namespace Iodine.CSUI;

/// <summary>
/// The status bar and the navigation bar over the window, which lies under both: no color of their own, icons that read on
/// the window's background, and that background where nothing is drawn yet. For Android's main thread.
/// </summary>
/// <param name="activity">The app's activity.</param>
internal sealed class SystemBars(IodineActivity activity)
{
    bool _lightIcons;

    /// <summary>Has the window lie under the bars, and the bars show what it draws.</summary>
    internal void LayOut()
    {
        if (activity.Window is not { } window)
        {
            return;
        }

        window.SetSoftInputMode(SoftInput.AdjustResize);
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            window.NavigationBarContrastEnforced = false;
        }

        if (!OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            window.SetStatusBarColor(Color.Transparent);
            window.SetNavigationBarColor(Color.Transparent);
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(28) && !OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            window.Attributes!.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
        }

        ShowIcons();
    }

    /// <summary>Paints the window behind its drawing, and has the bars' icons read on it.</summary>
    internal void Set(Color background, bool lightIcons)
    {
        activity.Window?.SetBackgroundDrawable(new ColorDrawable(background));
        _lightIcons = lightIcons;
        ShowIcons();
    }

    void ShowIcons()
    {
        if (activity.Window is not { } window)
        {
            return;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            const int Both = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
            window.InsetsController?.SetSystemBarsAppearance(_lightIcons ? 0 : Both, Both);
            return;
        }

        var flags = SystemUiFlags.LayoutStable | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation;
        window.DecorView.SystemUiFlags = _lightIcons ? flags : flags | SystemUiFlags.LightStatusBar | SystemUiFlags.LightNavigationBar;
    }
}
