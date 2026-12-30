namespace Iodine.CSUI;

/// <summary>Provides how much the app should spend, as signals on this thread: whether the person saves power, and how warm the device is.</summary>
/// <remarks>
/// <para>Reading one in a binding or a state style follows it, as with <see cref="Preferences"/>. An app shows less while
/// <see cref="IsScarce"/> is on: a flat background for a blurred one, a still picture for a playing one, fewer updates of
/// something live.</para>
/// <para>The framework itself no longer asks a 120 Hz iPhone for its full rate after a touch while power is scarce, and
/// changes nothing that can be seen. iOS and macOS say all this. Elsewhere nothing is ever scarce.</para>
/// </remarks>
public static class Power
{
    sealed class State
    {
        public readonly Signal<PowerState> Now = new(default);
        public PowerState Heard;
        public bool Following;
    }

    [ThreadStatic] static State? t_state;
    static State S => t_state ??= new State();

    /// <summary>Gets a value indicating whether Low Power Mode is on.</summary>
    /// <value><see langword="true"/> if the person saves power; otherwise, <see langword="false"/>.</value>
    public static bool LowPower => S.Now.Value.LowPower;

    /// <summary>Gets how warm the device is.</summary>
    /// <value>The level the system judges it to be at.</value>
    public static HeatLevel Heat => S.Now.Value.Heat;

    /// <summary>Gets a value indicating whether the app should do with less.</summary>
    /// <value><see langword="true"/> in Low Power Mode, and while the device is <see cref="HeatLevel.Serious"/> or worse; otherwise, <see langword="false"/>.</value>
    public static bool IsScarce => S.Now.Value.IsScarce;

    /// <summary>Sets the state, as for a test or for a switch in the app's own settings.</summary>
    /// <param name="state">The state, which stays until the system's changes.</param>
    public static void Set(PowerState state) => S.Now.Value = state;

    /// <summary>Reads the system's state now, and again whenever it changes.</summary>
    /// <remarks>A window on a platform does this when mounted. A headless host never does, so a test sees what it sets.</remarks>
    public static void FollowSystem()
    {
        var s = S;
        if (!s.Following)
        {
            s.Following = true;
            Hear(Platform.Power);
            Platform.PowerChanged += static () => Hear(Platform.Power);
        }
    }

    /// <summary>Takes what the system says now, leaving alone what it says as it did before: the app may have set that.</summary>
    internal static void Hear(PowerState now)
    {
        var s = S;
        if (now != s.Heard)
        {
            s.Heard = now;
            Set(now);
        }
    }
}
