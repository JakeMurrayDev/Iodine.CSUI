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
/// <para>The other three change nothing by themselves: pick a theme, a background or a text size by them.</para>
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
        set => Set(S.ReduceMotion, value);
    }

    /// <summary>Gets or sets a value indicating whether text, borders and controls should stand out more.</summary>
    /// <value><see langword="true"/> if the person asks for more contrast; otherwise, <see langword="false"/>.</value>
    public static bool IncreaseContrast
    {
        get => S.IncreaseContrast.Value;
        set => Set(S.IncreaseContrast, value);
    }

    /// <summary>Gets or sets a value indicating whether surfaces should be opaque.</summary>
    /// <value><see langword="true"/> if the person asks that nothing show through a surface; otherwise, <see langword="false"/>.</value>
    public static bool ReduceTransparency
    {
        get => S.ReduceTransparency.Value;
        set => Set(S.ReduceTransparency, value);
    }

    /// <summary>Gets or sets how large text should be, beside its usual size.</summary>
    /// <value>The factor; 1 for the usual size. No OS is asked for it yet, so it is 1 until the app sets it.</value>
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

            Set(S.TextScale, value);
        }
    }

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

    /// <summary>State styles read these when they are worked out, not in a binding: work them out again.</summary>
    static void Set<T>(Signal<T> signal, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(signal.Peek(), value))
        {
            signal.Value = value;
            UiStore.Current.RequeueStates();
        }
    }
}
