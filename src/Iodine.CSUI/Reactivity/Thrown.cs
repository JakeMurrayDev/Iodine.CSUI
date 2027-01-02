using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

/// <summary>
/// What cleanups, or other parts of an app's code, threw so far. Whoever has several things go collects it over all of
/// them, so that one that throws stops none of the rest, and throws it at the end.
/// </summary>
internal struct Thrown
{
    const string Cleanups = "Iodine: more than one cleanup threw while disposing.";

    ExceptionDispatchInfo? _first;
    List<Exception>? _all;

    public readonly bool Any => _first is not null;

    public void Add(Exception error)
    {
        if (_first is null)
        {
            _first = ExceptionDispatchInfo.Capture(error);
        }
        else
        {
            (_all ??= [_first.SourceException]).Add(error);
        }
    }

    /// <summary>The one error as it was thrown, or an <see cref="AggregateException"/> of them all; null when there is none.</summary>
    public readonly ExceptionDispatchInfo? Error => All(Cleanups);

    public readonly void Throw(string several = Cleanups) => All(several)?.Throw();

    readonly ExceptionDispatchInfo? All(string several) => _all is null
        ? _first
        : ExceptionDispatchInfo.Capture(new AggregateException(several, _all).Flatten());
}
