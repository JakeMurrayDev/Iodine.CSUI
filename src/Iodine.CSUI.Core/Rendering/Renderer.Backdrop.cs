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
        public BindGroup* BlurGroup, ImageGroup, GlassGroup;
        public Scratch? GlassFrost, GlassWide;
        public int Used;
    }

    /// <summary>A backdrop's region of the target, the power of 2 it is shrunk by, and its Gaussian's width in shrunk texels.</summary>
    struct Blur
    {
        public int X, Y, W, H, Factor;
        public float Sigma;
    }

    internal const string BlurSource = """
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
            var d = new BindGroupDescriptor { Layout = _pipelines.BlurBindings, EntryCount = 3, Entries = e };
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
        if (s.GlassGroup != null)
        {
            _api.BindGroupRelease(s.GlassGroup);
        }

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
    /// scene's quads, each carrying in its background the region its blur covers, for the shader. Returns how many passes
    /// the blurs take.
    /// </summary>
    int PrepareBackdrops(Scene scene)
    {
        int n = scene.BackdropCount;
        if (_blurs.Length < n)
        {
            _blurs = new Blur[Math.Max(n, 4)];
            _backdropQuads = new QuadPrim[Math.Max(n, 4)];
        }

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
            return 0;
        }

        fixed (QuadPrim* p = _backdropQuads)
        {
            _api.QueueWriteBuffer(_gpu.Queue, _quads.Buffer, (ulong)(scene.QuadCount * sizeof(QuadPrim)), p, (nuint)(n * sizeof(QuadPrim)));
        }

        return slots;
    }

    /// <summary>
    /// Where a backdrop blurs from, in the target's pixels: its box as drawn, inside its content mask, grown by three
    /// times its radius for the blur to reach in from, then grown to a multiple of 32 px so the scratch textures are
    /// reused while it moves or resizes a little, and kept inside the target.
    /// </summary>
    static (int X, int Y, int W, int H) Region(Scene scene, in BackdropPrim bd, int vw, int vh)
    {
        if (!Covered(scene, in bd.Shape, out float x0, out float y0, out float x1, out float y1))
        {
            return default;
        }

        return Region(x0, y0, x1, y1, 3 * bd.Radius, vw, vh);
    }

    /// <summary>The box a shape covers in the window: its bounds as its layer draws them, inside its content mask. False if it covers nothing.</summary>
    static bool Covered(Scene scene, in QuadPrim shape, out float x0, out float y0, out float x1, out float y1)
    {
        var b = shape.Bounds;
        ref readonly var l = ref scene.Layers[shape.Layer];
        (x0, y0, x1, y1) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        for (int c = 0; c < 4; c++)
        {
            float px = (c & 1) == 0 ? b.Origin.X : b.Origin.X + b.Size.Width;
            float py = (c & 2) == 0 ? b.Origin.Y : b.Origin.Y + b.Size.Height;
            float wx = px * l.M11 + py * l.M21 + l.M31, wy = px * l.M12 + py * l.M22 + l.M32;
            x0 = MathF.Min(x0, wx); y0 = MathF.Min(y0, wy); x1 = MathF.Max(x1, wx); y1 = MathF.Max(y1, wy);
        }

        var m = shape.ContentMask;
        x0 = MathF.Max(x0, m.Origin.X); y0 = MathF.Max(y0, m.Origin.Y);
        x1 = MathF.Min(x1, m.Origin.X + m.Size.Width); y1 = MathF.Min(y1, m.Origin.Y + m.Size.Height);
        return x1 > x0 && y1 > y0;
    }

    /// <summary>A box grown by <paramref name="reach"/> and to a multiple of 32 px, inside the target.</summary>
    static (int X, int Y, int W, int H) Region(float x0, float y0, float x1, float y1, float reach, int vw, int vh)
    {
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

        var from = Copied(enc, target, blur.X, blur.Y, blur.W, blur.H, 0, ref slot);
        return Blurred(enc, from, blur.W, blur.H, blur.Factor, blur.Sigma, 0, ref slot).ImageGroup;
    }

    /// <summary>The scratch texture a level's part of a region is copied into before it is drawn over what lies under the level.</summary>
    const int LevelScratch = -1;

    /// <summary>The targets of the scene's levels while it is drawn, and how many of them lie under the one drawn into now.</summary>
    SceneTarget* _under;
    int _underCount;

    /// <summary>
    /// A region of what is drawn so far, in scratch texture <paramref name="n"/> of its size: of the target, over the same of
    /// the targets of the levels under it.
    /// </summary>
    Scratch Copied(CommandEncoder* enc, Texture* target, int x, int y, int w, int h, int n, ref int slot)
    {
        Scratch? to = null;
        for (int i = 0; i < _underCount; i++)
        {
            if (_under[i].Texture != null)
            {
                to = Laid(enc, _under[i].Texture, x, y, w, h, n, to, ref slot);
            }
        }

        return Laid(enc, target, x, y, w, h, n, to, ref slot);
    }

    /// <summary>Copies a region of a level into scratch texture <paramref name="n"/>, or draws it over what is there.</summary>
    Scratch Laid(CommandEncoder* enc, Texture* level, int x, int y, int w, int h, int n, Scratch? over, ref int slot)
    {
        if (over == null)
        {
            return Copy(enc, level, x, y, w, h, n);
        }

        Pass(enc, _pipelines.Get(PipelineKind.Lay), Copy(enc, level, x, y, w, h, LevelScratch), over, w, h, slot++, halfStep: 1, load: LoadOp.Load);
        return over;
    }

    Scratch Copy(CommandEncoder* enc, Texture* target, int x, int y, int w, int h, int n)
    {
        var to = ScratchOf(w, h, n);
        var src = new ImageCopyTexture { Texture = target, Origin = new Origin3D((uint)x, (uint)y, 0), Aspect = TextureAspect.All };
        var dst = new ImageCopyTexture { Texture = to.Texture, Aspect = TextureAspect.All };
        var size = new Extent3D((uint)w, (uint)h, 1);
        _api.CommandEncoderCopyTextureToTexture(enc, &src, &dst, &size);
        return to;
    }

    /// <summary>
    /// Shrink <paramref name="from"/> by <paramref name="factor"/> into scratch textures <paramref name="n"/>, and blur the
    /// result across into texture <paramref name="n"/> + 1 of its size and back down. Unshrunk, the blur ends where it began,
    /// unless <paramref name="keep"/> says that <paramref name="from"/> is still needed as it is.
    /// </summary>
    Scratch Blurred(CommandEncoder* enc, Scratch from, int w, int h, int factor, float sigma, int n, ref int slot, bool keep = false)
    {
        for (int left = factor; left > 1;)
        {
            int step = left >= 4 ? 4 : 2;
            int nw = (w + step - 1) / step, nh = (h + step - 1) / step;
            var to = ScratchOf(nw, nh, n);
            Pass(enc, _pipelines.Get(PipelineKind.BlurBox), from, to, w, h, slot++, halfStep: step / 2);
            (from, w, h) = (to, nw, nh);
            left /= step;
        }

        var across = ScratchOf(w, h, n + 1);
        Pass(enc, _pipelines.Get(PipelineKind.BlurGauss), from, across, w, h, slot++, sigma: sigma, dx: 1);
        var down = keep && factor == 1 ? ScratchOf(w, h, n) : from;
        Pass(enc, _pipelines.Get(PipelineKind.BlurGauss), across, down, w, h, slot++, sigma: sigma, dy: 1);
        return down;
    }

    /// <summary>One blur step: <paramref name="from"/>, <paramref name="w"/> by <paramref name="h"/> texels, sampled into all of <paramref name="to"/>.</summary>
    void Pass(CommandEncoder* enc, RenderPipeline* pipe, Scratch from, Scratch to, int w, int h, int slot, int halfStep = 0, float sigma = 0, float dx = 0, float dy = 0, LoadOp load = LoadOp.Clear)
    {
        var p = (float*)(_paramData + slot * ParamStride);
        p[0] = 1f / w;
        p[1] = 1f / h;
        p[2] = halfStep;
        p[3] = sigma;
        p[4] = dx;
        p[5] = dy;
        var ca = new RenderPassColorAttachment { View = to.View, LoadOp = load, StoreOp = StoreOp.Store };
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
