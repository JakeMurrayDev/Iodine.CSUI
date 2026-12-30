using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Specifies how a piece of glass looks, as bits the shader reads.</summary>
[Flags]
internal enum GlassLook : uint
{
    /// <summary>Specifies regular glass in a light theme.</summary>
    Regular = 0,

    /// <summary>Specifies the clear variant.</summary>
    Clear = 1,

    /// <summary>Specifies the look for a dark theme.</summary>
    Dark = 2,

    /// <summary>Specifies a plain surface that nothing shows through, for someone who asked for less transparency.</summary>
    Solid = 4,

    /// <summary>Specifies a stronger surface with a border, for someone who asked for more contrast.</summary>
    Contrast = 8,
}

/// <summary>
/// Represents one piece of glass as the GPU reads it: a <see cref="QuadPrim"/> whose fields for a border and a gradient hold
/// what glass needs instead.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal record struct GlassPrim
{
    /// <summary>Represents the quad: its bounds, content mask, corner radii and layer are the glass's, and its background the tint.</summary>
    public QuadPrim Shape;

    /// <summary>Gets or sets the color the glass is tinted with, by its alpha.</summary>
    /// <value>The tint; transparent for none.</value>
    public Rgba Tint
    {
        readonly get => Shape.Background;
        set => Shape.Background = value;
    }

    /// <summary>Gets or sets how the glass looks.</summary>
    /// <value>The bits the shader reads.</value>
    public GlassLook Look
    {
        readonly get => (GlassLook)Shape.Gradient;
        set => Shape.Gradient = (uint)value;
    }

    /// <summary>Gets or sets the number of device pixels in a logical one, which the rim and the shadow are measured in.</summary>
    /// <value>The window's scale factor.</value>
    public float Scale
    {
        readonly get => Shape.BorderWidths.Top;
        set => Shape.BorderWidths.Top = value;
    }

    /// <summary>Gets or sets the light a press puts into the glass.</summary>
    /// <value>Where the finger is, in device pixels in the layer's space, and how strong the light is, from 0 to 1.</value>
    public (Point At, float Strength) Glow
    {
        readonly get => (new Point(Shape.BorderColor.R, Shape.BorderColor.G), Shape.BorderColor.B);
        set => Shape.BorderColor = new Rgba(value.At.X, value.At.Y, value.Strength, 0);
    }
}

/// <summary>Represents the pieces of glass drawn together, which flow into one another where they come near.</summary>
/// <param name="First">The index of the group's first piece in <see cref="Scene.SortedGlass"/>.</param>
/// <param name="Count">The number of pieces in the group.</param>
/// <param name="Spacing">How near two pieces come, in device pixels, before they reach for each other.</param>
internal readonly record struct GlassGroup(int First, int Count, float Spacing);

internal sealed partial class Scene
{
    struct GlassOpening
    {
        public uint Order;

        /// <summary>The draw order of the group's glass that the system draws, or 0 before it has any.</summary>
        public uint Native;
        public float Spacing;
        public int Around, Count;
    }

    readonly PrimList<GlassPrim> _glass = new();
    GlassOpening[] _glassGroups = [];
    int[] _glassGroupOf = [], _glassAt = [], _glassSorted = [];
    uint[] _glassOrders = [];
    int _glassGroupCount, _glassOpen = -1;

    /// <summary>Represents the pieces of glass, group by group, as <see cref="Finish"/> sorted them.</summary>
    /// <remarks>Only the first <see cref="GlassCount"/> entries are the scene's.</remarks>
    public GlassPrim[] SortedGlass = [];

    /// <summary>Represents the groups of glass in draw order, as <see cref="Finish"/> sorted them.</summary>
    /// <remarks>Only the first <see cref="GlassGroupCount"/> entries are the scene's.</remarks>
    public GlassGroup[] SortedGlassGroups = [];

    /// <summary>Gets the number of pieces of glass in the scene.</summary>
    /// <value>The number of pieces inserted since <see cref="Begin"/>.</value>
    public int GlassCount => _glass.Count;

    /// <summary>Gets the number of groups the scene's glass is drawn in, a piece alone being one.</summary>
    /// <value>The number of groups since <see cref="Begin"/> that got any glass, as one whose glass is all the system's gets none.</value>
    public int GlassGroupCount { get; private set; }

    /// <summary>Gets a value indicating whether drawing the scene reads what it has drawn so far, so its target must be one that can be copied from.</summary>
    /// <value><see langword="true"/> if it has a backdrop or glass.</value>
    public bool ReadsTarget => BackdropCount > 0 || GlassGroupCount > 0;

    void ClearGlass()
    {
        _glass.Clear();
        (_glassGroupCount, GlassGroupCount) = (0, 0);
        _glassOpen = -1;
    }

    int OpenGlass(uint order, float spacing)
    {
        if (_glassGroupCount == _glassGroups.Length)
        {
            Array.Resize(ref _glassGroups, Math.Max(8, _glassGroupCount * 2));
        }

        _glassGroups[_glassGroupCount] = new GlassOpening { Order = order, Spacing = spacing, Around = _glassOpen };
        return _glassGroupCount++;
    }

    /// <summary>Starts a group: the glass inserted until <see cref="EndGlassGroup"/> is drawn as one, below everything else inserted meanwhile.</summary>
    /// <param name="spacing">How near two pieces come, in device pixels, before they flow together.</param>
    public void BeginGlassGroup(float spacing) => _glassOpen = OpenGlass(_grid.Reserve(), MathF.Max(0, spacing));

    /// <summary>Ends the group begun last.</summary>
    public void EndGlassGroup() => _glassOpen = _glassGroups[_glassOpen].Around;

    /// <summary>Adds a piece of glass to the current layer, and to the group that is open.</summary>
    /// <param name="glass">The glass. The scene sets its shape's <see cref="QuadPrim.Layer"/>.</param>
    /// <param name="reach">How far around its shape the glass shows or blurs what lies under it, in device pixels.</param>
    /// <returns>The glass's index, for <see cref="RestyleGlass"/>, or -1 if it is clipped away.</returns>
    /// <remarks>
    /// Outside a group it takes its draw order from what lies under it and within its reach, so all of that is drawn before
    /// it. In a group it is drawn where the group began.
    /// </remarks>
    public int InsertGlass(in GlassPrim glass, float reach)
    {
        if (!Visible(glass.Shape.Bounds, glass.Shape.ContentMask, out var c))
        {
            return -1;
        }

        int group = _glassOpen;
        if (group < 0)
        {
            group = OpenGlass(_grid.Insert(c.Dilate(reach)), 0);
        }
        else
        {
            _grid.Note(c, _glassGroups[group].Order);
        }

        int index = _glass.Count;
        _glass.Add(glass, 0);
        ref var shape = ref _glass.Items[index].Shape;
        shape.Layer = (uint)_layer;
        shape.CornerRadii = Curved(shape.CornerRadii);
        if (index >= _glassGroupOf.Length)
        {
            Array.Resize(ref _glassGroupOf, Math.Max(8, _glassGroupOf.Length * 2));
        }

        _glassGroupOf[index] = group;
        if (_glassGroups[group].Count++ == 0)
        {
            GlassGroupCount++;
        }

        return index;
    }

    /// <summary>Gets a piece of glass of this version of the scene.</summary>
    /// <param name="index">The glass's index, as <see cref="InsertGlass"/> returned it.</param>
    /// <returns>A reference to the glass, as inserted or last restyled.</returns>
    public ref readonly GlassPrim Glass(int index) => ref _glass.Items[index];

    /// <summary>Changes the tint, the look and the glow of a finished scene's glass.</summary>
    /// <param name="index">The glass's index, as <see cref="InsertGlass"/> returned it.</param>
    /// <param name="glass">The glass with its new paint; its bounds, content mask and layer must be as they were.</param>
    /// <exception cref="InvalidOperationException"><paramref name="glass"/> has other bounds, another content mask or another layer.</exception>
    public void RestyleGlass(int index, in GlassPrim glass)
    {
        ref var item = ref _glass.Items[index];
        if (glass.Shape.Bounds != item.Shape.Bounds || glass.Shape.ContentMask != item.Shape.ContentMask || glass.Shape.Layer != item.Shape.Layer)
        {
            ThrowMoved();
        }

        item = glass;
        SortedGlass[_glassAt[index]] = glass;
    }

    /// <summary>Sort the groups by draw order, and the pieces group by group.</summary>
    void SortGlass()
    {
        int groups = GlassGroupCount, pieces = _glass.Count;
        if (groups == 0)
        {
            return;
        }

        if (SortedGlassGroups.Length < groups)
        {
            int n = Math.Max(8, _glassGroups.Length);
            (SortedGlassGroups, _glassOrders, _glassSorted) = (new GlassGroup[n], new uint[n], new int[n]);
        }

        if (SortedGlass.Length < pieces)
        {
            (SortedGlass, _glassAt) = (new GlassPrim[_glassGroupOf.Length], new int[_glassGroupOf.Length]);
        }

        for (int i = 0, found = 0; i < _glassGroupCount; i++)
        {
            if (_glassGroups[i].Count == 0)
            {
                continue;
            }

            int at = found++;
            for (; at > 0 && _glassGroups[_glassSorted[at - 1]].Order > _glassGroups[i].Order; at--)
            {
                _glassSorted[at] = _glassSorted[at - 1];
            }

            _glassSorted[at] = i;
        }

        int next = 0;
        for (int i = 0; i < groups; i++)
        {
            ref var g = ref _glassGroups[_glassSorted[i]];
            SortedGlassGroups[i] = new GlassGroup(next, g.Count, g.Spacing);
            _glassOrders[i] = g.Order;
            (next, g.Count) = (next + g.Count, next);
        }

        for (int i = 0; i < pieces; i++)
        {
            int at = _glassGroups[_glassGroupOf[i]].Count++;
            _glassAt[i] = at;
            SortedGlass[at] = _glass.Items[i];
        }
    }
}
