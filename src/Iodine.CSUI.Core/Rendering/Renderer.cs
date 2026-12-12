using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Silk.NET.Core.Loader;
using Silk.NET.WebGPU;
using Silk.NET.WebGPU.Extensions.WGPU;

using WgpuBuffer = Silk.NET.WebGPU.Buffer;
using WgpuColor = Silk.NET.WebGPU.Color;

namespace Iodine.CSUI.Rendering;

/// <summary>WebGPU instance/adapter/device. On macOS wgpu drives Metal; Vulkan/D3D12 elsewhere.</summary>
public sealed unsafe class GpuContext : IDisposable
{
    public WebGPU Api { get; }
    public Wgpu Ext { get; }
    public Instance* Instance { get; }
    public Adapter* Adapter { get; private set; }
    public Device* Device { get; private set; }
    public Queue* Queue { get; private set; }
    public string AdapterName { get; private set; } = "";
    public string Backend { get; private set; } = "";
    /// <summary>What the adapter is: a discrete or integrated GPU, or a CPU (a software rasterizer such as WARP or lavapipe).</summary>
    public string AdapterType { get; private set; } = "";

    static GpuContext()
    {
        // A build that isn't published keeps each platform's native library under runtimes/<rid>/native. Silk.NET
        // finds it there through the dependency context, which fails on some systems (Linux runners among them):
        // look there directly too. A published app has the library beside it, which Silk.NET looks at first.
        if (PathResolver.Default is DefaultPathResolver d)
        {
            d.Resolvers.Add(static name => RuntimesFolder(name));
        }
    }

    static IEnumerable<string> RuntimesFolder(string name)
    {
        string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        yield return Path.Combine(AppContext.BaseDirectory, "runtimes", $"{os}-{arch}", "native", Path.GetFileName(name));
    }

    public GpuContext()
    {
        Api = WebGPU.GetApi();
        Ext = new Wgpu(Api.Context);
        var desc = new InstanceDescriptor();
        Instance = Api.CreateInstance(&desc);
    }

    /// <summary>Create a context for offscreen rendering.</summary>
    public static GpuContext CreateHeadless()
    {
        var g = new GpuContext();
        g.Initialize(null);
        return g;
    }

    public void Initialize(Surface* compatibleSurface)
    {
        Adapter* adapter = null;
        var opts = new RequestAdapterOptions { CompatibleSurface = compatibleSurface, PowerPreference = PowerPreference.HighPerformance };
        Api.InstanceRequestAdapter(Instance, &opts, new PfnRequestAdapterCallback((s, a, m, _) =>
        {
            if (s != RequestAdapterStatus.Success)
            {
                throw new InvalidOperationException("Iodine: No WebGPU adapter: " + Marshal.PtrToStringAnsi((nint)m));
            }

            adapter = a;
        }), null);
        Adapter = adapter;

        AdapterProperties props = default;
        Api.AdapterGetProperties(adapter, &props);
        AdapterName = Marshal.PtrToStringAnsi((nint)props.Name) ?? "?";
        Backend = props.BackendType.ToString();
        AdapterType = props.AdapterType.ToString();

        Device* device = null;
        var dd = new DeviceDescriptor();
        Api.AdapterRequestDevice(adapter, &dd, new PfnRequestDeviceCallback((s, d, m, _) =>
        {
            if (s != RequestDeviceStatus.Success)
            {
                throw new InvalidOperationException("Iodine: No WebGPU device: " + Marshal.PtrToStringAnsi((nint)m));
            }

            device = d;
        }), null);
        Device = device;
        Api.DeviceSetUncapturedErrorCallback(device, new PfnErrorCallback((type, msg, _) =>
            Console.Error.WriteLine($"[wgpu] {type}: {Marshal.PtrToStringAnsi((nint)msg)}")), null);
        Queue = Api.DeviceGetQueue(device);
    }

    /// <summary>Block until all submitted GPU work has completed.</summary>
    public void WaitIdle() => Ext.DevicePoll(Device, true, null);

    public void Dispose()
    {
        if (Device != null)
        {
            Api.DeviceRelease(Device);
        }

        if (Adapter != null)
        {
            Api.AdapterRelease(Adapter);
        }

        Api.InstanceRelease(Instance);
    }
}

/// <summary>Timing of the GPU part of a frame.</summary>
public record struct GpuFrameStats
{
    /// <summary>CPU time to upload instance data, encode and submit.</summary>
    public double EncodeMs;
    /// <summary>Time from submit until the GPU reported completion (only when waited).</summary>
    public double GpuWaitMs;
    public int DrawCalls;
    /// <summary>Primitive bytes written to the GPU this frame: everything after a repaint, only edits otherwise.</summary>
    public long UploadedBytes;
}

/// <summary>
/// Draws a <see cref="Scene"/> into a texture view: uploads the primitive arrays and the layer, clip and
/// gradient tables to storage buffers when the scene changed, then issues one instanced draw per batch (an
/// image batch splits where its page changes).
/// </summary>
public sealed unsafe class SceneRenderer : IDisposable
{
    readonly GpuContext _gpu;
    readonly WebGPU _api;
    readonly GlyphAtlas _atlas, _colorAtlas;
    readonly ImagePages _images;
    readonly RenderPipeline* _quadPipe, _shadowPipe, _spritePipe, _colorSpritePipe, _imagePipe;
    // Subpixel text: the glyph pipeline once for each colour channel, each writing only that channel (null
    // without a subpixel atlas).
    readonly RenderPipeline* _spriteRed, _spriteGreen, _spriteBlue;
    readonly bool _subpixel;
    readonly BindGroupLayout* _bgl, _imageBgl;
    readonly Texture* _atlasTex, _colorAtlasTex;
    readonly TextureView* _atlasView, _colorAtlasView;
    readonly Sampler* _sampler;
    readonly WgpuBuffer* _globals;
    // Glyph and path sprites, colour sprites and images share one buffer, in that order: WebGPU promises only
    // 8 storage buffers to a shader stage, and they are one struct.
    GrowBuffer _quads, _shadows, _sprites, _layers, _clips, _gradients, _stops;
    BindGroup* _bindGroup;

    // Image pages this renderer has a texture for, and an empty one bound when no image is drawn.
    sealed class PageTexture
    {
        public Texture* Texture;
        public TextureView* View;
        public BindGroup* BindGroup;
        public int Generation, Uploaded;
        // A texture of several layers (an animated image's frames): a view and bind group for each, drawn as
        // the page's current layer says.
        public ImagePages.Page? Source;
        public nint[]? LayerViews, LayerGroups;

        public BindGroup* Group => LayerGroups is { } g ? (BindGroup*)g[Source!.Layer] : BindGroup;
    }
    readonly Dictionary<int, PageTexture> _pages = new();
    readonly List<int> _gone = new();
    int _pagesVersion = -1;
    readonly PageTexture _noImage;

    public TextureFormat Format { get; }
    public Rgba ClearColor = Rgba.Hex(0x16181D);

    public SceneRenderer(GpuContext gpu, TextureFormat format, TextSystem text)
    {
        _gpu = gpu;
        _api = gpu.Api;
        _atlas = text.Atlas;
        _colorAtlas = text.ColorAtlas;
        _images = text.Images;
        var atlas = _atlas;
        Format = format;
        var device = gpu.Device;

        // Shader module
        _subpixel = atlas.BytesPerPixel == 4;
        var source = _subpixel ? Shaders.Source.Replace("const SUBPIXEL_ATLAS: bool = false;", "const SUBPIXEL_ATLAS: bool = true;") : Shaders.Source;
        var code = Marshal.StringToHGlobalAnsi(source);
        var wgsl = new ShaderModuleWGSLDescriptor { Chain = new ChainedStruct { SType = SType.ShaderModuleWgslDescriptor }, Code = (byte*)code };
        var smd = new ShaderModuleDescriptor { NextInChain = (ChainedStruct*)&wgsl };
        var module = _api.DeviceCreateShaderModule(device, &smd);
        Marshal.FreeHGlobal(code);

        // Bind group layout: globals, quads, shadows, sprites (every kind, in one buffer), atlas texture, sampler,
        // gradient stops, colour atlas, then the layer, clip and gradient tables. Group 1 is the image page an
        // image batch samples.
        var vf = ShaderStage.Vertex | ShaderStage.Fragment;
        var entries = stackalloc BindGroupLayoutEntry[11];
        entries[0] = new BindGroupLayoutEntry { Binding = 0, Visibility = vf, Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform } };
        for (uint i = 1; i <= 3; i++)
        {
            entries[i] = new BindGroupLayoutEntry { Binding = i, Visibility = vf, Buffer = new BufferBindingLayout { Type = BufferBindingType.ReadOnlyStorage } };
        }

        entries[4] = new BindGroupLayoutEntry { Binding = 4, Visibility = ShaderStage.Fragment, Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
        entries[5] = new BindGroupLayoutEntry { Binding = 5, Visibility = ShaderStage.Fragment, Sampler = new SamplerBindingLayout { Type = SamplerBindingType.Filtering } };
        entries[6] = new BindGroupLayoutEntry { Binding = 6, Visibility = vf, Buffer = new BufferBindingLayout { Type = BufferBindingType.ReadOnlyStorage } };
        entries[7] = new BindGroupLayoutEntry { Binding = 7, Visibility = vf, Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
        entries[4].Visibility = vf;   // vertex shaders read atlas sizes
        for (uint i = 8; i <= 10; i++)
        {
            entries[i] = new BindGroupLayoutEntry { Binding = i, Visibility = vf, Buffer = new BufferBindingLayout { Type = BufferBindingType.ReadOnlyStorage } };
        }

        var bgld = new BindGroupLayoutDescriptor { EntryCount = 11, Entries = entries };
        _bgl = _api.DeviceCreateBindGroupLayout(device, &bgld);
        var imageEntry = new BindGroupLayoutEntry { Binding = 0, Visibility = vf, Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
        var ibgld = new BindGroupLayoutDescriptor { EntryCount = 1, Entries = &imageEntry };
        _imageBgl = _api.DeviceCreateBindGroupLayout(device, &ibgld);
        var bgls = stackalloc BindGroupLayout*[2] { _bgl, _imageBgl };
        var pld = new PipelineLayoutDescriptor { BindGroupLayoutCount = 2, BindGroupLayouts = bgls };
        var layout = _api.DeviceCreatePipelineLayout(device, &pld);

        _quadPipe = CreatePipeline(device, module, layout, "vs_quad", "fs_quad");
        _shadowPipe = CreatePipeline(device, module, layout, "vs_shadow", "fs_shadow");
        _spritePipe = CreatePipeline(device, module, layout, "vs_sprite", "fs_sprite");
        _colorSpritePipe = CreatePipeline(device, module, layout, "vs_color_sprite", "fs_color_sprite");
        _imagePipe = CreatePipeline(device, module, layout, "vs_image", "fs_image");
        if (_subpixel)
        {
            _spriteRed = CreatePipeline(device, module, layout, "vs_sprite", "fs_sprite_r", ColorWriteMask.Red);
            _spriteGreen = CreatePipeline(device, module, layout, "vs_sprite", "fs_sprite_g", ColorWriteMask.Green);
            _spriteBlue = CreatePipeline(device, module, layout, "vs_sprite", "fs_sprite_b", ColorWriteMask.Blue | ColorWriteMask.Alpha);
        }

        // Atlas
        var td = new TextureDescriptor
        {
            Usage = TextureUsage.TextureBinding | TextureUsage.CopyDst,
            Dimension = TextureDimension.Dimension2D,
            Size = new Extent3D((uint)atlas.Size, (uint)atlas.Size, 1),
            Format = _subpixel ? TextureFormat.Rgba8Unorm : TextureFormat.R8Unorm,
            MipLevelCount = 1,
            SampleCount = 1,
        };
        _atlasTex = _api.DeviceCreateTexture(device, &td);
        _atlasView = _api.TextureCreateView(_atlasTex, null);
        td.Size = new Extent3D((uint)_colorAtlas.Size, (uint)_colorAtlas.Size, 1);
        td.Format = TextureFormat.Rgba8Unorm;
        _colorAtlasTex = _api.DeviceCreateTexture(device, &td);
        _colorAtlasView = _api.TextureCreateView(_colorAtlasTex, null);
        var sd = new SamplerDescriptor
        {
            AddressModeU = AddressMode.ClampToEdge,
            AddressModeV = AddressMode.ClampToEdge,
            AddressModeW = AddressMode.ClampToEdge,
            MagFilter = FilterMode.Linear,
            MinFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Linear,
            LodMaxClamp = 32,
            MaxAnisotropy = 1,
        };
        _sampler = _api.DeviceCreateSampler(device, &sd);

        var gd = new BufferDescriptor { Size = 16, Usage = BufferUsage.Uniform | BufferUsage.CopyDst };
        _globals = _api.DeviceCreateBuffer(device, &gd);
        _quads = new GrowBuffer(_api, device, 1024 * (ulong)sizeof(QuadPrim));
        _shadows = new GrowBuffer(_api, device, 64 * (ulong)sizeof(ShadowPrim));
        _sprites = new GrowBuffer(_api, device, 8192 * (ulong)sizeof(SpritePrim));
        _layers = new GrowBuffer(_api, device, 64 * (ulong)sizeof(LayerPrim));
        _clips = new GrowBuffer(_api, device, 16 * (ulong)sizeof(ClipPrim));
        _gradients = new GrowBuffer(_api, device, 16 * (ulong)sizeof(GradientPrim));
        _stops = new GrowBuffer(_api, device, 64 * (ulong)sizeof(GradientStop));
        RebuildBindGroup();
        _noImage = CreatePageTexture(1, 1, 1, 1);
        var clear = stackalloc byte[4];
        WriteTexels(_noImage.Texture, 0, 0, 0, 1, 1, clear, 4);
    }

    PageTexture CreatePageTexture(int w, int h, int levels, int layers)
    {
        var td = new TextureDescriptor
        {
            Usage = TextureUsage.TextureBinding | TextureUsage.CopyDst,
            Dimension = TextureDimension.Dimension2D,
            Size = new Extent3D((uint)w, (uint)h, (uint)layers),
            Format = TextureFormat.Rgba8Unorm,
            MipLevelCount = (uint)levels,
            SampleCount = 1,
        };
        var t = new PageTexture { Texture = _api.DeviceCreateTexture(_gpu.Device, &td) };
        if (layers == 1)
        {
            t.View = _api.TextureCreateView(t.Texture, null);
            t.BindGroup = ImageGroup(t.View);
            return t;
        }
        // Each layer viewed as a texture of its own, so the image shader is the same for every page.
        t.LayerViews = new nint[layers];
        t.LayerGroups = new nint[layers];
        for (int i = 0; i < layers; i++)
        {
            var vd = new TextureViewDescriptor
            {
                Format = TextureFormat.Rgba8Unorm,
                Dimension = TextureViewDimension.Dimension2D,
                BaseMipLevel = 0,
                MipLevelCount = (uint)levels,
                BaseArrayLayer = (uint)i,
                ArrayLayerCount = 1,
                Aspect = TextureAspect.All,
            };
            var view = _api.TextureCreateView(t.Texture, &vd);
            t.LayerViews[i] = (nint)view;
            t.LayerGroups[i] = (nint)ImageGroup(view);
        }
        t.View = (TextureView*)t.LayerViews[0];
        t.BindGroup = (BindGroup*)t.LayerGroups[0];
        return t;
    }

    BindGroup* ImageGroup(TextureView* view)
    {
        var e = new BindGroupEntry { Binding = 0, TextureView = view };
        var d = new BindGroupDescriptor { Layout = _imageBgl, EntryCount = 1, Entries = &e };
        return _api.DeviceCreateBindGroup(_gpu.Device, &d);
    }

    void ReleasePageTexture(PageTexture t)
    {
        if (t.LayerGroups is { } groups)
        {
            for (int i = 0; i < groups.Length; i++)
            {
                _api.BindGroupRelease((BindGroup*)groups[i]);
                _api.TextureViewRelease((TextureView*)t.LayerViews![i]);
            }
        }
        else
        {
            _api.BindGroupRelease(t.BindGroup);
            _api.TextureViewRelease(t.View);
        }
        _api.TextureDestroy(t.Texture);
        _api.TextureRelease(t.Texture);
    }

    void WriteTexels(Texture* texture, int level, int x, int y, int w, int h, byte* px, int length, int layer = 0)
    {
        var dst = new ImageCopyTexture { Texture = texture, MipLevel = (uint)level, Origin = new Origin3D((uint)x, (uint)y, (uint)layer), Aspect = TextureAspect.All };
        var layout = new TextureDataLayout { BytesPerRow = (uint)(w * 4), RowsPerImage = (uint)h };
        var size = new Extent3D((uint)w, (uint)h, 1);
        _api.QueueWriteTexture(_gpu.Queue, &dst, px, (nuint)length, &layout, &size);
    }

    /// <summary>Bring this renderer's page textures in step with the image pages: new pages, emptied ones, new texels.</summary>
    void UploadImages()
    {
        if (_images.Version != _pagesVersion)
        {
            _gone.Clear();
            foreach (var id in _pages.Keys)
            {
                if (!_images.HasPage(id))
                {
                    _gone.Add(id);
                }
            }

            foreach (var id in _gone)
            {
                ReleasePageTexture(_pages[id]);
                _pages.Remove(id);
            }
            _pagesVersion = _images.Version;
        }
        for (int i = 0; i < _images.PageCount; i++)
        {
            var page = _images.PageAt(i);
            int id = page.Id;
            if (!_pages.TryGetValue(id, out var t))
            {
                t = CreatePageTexture(page.Width, page.Height, page.Levels, page.Layers);
                t.Generation = page.Generation;
                t.Source = page;
                _pages.Add(id, t);
            }
            if (t.Generation != page.Generation) { t.Generation = page.Generation; t.Uploaded = 0; }
            var uploads = page.Uploads;
            for (; t.Uploaded < uploads.Count; t.Uploaded++)
            {
                var (level, layer, x, y, w, h, px) = uploads[t.Uploaded];
                fixed (byte* p = px)
                {
                    WriteTexels(t.Texture, level, x, y, w, h, p, w * h * 4, layer);
                }
            }
        }
    }

    RenderPipeline* CreatePipeline(Device* device, ShaderModule* module, PipelineLayout* layout, string vs, string fs, ColorWriteMask writes = ColorWriteMask.All)
    {
        var vsName = Marshal.StringToHGlobalAnsi(vs);
        var fsName = Marshal.StringToHGlobalAnsi(fs);
        var blend = new BlendState
        {
            Color = new BlendComponent { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha, Operation = BlendOperation.Add },
            Alpha = new BlendComponent { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha, Operation = BlendOperation.Add },
        };
        var target = new ColorTargetState { Format = Format, Blend = &blend, WriteMask = writes };
        var frag = new FragmentState { Module = module, EntryPoint = (byte*)fsName, TargetCount = 1, Targets = &target };
        var desc = new RenderPipelineDescriptor
        {
            Layout = layout,
            Vertex = new VertexState { Module = module, EntryPoint = (byte*)vsName },
            Primitive = new PrimitiveState { Topology = PrimitiveTopology.TriangleStrip, CullMode = CullMode.None, FrontFace = FrontFace.Ccw },
            Multisample = new MultisampleState { Count = 1, Mask = ~0u },
            Fragment = &frag,
        };
        var p = _api.DeviceCreateRenderPipeline(device, &desc);
        Marshal.FreeHGlobal(vsName);
        Marshal.FreeHGlobal(fsName);
        return p;
    }

    void RebuildBindGroup()
    {
        if (_bindGroup != null)
        {
            _api.BindGroupRelease(_bindGroup);
        }

        var e = stackalloc BindGroupEntry[11];
        e[0] = new BindGroupEntry { Binding = 0, Buffer = _globals, Size = 16 };
        e[1] = new BindGroupEntry { Binding = 1, Buffer = _quads.Buffer, Size = _quads.Size };
        e[2] = new BindGroupEntry { Binding = 2, Buffer = _shadows.Buffer, Size = _shadows.Size };
        e[3] = new BindGroupEntry { Binding = 3, Buffer = _sprites.Buffer, Size = _sprites.Size };
        e[4] = new BindGroupEntry { Binding = 4, TextureView = _atlasView };
        e[5] = new BindGroupEntry { Binding = 5, Sampler = _sampler };
        e[6] = new BindGroupEntry { Binding = 6, Buffer = _stops.Buffer, Size = _stops.Size };
        e[7] = new BindGroupEntry { Binding = 7, TextureView = _colorAtlasView };
        e[8] = new BindGroupEntry { Binding = 8, Buffer = _layers.Buffer, Size = _layers.Size };
        e[9] = new BindGroupEntry { Binding = 9, Buffer = _clips.Buffer, Size = _clips.Size };
        e[10] = new BindGroupEntry { Binding = 10, Buffer = _gradients.Buffer, Size = _gradients.Size };
        var d = new BindGroupDescriptor { Layout = _bgl, EntryCount = 11, Entries = e };
        _bindGroup = _api.DeviceCreateBindGroup(_gpu.Device, &d);
    }

    int _uploadedTiles, _uploadedColorTiles;
    int _atlasGeneration, _colorAtlasGeneration;

    // Which scene contents the primitive buffers hold, so an edited scene uploads only its edits.
    int _heldScene, _heldVersion = -1;

    void UploadAtlas()
    {
        Upload(_atlas, _atlasTex, ref _uploadedTiles, ref _atlasGeneration);
        Upload(_colorAtlas, _colorAtlasTex, ref _uploadedColorTiles, ref _colorAtlasGeneration);
    }

    void Upload(GlyphAtlas atlas, Texture* texture, ref int uploaded, ref int generation)
    {
        if (generation != atlas.Generation)
        {
            // The atlas was emptied: clear the texture (so new tiles sit among zeros, as in a fresh atlas) and
            // upload this generation's tiles from the first. Rare, so the zeros are a one-off array.
            generation = atlas.Generation;
            uploaded = 0;
            var zeros = new byte[atlas.Size * atlas.Size * atlas.BytesPerPixel];
            var whole = new ImageCopyTexture { Texture = texture, Aspect = TextureAspect.All };
            var wholeLayout = new TextureDataLayout { BytesPerRow = (uint)(atlas.Size * atlas.BytesPerPixel), RowsPerImage = (uint)atlas.Size };
            var wholeSize = new Extent3D((uint)atlas.Size, (uint)atlas.Size, 1);
            fixed (byte* p = zeros)
            {
                _api.QueueWriteTexture(_gpu.Queue, &whole, p, (nuint)zeros.Length, &wholeLayout, &wholeSize);
            }
        }
        for (int count = atlas.RasterizedCount; uploaded < count; uploaded++)
        {
            var (x, y, w, h) = atlas.RasterizedTile(uploaded, out var px);
            var dst = new ImageCopyTexture { Texture = texture, Origin = new Origin3D((uint)x, (uint)y, 0), Aspect = TextureAspect.All };
            var layout = new TextureDataLayout { BytesPerRow = (uint)(w * atlas.BytesPerPixel), RowsPerImage = (uint)h };
            var size = new Extent3D((uint)w, (uint)h, 1);
            fixed (byte* p = px)
            {
                _api.QueueWriteTexture(_gpu.Queue, &dst, p, (nuint)px.Length, &layout, &size);
            }
        }
    }

    /// <summary>Render the scene into <paramref name="target"/>. If <paramref name="wait"/>, block until the GPU finishes.</summary>
    public GpuFrameStats Render(Scene scene, TextureView* target, bool wait)
    {
        var stats = new GpuFrameStats();
        long t0 = Stopwatch.GetTimestamp();
        UploadAtlas();
        UploadImages();

        bool grew = _quads.Ensure((ulong)(scene.QuadCount * sizeof(QuadPrim)))
                  | _shadows.Ensure((ulong)(scene.ShadowCount * sizeof(ShadowPrim)))
                  | _sprites.Ensure((ulong)((scene.SpriteCount + scene.ColorSpriteCount + scene.ImageCount) * sizeof(SpritePrim)))
                  | _layers.Ensure((ulong)(scene.LayerCount * sizeof(LayerPrim)))
                  | _clips.Ensure((ulong)(scene.ClipCount * sizeof(ClipPrim)))
                  | _gradients.Ensure((ulong)(scene.GradientCount * sizeof(GradientPrim)))
                  | _stops.Ensure((ulong)(scene.GradientStopCount * sizeof(GradientStop)));
        if (grew)
        {
            RebuildBindGroup();
        }

        var vp = scene.ViewportDevice;
        var globals = stackalloc float[4] { vp.Width, vp.Height, 0, 0 };
        _api.QueueWriteBuffer(_gpu.Queue, _globals, 0, globals, 16);
        if (grew || scene.Id != _heldScene || scene.Version != _heldVersion)
        {
            if (scene.QuadCount > 0)
            {
                fixed (QuadPrim* p = scene.SortedQuads)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _quads.Buffer, 0, p, (nuint)(scene.QuadCount * sizeof(QuadPrim)));
                }
            }

            if (scene.ShadowCount > 0)
            {
                fixed (ShadowPrim* p = scene.SortedShadows)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _shadows.Buffer, 0, p, (nuint)(scene.ShadowCount * sizeof(ShadowPrim)));
                }
            }

            if (scene.SpriteCount > 0)
            {
                fixed (SpritePrim* p = scene.SortedSprites)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _sprites.Buffer, 0, p, (nuint)(scene.SpriteCount * sizeof(SpritePrim)));
                }
            }

            if (scene.ColorSpriteCount > 0)
            {
                fixed (SpritePrim* p = scene.SortedColorSprites)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _sprites.Buffer, (ulong)(scene.SpriteCount * sizeof(SpritePrim)), p, (nuint)(scene.ColorSpriteCount * sizeof(SpritePrim)));
                }
            }

            if (scene.ImageCount > 0)
            {
                fixed (SpritePrim* p = scene.SortedImages)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _sprites.Buffer, (ulong)((scene.SpriteCount + scene.ColorSpriteCount) * sizeof(SpritePrim)), p, (nuint)(scene.ImageCount * sizeof(SpritePrim)));
                }
            }

            fixed (LayerPrim* p = scene.Layers)
            {
                _api.QueueWriteBuffer(_gpu.Queue, _layers.Buffer, 0, p, (nuint)(scene.LayerCount * sizeof(LayerPrim)));
            }

            fixed (ClipPrim* p = scene.Clips)
            {
                _api.QueueWriteBuffer(_gpu.Queue, _clips.Buffer, 0, p, (nuint)(scene.ClipCount * sizeof(ClipPrim)));
            }

            fixed (GradientPrim* p = scene.Gradients)
            {
                _api.QueueWriteBuffer(_gpu.Queue, _gradients.Buffer, 0, p, (nuint)(scene.GradientCount * sizeof(GradientPrim)));
            }

            if (scene.GradientStopCount > 0)
            {
                fixed (GradientStop* p = scene.GradientStops)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _stops.Buffer, 0, p, (nuint)(scene.GradientStopCount * sizeof(GradientStop)));
                }
            }

            _heldScene = scene.Id;
            _heldVersion = scene.Version;
            stats.UploadedBytes = (long)scene.QuadCount * sizeof(QuadPrim) + (long)scene.ShadowCount * sizeof(ShadowPrim)
                + (long)(scene.SpriteCount + scene.ColorSpriteCount + scene.ImageCount) * sizeof(SpritePrim)
                + (long)scene.LayerCount * sizeof(LayerPrim) + (long)scene.ClipCount * sizeof(ClipPrim)
                + (long)scene.GradientCount * sizeof(GradientPrim) + (long)scene.GradientStopCount * sizeof(GradientStop);
        }
        else
        {
            if (scene.TryGetEditedQuads(out int start, out int count))
            {
                fixed (QuadPrim* p = scene.SortedQuads)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _quads.Buffer, (ulong)(start * sizeof(QuadPrim)), p + start, (nuint)(count * sizeof(QuadPrim)));
                }

                stats.UploadedBytes = (long)count * sizeof(QuadPrim);
            }
            if (scene.TryGetEditedSprites(out int sStart, out int sCount))
            {
                fixed (SpritePrim* p = scene.SortedSprites)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _sprites.Buffer, (ulong)(sStart * sizeof(SpritePrim)), p + sStart, (nuint)(sCount * sizeof(SpritePrim)));
                }

                stats.UploadedBytes += (long)sCount * sizeof(SpritePrim);
            }
            if (scene.LayersEdited)
            {
                fixed (LayerPrim* p = scene.Layers)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _layers.Buffer, 0, p, (nuint)(scene.LayerCount * sizeof(LayerPrim)));
                }

                stats.UploadedBytes += (long)scene.LayerCount * sizeof(LayerPrim);
            }
            if (scene.ClipsEdited)
            {
                fixed (ClipPrim* p = scene.Clips)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _clips.Buffer, 0, p, (nuint)(scene.ClipCount * sizeof(ClipPrim)));
                }

                stats.UploadedBytes += (long)scene.ClipCount * sizeof(ClipPrim);
            }
        }
        scene.ClearEdits();

        var enc = _api.DeviceCreateCommandEncoder(_gpu.Device, null);
        var c = ClearColor;
        var ca = new RenderPassColorAttachment { View = target, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = new WgpuColor(c.R, c.G, c.B, c.A) };
        var rp = new RenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &ca };
        var pass = _api.CommandEncoderBeginRenderPass(enc, &rp);
        _api.RenderPassEncoderSetBindGroup(pass, 0, _bindGroup, 0, null);
        _api.RenderPassEncoderSetBindGroup(pass, 1, _noImage.BindGroup, 0, null);
        PrimitiveKind? current = null;
        var images = scene.SortedImages;
        BindGroup* boundGroup = null;
        // Where each kind starts in the shared sprite buffer.
        uint colorBase = (uint)scene.SpriteCount, imageBase = (uint)(scene.SpriteCount + scene.ColorSpriteCount);
        // Subpixel text needs an opaque target: a transparent one's single alpha cannot hold three coverages.
        bool subpixel = _subpixel && ClearColor.A >= 1;
        foreach (var b in scene.Batches)
        {
            if (subpixel && b.Kind == PrimitiveKind.Sprite)
            {
                _api.RenderPassEncoderSetPipeline(pass, _spriteRed);
                _api.RenderPassEncoderDraw(pass, 4, (uint)b.Count, 0, (uint)b.Start);
                _api.RenderPassEncoderSetPipeline(pass, _spriteGreen);
                _api.RenderPassEncoderDraw(pass, 4, (uint)b.Count, 0, (uint)b.Start);
                _api.RenderPassEncoderSetPipeline(pass, _spriteBlue);
                _api.RenderPassEncoderDraw(pass, 4, (uint)b.Count, 0, (uint)b.Start);
                stats.DrawCalls += 3;
                current = null;
                continue;
            }
            if (b.Kind != current)
            {
                _api.RenderPassEncoderSetPipeline(pass, b.Kind switch
                {
                    PrimitiveKind.Quad => _quadPipe,
                    PrimitiveKind.Shadow => _shadowPipe,
                    PrimitiveKind.ColorSprite => _colorSpritePipe,
                    PrimitiveKind.Image => _imagePipe,
                    _ => _spritePipe,
                });
                current = b.Kind;
            }
            if (b.Kind != PrimitiveKind.Image)
            {
                uint first = b.Kind switch { PrimitiveKind.ColorSprite => colorBase, _ => 0 } + (uint)b.Start;
                _api.RenderPassEncoderDraw(pass, 4, (uint)b.Count, 0, first);
                stats.DrawCalls++;
                continue;
            }
            // Images draw in runs that sample one page.
            int end = b.Start + b.Count;
            for (int i = b.Start; i < end;)
            {
                int page = (int)images[i].Texture;
                int j = i + 1;
                while (j < end && images[j].Texture == page)
                {
                    j++;
                }

                if (!_pages.TryGetValue(page, out var t)) { i = j; continue; }
                var group = t.Group;
                if (group != boundGroup)
                {
                    _api.RenderPassEncoderSetBindGroup(pass, 1, group, 0, null);
                    boundGroup = group;
                }
                _api.RenderPassEncoderDraw(pass, 4, (uint)(j - i), 0, imageBase + (uint)i);
                stats.DrawCalls++;
                i = j;
            }
        }
        _api.RenderPassEncoderEnd(pass);
        var cb = _api.CommandEncoderFinish(enc, null);
        _api.QueueSubmit(_gpu.Queue, 1, &cb);
        _api.CommandBufferRelease(cb);
        _api.RenderPassEncoderRelease(pass);
        _api.CommandEncoderRelease(enc);
        long t1 = Stopwatch.GetTimestamp();
        stats.EncodeMs = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
        if (wait)
        {
            _gpu.WaitIdle();
            stats.GpuWaitMs = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;
        }
        return stats;
    }

    public void Dispose()
    {
        if (_bindGroup != null)
        {
            _api.BindGroupRelease(_bindGroup);
        }

        _quads.Dispose(); _shadows.Dispose(); _sprites.Dispose();
        _layers.Dispose(); _clips.Dispose(); _gradients.Dispose(); _stops.Dispose();
        foreach (var t in _pages.Values)
        {
            ReleasePageTexture(t);
        }

        _pages.Clear();
        ReleasePageTexture(_noImage);
        _api.BindGroupLayoutRelease(_imageBgl);
        _api.BufferRelease(_globals);
        _api.TextureViewRelease(_atlasView);
        _api.TextureRelease(_atlasTex);
        _api.TextureViewRelease(_colorAtlasView);
        _api.TextureRelease(_colorAtlasTex);
        _api.SamplerRelease(_sampler);
        _api.RenderPipelineRelease(_quadPipe);
        _api.RenderPipelineRelease(_shadowPipe);
        _api.RenderPipelineRelease(_spritePipe);
        _api.RenderPipelineRelease(_colorSpritePipe);
        _api.RenderPipelineRelease(_imagePipe);
        if (_subpixel)
        {
            _api.RenderPipelineRelease(_spriteRed);
            _api.RenderPipelineRelease(_spriteGreen);
            _api.RenderPipelineRelease(_spriteBlue);
        }
    }

    struct GrowBuffer : IDisposable
    {
        readonly WebGPU _api;
        readonly Device* _device;
        public WgpuBuffer* Buffer;
        public ulong Size;

        public GrowBuffer(WebGPU api, Device* device, ulong size)
        {
            _api = api; _device = device; Size = 0; Buffer = null;
            Allocate(size);
        }

        void Allocate(ulong size)
        {
            if (Buffer != null) { _api.BufferDestroy(Buffer); _api.BufferRelease(Buffer); }
            var d = new BufferDescriptor { Size = size, Usage = BufferUsage.Storage | BufferUsage.CopyDst };
            Buffer = _api.DeviceCreateBuffer(_device, &d);
            Size = size;
        }

        /// <summary>Grow to fit <paramref name="needed"/> bytes; returns true if reallocated.</summary>
        public bool Ensure(ulong needed)
        {
            if (needed <= Size)
            {
                return false;
            }

            ulong s = Size;
            while (s < needed)
            {
                s *= 2;
            }

            Allocate(s);
            return true;
        }

        public void Dispose()
        {
            if (Buffer != null) { _api.BufferDestroy(Buffer); _api.BufferRelease(Buffer); Buffer = null; }
        }
    }
}

/// <summary>An offscreen render target with CPU readback (used for benchmarks and screenshots).</summary>
public sealed unsafe class OffscreenTarget : IDisposable
{
    readonly GpuContext _gpu;
    public Texture* Texture { get; }
    public TextureView* View { get; }
    public uint Width { get; }
    public uint Height { get; }
    public const TextureFormat Format = TextureFormat.Rgba8Unorm;

    public OffscreenTarget(GpuContext gpu, uint width, uint height)
    {
        _gpu = gpu;
        Width = width; Height = height;
        var td = new TextureDescriptor
        {
            Usage = TextureUsage.RenderAttachment | TextureUsage.CopySrc,
            Dimension = TextureDimension.Dimension2D,
            Size = new Extent3D(width, height, 1),
            Format = Format,
            MipLevelCount = 1,
            SampleCount = 1,
        };
        Texture = gpu.Api.DeviceCreateTexture(gpu.Device, &td);
        View = gpu.Api.TextureCreateView(Texture, null);
    }

    /// <summary>Copy the texture back to the CPU as tightly packed RGBA8.</summary>
    public byte[] ReadPixels()
    {
        var api = _gpu.Api;
        uint row = (Width * 4 + 255) / 256 * 256;
        var bd = new BufferDescriptor { Size = row * Height, Usage = BufferUsage.MapRead | BufferUsage.CopyDst };
        var buf = api.DeviceCreateBuffer(_gpu.Device, &bd);
        var enc = api.DeviceCreateCommandEncoder(_gpu.Device, null);
        var src = new ImageCopyTexture { Texture = Texture, Aspect = TextureAspect.All };
        var dst = new ImageCopyBuffer { Buffer = buf, Layout = new TextureDataLayout { BytesPerRow = row, RowsPerImage = Height } };
        var ext = new Extent3D(Width, Height, 1);
        api.CommandEncoderCopyTextureToBuffer(enc, &src, &dst, &ext);
        var cb = api.CommandEncoderFinish(enc, null);
        api.QueueSubmit(_gpu.Queue, 1, &cb);
        bool done = false;
        api.BufferMapAsync(buf, MapMode.Read, 0, row * Height, new PfnBufferMapCallback((_, _) => done = true), null);
        while (!done)
        {
            _gpu.WaitIdle();
        }

        var mapped = (byte*)api.BufferGetConstMappedRange(buf, 0, row * Height);
        var pixels = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            new ReadOnlySpan<byte>(mapped + y * row, (int)Width * 4).CopyTo(pixels.AsSpan(y * (int)Width * 4));
        }

        api.BufferUnmap(buf);
        api.BufferDestroy(buf);
        api.BufferRelease(buf);
        return pixels;
    }

    public void Dispose()
    {
        _gpu.Api.TextureViewRelease(View);
        _gpu.Api.TextureRelease(Texture);
    }
}
