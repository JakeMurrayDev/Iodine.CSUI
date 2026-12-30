using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

namespace Iodine.CSUI.Tests;

/// <summary>Frames shown in one Core Animation transaction, through a Metal layer of the system's that no window has.</summary>
public class StepPresenterTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    /// <summary>A frame the GPU gets to late, as on a busy machine, is presented without being counted, so not all of them need be.</summary>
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
        long presented = StepPresenter.Presented, before = 0;
        for (int i = 0; i < 40; i++)
        {
            if (i == 20)
            {
                before = GC.GetAllocatedBytesForCurrentThread();
            }

            var pool = ObjC.PoolPush();
            StepPresenter.Follow(layer, StepPresenter.Works);
            StepPresenter.Begin();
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
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        g.Api.SurfaceRelease(surface);
        ObjC.Release(layer);
        ObjC.Release(view);
        (placed, StepPresenter.Works).Should().Be((40, true));
        (StepPresenter.Presented - presented).Should().BeGreaterThan(0);
        allocated.Should().Be(0);
    }
}
