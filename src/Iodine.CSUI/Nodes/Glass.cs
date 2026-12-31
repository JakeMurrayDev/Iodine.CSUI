using System.Numerics;

namespace Iodine.CSUI;

/// <summary>Specifies how much of what is under it a <see cref="Glass"/> shows.</summary>
public enum GlassVariant : byte
{
    /// <summary>
    /// Specifies glass that frosts what is under it and keeps it within a narrow range of tones, light in a light theme and
    /// dark in a dark one, so that anything can be read on it over anything.
    /// </summary>
    Regular,

    /// <summary>
    /// Specifies glass that shows what is under it nearly as it is. It suits a few bold symbols over a picture or a video;
    /// text on it needs a layer that dims what is under the glass.
    /// </summary>
    Clear,
}

/// <summary>Specifies who draws a <see cref="Glass"/>.</summary>
public enum GlassDrawing : byte
{
    /// <summary>Specifies the framework's own drawing, except over a native view, which only the system's glass can show through.</summary>
    Automatic,

    /// <summary>Specifies the framework's own drawing, which is the same on every platform.</summary>
    Rendered,

    /// <summary>
    /// Specifies the system's own material where it has one: iOS and iPadOS 26 and later, and macOS 26 and later. Elsewhere
    /// the framework draws it.
    /// </summary>
    Native,
}

/// <summary>
/// Represents glass that a node is made of: it bends what is under it at its rim, frosts it in the middle, catches light along
/// its edge and casts a soft shadow, as Apple's Liquid Glass does.
/// </summary>
/// <remarks>
/// <para>Give it to a node with <see cref="NodeGlass.Glass(Node, Glass)"/>. It takes the node's box and corners, so
/// <c>.Rounded(999)</c> makes a capsule. Glass is for what floats over an app's content, such as bars, buttons and menus,
/// and not for the content itself.</para>
/// <para>The default value is <see cref="Regular"/>. Change a copy with <c>with</c>:
/// <c>Glass.Regular with { Interactive = true }</c>.</para>
/// </remarks>
public readonly record struct Glass
{
    /// <summary>Gets glass that anything can be read on, over anything.</summary>
    /// <value>Glass of <see cref="GlassVariant.Regular"/>, which is also the default value.</value>
    public static Glass Regular => default;

    /// <summary>Gets glass that shows what is under it nearly as it is.</summary>
    /// <value>Glass of <see cref="GlassVariant.Clear"/>.</value>
    public static Glass Clear => new() { Variant = GlassVariant.Clear };

    /// <summary>Gets a value indicating whether the system has glass of its own, which <see cref="GlassDrawing.Native"/> asks for.</summary>
    /// <value><see langword="true"/> on iOS, iPadOS and macOS 26 and later; otherwise, <see langword="false"/>.</value>
    public static bool NativeSupported => NativeItem.HasGlass;

    /// <summary>Gets or initializes how much of what is under it the glass shows.</summary>
    /// <value>The variant; <see cref="GlassVariant.Regular"/> by default.</value>
    public GlassVariant Variant { get; init; }

    /// <summary>Gets or initializes the color the glass is tinted with, such as a theme's accent for the main button of a screen.</summary>
    /// <value>The color, which covers what is under the glass by its alpha; <see langword="null"/> by default, for no tint.</value>
    /// <remarks>The tint grows a little lighter and darker with what is under it, as colored glass does.</remarks>
    public Rgba? Tint { get; init; }

    /// <summary>Gets or initializes a value indicating whether the glass answers a press: it swells, lights up under the finger and leans towards it.</summary>
    /// <value><see langword="true"/> for a control, such as a button; <see langword="false"/> by default.</value>
    /// <remarks>What the node holds swells with it. With <see cref="Preferences.ReduceMotion"/> on it only lights up. Glass that
    /// the system draws lights up evenly, not around the finger.</remarks>
    public bool Interactive { get; init; }

    /// <summary>Gets or initializes who draws the glass.</summary>
    /// <value>The framework or the system; <see cref="GlassDrawing.Automatic"/> by default.</value>
    public GlassDrawing Drawing { get; init; }
}

/// <summary>A node's glass as its theme and the person's settings make it.</summary>
internal readonly record struct GlassPaint(Glass Glass, GlassLook Look)
{
    /// <summary>Read the theme and the settings, which a binding then follows.</summary>
    public static GlassPaint? Of(Glass? glass)
    {
        if (glass is not { } g)
        {
            return null;
        }

        var look = g.Variant == GlassVariant.Clear ? GlassLook.Clear : GlassLook.Regular;
        if (Themes.Current.IsDark)
        {
            look |= GlassLook.Dark;
        }

        if (Preferences.ReduceTransparency)
        {
            look = look & ~GlassLook.Clear | GlassLook.Solid;
        }

        if (Preferences.IncreaseContrast)
        {
            look = look & ~GlassLook.Clear | GlassLook.Contrast;
        }

        return new GlassPaint(g, look);
    }
}

/// <summary>What a node of glass keeps: how it looks, the group it holds, and its press.</summary>
internal sealed class GlassEffect
{
    public GlassPaint? Paint;

    /// <summary>How near the glass inside the node comes before it flows together, or less than 0 when the node is no group.</summary>
    public float Spacing = -1;

    /// <summary>
    /// Where it is in the scene painted at <see cref="Stamp"/>, or less than 0 if it was out of view. For the system's glass
    /// this is the quad that lights it up under a press, over it.
    /// </summary>
    public int Index = -1, Stamp;

    /// <summary>How far it is pressed, from 0 to a little over 1, and how fast that changes, a second.</summary>
    public float Pressed, PressSpeed;

    /// <summary>Where the pointer last was, in the window.</summary>
    public Point Pointer;

    /// <summary>How far a pointer that left the glass pulls it, from its middle, and how fast that changes, a second.</summary>
    public Vector2 Pull, PullSpeed;

    public bool Down;

    /// <summary>The system's glass, once the node had it, and what holds the system's glass of the group the node is.</summary>
    public NativeItem? Native, Holder;

    /// <summary>The system drew the glass in the scene painted at <see cref="Stamp"/>.</summary>
    public bool IsNative;

    /// <summary>The press gave the node its live layer, which goes with it.</summary>
    public bool MadeLive;

    /// <summary>Whether a press changes how the node is drawn now.</summary>
    public bool Moves => Pressed != 0 || Pull != Vector2.Zero;

    public void Dispose()
    {
        Native?.Dispose();
        Holder?.Dispose();
    }

    /// <summary>What lights the system's glass up under a press: as much light as the framework's own takes on, evenly.</summary>
    public Rgba Light(in Bounds box) => Rgba.White.WithAlpha(Math.Clamp(Pressed, 0, 1) * (0.047f + 0.16f * Small(in box)));

    /// <summary>How small a piece is: 1 for a button or less, and less the larger it is.</summary>
    static float Small(in Bounds box) => MathF.Min(1, 1936 / MathF.Max(1, box.Width * box.Height));

    /// <summary>
    /// How a press moves the glass, in device pixels about the middle of <paramref name="box"/>. The swelling is so many
    /// square pixels whatever the size, so a button swells a third and a bar hardly at all, and it leans a few pixels towards
    /// the pointer. Both are measured from the system's own.
    /// </summary>
    public Matrix3x2 Press(in Bounds box, float scale)
    {
        float area = MathF.Max(1, box.Width * box.Height), small = Small(in box);
        float grown = 1 + Pressed * MathF.Min(0.36f, 800 / area);
        float far = Pull.Length(), pulled = far / (far + 80);
        var middle = new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2) * scale;
        if (far <= 0)
        {
            return Matrix3x2.CreateScale(grown, middle);
        }

        float along = 0.055f * pulled * small * (MathF.Abs(Pull.X) - MathF.Abs(Pull.Y)) / far, by = 4.5f * pulled * MathF.Sqrt(small) * scale / far;
        return Matrix3x2.CreateScale(grown * (1 + along), grown * (1 - along), middle) * Matrix3x2.CreateTranslation(Pull.X * by, Pull.Y * by);
    }
}

internal sealed partial class UiStore
{
    GlassEffect GlassRef(int id) => EffectsRef(id).Glass ??= new GlassEffect();

    /// <summary>A node's glass or its group of it, or <see langword="null"/>.</summary>
    internal GlassEffect? GlassOf(int id)
    {
        ref var e = ref EffectsOf(id);
        return System.Runtime.CompilerServices.Unsafe.IsNullRef(ref e) ? null : e.Glass;
    }

    internal void SetGlass(Node n, GlassPaint? paint)
    {
        int id = Check(n);
        if (paint is null && GlassOf(id) is null)
        {
            return;
        }

        var glass = GlassRef(id);
        if (glass.Paint == paint)
        {
            return;
        }

        bool stays = glass.Paint is { } before && paint is { } after && before.Glass.Drawing == after.Glass.Drawing;
        glass.Paint = paint;
        if (paint is { Glass.Interactive: true })
        {
            AnsweringStatesOf(id);
        }
        else if (glass.Down)
        {
            WindowOf(n)?.PressGlass(id, down: false, default);
        }

        if (stays)
        {
            InvalidateBox(id);
        }
        else
        {
            InvalidatePaint(id);
        }
    }

    internal void SetGlassGroup(Node n, float spacing)
    {
        int id = Check(n);
        GlassRef(id).Spacing = MathF.Max(0, spacing);
        InvalidatePaint(id);
    }
}

/// <summary>Provides extension methods that make nodes of glass.</summary>
public static class NodeGlass
{
    /// <summary>Makes the node of regular glass, in its box and corners, under its own background and everything it holds.</summary>
    /// <param name="n">The node.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Glass(this Node n) => n.Glass(Iodine.CSUI.Glass.Regular);

    /// <summary>Makes the node of glass, in its box and corners, under its own background and everything it holds.</summary>
    /// <remarks>
    /// <para>What is drawn before the node where it lies shows through it, bent and frosted; what it holds is drawn on it,
    /// sharp. The glass is light or dark as the theme around the node is. With <see cref="Preferences.ReduceTransparency"/> on
    /// it is a plain surface, and with <see cref="Preferences.IncreaseContrast"/> on a stronger one with a border.</para>
    /// <para>Each piece of glass, or each group, costs a few small passes on the GPU. Pieces near each other that flow into
    /// one another belong in a <see cref="GlassGroup"/>.</para>
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="glass">The glass, such as <c>Glass.Regular with { Interactive = true }</c>.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Glass(this Node n, Glass glass)
    {
        n.Store.Declare(n, Declared.Glass, () => GlassPaint.Of(glass), static (node, v) => node.Store.SetGlass(node, v));
        return n;
    }

    /// <summary>Binds the glass the node is made of to a computation, such as a bar that turns to glass once something scrolls under it.</summary>
    /// <param name="n">The node.</param>
    /// <param name="glass">Computes the glass, or <see langword="null"/> for none, read as a signal.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    /// <remarks>Another tint is drawn in place. Glass that comes or goes repaints the window.</remarks>
    public static Node Glass(this Node n, Func<Glass?> glass)
    {
        n.Store.Declare(n, Declared.Glass, () => GlassPaint.Of(glass()), static (node, v) => node.Store.SetGlass(node, v));
        return n;
    }

    /// <summary>Makes the node of glass that takes something from its theme, such as the accent as its tint.</summary>
    /// <param name="n">The node.</param>
    /// <param name="glass">Picks the glass from the node's theme, or <see langword="null"/> for none.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Glass(this Node n, Func<Theme, Glass?> glass) => n.Glass(() => glass(Themes.Current));

    /// <summary>Lets the glass inside the node flow together where it comes near, and apart again.</summary>
    /// <remarks>
    /// All of it is drawn as one, under everything else the node holds. So two pieces that overlap don't show one through the
    /// other, and a group costs about what one piece as large as all of it does. The node's own glass, if it has any, is not
    /// in the group.
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="spacing">
    /// How near two pieces come, in logical pixels, before they reach for each other. They touch at half of it, so a row whose
    /// gaps are wider than this never joins.
    /// </param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node GlassGroup(this Node n, float spacing = 20)
    {
        n.Store.SetGlassGroup(n, spacing);
        return n;
    }
}
