namespace Iodine.CSUI;

/// <summary>
/// Where the framework reports what goes wrong away from any call that could throw it to the app: errors no error
/// boundary took, and messages from the GPU, the accessibility adapter and the platform.
/// </summary>
/// <remarks>
/// Nothing is written to the console. With no handler, a message goes to <see cref="System.Diagnostics.Trace"/>, which a
/// debugger shows, and an unhandled error ends the app as it would without this class.
/// </remarks>
public static class Diagnostics
{
    /// <summary>
    /// Occurs when an error that no error boundary took reaches the framework's loop: from an event handler, a timer,
    /// work posted to a dispatcher, the effects a write ran, or a hot reload's rebuild.
    /// </summary>
    /// <remarks>
    /// It is raised on the thread the error happened on, before the error goes on. Setting
    /// <see cref="UnhandledErrorEventArgs.Handled"/> keeps the app running: the loop moves on to its next event, and
    /// the error goes no further. A failed rebuild is shown in its window either way.
    /// </remarks>
    public static event EventHandler<UnhandledErrorEventArgs>? UnhandledError;

    /// <summary>
    /// Occurs when part of the system outside the app's code reports a problem (a GPU validation error, an
    /// accessibility adapter that failed or is missing), or the framework finds a mistake of the app's that shows only as
    /// a wrong picture: a layout rule that never settles.
    /// </summary>
    /// <remarks>It may be raised on a thread other than the UI thread, as the accessibility adapter's own.</remarks>
    public static event Action<DiagnosticMessage>? Message;

    /// <summary>
    /// Offer an error that no boundary took to <see cref="UnhandledError"/>. Returns whether a handler handled it; for
    /// an exception filter, <c>catch (Exception e) when (Diagnostics.Handled(e))</c>, so an error left unhandled goes on
    /// with its stack as it was.
    /// </summary>
    internal static bool Handled(Exception error)
    {
        var handlers = UnhandledError;
        if (handlers is null)
        {
            return false;
        }

        var args = new UnhandledErrorEventArgs(error);
        handlers(null, args);
        return args.Handled;
    }

    /// <summary>
    /// Report a message from outside the app's code to <see cref="Message"/>, or to the trace with no handler. Callers
    /// include callbacks from native code, which an exception must not unwind into, so a handler that throws is noted
    /// in the trace and goes no further.
    /// </summary>
    internal static void Report(DiagnosticOrigin origin, string text, Exception? error = null)
    {
        var handlers = Message;
        if (handlers is null)
        {
            System.Diagnostics.Trace.WriteLine($"Iodine [{origin}]: {text}{(error is null ? "" : " " + error)}");
            return;
        }

        try { handlers(new DiagnosticMessage(origin, text, error)); }
        catch (Exception thrown)
        {
            System.Diagnostics.Trace.WriteLine($"Iodine: a Diagnostics.Message handler threw while given \"{text}\": {thrown}");
        }
    }
}

/// <summary>Provides the error for <see cref="Diagnostics.UnhandledError"/>.</summary>
public sealed class UnhandledErrorEventArgs : EventArgs
{
    internal UnhandledErrorEventArgs(Exception error) => Error = error;

    /// <summary>Gets the error.</summary>
    /// <value>The exception that no error boundary took.</value>
    public Exception Error { get; }

    /// <summary>Gets or sets a value indicating whether the app has dealt with the error.</summary>
    /// <value><see langword="true"/> to keep the app running; <see langword="false"/>, the default, to let the error go
    /// on and end it.</value>
    public bool Handled { get; set; }
}

/// <summary>Represents a problem that no call of the app's could have thrown to it.</summary>
public sealed class DiagnosticMessage
{
    internal DiagnosticMessage(DiagnosticOrigin origin, string text, Exception? error)
    {
        Origin = origin;
        Text = text;
        Error = error;
    }

    /// <summary>Gets where the message came from.</summary>
    /// <value>The part of the system that reported it.</value>
    public DiagnosticOrigin Origin { get; }

    /// <summary>Gets what happened.</summary>
    /// <value>The message, in English.</value>
    public string Text { get; }

    /// <summary>Gets the exception behind the message, if there was one.</summary>
    /// <value>The exception, or <see langword="null"/>.</value>
    public Exception? Error { get; }

    /// <inheritdoc />
    public override string ToString() => $"{Origin}: {Text}";
}

/// <summary>Specifies the part of the system a <see cref="DiagnosticMessage"/> came from.</summary>
public enum DiagnosticOrigin
{
    /// <summary>Represents the GPU driver or wgpu: a validation error, an out-of-memory error, a lost device.</summary>
    Gpu,

    /// <summary>Represents the accessibility adapter that screen readers talk to.</summary>
    Accessibility,

    /// <summary>Represents the window system and its dialogs.</summary>
    Platform,

    /// <summary>Represents an image file that could not be read or decoded.</summary>
    Image,

    /// <summary>Represents a rule of the app's that reads the layout and keeps changing what it read.</summary>
    Layout,
}
