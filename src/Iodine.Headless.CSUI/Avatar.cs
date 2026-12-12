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
///     .Child(avatar.Image(Div().SizeFull(), () => user.Value.PhotoPath, alt: user.Value.Name))
///     .Child(avatar.Fallback(Div().SizeFull(), () => Text(user.Value.Initials), TimeSpan.FromMilliseconds(600))));
/// </code>
/// </summary>
/// <remarks>
/// The image is read and decoded off the UI thread. It comes in once whole, with <see cref="NodeStates.Starting"/> for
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
    /// <param name="path">A function, read as a signal, that gives the image's path; a new path loads anew.</param>
    /// <param name="alt">The text that names the picture for screen readers, or <see langword="null"/> for a picture that is decoration.</param>
    /// <param name="fit">How the image fits its box.</param>
    /// <param name="keepMounted">Whether the image node stays in the tree throughout, hidden from screen readers until loaded.</param>
    /// <param name="onStatusChange">The handler that hears <see cref="ImageLoadingStatus.Loading"/>, <see cref="ImageLoadingStatus.Loaded"/> and <see cref="ImageLoadingStatus.Error"/> as they happen, or <see langword="null"/> for none.</param>
    /// <returns>The node the image is shown in.</returns>
    /// <remarks>A load overtaken by a newer path is dropped. An empty path is an error.</remarks>
    public Node Image(Node into, Func<string?> path, string? alt = null, ImageFit fit = ImageFit.Cover, bool keepMounted = false,
        Action<ImageLoadingStatus>? onStatusChange = null)
    {
        var image = Signal<ImageData?>(null);
        var dispatcher = Dispatcher.Current;
        CancellationTokenSource? loading = null;
        int generation = 0;

        void Report(ImageLoadingStatus status)
        {
            if (_status.Peek() == status)
            {
                return;
            }

            onStatusChange?.Invoke(status);
            _status.Value = status;
        }

        Effect(() =>
        {
            var source = path();
            using var _ = UntrackScope();
            loading?.Cancel();
            int at = ++generation;
            if (string.IsNullOrEmpty(source))
            {
                Report(ImageLoadingStatus.Error);
                return;
            }
            Report(ImageLoadingStatus.Loading);
            var cancel = loading = new CancellationTokenSource();
            ImageData.LoadAsync(source, cancel.Token).ContinueWith(t => dispatcher.Post(() =>
            {
                if (at != generation)
                {
                    return;
                }

                if (t.IsCompletedSuccessfully && t.Result.Width > 0)
                {
                    image.Value = t.Result;
                    Report(ImageLoadingStatus.Loaded);
                }
                else
                {
                    Report(ImageLoadingStatus.Error);
                }
            }), TaskScheduler.Default);
        });
        OnCleanup(() =>
        {
            loading?.Cancel();
            generation++;
            _status.Value = ImageLoadingStatus.Idle;
        });

        var presence = new Presence(() => _status.Value == ImageLoadingStatus.Loaded);
        Node Build()
        {
            var node = UI.Image(() => image.Value, fit);
            if (!string.IsNullOrEmpty(alt))
            {
                node.Label(alt);
            }

            return presence.Part(node);
        }
        if (keepMounted)
        {
            into.Child(Build().Bind(() => _status.Value != ImageLoadingStatus.Loaded, static (n, hidden) => n.AccessibilityHidden(hidden)));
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
