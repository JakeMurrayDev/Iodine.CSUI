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
    ITextInputClient? _clientWaits;
    bool _handsOver;
    List<MouseDownEvent>? _nativePresses;
    Action? _raisePresses;

    /// <summary>Gets the stack of the system's views, for checks.</summary>
    /// <value>The stack, or <see langword="null"/> while the window shows none.</value>
    internal NativeStack? Natives => _natives;

    bool IWindowHost.HasNativeGlass => NativeItem.HasGlass;

    bool IWindowHost.TakeKeyboard(bool toEdit)
    {
        if (_natives is not { HasKeyboard: true } natives)
        {
            return false;
        }

        _handsOver = toEdit;
        if (!toEdit)
        {
            natives.TakeKeyboard();
        }

        return true;
    }

    bool IWindowHost.HearNative(NativeItem item, bool heard, string? label)
    {
        if (!OperatingSystem.IsIOS() || Accessibility is not { } access || item.Shown is not { } shown)
        {
            return false;
        }

        access.Uppermost ??= at => Content?.NativeAt(ToLogical(at), touch: false);
        shown.Hear(heard ? access : null, label);
        return heard;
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
            Content?.KeyboardTaken();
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

    /// <summary>
    /// Whether what the window would edit has to wait, on a system whose own view edits text: one of the views it shows took
    /// the keyboard, and nobody gave the window's text the focus since, which hands the keyboard over.
    /// </summary>
    bool TextWaits(ITextInputClient? client)
    {
        bool theirs = _natives != null && _uiText is not { HasKeyboard: true } && NativesType;
        if (_handsOver && theirs && client == null)
        {
            _natives!.TakeKeyboard();
        }

        _clientWaits = theirs && !_handsOver ? client : null;
        _handsOver = false;
        return _clientWaits != null;
    }

    /// <summary>Takes text again for what had the focus when one of the system's views took the keyboard, once none has it.</summary>
    void ResumeTextInput()
    {
        if ((_textWaits == null && _clientWaits == null) || _closing || NativesType)
        {
            return;
        }

        if (_textWaits is { } at)
        {
            StartTextInput(at.Line, at.CaretX, at.Kind, at.Traits);
        }

        if (_clientWaits is { } client)
        {
            ((IWindowHost)this).EditText(client);
        }
    }

    /// <summary>The system waits while this is called, so what listens hears of it with the events that came with it.</summary>
    void INativeStackHost.NativePressed(double x, double y, MouseButton button, PointerKind pointer)
    {
        var at = ToLogical((float)x, (float)y);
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
                Platform.Used(this);
                Content?.NativePressed(first);
            }
        }
    }

    bool INativeStackHost.DrawsFrames => IsSeen && Platform.AppState != AppState.Background;

    NativeItem? INativeStackHost.NativeUnder(double x, double y) => Content?.NativeAt(ToLogical((float)x, (float)y), touch: OperatingSystem.IsIOS());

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
            _natives.Brighten(_bright);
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
