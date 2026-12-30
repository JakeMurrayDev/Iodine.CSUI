using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// A window's drags to and from other apps on iOS. UIKit lifts what a finger holds, asking first what is there, and says as
/// anything is dragged over the view and dropped. The window is one view to it, so each question goes to the nodes.
/// </summary>
/// <remarks>
/// A drag that began in this app carries its nodes' own payloads as well, on UIKit's items. What another app drags arrives
/// after the drop, on a thread of UIKit's.
/// </remarks>
internal sealed unsafe partial class UIKitDrag : IDisposable
{
    const string Runtime = "/usr/lib/libobjc.A.dylib", System = "/usr/lib/libSystem.B.dylib";

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint PointIn(IntPtr receiver, IntPtr selector, IntPtr view);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void Register(IntPtr receiver, IntPtr selector, IntPtr type, nint options, nint visibility, IntPtr handler);
    [LibraryImport(System)] private static partial IntPtr _Block_copy(IntPtr block);
    [LibraryImport(System)] private static partial void _Block_release(IntPtr block);

    const nint Cancel = 0, Copy = 2, Move = 3;

    static readonly List<UIKitDrag> s_all = [];
    static readonly IntPtr s_location = ObjC.Selector("locationInView:"), s_items = ObjC.Selector("items"), s_count = ObjC.Selector("count"),
        s_at = ObjC.Selector("objectAtIndex:"), s_localObject = ObjC.Selector("localObject"), s_setLocalObject = ObjC.Selector("setLocalObject:");

    /// <summary>What UIKit is told where nothing is picked up, and where nothing is taken.</summary>
    static readonly IntPtr s_nothing = ObjC.Send(ObjC.Send(ObjC.Class("NSArray"), "alloc"), "init"), s_refusal = ProposalOf(Cancel);

    readonly PlatformWindow _window;
    readonly IntPtr _view, _target, _drag, _drop;
    static readonly IntPtr[] s_proposals = new IntPtr[4];

    readonly Cargo _cargo = new();

    /// <summary>Lets a view's nodes be dragged and dropped on.</summary>
    /// <param name="window">The window it is.</param>
    /// <param name="view">The view its touches go to.</param>
    public UIKitDrag(PlatformWindow window, IntPtr view)
    {
        _window = window;
        _view = view;
        var pool = ObjC.PoolPush();
        try
        {
            var cls = ObjC.DefineClass("NSObject", "IodineDrag", static c =>
            {
                ObjC.AddMethod(c, "dragInteraction:itemsForBeginningSession:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&Begins, "@@:@@");
                ObjC.AddMethod(c, "dragInteraction:itemsForAddingToSession:withTouchAtPoint:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, ObjC.CGPoint, IntPtr>)&Adds, "@@:@@{CGPoint=dd}");
                ObjC.AddMethod(c, "dragInteraction:previewForLiftingItem:session:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&Lifts, "@@:@@@");
                ObjC.AddMethod(c, "dragInteraction:previewForCancellingItem:withDefault:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&Returns, "@@:@@@");
                ObjC.AddMethod(c, "dragInteraction:sessionWillBegin:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Began, "v@:@@");
                ObjC.AddMethod(c, "dragInteraction:session:didEndWithOperation:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, nint, void>)&Ended, "v@:@@q");
                ObjC.AddMethod(c, "dropInteraction:sessionDidUpdate:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&Over, "@@:@@");
                ObjC.AddMethod(c, "dropInteraction:sessionDidExit:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Left, "v@:@@");
                ObjC.AddMethod(c, "dropInteraction:sessionDidEnd:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Left, "v@:@@");
                ObjC.AddMethod(c, "dropInteraction:performDrop:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Drops, "v@:@@");
                ObjC.AddProtocol(c, ObjC.Protocol("UIDragInteractionDelegate"));
                ObjC.AddProtocol(c, ObjC.Protocol("UIDropInteractionDelegate"));
            });
            _target = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
            _drag = Add("UIDragInteraction");
            ObjC.SendBool(_drag, ObjC.Selector("setEnabled:"), 1);
            _drop = Add("UIDropInteraction");
        }
        finally { ObjC.PoolPop(pool); }

        s_all.Add(this);
    }

    IntPtr Add(string kind)
    {
        var interaction = ObjC.Send(ObjC.Send(ObjC.Class(kind), "alloc"), ObjC.Selector("initWithDelegate:"), _target);
        ObjC.Send(_view, ObjC.Selector("addInteraction:"), interaction);
        return interaction;
    }

    static UIKitDrag? Of(IntPtr self)
    {
        foreach (var d in s_all)
        {
            if (d._target == self)
            {
                return d;
            }
        }

        return null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Begins(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr session)
    {
        try
        {
            if (Of(self) is { } d)
            {
                return d.PickUp(session, PointIn(session, s_location, d._view));
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return s_nothing;
    }

    /// <summary>Another finger tapped while one drags: what is there joins the drag, unless it is in it already.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Adds(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr session, ObjC.CGPoint at)
    {
        try
        {
            if (Of(self) is { } d)
            {
                return d.PickUp(session, at);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return s_nothing;
    }

    IntPtr PickUp(IntPtr session, ObjC.CGPoint at)
    {
        var items = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
        if (_window.Content?.DragAt(_window.ToLogical(at)) is not { } picked)
        {
            return items;
        }

        var carried = new List<SystemDragItem>();
        Own(session, carried);
        if (carried.Exists(c => c.Node == picked.Node))
        {
            return items;
        }

        foreach (var provider in Providers(picked.Data))
        {
            var item = ObjC.Send(ObjC.Send(ObjC.Class("UIDragItem"), "alloc"), ObjC.Selector("initWithItemProvider:"), provider);
            ObjC.Send(item, s_setLocalObject, NativeBlock.Holding(picked));
            ObjC.Send(items, ObjC.Selector("addObject:"), item);
            ObjC.Release(item);
        }

        return items;
    }

    /// <summary>What a drag carries, as other apps are given it: an item provider for each file, or for the text. They are the autorelease pool's.</summary>
    internal static List<IntPtr> Providers(DragData data)
    {
        var all = new List<IntPtr>();
        foreach (var path in data.FilePaths ?? [])
        {
            var s = ObjC.NewString(path);
            var url = ObjC.Send(ObjC.Class("NSURL"), ObjC.Selector("fileURLWithPath:"), s);
            ObjC.Release(s);
            var provider = ObjC.Send(ObjC.Send(ObjC.Class("NSItemProvider"), "alloc"), ObjC.Selector("initWithContentsOfURL:"), url);
            if (provider != 0)
            {
                all.Add(Named(provider, path));
            }
        }

        if (data.PlainText is { } text)
        {
            var s = ObjC.NewString(text);
            all.Add(Auto(ObjC.Send(ObjC.Send(ObjC.Class("NSItemProvider"), "alloc"), ObjC.Selector("initWithObject:"), s)));
            ObjC.Release(s);
        }

        if (data.PromisedFile is { } name)
        {
            var provider = Named(ObjC.Send(ObjC.Send(ObjC.Class("NSItemProvider"), "alloc"), "init"), name);
            var wanted = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&Wanted, data);
            Register(provider, ObjC.Selector("registerFileRepresentationForTypeIdentifier:fileOptions:visibility:loadHandler:"), TypeOf(name), 0, 0, wanted.Pointer);
            wanted.Dispose();
            all.Add(provider);
        }

        return all;
    }

    static IntPtr Named(IntPtr provider, string path)
    {
        var name = ObjC.NewString(Path.GetFileNameWithoutExtension(path));
        ObjC.Send(provider, ObjC.Selector("setSuggestedName:"), name);
        ObjC.Release(name);
        return Auto(provider);
    }

    /// <summary>The system's name for the type of a file, by its extension.</summary>
    static IntPtr TypeOf(string name)
    {
        var extension = ObjC.NewString(Path.GetExtension(name).TrimStart('.'));
        var type = ObjC.Send(ObjC.Class("UTType"), ObjC.Selector("typeWithFilenameExtension:"), extension);
        ObjC.Release(extension);
        return type != 0 ? ObjC.Send(type, "identifier") : Auto(ObjC.NewString("public.data"));
    }

    /// <summary>Another app took a promised file: it is written on a thread of its own, and UIKit told where it is.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Wanted(IntPtr block, IntPtr done)
    {
        try
        {
            var data = NativeBlock.Target<DragData>(block);
            var told = _Block_copy(done);
            _ = Task.Run(() => Fulfil(data, told));
        }
        catch (Exception ex) { Platform.Post(() => Platform.Fail(ex)); }

        return 0;
    }

    static void Fulfil(DragData data, IntPtr done)
    {
        var pool = ObjC.PoolPush();
        IntPtr url = 0, error = 0;
        try
        {
            var path = ObjC.NewString(data.Kept().FilePaths![0]);
            url = ObjC.Send(ObjC.Class("NSURL"), ObjC.Selector("fileURLWithPath:"), path);
            ObjC.Release(path);
        }
        catch (Exception ex)
        {
            var domain = ObjC.NewString("NSCocoaErrorDomain");
            error = ObjC.Send(ObjC.Class("NSError"), ObjC.Selector("errorWithDomain:code:userInfo:"), domain, 512, 0);
            ObjC.Release(domain);
            Platform.Post(() => Platform.Fail(ex));
        }

        const int Invoke = 16;
        ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, void>)Marshal.ReadIntPtr(done, Invoke))(done, url, 0, error);
        _Block_release(done);
        ObjC.PoolPop(pool);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Lifts(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr item, IntPtr session)
    {
        try
        {
            if (Of(self) is { } d && Carried(item) is { } own && First(session, own) == item)
            {
                return d.Preview(own.Region, own.Radius);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return 0;
    }

    /// <summary>The first of the items a node gave: a drag of several files shows the node once.</summary>
    static IntPtr First(IntPtr session, SystemDragItem own)
    {
        var items = ObjC.Send(session, s_items);
        nint count = ObjC.GetInt(items, s_count);
        for (nint i = 0; i < count; i++)
        {
            var item = ObjC.SendInt(items, s_at, i);
            if (Carried(item) == own)
            {
                return item;
            }
        }

        return 0;
    }

    /// <summary>A drag nobody took flies back to its node, where that is now.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Returns(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr item, IntPtr given)
    {
        try
        {
            if (Of(self) is { } d && Carried(item) is { } own)
            {
                return d._window.Content is { } content && content.PlaceOf(own.Node, out var region, out float radius) ? d.Preview(region, radius) : 0;
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return given;
    }

    IntPtr Preview(Bounds region, float radius) =>
        UIKitPreview.Of(_window, _view, region, radius, UIKitPreview.View(_window, region, picture: true), "UITargetedDragPreview");

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Began(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr session)
    {
        try
        {
            Of(self)?._window.Content?.PressTaken();
            MainRunLoop.Wake();
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>
    /// What a node gave belongs to UIKit's item for as long as that lives, so a lift that comes to nothing, of which UIKit says
    /// nothing, keeps nothing. A drag that ended lets it go at once.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Ended(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr session, nint operation)
    {
        try
        {
            var items = ObjC.Send(session, s_items);
            nint count = ObjC.GetInt(items, s_count);
            for (nint i = 0; i < count; i++)
            {
                if (ObjC.SendInt(items, s_at, i) is var item && Carried(item) != null)
                {
                    ObjC.Send(item, s_setLocalObject, 0);
                }
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    static SystemDragItem? Carried(IntPtr item) => NativeBlock.HeldBy<SystemDragItem>(ObjC.Send(item, s_localObject));

    /// <summary>What a drag of this app's carries, each node's once.</summary>
    static void Own(IntPtr session, List<SystemDragItem> into)
    {
        into.Clear();
        var items = session == 0 ? 0 : ObjC.Send(session, s_items);
        nint count = items == 0 ? 0 : ObjC.GetInt(items, s_count);
        for (nint i = 0; i < count; i++)
        {
            if (Carried(ObjC.SendInt(items, s_at, i)) is { } own && !into.Contains(own))
            {
                into.Add(own);
            }
        }
    }

    /// <summary>
    /// What a drag over the window has. UIKit asks many times a second where it would drop, so it is looked into as it comes,
    /// and again as a finger taps more into it.
    /// </summary>
    internal sealed class Cargo
    {
        IntPtr _session;
        nint _count;

        /// <summary>What this app's nodes gave, if the drag began here.</summary>
        public readonly List<SystemDragItem> Own = [];

        /// <summary>Whether it has files of another app's.</summary>
        public bool Files { get; private set; }

        /// <summary>Whether it has text of another app's.</summary>
        public bool Texts { get; private set; }

        /// <summary>Notes what a session has, if that isn't known.</summary>
        public void See(IntPtr session)
        {
            if (session != _session || ObjC.GetInt(ObjC.Send(session, s_items), s_count) != _count)
            {
                Look(session);
            }
        }

        public void Look(IntPtr session)
        {
            var items = ObjC.Send(session, s_items);
            (_session, _count) = (session, ObjC.GetInt(items, s_count));
            UIKitDrag.Own(ObjC.Send(session, "localDragSession"), Own);
            (Files, Texts) = (false, false);
            for (nint i = 0; i < _count && Own.Count == 0; i++)
            {
                bool file = KindOf(ObjC.Send(ObjC.SendInt(items, s_at, i), "itemProvider")) == Kind.File;
                Files |= file;
                Texts |= !file;
            }
        }

        public void Forget()
        {
            (_session, _count) = (0, 0);
            Own.Clear();
        }
    }

    internal enum Kind { File, Text, Link }

    /// <summary>
    /// What an item of another app's is: a file has a name, where a selection of text or a link from a browser has none.
    /// </summary>
    internal static Kind KindOf(IntPtr provider)
    {
        if (ObjC.Send(provider, "suggestedName") != 0)
        {
            return Kind.File;
        }

        return Loads(provider, "NSString") ? Kind.Text : Loads(provider, "NSURL") ? Kind.Link : Kind.File;
    }

    static bool Loads(IntPtr provider, string type) => ((long)ObjC.Send(provider, ObjC.Selector("canLoadObjectOfClass:"), ObjC.Class(type)) & 0xFF) != 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Over(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr session)
    {
        try
        {
            if (Of(self) is { } d)
            {
                d._cargo.See(session);
                var at = d._window.ToLogical(PointIn(session, s_location, d._view));
                bool taken = d._window.Content?.DragOver(at, d._cargo.Own, d._cargo.Files, d._cargo.Texts) ?? true;
                MainRunLoop.Wake();
                return Proposal(!taken ? Cancel : d._cargo.Own.Count > 0 ? Move : Copy);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return s_refusal;
    }

    /// <summary>What a drop here would do, made once for each answer. Only another app's items get the badge that says they are copied.</summary>
    static IntPtr Proposal(nint operation) => operation == Cancel ? s_refusal
        : s_proposals[operation] != 0 ? s_proposals[operation] : s_proposals[operation] = ProposalOf(operation);

    static IntPtr ProposalOf(nint operation) =>
        ObjC.SendInt(ObjC.Send(ObjC.Class("UIDropProposal"), "alloc"), ObjC.Selector("initWithDropOperation:"), operation);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Left(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr session)
    {
        try { Of(self)?.Leave(); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    void Leave()
    {
        _cargo.Forget();
        _window.Content?.DragLeft();
        MainRunLoop.Wake();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Drops(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr session)
    {
        try
        {
            if (Of(self) is { } d)
            {
                d.Drop(session);
                d.Leave();
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    void Drop(IntPtr session)
    {
        _cargo.Look(session);
        var at = _window.ToLogical(PointIn(session, s_location, _view));
        if (_cargo.Own.Count > 0)
        {
            foreach (var item in _cargo.Own.ToArray())
            {
                if (_window.Content?.DropOwn(at, item) != true)
                {
                    Give(item.Data, at);
                }
            }

            return;
        }

        var items = ObjC.Send(session, s_items);
        nint count = ObjC.GetInt(items, s_count);
        for (nint i = 0; i < count; i++)
        {
            Load(ObjC.Send(ObjC.SendInt(items, s_at, i), "itemProvider"), at);
        }
    }

    /// <summary>What a node of this app's has for others is dropped on one that takes files or text from anywhere.</summary>
    void Give(DragData data, Point at)
    {
        if (data.PlainText is { } text)
        {
            _window.TakerAt(at, file: false)?.Invoke(text);
        }
        else if (_window.TakerAt(at, file: true) is { } takes)
        {
            foreach (var path in data.FilePaths ?? [])
            {
                takes(path);
            }

            if (data.PromisedFile != null)
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        var path = data.KeptByApp();
                        Platform.Post(() => takes(path));
                    }
                    catch (Exception ex) { Platform.Post(() => Platform.Fail(ex)); }
                });
            }
        }
    }

    /// <summary>Has UIKit fetch an item of another app's, which may take a while, for whoever is under the drop.</summary>
    void Load(IntPtr provider, Point at)
    {
        var kind = KindOf(provider);
        if (_window.TakerAt(at, kind == Kind.File) is { } takes)
        {
            Fetch(provider, kind, s => Platform.Post(() => takes(s)));
        }
    }

    /// <summary>Fetches an item of another app's.</summary>
    /// <param name="provider">The item.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="takes">Gets the path of a file that is the app's to keep, or the text, on a thread of the system's.</param>
    internal static void Fetch(IntPtr provider, Kind kind, Action<string> takes)
    {
        if (kind == Kind.File)
        {
            var types = ObjC.Send(provider, "registeredTypeIdentifiers");
            var type = ObjC.GetInt(types, ObjC.Selector("count")) > 0 ? ObjC.SendInt(types, ObjC.Selector("objectAtIndex:"), 0) : Auto(ObjC.NewString("public.data"));
            var came = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&FileCame, takes);
            ObjC.Send(provider, ObjC.Selector("loadFileRepresentationForTypeIdentifier:completionHandler:"), type, came.Pointer);
            came.Dispose();
            return;
        }

        var read = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&TextCame, takes);
        ObjC.Send(provider, ObjC.Selector("loadObjectOfClass:completionHandler:"), ObjC.Class(kind == Kind.Text ? "NSString" : "NSURL"), read.Pointer);
        read.Dispose();
    }

    /// <summary>
    /// A file came, on a thread of UIKit's, which deletes it as this returns: it is moved to where the app may keep it. Its
    /// name is the other app's word, so it is made safe first.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void FileCame(IntPtr block, IntPtr url, IntPtr error)
    {
        try
        {
            if (url != 0 && TextOf(ObjC.Send(url, "path")) is { } from)
            {
                var takes = NativeBlock.Target<Action<string>>(block);
                var to = DragData.NewFile(Path.GetFileName(from), DragData.Drops);
                MoveFile(from, to);
                takes(to);
            }
        }
        catch (Exception ex) { Platform.Post(() => Platform.Fail(ex)); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void TextCame(IntPtr block, IntPtr loaded, IntPtr error)
    {
        try
        {
            if (loaded != 0 && TextOf(ObjC.Responds(loaded, ObjC.Selector("absoluteString")) ? ObjC.Send(loaded, "absoluteString") : loaded) is { } text)
            {
                NativeBlock.Target<Action<string>>(block)(text);
            }
        }
        catch (Exception ex) { Platform.Post(() => Platform.Fail(ex)); }
    }

    /// <summary>Moves a file, or a folder that is a document, by the system's own means: it may be on another volume.</summary>
    static void MoveFile(string from, string to)
    {
        var (a, b) = (ObjC.NewString(from), ObjC.NewString(to));
        IntPtr error = 0;
        var moved = ObjC.Send(ObjC.Send(ObjC.Class("NSFileManager"), "defaultManager"), ObjC.Selector("moveItemAtPath:toPath:error:"), a, b, (IntPtr)(&error));
        ObjC.Release(a);
        ObjC.Release(b);
        if (((long)moved & 0xFF) == 0)
        {
            throw new IOException($"Iodine: A dropped file couldn't be kept: {TextOf(error == 0 ? 0 : ObjC.Send(error, "localizedDescription"))}");
        }
    }

    static string? TextOf(IntPtr s) => s == 0 ? null : Marshal.PtrToStringUTF8(ObjC.Send(s, "UTF8String"));

    static IntPtr Auto(IntPtr obj) => ObjC.Send(obj, "autorelease");

    public void Dispose()
    {
        if (!s_all.Remove(this))
        {
            return;
        }

        foreach (var interaction in (ReadOnlySpan<IntPtr>)[_drag, _drop])
        {
            ObjC.Send(_view, ObjC.Selector("removeInteraction:"), interaction);
            ObjC.Release(interaction);
        }

        ObjC.Release(_target);
    }
}
