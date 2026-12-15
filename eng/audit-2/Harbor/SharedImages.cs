using Iodine.CSUI;

namespace Harbor;

/// <summary>
/// One load per file however many ask for it, written against the public API alone. Each caller's cancellation is its
/// own; the load stops when the last one gives up. A file that changed loads again, a failure is not kept, and a
/// decoded image is kept only while something shows it.
/// </summary>
public sealed class SharedImages
{
    sealed class Entry
    {
        public required CancellationTokenSource Stop { get; init; }
        public required Task<ImageData> Load { get; init; }
        public int Waiting;
    }

    readonly record struct Version(string Path, long Written, long Length);

    readonly Lock _gate = new();
    readonly Dictionary<Version, Entry> _loading = [];
    readonly Dictionary<Version, WeakReference<ImageData>> _loaded = [];

    public int Decodes { get; private set; }

    public Task<ImageData> Get(string path, CancellationToken cancel = default) => Task.Run(() => Find(path, cancel), cancel);

    async Task<ImageData> Find(string path, CancellationToken cancel)
    {
        var file = new FileInfo(path);
        var key = new Version(path, file.Exists ? file.LastWriteTimeUtc.Ticks : 0, file.Exists ? file.Length : 0);
        Entry entry;
        lock (_gate)
        {
            if (_loaded.TryGetValue(key, out var kept) && kept.TryGetTarget(out var image))
            {
                return image;
            }

            if (!_loading.TryGetValue(key, out entry!))
            {
                var stop = new CancellationTokenSource();
                entry = _loading[key] = new Entry { Stop = stop, Load = ImageData.LoadAsync(path, stop.Token) };
                Decodes++;
            }

            entry.Waiting++;
        }

        try
        {
            var image = await entry.Load.WaitAsync(cancel).ConfigureAwait(false);
            lock (_gate)
            {
                _loaded[key] = new WeakReference<ImageData>(image);
            }

            return image;
        }
        finally
        {
            lock (_gate)
            {
                if (--entry.Waiting == 0)
                {
                    _loading.Remove(key);
                    entry.Stop.Cancel();
                }
            }
        }
    }
}
