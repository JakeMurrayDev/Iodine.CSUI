namespace Iodine.CSUI;

/// <summary>Represents how a screen is drawn at one point of a transition.</summary>
/// <param name="Transform">What moves it, from where it lies at rest. In a tree that reads from right to left it is mirrored, so write it for left to right.</param>
/// <param name="Opacity">How opaque it is, from 0 to 1.</param>
public readonly record struct ScreenPose(Transform Transform, float Opacity = 1)
{
    /// <summary>Represents a screen where it lies at rest, opaque.</summary>
    public static readonly ScreenPose Rest = new(Transform.Identity);

    /// <summary>Returns a screen moved sideways.</summary>
    /// <param name="x">How far, in logical pixels: toward the edge where reading ends if positive.</param>
    /// <returns>The pose.</returns>
    public static ScreenPose Shift(float x) => new(Transform.Translate(x, 0));
}

/// <summary>Represents where a screen is drawn as another covers it, or as it covers another.</summary>
/// <param name="cover">How far the front screen covers the one behind it: 0 not at all, 1 wholly.</param>
/// <param name="size">The size of the stack, in logical pixels.</param>
/// <returns>How the screen is drawn. It runs with every frame of a transition, so it should allocate nothing.</returns>
public delegate ScreenPose ScreenPoser(float cover, Size size);

/// <summary>Represents how a <see cref="ScreenStack"/> moves from one screen to another.</summary>
/// <remarks>
/// <para>Two screens take part: the one in front, which comes in with a push and goes out as one goes back, and the one behind.
/// Both are drawn from one number, how far the front one covers the other, whichever way it runs and whether time or a finger
/// moves it. They are moved by transforms alone: neither is laid out or painted again on the way.</para>
/// <para>Make one from another with <c>with</c>: <c>ScreenMotion.Slide with { Corner = 40 }</c>.</para>
/// </remarks>
public sealed record ScreenMotion
{
    /// <summary>Gets the motion of UIKit's navigation controller: the front screen slides over the one behind, which gives way by three tenths of the width and is dimmed.</summary>
    /// <value>The motion, as measured on iOS 27.</value>
    public static ScreenMotion Slide { get; } = new()
    {
        Front = static (cover, size) => ScreenPose.Shift((1 - cover) * size.Width),
        Behind = static (cover, size) => ScreenPose.Shift(cover * size.Width * -0.3f),
        Shade = new Rgba(0, 0, 0, 0.1f),
        Shadow = new BoxShadow(new Rgba(0, 0, 0, 0.04f), new Point(0, -3), 24, 0),
        Edge = Gradient.Linear(90, new Rgba(0, 0, 0, 12 / 255f), new Rgba(0, 0, 0, 18 / 255f)),
        EdgeWidth = 9,
        Spring = new SpringOptions(538, 48.3f, 1, 0.01f),
        Release = new SpringOptions(506, 40.5f, 1, 0.01f),
    };

    /// <summary>Gets a motion that fades one screen into the other, as UIKit does for a person who prefers that to sliding.</summary>
    /// <value>The motion, half a second long.</value>
    public static ScreenMotion Fade { get; } = new()
    {
        Front = static (cover, _) => new ScreenPose(Transform.Identity, cover),
        Behind = static (cover, _) => new ScreenPose(Transform.Identity, 1 - cover),
        Duration = TimeSpan.FromMilliseconds(500),
        Easing = Easing.EaseInOut,
        IsCalm = true,
    };

    /// <summary>Gets a motion that shows the other screen at once.</summary>
    /// <value>The motion.</value>
    public static ScreenMotion None { get; } = new() { Duration = TimeSpan.Zero, IsCalm = true };

    static readonly ScreenMotion s_quickFade = Fade with { Duration = TimeSpan.FromMilliseconds(150) };

    /// <summary>Gets the motion a stack has unless it is given one.</summary>
    /// <value><see cref="Slide"/> on a phone or a tablet, and on a desktop a fade of 150 ms: a window is wide, and its screens change with a click.</value>
    public static ScreenMotion Default =>
        PlatformConventions.Current.Platform is PlatformKind.IOS or PlatformKind.Android ? Slide : s_quickFade;

    /// <summary>Gets or initializes how the front screen is drawn.</summary>
    /// <value>The function, or <see langword="null"/>, the default, for a screen that lies still.</value>
    public ScreenPoser? Front { get; init; }

    /// <summary>Gets or initializes how the screen behind is drawn.</summary>
    /// <value>The function, or <see langword="null"/>, the default, for a screen that lies still.</value>
    public ScreenPoser? Behind { get; init; }

    /// <summary>Gets or initializes what is laid over the screen behind while it is covered, fading as it is uncovered.</summary>
    /// <value>The color; transparent by default.</value>
    public Rgba Shade { get; init; }

    /// <summary>Gets or initializes the shadow the front screen throws all around it.</summary>
    /// <value>The shadow, or <see langword="null"/>, the default, for none.</value>
    public BoxShadow? Shadow { get; init; }

    /// <summary>Gets or initializes the strip of shade along the front screen's leading edge, fading as it leaves.</summary>
    /// <value>The gradient across it, for a tree that reads from left to right. None by default.</value>
    public Gradient Edge { get; init; }

    /// <summary>Gets or initializes how wide <see cref="Edge"/> is.</summary>
    /// <value>The width, in logical pixels; 0 by default, for none.</value>
    public float EdgeWidth { get; init; }

    /// <summary>Gets or initializes how round the front screen's corners are while it moves.</summary>
    /// <value>The radius, in logical pixels; 0 by default, for square ones.</value>
    /// <remarks>From iOS 26 UIKit rounds them as the display's are, which suits a stack that fills the display.</remarks>
    public float Corner { get; init; }

    /// <summary>Gets or initializes the spring that moves the screens.</summary>
    /// <value>The spring, of a value that runs from 0 to 1.</value>
    public SpringOptions Spring { get; init; } = new(538, 48.3f, 1, 0.01f);

    /// <summary>Gets or initializes the spring that ends a swipe, with the finger's speed in it.</summary>
    /// <value>The spring, of a value that runs from 0 to 1.</value>
    public SpringOptions Release { get; init; } = new(506, 40.5f, 1, 0.01f);

    /// <summary>Gets or initializes how long the motion takes instead of moving by <see cref="Spring"/>.</summary>
    /// <value>The time, <see cref="TimeSpan.Zero"/> to change at once, or <see langword="null"/>, the default, for the spring.</value>
    public TimeSpan? Duration { get; init; }

    /// <summary>Gets or initializes the timing curve of <see cref="Duration"/>.</summary>
    /// <value>The curve; CSS's <c>ease</c> by default.</value>
    public Easing Easing { get; init; } = Easing.Ease;

    /// <summary>Gets or initializes a value indicating whether nothing travels across the screen, so the motion suits a person who asks for less.</summary>
    /// <value><see langword="true"/> to keep it with <see cref="Preferences.ReduceMotion"/>; <see langword="false"/>, the default, to have <see cref="Fade"/> in its place then.</value>
    public bool IsCalm { get; init; }

    internal bool IsInstant => Duration is { } time && time <= TimeSpan.Zero;
}
