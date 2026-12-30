using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies where an <see cref="Avatar"/>'s image is: not asked for yet, loading, shown, or failed.</summary>
public enum ImageLoadingStatus : byte
{
    /// <summary>Specifies that no image has been asked for yet.</summary>
    Idle,

    /// <summary>Specifies that the image is being read and decoded.</summary>
    Loading,

    /// <summary>Specifies that the image has loaded and shows.</summary>
    Loaded,

    /// <summary>Specifies that the image could not be loaded, or that there is no path.</summary>
    Error,
}

/// <summary>
/// A person's picture, with something in its place (initials, an icon) until it has loaded, or if it can't.
/// <code>
/// var avatar = new Avatar();
/// avatar.Root(Div().W(32).H(32).Rounded(16)
///     .Child(avatar.Image(Div().SizeFull(), () => user.Value.PhotoPath, alt: () => user.Value.Name))
///     .Child(avatar.Fallback(Div().SizeFull(), () => Text(user.Value.Initials), TimeSpan.FromMilliseconds(600))));
/// </code>
/// </summary>
/// <remarks>
/// The image is read and decoded off the UI thread, once for a file however many avatars show it. It comes in once whole, with <see cref="NodeStates.Starting"/> for
/// one frame and <see cref="NodeStates.Ending"/> as it goes, so it can fade.
/// </remarks>
public sealed class Avatar
{
    readonly Signal<ImageLoadingStatus> _status = Signal(ImageLoadingStatus.Idle);

    /// <summary>Initializes a new instance of the <see cref="Avatar"/> class.</summary>
    public Avatar()
    {
    }

    /// <summary>Gets where the image is, read as a signal.</summary>
    /// <value>The image's loading status.</value>
    public ImageLoadingStatus Status => _status.Value;

    /// <summary>Makes a node the avatar's root, holding its image and fallback.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node) => node;

    /// <summary>Loads an image and shows it in a node once loaded.</summary>
    /// <param name="into">The node to show the image in.</param>
    /// <param name="path">A function, read as a signal, that gives the image's path, or whatever <paramref name="load"/> finds one by; a new path loads anew.</param>
    /// <param name="alt">A function, read as a signal, that gives the text naming the picture for screen readers; or <see langword="null"/> for a picture that is decoration, as one is while its text is empty.</param>
    /// <param name="fit">How the image fits its box.</param>
    /// <param name="keepMounted">Whether the image node stays in the tree throughout, hidden from screen readers until loaded.</param>
    /// <param name="onStatusChange">The handler that hears <see cref="ImageLoadingStatus.Loading"/>, <see cref="ImageLoadingStatus.Loaded"/> and <see cref="ImageLoadingStatus.Error"/> as they happen, or <see langword="null"/> for none.</param>
    /// <param name="load">The function that loads the image of a path, such as one that asks a server; or <see langword="null"/> to read the file there with <see cref="ImageData.LoadAsync(string, ColorRange, CancellationToken)"/>.</param>
    /// <returns>The node the image is shown in.</returns>
    /// <remarks>
    /// A load overtaken by a newer path is cancelled, and dropped if it ends all the same. An empty path is an error.
    /// <paramref name="load"/> is called on this thread, so it should return its task at once.
    /// </remarks>
    public Node Image(Node into, Func<string?> path, Func<string?>? alt = null, ImageFit fit = ImageFit.Cover, bool keepMounted = false,
        Action<ImageLoadingStatus>? onStatusChange = null, Func<string, CancellationToken, Task<ImageData>>? load = null)
    {
        var image = Signal<ImageData?>(null);
        var dispatcher = Dispatcher.Current;
        CancellationTokenSource? loading = null;
        int generation = 0;
        load ??= ImageData.LoadAsync;

        Effect(() =>
        {
            var source = path();
            using var _ = UntrackScope();
            loading?.Cancel();
            int at = ++generation;
            if (string.IsNullOrEmpty(source))
            {
                Report(ImageLoadingStatus.Error, onStatusChange);
                return;
            }
            Report(ImageLoadingStatus.Loading, onStatusChange);
            var cancel = loading = new CancellationTokenSource();
            load(source, cancel.Token).ContinueWith(t => dispatcher.Post(() =>
            {
                if (at != generation)
                {
                    return;
                }

                if (t.IsCompletedSuccessfully && t.Result.Width > 0)
                {
                    image.Value = t.Result;
                    Report(ImageLoadingStatus.Loaded, onStatusChange);
                }
                else
                {
                    Report(ImageLoadingStatus.Error, onStatusChange);
                }
            }), TaskScheduler.Default);
        });
        OnCleanup(() =>
        {
            loading?.Cancel();
            generation++;
            _status.Value = ImageLoadingStatus.Idle;
        });

        return Show(into, image, alt, fit, keepMounted);
    }

    /// <summary>Shows an image the app already has in a node.</summary>
    /// <param name="into">The node to show the image in.</param>
    /// <param name="image">A function, read as a signal, that gives the image, or <see langword="null"/> while there is none.</param>
    /// <param name="alt">A function, read as a signal, that gives the text naming the picture for screen readers; or <see langword="null"/> for a picture that is decoration, as one is while its text is empty.</param>
    /// <param name="fit">How the image fits its box.</param>
    /// <param name="keepMounted">Whether the image node stays in the tree throughout, hidden from screen readers while there is no image.</param>
    /// <returns>The node the image is shown in.</returns>
    /// <remarks>The avatar is <see cref="ImageLoadingStatus.Loaded"/> while there is an image and <see cref="ImageLoadingStatus.Idle"/> while there is none.</remarks>
    public Node ImageFrom(Node into, Func<ImageData?> image, Func<string?>? alt = null, ImageFit fit = ImageFit.Cover, bool keepMounted = false)
    {
        var shown = Signal<ImageData?>(null);
        Effect(() =>
        {
            var now = image();
            using var _ = UntrackScope();
            if (now is not null)
            {
                shown.Value = now;
            }

            Report(now is null ? ImageLoadingStatus.Idle : ImageLoadingStatus.Loaded, null);
        });
        OnCleanup(() => _status.Value = ImageLoadingStatus.Idle);
        return Show(into, shown, alt, fit, keepMounted);
    }

    void Report(ImageLoadingStatus status, Action<ImageLoadingStatus>? heard)
    {
        if (_status.Peek() == status)
        {
            return;
        }

        heard?.Invoke(status);
        _status.Value = status;
    }

    Node Show(Node into, Signal<ImageData?> image, Func<string?>? alt, ImageFit fit, bool keepMounted)
    {
        var presence = new Presence(() => _status.Value == ImageLoadingStatus.Loaded);
        Node Build()
        {
            var node = UI.Image(() => image.Value, fit);
            if (alt is not null)
            {
                node.Label(() => alt() ?? "");
            }

            return presence.Part(node);
        }
        if (keepMounted)
        {
            into.Child(Build().AccessibilityHidden(() => _status.Value != ImageLoadingStatus.Loaded));
        }
        else
        {
            into.Show(() => presence.Mounted, Build);
        }

        return into;
    }

    /// <summary>Shows a fallback in a node while the image isn't loaded.</summary>
    /// <param name="into">The node to show the fallback in.</param>
    /// <param name="build">The function that builds the fallback.</param>
    /// <param name="delay">How long to wait before showing it, so a quick load shows no flash of it; zero shows it at once.</param>
    /// <returns>The node the fallback is shown in.</returns>
    public Node Fallback(Node into, Func<Node> build, TimeSpan delay = default)
    {
        var elapsed = Signal(delay <= TimeSpan.Zero);
        if (delay > TimeSpan.Zero)
        {
            After(delay, () => elapsed.Value = true);
        }

        return into.Show(() => _status.Value != ImageLoadingStatus.Loaded && elapsed.Value, build);
    }
}
