using Silk.NET.WebGPU;

namespace Iodine.CSUI.Rendering;

internal sealed unsafe partial class SceneRenderer
{
    /// <summary>How wide the frost of regular glass is blurred, in logical pixels.</summary>
    const float FrostRadius = 14;

    /// <summary>How wide what shows through the largest regular glass is blurred besides, and what shows through any clear glass.</summary>
    const float LargeRadius = 7, ClearRadius = 1.2f;

    /// <summary>How wide what large glass takes on from far around is blurred, as a share of its shorter side.</summary>
    const float WideShare = 0.25f, WideAtMost = 100;

    /// <summary>The scratch textures one group's pictures may take: a copy of the target, its frost, the wide one and the soft one, two of each.</summary>
    const int GlassScratch = 7;

    QuadPrim[] _glassQuads = [];
    Pictures[] _pictures = [];

    /// <summary>
    /// What a group of glass shows of the target: a region of it, blurred <see cref="Soft"/> pixels wide for the rim to bend
    /// and the middle to show, <see cref="Frost"/> wide for the frost, and <see cref="Wide"/> for what large glass takes on
    /// from far around. A group may use another's pictures.
    /// </summary>
    struct Pictures
    {
        public float X0, Y0, X1, Y1, Soft, Frost, Wide;
        public int X, Y, W, H, Of;
        public nint Group;
    }

    /// <summary>
    /// Works out where the scene's backdrops and glass get what they show from, and readies the passes that make it. Returns
    /// whether the target is read at all.
    /// </summary>
    bool PrepareUnder(Scene scene, bool readable)
    {
        int slots = readable && scene.BackdropCount > 0 ? PrepareBackdrops(scene) : 0;
        bool backdrops = slots > 0;
        if (scene.GlassGroupCount > 0)
        {
            slots += PrepareGlass(scene, readable);
        }

        if (readable && scene.LevelCount > 1)
        {
            slots += (scene.BackdropCount + scene.GlassGroupCount) * (scene.LevelCount - 1);
        }

        if (slots > 0)
        {
            _blurFrame++;
            EnsureBlur(slots);
            TrimScratch();
        }

        return backdrops;
    }

    int PrepareGlass(Scene scene, bool readable)
    {
        int pieces = scene.GlassCount, groups = scene.GlassGroupCount;
        if (_glassQuads.Length < pieces + groups)
        {
            _glassQuads = new QuadPrim[Math.Max(16, 2 * (pieces + groups))];
        }

        if (_pictures.Length < groups)
        {
            _pictures = new Pictures[Math.Max(8, 2 * groups)];
        }

        uint first = (uint)(scene.QuadCount + scene.BackdropCount);
        for (int i = 0; i < pieces; i++)
        {
            _glassQuads[i] = scene.SortedGlass[i].Shape;
        }

        var vp = scene.ViewportDevice;
        for (int i = 0; i < groups; i++)
        {
            _glassQuads[pieces + i] = Measure(scene, i, first, readable, ref _pictures[i]);
        }

        int slots = 0;
        foreach (var batch in scene.Batches)
        {
            if (batch.Kind == PrimitiveKind.Glass)
            {
                slots += Share(batch.Start, batch.Count, (int)vp.Width, (int)vp.Height);
            }
        }

        for (int i = 0; i < groups; i++)
        {
            ref readonly var from = ref _pictures[_pictures[i].Of];
            _glassQuads[pieces + i].Background = new Rgba(from.X, from.Y, from.W, from.H);
        }

        fixed (QuadPrim* p = _glassQuads)
        {
            _api.QueueWriteBuffer(_gpu.Queue, _quads.Buffer, first * (ulong)sizeof(QuadPrim), p, (nuint)((pieces + groups) * sizeof(QuadPrim)));
        }

        return slots;
    }

    /// <summary>The rectangle a group is drawn in, its shadow included, and the box in the window its pieces cover.</summary>
    static QuadPrim Measure(Scene scene, int index, uint firstPiece, bool readable, ref Pictures of)
    {
        ref readonly var group = ref scene.SortedGlassGroups[index];
        of = new Pictures { Of = index, X0 = float.MaxValue, Y0 = float.MaxValue, X1 = float.MinValue, Y1 = float.MinValue };
        if (group.Count == 0)
        {
            return default;
        }

        ref readonly var one = ref scene.SortedGlass[group.First];
        float large = 0, longest = 0, scale = one.Scale;
        for (int i = group.First; i < group.First + group.Count; i++)
        {
            ref readonly var shape = ref scene.SortedGlass[i].Shape;
            if (!Covered(scene, in shape, out float x0, out float y0, out float x1, out float y1))
            {
                continue;
            }

            (of.X0, of.Y0, of.X1, of.Y1) = (MathF.Min(of.X0, x0), MathF.Min(of.Y0, y0), MathF.Max(of.X1, x1), MathF.Max(of.Y1, y1));
            float side = MathF.Min(shape.Bounds.Width, shape.Bounds.Height) * MathF.Sqrt(MathF.Abs(scene.Layers[shape.Layer].Transform.GetDeterminant()));
            longest = MathF.Max(longest, side / scale);
        }

        large = Math.Clamp((longest - 64) / 96, 0, 1);

        if (of.X1 <= of.X0)
        {
            return default;
        }

        var look = readable ? one.Look : one.Look | GlassLook.Solid;
        bool clear = (look & GlassLook.Clear) != 0;
        if ((look & GlassLook.Solid) == 0)
        {
            (of.Soft, of.Frost, of.Wide) = clear
                ? (ClearRadius * scale, 0, 0)
                : (LargeRadius * large * scale, FrostRadius * scale, large > 0 ? MathF.Min(WideShare * longest, WideAtMost) * scale : 0);
        }
        else
        {
            of.Soft = -1;
        }

        float reach = clear ? 2 : ShadowReach(large) * scale;
        var bounds = new Bounds(of.X0 - reach, of.Y0 - reach, of.X1 - of.X0 + 2 * reach, of.Y1 - of.Y0 + 2 * reach);
        return new QuadPrim
        {
            Bounds = bounds.Intersect(new Bounds(0, 0, scene.ViewportDevice.Width, scene.ViewportDevice.Height)),
            BorderWidths = new Edges(group.Spacing, scale, 0, 0),
            Gradient = firstPiece + (uint)group.First,
            SideColors = (uint)group.Count,
            Shape = (QuadShape)(uint)look,
        };
    }

    /// <summary>How far outside regular glass its shadow is seen, in logical pixels: what the shader gives it.</summary>
    internal static float ShadowReach(float large) => 8 + 2.2f * (3 + 12 * large);

    /// <summary>
    /// Lets groups drawn one after another with nothing between use one copy of the target where that takes no more pixels
    /// than a copy for each: the buttons of a bar, say. Returns how many passes their blurs take.
    /// </summary>
    int Share(int start, int count, int vw, int vh)
    {
        int slots = 0;
        for (int i = start; i < start + count; i++)
        {
            ref var p = ref _pictures[i];
            if (p.Soft < 0 || p.X1 <= p.X0)
            {
                continue;
            }

            float reach = 3 * MathF.Max(p.Frost, p.Soft), area = (p.X1 - p.X0 + 2 * reach) * (p.Y1 - p.Y0 + 2 * reach);
            for (int j = start; j < i; j++)
            {
                ref var q = ref _pictures[j];
                if (q.Of != j || q.Frost != p.Frost || !Near(q.Soft, p.Soft) || !Near(q.Wide, p.Wide) || q.X1 <= q.X0 || q.Soft < 0)
                {
                    continue;
                }

                float x0 = MathF.Min(p.X0, q.X0), y0 = MathF.Min(p.Y0, q.Y0), x1 = MathF.Max(p.X1, q.X1), y1 = MathF.Max(p.Y1, q.Y1);
                if ((x1 - x0 + 2 * reach) * (y1 - y0 + 2 * reach) <= area + (q.X1 - q.X0 + 2 * reach) * (q.Y1 - q.Y0 + 2 * reach))
                {
                    (q.X0, q.Y0, q.X1, q.Y1, p.Of) = (x0, y0, x1, y1, j);
                    break;
                }
            }
        }

        for (int i = start; i < start + count; i++)
        {
            ref var p = ref _pictures[i];
            if (p.Of != i || p.Soft < 0 || p.X1 <= p.X0)
            {
                continue;
            }

            (p.X, p.Y, p.W, p.H) = Region(p.X0, p.Y0, p.X1, p.Y1, 3 * MathF.Max(p.Frost, p.Soft), vw, vh);
            slots += Steps(p.Soft) + Steps(p.Frost) + Steps(p.Wide, p.Frost);
        }

        return slots;
    }

    static bool Near(float a, float b) => MathF.Abs(a - b) <= 0.05f * MathF.Max(a, b);

    /// <summary>The passes a picture blurred <paramref name="radius"/> wide takes when it is made from one blurred <paramref name="from"/> wide.</summary>
    static int Steps(float radius, float from)
    {
        if (radius < 0.5f)
        {
            return 0;
        }

        Further(radius, from, out _, out int more, out _);
        return BoxSteps(more) + 2;
    }

    /// <summary>
    /// What it takes to blur a picture that is <paramref name="from"/> wide already until it is <paramref name="radius"/> wide:
    /// how many times smaller it is, how many times smaller still to make it, and how wide to blur that.
    /// </summary>
    static void Further(float radius, float from, out int shrunk, out int more, out float sigma)
    {
        Shrink(from, out shrunk, out _);
        Shrink(MathF.Sqrt(MathF.Max(radius * radius - from * from, 1)) / shrunk, out more, out sigma);
    }

    static int Steps(float radius)
    {
        if (radius < 0.5f)
        {
            return 0;
        }

        Shrink(radius, out int factor, out _);
        return BoxSteps(factor) + 2;
    }

    /// <summary>Draws the groups of one batch, which lie apart: every picture they show is made in one break between two passes.</summary>
    RenderPassEncoder* DrawGlass(Scene scene, CommandEncoder* enc, RenderPassEncoder* pass, Texture* target, TextureView* view, PrimitiveBatch batch, ref int slot, ref GpuFrameStats stats)
    {
        int end = batch.Start + batch.Count;
        bool ended = false;
        for (int i = batch.Start, n = 0; i < end; i++)
        {
            ref var p = ref _pictures[i];
            if (p.Of != i || p.W <= 0)
            {
                continue;
            }

            if (!ended)
            {
                _api.RenderPassEncoderEnd(pass);
                _api.RenderPassEncoderRelease(pass);
                ended = true;
            }

            var under = Copied(enc, target, p.X, p.Y, p.W, p.H, n, ref slot);
            var frost = under;
            var wide = under;
            if (p.Frost >= 0.5f)
            {
                Shrink(p.Frost, out int factor, out float sigma);
                frost = Blurred(enc, under, p.W, p.H, factor, sigma, n + 1, ref slot);
                wide = frost;
            }

            if (p.Wide >= 0.5f)
            {
                Further(p.Wide, p.Frost, out int shrunk, out int more, out float sigma);
                wide = Blurred(enc, frost, (p.W + shrunk - 1) / shrunk, (p.H + shrunk - 1) / shrunk, more, sigma, n + 5, ref slot, keep: true);
            }

            if (p.Soft >= 0.5f)
            {
                Shrink(p.Soft, out int factor, out float sigma);
                under = Blurred(enc, under, p.W, p.H, factor, sigma, n + 3, ref slot);
            }

            p.Group = (nint)GlassGroupOf(under, frost, wide);
            n += GlassScratch;
        }

        if (ended)
        {
            pass = Resume(enc, view);
        }

        _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(PipelineKind.Glass));
        nint bound = 0;
        uint first = (uint)(scene.QuadCount + scene.BackdropCount + scene.GlassCount);
        for (int i = batch.Start; i < end; i++)
        {
            ref readonly var p = ref _pictures[i];
            if (p.X1 <= p.X0)
            {
                continue;
            }

            nint group = _pictures[p.Of].Group;
            if (group == 0)
            {
                group = (nint)NoPictures();
            }

            if (group != bound)
            {
                _api.RenderPassEncoderSetBindGroup(pass, 1, (BindGroup*)group, 0, null);
                bound = group;
            }

            _api.RenderPassEncoderDraw(pass, 4, 1, 0, first + (uint)i);
            stats.DrawCalls++;
        }

        _api.RenderPassEncoderSetBindGroup(pass, 1, _noImage.BindGroup, 0, null);
        return pass;
    }

    BindGroup* _noPictures;

    /// <summary>What glass that shows nothing of the target is drawn with.</summary>
    BindGroup* NoPictures() => _noPictures != null ? _noPictures : _noPictures = GlassGroupOf(_noImage.View, _noImage.View, _noImage.View);

    BindGroup* GlassGroupOf(Scratch under, Scratch frost, Scratch wide)
    {
        if (under.GlassGroup == null || under.GlassFrost != frost || under.GlassWide != wide)
        {
            if (under.GlassGroup != null)
            {
                _api.BindGroupRelease(under.GlassGroup);
            }

            under.GlassGroup = GlassGroupOf(under.View, frost.View, wide.View);
            under.GlassFrost = frost;
            under.GlassWide = wide;
        }

        return under.GlassGroup;
    }

    BindGroup* GlassGroupOf(TextureView* under, TextureView* frost, TextureView* wide)
    {
        var e = stackalloc BindGroupEntry[3];
        e[0] = new BindGroupEntry { Binding = 0, TextureView = under };
        e[1] = new BindGroupEntry { Binding = 1, TextureView = frost };
        e[2] = new BindGroupEntry { Binding = 2, TextureView = wide };
        var d = new BindGroupDescriptor { Layout = _pipelines.GlassBindings, EntryCount = 3, Entries = e };
        return _api.DeviceCreateBindGroup(_gpu.Device, &d);
    }

    void DisposeGlass()
    {
        if (_noPictures != null)
        {
            _api.BindGroupRelease(_noPictures);
            _noPictures = null;
        }
    }
}
