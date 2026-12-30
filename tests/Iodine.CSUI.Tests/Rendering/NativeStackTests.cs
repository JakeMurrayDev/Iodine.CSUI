using System.Runtime.InteropServices;

using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

namespace Iodine.CSUI.Tests;

/// <summary>The system's views as a scene places them, on a Mac, in a view no window has.</summary>
[Collection(StepPresenterTests.Frames)]
public sealed partial class NativeStackTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Bounds Whole = new(0, 0, 400, 400);

    /// <summary>A window that says what its stack asks it, and notes what it is told.</summary>
    sealed class Host : INativeStackHost
    {
        public readonly List<(double X, double Y, MouseButton Button, PointerKind Pointer)> Pressed = [];

        public NativeItem? NativeUnder(double x, double y) => null;

        public void NativePressed(double x, double y, MouseButton button, PointerKind pointer) => Pressed.Add((x, y, button, pointer));

        public bool DrawsFrames { get; set; } = true;
    }

    readonly Host _host = new();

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
        using (var stack = new NativeStack(_host, g, parent, 0))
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

    /// <summary>A Metal layer in place of a window's, and all a window does to show a frame with some of the system's views in it.</summary>
    sealed unsafe class Shows : IDisposable
    {
        readonly GpuContext _gpu;
        readonly nint _view, _layer;
        readonly Surface* _surface;
        TextureFormat _format;

        public Shows(GpuContext gpu)
        {
            _gpu = gpu;
            _view = AppleView.New("NSView", new AppleView.Rect(0, 0, 32, 32));
            _layer = AppleView.NewMetalLayer(_view, 32, 32, 2);
            var metal = new SurfaceDescriptorFromMetalLayer { Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromMetalLayer }, Layer = (void*)_layer };
            var from = new SurfaceDescriptor { NextInChain = &metal.Chain };
            _surface = gpu.Api.InstanceCreateSurface(gpu.Instance, &from);
            Configure(TextureFormat.Bgra8Unorm);
            Renderer = new SceneRenderer(gpu, _format, TextSystem.CreateDefault());
        }

        public SceneRenderer Renderer { get; }

        /// <summary>Has the window drawn in another format, as when it comes to show more colors, or no longer does.</summary>
        public void Configure(TextureFormat format)
        {
            _format = format;
            var cfg = new SurfaceConfiguration
            {
                Device = _gpu.Device,
                Format = format,
                Usage = TextureUsage.RenderAttachment,
                Width = 64,
                Height = 64,
                PresentMode = PresentMode.Fifo,
                AlphaMode = CompositeAlphaMode.Auto,
            };
            _gpu.Api.SurfaceConfigure(_surface, &cfg);
        }

        public bool Frame(NativeStack stack, Scene scene, int size)
        {
            var pool = ObjC.PoolPush();
            StepPresenter.Follow(_layer, StepPresenter.Works);
            StepPresenter.Begin(scene.LevelCount);
            SurfaceTexture got;
            _gpu.Api.SurfaceGetCurrentTexture(_surface, &got);
            if (got.Status != SurfaceGetCurrentTextureStatus.Success)
            {
                throw Xunit.Sdk.SkipException.ForSkip("The system gives no drawable now");
            }

            var target = new SceneTarget { View = _gpu.Api.TextureCreateView(got.Texture, null) };
            try
            {
                return stack.Show(scene, Renderer, _surface, in target, _format, size, size, 2, out _);
            }
            finally
            {
                _gpu.Api.TextureViewRelease(target.View);
                _gpu.Api.TextureRelease(got.Texture);
                ObjC.PoolPop(pool);
            }
        }

        public void Dispose()
        {
            Renderer.Dispose();
            _gpu.Api.SurfaceRelease(_surface);
            ObjC.Release(_layer);
            ObjC.Release(_view);
        }
    }

    /// <summary>A scene with something of its own drawn over each of some views.</summary>
    static void Covered(Scene scene, params ReadOnlySpan<NativeItem> items)
    {
        scene.Begin(new Size(400, 400));
        foreach (var item in items)
        {
            scene.InsertNative(item, new Bounds(10, 10, 100, 100), Whole, default, null);
            scene.InsertQuad(new QuadPrim { Bounds = new Bounds(20, 20, 40, 40), ContentMask = Whole, Background = Rgba.Hex(0xFF0000) });
        }

        scene.Finish();
    }

    /// <summary>The Metal layers over the views, those further back first.</summary>
    static List<nint> Layers(nint parent)
    {
        List<nint> found = [];
        nint views = ObjC.Send(ObjC.SendInt(ObjC.Send(parent, "subviews"), ObjC.Selector("objectAtIndex:"), 0), "subviews");
        for (nint i = 0; i < ObjC.GetInt(views, ObjC.Selector("count")); i++)
        {
            nint inside = ObjC.Send(ObjC.Send(ObjC.SendInt(views, ObjC.Selector("objectAtIndex:"), i), "layer"), "sublayers");
            for (nint k = 0; k < ObjC.GetInt(inside, ObjC.Selector("count")); k++)
            {
                nint layer = ObjC.SendInt(inside, ObjC.Selector("objectAtIndex:"), k);
                if (ObjC.Responds(layer, ObjC.Selector("nextDrawable")))
                {
                    found.Add(layer);
                }
            }
        }

        return found;
    }

    /// <summary>A window let go of its stack as it closed, and again as it was disposed, and the view that wasn't there any more was released.</summary>
    [Fact]
    public void Disposed_twice_it_lets_go_of_its_view_once() => Run((_, stack, parent) =>
    {
        nint root = ObjC.Send(ObjC.SendInt(ObjC.Send(parent, "subviews"), ObjC.Selector("objectAtIndex:"), 0), "retain");
        nint others = ObjC.GetInt(root, ObjC.Selector("retainCount"));
        stack.Dispose();
        nint left = ObjC.GetInt(root, ObjC.Selector("retainCount"));
        stack.Dispose();
        left.Should().BeLessThan(others);
        ObjC.GetInt(root, ObjC.Selector("retainCount")).Should().Be(left);
        ObjC.Release(root);
    });

    /// <summary>A layer has no view that keeps Core Animation from sliding it to a new size, over a quarter of a second.</summary>
    [Fact]
    public void What_lies_over_the_views_takes_the_windows_size_at_once_with_its_frame() => Run((scene, stack, parent) =>
    {
        using var shows = new Shows(gpu.Gpu!);
        using var item = Hosted();
        Covered(scene, item);
        shows.Frame(stack, scene, 400).Should().BeTrue();
        nint layer = Layers(parent).Should().ContainSingle().Which;
        ObjC.Send(ObjC.Class("CATransaction"), "flush");
        Width(layer).Should().Be(200);

        stack.Fit(300, 300, 2);
        Width(layer).Should().Be(200, "nothing is drawn for the new size yet");
        shows.Frame(stack, scene, 300).Should().BeTrue();
        Width(layer).Should().Be(150);
        ObjC.GetInt(ObjC.Send(layer, "animationKeys"), ObjC.Selector("count")).Should().Be(0);

        static double Width(nint layer) => ObjC.GetDouble(ObjC.Send(layer, ObjC.Selector("valueForKeyPath:"), ObjC.NSString("bounds.size.width")), ObjC.Selector("doubleValue"));
    });

    /// <summary>
    /// A layer that gave no drawable was still taken for one that had, and wgpu ends the process when it is told to present
    /// nothing: in the next frame, if that one had less over the views.
    /// </summary>
    [Fact]
    public void A_frame_that_gets_no_drawable_leaves_nothing_to_the_next() => Run((scene, stack, parent) =>
    {
        using var shows = new Shows(gpu.Gpu!);
        using NativeItem one = Hosted(), two = Hosted();
        Covered(scene, one, two);
        shows.Frame(stack, scene, 400).Should().BeTrue();
        var layers = Layers(parent);
        layers.Should().HaveCount(2);

        ObjC.Send(layers[1], ObjC.Selector("setDevice:"), 0);
        shows.Frame(stack, scene, 400).Should().BeFalse("a layer without a device has no drawable");

        Covered(scene, one);
        shows.Frame(stack, scene, 400).Should().BeTrue();
        stack.LayerCount.Should().Be(1);
        Covered(scene, one, two);
        shows.Frame(stack, scene, 400).Should().BeTrue();
    });

    /// <summary>A layer still had its drawable after a frame that failed, and wgpu ends the process when it is asked for another.</summary>
    [Fact]
    public void A_frame_that_fails_gives_its_drawables_back() => Run((scene, stack, _) =>
    {
        using NativeItem one = Hosted(), two = Hosted();
        Covered(scene, one, two);
        using (var gone = new Shows(gpu.Gpu!))
        {
            gone.Renderer.Dispose();
            var draw = () => gone.Frame(stack, scene, 400);
            draw.Should().Throw<ObjectDisposedException>();
        }

        using var shows = new Shows(gpu.Gpu!);
        shows.Frame(stack, scene, 400).Should().BeTrue();
        stack.LayerCount.Should().Be(2);
    });

    /// <summary>A press on a view went to it alone, so nothing that closes when something outside it is pressed heard of it.</summary>
    [Fact]
    public void A_pointer_that_goes_down_on_a_view_is_told_to_the_window_and_kept_from_nothing() => Run((_, _, parent) =>
    {
        nint root = ObjC.SendInt(ObjC.Send(parent, "subviews"), ObjC.Selector("objectAtIndex:"), 0);
        nint watch = ObjC.SendInt(ObjC.Send(root, "gestureRecognizers"), ObjC.Selector("objectAtIndex:"), 0);
        foreach (string holdsBack in (ReadOnlySpan<string>)["delaysPrimaryMouseButtonEvents", "delaysSecondaryMouseButtonEvents", "delaysOtherMouseButtonEvents"])
        {
            ObjC.GetBool(watch, ObjC.Selector(holdsBack)).Should().Be(0);
        }

        foreach (string down in (ReadOnlySpan<string>)["mouseDown:", "rightMouseDown:", "otherMouseDown:"])
        {
            ObjC.Send(watch, ObjC.Selector(down), 0);
        }

        _host.Pressed.Select(static p => (p.Button, p.Pointer)).Should().Equal(
            (MouseButton.Left, PointerKind.Mouse), (MouseButton.Right, PointerKind.Mouse), (MouseButton.Middle, PointerKind.Mouse));
    });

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

    /// <summary>
    /// A view went with the next frame of its window, which a window nobody sees doesn't draw: a video in one played on after
    /// its node was gone, until the person came back to the window.
    /// </summary>
    [Fact]
    public void A_view_whose_node_is_gone_goes_with_the_next_frame_or_at_once_if_there_is_none() => Run((scene, stack, _) =>
    {
        NativeItem first = Hosted(), second = Hosted(), third = Hosted();
        nint[] views = [first.View, second.View, third.View];
        Frame(scene, stack, () =>
        {
            foreach (var item in (ReadOnlySpan<NativeItem>)[first, second, third])
            {
                scene.InsertNative(item, new Bounds(10, 10, 100, 100), Whole, default, null);
            }
        });
        first.Dispose();
        first.View.Should().Be(views[0], "it goes with what is drawn around it");

        _host.DrawsFrames = false;
        stack.Rest();
        first.View.Should().Be(0, "the window is out of sight now");
        second.View.Should().Be(views[1], "its node is still there");
        second.Dispose();
        second.View.Should().Be(0);
        third.Shown.Should().NotBeNull();
        stack.IsEmpty.Should().BeFalse();
        third.Dispose();
        stack.IsEmpty.Should().BeTrue();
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

    const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    [LibraryImport(CoreGraphics)] private static unsafe partial nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bits, nuint row, nint space, uint info);

    [LibraryImport(CoreGraphics)] private static partial void CGContextScaleCTM(nint context, double x, double y);

    [LibraryImport(CoreGraphics)] private static partial void CGContextRelease(nint context);

    [LibraryImport(CoreGraphics)] private static partial nint CGColorGetConstantColor(nint name);

    [LibraryImport(CoreGraphics)] private static partial nint CGColorSpaceCreateDeviceRGB();

    [LibraryImport(CoreGraphics)] private static partial void CGColorSpaceRelease(nint space);

    /// <summary>What Core Animation draws of a layer at twice its size, in the pixels of the scene's whole view.</summary>
    static unsafe byte[] Drawn(nint layer)
    {
        const uint PremultipliedLast = 1;
        int side = (int)Whole.Width;
        var px = new byte[side * side * 4];
        fixed (byte* p = px)
        {
            nint space = CGColorSpaceCreateDeviceRGB(), context = CGBitmapContextCreate(p, (nuint)side, (nuint)side, 8, (nuint)side * 4, space, PremultipliedLast);
            CGContextScaleCTM(context, 2, 2);
            ObjC.Send(layer, ObjC.Selector("renderInContext:"), context);
            CGContextRelease(context);
            CGColorSpaceRelease(space);
        }

        return px;
    }

    /// <summary>
    /// How far in from the left a white box begins, on each row from the one its corner begins on, wherever it lies down the
    /// picture: Core Graphics counts rows from the bottom.
    /// </summary>
    static float[] Edge(byte[] px, int width, int height)
    {
        int side = (int)Whole.Width, top = 0;
        while (px[(top * side + width / 2) * 4] == 0)
        {
            top++;
        }

        var edge = new float[height / 2];
        for (int y = 0; y < edge.Length; y++)
        {
            int row = (top + y) * side;
            edge[y] = Enumerable.Range(0, width / 2).Sum(x => 1 - px[(row + x) * 4] / 255f);
        }

        edge[^1].Should().BeLessThan(0.05f, "the box is there, and its side is straight halfway down");
        return edge;
    }

    /// <summary>
    /// The scene's corners beside those Core Animation gives a view, which are the system's own: they are what a view the app
    /// hosts has, and what a person sees next to the rest of the window.
    /// </summary>
    [Theory]
    [InlineData(300, 300, 60, false, 0.002f)]
    [InlineData(300, 300, 60, true, 0.0045f)]
    [InlineData(300, 300, 110, true, 0.0045f)]
    [InlineData(300, 160, 60, true, 0.0045f)]
    [InlineData(300, 160, 80, true, 0.002f)]
    public void A_view_and_a_box_have_the_same_corners(int width, int height, float radius, bool continuous, float off) => Run((scene, stack, _) =>
    {
        var item = Hosted();
        var box = new Bounds(0, 0, width, height);
        Frame(scene, stack, () =>
        {
            scene.Curve = continuous ? CornerCurve.Continuous : CornerCurve.Circular;
            scene.InsertNative(item, box, Whole, Corners.All(radius));
        });
        nint layer = ObjC.Send(item.Shown!.Box, "layer");
        unsafe
        {
            nint white = *(nint*)NativeLibrary.GetExport(NativeLibrary.Load(CoreGraphics), "kCGColorWhite");
            ObjC.Send(layer, ObjC.Selector("setBackgroundColor:"), CGColorGetConstantColor(white));
        }

        var apples = Edge(Drawn(layer), width, height);

        Frame(scene, stack, () =>
        {
            scene.Curve = continuous ? CornerCurve.Continuous : CornerCurve.Circular;
            scene.InsertQuad(new QuadPrim { Bounds = box, ContentMask = Whole, Background = Rgba.White, CornerRadii = Corners.All(radius) });
        });
        using var target = new OffscreenTarget(gpu.Gpu!, (uint)Whole.Width, (uint)Whole.Height);
        using var renderer = new SceneRenderer(gpu.Gpu!, OffscreenTarget.Format, TextSystem.CreateDefault()) { ClearColor = Rgba.Black };
        Paint(renderer, target, scene);
        var ours = Edge(target.ReadPixels(), width, height);

        apples[(int)(radius / 4)].Should().BeGreaterThan(1, "Core Animation rounds the view");
        float worst = 0;
        for (int y = 1; y < ours.Length - 1; y++)
        {
            if (apples[y] <= y)
            {
                float slope = (apples[y - 1] - apples[y + 1]) / 2;
                worst = MathF.Max(worst, MathF.Abs(ours[y] - apples[y]) / MathF.Sqrt(1 + slope * slope));
            }
        }

        worst.Should().BeLessThan(off * radius);
        item.Dispose();
    });

    static unsafe void Paint(SceneRenderer renderer, OffscreenTarget target, Scene scene) =>
        renderer.Render(scene, target.Texture, target.View, wait: true).Errors.Should().Be(0);

    [Fact]
    public void What_is_drawn_over_a_view_has_the_colors_of_the_window() => Run((scene, stack, _) =>
    {
        var item = Hosted();
        scene.Begin(new Size(400, 400));
        scene.InsertNative(item, new Bounds(10, 10, 100, 100), Whole, default, null);
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(20, 20, 40, 40), ContentMask = Whole, Background = Rgba.P3(1, 0, 0) });
        scene.Finish();
        scene.LevelCount.Should().Be(2);
        using var shows = new Shows(gpu.Gpu!);
        foreach (var format in new[] { TextureFormat.Bgra8Unorm, SceneRenderer.WideFormat, TextureFormat.Bgra8Unorm })
        {
            bool wide = format == SceneRenderer.WideFormat;
            shows.Configure(format);
            shows.Renderer.Retarget(format, wide);
            stack.Brighten(wide);
            shows.Frame(stack, scene, 64).Should().BeTrue();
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
