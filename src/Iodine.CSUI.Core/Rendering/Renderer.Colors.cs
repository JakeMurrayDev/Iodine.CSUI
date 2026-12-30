using System.Numerics;

using Silk.NET.WebGPU;

namespace Iodine.CSUI.Rendering;

internal sealed unsafe partial class SceneRenderer
{
    /// <summary>Gets a value indicating whether a color drawn may lie outside 0 to 1.</summary>
    /// <value><see langword="true"/> in a window that shows more than sRGB's colors, or would on another screen.</value>
    public bool IsRanged { get; private set; }

    /// <summary>Gets or sets how many times as bright as white a color may be drawn: a brighter one is dimmed to it.</summary>
    /// <value>What the screen has room for as the next frame shows; 1 for nothing brighter than white.</value>
    public float Headroom { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether the screen has Display P3's colors.</summary>
    /// <value><see langword="false"/> if it has only sRGB's: a stronger one is then dimmed until sRGB has it.</value>
    public bool IsWide { get; set; } = true;

    /// <summary>Gets how many times as bright as white the brightest color of the last scene drawn is.</summary>
    /// <value>At least 1, before it is dimmed to <see cref="Headroom"/>. It stays 1 unless <see cref="IsRanged"/>.</value>
    public float Brightest { get; private set; } = 1;

    /// <summary>
    /// Draws into targets of another format from now on, or with another range of colors. What was uploaded stays: only
    /// what is made for a format is made again.
    /// </summary>
    /// <param name="format">The texture format of the targets.</param>
    /// <param name="ranged">Whether a color drawn may lie outside 0 to 1.</param>
    public void Retarget(TextureFormat format, bool ranged)
    {
        if ((format == Format && ranged == IsRanged) || Stale)
        {
            return;
        }

        (Format, IsRanged, Brightest) = (format, ranged, 1);
        _pipelines = _gpu.Pipelines(format, _subpixel, _shortcuts, ranged);
        _heldVersion = -1;
        DisposeGlass();
        ReleaseAllScratch();
        RebuildBindGroup();
        Regroup(_noImage);
        foreach (var t in _pages.Values)
        {
            Regroup(t);
        }
    }

    /// <summary>Binds a page's views for the pipelines there are now.</summary>
    void Regroup(PageTexture t)
    {
        if (t.LayerGroups is not { } groups)
        {
            _api.BindGroupRelease(t.BindGroup);
            t.BindGroup = ImageGroup(t.View);
            return;
        }

        for (int i = 0; i < groups.Length; i++)
        {
            _api.BindGroupRelease((BindGroup*)groups[i]);
            groups[i] = (nint)ImageGroup((TextureView*)t.LayerViews![i]);
        }

        t.BindGroup = (BindGroup*)groups[0];
    }

    /// <summary>How many times as bright as white the brightest color in a scene is, at least 1.</summary>
    internal static float BrightestOf(Scene scene)
    {
        float most = 1;
        foreach (ref readonly var q in scene.SortedQuads.AsSpan(0, scene.QuadCount))
        {
            Add(in q.Background, ref most);
            if (q.Shape == QuadShape.Box)
            {
                Add(in q.BorderColor, ref most);
            }
        }

        foreach (ref readonly var s in scene.SortedShadows.AsSpan(0, scene.ShadowCount))
        {
            Add(in s.Color, ref most);
        }

        foreach (ref readonly var s in scene.SortedSprites.AsSpan(0, scene.SpriteCount))
        {
            Add(in s.Color, ref most);
        }

        foreach (ref readonly var stop in scene.GradientStops.AsSpan(0, scene.GradientStopCount))
        {
            Add(stop.Color, ref most);
        }

        foreach (ref readonly var s in scene.SortedImages.AsSpan(0, scene.ImageCount))
        {
            most = s.Color.A > 0 ? MathF.Max(most, s.Color.R) : most;
        }

        return most;

        static void Add(in Rgba c, ref float most)
        {
            if (MathF.Max(c.R, MathF.Max(c.G, c.B)) > 1 && c.A > 0)
            {
                most = MathF.Max(most, WideColor.Brightness(c));
            }
        }
    }
}
