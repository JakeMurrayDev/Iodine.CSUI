using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The Files app's picker, behind <see cref="Dialogs"/> on iOS. Files are opened where they are and not copied, so an app can
/// write to them too, and <see cref="PickedFiles"/> holds the leave to use them. One that is still in the cloud is fetched
/// before the task completes.
/// </summary>
internal sealed unsafe partial class DocumentSheet : UIKitSheet
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr InitPicker(IntPtr receiver, IntPtr selector, IntPtr items, byte asCopy);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void Coordinate(IntPtr receiver, IntPtr selector, IntPtr url, nuint options, IntPtr* error, IntPtr accessor);

    readonly TaskCompletionSource<string[]?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly string? _offered;

    DocumentSheet(string? offered) => _offered = offered;

    /// <summary>Has the person choose files, or folders.</summary>
    public static Task<string[]?> Open(IReadOnlyList<FileFilter> filters, bool folders, string? location, bool many, PlatformWindow? owner)
    {
        var window = Under(owner);
        var sheet = new DocumentSheet(null);
        var pool = ObjC.PoolPush();
        try
        {
            var types = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
            foreach (string name in folders ? ["public.folder"] : TypesOf(filters))
            {
                if (TypeOf(name) is var type and not 0)
                {
                    ObjC.Send(types, ObjC.Selector("addObject:"), type);
                }
            }

            var picker = InitPicker(ObjC.Send(ObjC.Class("UIDocumentPickerViewController"), "alloc"), ObjC.Selector("initForOpeningContentTypes:asCopy:"), types, 0);
            ObjC.SendBool(picker, ObjC.Selector("setAllowsMultipleSelection:"), many ? (byte)1 : (byte)0);
            sheet.Show(picker, window, location);
        }
        finally { ObjC.PoolPop(pool); }

        return sheet._result.Task;
    }

    /// <summary>
    /// Has the person choose where a file goes. UIKit only takes one that is there already, so an empty one with the name
    /// offered is made and moved to where they say, and the app writes over it.
    /// </summary>
    public static Task<string[]?> Save(IReadOnlyList<FileFilter> filters, string? location, PlatformWindow? owner)
    {
        var window = Under(owner);
        string folder = Directory.CreateTempSubdirectory("iodine-save-").FullName;
        string file = Path.Combine(folder, NameFor(filters, location));
        File.Create(file).Dispose();
        var sheet = new DocumentSheet(folder);
        var pool = ObjC.PoolPush();
        try
        {
            var urls = ObjC.Send(ObjC.Class("NSArray"), ObjC.Selector("arrayWithObject:"), PickedFiles.Url(file));
            var picker = InitPicker(ObjC.Send(ObjC.Class("UIDocumentPickerViewController"), "alloc"), ObjC.Selector("initForExportingURLs:asCopy:"), urls, 0);
            sheet.Show(picker, window, location);
        }
        finally { ObjC.PoolPop(pool); }

        return sheet._result.Task;
    }

    /// <summary>The extensions some filters name, each once, or <c>public.data</c>, which is any file, if one takes any.</summary>
    internal static List<string> TypesOf(IReadOnlyList<FileFilter> filters)
    {
        var types = new List<string>();
        foreach (var filter in filters)
        {
            foreach (string extension in filter.Pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (extension == "*")
                {
                    return ["public.data"];
                }

                if (!types.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    types.Add(extension);
                }
            }
        }

        return types.Count > 0 ? types : ["public.data"];
    }

    /// <summary>The name a file to save starts with: the one the app offers, or "Untitled" and the first filter's first extension.</summary>
    internal static string NameFor(IReadOnlyList<FileFilter> filters, string? location)
    {
        if (location is { Length: > 0 } && !Path.EndsInDirectorySeparator(location) && !Directory.Exists(location))
        {
            return Path.GetFileName(location);
        }

        string first = TypesOf(filters)[0];
        return first.Contains('.') ? "Untitled" : "Untitled." + first;
    }

    /// <summary>A UTType by its identifier, which has dots, or by a file extension, which has none.</summary>
    static IntPtr TypeOf(string name) =>
        ObjC.Send(ObjC.Class("UTType"), ObjC.Selector(name.Contains('.') ? "typeWithIdentifier:" : "typeWithFilenameExtension:"), ObjC.NSString(name));

    void Show(IntPtr picker, PlatformWindow window, string? location)
    {
        string? folder = location is null || Directory.Exists(location) ? location : Path.GetDirectoryName(location);
        if (folder is { Length: > 0 })
        {
            ObjC.Send(picker, ObjC.Selector("setDirectoryURL:"), PickedFiles.Url(folder));
        }

        ObjC.Send(picker, ObjC.Selector("setDelegate:"), Delegate);
        Present(picker, window);
    }

    protected override void Cancelled()
    {
        Clean();
        Platform.Post(() => _result.TrySetResult(null));
    }

    protected override void Picked(IntPtr urls)
    {
        int count = (int)ObjC.GetInt(urls, ObjC.Selector("count"));
        var paths = new string[count];
        for (int i = 0; i < count; i++)
        {
            paths[i] = PickedFiles.Hold(ObjC.SendInt(urls, ObjC.Selector("objectAtIndex:"), i));
        }

        Clean();
        if (_offered is not null)
        {
            Platform.Post(() => _result.TrySetResult(paths));
            return;
        }

        _ = Task.Run(() =>
        {
            Exception? failed = null;
            try
            {
                foreach (string path in paths)
                {
                    Fetch(path);
                }
            }
            catch (Exception e) { failed = e; }

            Platform.Post(() =>
            {
                if (failed is null)
                {
                    _result.TrySetResult(paths);
                }
                else
                {
                    _result.TrySetException(failed);
                }
            });
        });
    }

    /// <summary>Waits until a file can be read: a provider of files, as iCloud Drive is, downloads it for a coordinated read.</summary>
    internal static void Fetch(string path)
    {
        if (Directory.Exists(path))
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var coordinator = ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Class("NSFileCoordinator"), "alloc"), ObjC.Selector("initWithFilePresenter:"), 0), "autorelease");
            IntPtr error = 0;
            using (var nothing = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Readable, path))
            {
                Coordinate(coordinator, ObjC.Selector("coordinateReadingItemAtURL:options:error:byAccessor:"), PickedFiles.Url(path), 0, &error, nothing.Pointer);
            }

            if (error != 0)
            {
                throw new IOException("Iodine: The file couldn't be fetched: " + ObjC.String(ObjC.Send(error, "localizedDescription")));
            }
        }
        finally { ObjC.PoolPop(pool); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static void Readable(IntPtr block, IntPtr url)
    {
    }

    /// <summary>Deletes the folder the offered file was in, which is empty once it was moved.</summary>
    void Clean()
    {
        if (_offered is not null)
        {
            try { Directory.Delete(_offered, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
