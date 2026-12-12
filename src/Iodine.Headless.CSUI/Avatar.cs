using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Where an <see cref="Avatar"/>'s image is: not asked for yet, loading, shown, or failed.</summary>
public enum ImageLoadingStatus : byte { Idle, Loading, Loaded, Error }

/// <summary>
/// A person's picture, with something in its place (initials, an icon) until it has loaded, or if it can't. The image
/// is read and decoded off the UI thread; it comes in once whole, with <see cref="NodeStates.Starting"/> for one frame
/// and <see cref="NodeStates.Ending"/> as it goes, so it can fade.
/// <code>
/// var avatar = new Avatar();
/// avatar.Root(Div().W(32).H(32).Rounded(16)
///     .Child(avatar.Image(Div().SizeFull(), () => user.Value.PhotoPath, alt: user.Value.Name))
///     .Child(avatar.Fallback(Div().SizeFull(), () => Text(user.Value.Initials), TimeSpan.FromMilliseconds(600))));
/// </code>
/// </summary>
public sealed class Avatar
{
    readonly Signal<ImageLoadingStatus> _status = Signal(ImageLoadingStatus.Idle);

    /// <summary>Where the image is. Read as a signal.</summary>
    public ImageLoadingStatus Status => _status.Value;

    /// <summary>Make <paramref name="node"/> the avatar's root, holding its image and fallback.</summary>
    public Node Root(Node node) => node;

    /// <summary>
    /// Load the image at <paramref name="path"/> (read as a signal; a new path loads anew, and a load overtaken by
    /// another is dropped) and show it in <paramref name="into"/> once loaded. <paramref name="alt"/> names it for
    /// screen readers; without it the picture is decoration. <paramref name="onStatusChange"/> hears Loading, Loaded and
    /// Error as they happen. <paramref name="keepMounted"/> keeps the image node in the tree throughout, hidden from
    /// screen readers until loaded. Returns <paramref name="into"/>.
    /// </summary>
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
                    return;   // a newer path took over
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

    /// <summary>
    /// Show what <paramref name="build"/> makes in <paramref name="into"/> while the image isn't loaded: after
    /// <paramref name="delay"/>, if given, so a quick load shows no flash of it. Returns <paramref name="into"/>.
    /// </summary>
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
