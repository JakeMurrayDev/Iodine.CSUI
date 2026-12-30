using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// UIKit's <c>UIPasteControl</c>, from iOS 16. Only a press on one of these, or the edit menu's Paste, lets an app read what
/// another app copied without iOS asking the person. The control draws itself, so that nothing else can pass for it.
/// </summary>
/// <remarks>
/// It lies in a view of the size that shows of it, which cuts it off where the node is scrolled out of sight. The control's looks
/// are fixed as it is made, so new colors make a new one.
/// </remarks>
internal sealed unsafe partial class UIKitPasteControl : IPasteControl
{
    static readonly List<UIKitPasteControl> s_all = [];

    readonly PlatformWindow _window;
    readonly Action<ClipboardItem> _pasted;
    readonly string[] _mimeTypes;
    readonly PasteButtonLabel _label;

    /// <summary>What the control hands the clipboard to, the view that cuts the control off, and one in the node's background under it:
    /// the control is see-through while there is nothing to paste, and the node's own words would show.</summary>
    readonly IntPtr _target, _frame, _back;

    IntPtr _control;
    PastePlace _place;
    double _points;
    bool _named, _disposed;

    /// <summary>Makes a control, which shows once it is placed.</summary>
    /// <param name="window">The window it is in.</param>
    /// <param name="root">The view the framework draws in.</param>
    /// <param name="mimeTypes">What it takes, the best first.</param>
    /// <param name="label">What it shows.</param>
    /// <param name="pasted">Gets what was pasted, on the platform thread.</param>
    public UIKitPasteControl(PlatformWindow window, IntPtr root, IReadOnlyList<string> mimeTypes, PasteButtonLabel label, Action<ClipboardItem> pasted)
    {
        (_window, _label, _pasted, _mimeTypes) = (window, label, pasted, [.. mimeTypes]);
        var pool = ObjC.PoolPush();
        try
        {
            _target = UIKit.New(TargetClass());
            _frame = UIKit.New(ObjC.Class("UIView"));
            _back = UIKit.New(ObjC.Class("UIView"));
            s_all.Add(this);
            ObjC.Send(_frame, ObjC.Selector("addSubview:"), _back);
            ObjC.SendBool(_frame, ObjC.Selector("setClipsToBounds:"), 1);
            ObjC.SendBool(_frame, ObjC.Selector("setHidden:"), 1);
            if (window.Natives is { } natives)
            {
                ObjC.Send(root, ObjC.Selector("insertSubview:aboveSubview:"), _frame, natives.Root);
            }
            else
            {
                UIKit.InsertAt(root, ObjC.Selector("insertSubview:atIndex:"), _frame, 0);
            }
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Whether the system has the control.</summary>
    public static bool Exists => ObjC.Class("UIPasteControl") != 0;

    /// <summary>What the control hands the clipboard to, for a check that stands in for a finger.</summary>
    internal IntPtr Target => _target;

    /// <inheritdoc/>
    public void Place(in PastePlace place) => Place(place, _window.PointsPerPixel);

    void Place(in PastePlace place, double points)
    {
        if (_disposed || (place == _place && points == _points))
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            if (_control == 0 || place.Radius != _place.Radius || place.Background != _place.Background || place.Foreground != _place.Foreground || points != _points)
            {
                Make(place, points);
            }

            (_place, _points) = (place, points);
            var seen = place.Box.Intersect(place.Clip);
            bool shown = place.Shown && seen.Width > 0 && seen.Height > 0;
            if (shown)
            {
                UIKit.SetRect(_frame, s_setFrame, UIKit.Rect.Of(seen, points));
                var inside = UIKit.Rect.Of(new Bounds(place.Box.X - seen.X, place.Box.Y - seen.Y, place.Box.Width, place.Box.Height), points);
                UIKit.SetRect(_back, s_setFrame, inside);
                UIKit.SetRect(_control, s_setFrame, inside);
            }

            ObjC.SendBool(_frame, s_setHidden, shown ? (byte)0 : (byte)1);
            Name(shown);
        }
        finally { ObjC.PoolPop(pool); }
    }

    static readonly IntPtr s_setFrame = ObjC.Selector("setFrame:"), s_setHidden = ObjC.Selector("setHidden:");

    /// <summary>VoiceOver finds the control itself while it shows.</summary>
    void Name(bool shown)
    {
        if (shown == _named || _window.Accessibility is not { } access)
        {
            return;
        }

        _named = shown;
        if (shown)
        {
            access.AddNativeView(_frame, first: false);
        }
        else
        {
            access.RemoveNativeView(_frame);
        }
    }

    void Make(in PastePlace place, double points)
    {
        var look = UIKit.Autorelease(UIKit.New(ObjC.Class("UIPasteControlConfiguration")));
        ObjC.SendInt(look, ObjC.Selector("setDisplayMode:"), (nint)_label);
        ObjC.SendInt(look, ObjC.Selector("setCornerStyle:"), -1);
        double radius = place.Radius * points;
        UIKit.SetDouble(look, ObjC.Selector("setCornerRadius:"), radius);
        UIKit.SetDouble(ObjC.Send(_back, "layer"), ObjC.Selector("setCornerRadius:"), radius);
        ObjC.Send(_back, ObjC.Selector("setBackgroundColor:"), UIKit.Color(place.Background));
        if (!place.Background.IsTransparent)
        {
            ObjC.Send(look, ObjC.Selector("setBaseBackgroundColor:"), UIKit.Color(place.Background));
        }

        if (place.Foreground is { } text)
        {
            ObjC.Send(look, ObjC.Selector("setBaseForegroundColor:"), UIKit.Color(text));
        }

        Drop();
        _control = ObjC.Send(ObjC.Send(ObjC.Class("UIPasteControl"), "alloc"), ObjC.Selector("initWithConfiguration:"), look);
        ObjC.Send(_control, ObjC.Selector("setTarget:"), _target);
        ObjC.Send(_frame, ObjC.Selector("addSubview:"), _control);
    }

    void Drop()
    {
        if (_control != 0)
        {
            ObjC.Send(_control, "removeFromSuperview");
            ObjC.Release(_control);
            _control = 0;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        s_all.Remove(this);
        var pool = ObjC.PoolPush();
        try
        {
            Name(false);
            Drop();
            ObjC.Send(_frame, "removeFromSuperview");
            ObjC.Release(_back);
            ObjC.Release(_frame);
            ObjC.Release(_target);
        }
        finally { ObjC.PoolPop(pool); }
    }

    static UIKitPasteControl? Of(IntPtr target)
    {
        foreach (var control in s_all)
        {
            if (control._target == target)
            {
                return control;
            }
        }

        return null;
    }

    static IntPtr TargetClass() => ObjC.DefineClass("NSObject", "IodinePasteTarget", static cls =>
    {
        ObjC.AddProtocol(cls, ObjC.Protocol("UIPasteConfigurationSupporting"));
        ObjC.AddMethod(cls, "pasteConfiguration", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&Configuration, "@@:");
        ObjC.AddMethod(cls, "setPasteConfiguration:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&SetConfiguration, "v@:@");
        ObjC.AddMethod(cls, "canPasteItemProviders:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte>)&CanPaste, "B@:@");
        ObjC.AddMethod(cls, "pasteItemProviders:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Pasted, "v@:@");
    });

    /// <summary>Uniform Type Identifiers' name for a MIME type, or nil for one that nothing knows.</summary>
    static IntPtr Identifier(string mimeType) =>
        ObjC.Send(ObjC.Send(ObjC.Class("UTType"), ObjC.Selector("typeWithMIMEType:"), UIKit.String(mimeType)), "identifier");

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Configuration(IntPtr self, IntPtr cmd)
    {
        try
        {
            var takes = UIKit.Autorelease(UIKit.New(ObjC.Class("UIPasteConfiguration")));
            foreach (var mimeType in Of(self)?._mimeTypes ?? [])
            {
                if (ClipboardItem.IsText(mimeType))
                {
                    ObjC.Send(takes, ObjC.Selector("addTypeIdentifiersForAcceptingClass:"), ObjC.Class("NSString"));
                }
                else if (Identifier(mimeType) is var name and not 0)
                {
                    ObjC.Send(takes, ObjC.Selector("addAcceptableTypeIdentifiers:"), UIKit.Array([name]));
                }
            }

            return takes;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void SetConfiguration(IntPtr self, IntPtr cmd, IntPtr configuration)
    {
    }

    /// <summary>The person pressed the control. What it hands over may still have to come from another device, so it is loaded off the platform thread.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Pasted(IntPtr self, IntPtr cmd, IntPtr providers)
    {
        try
        {
            if (Of(self) is not { } control)
            {
                return;
            }

            if (control.Best(providers, out string mimeType, out var name) is var provider and not 0)
            {
                Load(control, provider, mimeType, name);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>What offers the kind of data the control likes best, or nil, with the kind's MIME type and its identifier, which is nil for text.</summary>
    IntPtr Best(IntPtr providers, out string mimeType, out IntPtr name)
    {
        nint count = ObjC.GetInt(providers, ObjC.Selector("count"));
        foreach (var type in _mimeTypes)
        {
            bool text = ClipboardItem.IsText(type);
            (mimeType, name) = (type, text ? 0 : Identifier(type));
            for (nint i = 0; i < count; i++)
            {
                var provider = ObjC.SendInt(providers, ObjC.Selector("objectAtIndex:"), i);
                if (text ? UIKit.Yes(ObjC.Send(provider, ObjC.Selector("canLoadObjectOfClass:"), ObjC.Class("NSString")))
                    : name != 0 && UIKit.Yes(ObjC.Send(provider, ObjC.Selector("hasItemConformingToTypeIdentifier:"), name)))
                {
                    return provider;
                }
            }
        }

        (mimeType, name) = ("", 0);
        return 0;
    }

    /// <summary>Whether the control has anything to paste: it is faint while this says no.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte CanPaste(IntPtr self, IntPtr cmd, IntPtr providers)
    {
        try { return Of(self) is { } control && control.Best(providers, out _, out _) != 0 ? (byte)1 : (byte)0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    static void Load(UIKitPasteControl control, IntPtr provider, string mimeType, IntPtr name)
    {
        var to = GCHandle.Alloc(new Loading(control, mimeType));
        var block = new Block(&Loaded, GCHandle.ToIntPtr(to));
        if (name == 0)
        {
            ObjC.Send(provider, ObjC.Selector("loadObjectOfClass:completionHandler:"), ObjC.Class("NSString"), (IntPtr)(&block));
        }
        else
        {
            ObjC.Send(provider, ObjC.Selector("loadDataRepresentationForTypeIdentifier:completionHandler:"), name, (IntPtr)(&block));
        }
    }

    sealed record Loading(UIKitPasteControl Control, string MimeType);

    /// <summary>What was asked for is here, on a thread of the system's: text, or data, or nil if it couldn't be had.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Loaded(Block* block, IntPtr loaded, IntPtr error)
    {
        try
        {
            var handle = GCHandle.FromIntPtr(block->Captured);
            var (control, mimeType) = (Loading)handle.Target!;
            handle.Free();
            if (loaded == 0)
            {
                return;
            }

            ClipboardItem item;
            if (ClipboardItem.IsText(mimeType))
            {
                item = ClipboardItem.Text(UIKit.Text(loaded));
            }
            else
            {
                var bytes = (void*)ObjC.Send(loaded, "bytes");
                item = new ClipboardItem(mimeType, new ReadOnlySpan<byte>(bytes, (int)ObjC.GetInt(loaded, ObjC.Selector("length"))).ToArray());
            }

            Platform.Post(() =>
            {
                if (!control._disposed)
                {
                    control._pasted(item);
                }
            });
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>
    /// An Objective-C block of two arguments, as clang lays one out: what it is called with first, and one value of ours after
    /// what every block has. Whoever keeps it copies it, so it may be on the stack.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    struct Block
    {
        readonly IntPtr _class;
        readonly int _flags, _reserved;
        readonly delegate* unmanaged[Cdecl]<Block*, IntPtr, IntPtr, void> _invoke;
        readonly Shape* _shape;

        public readonly IntPtr Captured;

        public Block(delegate* unmanaged[Cdecl]<Block*, IntPtr, IntPtr, void> invoke, IntPtr captured)
        {
            const int HasSignature = 1 << 30;
            _class = s_stackBlock;
            _flags = HasSignature;
            _invoke = invoke;
            _shape = s_shape;
            Captured = captured;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Shape
    {
        public nuint Reserved, Size;
        public byte* Signature;
    }

    static readonly IntPtr s_stackBlock = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteStackBlock");
    static readonly Shape* s_shape = MakeShape();

    static Shape* MakeShape()
    {
        var shape = (Shape*)NativeMemory.Alloc((nuint)sizeof(Shape));
        *shape = new Shape { Size = (nuint)sizeof(Block), Signature = (byte*)Marshal.StringToCoTaskMemUTF8("v24@?0@8@16") };
        return shape;
    }
}
