using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    NativeStack? _natives;

    /// <summary>
    /// Gets or sets what says which of the system's views the pointer meets at a point of the window, in logical pixels:
    /// none where something of the window's own lies over them and takes the pointer.
    /// </summary>
    internal Func<Point, NativeItem?>? NativeAt { get; set; }

    /// <summary>Gets the stack of the system's views, for checks.</summary>
    /// <value>The stack, or <see langword="null"/> while the window shows none.</value>
    internal NativeStack? Natives => _natives;

    bool IWindowHost.HasNativeGlass => NativeItem.HasGlass;

    internal NativeItem? NativeUnder(double x, double y) => NativeAt?.Invoke(new Point((float)x * _toLogical, (float)y * _toLogical));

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
        StepPresenter.Begin();
        return true;
    }

    /// <summary>Draws a frame into the window's surface and the layers over the system's views, and shows all of it at once.</summary>
    bool PresentNatives(Scene scene, Texture* texture, TextureView* view, out GpuFrameStats stats)
    {
        var natives = _natives!;
        var targets = stackalloc SceneTarget[scene.LevelCount];
        targets[0] = new SceneTarget { Texture = _copyable ? texture : null, View = view };
        stats = default;
        var pool = ObjC.PoolPush();
        try
        {
            if (!natives.Acquire(scene, targets, _format, _pixelWidth, _pixelHeight, _density))
            {
                StepPresenter.Cancel();
                return false;
            }

            stats = _renderer.Render(scene, targets, scene.LevelCount, wait: false);
            natives.Present(scene, _surface);
        }
        finally { ObjC.PoolPop(pool); }

        if (natives.IsEmpty)
        {
            natives.Dispose();
            _natives = null;
            StepPresenter.Follow(SDL_Metal_GetLayer(_metalView), false);
        }

        return true;
    }
}
