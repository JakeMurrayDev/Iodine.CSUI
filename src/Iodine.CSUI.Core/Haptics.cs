using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Specifies what a touch feedback says, or how it feels.</summary>
public enum Haptic : byte
{
    /// <summary>Specifies a choice that moved to the next one, as each row of a turning wheel.</summary>
    Selection,

    /// <summary>Specifies two small things that met, as a switch that turns.</summary>
    LightImpact,

    /// <summary>Specifies two things of a middling weight that met, as a menu that a long press opens.</summary>
    MediumImpact,

    /// <summary>Specifies two heavy things that met.</summary>
    HeavyImpact,

    /// <summary>Specifies two soft things that met.</summary>
    SoftImpact,

    /// <summary>Specifies two stiff things that met.</summary>
    RigidImpact,

    /// <summary>Specifies a task that went well.</summary>
    Success,

    /// <summary>Specifies a task that ended with something to look at.</summary>
    Warning,

    /// <summary>Specifies a task that failed.</summary>
    Error,
}

/// <summary>Provides feedback a hand feels: the taps of an iPhone, and of a Mac's trackpad.</summary>
/// <remarks>
/// <para>
/// The framework gives it by itself where the platform's own controls do, for a finger alone: a switch that turns, a slider
/// that reaches an end, a long press that is taken, a drawer that settles elsewhere.
/// <see cref="PlatformConventions.TouchFeedback"/> turns that off. An app adds what only it knows with <see cref="Play"/>, such
/// as <see cref="Haptic.Success"/> after a payment.
/// </para>
/// <para>
/// An iPhone plays it as the person's settings allow. A Mac's trackpad has three kinds, so there several feel the same, and
/// it plays only while a finger rests on it. Nothing happens on an iPad without such hardware, on Windows or on Linux.
/// </para>
/// </remarks>
public static class Haptics
{
    /// <summary>How long the hardware stays ready after it was asked to: UIKit says seconds, so it is asked again after one.</summary>
    static readonly long s_ready = System.Diagnostics.Stopwatch.Frequency;

    static readonly long[] s_prepared = new long[(int)Haptic.Error + 1];

    /// <summary>Hears what is played on this thread instead of the hardware, for checks.</summary>
    [ThreadStatic] internal static Action<Haptic, float>? t_heard;

    /// <summary>How many were played on this thread, so that the framework doesn't add one to an app's own.</summary>
    [ThreadStatic] internal static int t_played;

    /// <summary>Plays a feedback now.</summary>
    /// <param name="haptic">The feedback.</param>
    /// <param name="strength">How strong an impact is, from 0 to 1; the other kinds have one strength, and none at 0.</param>
    /// <remarks>
    /// It may be called from any thread: from another than the UI thread it is handed over. Before the first window opens it does
    /// nothing. Call <see cref="Prepare"/> a moment
    /// ahead where it has to come with something seen.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="strength"/> isn't between 0 and 1.</exception>
    public static void Play(Haptic haptic, float strength = 1)
    {
        if (!(strength is >= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(strength), "Iodine: a feedback's strength goes from 0 to 1.");
        }

        t_played++;
        if (strength == 0)
        {
            return;
        }

        if (t_heard is { } heard)
        {
            heard(haptic, strength);
        }
        else if (Platform.OnUIThread)
        {
            PlayHere(haptic, strength);
        }
        else if (Platform.Dispatcher is not null)
        {
            HandOver(haptic, strength);
        }
    }

    static void PlayHere(Haptic haptic, float strength)
    {
        if (OperatingSystem.IsIOS())
        {
            UIKitHaptics.Play(haptic, strength);
        }
        else if (OperatingSystem.IsMacOS())
        {
            MacHaptics.Play(haptic);
        }
    }

    static void HandOver(Haptic haptic, float strength) => Platform.Post(() => PlayHere(haptic, strength));

    /// <summary>Has the hardware ready for a feedback that may come within the next second or two.</summary>
    /// <param name="haptic">The feedback.</param>
    /// <remarks>
    /// An iPhone's takes a moment to wake, and a feedback that wakes it comes late. Call it as soon as a feedback is likely, as
    /// when a finger lands, and again while it goes on being likely: a second call within a second costs nothing. Call it from
    /// the UI thread.
    /// </remarks>
    public static void Prepare(Haptic haptic)
    {
        if (!OperatingSystem.IsIOS() || t_heard is not null || !Platform.OnUIThread)
        {
            return;
        }

        ref long last = ref s_prepared[(int)haptic];
        long now = Clock.Now;
        if (last == 0 || now - last > s_ready)
        {
            last = now;
            UIKitHaptics.Prepare(haptic);
        }
    }

    /// <summary>Plays a feedback for a component, if a finger caused it and the platform's components give any.</summary>
    /// <param name="pointer">What the person did it with, or <see langword="null"/> if code did.</param>
    /// <param name="haptic">The feedback.</param>
    /// <param name="strength">How strong an impact is, from 0 to 1.</param>
    /// <remarks>
    /// A component that answers with this never buzzes under a mouse, a key or a screen reader, nor where
    /// <see cref="PlatformConventions.TouchFeedback"/> is off.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="strength"/> isn't between 0 and 1.</exception>
    public static void Answer(PointerKind? pointer, Haptic haptic, float strength = 1)
    {
        if (Answers(pointer))
        {
            Play(haptic, strength);
        }
    }

    /// <summary>Has the hardware ready for a feedback a component may <see cref="Answer"/> a finger with.</summary>
    /// <param name="pointer">What the person presses with.</param>
    /// <param name="haptic">The feedback.</param>
    /// <remarks>It does nothing where <see cref="Answer"/> would do nothing.</remarks>
    public static void Expect(PointerKind? pointer, Haptic haptic)
    {
        if (Answers(pointer))
        {
            Prepare(haptic);
        }
    }

    static bool Answers(PointerKind? pointer) => pointer == PointerKind.Touch && PlatformConventions.Current.TouchFeedback;
}

/// <summary>UIKit's feedback generators, one of each kind, made as the first is asked for, for the window in front.</summary>
internal static partial class UIKitHaptics
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SendStrength(IntPtr receiver, IntPtr selector, double strength);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr Styled(IntPtr cls, IntPtr selector, nint style, IntPtr view);

    /// <summary>The five impacts, then the selection's and the outcomes'.</summary>
    static readonly IntPtr[] s_generators = new IntPtr[7];
    static IntPtr s_view;

    static readonly IntPtr s_prepare = ObjC.Selector("prepare"), s_changed = ObjC.Selector("selectionChanged"),
        s_occurred = ObjC.Selector("impactOccurredWithIntensity:"), s_outcome = ObjC.Selector("notificationOccurred:");

    public static void Prepare(Haptic haptic) => ObjC.Send(Generator(haptic), s_prepare);

    public static void Play(Haptic haptic, float strength)
    {
        var generator = Generator(haptic);
        switch (haptic)
        {
            case Haptic.Selection:
                ObjC.Send(generator, s_changed);
                break;
            case >= Haptic.Success:
                ObjC.SendInt(generator, s_outcome, haptic - Haptic.Success);
                break;
            default:
                SendStrength(generator, s_occurred, strength);
                break;
        }
    }

    /// <summary>A window goes, and its view with it: the next view may be at the same address, and these play for no other.</summary>
    public static void Leave(PlatformWindow window)
    {
        if (s_view != 0 && s_view == window.RootView)
        {
            Clear(0);
        }
    }

    static void Clear(IntPtr view)
    {
        s_view = view;
        foreach (ref var old in s_generators.AsSpan())
        {
            ObjC.Release(old);
            old = 0;
        }
    }

    static IntPtr Generator(Haptic haptic)
    {
        int i = haptic switch { Haptic.Selection => 5, >= Haptic.Success => 6, _ => haptic - Haptic.LightImpact };
        var view = Platform.FrontWindow?.RootView ?? 0;
        if (view != s_view)
        {
            Clear(view);
        }

        if (s_generators[i] != 0)
        {
            return s_generators[i];
        }

        var pool = ObjC.PoolPush();
        try
        {
            var cls = ObjC.Class(i switch { 5 => "UISelectionFeedbackGenerator", 6 => "UINotificationFeedbackGenerator", _ => "UIImpactFeedbackGenerator" });
            var made = ObjC.Selector(i < 5 ? "feedbackGeneratorWithStyle:forView:" : "feedbackGeneratorForView:");
            IntPtr generator;
            if (view != 0 && ObjC.Responds(cls, made))
            {
                generator = i < 5 ? Styled(cls, made, i, view) : ObjC.Send(cls, made, view);
                ObjC.Send(generator, "retain");
            }
            else
            {
                var empty = ObjC.Send(cls, "alloc");
                generator = i < 5 ? ObjC.SendInt(empty, ObjC.Selector("initWithStyle:"), i) : ObjC.Send(empty, "init");
            }

            return s_generators[i] = generator;
        }
        finally { ObjC.PoolPop(pool); }
    }
}

/// <summary>A Mac trackpad's three kinds of feedback, which AppKit plays while a finger rests on it.</summary>
internal static class MacHaptics
{
    const nint Generic = 0, Alignment = 1, LevelChange = 2;
    const nint Now = 1;

    /// <summary>The kind nearest to one: a step of a choice is AppKit's alignment, a firm knock its change of level.</summary>
    internal static nint PatternOf(Haptic haptic) => haptic switch
    {
        Haptic.Selection or Haptic.LightImpact or Haptic.SoftImpact => Alignment,
        Haptic.MediumImpact or Haptic.HeavyImpact or Haptic.RigidImpact => LevelChange,
        _ => Generic,
    };

    public static void Play(Haptic haptic)
    {
        if (!ObjC.LoadAppKit())
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var performer = ObjC.Send(ObjC.Class("NSHapticFeedbackManager"), "defaultPerformer");
            ObjC.SendIntInt(performer, ObjC.Selector("performFeedbackPattern:performanceTime:"), PatternOf(haptic), Now);
        }
        finally { ObjC.PoolPop(pool); }
    }
}
