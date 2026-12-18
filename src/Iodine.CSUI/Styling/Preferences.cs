namespace Iodine.CSUI;

/// <summary>
/// Provides what the person asks of every app, in the OS's accessibility settings, as signals on this thread: less
/// motion, more contrast, opaque surfaces, larger text.
/// </summary>
/// <remarks>
/// <para>Reading one in a binding or a state style follows it. The framework's own motion obeys
/// <see cref="ReduceMotion"/>: a <see cref="NodeExtensions.Transition(Node, StyleProps, TimeSpan, Easing?, TimeSpan)"/>
/// still fades colours, opacity and shadows, but jumps where it would move or resize something, and a view scrolls at
/// once where it would glide. An <see cref="Animated{T}"/> value or a frame callback is the app's, which reads the
/// setting and decides. What follows a finger, and the coasting after it, stays.</para>
/// <para>Text is drawn as large as <see cref="TextScale"/> says, but for text told to keep its size
/// (<see cref="StyledExtensions.FixedTextSize{T}(T, bool)"/>). A theme has more contrast while
/// <see cref="IncreaseContrast"/> is on, as <see cref="Themes.MoreContrast"/> says. <see cref="ReduceTransparency"/>
/// changes nothing by itself: pick a background by it.</para>
/// <para>An app with settings of its own may set them. The OS's next change to one replaces what was set.</para>
/// </remarks>
public static class Preferences
{
    /// <summary>What moves or resizes something, where the rest only fades.</summary>
    internal const StyleProps Moving = StyleProps.Transform | StyleProps.Layout;

    sealed class State
    {
        public readonly Signal<bool> ReduceMotion = new(false), IncreaseContrast = new(false), ReduceTransparency = new(false);
        public readonly Signal<float> TextScale = new(1);
        public readonly Signal<ContrastColors?> ContrastColors = new(null);
        public SystemPreferences Heard = SystemPreferences.None;
        public bool Following;
    }

    [ThreadStatic] static State? t_state;
    static State S => t_state ??= new State();

    /// <summary>Gets or sets a value indicating whether things should move less.</summary>
    /// <value><see langword="true"/> if the person asks for less motion; otherwise, <see langword="false"/>.</value>
    public static bool ReduceMotion
    {
        get => S.ReduceMotion.Value;
        set => S.ReduceMotion.Value = value;
    }

    /// <summary>Gets or sets a value indicating whether text, borders and controls should stand out more.</summary>
    /// <value><see langword="true"/> if the person asks for more contrast; otherwise, <see langword="false"/>.</value>
    /// <remarks>While it is on, every theme is shown as <see cref="Themes.MoreContrast"/> gives it.</remarks>
    public static bool IncreaseContrast
    {
        get => S.IncreaseContrast.Value;
        set
        {
            S.IncreaseContrast.Value = value;
            UiStore.Current.RestyleRings();
        }
    }

    /// <summary>Gets or sets the colours of the contrast theme the person picked.</summary>
    /// <value>
    /// The colours, on Windows while a contrast theme is on; <see langword="null"/> where the OS asks for more contrast and
    /// leaves the colours to the app, as macOS and the Linux desktops do.
    /// </value>
    /// <remarks>They show only while <see cref="IncreaseContrast"/> is on.</remarks>
    public static ContrastColors? ContrastColors
    {
        get => S.ContrastColors.Value;
        set
        {
            S.ContrastColors.Value = value;
            UiStore.Current.RestyleRings();
        }
    }

    /// <summary>Gets or sets a value indicating whether surfaces should be opaque.</summary>
    /// <value><see langword="true"/> if the person asks that nothing show through a surface; otherwise, <see langword="false"/>.</value>
    public static bool ReduceTransparency
    {
        get => S.ReduceTransparency.Value;
        set => S.ReduceTransparency.Value = value;
    }

    /// <summary>Gets or sets how large text should be, beside its usual size.</summary>
    /// <remarks>
    /// All text follows it by itself. Use <see cref="TextSizeOf"/> for what has to keep step with text, and
    /// <see cref="StyledExtensions.FixedTextSize{T}(T, bool)"/> for text that can't grow.
    /// </remarks>
    /// <value>The factor; 1 for the usual size, which it stays on macOS and KDE, where no setting says it for every app.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a positive, finite number.</exception>
    public static float TextScale
    {
        get => S.TextScale.Value;
        set
        {
            if (!float.IsFinite(value) || value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Iodine: a text scale is a positive number, 1 for the usual size.");
            }

            S.TextScale.Value = value;
        }
    }

    /// <summary>Returns the size text set at a font size is drawn at: larger for someone who asked for larger text.</summary>
    /// <remarks>
    /// <para>For what has to keep step with text: an icon beside a label, a column as wide as a number, a canvas that draws
    /// its own letters. Text itself needs none of it: <c>.TextSize(14)</c> is already drawn at this size.</para>
    /// <para>The first 20 pixels of a size grow with <see cref="TextScale"/> and the rest stays: small text grows in full,
    /// and a heading by less, so it still fits.</para>
    /// <para>Reading it in a computation subscribes the computation.</para>
    /// </remarks>
    /// <param name="px">The font size, in logical pixels, where text has its usual size.</param>
    /// <returns>The size it is drawn at, in logical pixels.</returns>
    public static float TextSizeOf(float px) => TextStyle.Scaled(px, TextScale - 1);

    /// <summary>How much larger than usual text is asked for, as a share of its size, without subscribing.</summary>
    internal static float Larger => S.TextScale.Peek() - 1;

    /// <summary>Whether to move less, without subscribing.</summary>
    internal static bool Still => S.ReduceMotion.Peek();

    /// <summary>Reads the OS's settings now, and again whenever one changes.</summary>
    /// <remarks>A window on a platform does this when mounted. A headless host never does, so a test sees what it sets.</remarks>
    public static void FollowSystem()
    {
        var s = S;
        if (s.Following)
        {
            return;
        }

        s.Following = true;
        Hear(Platform.Preferences);
        Platform.PreferencesChanged += static () => Hear(Platform.Preferences);
    }

    /// <summary>Take what the OS says now, leaving alone what it says as it did before: the app may have set that.</summary>
    internal static void Hear(SystemPreferences now)
    {
        using var _ = Reactive.BatchScope();
        var s = S;
        var before = s.Heard;
        s.Heard = now;
        if (now.ReduceMotion != before.ReduceMotion)
        {
            ReduceMotion = now.ReduceMotion;
        }

        if (now.ContrastColors != before.ContrastColors)
        {
            ContrastColors = now.ContrastColors;
        }

        if (now.IncreaseContrast != before.IncreaseContrast)
        {
            IncreaseContrast = now.IncreaseContrast;
        }

        if (now.ReduceTransparency != before.ReduceTransparency)
        {
            ReduceTransparency = now.ReduceTransparency;
        }

        if (now.TextScale != before.TextScale)
        {
            TextScale = now.TextScale;
        }
    }
}
