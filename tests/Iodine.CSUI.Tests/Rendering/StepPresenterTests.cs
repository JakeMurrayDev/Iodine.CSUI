using System.Runtime.InteropServices;

using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using Silk.NET.WebGPU;

namespace Iodine.CSUI.Tests;

/// <summary>Frames shown in one Core Animation transaction, through a Metal layer of the system's that no window has.</summary>
[Collection(Frames)]
public class StepPresenterTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    /// <summary>The tests that show frames, one after another: there is one frame at a time in a process, on its main thread.</summary>
    internal const string Frames = "Frames in step";

    /// <summary>Metal layers with a drawable each to give, and a frame of them.</summary>
    static unsafe void Layers(int count, Action<nint[]> test)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("Metal layers are Apple's");
        }

        ObjC.LoadAppKit().Should().BeTrue();
        nint device = CreateDevice();
        if (device == 0)
        {
            throw Xunit.Sdk.SkipException.ForSkip("There is no Metal here");
        }

        var pool = ObjC.PoolPush();
        var layers = new nint[count];
        for (int i = 0; i < count; i++)
        {
            var view = AppleView.New("NSView", new AppleView.Rect(0, 0, 32, 32));
            layers[i] = AppleView.NewMetalLayer(view, 32, 32, 2);
            ObjC.Release(view);
            ObjC.Send(layers[i], ObjC.Selector("setDevice:"), device);
            StepPresenter.Follow(layers[i], true);
        }

        try { test(layers); }
        finally
        {
            StepPresenter.Cancel();
            foreach (nint layer in layers)
            {
                ObjC.Release(layer);
            }

            ObjC.PoolPop(pool);
            ObjC.Release(device);
        }
    }

    [DllImport("/System/Library/Frameworks/Metal.framework/Metal", EntryPoint = "MTLCreateSystemDefaultDevice")]
    static extern nint CreateDevice();

    static nint Drawable(nint layer) => ObjC.Send(layer, "nextDrawable");

    /// <summary>What the GPU's work being scheduled comes to, from another thread.</summary>
    static void Scheduled(nint drawable) => ObjC.Send(drawable, "present");

    /// <summary>A frame that wasn't waited for any longer was scheduled while the next one waited, which was then shown before its own work was.</summary>
    [Fact]
    public void A_late_drawable_of_the_frame_before_says_nothing_of_the_next() => Layers(1, static layers =>
    {
        var scene = new Scene();
        StepPresenter.Begin(1);
        nint late = Drawable(layers[0]);
        StepPresenter.Commit(static _ => { }, scene);
        StepPresenter.WaitMs.Should().BeGreaterThan(40, "it was never scheduled");

        StepPresenter.Begin(1);
        nint next = Drawable(layers[0]);
        next.Should().NotBe(late);
        Scheduled(late);
        long presented = StepPresenter.Presented;
        StepPresenter.Commit(static _ => { }, scene);
        StepPresenter.WaitMs.Should().BeGreaterThan(40, "only the one before it was scheduled");
        StepPresenter.Presented.Should().Be(presented);

        StepPresenter.Begin(1);
        nint last = Drawable(layers[0]);
        Scheduled(next);
        Scheduled(last);
        StepPresenter.Commit(static _ => { }, scene);
        StepPresenter.WaitMs.Should().BeLessThan(40);
        StepPresenter.Presented.Should().Be(presented + 1);
    });

    /// <summary>
    /// A frame scheduled after it was waited for, but before it was let go of, is late as well. It was taken for one the
    /// system presents another way, and the third in a row turned presenting in step off for good.
    /// </summary>
    [Fact]
    public void Frames_scheduled_as_they_are_shown_are_only_late() => Layers(1, static layers =>
    {
        var scene = new Scene();
        for (int i = 0; i < 4; i++)
        {
            StepPresenter.Begin(1);
            nint drawable = Drawable(layers[0]);
            StepPresenter.Commit(_ => Scheduled(drawable), scene);
            StepPresenter.WaitMs.Should().BeGreaterThan(40, "it was scheduled only as it was shown");
            StepPresenter.Works.Should().BeTrue("frame {0} was asked for after all", i + 1);
        }

        long presented = StepPresenter.Presented;
        StepPresenter.Begin(1);
        Scheduled(Drawable(layers[0]));
        StepPresenter.Commit(static _ => { }, scene);
        StepPresenter.Presented.Should().Be(presented + 1, "the next one is in step again");
    });

    /// <summary>A system that presents another way is never waited for again, as each frame would take as long.</summary>
    [Fact]
    public void Frames_never_scheduled_turn_it_off_until_one_is() => Layers(1, static layers =>
    {
        var scene = new Scene();
        StepPresenter.Begin(1);
        nint drawable = Drawable(layers[0]);
        Scheduled(drawable);
        StepPresenter.Commit(static _ => { }, scene);
        for (int i = 0; i < 3; i++)
        {
            StepPresenter.Works.Should().BeTrue();
            StepPresenter.Begin(1);
            drawable = Drawable(layers[0]);
            StepPresenter.Commit(static _ => { }, scene);
        }

        StepPresenter.Works.Should().BeFalse();
        StepPresenter.Begin(1);
        StepPresenter.Cancel();
        StepPresenter.Works.Should().BeFalse("none has been asked for");
        Scheduled(drawable);
        StepPresenter.Begin(1);
        StepPresenter.Works.Should().BeTrue("the last was only slow");
    });

    /// <summary>Only the first eight layers were shown in step. The others were neither waited for nor shown.</summary>
    [Fact]
    public void However_many_layers_there_are_they_are_all_in_step() => Layers(20, static layers =>
    {
        long presented = StepPresenter.Presented;
        StepPresenter.Begin(layers.Length);
        foreach (nint layer in layers)
        {
            Scheduled(Drawable(layer));
        }

        StepPresenter.Commit(static _ => { }, new Scene());
        StepPresenter.Presented.Should().Be(presented + layers.Length);
    });

    /// <summary>
    /// A frame the GPU gets to late, as on a busy machine, is presented without being counted, so not all of them need be.
    /// The last few may all be late, which the next to begin finds out: so the GPU is given time to get to them.
    /// </summary>
    [Fact]
    public unsafe void Frames_are_presented_in_their_transaction_and_allocate_nothing()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("Metal layers are Apple's");
        }

        if (gpu.Gpu is not { } g)
        {
            throw gpu.Missing();
        }

        ObjC.LoadAppKit().Should().BeTrue();
        var view = AppleView.New("NSView", new AppleView.Rect(0, 0, 32, 32));
        var layer = AppleView.NewMetalLayer(view, 32, 32, 2);
        var metal = new SurfaceDescriptorFromMetalLayer { Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromMetalLayer }, Layer = (void*)layer };
        var from = new SurfaceDescriptor { NextInChain = &metal.Chain };
        var surface = g.Api.InstanceCreateSurface(g.Instance, &from);
        var cfg = new SurfaceConfiguration
        {
            Device = g.Device,
            Format = TextureFormat.Bgra8Unorm,
            Usage = TextureUsage.RenderAttachment,
            Width = 64,
            Height = 64,
            PresentMode = PresentMode.Fifo,
            AlphaMode = CompositeAlphaMode.Auto,
        };
        g.Api.SurfaceConfigure(surface, &cfg);
        using var renderer = new SceneRenderer(g, TextureFormat.Bgra8Unorm, TextSystem.CreateDefault());
        var scene = new Scene();
        int placed = 0;
        Action<Scene> place = _ => placed++;
        int frames = 0;
        long presented = StepPresenter.Presented;
        long allocated = Allocation.Steady(_ =>
        {
            frames++;
            var pool = ObjC.PoolPush();
            StepPresenter.Follow(layer, StepPresenter.Works);
            StepPresenter.Begin(1);
            SurfaceTexture got;
            g.Api.SurfaceGetCurrentTexture(surface, &got);
            if (got.Status != SurfaceGetCurrentTextureStatus.Success)
            {
                throw Xunit.Sdk.SkipException.ForSkip("The system gives no drawable now");
            }

            var target = g.Api.TextureCreateView(got.Texture, null);
            scene.Begin(new Size(64, 64));
            scene.InsertQuad(new QuadPrim { Bounds = new Bounds(0, 0, 64, 64), ContentMask = new Bounds(0, 0, 64, 64), Background = Rgba.Hex(0xFF0000) });
            scene.Finish();
            var to = new SceneTarget { View = target };
            renderer.Render(scene, &to, 1, wait: false);
            g.Api.SurfacePresent(surface);
            StepPresenter.Commit(place, scene);
            g.Api.TextureViewRelease(target);
            g.Api.TextureRelease(got.Texture);
            ObjC.PoolPop(pool);
        }, warmUp: 20, steps: 20);
        SpinWait.SpinUntil(static () =>
        {
            StepPresenter.Begin(1);
            StepPresenter.Cancel();
            return StepPresenter.Works;
        }, TimeSpan.FromSeconds(5));
        g.Api.SurfaceRelease(surface);
        ObjC.Release(layer);
        ObjC.Release(view);
        (placed, StepPresenter.Works).Should().Be((frames, true));
        (StepPresenter.Presented - presented).Should().BeGreaterThan(0);
        allocated.Should().Be(0);
    }
}
