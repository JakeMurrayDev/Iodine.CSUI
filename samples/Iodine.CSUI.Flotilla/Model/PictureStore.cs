namespace Iodine.CSUI.Flotilla;

/// <summary>A picture from the server, which is nothing until it is here.</summary>
sealed class Picture(Media media)
{
    public Media Media => media;

    public Signal<ImageData?> Image { get; } = new(null);

    public long Used { get; set; }

    public long Bytes { get; set; }
}

/// <summary>
/// The pictures shown lately. Each is asked for the first time it is wanted, and once they take more than a budget those
/// used longest ago are let go of. One that still shows somewhere goes on showing, as what shows it has the picture itself.
/// </summary>
sealed class PictureStore(Fleet fleet)
{
    /// <summary>How many bytes of pixels are kept.</summary>
    public const long Budget = 24 << 20;

    readonly Dictionary<Media, Picture> _pictures = [];

    public long Bytes { get; private set; }

    public int Count => _pictures.Count;

    /// <summary>How many were asked for and aren't here yet.</summary>
    public int Awaited => _pictures.Values.Count(static p => p.Bytes == 0);

    /// <summary>A picture now, or <see langword="null"/> until it is here.</summary>
    public ImageData? Of(Media media)
    {
        if (media.Kind == MediaKind.None)
        {
            return null;
        }

        if (!_pictures.TryGetValue(media, out var picture))
        {
            _pictures[media] = picture = new Picture(media);
            fleet.Link.AskMedia(media);
        }

        picture.Used = fleet.Now;
        return picture.Image.Value;
    }

    public void Take(Media media, ImageData? image)
    {
        if (!_pictures.TryGetValue(media, out var picture) || image is null)
        {
            return;
        }

        picture.Bytes = (long)image.Width * image.Height * 4 * (image.Animation?.FrameCount ?? 1);
        picture.Image.Value = image;
        Bytes += picture.Bytes;
        if (Bytes > Budget)
        {
            foreach (var old in _pictures.Values.Where(p => p.Bytes > 0 && p != picture).OrderBy(static p => p.Used).ToArray())
            {
                if (Bytes <= Budget * 3 / 4)
                {
                    break;
                }

                Bytes -= old.Bytes;
                _pictures.Remove(old.Media);
            }
        }
    }
}
