namespace Iodine.CSUI;

/// <summary>
/// One read and one decoding of a file however many ask for it. Each caller's cancellation is its own: the load stops
/// once the last one has given up. A file asked for with other colors is another image. An image is remembered only while something holds it, a failure never is, and a file
/// whose time or length changed is read again.
/// </summary>
internal static class ImageLoads
{
    sealed class Load
    {
        public required CancellationTokenSource Stop { get; init; }
        public required Task<ImageData> Task { get; init; }
        public int Waiting;
    }

    readonly record struct FileVersion(string Path, long Written, long Length, ColorRange Range);

    const int FirstSweep = 64;

    static readonly Lock s_gate = new();
    static readonly Dictionary<FileVersion, Load> s_loading = [];
    static readonly Dictionary<FileVersion, WeakReference<ImageData>> s_loaded = [];
    static int s_sweepAt = FirstSweep;

    /// <summary>How many files are remembered, those whose image is gone but not yet swept out included.</summary>
    internal static int Remembered
    {
        get
        {
            lock (s_gate)
            {
                return s_loaded.Count;
            }
        }
    }

    /// <summary>Finds the image of a file, loading it if nothing has it. Nothing is read or opened on the caller's thread.</summary>
    internal static Task<ImageData> Get(string path, ColorRange range, CancellationToken cancel) => Task.Run(() => Find(path, range, cancel), cancel);

    static async Task<ImageData> Find(string path, ColorRange range, CancellationToken cancel)
    {
        var file = new FileInfo(path);
        var key = new FileVersion(file.FullName, file.Exists ? file.LastWriteTimeUtc.Ticks : 0, file.Exists ? file.Length : 0, range);
        Load load;
        lock (s_gate)
        {
            if (s_loaded.TryGetValue(key, out var kept) && kept.TryGetTarget(out var image))
            {
                return image;
            }

            if (!s_loading.TryGetValue(key, out load!))
            {
                var stop = new CancellationTokenSource();
                load = s_loading[key] = new Load { Stop = stop, Task = Task.Run(() => Read(key, stop.Token), stop.Token) };
            }

            load.Waiting++;
        }

        try
        {
            return await load.Task.WaitAsync(cancel).ConfigureAwait(false);
        }
        finally
        {
            bool last;
            lock (s_gate)
            {
                last = --load.Waiting == 0;
                if (last)
                {
                    s_loading.Remove(key);
                }
            }

            if (last)
            {
                load.Stop.Cancel();
            }
        }
    }

    static async Task<ImageData> Read(FileVersion key, CancellationToken stop)
    {
        var bytes = await File.ReadAllBytesAsync(key.Path, stop).ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();
        var image = ImageData.Decode(bytes, key.Range);
        lock (s_gate)
        {
            if (s_loaded.Count >= s_sweepAt)
            {
                Sweep();
            }

            s_loaded[key] = new WeakReference<ImageData>(image);
        }

        return image;
    }

    static void Sweep()
    {
        foreach (var (key, kept) in s_loaded)
        {
            if (!kept.TryGetTarget(out _))
            {
                s_loaded.Remove(key);
            }
        }

        s_sweepAt = Math.Max(FirstSweep, s_loaded.Count * 2);
    }
}
