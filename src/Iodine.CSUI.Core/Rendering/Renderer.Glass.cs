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

    /// <summary>The most pieces of a group that are looked at for whether each can be drawn alone.</summary>
    const int MostAlone = 16;

    /// <summary>How far from a piece's outline, in logical pixels, its edge draws anything but shadow.</summary>
    const float EdgeReach = 1.5f;

    QuadPrim[] _glassQuads = [];
    Pictures[] _pictures = [];

    /// <summary>
    /// What a group of glass shows of the target: a region of it, blurred <see cref="Soft"/> pixels wide for the rim to bend
    /// and the middle to show, <see cref="Frost"/> wide for the frost, and <see cref="Wide"/> for what large glass takes on
    /// from far around. A group may use another's pictures.
    /// </summary>
    struct Pictures
    {
        public Cover Cover;
        public float Soft, Frost, Wide;
        public int X, Y, W, H, Of;
        public nint Group;

        /// <summary>The first of the shapes the group is drawn with, how many it has, and whether each is a piece drawn alone.</summary>
        public int First, Count;
        public bool Alone, Shadowed;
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
            _pipelines.PrepareGlass(scene.HasCurves);
            slots += PrepareGlass(scene, readable);
        }

        if (slots > 0)
        {
            EnsureBlur(slots);
        }

        return backdrops;
    }

    int PrepareGlass(Scene scene, bool readable)
    {
        int pieces = scene.GlassCount, groups = scene.GlassGroupCount;
        if (_glassQuads.Length < 2 * pieces + groups)
        {
            _glassQuads = new QuadPrim[Math.Max(16, 2 * (2 * pieces + groups))];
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
        int shapes = pieces;
        for (int i = 0; i < groups; i++)
        {
            ref var of = ref _pictures[i];
            var whole = Measure(scene, i, first, readable, ref of);
            int alone = _shortcuts ? Alone(scene, in scene.SortedGlassGroups[i], in whole, _glassQuads.AsSpan(shapes)) : 0;
            (of.First, of.Count, of.Alone) = (shapes, Math.Max(alone, 1), alone > 0);
            if (alone == 0)
            {
                _glassQuads[shapes] = whole;
            }

            shapes += of.Count;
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
            ref readonly var of = ref _pictures[i];
            ref readonly var from = ref _pictures[of.Of];
            foreach (ref var shape in _glassQuads.AsSpan(of.First, of.Count))
            {
                shape.Background = new Rgba(from.X, from.Y, from.W, from.H);
            }
        }

        fixed (QuadPrim* p = _glassQuads)
        {
            _api.QueueWriteBuffer(_gpu.Queue, _quads.Buffer, first * (ulong)sizeof(QuadPrim), p, (nuint)(shapes * sizeof(QuadPrim)));
        }

        return slots;
    }

    /// <summary>The rectangle a group is drawn in, its shadow included, and the box in the window its pieces cover.</summary>
    static QuadPrim Measure(Scene scene, int index, uint firstPiece, bool readable, ref Pictures of)
    {
        ref readonly var group = ref scene.SortedGlassGroups[index];
        of = new Pictures { Of = index, Cover = Cover.None };
        if (group.Count == 0)
        {
            return default;
        }

        ref readonly var one = ref scene.SortedGlass[group.First];
        float large = 0, longest = 0, scale = one.Scale;
        for (int i = group.First; i < group.First + group.Count; i++)
        {
            ref readonly var shape = ref scene.SortedGlass[i].Shape;
            if (!of.Cover.Add(scene, in shape))
            {
                continue;
            }

            float side = MathF.Min(shape.Bounds.Width, shape.Bounds.Height) * MathF.Sqrt(MathF.Abs(scene.Layers[shape.Layer].Transform.GetDeterminant()));
            longest = MathF.Max(longest, side / scale);
        }

        large = Math.Clamp((longest - 64) / 96, 0, 1);

        ref readonly var seen = ref of.Cover.Seen;
        if (seen.IsEmpty)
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

        of.Shadowed = !clear;
        float reach = clear ? 2 : ShadowReach(large) * scale;
        var bounds = new Bounds(seen.X0 - reach, seen.Y0 - reach, seen.Width + 2 * reach, seen.Height + 2 * reach);
        return new QuadPrim
        {
            Bounds = bounds.Intersect(new Bounds(0, 0, scene.ViewportDevice.Width, scene.ViewportDevice.Height)),
            BorderWidths = new Edges(group.Spacing, scale, 0, 0),
            Gradient = firstPiece + (uint)group.First,
            SideColors = (uint)group.Count,
            Shape = (QuadShape)(uint)look,
        };
    }

    /// <summary>
    /// Gives each piece of a group a shape of its own where they don't reach each other: one alone, or a row of them alike and
    /// further apart than the group's spacing. Each has the part of <paramref name="whole"/> that is nearer to it than to any
    /// other, where the group looks as that piece alone does, and holds in its content mask the box around its edge. Returns how
    /// many there are, or 0 if the group is drawn as one.
    /// </summary>
    static int Alone(Scene scene, in GlassGroup group, in QuadPrim whole, Span<QuadPrim> to)
    {
        if (group.Count is 0 or > MostAlone || whole.Bounds.Width <= 0 || whole.Bounds.Height <= 0)
        {
            return 0;
        }

        var pieces = scene.SortedGlass.AsSpan(group.First, group.Count);
        ref readonly var one = ref pieces[0].Shape;
        ref readonly var layer = ref scene.Layers[one.Layer];
        float scale = pieces[0].Scale, margin = EdgeReach * scale;
        float left = whole.Bounds.Origin.X, top = whole.Bounds.Origin.Y, right = left + whole.Bounds.Width, bottom = top + whole.Bounds.Height;
        if (group.Count == 1)
        {
            var box = IsEven(in layer) ? BoxOf(in one, in layer) : new Box { X0 = left, Y0 = top, X1 = right, Y1 = bottom };
            to[0] = Around(in whole, 0, in box, margin, left, right);
            return 1;
        }

        if (!IsEven(in layer))
        {
            return 0;
        }

        Span<Box> boxes = stackalloc Box[MostAlone];
        Span<int> order = stackalloc int[MostAlone];
        for (int i = 0; i < pieces.Length; i++)
        {
            ref readonly var q = ref pieces[i].Shape;
            ref readonly var l = ref scene.Layers[q.Layer];
            var box = BoxOf(in q, in l);
            if (l.M12 != 0 || l.M21 != 0 || l.M11 != layer.M11 || l.M22 != layer.M22 || l.Opacity != layer.Opacity || l.Clip != layer.Clip
                || q.ContentMask != one.ContentMask || q.CornerRadii != one.CornerRadii || q.CornerRadii != Corners.All(q.CornerRadii.TopLeft)
                || q.Bounds.Height != one.Bounds.Height || q.Bounds.Width < q.Bounds.Height || box.Y0 != BoxOf(in one, in layer).Y0)
            {
                return 0;
            }

            int at = i;
            for (; at > 0 && boxes[at - 1].X0 > box.X0; at--)
            {
                (boxes[at], order[at]) = (boxes[at - 1], order[at - 1]);
            }

            (boxes[at], order[at]) = (box, i);
        }

        for (int i = 1; i < pieces.Length; i++)
        {
            if (boxes[i].X0 - boxes[i - 1].X1 < group.Spacing + 2 * margin + 2)
            {
                return 0;
            }
        }

        int count = 0;
        for (int i = 0; i < pieces.Length; i++)
        {
            float from = i == 0 ? left : MathF.Max(left, MathF.Ceiling((boxes[i - 1].X1 + boxes[i].X0) / 2 - 0.5f));
            float until = i == pieces.Length - 1 ? right : MathF.Min(right, MathF.Ceiling((boxes[i].X1 + boxes[i + 1].X0) / 2 - 0.5f));
            if (from < until)
            {
                to[count++] = Around(in whole, order[i], in boxes[i], margin, from, until);
            }
        }

        return count;
    }

    /// <summary>
    /// Determines whether a layer draws a piece upright and by one scale, which is what the shader measures distances with, so
    /// that so many pixels from its box are as many from its outline.
    /// </summary>
    static bool IsEven(in LayerPrim l) => l.M12 == 0 && l.M21 == 0 && MathF.Abs(l.M11) == MathF.Abs(l.M22);

    /// <summary>The shape a piece is drawn alone with: its part of the group's rectangle, and the box around its edge inside that.</summary>
    static QuadPrim Around(in QuadPrim whole, int piece, in Box box, float margin, float from, float until)
    {
        float top = whole.Bounds.Origin.Y, bottom = top + whole.Bounds.Height;
        float x0 = Math.Clamp(MathF.Floor(box.X0 - margin), from, until), y0 = Math.Clamp(MathF.Floor(box.Y0 - margin), top, bottom);
        float x1 = Math.Clamp(MathF.Ceiling(box.X1 + margin), from, until), y1 = Math.Clamp(MathF.Ceiling(box.Y1 + margin), top, bottom);
        return whole with
        {
            Bounds = new Bounds(from, top, until - from, bottom - top),
            ContentMask = new Bounds(x0, y0, x1, y1),
            Gradient = whole.Gradient + (uint)piece,
            SideColors = 1,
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
            if (p.Soft < 0 || p.Cover.Seen.IsEmpty)
            {
                continue;
            }

            float reach = 3 * MathF.Max(p.Frost, p.Soft), area = Area(in p.Cover, reach);
            for (int j = start; j < i; j++)
            {
                ref var q = ref _pictures[j];
                if (q.Of != j || q.Frost != p.Frost || !Near(q.Soft, p.Soft) || !Near(q.Wide, p.Wide) || q.Cover.Seen.IsEmpty || q.Soft < 0)
                {
                    continue;
                }

                var both = p.Cover;
                both.Add(in q.Cover);
                if (Area(in both, reach) <= area + Area(in q.Cover, reach))
                {
                    (q.Cover, p.Of) = (both, j);
                    break;
                }
            }
        }

        for (int i = start; i < start + count; i++)
        {
            ref var p = ref _pictures[i];
            if (p.Of != i || p.Soft < 0 || p.Cover.Seen.IsEmpty)
            {
                continue;
            }

            (p.X, p.Y, p.W, p.H) = Region(in p.Cover, 3 * MathF.Max(p.Frost, p.Soft), vw, vh);
            slots += Steps(p.Soft) + Steps(p.Frost) + Steps(p.Wide, p.Frost);
        }

        return slots;
    }

    static float Area(in Cover of, float reach) => (of.MostWidth + 2 * reach) * (of.MostHeight + 2 * reach);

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

            Copied(enc, target, p.X, p.Y, p.W, p.H, n);
            n += GlassScratch;
        }

        var blurs = ended ? BeginBlurs(enc) : null;
        for (int i = batch.Start, n = 0; i < end; i++)
        {
            ref var p = ref _pictures[i];
            if (p.Of != i || p.W <= 0)
            {
                continue;
            }

            var under = ScratchOf(p.W, p.H, n, blurred: false);
            var frost = under;
            var wide = under;
            if (p.Frost >= 0.5f)
            {
                Shrink(p.Frost, out int factor, out float sigma);
                frost = Blurred(blurs, under, p.W, p.H, factor, sigma, n + 1, ref slot);
                wide = frost;
            }

            if (p.Wide >= 0.5f)
            {
                Further(p.Wide, p.Frost, out int shrunk, out int more, out float sigma);
                wide = Blurred(blurs, frost, (p.W + shrunk - 1) / shrunk, (p.H + shrunk - 1) / shrunk, more, sigma, n + 5, ref slot);
            }

            if (p.Soft >= 0.5f)
            {
                Shrink(p.Soft, out int factor, out float sigma);
                under = Blurred(blurs, under, p.W, p.H, factor, sigma, n + 3, ref slot);
            }

            p.Group = (nint)GlassGroupOf(under, frost, wide);
            n += GlassScratch;
        }

        if (ended)
        {
            EndBlurs(blurs);
            pass = Resume(enc, view);
        }

        nint bound = 0;
        uint first = (uint)(scene.QuadCount + scene.BackdropCount);
        for (int i = batch.Start; i < end; i++)
        {
            ref readonly var p = ref _pictures[i];
            if (p.Cover.Seen.IsEmpty)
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

            for (uint shape = first + (uint)p.First; shape < first + (uint)(p.First + p.Count); shape++)
            {
                if (!p.Alone)
                {
                    DrawPart(PipelineKind.Glass, 4, shape, ref stats);
                    continue;
                }

                if (p.Shadowed)
                {
                    DrawPart(PipelineKind.GlassShadow, FramePoints, shape, ref stats);
                }

                DrawPart(PipelineKind.GlassEdge, FramePoints, shape, ref stats);
                DrawPart(PipelineKind.GlassMiddle, 4, shape, ref stats);
            }
        }

        void DrawPart(PipelineKind kind, uint points, uint shape, ref GpuFrameStats stats)
        {
            _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(kind, scene.HasCurves));
            _api.RenderPassEncoderDraw(pass, points, 1, 0, shape);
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
        if (under.GlassGroup == null || under.GlassFrost != frost.Made || under.GlassWide != wide.Made)
        {
            if (under.GlassGroup != null)
            {
                _api.BindGroupRelease(under.GlassGroup);
            }

            under.GlassGroup = GlassGroupOf(under.View, frost.View, wide.View);
            under.GlassFrost = frost.Made;
            under.GlassWide = wide.Made;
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
