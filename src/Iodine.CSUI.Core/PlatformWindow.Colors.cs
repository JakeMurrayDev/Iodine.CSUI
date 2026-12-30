using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    /// <summary>How long after light above white came or went a screen may still be making room for it. Checks shorten it.</summary>
    internal static TimeSpan LightSettles { get; set; } = TimeSpan.FromSeconds(2);

    static readonly TimeSpan s_settling = TimeSpan.FromSeconds(1.0 / 60), s_settled = TimeSpan.FromSeconds(0.5);

    ColorRange _colorRange;
    ScreenColors _screenColors = ScreenColors.Standard;
    TextureFormat _plainFormat = TextureFormat.Bgra8Unorm;
    bool _hasWideFormat, _taggedWide, _bright, _held, _colorsChanged;
    long _lightSettlesAt;
    IntPtr _limitWatch;
    TimerHandle _lightTimer;
    Action? _screenChanged, _lookAtLight;

    /// <summary>
    /// What a check says every window's screen is like. As a real one does, it has its headroom only while the window's layer
    /// asks for light above white, and none before.
    /// </summary>
    internal static ScreenColors? PretendScreen { get; set; }

    /// <summary>Whether a check says that the system asks for no light above white.</summary>
    internal static bool PretendHeld { get; set; }

    /// <summary>Gets or sets which colors the window can show, beyond sRGB's.</summary>
    /// <value>The range; <see cref="ColorRange.Standard"/> unless its options or the app say otherwise.</value>
    /// <remarks>
    /// <para>Setting it draws the window again. More than <see cref="ColorRange.Standard"/> takes twice the memory for what the
    /// window draws into, where its screen can show more: set it for as long as there is something to show with it, or
    /// for good in an app of photos.</para>
    /// <para>It works on macOS and iOS. On Windows and Linux a window shows sRGB's colors whatever it asks for, so a stronger
    /// color is the nearest one of those, and <see cref="ScreenColors"/> says so.</para>
    /// </remarks>
    public ColorRange ColorRange
    {
        get => _colorRange;
        set
        {
            if (value == _colorRange || _closing)
            {
                return;
            }

            _colorRange = value;
            FollowScreen();
            RequestFrame();
        }
    }

    /// <summary>Gets what of the window's colors its screen can show now.</summary>
    /// <value>The colors, as of the last frame; <see cref="ScreenColors.Standard"/> in a window that asked for no more.</value>
    /// <remarks>
    /// Content reads it as a signal, with <c>node.ScreenColors()</c>.
    /// </remarks>
    public ScreenColors ScreenColors => _screenColors;

    /// <summary>Whether the window's layer shows what is brighter than white, for checks.</summary>
    internal bool IsBright => _metalView != 0 && AppleScreen.IsExtended(SDL_Metal_GetLayer(_metalView));

    /// <summary>Whether the window looks at the screen's headroom now and then, for checks.</summary>
    internal bool LooksForLight => _lightTimer.IsActive;

    /// <summary>The format the window is drawn in, for checks.</summary>
    internal TextureFormat SurfaceFormat => _format;

    /// <summary>Hears of changes to the screen and to the device's power, while the window shows more than sRGB.</summary>
    void FollowScreen()
    {
        bool follows = _colorRange != ColorRange.Standard && !_closing;
        if (follows == _screenChanged is not null)
        {
            return;
        }

        if (follows)
        {
            _screenChanged = RequestFrame;
            SystemPower.Add(_screenChanged);
            if (_metalView != 0)
            {
                AppleScreen.Add(_screenChanged);
                _limitWatch = AppleScreen.WatchLimit(UIWindow);
            }

            return;
        }

        SystemPower.Remove(_screenChanged!);
        if (_metalView != 0)
        {
            AppleScreen.Remove(_screenChanged!);
            AppleScreen.UnwatchLimit(UIWindow, _limitWatch);
            _limitWatch = 0;
        }

        _screenChanged = null;
        _lightTimer.Cancel();
    }

    /// <summary>
    /// Reads what the screen can show, at the start of a frame, and has the window drawn again if it shows something
    /// that looks otherwise for it. A window of sRGB's colors asks the system nothing.
    /// </summary>
    void SyncColors()
    {
        if (_colorRange == ColorRange.Standard && !_renderer.IsRanged)
        {
            return;
        }

        _screenColors = ReadScreen(out _held);
        SyncFormat();
        float was = _renderer.Headroom, now = _screenColors.Headroom;
        _colorsChanged |= _screenColors.IsWide != _renderer.IsWide || (now != was && _renderer.Brightest > MathF.Min(now, was));
    }

    /// <summary>
    /// What the screen can show now of what the window asked for. A window on no screen goes by the last it was on: it is
    /// drawn again only once it is on one, and that may be the same.
    /// </summary>
    /// <param name="held">Whether it is to do without light above white for now: the device saves power, or the system asks.</param>
    ScreenColors ReadScreen(out bool held)
    {
        held = false;
        if (_colorRange == ColorRange.Standard)
        {
            return ScreenColors.Standard;
        }

        var screen = _metalView == 0 ? ScreenColors.Standard : AppleScreen.Of(UIWindow != 0 ? UIWindow : _nsWindow, out held) ?? _screenColors;
        if (PretendScreen is { } pretend)
        {
            screen = _bright ? pretend : pretend with { Headroom = 1 };
        }

        held |= PretendHeld || SystemPower.Now.IsScarce;
        return screen.Within(_colorRange, held);
    }

    /// <summary>Takes the range the window opens with, before its renderer is made.</summary>
    void StartColors(ColorRange range)
    {
        if (OperatingSystem.IsIOS())
        {
            UIWindow = Pointer(SDL_GetWindowProperties(_window), SDL_PROP_WINDOW_UIKIT_WINDOW_POINTER);
            AppleScreen.EnsureExtended(ObjC.Class("CAMetalLayer"));
        }

        _colorRange = range;
        _screenColors = ReadScreen(out _held);
        NegotiateFormat();
        _format = ChooseFormat();
    }

    /// <summary>The format to draw in: 8 bits a channel, unless the window shows more than that holds.</summary>
    TextureFormat ChooseFormat() => _hasWideFormat && _screenColors.NeedsWideTarget ? SceneRenderer.WideFormat : _plainFormat;

    /// <summary>Has the window drawn in the format its colors need now, as it may have come to another screen.</summary>
    void SyncFormat()
    {
        var format = ChooseFormat();
        bool ranged = _colorRange != ColorRange.Standard;
        if (_renderer.Stale || (format == _format && ranged == _renderer.IsRanged))
        {
            return;
        }

        bool changed = format != _format;
        _format = format;
        _renderer.Retarget(format, ranged);
        _colorsChanged = true;
        if (changed)
        {
            Configure();
        }
    }

    /// <summary>
    /// Says what the window's pixels are, once its surface is configured. wgpu has any layer of 16-bit floats show light above
    /// white, which costs power whatever is in it, so that is set again to what the window shows.
    /// </summary>
    void TagLayer()
    {
        bool wide = _format == SceneRenderer.WideFormat;
        if (_metalView == 0 || (!wide && !_taggedWide))
        {
            return;
        }

        var layer = SDL_Metal_GetLayer(_metalView);
        if (wide != _taggedWide)
        {
            DisplayColor.TagSrgb(layer, extended: _taggedWide = wide);
        }

        AppleScreen.SetExtended(layer, _bright);
    }

    /// <summary>
    /// At the end of every frame, whether or not it drew: has the screen make room above white if something in the window is
    /// brighter, and let go of it if nothing is any more or the window is to do without. A window that is still may gain or
    /// lose the light, as when Low Power Mode ends. The headroom doesn't say so: it is 1 until a layer asks for more. The room
    /// comes and goes over a second or so, without a word from iOS, so it is looked at until it settles, and now and then
    /// while it is used and the window is seen.
    /// </summary>
    void SyncBrightness()
    {
        bool bright = _colorRange == ColorRange.High && _format == SceneRenderer.WideFormat && _renderer.Brightest > 1
            && _screenColors.MostHeadroom > 1 && !_held;
        if (bright == _bright)
        {
            if (bright && !_lightTimer.IsActive)
            {
                LookAtLight();
            }

            return;
        }

        _bright = bright;
        if (_metalView != 0)
        {
            AppleScreen.SetExtended(SDL_Metal_GetLayer(_metalView), bright);
        }

        _natives?.Brighten(bright);
        _lightSettlesAt = Clock.Now + Dispatcher.Ticks(LightSettles);
        LookAtLight();
    }

    void LookAtLight()
    {
        _lightTimer.Cancel();
        bool settling = Clock.Now < _lightSettlesAt;
        if (!IsSeen || _colorRange != ColorRange.High || (!_bright && !settling))
        {
            return;
        }

        if (ReadScreen(out bool held) != _screenColors || held != _held)
        {
            RequestFrame();
        }

        _lightTimer = Dispatcher.Current.After(settling ? s_settling : s_settled, _lookAtLight ??= LookAtLight);
    }
}
