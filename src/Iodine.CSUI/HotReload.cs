using System.Reflection.Metadata;

[assembly: MetadataUpdateHandler(typeof(Iodine.CSUI.HotReload))]

namespace Iodine.CSUI;

/// <summary>
/// Hot reload: once <c>dotnet watch</c> or an IDE has swapped new method bodies into the running app, every signal
/// window builds its tree again from its root function, on its own thread. Signals the app keeps outside its root
/// function keep their values; what the root function made (nodes, bindings, effects, key bindings) is disposed and
/// made again by the new code. Under Native AOT nothing is ever reloaded and this does nothing.
/// </summary>
/// <remarks>
/// The runtime calls <see cref="UpdateApplication"/> by name, from whatever thread applied the update. Iodine keeps no
/// cache built by reflecting over app types, so it has no <c>ClearCache</c> to offer.
/// </remarks>
internal static class HotReload
{
    static readonly List<(WeakReference<UiStore> Store, WeakReference<Dispatcher> Dispatcher)> s_threads = new();

    internal static void Register(UiStore store)
    {
        var entry = (new WeakReference<UiStore>(store), new WeakReference<Dispatcher>(Dispatcher.Current));
        lock (s_threads)
        {
            s_threads.RemoveAll(static t => !t.Store.TryGetTarget(out _) || !t.Dispatcher.TryGetTarget(out _));
            s_threads.Add(entry);
        }
    }

    /// <summary>The runtime's call after an update: each UI thread rebuilds its windows at its next pass.</summary>
    internal static void UpdateApplication(Type[]? types)
    {
        lock (s_threads)
        {
            foreach (var (store, dispatcher) in s_threads)
            {
                if (store.TryGetTarget(out var s) && dispatcher.TryGetTarget(out var d))
                {
                    PostRebuild(s, d);
                }
            }
        }
    }

    /// <summary>Whether a hot reload reaches <paramref name="store"/>'s windows, through <paramref name="dispatcher"/>.</summary>
    internal static bool Reaches(UiStore store, Dispatcher dispatcher)
    {
        lock (s_threads)
        {
            foreach (var (s, d) in s_threads)
            {
                if (d.TryGetTarget(out var held) && held == dispatcher && s.TryGetTarget(out var live) && live == store)
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static void PostRebuild(UiStore store, Dispatcher dispatcher) =>
        dispatcher.Post(static s => ((UiStore)s!).RebuildWindows(), store);
}
