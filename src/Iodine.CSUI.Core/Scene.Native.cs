using System.Numerics;

namespace Iodine.CSUI;

/// <summary>Represents a view of the system's own in a scene: something the app hosts, or the system's glass.</summary>
/// <remarks>
/// The scene doesn't draw it. It says where the view lies and what is drawn above it, and the window has the system show it
/// there, between two of its own surfaces.
/// </remarks>
internal struct NativePrim
{
    /// <summary>Represents the view, which stays the same object from frame to frame.</summary>
    public NativeItem Item;

    /// <summary>Represents the view that holds this one, for glass in a group; <see langword="null"/> outside one.</summary>
    public NativeItem? Group;

    /// <summary>Represents where the view lies, in device pixels in its layer's space.</summary>
    public Bounds Bounds;

    /// <summary>Represents the part of the window the view may show in, in device pixels.</summary>
    public Bounds ContentMask;

    /// <summary>Represents the radius of each corner of the view; below 0 for a continuous corner.</summary>
    public Corners CornerRadii;

    /// <summary>Represents the index of the layer the view is drawn through, whose transform, opacity and clip are the view's.</summary>
    public int Layer;

    /// <summary>Represents the level the view lies under: what the scene draws there and above covers it.</summary>
    /// <remarks><see cref="Scene.Finish"/> sets it.</remarks>
    public int Level;
}

internal sealed partial class Scene
{
    /// <summary>
    /// The bits of a draw order that count within a level. While a scene is painted the bits above them are the level; when
    /// it is finished the orders are made dense again, for the sort.
    /// </summary>
    const int LevelShift = 22;

    NativePrim[] _natives = [];
    uint[] _nativeOrders = [], _levelTop = [], _levelEnd = [];
    int[] _levelBatch = [], _levelInto = [];
    int _nativeCount;
    bool _hosts;

    /// <summary>Gets the system's views in the scene, those further down first.</summary>
    /// <value>The views inserted since <see cref="Begin"/>, in the order they lie once <see cref="Finish"/> has run.</value>
    public ReadOnlySpan<NativePrim> Natives => _natives.AsSpan(0, _nativeCount);

    /// <summary>Gets the number of levels the scene is drawn in.</summary>
    /// <value>1 for the window's own surface, and one more for each layer of the system's views that others lie above.</value>
    /// <remarks>
    /// The views of level <c>n</c> lie above everything drawn at the levels before <c>n</c> and under everything drawn at
    /// <c>n</c>. A level may draw nothing.
    /// </remarks>
    public int LevelCount { get; private set; } = 1;

    /// <summary>Gets the first batch of a level.</summary>
    /// <param name="level">The level, from 0; <see cref="LevelCount"/> gives the end of the last one.</param>
    /// <returns>The index in <see cref="Batches"/>.</returns>
    public int LevelStart(int level) => level == 0 ? 0 : level >= LevelCount ? Batches.Count : _levelBatch[level];

    /// <summary>Determines whether a level draws anything.</summary>
    /// <param name="level">The level, from 0.</param>
    /// <returns><see langword="true"/> if it has a batch; otherwise, <see langword="false"/>.</returns>
    public bool LevelDraws(int level) => LevelStart(level + 1) > LevelStart(level);

    /// <summary>Determines whether a level or one above it reads what was drawn before, so the level's target must be one that can be copied from.</summary>
    /// <param name="level">The level, from 0.</param>
    /// <returns><see langword="true"/> if a backdrop or glass is drawn there; otherwise, <see langword="false"/>.</returns>
    public bool LevelReads(int level)
    {
        for (int i = LevelStart(level); ReadsTarget && i < Batches.Count; i++)
        {
            if (Batches[i].Kind is PrimitiveKind.Backdrop or PrimitiveKind.Glass)
            {
                return true;
            }
        }

        return false;
    }

    void ClearNatives()
    {
        Array.Clear(_natives, 0, _nativeCount);
        _nativeCount = 0;
        _hosts = false;
        LevelCount = 1;
    }

    /// <summary>Adds one of the system's views to the current layer.</summary>
    /// <param name="item">The view.</param>
    /// <param name="bounds">Where it lies, in device pixels in the current layer's space.</param>
    /// <param name="mask">The part of the window it may show in, in device pixels.</param>
    /// <param name="radii">The radius of each corner.</param>
    /// <param name="group">The view that holds the glass of the group that is open, or <see langword="null"/> for a view alone.</param>
    /// <returns><see langword="true"/> if the view is in the scene; <see langword="false"/> if it is clipped away.</returns>
    /// <remarks>
    /// What was inserted before it lies under it, and what is inserted after it above it, where they overlap. The views of a
    /// group lie together, where its first one does.
    /// </remarks>
    public bool InsertNative(NativeItem item, in Bounds bounds, in Bounds mask, in Corners radii, NativeItem? group = null)
    {
        if (!Visible(bounds, mask, out var c))
        {
            return false;
        }

        uint order;
        if (group == null || _glassOpen < 0)
        {
            order = _grid.InsertLevel(c);
        }
        else
        {
            ref uint shared = ref _glassGroups[_glassOpen].Native;
            order = shared != 0 ? shared : shared = _grid.InsertLevel();
            _grid.Note(c, order);
        }

        if (_nativeCount == _natives.Length)
        {
            int n = Math.Max(8, _nativeCount * 2);
            Array.Resize(ref _natives, n);
            Array.Resize(ref _nativeOrders, n);
        }

        _nativeOrders[_nativeCount] = order;
        _natives[_nativeCount++] = new NativePrim { Item = item, Group = group, Bounds = bounds, ContentMask = mask, CornerRadii = Curved(radii), Layer = _layer };
        _hosts |= item.View != 0;
        return true;
    }

    /// <summary>Determines whether a view the app hosts, inserted before, lies where something is about to be drawn.</summary>
    /// <param name="bounds">The box to be drawn in, in device pixels in the current layer's space.</param>
    /// <returns><see langword="true"/> if one does, or may once a live layer moves; otherwise, <see langword="false"/>.</returns>
    public bool HostsUnder(in Bounds bounds)
    {
        if (!_hosts)
        {
            return false;
        }

        var here = ToWindow(bounds);
        for (int i = 0; i < _nativeCount; i++)
        {
            ref readonly var n = ref _natives[i];
            if (n.Item.View != 0 && (_liveDepth > 0 || IsLive(n.Layer) || Transform(n.Bounds, Layers[n.Layer].Transform).Intersect(n.ContentMask).Intersects(here)))
            {
                return true;
            }
        }

        return false;
    }

    bool IsLive(int layer)
    {
        for (; layer != 0; layer = _layerParent[layer])
        {
            if (_layerLive[layer] && !_layerStays[layer])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Put the views in order, count the levels, and make every draw order dense: the levels one after another, each as deep as it is.</summary>
    void SortNatives()
    {
        for (int i = 1; i < _nativeCount; i++)
        {
            var (prim, order) = (_natives[i], _nativeOrders[i]);
            int at = i;
            for (; at > 0 && _nativeOrders[at - 1] > order; at--)
            {
                (_natives[at], _nativeOrders[at]) = (_natives[at - 1], _nativeOrders[at - 1]);
            }

            (_natives[at], _nativeOrders[at]) = (prim, order);
        }

        int levels = (int)(_nativeOrders[_nativeCount - 1] >> LevelShift) + 1;
        if (_levelTop.Length < levels + 1)
        {
            (_levelTop, _levelEnd, _levelBatch, _levelInto) = (new uint[levels + 4], new uint[levels + 4], new int[levels + 4], new int[levels + 4]);
        }

        Array.Clear(_levelTop, 0, levels + 1);

        for (int kind = 0; kind < Kinds; kind++)
        {
            foreach (uint order in OrdersOf(kind))
            {
                ref uint top = ref _levelTop[(order >> LevelShift) + 1];
                top = Math.Max(top, (order & LevelMask) + 1);
            }
        }

        foreach (ref var group in _glassGroups.AsSpan(0, _glassGroupCount))
        {
            ref uint top = ref _levelTop[(group.Order >> LevelShift) + 1];
            top = Math.Max(top, (group.Order & LevelMask) + 1);
        }

        for (int level = 1; level <= levels; level++)
        {
            _levelTop[level] += _levelTop[level - 1];
        }

        for (int kind = 0; kind < Kinds; kind++)
        {
            foreach (ref uint order in OrdersOf(kind))
            {
                order = _levelTop[order >> LevelShift] + (order & LevelMask);
            }
        }

        foreach (ref var group in _glassGroups.AsSpan(0, _glassGroupCount))
        {
            group.Order = _levelTop[group.Order >> LevelShift] + (group.Order & LevelMask);
        }

        MergeLevels(levels);
    }

    /// <summary>
    /// Draw a level together with the one below it if none of its views lies over anything that one draws. What raises the
    /// floor, as a live layer or a group of glass does, puts views that meet nothing at a level of their own, and each level
    /// drawn costs a surface as large as the window.
    /// </summary>
    void MergeLevels(int levels)
    {
        LevelCount = 1;
        (_levelInto[0], _levelEnd[0]) = (0, _levelTop[1]);
        uint from = 0;
        int next = 0;
        for (int level = 1; level < levels; level++)
        {
            uint start = (uint)level << LevelShift;
            bool covers = level == 1;
            for (; next < _nativeCount && _nativeOrders[next] == start; next++)
            {
                ref readonly var n = ref _natives[next];
                covers = covers || IsLive(n.Layer)
                    || _grid.Meets(Transform(n.Bounds, Layers[n.Layer].Transform).Intersect(n.ContentMask), from, start);
            }

            if (covers)
            {
                LevelCount++;
                from = start;
            }

            _levelInto[level] = LevelCount - 1;
            _levelEnd[LevelCount - 1] = _levelTop[level + 1];
        }

        for (int i = 0; i < _nativeCount; i++)
        {
            _natives[i].Level = _levelInto[_nativeOrders[i] >> LevelShift];
        }
    }

    const uint LevelMask = (1u << LevelShift) - 1;

    /// <summary>The level a dense draw order is in, no lower than <paramref name="from"/>, noting where the levels passed begin.</summary>
    int LevelOf(uint order, int from)
    {
        while (order >= _levelEnd[from] && from + 1 < LevelCount)
        {
            _levelBatch[++from] = Batches.Count;
        }

        return from;
    }

    Span<uint> OrdersOf(int kind) => kind switch
    {
        0 => _shadows.Unsorted,
        1 => _quads.Unsorted,
        2 => _sprites.Unsorted,
        3 => _colorSprites.Unsorted,
        4 => _images.Unsorted,
        5 => _backdrops.Unsorted,
        _ => default,
    };
}
