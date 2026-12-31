using System.Numerics;
using System.Runtime.InteropServices;

using Silk.NET.WebGPU;

using WgpuBuffer = Silk.NET.WebGPU.Buffer;

namespace Iodine.CSUI.Rendering;

internal sealed unsafe partial class SceneRenderer
{
    /// <summary>The bytes between two blur passes' parameters: WebGPU's alignment for dynamic uniform offsets.</summary>
    const int ParamStride = 256;

    /// <summary>The bytes of one pass's parameters.</summary>
    internal const int ParamBytes = ParamStride;

    /// <summary>Scratch textures not used for this many frames are let go: a region that changes its size leaves one behind at each.</summary>
    const int ScratchFrames = 4;

    /// <summary>How wide, in shrunk texels, the Gaussian may be before the region is shrunk further.</summary>
    const float SmallSigma = 6;

    WgpuBuffer* _blurParams;
    byte* _paramData;
    int _paramSlots;
    readonly Dictionary<(int W, int H, int N, bool Blurred), Scratch> _scratch = new();
    readonly List<(int W, int H, int N, bool Blurred)> _scratchGone = new();
    readonly Stack<Scratch> _scratchSpare = new();
    QuadPrim[] _backdropQuads = [];
    Blur[] _blurs = [];
    int _blurFrame, _scratchMade;

    /// <summary>
    /// A texture and what it is bound with. The object is used again for another texture once its own is let go, so what
    /// one was bound together with is told by <see cref="Made"/>, which no other texture has.
    /// </summary>
    sealed class Scratch
    {
        public Texture* Texture;
        public TextureView* View;
        public BindGroup* BlurGroup, IntoGroup, ImageGroup, GlassGroup;
        public int GlassFrost, GlassWide;
        public int Made, Used;
    }

    /// <summary>A backdrop's region of the target, the power of 2 it is shrunk by, and its Gaussian's width in shrunk texels.</summary>
    struct Blur
    {
        public int X, Y, W, H, Factor;
        public float Sigma;
    }

    /// <summary>
    /// The shaders of the blurs. They are compute shaders since a render pass takes the thread that draws a sixth of a
    /// millisecond to record on a phone, however little it draws, and any number of these run in one pass.
    /// </summary>
    /// <param name="format">The format of the pictures they write.</param>
    /// <returns>The source.</returns>
    internal static string BlurSource(TextureFormat format) => $"alias Picture = texture_storage_2d<{(format == WideFormat ? "rgba16float" : "rgba8unorm")}, write>;\n" + """
// taps: where a Gaussian's samples lie and how much each weighs, two of them a vector, the first `count` of them. least is what
// the pixel itself weighs.
struct Params { texel: vec2<f32>, half_step: f32, least: f32, dir: vec2<f32>, count: u32, _p: u32, taps: array<vec4<f32>, 14> };
@group(0) @binding(0) var src: texture_2d<f32>;
@group(0) @binding(1) var samp: sampler;
@group(0) @binding(2) var<uniform> params: Params;
@group(1) @binding(0) var to: Picture;

fn at(uv: vec2<f32>) -> vec4<f32> { return textureSampleLevel(src, samp, uv, 0.0); }

fn middle_of(id: vec2<u32>) -> vec2<f32> { return (vec2<f32>(id) + 0.5) / vec2<f32>(textureDimensions(to)); }

// Shrinking by 2 or 4: each sample lies where four source texels meet, so it averages them.
@compute @workgroup_size(8, 8) fn cs_box(@builtin(global_invocation_id) id: vec3<u32>) {
    if (any(id.xy >= textureDimensions(to))) { return; }
    let uv = middle_of(id.xy);
    let n = i32(params.half_step);
    var s = vec4<f32>(0.0);
    for (var y = 0; y < n; y++) {
        for (var x = 0; x < n; x++) {
            s += at(uv + vec2<f32>(f32(1 + 2 * x - n), f32(1 + 2 * y - n)) * params.texel);
        }
    }
    textureStore(to, id.xy, s / f32(n * n));
}

// A Gaussian along dir. Its weights are the same for every pixel, so they come with the pass.
@compute @workgroup_size(8, 8) fn cs_gauss(@builtin(global_invocation_id) id: vec3<u32>) {
    if (any(id.xy >= textureDimensions(to))) { return; }
    let uv = middle_of(id.xy);
    let d = params.dir * params.texel;
    var s = params.least * at(uv);
    for (var k = 0u; k < params.count; k += 1u) {
        let two = params.taps[k >> 1u];
        let tap = select(two.zw, two.xy, (k & 1u) == 0u);
        s += tap.y * (at(uv + tap.x * d) + at(uv - tap.x * d));
    }
    textureStore(to, id.xy, s);
}
""";

    /// <summary>The shader that lays what one level of a scene drew over a picture of its size.</summary>
    internal const string LaySource = """
@group(0) @binding(0) var src: texture_2d<f32>;

@vertex fn vs_full(@builtin(vertex_index) vid: u32) -> @builtin(position) vec4<f32> {
    let uv = vec2<f32>(f32((vid << 1u) & 2u), f32(vid & 2u));
    return vec4<f32>(uv * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0), 0.0, 1.0);
}

@fragment fn fs_lay(@builtin(position) pos: vec4<f32>) -> @location(0) vec4<f32> { return textureLoad(src, vec2<i32>(pos.xy), 0); }
""";

    /// <summary>The format of the pictures the blurs write, which holds all that the target's does and that any device can write.</summary>
    /// <param name="target">The target's format.</param>
    /// <returns>The format.</returns>
    internal static TextureFormat BlurFormat(TextureFormat target) =>
        target is TextureFormat.Bgra8Unorm or TextureFormat.Rgba8Unorm ? TextureFormat.Rgba8Unorm : WideFormat;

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

    /// <summary>
    /// Scratch texture <paramref name="n"/> of a size, made the first time it is asked for and kept while frames use it: one
    /// the target is copied into, or, as <paramref name="blurred"/> says, one a blur writes.
    /// </summary>
    Scratch ScratchOf(int w, int h, int n, bool blurred)
    {
        if (!_scratch.TryGetValue((w, h, n, blurred), out var s))
        {
            s = _scratchSpare.Count > 0 ? _scratchSpare.Pop() : new Scratch();
            s.Made = ++_scratchMade;
            var td = new TextureDescriptor
            {
                Usage = TextureUsage.TextureBinding | (blurred ? TextureUsage.StorageBinding : TextureUsage.RenderAttachment | TextureUsage.CopyDst),
                Dimension = TextureDimension.Dimension2D,
                Size = new Extent3D((uint)w, (uint)h, 1),
                Format = blurred ? BlurFormat(Format) : Format,
                MipLevelCount = 1,
                SampleCount = 1,
            };
            s.Texture = GpuBytes.Create(_api, _gpu.Device, &td);
            s.View = _api.TextureCreateView(s.Texture, null);
            var e = stackalloc BindGroupEntry[3];
            e[0] = new BindGroupEntry { Binding = 0, TextureView = s.View };
            e[1] = new BindGroupEntry { Binding = 1, Sampler = _sampler };
            e[2] = new BindGroupEntry { Binding = 2, Buffer = _blurParams, Size = ParamBytes };
            var d = new BindGroupDescriptor { Layout = _pipelines.BlurBindings, EntryCount = 3, Entries = e };
            s.BlurGroup = _api.DeviceCreateBindGroup(_gpu.Device, &d);
            s.ImageGroup = ImageGroup(s.View);
            s.IntoGroup = blurred ? IntoGroup(s.View) : null;
            _scratch[(w, h, n, blurred)] = s;
        }

        s.Used = _blurFrame;
        return s;
    }

    BindGroup* IntoGroup(TextureView* view)
    {
        var e = new BindGroupEntry { Binding = 0, TextureView = view };
        var d = new BindGroupDescriptor { Layout = _pipelines.IntoBindings, EntryCount = 1, Entries = &e };
        return _api.DeviceCreateBindGroup(_gpu.Device, &d);
    }

    /// <summary>Gets how many scratch textures there are, and the bytes they take, for checks and measuring.</summary>
    /// <value>The number and the bytes.</value>
    internal (int Count, long Bytes) ScratchHeld
    {
        get
        {
            long bytes = 0;
            foreach (var (w, h, _, blurred) in _scratch.Keys)
            {
                bytes += GpuBytes.Bytes((uint)w, (uint)h, 1, blurred ? BlurFormat(Format) : Format, 1);
            }

            return (_scratch.Count, bytes);
        }
    }

    /// <summary>
    /// Lets go of what the last frame did without, or, as <paramref name="all"/> says, of all that the next frame can make
    /// again, and has the device free it now, as no frame may come for a while.
    /// </summary>
    /// <param name="all">Whether the last frame's go too.</param>
    internal void LetGo(bool all)
    {
        if (Stale || _scratch.Count == 0)
        {
            return;
        }

        TrimScratch(all ? -1 : 0);
        _gpu.Ext.DevicePoll(_gpu.Device, false, null);
    }

    /// <summary>Lets go of the scratch textures not used for more than <paramref name="frames"/> frames.</summary>
    void TrimScratch(int frames)
    {
        foreach (var (key, s) in _scratch)
        {
            if (_blurFrame - s.Used > frames)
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
        if (s.IntoGroup != null)
        {
            _api.BindGroupRelease(s.IntoGroup);
            s.IntoGroup = null;
        }

        if (s.GlassGroup != null)
        {
            _api.BindGroupRelease(s.GlassGroup);
            s.GlassGroup = null;
        }

        _api.TextureViewRelease(s.View);
        GpuBytes.Releasing(_api, s.Texture);
        _api.TextureDestroy(s.Texture);
        _api.TextureRelease(s.Texture);
        _scratchSpare.Push(s);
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
    /// times its radius for the blur to reach in from.
    /// </summary>
    static (int X, int Y, int W, int H) Region(Scene scene, in BackdropPrim bd, int vw, int vh)
    {
        var cover = Cover.None;
        return cover.Add(scene, in bd.Shape) ? Region(in cover, 3 * bd.Radius, vw, vh) : default;
    }

    /// <summary>A box by its edges, which grows to hold others.</summary>
    struct Box
    {
        public float X0, Y0, X1, Y1;

        public static readonly Box None = new() { X0 = float.MaxValue, Y0 = float.MaxValue, X1 = float.MinValue, Y1 = float.MinValue };

        public readonly float Width => X1 - X0;
        public readonly float Height => Y1 - Y0;
        public readonly bool IsEmpty => X1 <= X0 || Y1 <= Y0;

        public void Add(in Box b) =>
            (X0, Y0, X1, Y1) = (MathF.Min(X0, b.X0), MathF.Min(Y0, b.Y0), MathF.Max(X1, b.X1), MathF.Max(Y1, b.Y1));

        public readonly Box Inside(in Box b) =>
            new() { X0 = MathF.Max(X0, b.X0), Y0 = MathF.Max(Y0, b.Y0), X1 = MathF.Min(X1, b.X1), Y1 = MathF.Min(Y1, b.Y1) };
    }

    /// <summary>
    /// What shapes cover in the window: the box around what of them is seen, and the most it can become as they slide into
    /// view, which is all of them and no more than what clips them.
    /// </summary>
    struct Cover
    {
        public Box Seen, Whole, Clip;

        public static readonly Cover None = new() { Seen = Box.None, Whole = Box.None, Clip = Box.None };

        public readonly float MostWidth => MathF.Min(Whole.Width, Clip.Width);
        public readonly float MostHeight => MathF.Min(Whole.Height, Clip.Height);

        public void Add(in Cover c)
        {
            Seen.Add(in c.Seen);
            Whole.Add(in c.Whole);
            Clip.Add(in c.Clip);
        }

        /// <summary>Adds a shape: its bounds as its layer draws them, inside its content mask. False, adding nothing, if none of it is seen.</summary>
        public bool Add(Scene scene, in QuadPrim shape)
        {
            var whole = BoxOf(in shape, in scene.Layers[shape.Layer]);
            var m = shape.ContentMask;
            var clip = new Box { X0 = m.Origin.X, Y0 = m.Origin.Y, X1 = m.Origin.X + m.Size.Width, Y1 = m.Origin.Y + m.Size.Height };
            var seen = whole.Inside(in clip);
            if (seen.IsEmpty)
            {
                return false;
            }

            Add(new Cover { Seen = seen, Whole = whole, Clip = clip });
            return true;
        }
    }

    /// <summary>The box in the window around a shape, as its layer draws it.</summary>
    static Box BoxOf(in QuadPrim shape, in LayerPrim l)
    {
        var b = shape.Bounds;
        var whole = Box.None;
        for (int c = 0; c < 4; c++)
        {
            float px = (c & 1) == 0 ? b.Origin.X : b.Origin.X + b.Size.Width;
            float py = (c & 2) == 0 ? b.Origin.Y : b.Origin.Y + b.Size.Height;
            float wx = px * l.M11 + py * l.M21 + l.M31, wy = px * l.M12 + py * l.M22 + l.M32;
            whole.Add(new Box { X0 = wx, Y0 = wy, X1 = wx, Y1 = wy });
        }

        return whole;
    }

    /// <summary>
    /// What is read of the target for shapes that cover <paramref name="of"/>: what is seen of them grown by
    /// <paramref name="reach"/>, inside the target, and then to one of a few sizes, as each size has scratch textures of its own.
    /// </summary>
    static (int X, int Y, int W, int H) Region(in Cover of, float reach, int vw, int vh)
    {
        int left = Math.Max(0, (int)MathF.Floor(of.Seen.X0 - reach)), top = Math.Max(0, (int)MathF.Floor(of.Seen.Y0 - reach));
        int right = Math.Min(vw, (int)MathF.Ceiling(of.Seen.X1 + reach)), bottom = Math.Min(vh, (int)MathF.Ceiling(of.Seen.Y1 + reach));
        if (right <= left || bottom <= top)
        {
            return default;
        }

        int w = Side(right - left, of.MostWidth + 2 * reach, vw), h = Side(bottom - top, of.MostHeight + 2 * reach, vh);
        return (Math.Clamp(left, 0, vw - w), Math.Clamp(top, 0, vh - h), w, h);
    }

    /// <summary>
    /// A side for a region that needs <paramref name="needed"/> pixels now and never more than <paramref name="most"/>. What
    /// slides into view goes through halves of its whole side, so it passes few sizes and one that stays half out of view costs
    /// at most twice what it needs. What grows goes by steps of 32 px, or of a sixteenth to an eighth of a large side.
    /// </summary>
    internal static int Side(int needed, float most, int target)
    {
        int whole = Math.Max(needed, (int)MathF.Ceiling(MathF.Min(most + 0.5f, target)));
        int step = Math.Max(32, 1 << BitOperations.Log2((uint)Math.Max(1, whole / 8)));
        int side = (whole + step - 1) & -step;
        for (int half = Half(side); half >= needed && half < side; half = Half(side))
        {
            side = half;
        }

        return Math.Min(side, target);

        static int Half(int side) => (side / 2 + 31) & ~31;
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

        var from = Copied(enc, target, blur.X, blur.Y, blur.W, blur.H, 0);
        var pass = BeginBlurs(enc);
        var blurred = Blurred(pass, from, blur.W, blur.H, blur.Factor, blur.Sigma, 0, ref slot);
        EndBlurs(pass);
        return blurred.ImageGroup;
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
    Scratch Copied(CommandEncoder* enc, Texture* target, int x, int y, int w, int h, int n)
    {
        Scratch? to = null;
        for (int i = 0; i < _underCount; i++)
        {
            if (_under[i].Texture != null)
            {
                to = Laid(enc, _under[i].Texture, x, y, w, h, n, to);
            }
        }

        return Laid(enc, target, x, y, w, h, n, to);
    }

    /// <summary>Copies a region of a level into scratch texture <paramref name="n"/>, or draws it over what is there.</summary>
    Scratch Laid(CommandEncoder* enc, Texture* level, int x, int y, int w, int h, int n, Scratch? over)
    {
        if (over == null)
        {
            return Copy(enc, level, x, y, w, h, n);
        }

        var from = Copy(enc, level, x, y, w, h, LevelScratch);
        var ca = new RenderPassColorAttachment { View = over.View, LoadOp = LoadOp.Load, StoreOp = StoreOp.Store };
        var rp = new RenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &ca };
        var pass = _api.CommandEncoderBeginRenderPass(enc, &rp);
        _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(PipelineKind.Lay, curves: false));
        _api.RenderPassEncoderSetBindGroup(pass, 0, from.ImageGroup, 0, null);
        _api.RenderPassEncoderDraw(pass, 3, 1, 0, 0);
        _api.RenderPassEncoderEnd(pass);
        _api.RenderPassEncoderRelease(pass);
        return over;
    }

    Scratch Copy(CommandEncoder* enc, Texture* target, int x, int y, int w, int h, int n)
    {
        var to = ScratchOf(w, h, n, blurred: false);
        var src = new ImageCopyTexture { Texture = target, Origin = new Origin3D((uint)x, (uint)y, 0), Aspect = TextureAspect.All };
        var dst = new ImageCopyTexture { Texture = to.Texture, Aspect = TextureAspect.All };
        var size = new Extent3D((uint)w, (uint)h, 1);
        _api.CommandEncoderCopyTextureToTexture(enc, &src, &dst, &size);
        return to;
    }

    /// <summary>Begins the one pass that makes all the blurs of a break between two of the frame's render passes.</summary>
    ComputePassEncoder* BeginBlurs(CommandEncoder* enc) => _api.CommandEncoderBeginComputePass(enc, null);

    void EndBlurs(ComputePassEncoder* pass)
    {
        _api.ComputePassEncoderEnd(pass);
        _api.ComputePassEncoderRelease(pass);
    }

    /// <summary>
    /// Shrink <paramref name="from"/> by <paramref name="factor"/> into scratch textures <paramref name="n"/>, and blur the
    /// result across into texture <paramref name="n"/> + 1 of its size and down into <paramref name="n"/>.
    /// </summary>
    Scratch Blurred(ComputePassEncoder* pass, Scratch from, int w, int h, int factor, float sigma, int n, ref int slot)
    {
        for (int left = factor; left > 1;)
        {
            int step = left >= 4 ? 4 : 2;
            int nw = (w + step - 1) / step, nh = (h + step - 1) / step;
            var to = ScratchOf(nw, nh, n, blurred: true);
            BlurStep(pass, PipelineKind.BlurBox, from, to, w, h, nw, nh, slot++, halfStep: step / 2);
            (from, w, h) = (to, nw, nh);
            left /= step;
        }

        var across = ScratchOf(w, h, n + 1, blurred: true);
        BlurStep(pass, PipelineKind.BlurGauss, from, across, w, h, w, h, slot++, sigma: sigma, dx: 1);
        var down = ScratchOf(w, h, n, blurred: true);
        BlurStep(pass, PipelineKind.BlurGauss, across, down, w, h, w, h, slot++, sigma: sigma, dy: 1);
        return down;
    }

    /// <summary>The most samples a Gaussian takes to each side.</summary>
    internal const int MostTaps = 28;

    /// <summary>
    /// Works out a Gaussian's samples to one side, out to three widths or as far as they reach: how far each lies, and what it
    /// weighs. Each takes two texels, where their weights put it between them. Returns how many there are.
    /// </summary>
    internal static int Taps(float sigma, Span<Vector2> taps, out float least)
    {
        int n = Math.Min((int)MathF.Ceiling(3 * sigma), 2 * taps.Length), count = 0;
        float total = 1;
        for (int k = 1; k <= n; k += 2)
        {
            float a = MathF.Exp(-k * k / (2 * sigma * sigma));
            float b = k + 1 <= n ? MathF.Exp(-(k + 1) * (k + 1) / (2 * sigma * sigma)) : 0;
            taps[count++] = new Vector2(((k * a) + ((k + 1) * b)) / (a + b), a + b);
            total += 2 * (a + b);
        }

        for (int i = 0; i < count; i++)
        {
            taps[i].Y /= total;
        }

        least = 1 / total;
        return count;
    }

    /// <summary>
    /// One step of a blur: <paramref name="from"/>, <paramref name="w"/> by <paramref name="h"/> texels, sampled into all of
    /// <paramref name="to"/>, <paramref name="tw"/> by <paramref name="th"/>.
    /// </summary>
    void BlurStep(ComputePassEncoder* pass, PipelineKind kind, Scratch from, Scratch to, int w, int h, int tw, int th, int slot, int halfStep = 0, float sigma = 0, float dx = 0, float dy = 0)
    {
        var p = (float*)(_paramData + slot * ParamStride);
        p[0] = 1f / w;
        p[1] = 1f / h;
        p[2] = halfStep;
        p[4] = dx;
        p[5] = dy;
        if (halfStep == 0)
        {
            ((uint*)p)[6] = (uint)Taps(sigma, new Span<Vector2>(p + 8, MostTaps), out p[3]);
        }

        _api.ComputePassEncoderSetPipeline(pass, _pipelines.Blur(kind));
        uint dynamic = (uint)(slot * ParamStride);
        _api.ComputePassEncoderSetBindGroup(pass, 0, from.BlurGroup, 1, &dynamic);
        _api.ComputePassEncoderSetBindGroup(pass, 1, to.IntoGroup, 0, null);
        _api.ComputePassEncoderDispatchWorkgroups(pass, (uint)(tw + 7) / 8, (uint)(th + 7) / 8, 1);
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
