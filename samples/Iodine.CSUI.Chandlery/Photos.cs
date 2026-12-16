using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Chandlery;

/// <summary>Photos of one size. The ones shown last are kept, so going back to them is at once, and the rest are let go.</summary>
/// <param name="store">Where they come from.</param>
/// <param name="width">How wide they are.</param>
/// <param name="keeps">How many are kept.</param>
public sealed class Photos(IStore store, int width, int keeps)
{
    readonly Dictionary<int, (ImageData Image, long Seen)> _kept = [];
    long _seen;

    /// <summary>How many are kept now.</summary>
    public int Count => _kept.Count;

    /// <summary>The photo of whichever ware a function gives, fetched when there is none of it yet.</summary>
    public Photo Of(Func<Ware?> ware) => new(this, ware);

    internal ImageData? Kept(int id)
    {
        if (!_kept.TryGetValue(id, out var kept))
        {
            return null;
        }

        _kept[id] = kept with { Seen = ++_seen };
        return kept.Image;
    }

    internal async Task<(int Id, ImageData Image)> Fetch(Ware ware, CancellationToken cancel) => (ware.Id, await store.Fetch(ware, width, cancel));

    internal void Keep(int id, ImageData image)
    {
        _kept[id] = (image, ++_seen);
        if (_kept.Count > keeps)
        {
            _kept.Remove(_kept.MinBy(static k => k.Value.Seen).Key);
        }
    }
}

/// <summary>The photo of a ware, as it comes: never that of the ware shown before.</summary>
public sealed class Photo
{
    readonly Resource<(int Id, ImageData Image)> _fetched;
    readonly Memo<ImageData?> _image;

    internal Photo(Photos photos, Func<Ware?> ware)
    {
        _fetched = Resource(() => ware() is { } w && photos.Kept(w.Id) is null ? w : null, photos.Fetch);
        _image = Memo(() =>
        {
            if (ware() is not { } w)
            {
                return null;
            }

            var (id, image) = _fetched.Latest;
            if (image is not null && id == w.Id && photos.Kept(id) is null)
            {
                photos.Keep(id, image);
            }

            return photos.Kept(w.Id);
        });
    }

    /// <summary>The photo, or <see langword="null"/> until it is here.</summary>
    public ImageData? Image => _image.Value;

    /// <summary>Whether it could not be fetched.</summary>
    public bool Failed => _image.Value is null && _fetched.State == ResourceState.Errored;

    /// <summary>Fetch it again.</summary>
    public void Retry() => _fetched.Refetch();
}
