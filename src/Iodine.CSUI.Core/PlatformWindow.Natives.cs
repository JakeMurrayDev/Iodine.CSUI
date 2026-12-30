using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow : INativeStackHost
{
    NativeStack? _natives;
    HeldKeys _nativeKeys;
    TextInputArea _textArea;
    TextInputArea? _textWaits;
    List<MouseDownEvent>? _nativePresses;
    Action? _raisePresses;

    /// <summary>
    /// Gets or sets what says which of the system's views the pointer meets at a point of the window, in logical pixels:
    /// none where something of the window's own lies over them and takes the pointer.
    /// </summary>
    internal Func<Point, NativeItem?>? NativeAt { get; set; }

    /// <summary>Gets or sets what hears a pointer go down on one of the system's views, which takes it from the window.</summary>
    internal Action<MouseDownEvent>? NativePressed { get; set; }

    /// <summary>Gets the stack of the system's views, for checks.</summary>
    /// <value>The stack, or <see langword="null"/> while the window shows none.</value>
    internal NativeStack? Natives => _natives;

    bool IWindowHost.HasNativeGlass => NativeItem.HasGlass;

    bool IWindowHost.TakeKeyboard()
    {
        if (_natives is not { HasKeyboard: true } natives)
        {
            return false;
        }

        natives.TakeKeyboard();
        return true;
    }

    /// <summary>
    /// Whether a key that went down is typed into one of the system's views, as SDL reports every key, whatever has the
    /// keyboard. One with the modifier shortcuts have is the window's as well, as a menu's shortcut would be. A field of the
    /// window's that still had the focus lets go of it, and whatever else takes text waits for the keyboard to come back.
    /// </summary>
    bool IsNativesKey(int scancode, Modifiers mods)
    {
        bool typed = NativesType;
        if (typed && _textInput)
        {
            var area = _textArea;
            StopTextInput();
            _textWaits = area;
            TextInputEnded?.Invoke();
        }

        typed &= (mods & ModifierKeys.Primary) == 0;
        _nativeKeys.Down(scancode, typed);
        return typed;
    }

    /// <summary>
    /// Whether one of the system's views has the keyboard. The text of a key is its own then: SDL makes text of the first
    /// one yet, before the window hears of the key and stops it.
    /// </summary>
    bool NativesType => _natives is { HasKeyboard: true };

    /// <summary>Takes text again for what had the focus when one of the system's views took the keyboard, once none has it.</summary>
    void ResumeTextInput()
    {
        if (_textWaits is { } at && !_closing && !NativesType)
        {
            StartTextInput(at.Line, at.CaretX, at.Kind);
        }
    }

    /// <summary>The system waits while this is called, so what listens hears of it with the events that came with it.</summary>
    void INativeStackHost.NativePressed(double x, double y, MouseButton button, PointerKind pointer)
    {
        if (NativePressed == null)
        {
            return;
        }

        var at = new Point((float)x * _toLogical, (float)y * _toLogical);
        (_nativePresses ??= new(2)).Add(new MouseDownEvent(at, button, SdlInput.Mods(SDL_GetModState()), Pointer: pointer));
        Platform.Post(_raisePresses ??= RaisePresses);
    }

    void RaisePresses()
    {
        while (_nativePresses is { Count: > 0 } presses)
        {
            var first = presses[0];
            presses.RemoveAt(0);
            if (!_closing)
            {
                NativePressed?.Invoke(first);
            }
        }
    }

    NativeItem? INativeStackHost.NativeUnder(double x, double y) => NativeAt?.Invoke(new Point((float)x * _toLogical, (float)y * _toLogical));

    /// <summary>
    /// Whether a frame has some of the system's views in it, or the last one had, and is shown in step with them. Readies
    /// the window's surface for it.
    /// </summary>
    bool HoldsNatives(Scene scene)
    {
        if (_natives == null)
        {
            if (scene.Natives.IsEmpty || _metalView == 0)
            {
                return false;
            }

            _natives = OperatingSystem.IsIOS()
                ? new NativeStack(this, Gpu, _metalView, 0)
                : new NativeStack(this, Gpu, ObjC.Send(_metalView, "superview"), _metalView);
        }

        StepPresenter.Follow(SDL_Metal_GetLayer(_metalView), StepPresenter.Works);
        StepPresenter.Begin(scene.LevelCount);
        return true;
    }

    /// <summary>Draws a frame into the window's surface and the layers over the system's views, and shows all of it at once.</summary>
    bool PresentNatives(Scene scene, Texture* texture, TextureView* view, out GpuFrameStats stats)
    {
        var natives = _natives!;
        var target = new SceneTarget { Texture = _copyable ? texture : null, View = view };
        if (!natives.Show(scene, _renderer, _surface, in target, _format, _pixelWidth, _pixelHeight, _density, out stats))
        {
            return false;
        }

        if (natives.IsEmpty)
        {
            natives.Dispose();
            _natives = null;
            StepPresenter.Follow(SDL_Metal_GetLayer(_metalView), false);
        }

        ResumeTextInput();

        return true;
    }
}
