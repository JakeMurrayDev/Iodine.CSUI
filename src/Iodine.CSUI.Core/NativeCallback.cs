using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

/// <summary>
/// Carries an exception from a native callback to the code that made the native call: a managed exception can't unwind
/// through native frames, so a callback keeps it here and the caller throws it once the native call returns.
/// </summary>
internal static class NativeCallback
{
    [ThreadStatic] static ExceptionDispatchInfo? t_error;

    /// <summary>Keeps the first exception a callback caught on this thread until <see cref="Rethrow"/>.</summary>
    /// <param name="error">The exception.</param>
    internal static void Keep(Exception error) => t_error ??= ExceptionDispatchInfo.Capture(error);

    /// <summary>Throws the exception a callback kept on this thread during the native call that just returned, if any.</summary>
    internal static void Rethrow()
    {
        var error = t_error;
        if (error != null)
        {
            t_error = null;
            error.Throw();
        }
    }
}
