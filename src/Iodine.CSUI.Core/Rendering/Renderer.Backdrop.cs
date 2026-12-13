using System.Numerics;
using System.Runtime.InteropServices;

using Silk.NET.WebGPU;

using WgpuBuffer = Silk.NET.WebGPU.Buffer;

namespace Iodine.CSUI.Rendering;

internal sealed unsafe partial class SceneRenderer
{
    /// <summary>The bytes between two blur passes' parameters: WebGPU's alignment for dynamic uniform offsets.</summary>
    const int ParamStride = 256;

    /// <summary>Scratch textures not used for this many frames are let go.</summary>
    const int ScratchFrames = 120;

    /// <summary>How wide, in shrunk texels, the Gaussian may be before the region is shrunk further.</summary>
    const float SmallSigma = 6;

    readonly RenderPipeline* _backdropPipe;
    ShaderModule* _blurModule;
    BindGroupLayout* _blurBgl;
    PipelineLayout* _blurLayout;
    RenderPipeline* _blurBox, _blurGauss;
    WgpuBuffer* _blurParams;
    byte* _paramData;
    int _paramSlots;
    readonly Dictionary<(int W, int H, int N), Scratch> _scratch = new();
    readonly List<(int W, int H, int N)> _scratchGone = new();
    QuadPrim[] _backdropQuads = [];
    Blur[] _blurs = [];
    int _blurFrame;

    sealed class Scratch
    {
        public Texture* Texture;
        public TextureView* View;
        public BindGroup* BlurGroup, ImageGroup;
        public int Used;
    }

    /// <summary>A backdrop's region of the target, the power of 2 it is shrunk by, and its Gaussian's width in shrunk texels.</summary>
    struct Blur
    {
        public int X, Y, W, H, Factor;
        public float Sigma;
    }

    const string BlurSource = """
struct Params { texel: vec2<f32>, half_step: f32, sigma: f32, dir: vec2<f32>, _p: vec2<f32> };
@group(0) @binding(0) var src: texture_2d<f32>;
@group(0) @binding(1) var samp: sampler;
@group(0) @binding(2) var<uniform> params: Params;

struct Out { @builtin(position) pos: vec4<f32>, @location(0) uv: vec2<f32> };

@vertex fn vs_full(@builtin(vertex_index) vid: u32) -> Out {
    let uv = vec2<f32>(f32((vid << 1u) & 2u), f32(vid & 2u));
    var o: Out;
    o.pos = vec4<f32>(uv * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0), 0.0, 1.0);
    o.uv = uv;
    return o;
}

fn at(uv: vec2<f32>) -> vec4<f32> { return textureSampleLevel(src, samp, uv, 0.0); }

// Shrinking by 2 or 4: each sample lies where four source texels meet, so it averages them.
@fragment fn fs_box(i: Out) -> @location(0) vec4<f32> {
    let n = i32(params.half_step);
    var s = vec4<f32>(0.0);
    for (var y = 0; y < n; y++) {
        for (var x = 0; x < n; x++) {
            s += at(i.uv + vec2<f32>(f32(1 + 2 * x - n), f32(1 + 2 * y - n)) * params.texel);
        }
    }
    return s / f32(n * n);
}

// A Gaussian along dir, out to three widths, taking two texels a sample where their weights put it between them.
@fragment fn fs_gauss(i: Out) -> @location(0) vec4<f32> {
    let sigma = params.sigma;
    let n = i32(ceil(3.0 * sigma));
    let d = params.dir * params.texel;
    var s = at(i.uv);
    var total = 1.0;
    for (var k = 1; k <= n; k += 2) {
        let a = exp(-f32(k * k) / (2.0 * sigma * sigma));
        let b = select(0.0, exp(-f32((k + 1) * (k + 1)) / (2.0 * sigma * sigma)), k + 1 <= n);
        let w = a + b;
        let o = (f32(k) * a + f32(k + 1) * b) / w;
        s += w * (at(i.uv + o * d) + at(i.uv - o * d));
        total += 2.0 * w;
    }
    return s / total;
}
""";

    void EnsureBlur(int slots)
    {
        var device = _gpu.Device;
        if (_blurModule == null)
        {
            var code = Marshal.StringToHGlobalAnsi(BlurSource);
            var wgsl = new ShaderModuleWGSLDescriptor { Chain = new ChainedStruct { SType = SType.ShaderModuleWgslDescriptor }, Code = (byte*)code };
            var smd = new ShaderModuleDescriptor { NextInChain = (ChainedStruct*)&wgsl };
            _blurModule = _api.DeviceCreateShaderModule(device, &smd);
            Marshal.FreeHGlobal(code);

            var entries = stackalloc BindGroupLayoutEntry[3];
            entries[0] = new BindGroupLayoutEntry { Binding = 0, Visibility = ShaderStage.Fragment, Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
            entries[1] = new BindGroupLayoutEntry { Binding = 1, Visibility = ShaderStage.Fragment, Sampler = new SamplerBindingLayout { Type = SamplerBindingType.Filtering } };
            entries[2] = new BindGroupLayoutEntry { Binding = 2, Visibility = ShaderStage.Fragment, Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform, HasDynamicOffset = true, MinBindingSize = 32 } };
            var bgld = new BindGroupLayoutDescriptor { EntryCount = 3, Entries = entries };
            _blurBgl = _api.DeviceCreateBindGroupLayout(device, &bgld);
            var bgl = _blurBgl;
            var pld = new PipelineLayoutDescriptor { BindGroupLayoutCount = 1, BindGroupLayouts = &bgl };
            _blurLayout = _api.DeviceCreatePipelineLayout(device, &pld);
            _blurBox = CreateBlurPipeline("fs_box");
            _blurGauss = CreateBlurPipeline("fs_gauss");
        }

        if (slots <= _paramSlots)
        {
            return;
        }

        ReleaseAllScratch();
        if (_blurParams != null)
        {
            GpuBytes.Releasing(_api, _blurParams);
            _api.BufferDestroy(_blurParams);
            _api.BufferRelease(_blurParams);
            NativeMemory.Free(_paramData);
        }

        _paramSlots = Math.Max(64, (int)BitOperations.RoundUpToPowerOf2((uint)slots));
        var bd = new BufferDescriptor { Size = (ulong)(_paramSlots * ParamStride), Usage = BufferUsage.Uniform | BufferUsage.CopyDst };
        _blurParams = GpuBytes.Create(_api, device, &bd);
        _paramData = (byte*)NativeMemory.AllocZeroed((nuint)(_paramSlots * ParamStride));
    }

    RenderPipeline* CreateBlurPipeline(string fs)
    {
        var vsName = Marshal.StringToHGlobalAnsi("vs_full");
        var fsName = Marshal.StringToHGlobalAnsi(fs);
        var target = new ColorTargetState { Format = Format, WriteMask = ColorWriteMask.All };
        var frag = new FragmentState { Module = _blurModule, EntryPoint = (byte*)fsName, TargetCount = 1, Targets = &target };
        var desc = new RenderPipelineDescriptor
        {
            Layout = _blurLayout,
            Vertex = new VertexState { Module = _blurModule, EntryPoint = (byte*)vsName },
            Primitive = new PrimitiveState { Topology = PrimitiveTopology.TriangleList, CullMode = CullMode.None, FrontFace = FrontFace.Ccw },
            Multisample = new MultisampleState { Count = 1, Mask = ~0u },
            Fragment = &frag,
        };
        var p = _api.DeviceCreateRenderPipeline(_gpu.Device, &desc);
        Marshal.FreeHGlobal(vsName);
        Marshal.FreeHGlobal(fsName);
        return p;
    }

    /// <summary>Scratch texture <paramref name="n"/> of a size, made the first time it is asked for and kept while frames use it.</summary>
    Scratch ScratchOf(int w, int h, int n = 0)
    {
        if (!_scratch.TryGetValue((w, h, n), out var s))
        {
            s = new Scratch();
            var td = new TextureDescriptor
            {
                Usage = TextureUsage.TextureBinding | TextureUsage.RenderAttachment | TextureUsage.CopyDst,
                Dimension = TextureDimension.Dimension2D,
                Size = new Extent3D((uint)w, (uint)h, 1),
                Format = Format,
                MipLevelCount = 1,
                SampleCount = 1,
            };
            s.Texture = GpuBytes.Create(_api, _gpu.Device, &td);
            s.View = _api.TextureCreateView(s.Texture, null);
            var e = stackalloc BindGroupEntry[3];
            e[0] = new BindGroupEntry { Binding = 0, TextureView = s.View };
            e[1] = new BindGroupEntry { Binding = 1, Sampler = _sampler };
            e[2] = new BindGroupEntry { Binding = 2, Buffer = _blurParams, Size = 32 };
            var d = new BindGroupDescriptor { Layout = _blurBgl, EntryCount = 3, Entries = e };
            s.BlurGroup = _api.DeviceCreateBindGroup(_gpu.Device, &d);
            s.ImageGroup = ImageGroup(s.View);
            _scratch[(w, h, n)] = s;
        }

        s.Used = _blurFrame;
        return s;
    }

    /// <summary>Let go of the scratch textures no frame has used for a while.</summary>
    void TrimScratch()
    {
        if (_scratch.Count == 0 || _blurFrame % 30 != 0)
        {
            return;
        }

        foreach (var (key, s) in _scratch)
        {
            if (_blurFrame - s.Used > ScratchFrames)
            {
                _scratchGone.Add(key);
            }
        }

        foreach (var key in _scratchGone)
        {
            if (_scratch.Remove(key, out var s))
            {
                ReleaseScratch(s);
            }
        }

        _scratchGone.Clear();
    }

    void ReleaseScratch(Scratch s)
    {
        _api.BindGroupRelease(s.BlurGroup);
        _api.BindGroupRelease(s.ImageGroup);
        _api.TextureViewRelease(s.View);
        GpuBytes.Releasing(_api, s.Texture);
        _api.TextureDestroy(s.Texture);
        _api.TextureRelease(s.Texture);
    }

    void ReleaseAllScratch()
    {
        foreach (var s in _scratch.Values)
        {
            ReleaseScratch(s);
        }

        _scratch.Clear();
    }

    void DisposeBackdrops()
    {
        ReleaseAllScratch();
        _api.RenderPipelineRelease(_backdropPipe);
        if (_blurModule != null)
        {
            _api.RenderPipelineRelease(_blurBox);
            _api.RenderPipelineRelease(_blurGauss);
            _api.PipelineLayoutRelease(_blurLayout);
            _api.BindGroupLayoutRelease(_blurBgl);
            _api.ShaderModuleRelease(_blurModule);
            _blurModule = null;
        }

        if (_blurParams != null)
        {
            GpuBytes.Releasing(_api, _blurParams);
            _api.BufferDestroy(_blurParams);
            _api.BufferRelease(_blurParams);
            NativeMemory.Free(_paramData);
            _blurParams = null;
        }
    }

    /// <summary>
    /// Work out where each backdrop's blur comes from and how it is made, and upload the backdrops' shapes after the
    /// scene's quads, each carrying in its background the region its blur covers, for the shader. Returns whether any
    /// backdrop has a region to blur.
    /// </summary>
    bool PrepareBackdrops(Scene scene)
    {
        int n = scene.BackdropCount;
        if (_blurs.Length < n)
        {
            _blurs = new Blur[Math.Max(n, 4)];
            _backdropQuads = new QuadPrim[Math.Max(n, 4)];
        }

        _blurFrame++;
        var vp = scene.ViewportDevice;
        int vw = (int)vp.Width, vh = (int)vp.Height;
        int slots = 0;
        for (int i = 0; i < n; i++)
        {
            ref readonly var bd = ref scene.SortedBackdrops[i];
            ref var blur = ref _blurs[i];
            blur = default;
            (blur.X, blur.Y, blur.W, blur.H) = Region(scene, in bd, vw, vh);
            if (blur.W > 0)
            {
                Shrink(bd.Radius, out blur.Factor, out blur.Sigma);
                slots += BoxSteps(blur.Factor) + 2;
            }

            var q = bd.Shape;
            q.Background = new Rgba(blur.X, blur.Y, blur.W, blur.H);
            _backdropQuads[i] = q;
        }

        if (slots == 0)
        {
            return false;
        }

        EnsureBlur(slots);
        fixed (QuadPrim* p = _backdropQuads)
        {
            _api.QueueWriteBuffer(_gpu.Queue, _quads.Buffer, (ulong)(scene.QuadCount * sizeof(QuadPrim)), p, (nuint)(n * sizeof(QuadPrim)));
        }

        TrimScratch();
        return true;
    }

    /// <summary>
    /// Where a backdrop blurs from, in the target's pixels: its box as drawn, inside its content mask, grown by three
    /// times its radius for the blur to reach in from, then grown to a multiple of 32 px so the scratch textures are
    /// reused while it moves or resizes a little, and kept inside the target.
    /// </summary>
    static (int X, int Y, int W, int H) Region(Scene scene, in BackdropPrim bd, int vw, int vh)
    {
        var b = bd.Shape.Bounds;
        ref readonly var l = ref scene.Layers[bd.Shape.Layer];
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        for (int c = 0; c < 4; c++)
        {
            float px = (c & 1) == 0 ? b.Origin.X : b.Origin.X + b.Size.Width;
            float py = (c & 2) == 0 ? b.Origin.Y : b.Origin.Y + b.Size.Height;
            float wx = px * l.M11 + py * l.M21 + l.M31, wy = px * l.M12 + py * l.M22 + l.M32;
            x0 = MathF.Min(x0, wx); y0 = MathF.Min(y0, wy); x1 = MathF.Max(x1, wx); y1 = MathF.Max(y1, wy);
        }

        var m = bd.Shape.ContentMask;
        x0 = MathF.Max(x0, m.Origin.X); y0 = MathF.Max(y0, m.Origin.Y);
        x1 = MathF.Min(x1, m.Origin.X + m.Size.Width); y1 = MathF.Min(y1, m.Origin.Y + m.Size.Height);
        if (x1 <= x0 || y1 <= y0)
        {
            return default;
        }

        float reach = 3 * bd.Radius;
        int left = Math.Max(0, (int)MathF.Floor(x0 - reach)), top = Math.Max(0, (int)MathF.Floor(y0 - reach));
        int right = Math.Min(vw, (int)MathF.Ceiling(x1 + reach)), bottom = Math.Min(vh, (int)MathF.Ceiling(y1 + reach));
        int w = Math.Min(vw, (right - left + 31) & ~31), h = Math.Min(vh, (bottom - top + 31) & ~31);
        left = Math.Clamp(left, 0, vw - w);
        top = Math.Clamp(top, 0, vh - h);
        return w <= 0 || h <= 0 ? default : (left, top, w, h);
    }

    /// <summary>
    /// How far to shrink a region before the Gaussian, a power of 2 up to 32 that leaves the Gaussian at most
    /// <see cref="SmallSigma"/> texels wide (1, no shrinking, for a blur that narrow already), and the Gaussian's width
    /// in shrunk texels, less what the box shrinking it spreads already (a box of f texels spreads as a Gaussian of
    /// variance (f² − 1)/12).
    /// </summary>
    static void Shrink(float radius, out int factor, out float sigma)
    {
        factor = 1 << Math.Clamp((int)MathF.Ceiling(MathF.Log2(MathF.Max(radius, 1f) / SmallSigma)), 0, 5);
        sigma = MathF.Sqrt(MathF.Max(radius * radius - (factor * factor - 1) / 12f, 0.25f)) / factor;
    }

    /// <summary>The box passes that shrink by <paramref name="factor"/>, by 4 and then by 2 where it is left.</summary>
    static int BoxSteps(int factor) => (BitOperations.Log2((uint)factor) + 1) / 2;

    /// <summary>
    /// Blur backdrop <paramref name="index"/>'s region of the target into a scratch texture, between two of the frame's
    /// render passes, and return the texture's group for the image binding; null if it has no region.
    /// </summary>
    BindGroup* EncodeBlur(CommandEncoder* enc, Texture* target, int index, ref int slot)
    {
        ref readonly var blur = ref _blurs[index];
        if (blur.W <= 0)
        {
            return null;
        }

        var from = ScratchOf(blur.W, blur.H);
        var src = new ImageCopyTexture { Texture = target, Origin = new Origin3D((uint)blur.X, (uint)blur.Y, 0), Aspect = TextureAspect.All };
        var dst = new ImageCopyTexture { Texture = from.Texture, Aspect = TextureAspect.All };
        var size = new Extent3D((uint)blur.W, (uint)blur.H, 1);
        _api.CommandEncoderCopyTextureToTexture(enc, &src, &dst, &size);
        int w = blur.W, h = blur.H;
        for (int left = blur.Factor; left > 1;)
        {
            int step = left >= 4 ? 4 : 2;
            int nw = (w + step - 1) / step, nh = (h + step - 1) / step;
            var to = ScratchOf(nw, nh);
            Pass(enc, _blurBox, from, to, w, h, slot++, halfStep: step / 2);
            (from, w, h) = (to, nw, nh);
            left /= step;
        }

        var across = ScratchOf(w, h, 1);
        Pass(enc, _blurGauss, from, across, w, h, slot++, sigma: blur.Sigma, dx: 1);
        Pass(enc, _blurGauss, across, from, w, h, slot++, sigma: blur.Sigma, dy: 1);
        return from.ImageGroup;
    }

    /// <summary>One blur step: <paramref name="from"/>, <paramref name="w"/> by <paramref name="h"/> texels, sampled into all of <paramref name="to"/>.</summary>
    void Pass(CommandEncoder* enc, RenderPipeline* pipe, Scratch from, Scratch to, int w, int h, int slot, int halfStep = 0, float sigma = 0, float dx = 0, float dy = 0)
    {
        var p = (float*)(_paramData + slot * ParamStride);
        p[0] = 1f / w;
        p[1] = 1f / h;
        p[2] = halfStep;
        p[3] = sigma;
        p[4] = dx;
        p[5] = dy;
        var ca = new RenderPassColorAttachment { View = to.View, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store };
        var rp = new RenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &ca };
        var pass = _api.CommandEncoderBeginRenderPass(enc, &rp);
        _api.RenderPassEncoderSetPipeline(pass, pipe);
        uint dynamic = (uint)(slot * ParamStride);
        _api.RenderPassEncoderSetBindGroup(pass, 0, from.BlurGroup, 1, &dynamic);
        _api.RenderPassEncoderDraw(pass, 3, 1, 0, 0);
        _api.RenderPassEncoderEnd(pass);
        _api.RenderPassEncoderRelease(pass);
    }

    /// <summary>Upload the blur passes' parameters, written as their passes were encoded: the queue writes them before the frame's commands run.</summary>
    void UploadBlurParams(int slots)
    {
        if (slots > 0)
        {
            _api.QueueWriteBuffer(_gpu.Queue, _blurParams, 0, _paramData, (nuint)(slots * ParamStride));
        }
    }
}
