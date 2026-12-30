using System.Diagnostics;

namespace Iodine.CSUI;

/// <summary>Represents where a pen was at one moment, how hard it pressed and how it was held.</summary>
/// <remarks>
/// A pen that can't tell one of these leaves it at its default: it presses with 0.5 while it touches, and stands upright.
/// </remarks>
/// <param name="Position">Where its tip was, in logical pixels of the window. <see cref="MouseMoveEvent.LocalPosition"/> is in the node's own; a node's <c>ToLocal</c> gives any sample's.</param>
/// <param name="Pressure">How hard it pressed, from 0 to 1, the most the pen can tell; 0 while it hovers.</param>
public readonly record struct PenSample(Point Position, float Pressure)
{
    /// <summary>Gets or initializes how steeply the pen is held.</summary>
    /// <value>The angle between the pen and the screen, in degrees: 90 upright, 0 lying flat. The default is 90.</value>
    public float Altitude { get; init; } = 90;

    /// <summary>Gets or initializes which way the pen leans.</summary>
    /// <value>Where its far end points, seen from above, in degrees clockwise from the right: 90 is toward the bottom of the window. The default is 0, as it is for an upright pen.</value>
    public float Azimuth { get; init; }

    /// <summary>Gets or initializes how far the pen is turned about its own length, as an Apple Pencil Pro and some tablets' pens tell.</summary>
    /// <value>The angle, in degrees, from -180 to 180. The default is 0.</value>
    public float Roll { get; init; }

    /// <summary>Gets or initializes how far the pen is from the screen while it hovers.</summary>
    /// <value>The distance, from 0 on the screen to 1 as far as the pen is seen. The default is 0.</value>
    public float Distance { get; init; }

    /// <summary>Gets or initializes when the pen was there, to tell its speed.</summary>
    /// <value>The time, in ticks of <see cref="Stopwatch"/>. The default is 0, where the platform doesn't say.</value>
    public long Timestamp { get; init; }
}

/// <summary>Represents what a pen says with a move, a press or a release beyond where it is.</summary>
/// <remarks>
/// <para>
/// A pen tells its place more often than a window draws. <see cref="Samples"/> are all since the event before, so a
/// stroke through them is as smooth as the hand drew it, and <see cref="Predicted"/> are where the system expects it to
/// go next: draw them after the stroke's end so that it keeps up with the tip, and leave them out as the next event comes.
/// </para>
/// <para>
/// A window fills the same instance for each event, so nothing is allocated while a pen draws. Copy what is wanted: it is
/// the event's only until its handler returns.
/// </para>
/// </remarks>
public sealed class PenInput
{
    private PenSample[] _samples;
    private PenSample[] _predicted;
    private int _count;
    private int _guesses;

    /// <summary>Initializes a new instance of the <see cref="PenInput"/> class.</summary>
    /// <remarks>An app makes one to test what it draws: a window makes those of a real pen.</remarks>
    /// <param name="samples">Where the pen was, oldest first; the last is where the event is.</param>
    /// <param name="predicted">Where it is expected next, soonest first.</param>
    /// <exception cref="ArgumentException"><paramref name="samples"/> is empty.</exception>
    public PenInput(ReadOnlySpan<PenSample> samples, ReadOnlySpan<PenSample> predicted = default)
    {
        if (samples.IsEmpty)
        {
            throw new ArgumentException("Iodine: A pen's event has at least one sample, where the event is.", nameof(samples));
        }

        (_samples, _predicted) = (samples.ToArray(), predicted.ToArray());
        (_count, _guesses) = (samples.Length, predicted.Length);
    }

    /// <summary>Initializes an instance a window fills again and again.</summary>
    internal PenInput() => (_samples, _predicted) = (new PenSample[16], new PenSample[8]);

    /// <summary>Gets where the pen was since the event before, oldest first.</summary>
    /// <value>The samples; at least one, and the last is where the event is.</value>
    public ReadOnlySpan<PenSample> Samples => _samples.AsSpan(0, _count);

    /// <summary>Gets where the pen is expected to go next, soonest first.</summary>
    /// <value>The guesses, which iOS gives for the next frame or so; none elsewhere, and none as the pen lifts.</value>
    public ReadOnlySpan<PenSample> Predicted => _predicted.AsSpan(0, _guesses);

    /// <summary>Gets where the pen is now.</summary>
    /// <value>The last of <see cref="Samples"/>.</value>
    public PenSample Latest => _count > 0 ? _samples[_count - 1] : default;

    /// <summary>Gets or sets a value indicating whether the pen's other end, its eraser, is the one in use.</summary>
    /// <value><see langword="true"/> for the eraser of a tablet's pen; otherwise, <see langword="false"/>. The default is <see langword="false"/>. An Apple Pencil has none: it asks for one with a <see cref="PenGestureEvent"/>.</value>
    public bool IsEraser { get; set; }

    internal void Clear() => (_count, _guesses) = (0, 0);

    internal void Add(in PenSample sample) => Add(ref _samples, ref _count, sample);

    internal void Predict(in PenSample sample) => Add(ref _predicted, ref _guesses, sample);

    private static void Add(ref PenSample[] samples, ref int count, in PenSample sample)
    {
        if (count == samples.Length)
        {
            Array.Resize(ref samples, Math.Max(8, count * 2));
        }

        samples[count++] = sample;
    }
}

/// <summary>Specifies what a hand did to a pen itself, away from the screen.</summary>
public enum PenGesture : byte
{
    /// <summary>Specifies two taps with a finger on the pen's side, on an Apple Pencil from its second generation on.</summary>
    DoubleTap,

    /// <summary>Specifies the pen squeezed, as an Apple Pencil Pro can be.</summary>
    Squeeze,
}

/// <summary>Specifies where in a gesture on a pen an event comes.</summary>
public enum PenGesturePhase : byte
{
    /// <summary>Specifies a squeeze begun.</summary>
    Began,

    /// <summary>Specifies a squeeze going on, as the pen moves.</summary>
    Changed,

    /// <summary>Specifies a squeeze let go, or a double tap, which has no other phase. Act on this one.</summary>
    Ended,

    /// <summary>Specifies a squeeze that came to nothing.</summary>
    Canceled,
}

/// <summary>Specifies what a person has chosen, in the system's settings, for a gesture on a pen to do.</summary>
public enum PenAction : byte
{
    /// <summary>Specifies nothing: the person turned the gesture off.</summary>
    None,

    /// <summary>Specifies switching between the tool in hand and the eraser.</summary>
    SwitchEraser,

    /// <summary>Specifies switching between the tool in hand and the one before it.</summary>
    SwitchPrevious,

    /// <summary>Specifies showing or hiding the colors.</summary>
    ShowColors,

    /// <summary>Specifies showing or hiding what sets the ink: its color, width and opacity.</summary>
    ShowInkAttributes,

    /// <summary>Specifies showing the tools at the pen's tip, or undo and redo where there are none.</summary>
    ShowToolsAtPen,

    /// <summary>Specifies a shortcut of the person's, which the system runs: do nothing.</summary>
    RunShortcut,
}

/// <summary>Represents a double tap on a pen's side, or a squeeze of it.</summary>
/// <param name="Gesture">What the hand did.</param>
/// <param name="Action">What the person has chosen for it to do, which an app should do where it can.</param>
/// <param name="Phase">Where in the gesture the event comes.</param>
public readonly record struct PenGestureEvent(PenGesture Gesture, PenAction Action, PenGesturePhase Phase = PenGesturePhase.Ended)
{
    /// <summary>Gets or initializes where the pen hovers, as to show tools beside its tip.</summary>
    /// <value>The pen, with one sample, or <see langword="null"/> while it is too far from the screen to be seen. It is the event's only until its handler returns.</value>
    public PenInput? Pen { get; init; }
}

/// <summary>Provides what a person has chosen about pens in the system's settings.</summary>
public static class PenSettings
{
    /// <summary>Gets a value indicating whether only a pen should draw, and fingers scroll and zoom instead.</summary>
    /// <value>
    /// iOS's setting <i>Only Draw with Apple Pencil</i>, which is on once one has been paired; <see langword="false"/> elsewhere.
    /// </value>
    /// <remarks>Read it as a stroke begins: it can change while the app runs.</remarks>
    public static bool PenOnlyDrawing => Ask("prefersPencilOnlyDrawing");

    /// <summary>Gets a value indicating whether to show what a tool would do under a pen that hovers.</summary>
    /// <value>iOS's setting for an Apple Pencil's hover; <see langword="true"/> elsewhere.</value>
    public static bool ShowsHoverPreview => !OperatingSystem.IsIOS() || Ask("prefersHoverToolPreview");

    private static bool Ask(string setting) =>
        OperatingSystem.IsIOS() && ObjC.GetBool(ObjC.Class("UIPencilInteraction"), ObjC.Selector(setting)) != 0;
}

/// <summary>Works out how a pen is held from what platforms tell.</summary>
internal static class PenAngles
{
    private const float Degrees = 180 / MathF.PI;

    /// <summary>
    /// The altitude and azimuth of a pen whose lean is told as two angles, how far it tips to the right and how far toward
    /// the bottom, as Pointer Events converts them.
    /// </summary>
    /// <param name="x">How far it leans to the right, in degrees from -90 to 90.</param>
    /// <param name="y">How far it leans toward the bottom.</param>
    /// <returns>The altitude and the azimuth, in degrees.</returns>
    public static (float Altitude, float Azimuth) FromTilt(float x, float y)
    {
        if (x == 0 && y == 0)
        {
            return (90, 0);
        }

        bool flatX = MathF.Abs(x) >= 90, flatY = MathF.Abs(y) >= 90;
        if (flatX || flatY)
        {
            return (0, Turn(MathF.Atan2(flatY ? MathF.Sign(y) : 0, flatX ? MathF.Sign(x) : 0)));
        }

        float tx = MathF.Tan(x / Degrees), ty = MathF.Tan(y / Degrees);
        return (MathF.Atan(1 / MathF.Sqrt(tx * tx + ty * ty)) * Degrees, Turn(MathF.Atan2(ty, tx)));
    }

    /// <summary>An angle in radians as degrees from 0 to 360.</summary>
    public static float Turn(double radians)
    {
        float degrees = (float)(radians * (180 / Math.PI)) % 360;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    /// <summary>An angle in radians as degrees from -180 to 180.</summary>
    public static float HalfTurn(double radians) => Turn(radians) is var d && d > 180 ? d - 360 : d;
}
