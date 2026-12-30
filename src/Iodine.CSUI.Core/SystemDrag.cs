using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Iodine.CSUI;

/// <summary>Represents what a drag carries out of the app to another one: files, by their paths, a file still to be written, or text.</summary>
public sealed class DragData
{
    DragData(string[]? paths, string? text, string? promised = null, Action<string>? write = null)
    {
        FilePaths = paths;
        PlainText = text;
        PromisedFile = promised;
        Write = write;
    }

    internal readonly Action<string>? Write;

    /// <summary>Gets the files the drag carries.</summary>
    /// <value>The full paths of files that exist, or <see langword="null"/> if it carries text.</value>
    public IReadOnlyList<string>? FilePaths { get; }

    /// <summary>Gets the text the drag carries.</summary>
    /// <value>The text, or <see langword="null"/> if it carries files.</value>
    public string? PlainText { get; }

    /// <summary>Gets the name of the file the drag promises.</summary>
    /// <value>The file's name with its extension, or <see langword="null"/> if it promises none.</value>
    public string? PromisedFile { get; }

    /// <summary>Creates drag data that carries files, by their full paths.</summary>
    /// <remarks>The other app gets the files themselves: Finder or Explorer copies them.</remarks>
    /// <param name="paths">The full paths of the files.</param>
    /// <returns>The drag data.</returns>
    /// <exception cref="ArgumentException"><paramref name="paths"/> is empty, or holds a path that isn't fully qualified.</exception>
    public static DragData Files(params string[] paths)
    {
        if (paths.Length == 0)
        {
            throw new ArgumentException("Iodine: A drag of files carries at least one.", nameof(paths));
        }

        foreach (var p in paths)
        {
            if (!Path.IsPathFullyQualified(p))
            {
                throw new ArgumentException($"Iodine: A dragged file is named by its full path, not \"{p}\".", nameof(paths));
            }
        }

        return new DragData([.. paths], null);
    }

    /// <summary>Creates drag data that carries text, as a selection dragged from a text field does.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The drag data.</returns>
    public static DragData Text(string text) => new(null, text);

    /// <summary>Creates drag data that carries a file the app writes only once it is wanted, such as an export or a download.</summary>
    /// <remarks>
    /// <para>
    /// The name can be a document's title as it stands. What some system doesn't allow in a file's name, or takes for a folder,
    /// a drive or a device, is changed the same way on every platform, as browsers do with a download: each of
    /// <c>/ \ : * ? " &lt; &gt; |</c> and control characters becomes <c>_</c>, dots and spaces at the end go, and a name of
    /// Windows's own such as <c>NUL.txt</c> becomes <c>_NUL.txt</c>. <see cref="PromisedFile"/> has the name that came of it.
    /// </para>
    /// <para>
    /// On iOS <paramref name="write"/> runs as another app takes the drop, on a thread of its own, so it must leave nodes
    /// and signals alone. On macOS and Windows it runs on the UI thread as the drag leaves the window, and the drag carries
    /// the finished file. It is written once for a drag, however often that leaves the window and comes back.
    /// </para>
    /// <para>
    /// The file goes into a folder of its own among the temporary files, and the framework deletes it: a later promise that is
    /// kept removes those that nobody has written to for a week. An app that takes a file may open it where it is, so none goes
    /// sooner.
    /// </para>
    /// </remarks>
    /// <param name="name">The file's name with its extension, which says what it is to other apps.</param>
    /// <param name="write">Writes the file to the full path it is given.</param>
    /// <returns>The drag data.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> has nothing but dots and spaces, or is empty.</exception>
    public static DragData Promise(string name, Action<string> write)
    {
        if (FileNameOf(name) is not { Length: > 0 } clean)
        {
            throw new ArgumentException($"Iodine: A promised file needs a name, not \"{name}\".", nameof(name));
        }

        return new DragData(null, null, clean, write);
    }

    /// <summary>The folders for files on their way out of the app, which <see cref="Clear"/> empties, and for those that came in, which are the app's.</summary>
    internal const string Drags = "Iodine drags", Drops = "Iodine drops";

    /// <summary>All that is in a folder, at any depth and hidden or not, but nothing behind a link.</summary>
    static readonly EnumerationOptions s_everything = new() { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint };

    readonly Lock _keeping = new();
    DragData? _kept;

    /// <summary>
    /// The same data with the file it promises written for another app. It is written the first time only: a drag may be handed
    /// over again and again, and several apps' threads may want the file at once.
    /// </summary>
    internal DragData Kept()
    {
        if (Write is not { } write)
        {
            return this;
        }

        lock (_keeping)
        {
            if (_kept is { } kept && Path.Exists(kept.FilePaths![0]))
            {
                return kept;
            }

            var path = NewFile(PromisedFile!, Drags);
            write(path);
            _kept = Files(path);
            _ = Task.Run(static () => Clear(Path.Combine(Path.GetTempPath(), Drags), DateTime.UtcNow.AddDays(-7)));
            return _kept;
        }
    }

    /// <summary>Writes the file it promises for the app itself, which dropped it on a node of its own: it is the app's to keep.</summary>
    internal string KeptByApp()
    {
        var path = NewFile(PromisedFile!, Drops);
        Write!(path);
        return path;
    }

    /// <summary>
    /// Deletes the files written for other apps that nobody has touched since a time. Only folders named as
    /// <see cref="NewFolder"/> names them go, and no link is followed. What another app has open, or another user made, stays.
    /// </summary>
    internal static void Clear(string among, DateTime since)
    {
        try
        {
            var all = new DirectoryInfo(among);
            if (!all.Exists || IsLink(all))
            {
                return;
            }

            foreach (var folder in all.GetDirectories())
            {
                if (Guid.TryParseExact(folder.Name, "N", out _) && !IsLink(folder) && IsOlder(folder, since))
                {
                    Delete(folder);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        static bool IsLink(FileSystemInfo item) => (item.Attributes & FileAttributes.ReparsePoint) != 0;

        static bool IsOlder(DirectoryInfo folder, DateTime since)
        {
            if (folder.LastWriteTimeUtc >= since)
            {
                return false;
            }

            foreach (var item in folder.EnumerateFileSystemInfos("*", s_everything))
            {
                if (item.LastWriteTimeUtc >= since)
                {
                    return false;
                }
            }

            return true;
        }

        static void Delete(DirectoryInfo folder)
        {
            try { folder.Delete(recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Makes a name from outside the name of a file on any platform, so that no system reads a folder, a drive, a stream or a
    /// device in it: the rules are Windows's everywhere, as a file goes on from one system to another.
    /// </summary>
    /// <returns>The name, or an empty one if nothing is left of it.</returns>
    internal static string FileNameOf(string name)
    {
        var clean = string.Create(name.Length, name, static (to, from) =>
        {
            for (int i = 0; i < to.Length; i++)
            {
                to[i] = char.IsControl(from[i]) || from[i] is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : from[i];
            }
        }).TrimEnd(['.', ' ']);

        int dot = clean.IndexOf('.');
        return IsDevice(clean.AsSpan(0, dot < 0 ? clean.Length : dot).TrimEnd(' ')) ? "_" + clean : clean;
    }

    /// <summary>Whether Windows takes a name for a device, whatever folder and extension it has.</summary>
    static bool IsDevice(ReadOnlySpan<char> name)
    {
        foreach (var device in (ReadOnlySpan<string>)["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"])
        {
            if (name.Equals(device, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return name.Length == 4 && name[3] is >= '0' and <= '9' or '\u00B9' or '\u00B2' or '\u00B3'
            && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The path for a new file on its way between apps, in a folder of its own, whatever its name is.</summary>
    /// <remarks>Windows may write the folder's letters in another case for a name with a <c>~</c> in it, so case is left out of the check.</remarks>
    /// <exception cref="IOException">The system would put the file elsewhere than in that folder.</exception>
    internal static string NewFile(string name, string among)
    {
        var folder = Path.GetFullPath(NewFolder(among));
        var path = Path.GetFullPath(Path.Join(folder, FileNameOf(name) is { Length: > 0 } clean ? clean : "_"));
        return string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase) ? path
            : throw new IOException($"Iodine: A dragged file named \"{name}\" would land outside its folder.");
    }

    /// <summary>A new folder for a file on its way between apps.</summary>
    internal static string NewFolder(string among)
    {
        var folder = Path.Combine(Path.GetTempPath(), among, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }
}

/// <summary>
/// macOS: a dragging session from the window's content view, whose source is an object of a class of our own. The
/// session runs in AppKit's event loop; when it ends a mouse-up is posted, as the press it began with ended.
/// </summary>
internal static unsafe partial class MacDrag
{
    const nuint DragOperationCopy = 1;
    const nuint LeftMouseDown = 1, LeftMouseUp = 2, LeftMouseDragged = 6;

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial ObjC.CGPoint GetPoint(IntPtr receiver, IntPtr selector);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial ObjC.CGPoint ConvertPoint(IntPtr receiver, IntPtr selector, ObjC.CGPoint point, IntPtr view);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial void SetFrame(IntPtr receiver, IntPtr selector, CGRect frame, IntPtr contents);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    internal static partial IntPtr MouseEvent(IntPtr cls, IntPtr selector, nuint type, ObjC.CGPoint location, nuint flags, double timestamp,
        nint windowNumber, IntPtr context, nint eventNumber, nint clickCount, float pressure);

    [StructLayout(LayoutKind.Sequential)]
    struct CGRect(double x, double y, double w, double h) { public double X = x, Y = y, W = w, H = h; }

    static IntPtr s_source;
    static IntPtr s_window;

    /// <summary>Sessions begun and ended, and the last one's operation (0: nothing took it), for the shell's checks.</summary>
    internal static int Begun, Ended;
    internal static nuint LastOperation;

    static IntPtr Sel(string s) => ObjC.Selector(s);

    public static bool Begin(IntPtr nsWindow, DragData data)
    {
        EnsureSource();
        var pool = ObjC.PoolPush();
        try
        {
            var app = ObjC.Send(ObjC.Class("NSApplication"), Sel("sharedApplication"));
            var view = ObjC.Send(nsWindow, Sel("contentView"));
            var inWindow = GetPoint(nsWindow, Sel("mouseLocationOutsideOfEventStream"));
            var inView = ConvertPoint(view, Sel("convertPoint:fromView:"), inWindow, 0);

            var e = ObjC.Send(app, Sel("currentEvent"));
            nuint type = e != 0 ? (nuint)ObjC.GetInt(e, Sel("type")) : 0;
            if (type != LeftMouseDragged && type != LeftMouseDown)
            {
                e = MouseEvent(ObjC.Class("NSEvent"), Sel("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
                    LeftMouseDragged, inWindow, 0, Uptime(), ObjC.GetInt(nsWindow, Sel("windowNumber")), 0, 0, 1, 1f);
            }

            var items = Items(data, inView);
            var session = ObjC.Send(view, Sel("beginDraggingSessionWithItems:event:source:"), items, e, s_source);
            if (session == 0)
            {
                return false;
            }

            s_window = nsWindow;
            Begun++;
            return true;
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>The dragging items for <paramref name="data"/>: a file URL or the text each, shown as its icon at <paramref name="at"/>.</summary>
    internal static IntPtr Items(DragData data, ObjC.CGPoint at)
    {
        var items = ObjC.Send(ObjC.Class("NSMutableArray"), Sel("array"));
        var workspace = ObjC.Send(ObjC.Class("NSWorkspace"), Sel("sharedWorkspace"));
        int i = 0;
        if (data.FilePaths is { } paths)
        {
            foreach (var path in paths)
            {
                var s = ObjC.NewString(path);
                var url = ObjC.Send(ObjC.Class("NSURL"), Sel("fileURLWithPath:"), s);
                var icon = ObjC.Send(workspace, Sel("iconForFile:"), s);
                ObjC.Release(s);
                Add(items, url, icon, at, i++);
            }
        }

        if (data.PlainText is { } text)
        {
            var s = ObjC.NewString(text);
            var ext = ObjC.NewString("txt");
            var icon = ObjC.Send(workspace, Sel("iconForFileType:"), ext);
            ObjC.Release(ext);
            Add(items, s, icon, at, i++);
            ObjC.Release(s);
        }
        return items;
    }

    /// <summary>The dragging source, made once: for the shell's checks.</summary>
    internal static IntPtr Source { get { EnsureSource(); return s_source; } }

    /// <summary>A dragging item writing <paramref name="writer"/> (an NSURL or NSString), shown as <paramref name="icon"/> at the pointer.</summary>
    static void Add(IntPtr items, IntPtr writer, IntPtr icon, ObjC.CGPoint at, int index)
    {
        var item = ObjC.Send(ObjC.Send(ObjC.Class("NSDraggingItem"), Sel("alloc")), Sel("initWithPasteboardWriter:"), writer);
        const double Side = 48;
        SetFrame(item, Sel("setDraggingFrame:contents:"), new CGRect(at.X - Side / 2 + index * 8, at.Y - Side / 2 - index * 8, Side, Side), icon);
        ObjC.Send(items, Sel("addObject:"), item);
        ObjC.Release(item);
    }

    static double Uptime() => ObjC.GetDouble(ObjC.Send(ObjC.Class("NSProcessInfo"), Sel("processInfo")), Sel("systemUptime"));

    static void EnsureSource()
    {
        if (s_source != 0)
        {
            return;
        }

        var cls = ObjC.DefineClass("NSObject", "IodineDragSource", c =>
        {
            ObjC.AddMethod(c, "draggingSession:sourceOperationMaskForDraggingContext:",
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, nuint>)&OperationMask, "Q@:@q");
            ObjC.AddMethod(c, "draggingSession:endedAtPoint:operation:",
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, ObjC.CGPoint, nuint, void>)&SessionEnded, "v@:@{CGPoint=dd}Q");
            var protocol = ObjC.Protocol("NSDraggingSource");
            if (protocol != 0)
            {
                ObjC.AddProtocol(c, protocol);
            }
        });
        s_source = ObjC.Send(ObjC.Send(cls, Sel("alloc")), Sel("init"));
    }

    /// <summary>What the drag offers: a copy, inside the app or out of it.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nuint OperationMask(IntPtr self, IntPtr cmd, IntPtr session, nint context) => DragOperationCopy;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void SessionEnded(IntPtr self, IntPtr cmd, IntPtr session, ObjC.CGPoint screenPoint, nuint operation)
    {
        try
        {
            Ended++;
            LastOperation = operation;
            if (s_window == 0)
            {
                return;
            }
            var at = GetPoint(s_window, Sel("mouseLocationOutsideOfEventStream"));
            var up = MouseEvent(ObjC.Class("NSEvent"), Sel("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
                LeftMouseUp, at, 0, Uptime(), ObjC.GetInt(s_window, Sel("windowNumber")), 0, 0, 1, 0f);
            ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), Sel("sharedApplication")), Sel("postEvent:atStart:"), up, 0);
            s_window = 0;
        }
        catch (Exception e) { Platform.Fail(e); }
    }
}

/// <summary>
/// Windows: OLE's <c>DoDragDrop</c>, with a data object offering the files as <c>CF_HDROP</c> and text as
/// <c>CF_UNICODETEXT</c>, and a drop source that drops on release, cancels on Escape and ends the OS's drag when the
/// pointer is back over the window it left, for the app to go on with its own. Both are COM objects
/// made by the source-generated <see cref="StrategyBasedComWrappers"/>, which needs no reflection. DoDragDrop runs
/// its own message loop until the drop, and returns then.
/// </summary>
internal static unsafe partial class WinDrag
{
    const ushort CF_UNICODETEXT = 13, CF_HDROP = 15;
    const uint TYMED_HGLOBAL = 1, DVASPECT_CONTENT = 1, DATADIR_GET = 1;
    const int S_OK = 0, S_FALSE = 1, E_NOTIMPL = unchecked((int)0x80004001), DV_E_FORMATETC = unchecked((int)0x80040064),
        OLE_E_ADVISENOTSUPPORTED = unchecked((int)0x80040003), DATA_S_SAMEFORMATETC = 0x00040130, E_OUTOFMEMORY = unchecked((int)0x8007000E),
        DRAGDROP_S_DROP = 0x00040100, DRAGDROP_S_CANCEL = 0x00040101, DRAGDROP_S_USEDEFAULTCURSORS = 0x00040102;
    const uint DROPEFFECT_COPY = 1, MK_LBUTTON = 1;

    [LibraryImport("ole32.dll")] private static partial int OleInitialize(IntPtr reserved);
    [LibraryImport("ole32.dll")] private static partial int DoDragDrop(IntPtr dataObject, IntPtr dropSource, uint okEffects, uint* effect);
    [LibraryImport("user32.dll")] private static partial int GetCursorPos(POINT* point);
    [LibraryImport("user32.dll")] private static partial IntPtr WindowFromPoint(POINT point);
    [LibraryImport("user32.dll")] private static partial int ScreenToClient(IntPtr hwnd, POINT* point);
    [LibraryImport("user32.dll")] private static partial int GetClientRect(IntPtr hwnd, RECT* rect);
    [LibraryImport("user32.dll")] private static partial IntPtr SetCapture(IntPtr hwnd);
    [LibraryImport("shell32.dll")] private static partial int SHCreateStdEnumFmtEtc(uint count, FORMATETC* formats, IntPtr* enumerator);
    [LibraryImport("kernel32.dll")] private static partial IntPtr GlobalAlloc(uint flags, nuint bytes);
    [LibraryImport("kernel32.dll")] private static partial void* GlobalLock(IntPtr memory);
    [LibraryImport("kernel32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GlobalUnlock(IntPtr memory);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FORMATETC { public ushort Format; public IntPtr Device; public uint Aspect; public int Index; public uint Tymed; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct STGMEDIUM { public uint Tymed; public IntPtr Handle; public IntPtr UnkForRelease; }

    [GeneratedComInterface, Guid("0000010e-0000-0000-C000-000000000046")]
    internal unsafe partial interface IDataObject
    {
        [PreserveSig] int GetData(FORMATETC* format, STGMEDIUM* medium);
        [PreserveSig] int GetDataHere(FORMATETC* format, STGMEDIUM* medium);
        [PreserveSig] int QueryGetData(FORMATETC* format);
        [PreserveSig] int GetCanonicalFormatEtc(FORMATETC* formatIn, FORMATETC* formatOut);
        [PreserveSig] int SetData(FORMATETC* format, STGMEDIUM* medium, int release);
        [PreserveSig] int EnumFormatEtc(uint direction, IntPtr* enumerator);
        [PreserveSig] int DAdvise(FORMATETC* format, uint flags, IntPtr sink, uint* connection);
        [PreserveSig] int DUnadvise(uint connection);
        [PreserveSig] int EnumDAdvise(IntPtr* enumerator);
    }

    [GeneratedComInterface, Guid("00000121-0000-0000-C000-000000000046")]
    internal partial interface IDropSource
    {
        [PreserveSig] int QueryContinueDrag(int escapePressed, uint keyState);
        [PreserveSig] int GiveFeedback(uint effect);
    }

    [GeneratedComClass]
    internal sealed partial class DataObject(DragData data) : IDataObject
    {
        ushort[] Formats => data.FilePaths != null && data.PlainText != null ? [CF_HDROP, CF_UNICODETEXT]
            : data.FilePaths != null ? [CF_HDROP] : [CF_UNICODETEXT];

        bool Offers(FORMATETC* f) =>
            f != null && (f->Tymed & TYMED_HGLOBAL) != 0 && f->Aspect == DVASPECT_CONTENT && Array.IndexOf(Formats, f->Format) >= 0;

        public int GetData(FORMATETC* format, STGMEDIUM* medium)
        {
            if (!Offers(format))
            {
                return DV_E_FORMATETC;
            }

            IntPtr memory = format->Format == CF_HDROP ? FileList(data.FilePaths!) : Utf16(data.PlainText!);
            if (memory == 0)
            {
                return E_OUTOFMEMORY;
            }

            *medium = new STGMEDIUM { Tymed = TYMED_HGLOBAL, Handle = memory };
            return S_OK;
        }

        public int GetDataHere(FORMATETC* format, STGMEDIUM* medium) => E_NOTIMPL;
        public int QueryGetData(FORMATETC* format) => Offers(format) ? S_OK : DV_E_FORMATETC;

        public int GetCanonicalFormatEtc(FORMATETC* formatIn, FORMATETC* formatOut)
        {
            if (formatOut != null) { *formatOut = *formatIn; formatOut->Device = 0; }
            return DATA_S_SAMEFORMATETC;
        }

        public int SetData(FORMATETC* format, STGMEDIUM* medium, int release) => E_NOTIMPL;

        public int EnumFormatEtc(uint direction, IntPtr* enumerator)
        {
            if (direction != DATADIR_GET)
            {
                return E_NOTIMPL;
            }

            var formats = Formats;
            var list = stackalloc FORMATETC[formats.Length];
            for (int i = 0; i < formats.Length; i++)
            {
                list[i] = new FORMATETC { Format = formats[i], Aspect = DVASPECT_CONTENT, Index = -1, Tymed = TYMED_HGLOBAL };
            }

            return SHCreateStdEnumFmtEtc((uint)formats.Length, list, enumerator);
        }

        public int DAdvise(FORMATETC* format, uint flags, IntPtr sink, uint* connection) => OLE_E_ADVISENOTSUPPORTED;
        public int DUnadvise(uint connection) => OLE_E_ADVISENOTSUPPORTED;
        public int EnumDAdvise(IntPtr* enumerator) => OLE_E_ADVISENOTSUPPORTED;
    }

    /// <param name="home">Whether the pointer is over the window the drag left.</param>
    [GeneratedComClass]
    internal sealed partial class DropSource(Func<bool> home) : IDropSource
    {
        /// <summary>The OS's drag ended because the pointer came back, not by a drop or Escape.</summary>
        public bool CameBack { get; private set; }

        /// <summary>The button was still down when it did.</summary>
        public bool Held { get; private set; }

        public int QueryContinueDrag(int escapePressed, uint keyState)
        {
            if (escapePressed != 0)
            {
                return DRAGDROP_S_CANCEL;
            }

            bool held = (keyState & MK_LBUTTON) != 0;
            if (home())
            {
                (CameBack, Held) = (true, held);
                return DRAGDROP_S_CANCEL;
            }

            return held ? S_OK : DRAGDROP_S_DROP;
        }

        public int GiveFeedback(uint effect) => DRAGDROP_S_USEDEFAULTCURSORS;
    }

    static readonly StrategyBasedComWrappers s_wrappers = new();

    /// <summary>
    /// Run the OS's drag until it drops, is cancelled or comes back over <paramref name="hwnd"/>. False if the drag is the
    /// app's still: it came back, or OLE can't be used on this thread. SDL then takes the pointer up from where it is: it
    /// saw neither the button come up nor the capture go, so the capture is taken again for it.
    /// </summary>
    public static bool Run(IntPtr hwnd, DragData data)
    {
        int hr = OleInitialize(0);
        if (hr != S_OK && hr != S_FALSE)
        {
            return false;
        }

        var source = new DropSource(() => IsOver(hwnd));
        IntPtr dataObject = Interface<IDataObject>(new DataObject(data)), dropSource = Interface<IDropSource>(source);
        try
        {
            uint effect = 0;
            _ = DoDragDrop(dataObject, dropSource, DROPEFFECT_COPY, &effect);
            if (source is { CameBack: true, Held: true })
            {
                SetCapture(hwnd);
            }

            return !source.CameBack;
        }
        finally
        {
            Marshal.Release(dataObject);
            Marshal.Release(dropSource);
        }
    }

    /// <summary>Whether the pointer is over a window's content, and no other window is in front of it there.</summary>
    static bool IsOver(IntPtr hwnd)
    {
        POINT at;
        RECT content;
        return GetCursorPos(&at) != 0 && WindowFromPoint(at) == hwnd && ScreenToClient(hwnd, &at) != 0 && GetClientRect(hwnd, &content) != 0
            && at.X >= 0 && at.Y >= 0 && at.X < content.Right && at.Y < content.Bottom;
    }

    static IntPtr Interface<T>(object o)
    {
        var unknown = s_wrappers.GetOrCreateComInterfaceForObject(o, CreateComInterfaceFlags.None);
        var iid = typeof(T).GUID;
        int hr = Marshal.QueryInterface(unknown, in iid, out var result);
        Marshal.Release(unknown);
        Marshal.ThrowExceptionForHR(hr);
        return result;
    }

    /// <summary>A DROPFILES block: its 20-byte header, then each path in UTF-16 with its terminator, then one more.</summary>
    internal static IntPtr FileList(IReadOnlyList<string> paths)
    {
        nuint chars = 1;
        foreach (var p in paths)
        {
            chars += (nuint)p.Length + 1;
        }

        const int Header = 20;
        var memory = GlobalAlloc(0x0042 , Header + chars * 2);
        if (memory == 0)
        {
            return 0;
        }

        var block = (byte*)GlobalLock(memory);
        *(uint*)block = Header;
        *(int*)(block + 16) = 1;
        var dest = (char*)(block + Header);
        foreach (var p in paths)
        {
            p.CopyTo(new Span<char>(dest, p.Length));
            dest += p.Length + 1;
        }
        GlobalUnlock(memory);
        return memory;
    }

    static IntPtr Utf16(string s)
    {
        var memory = GlobalAlloc(0x0042, (nuint)(s.Length + 1) * 2);
        if (memory == 0)
        {
            return 0;
        }

        var dest = (char*)GlobalLock(memory);
        s.CopyTo(new Span<char>(dest, s.Length));
        GlobalUnlock(memory);
        return memory;
    }
}
