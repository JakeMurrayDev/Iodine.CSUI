using System.Runtime.InteropServices;

using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

namespace Iodine.CSUI.Tests;

/// <summary>The system's views as a scene places them, on a Mac, in a view no window has.</summary>
public sealed class NativeStackTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Bounds Whole = new(0, 0, 400, 400);

    void Run(Action<Scene, NativeStack, nint> test)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("NSView is the Mac's");
        }

        if (gpu.Gpu is not { } g)
        {
            throw gpu.Missing();
        }

        ObjC.LoadAppKit().Should().BeTrue();
        var pool = ObjC.PoolPush();
        nint parent = AppleView.New("NSView", new AppleView.Rect(0, 0, 200, 200));
        using (var stack = new NativeStack(null!, g, parent, 0))
        {
            stack.Fit(400, 400, 2);
            test(new Scene(), stack, parent);
        }

        ObjC.GetInt(ObjC.Send(parent, "subviews"), ObjC.Selector("count")).Should().Be(0, "a stack that is gone leaves nothing");
        ObjC.Release(parent);
        ObjC.PoolPop(pool);
    }

    static void Frame(Scene scene, NativeStack stack, Action paint)
    {
        scene.Begin(new Size(400, 400));
        paint();
        scene.Finish();
        stack.Place(scene);
    }

    static NativeItem Hosted()
    {
        nint view = AppleView.New("NSView", default);
        var item = NativeItem.Hosting(view);
        ObjC.Release(view);
        return item;
    }

    [Fact]
    public void A_view_is_shown_while_the_scene_has_it() => Run((scene, stack, _) =>
    {
        var item = Hosted();
        Frame(scene, stack, () => scene.InsertNative(item, new Bounds(10, 10, 100, 100), Whole, default, null));
        item.Shown.Should().NotBeNull();
        ObjC.Send(item.View, "superview").Should().Be(item.Shown!.Box);
        stack.IsEmpty.Should().BeFalse();

        Frame(scene, stack, static () => { });
        item.Shown.Should().BeNull();
        ObjC.Send(item.View, "superview").Should().Be(0);
        stack.IsEmpty.Should().BeTrue();
        item.Dispose();
    });

    /// <summary>The view that holds a group draws its pieces. Only they were told of a dark theme, and stayed light in it.</summary>
    [Fact]
    public void A_group_is_as_dark_as_its_pieces_and_changes_with_them() => Run((scene, stack, _) =>
    {
        if (!NativeItem.HasGlass)
        {
            throw Xunit.Sdk.SkipException.ForSkip("This macOS has no glass");
        }

        NativeItem holder = NativeItem.GlassGroup(20), piece = NativeItem.Glass();
        foreach (bool dark in (ReadOnlySpan<bool>)[false, true, false])
        {
            piece.Look = new NativeGlassLook(Clear: false, dark, default);
            Frame(scene, stack, () => scene.InsertNative(piece, new Bounds(10, 10, 100, 100), Whole, default, holder));
            IsDark(piece.Shown!.Box).Should().Be(dark);
            IsDark(holder.Shown!.Box).Should().Be(dark);
        }

        static bool IsDark(nint view) => Marshal.PtrToStringUTF8(ObjC.Send(ObjC.Send(ObjC.Send(view, "appearance"), "name"), "UTF8String"))!.Contains("Dark", StringComparison.Ordinal);
    });

    [Fact]
    public unsafe void What_is_drawn_over_a_view_has_the_colors_of_the_window() => Run((scene, stack, _) =>
    {
        var item = Hosted();
        scene.Begin(new Size(400, 400));
        scene.InsertNative(item, new Bounds(10, 10, 100, 100), Whole, default, null);
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(20, 20, 40, 40), ContentMask = Whole, Background = Rgba.P3(1, 0, 0) });
        scene.Finish();
        scene.LevelCount.Should().Be(2);
        var targets = stackalloc SceneTarget[2];
        foreach (var format in new[] { TextureFormat.Bgra8Unorm, SceneRenderer.WideFormat, TextureFormat.Bgra8Unorm })
        {
            bool wide = format == SceneRenderer.WideFormat;
            stack.Brighten(wide);
            stack.Acquire(scene, targets, format, 400, 400, 2).Should().BeTrue();
            stack.Release();
            DisplayColor.IsSrgb(stack.FirstLayer, extended: wide).Should().BeTrue();
            AppleScreen.IsExtended(stack.FirstLayer).Should().Be(wide);
            if (wide)
            {
                stack.Brighten(false);
                AppleScreen.IsExtended(stack.FirstLayer).Should().BeFalse("nothing brighter than white is left in the window");
            }
        }
    });
}
