using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Specifies what a person can choose from their photos.</summary>
[Flags]
public enum MediaKinds : byte
{
    /// <summary>Specifies pictures.</summary>
    Images = 1,

    /// <summary>Specifies videos.</summary>
    Videos = 2,

    /// <summary>Specifies pictures and videos.</summary>
    All = Images | Videos,
}

/// <summary>Provides the system's own view of a person's photos, from which they choose some.</summary>
/// <remarks>
/// On an iPhone or iPad the picker runs outside the app, which sees only what was chosen. So it asks for no permission, and the
/// app's <c>Info.plist</c> needs none. On a desktop it is the file dialog, with the formats that can be shown there.
/// </remarks>
public static class MediaPicker
{
    /// <summary>Has the person choose photos.</summary>
    /// <param name="kinds">What they can choose.</param>
    /// <param name="limit">The most they can choose, or 0 for any number.</param>
    /// <param name="owner">The window the picker belongs to, or <see langword="null"/> for the one in front on iOS and for none on a desktop.</param>
    /// <returns>
    /// A task that completes on the UI thread with what they chose, in the order they chose it, or with <see langword="null"/> if
    /// they cancelled. Nothing is loaded yet: ask each for its picture or its file.
    /// </returns>
    /// <remarks>A desktop's file dialog knows one or several, but no limit in between, so there only the first are returned.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is negative, or <paramref name="kinds"/> names nothing.</exception>
    /// <exception cref="InvalidOperationException">This isn't the UI thread, or on iOS, no window is open.</exception>
    public static Task<PickedMedia[]?> Pick(MediaKinds kinds = MediaKinds.Images, int limit = 1, PlatformWindow? owner = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        if (kinds is not (MediaKinds.Images or MediaKinds.Videos or MediaKinds.All))
        {
            throw new ArgumentOutOfRangeException(nameof(kinds), "Iodine: Choose from pictures, videos or both.");
        }

        return OperatingSystem.IsIOS() ? PhotoSheet.Pick(kinds, limit, owner) : FromFiles(kinds, limit, owner);
    }

    static async Task<PickedMedia[]?> FromFiles(MediaKinds kinds, int limit, PlatformWindow? owner)
    {
        if (await Dialogs.OpenFile(new[] { FilterFor(kinds) }, many: limit != 1, owner: owner) is not { } paths)
        {
            return null;
        }

        var picked = new PickedMedia[limit == 0 ? paths.Length : Math.Min(limit, paths.Length)];
        for (int i = 0; i < picked.Length; i++)
        {
            picked[i] = new PickedMedia(paths[i]);
        }

        return picked;
    }

    /// <summary>The files a desktop offers: what <see cref="ImageData"/> reads, and on macOS what the system does.</summary>
    internal static FileFilter FilterFor(MediaKinds kinds)
    {
        string images = OperatingSystem.IsMacOS() ? "png;jpg;jpeg;gif;heic;heif;tif;tiff;webp;bmp" : "png;jpg;jpeg;gif;bmp";
        return kinds switch
        {
            MediaKinds.Images => new("Images", images),
            MediaKinds.Videos => new("Videos", PickedMedia.VideoTypes),
            _ => new("Images and videos", images + ";" + PickedMedia.VideoTypes),
        };
    }
}

/// <summary>Represents a picture or a video a person chose, which is loaded only when asked for.</summary>
/// <remarks>
/// It stays usable until the app lets go of it. To have the picture at the next start, <see cref="Save"/> it in a folder of the
/// app's.
/// </remarks>
public sealed partial class PickedMedia
{
    internal const string VideoTypes = "mp4;mov;m4v;avi;mkv;webm";
    const string Runtime = "/usr/lib/libobjc.A.dylib", Movie = "public.movie", Image = "public.image";

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr LoadFile(IntPtr provider, IntPtr selector, IntPtr type, IntPtr handler);

    /// <summary>How many pictures are decoded at once: a phone runs out of memory before it runs out of cores.</summary>
    static readonly SemaphoreSlim s_turns = new(2);

    readonly string? _path;
    readonly IntPtr _provider;

    /// <summary>A file on a desktop.</summary>
    internal PickedMedia(string path)
    {
        _path = path;
        Name = Path.GetFileName(path);
        IsVideo = VideoTypes.Split(';').Contains(Path.GetExtension(path).TrimStart('.'), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>An NSItemProvider, as the photo picker gives for each.</summary>
    internal PickedMedia(IntPtr provider)
    {
        _provider = ObjC.Send(provider, "retain");
        Name = ObjC.String(ObjC.Send(provider, "suggestedName")) ?? "";
        IsVideo = Conforms(Movie) && !Conforms(Image);
    }

    /// <summary>Lets go of the provider.</summary>
    ~PickedMedia()
    {
        if (_provider != 0)
        {
            ObjC.Release(_provider);
        }
    }

    /// <summary>Gets a value indicating whether it is a video.</summary>
    /// <value><see langword="true"/> for a video; <see langword="false"/> for a picture, a Live Photo among them.</value>
    public bool IsVideo { get; }

    /// <summary>Gets the name it goes by.</summary>
    /// <value>The name, with an extension on a desktop and often without on iOS; empty if it has none.</value>
    public string Name { get; }

    /// <summary>Loads the picture, or a video's first frame, ready to draw.</summary>
    /// <param name="maxSide">The longest side to keep, in pixels. A photo of 48 megapixels takes 190 MB whole, and 12 at the 2048 this starts with.</param>
    /// <param name="range">The colors to keep: more than sRGB's for a window that shows them, with its own <see cref="ColorRange"/>.</param>
    /// <param name="cancel">Stops the loading, a download among it.</param>
    /// <returns>
    /// A task that completes with the picture: upright, in sRGB unless <paramref name="range"/> asks for more, at most <paramref name="maxSide"/> pixels a side, and never
    /// enlarged. It is decoded on another thread.
    /// </returns>
    /// <remarks>
    /// One from the person's cloud is downloaded first. On Apple's platforms the system decodes, so every format of its camera
    /// works. On Windows and Linux it is what <see cref="ImageData.Decode(ReadOnlySpan{byte}, ColorRange)"/> reads, and a video has no first frame there.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxSide"/> isn't positive.</exception>
    public async Task<ImageData> LoadImage(int maxSide = 2048, ColorRange range = ColorRange.Standard, CancellationToken cancel = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSide);
        maxSide = Math.Min(maxSide, ImageData.MaxSide);
        await s_turns.WaitAsync(cancel);
        try
        {
            return _path is null ? await Load(IsVideo ? Movie : Image, url => SystemImages.Decode(url, maxSide, IsVideo, range), cancel)
                : await Task.Run(() => Decode(_path, maxSide, IsVideo, range), cancel);
        }
        finally { s_turns.Release(); }
    }

    /// <summary>Copies the picture's or video's file, as it was taken, into a folder.</summary>
    /// <param name="folder">The folder, which is made if it isn't there.</param>
    /// <param name="cancel">Stops the copying, a download among it.</param>
    /// <returns>A task that completes with the new file's path. If the folder has a file of that name, it gets a number.</returns>
    public Task<string> Save(string folder, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        return _path is { } path
            ? Task.Run(() =>
            {
                string to = Free(folder, Path.GetFileName(path));
                File.Copy(path, to);
                return to;
            }, cancel)
            : Load(IsVideo ? Movie : Image, url =>
            {
                string from = ObjC.String(ObjC.Send(url, "path"))!, to = Free(folder, Path.GetFileName(from));
                File.Move(from, to);
                return to;
            }, cancel);
    }

    static ImageData Decode(string path, int maxSide, bool video, ColorRange range)
    {
        if (OperatingSystem.IsMacOS())
        {
            var pool = ObjC.PoolPush();
            try { return SystemImages.Decode(PickedFiles.Url(path), maxSide, video, range); }
            finally { ObjC.PoolPop(pool); }
        }

        if (video)
        {
            throw new PlatformNotSupportedException("Iodine: A video's first frame can be had on Apple's platforms only.");
        }

        return ImageData.Decode(File.ReadAllBytes(path), range).Within(maxSide);
    }

    static string Free(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        string to = Path.Combine(folder, name);
        for (int i = 2; File.Exists(to); i++)
        {
            to = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} {i}{Path.GetExtension(name)}");
        }

        return to;
    }

    bool Conforms(string type)
    {
        var pool = ObjC.PoolPush();
        try { return (byte)ObjC.Send(_provider, ObjC.Selector("hasItemConformingToTypeIdentifier:"), ObjC.NSString(type)) != 0; }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>
    /// Has the provider put the file somewhere for as long as its handler runs, on a thread of the system's, and does something
    /// with it there.
    /// </summary>
    unsafe Task<T> Load<T>(string type, Func<IntPtr, T> use, CancellationToken cancel)
    {
        var loading = new Loading<T>(use, cancel);
        var pool = ObjC.PoolPush();
        try
        {
            using var handler = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Loaded, loading);
            loading.Follow(LoadFile(_provider, ObjC.Selector("loadFileRepresentationForTypeIdentifier:completionHandler:"), ObjC.NSString(type), handler.Pointer));
        }
        finally { ObjC.PoolPop(pool); }

        GC.KeepAlive(this);
        return loading.Task;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Loaded(IntPtr block, IntPtr url, IntPtr error)
    {
        try { NativeBlock.Target<Loading>(block).Done(url, error); }
        catch (Exception e) { Platform.Fail(e); }
    }

    abstract class Loading
    {
        public abstract void Done(IntPtr url, IntPtr error);
    }

    sealed class Loading<T>(Func<IntPtr, T> use, CancellationToken cancel) : Loading
    {
        readonly TaskCompletionSource<T> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IntPtr _progress;

        public Task<T> Task => _result.Task;

        /// <summary>Cancels the system's loading, an NSProgress, when the app does.</summary>
        public void Follow(IntPtr progress)
        {
            if (cancel.CanBeCanceled && progress != 0)
            {
                _progress = ObjC.Send(progress, "retain");
                var stop = cancel.UnsafeRegister(static loading => ObjC.Send(((Loading<T>)loading!)._progress, "cancel"), this);
                _ = _result.Task.ContinueWith(_ =>
                {
                    stop.Dispose();
                    ObjC.Release(_progress);
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }

        public override void Done(IntPtr url, IntPtr error)
        {
            try
            {
                if (cancel.IsCancellationRequested)
                {
                    _result.TrySetCanceled(cancel);
                }
                else if (url == 0)
                {
                    _result.TrySetException(new IOException("Iodine: The photo couldn't be loaded: " + (error == 0 ? "no reason was given" : ObjC.String(ObjC.Send(error, "localizedDescription")))));
                }
                else
                {
                    _result.TrySetResult(use(url));
                }
            }
            catch (Exception e) { _result.TrySetException(e); }
        }
    }
}

/// <summary>The Photos app's picker, behind <see cref="MediaPicker"/> on iOS.</summary>
internal sealed class PhotoSheet : UIKitSheet
{
    const nint AsTaken = 1, InOrder = 1;

    readonly TaskCompletionSource<PickedMedia[]?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static Task<PickedMedia[]?> Pick(MediaKinds kinds, int limit, PlatformWindow? owner)
    {
        var window = Under(owner);
        NativeLibrary.Load("/System/Library/Frameworks/PhotosUI.framework/PhotosUI");
        var sheet = new PhotoSheet();
        var pool = ObjC.PoolPush();
        try
        {
            var filters = ObjC.Class("PHPickerFilter");
            var images = ObjC.Send(filters, "imagesFilter");
            var videos = ObjC.Send(filters, "videosFilter");
            var filter = kinds switch
            {
                MediaKinds.Images => images,
                MediaKinds.Videos => videos,
                _ => ObjC.Send(filters, ObjC.Selector("anyFilterMatchingSubfilters:"),
                    ObjC.Send(ObjC.Send(ObjC.Class("NSArray"), ObjC.Selector("arrayWithObject:"), images), ObjC.Selector("arrayByAddingObject:"), videos)),
            };
            var configuration = ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Class("PHPickerConfiguration"), "alloc"), "init"), "autorelease");
            ObjC.Send(configuration, ObjC.Selector("setFilter:"), filter);
            ObjC.SendInt(configuration, ObjC.Selector("setSelectionLimit:"), limit);
            ObjC.SendInt(configuration, ObjC.Selector("setPreferredAssetRepresentationMode:"), AsTaken);
            if (limit != 1)
            {
                ObjC.SendInt(configuration, ObjC.Selector("setSelection:"), InOrder);
            }

            var picker = ObjC.Send(ObjC.Send(ObjC.Class("PHPickerViewController"), "alloc"), ObjC.Selector("initWithConfiguration:"), configuration);
            ObjC.Send(picker, ObjC.Selector("setDelegate:"), sheet.Delegate);
            sheet.Present(picker, window);
        }
        finally { ObjC.PoolPop(pool); }

        return sheet._result.Task;
    }

    protected override void Cancelled() => Platform.Post(() => _result.TrySetResult(null));

    protected override void PickedPhotos(IntPtr results)
    {
        int count = (int)ObjC.GetInt(results, ObjC.Selector("count"));
        var picked = new PickedMedia[count];
        for (int i = 0; i < count; i++)
        {
            picked[i] = new PickedMedia(ObjC.Send(ObjC.SendInt(results, ObjC.Selector("objectAtIndex:"), i), "itemProvider"));
        }

        Platform.Post(() => _result.TrySetResult(count == 0 ? null : picked));
    }
}
