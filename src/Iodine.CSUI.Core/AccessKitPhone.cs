using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>AccessKit's adapter for UIKit, which VoiceOver, Voice Control, Switch Control and Speak Screen read.</summary>
internal static unsafe partial class AccessKit
{
    public const byte ActionScrollDown = 11, ActionScrollLeft = 12, ActionScrollRight = 13, ActionScrollUp = 14;

    /// <summary>Which of an adapter's trees a node is in. The first and only one here is the root, all zeros.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TreeId { public ulong High, Low; }

    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_new")]
    public static partial IntPtr IosAdapterNew(IntPtr view, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> activation, IntPtr activationData,
        delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> action, IntPtr actionData, delegate* unmanaged[Cdecl]<IntPtr, void> deactivation, IntPtr deactivationData);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_free")] public static partial void IosAdapterFree(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_update_if_active")]
    public static partial IntPtr IosUpdateIfActive(IntPtr adapter, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> factory, IntPtr data);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_view_did_appear")] public static partial IntPtr IosViewDidAppear(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_queued_events_raise")] public static partial void IosRaise(IntPtr events);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_is_accessibility_element")] public static partial byte IosIsElement(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_accessibility_elements")] public static partial IntPtr IosElements(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_hit_test")] public static partial IntPtr IosHitTest(IntPtr adapter, double x, double y);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_set_text_input_view")]
    public static partial void IosSetTextInputView(IntPtr adapter, IntPtr view, ulong node, TreeId tree);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_clear_text_input_view")] public static partial void IosClearTextInputView(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_adapter_redirect_accessibility_focus")] public static partial IntPtr IosRedirectFocus(IntPtr adapter);

    [LibraryImport(Lib, EntryPoint = "accesskit_ios_text_position_new")] public static partial IntPtr TextPositionNew(nuint index);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_text_position_index")] public static partial byte TextPositionIndex(IntPtr position, nuint* index);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_text_range_new")] public static partial IntPtr TextRangeNew(nuint start, nuint end);
    [LibraryImport(Lib, EntryPoint = "accesskit_ios_text_range_range")] public static partial byte TextRangeOf(IntPtr range, nuint* start, nuint* end);
}

/// <summary>
/// The adapter on iOS. UIKit asks a view for its accessibility elements, so the view SDL draws in answers with the adapter's.
/// AccessKit can put these methods on a view itself, but then nothing else has a say in them: a native view among the
/// drawing (a system control, a map) is hidden from VoiceOver, as UIKit stops looking at the subviews of a view that
/// names its elements (github.com/AccessKit/accesskit/issues/883). Here the native views that were added are named beside them.
/// </summary>
internal sealed unsafe partial class WindowAccessibility
{
    const uint PageScrolled = 1009;

    static readonly List<WindowAccessibility> s_phones = [];

    readonly List<(IntPtr View, bool First, NativeItem? Item)> _native = [];
    IntPtr _uiView;

    static IntPtr Center => ObjC.Send(ObjC.Class("NSNotificationCenter"), "defaultCenter");

    [LibraryImport("/System/Library/Frameworks/UIKit.framework/UIKit", EntryPoint = "UIAccessibilityPostNotification")]
    private static partial void PostNotification(uint notification, IntPtr argument);

    /// <summary>What UIKit knows things by. A class of its own, as the fields of this one are made on every platform, and only iOS has these.</summary>
    static class UIKitNames
    {
        public static readonly IntPtr MutableArray = ObjC.Class("NSMutableArray"), Array = ObjC.Selector("array"), AddObject = ObjC.Selector("addObject:"),
            AddAll = ObjC.Selector("addObjectsFromArray:"), Frame = ObjC.Selector("accessibilityFrame"), IsHidden = ObjC.Selector("isHidden"),
            UserInfo = ObjC.Selector("userInfo"), ObjectForKey = ObjC.Selector("objectForKey:"), Identifier = ObjC.Selector("accessibilityIdentifier"),
            FocusedElement = UIKit.Constant("UIAccessibilityFocusedElementKey"), Alloc = ObjC.Selector("alloc"),
            CustomAction = ObjC.Class("UIAccessibilityCustomAction"), InitAction = ObjC.Selector("initWithName:target:selector:"), DoNamed = ObjC.Selector("iodineDoNamed:"),
            Name = ObjC.Selector("name"), Container = ObjC.Selector("accessibilityContainer"), Elements = ObjC.Selector("accessibilityElements"),
            Count = ObjC.Selector("count"), ObjectAt = ObjC.Selector("objectAtIndex:");
    }

    /// <summary>Has the window's view answer for the adapter.</summary>
    void Answer(IntPtr uiView)
    {
        _uiView = uiView;
        s_phones.Add(this);
        var cls = UIKit.ClassOf(uiView);
        ObjC.TryAddMethod(cls, "isAccessibilityElement", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&IsElement, "B@:");
        ObjC.TryAddMethod(cls, "accessibilityElements", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&Elements, "@@:");
        ObjC.TryAddMethod(cls, "accessibilityHitTest:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, IntPtr, IntPtr>)&HitTest, "@@:{CGPoint=dd}@");
        ObjC.TryAddMethod(cls, "accessibilityPerformEscape", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&Escape, "B@:");
        ObjC.TryAddMethod(cls, "iodineCursorMoved:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&CursorMoved, "v@:@");
        ObjC.Send(Center, ObjC.Selector("addObserver:selector:name:object:"), uiView, ObjC.Selector("iodineCursorMoved:"),
            UIKit.Constant("UIAccessibilityElementFocusedNotification"), 0);
    }

    /// <summary>The window is on the screen: VoiceOver, if it runs, moves to what has the focus in it.</summary>
    public void Shown()
    {
        if (_uiView != 0)
        {
            RaisePhone(AccessKit.IosViewDidAppear(_adapter));
        }
    }

    /// <summary>
    /// Names a native view in the window among what assistive technology finds there, before everything the framework draws or
    /// after it. The view answers for itself and what is in it. It is held until <see cref="RemoveNativeView"/>.
    /// </summary>
    /// <param name="view">The view.</param>
    /// <param name="first">Whether it comes before everything the framework draws.</param>
    /// <param name="item">What of the window's it is, if the framework may draw over it: a finger finds it only where <see cref="Uppermost"/> says so.</param>
    public void AddNativeView(IntPtr view, bool first, NativeItem? item = null)
    {
        _native.Add((UIKit.Retain(view), first, item));
        LayoutChanged();
    }

    /// <summary>What says which of the views the framework may draw over is uppermost at a place in the window's view, in UIKit's points.</summary>
    public Func<ObjC.CGPoint, NativeItem?>? Uppermost { get; set; }

    /// <summary>What gives a place in the window's view, in UIKit's points, in the window's own pixels.</summary>
    public Func<ObjC.CGPoint, Point>? ToLogical { get; set; }

    /// <summary>Stops naming a native view.</summary>
    public void RemoveNativeView(IntPtr view)
    {
        int at = _native.FindIndex(n => n.View == view);
        if (at >= 0)
        {
            _native.RemoveAt(at);
            ObjC.Release(view);
            LayoutChanged();
        }
    }

    /// <summary>A view took the keyboard to edit a text node: assistive technology reads and edits the text through it.</summary>
    public void Editing(IntPtr view, ulong node)
    {
        if (!_disposed && _uiView != 0)
        {
            AccessKit.IosSetTextInputView(_adapter, view, node, default);
        }
    }

    /// <summary>The view let go of the keyboard.</summary>
    public void NotEditing()
    {
        if (!_disposed && _uiView != 0)
        {
            AccessKit.IosClearTextInputView(_adapter);
        }
    }

    /// <summary>VoiceOver came to the view that edits a text node, and should be on the node.</summary>
    public void RedirectFocus()
    {
        if (!_disposed && _uiView != 0)
        {
            RaisePhone(AccessKit.IosRedirectFocus(_adapter));
        }
    }

    /// <summary>Something scrolled because it was asked to by assistive technology, which then looks again at what shows.</summary>
    public void Scrolled()
    {
        if (_uiView != 0)
        {
            PostNotification(PageScrolled, 0);
        }
    }

    void LayoutChanged()
    {
        const uint Changed = 1001;
        if (_active)
        {
            PostNotification(Changed, 0);
        }
    }

    static void RaisePhone(IntPtr events)
    {
        if (events != 0)
        {
            AccessKit.IosRaise(events);
        }
    }

    void DisposePhone()
    {
        s_phones.Remove(this);
        ObjC.Send(Center, ObjC.Selector("removeObserver:name:object:"), _uiView, UIKit.Constant("UIAccessibilityElementFocusedNotification"), 0);
        foreach (var (view, _, _) in _native)
        {
            ObjC.Release(view);
        }

        _native.Clear();
        AccessKit.IosAdapterFree(_adapter);
    }

    /// <summary>
    /// Has the adapter's elements offer the actions their nodes have names for, which AccessKit 0.24 leaves out. Their class
    /// is there once the adapter has made one.
    /// </summary>
    static void OfferNamedActions(IntPtr element)
    {
        if (s_offers || element == 0 || ObjC.Class("AccessKitNode") is not (var cls and not 0))
        {
            return;
        }

        s_offers = true;
        ObjC.TryAddMethod(cls, "accessibilityCustomActions", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&NamedActions, "@@:");
        ObjC.TryAddMethod(cls, "iodineDoNamed:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte>)&DoNamed, "B@:@");
    }

    static bool s_offers;

    /// <summary>The node an element stands for, and the window it is in, by the views around it.</summary>
    static (WindowAccessibility? Window, ulong Node) NodeOf(IntPtr element)
    {
        if (element == 0 || !ObjC.Responds(element, UIKitNames.Identifier))
        {
            return default;
        }

        var name = ObjC.Send(element, UIKitNames.Identifier);
        Span<char> digits = stackalloc char[16];
        int length = UIKit.Length(name);
        digits = digits[..Math.Min(length, digits.Length)];
        UIKit.Read(name, digits);
        if (length != digits.Length || !ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong node))
        {
            return default;
        }

        var around = element;
        while (around != 0 && ObjC.Responds(around, UIKitNames.Container))
        {
            around = ObjC.Send(around, UIKitNames.Container);
            if (Of(around) is { } window)
            {
                return (window, node);
            }
        }

        return default;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr NamedActions(IntPtr self, IntPtr cmd)
    {
        try
        {
            var (window, node) = NodeOf(self);
            if (window?._source?.NamedActions(node) is not { Count: > 0 } names)
            {
                return 0;
            }

            var actions = ObjC.Send(UIKitNames.MutableArray, UIKitNames.Array);
            foreach (string name in names)
            {
                var action = ObjC.Send(ObjC.Send(UIKitNames.CustomAction, UIKitNames.Alloc), UIKitNames.InitAction, UIKit.String(name), self, UIKitNames.DoNamed);
                ObjC.Send(actions, UIKitNames.AddObject, action);
                ObjC.Release(action);
            }

            return actions;
        }
        catch (Exception e) { Report(e); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte DoNamed(IntPtr self, IntPtr cmd, IntPtr action)
    {
        try
        {
            var (window, node) = NodeOf(self);
            return window?._source?.Perform(node, UIKit.Text(ObjC.Send(action, UIKitNames.Name))) == true ? (byte)1 : (byte)0;
        }
        catch (Exception e) { Report(e); return 0; }
    }

    static WindowAccessibility? Of(IntPtr view)
    {
        foreach (var a in s_phones)
        {
            if (a._uiView == view)
            {
                return a;
            }
        }

        return null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte IsElement(IntPtr self, IntPtr cmd)
    {
        try { return Of(self) is { } a ? AccessKit.IosIsElement(a._adapter) : (byte)0; }
        catch (Exception e) { Report(e); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Elements(IntPtr self, IntPtr cmd)
    {
        try
        {
            if (Of(self) is not { } a)
            {
                return 0;
            }

            var drawn = AccessKit.IosElements(a._adapter);
            OfferNamedActions(drawn);
            if (a._native.Count == 0)
            {
                return drawn;
            }

            var all = ObjC.Send(UIKitNames.MutableArray, UIKitNames.Array);
            foreach (var (view, first, _) in a._native)
            {
                if (first)
                {
                    ObjC.Send(all, UIKitNames.AddObject, view);
                }
            }

            if (drawn != 0)
            {
                ObjC.Send(all, UIKitNames.AddAll, drawn);
            }

            foreach (var (view, first, _) in a._native)
            {
                if (!first)
                {
                    ObjC.Send(all, UIKitNames.AddObject, view);
                }
            }

            return all;
        }
        catch (Exception e) { Report(e); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr HitTest(IntPtr self, IntPtr cmd, ObjC.CGPoint at, IntPtr uiEvent)
    {
        try
        {
            if (Of(self) is not { } a)
            {
                return 0;
            }

            var window = UIKit.GetRect(self, UIKitNames.Frame);
            for (int i = a._native.Count - 1; i >= 0; i--)
            {
                var (view, _, item) = a._native[i];
                if (item != null ? a.Uppermost?.Invoke(new(at.X - window.X, at.Y - window.Y)) == item : Covers(view, at))
                {
                    return ObjC.Responds(view, cmd) && UIKit.HitTest(view, cmd, at, uiEvent) is var inside and not 0 ? inside : view;
                }
            }

            var found = AccessKit.IosHitTest(a._adapter, at.X, at.Y);
            OfferNamedActions(found);
            if (a is not { _source: { } source, ToLogical: { } place } || !source.FindsOver(place(new(at.X - window.X, at.Y - window.Y)), out ulong over)
                || NodeOf(found).Node == over)
            {
                return found;
            }

            return over == 0 ? 0 : ElementOf(AccessKit.IosElements(a._adapter), over);
        }
        catch (Exception e) { Report(e); return 0; }
    }

    /// <summary>The element that stands for a node, among some and what is in them, or 0.</summary>
    static IntPtr ElementOf(IntPtr among, ulong node)
    {
        nint count = among == 0 ? 0 : ObjC.Send(among, UIKitNames.Count);
        for (nint i = 0; i < count; i++)
        {
            var element = ObjC.Send(among, UIKitNames.ObjectAt, i);
            if (NodeOf(element).Node == node)
            {
                return element;
            }

            if (ObjC.Responds(element, UIKitNames.Elements) && ElementOf(ObjC.Send(element, UIKitNames.Elements), node) is var inside and not 0)
            {
                return inside;
            }
        }

        return 0;
    }

    /// <summary>Whether a view shows at a place on the screen. It says where it is only once UIKit's code for assistive technology is loaded.</summary>
    static bool Covers(IntPtr view, ObjC.CGPoint at)
    {
        var r = UIKit.GetRect(view, UIKitNames.Frame);
        return at.X >= r.X && at.X < r.X + r.Width && at.Y >= r.Y && at.Y < r.Y + r.Height && ObjC.GetBool(view, UIKitNames.IsHidden) == 0;
    }

    /// <summary>
    /// VoiceOver's cursor, or Switch Control's, came to an element. It goes through a list to rows scrolled out of sight, which a
    /// scroll view of UIKit's brings into view by itself and AccessKit's objects don't.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void CursorMoved(IntPtr self, IntPtr cmd, IntPtr notification)
    {
        try
        {
            var element = ObjC.Send(ObjC.Send(notification, UIKitNames.UserInfo), UIKitNames.ObjectForKey, UIKitNames.FocusedElement);
            if (Of(self) is { } a && NodeOf(element) is { Window: { } window, Node: var node } && window == a)
            {
                a._source?.Perform(AccessKit.ActionScrollIntoView, node, null, null);
            }
        }
        catch (Exception e) { Report(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte Escape(IntPtr self, IntPtr cmd)
    {
        try { return Of(self)?._source?.Escape() == true ? (byte)1 : (byte)0; }
        catch (Exception e) { Report(e); return 0; }
    }
}
