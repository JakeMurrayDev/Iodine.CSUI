using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The system's menus for a window's nodes on iOS: for a long press, and for a mouse's secondary click, UIKit asks what menu
/// there is, lifts a picture of the node and shows the menu beside it.
/// </summary>
internal sealed unsafe partial class UIKitMenu : IDisposable
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")]
    private static partial IntPtr MenuWith(IntPtr receiver, IntPtr selector, IntPtr title, IntPtr image, IntPtr identifier, nuint options, IntPtr children);

    const nuint Inline = 1;
    const nint Disabled = 1, Destructive = 2;

    static readonly List<UIKitMenu> s_all = [];

    readonly PlatformWindow _window;
    readonly IntPtr _view, _target, _interaction;
    SystemMenu? _open;

    /// <summary>Shows the menus of a view's nodes.</summary>
    /// <param name="window">The window it is.</param>
    /// <param name="view">The view its touches go to.</param>
    public UIKitMenu(PlatformWindow window, IntPtr view)
    {
        _window = window;
        _view = view;
        var pool = ObjC.PoolPush();
        try
        {
            var cls = ObjC.DefineClass("NSObject", "IodineContextMenu", static c =>
            {
                ObjC.AddMethod(c, "contextMenuInteraction:configurationForMenuAtLocation:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, ObjC.CGPoint, IntPtr>)&Asked, "@@:@{CGPoint=dd}");
                ObjC.AddMethod(c, "contextMenuInteraction:configuration:highlightPreviewForItemWithIdentifier:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&Preview, "@@:@@@");
                ObjC.AddMethod(c, "contextMenuInteraction:configuration:dismissalPreviewForItemWithIdentifier:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&Preview, "@@:@@@");
                ObjC.AddMethod(c, "contextMenuInteraction:previewForHighlightingMenuWithConfiguration:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&PreviewBefore, "@@:@@");
                ObjC.AddMethod(c, "contextMenuInteraction:previewForDismissingMenuWithConfiguration:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&PreviewBefore, "@@:@@");
                ObjC.AddMethod(c, "contextMenuInteraction:willDisplayMenuForConfiguration:animator:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&Shown, "v@:@@@");
                ObjC.AddProtocol(c, ObjC.Protocol("UIContextMenuInteractionDelegate"));
            });
            _target = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
            _interaction = ObjC.Send(ObjC.Send(ObjC.Class("UIContextMenuInteraction"), "alloc"), ObjC.Selector("initWithDelegate:"), _target);
            ObjC.Send(view, ObjC.Selector("addInteraction:"), _interaction);
        }
        finally { ObjC.PoolPop(pool); }

        s_all.Add(this);
    }

    static UIKitMenu? Of(IntPtr self)
    {
        foreach (var m in s_all)
        {
            if (m._target == self)
            {
                return m;
            }
        }

        return null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Asked(IntPtr self, IntPtr cmd, IntPtr interaction, ObjC.CGPoint at)
    {
        try
        {
            if (Of(self) is { } m && m._window.Content?.MenuAt(m._window.ToLogical(at)) is { } menu)
            {
                m._open = menu;
                var made = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&Make, menu);
                var configuration = ObjC.Send(ObjC.Class("UIContextMenuConfiguration"), ObjC.Selector("configurationWithIdentifier:previewProvider:actionProvider:"), 0, 0, made.Pointer);
                made.Dispose();
                return configuration;
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Make(IntPtr block, IntPtr suggested)
    {
        try
        {
            var menu = NativeBlock.Target<SystemMenu>(block);
            return Menu(menu.Title, null, menu.Items, 0);
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return 0;
    }

    /// <summary>
    /// A <c>UIMenu</c> of some items, the autorelease pool's. UIKit has no lines to put between items: it draws them around a
    /// menu shown in place of its item, which each group between separators is.
    /// </summary>
    internal static IntPtr Menu(string title, string? symbol, IReadOnlyList<SystemMenuItem> items, nuint options)
    {
        var children = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
        var group = children;
        bool parted = false;
        foreach (var item in items)
        {
            parted |= item.Separator;
        }

        if (parted)
        {
            group = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
        }

        foreach (var item in items)
        {
            if (item.Separator)
            {
                Close(children, group);
                group = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
            }
            else
            {
                ObjC.Send(group, ObjC.Selector("addObject:"), item.Items is { } inner ? Menu(item.Label, item.Symbol, inner, 0) : ActionOf(item));
            }
        }

        if (parted)
        {
            Close(children, group);
        }

        return MenuOf(title, symbol, children, options);
    }

    static void Close(IntPtr children, IntPtr group)
    {
        if (ObjC.GetInt(group, ObjC.Selector("count")) > 0)
        {
            ObjC.Send(children, ObjC.Selector("addObject:"), MenuOf("", null, group, Inline));
        }
    }

    static IntPtr MenuOf(string title, string? symbol, IntPtr children, nuint options)
    {
        var name = ObjC.NewString(title);
        var menu = MenuWith(ObjC.Class("UIMenu"), ObjC.Selector("menuWithTitle:image:identifier:options:children:"), name, ImageOf(symbol), 0, options, children);
        ObjC.Release(name);
        return menu;
    }

    static IntPtr ActionOf(SystemMenuItem item)
    {
        var name = ObjC.NewString(item.Label);
        var chosen = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Chosen, item);
        var action = ObjC.Send(ObjC.Class("UIAction"), ObjC.Selector("actionWithTitle:image:identifier:handler:"), name, ImageOf(item.Symbol), 0, chosen.Pointer);
        chosen.Dispose();
        ObjC.Release(name);
        ObjC.SendInt(action, ObjC.Selector("setAttributes:"), (item.Enabled ? 0 : Disabled) | (item.Destructive ? Destructive : 0));
        ObjC.SendInt(action, ObjC.Selector("setState:"), item.Checked ? 1 : 0);
        return action;
    }

    /// <summary>One of the system's symbols by its name, or none if it has none by that name.</summary>
    static IntPtr ImageOf(string? symbol)
    {
        if (symbol is null)
        {
            return 0;
        }

        var name = ObjC.NewString(symbol);
        var image = ObjC.Send(ObjC.Class("UIImage"), ObjC.Selector("systemImageNamed:"), name);
        ObjC.Release(name);
        return image;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Chosen(IntPtr block, IntPtr action)
    {
        try
        {
            NativeBlock.Target<SystemMenuItem>(block).Run?.Invoke();
            MainRunLoop.Wake();
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>What UIKit lifts as the menu opens, and puts back as it closes, wherever the node is by then.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Preview(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr configuration, IntPtr identifier)
    {
        try { return PreviewOf(self); }
        catch (Exception ex) { Platform.Fail(ex); }

        return 0;
    }

    /// <summary>The same before iOS 16, whose menus have one item to lift and no name for it.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr PreviewBefore(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr configuration)
    {
        try { return PreviewOf(self); }
        catch (Exception ex) { Platform.Fail(ex); }

        return 0;
    }

    static IntPtr PreviewOf(IntPtr self) =>
        Of(self) is { _open: { } menu } m && m._window.Content is { } content && content.PlaceOf(menu.Node, out var region, out float radius)
            ? UIKitPreview.Of(m._window, m._view, region, radius, UIKitPreview.View(m._window, region, picture: true)) : 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Shown(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr configuration, IntPtr animator)
    {
        try
        {
            Of(self)?._window.Content?.PressTaken();
            MainRunLoop.Wake();
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    public void Dispose()
    {
        if (!s_all.Remove(this))
        {
            return;
        }

        ObjC.Send(_view, ObjC.Selector("removeInteraction:"), _interaction);
        ObjC.Release(_interaction);
        ObjC.Release(_target);
    }
}
