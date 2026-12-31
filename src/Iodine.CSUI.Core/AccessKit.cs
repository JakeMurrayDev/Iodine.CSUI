using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Iodine.CSUI;

/// <summary>
/// AccessKit's C API (accesskit-c 0.24): the platform side of accessibility. A toolkit describes its UI as a tree of
/// nodes and pushes updates; AccessKit answers VoiceOver (NSAccessibility, and UIAccessibility on iOS), Narrator and NVDA (UI Automation) and
/// Orca (AT-SPI), and hands their requests back as actions. Only what the framework uses is declared.
/// </summary>
internal static unsafe partial class AccessKit
{
    const string Lib = "accesskit";

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public double X0, Y0, X1, Y1; public Rect(double x0, double y0, double x1, double y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; } }

    [StructLayout(LayoutKind.Sequential)]
    public struct Affine { public double A, B, C, D, E, F; }

    public const byte RoleUnknown = 0, RoleTextRun = 1, RoleCell = 2, RoleLabel = 3, RoleImage = 4, RoleLink = 5, RoleRow = 6, RoleListItem = 7,
        RoleMenuItem = 11, RoleGenericContainer = 14, RoleCheckBox = 15, RoleRadioButton = 16, RoleTextInput = 17, RoleButton = 18,
        RoleColumnHeader = 22, RoleList = 24, RoleTable = 25, RoleSwitch = 29, RoleMenu = 30, RoleMultilineTextInput = 31, RoleSearchInput = 32, RolePasswordInput = 40,
        RoleAlert = 44, RoleAlertDialog = 45, RoleDialog = 66, RoleGroup = 78, RoleHeading = 80, RoleProgressIndicator = 101, RoleRegion = 103,
        RoleScrollView = 108, RoleSlider = 113, RoleSplitter = 115, RoleStatus = 116, RoleTab = 120, RoleTabList = 121,
        RoleTabPanel = 122, RoleToolbar = 127, RoleTooltip = 128, RoleWindow = 133,
        RoleMeter = 97, RoleRadioGroup = 102, RoleSpinButton = 114,
        RoleMenuBar = 93, RoleMenuItemCheckBox = 94, RoleMenuItemRadio = 95, RoleNavigation = 98,
        RoleListBoxOption = 10, RoleComboBox = 56, RoleEditableComboBox = 57, RoleListBox = 87,
        RoleTreeItem = 9, RoleRowHeader = 21, RoleForm = 75, RoleGrid = 76, RoleGridCell = 77, RoleTree = 129;
    public const byte AriaCurrentPage = 2;
    public const byte OrientationHorizontal = 0, OrientationVertical = 1;

    public const byte ActionClick = 0, ActionFocus = 1, ActionCollapse = 3, ActionExpand = 4, ActionDecrement = 6,
        ActionIncrement = 7, ActionScrollIntoView = 15, ActionSetTextSelection = 18, ActionSetValue = 20;
    public const byte TextDirectionLeftToRight = 0, TextDirectionRightToLeft = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct TextPosition { public ulong Node; public nuint CharacterIndex; }

    [StructLayout(LayoutKind.Sequential)]
    public struct TextSelection { public TextPosition Anchor, Focus; }

    public const byte ToggledFalse = 0, ToggledTrue = 1, ToggledMixed = 2;
    public const byte InvalidTrue = 0;

    [LibraryImport(Lib, EntryPoint = "accesskit_node_new")] public static partial IntPtr NodeNew(byte role);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_label")] public static partial void NodeSetLabel(IntPtr node, byte* value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_value")] public static partial void NodeSetValue(IntPtr node, byte* value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_description")] public static partial void NodeSetDescription(IntPtr node, byte* value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_placeholder")] public static partial void NodeSetPlaceholder(IntPtr node, byte* value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_author_id_with_length")] public static partial void NodeSetAuthorId(IntPtr node, byte* value, nuint length);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_bounds")] public static partial void NodeSetBounds(IntPtr node, Rect value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_transform")] public static partial void NodeSetTransform(IntPtr node, Affine value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_children")] public static partial void NodeSetChildren(IntPtr node, nuint length, ulong* values);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_add_action")] public static partial void NodeAddAction(IntPtr node, byte action);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_toggled")] public static partial void NodeSetToggled(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_disabled")] public static partial void NodeSetDisabled(IntPtr node);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_read_only")] public static partial void NodeSetReadOnly(IntPtr node);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_modal")] public static partial void NodeSetModal(IntPtr node);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_multiselectable")] public static partial void NodeSetMultiselectable(IntPtr node);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_active_descendant")] public static partial void NodeSetActiveDescendant(IntPtr node, ulong id);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_push_controlled")] public static partial void NodePushControlled(IntPtr node, ulong id);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_required")] public static partial void NodeSetRequired(IntPtr node);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_busy")] public static partial void NodeSetBusy(IntPtr node);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_invalid")] public static partial void NodeSetInvalid(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_expanded")] public static partial void NodeSetExpanded(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_selected")] public static partial void NodeSetSelected(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_numeric_value")] public static partial void NodeSetNumericValue(IntPtr node, double value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_min_numeric_value")] public static partial void NodeSetMinNumericValue(IntPtr node, double value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_max_numeric_value")] public static partial void NodeSetMaxNumericValue(IntPtr node, double value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_level")] public static partial void NodeSetLevel(IntPtr node, nuint value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_live")] public static partial void NodeSetLive(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_has_popup")] public static partial void NodeSetHasPopup(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_aria_current")] public static partial void NodeSetAriaCurrent(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_orientation")] public static partial void NodeSetOrientation(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_character_lengths")] public static partial void NodeSetCharacterLengths(IntPtr node, nuint length, byte* values);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_character_positions")] public static partial void NodeSetCharacterPositions(IntPtr node, nuint length, float* values);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_character_widths")] public static partial void NodeSetCharacterWidths(IntPtr node, nuint length, float* values);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_word_starts")] public static partial void NodeSetWordStarts(IntPtr node, nuint length, byte* values);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_text_direction")] public static partial void NodeSetTextDirection(IntPtr node, byte value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_text_selection")] public static partial void NodeSetTextSelection(IntPtr node, TextSelection value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_free")] public static partial void NodeFree(IntPtr node);

    [LibraryImport(Lib, EntryPoint = "accesskit_tree_info_new")] public static partial IntPtr TreeInfoNew(ulong root);
    [LibraryImport(Lib, EntryPoint = "accesskit_tree_info_set_toolkit_name")] public static partial void TreeInfoSetToolkitName(IntPtr tree, byte* name);
    [LibraryImport(Lib, EntryPoint = "accesskit_tree_update_with_capacity_and_focus")] public static partial IntPtr TreeUpdateNew(nuint capacity, ulong focus);
    [LibraryImport(Lib, EntryPoint = "accesskit_tree_update_push_node")] public static partial void TreeUpdatePushNode(IntPtr update, ulong id, IntPtr node);
    [LibraryImport(Lib, EntryPoint = "accesskit_tree_update_set_focus")] public static partial void TreeUpdateSetFocus(IntPtr update, ulong focus);
    [LibraryImport(Lib, EntryPoint = "accesskit_tree_update_set_tree_info")] public static partial void TreeUpdateSetTreeInfo(IntPtr update, IntPtr tree);
    [LibraryImport(Lib, EntryPoint = "accesskit_tree_update_free")] public static partial void TreeUpdateFree(IntPtr update);
    [LibraryImport(Lib, EntryPoint = "accesskit_tree_update_debug")] public static partial byte* TreeUpdateDebug(IntPtr update);
    [LibraryImport(Lib, EntryPoint = "accesskit_string_free")] public static partial void StringFree(byte* s);
    [LibraryImport(Lib, EntryPoint = "accesskit_action_request_free")] public static partial void ActionRequestFree(IntPtr request);
    [LibraryImport(Lib, EntryPoint = "accesskit_affine_scale")] public static partial Affine AffineScale(double s);

    [LibraryImport(Lib, EntryPoint = "accesskit_macos_subclassing_adapter_for_window")]
    public static partial IntPtr MacAdapterForWindow(IntPtr window, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> activation, IntPtr activationData,
        delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> action, IntPtr actionData);
    [LibraryImport(Lib, EntryPoint = "accesskit_macos_subclassing_adapter_free")] public static partial void MacAdapterFree(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_macos_subclassing_adapter_update_if_active")]
    public static partial IntPtr MacUpdateIfActive(IntPtr adapter, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> factory, IntPtr data);
    [LibraryImport(Lib, EntryPoint = "accesskit_macos_subclassing_adapter_update_view_focus_state")]
    public static partial IntPtr MacUpdateFocusState(IntPtr adapter, byte focused);
    [LibraryImport(Lib, EntryPoint = "accesskit_macos_queued_events_raise")] public static partial void MacRaise(IntPtr events);
    [LibraryImport(Lib, EntryPoint = "accesskit_macos_add_focus_forwarder_to_window_class")] public static partial void MacAddFocusForwarder(byte* className);

    [LibraryImport(Lib, EntryPoint = "accesskit_windows_subclassing_adapter_new")]
    public static partial IntPtr WinAdapterNew(IntPtr hwnd, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> activation, IntPtr activationData,
        delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> action, IntPtr actionData);
    [LibraryImport(Lib, EntryPoint = "accesskit_windows_subclassing_adapter_free")] public static partial void WinAdapterFree(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_windows_subclassing_adapter_update_if_active")]
    public static partial IntPtr WinUpdateIfActive(IntPtr adapter, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> factory, IntPtr data);
    [LibraryImport(Lib, EntryPoint = "accesskit_windows_queued_events_raise")] public static partial void WinRaise(IntPtr events);

    [LibraryImport(Lib, EntryPoint = "accesskit_unix_adapter_new")]
    public static partial IntPtr UnixAdapterNew(delegate* unmanaged[Cdecl]<IntPtr, IntPtr> activation, IntPtr activationData,
        delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> action, IntPtr actionData, delegate* unmanaged[Cdecl]<IntPtr, void> deactivation, IntPtr deactivationData);
    [LibraryImport(Lib, EntryPoint = "accesskit_unix_adapter_free")] public static partial void UnixAdapterFree(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_unix_adapter_update_if_active")]
    public static partial void UnixUpdateIfActive(IntPtr adapter, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> factory, IntPtr data);
    [LibraryImport(Lib, EntryPoint = "accesskit_unix_adapter_update_window_focus_state")] public static partial void UnixUpdateFocusState(IntPtr adapter, byte focused);
    [LibraryImport(Lib, EntryPoint = "accesskit_unix_adapter_set_root_window_bounds")] public static partial void UnixSetRootWindowBounds(IntPtr adapter, Rect outer, Rect inner);

    static int s_available;

    /// <summary>Whether the native library loads on this machine (it is not shipped for every platform).</summary>
    public static bool Available
    {
        get
        {
            if (s_available == 0)
            {
                s_available = NativeLibrary.TryLoad(Lib, typeof(AccessKit).Assembly, null, out _) || AppFrameworks.TryLoad(Lib, out _) ? 1 : -1;
            }

            return s_available > 0;
        }
    }

    /// <summary>The update's contents, as AccessKit prints them (for tests and debugging).</summary>
    public static string Debug(IntPtr update)
    {
        byte* s = TreeUpdateDebug(update);
        try { return Marshal.PtrToStringUTF8((IntPtr)s) ?? ""; }
        finally { StringFree(s); }
    }

    public static (byte Action, ulong Target, string? Text, double? Number) ReadRequest(IntPtr request)
    {
        byte* r = (byte*)request;
        byte action = r[0];
        ulong target = *(ulong*)(r + 24);
        string? text = null;
        double? number = null;
        if (r[32] != 0)
        {
            int tag = *(int*)(r + 40);
            if (tag == 1)
            {
                text = Marshal.PtrToStringUTF8(*(IntPtr*)(r + 48));
            }
            else if (tag == 2)
            {
                number = *(double*)(r + 48);
            }
        }
        return (action, target, text, number);
    }

    /// <summary>The selection a set-text-selection request asks for: the run and character of each end.</summary>
    public static TextSelection ReadSelection(IntPtr request)
    {
        byte* r = (byte*)request;
        return r[32] != 0 ? *(TextSelection*)(r + 48) : default;
    }
}

/// <summary>
/// One tree update being written: the nodes that are new or changed, the focus, and (the first time) the tree's root.
/// The node handed out is filled in, then pushed; strings go across as UTF-8 without managed allocation.
/// </summary>
internal readonly unsafe struct AccessKitUpdate
{
    public readonly IntPtr Handle;

    /// <summary>What Android is told besides, or null on the other platforms.</summary>
    public readonly AccessNews? News;

    AccessKitUpdate(IntPtr handle, AccessNews? news) => (Handle, News) = (handle, news);

    public static AccessKitUpdate Create(int capacity, ulong focus, AccessNews? news = null) => new(AccessKit.TreeUpdateNew((nuint)capacity, focus), news);

    /// <summary>Name the tree's root and the toolkit: the first update of a tree must.</summary>
    public void SetRoot(ulong root)
    {
        var info = AccessKit.TreeInfoNew(root);
        ReadOnlySpan<byte> name = "Iodine\0"u8;
        fixed (byte* n = name)
        {
            AccessKit.TreeInfoSetToolkitName(info, n);
        }

        AccessKit.TreeUpdateSetTreeInfo(Handle, info);
    }

    public void Focus(ulong id)
    {
        AccessKit.TreeUpdateSetFocus(Handle, id);
        News?.Focus = id;
    }

    public AccessKitNode Node(byte role) => new(AccessKit.NodeNew(role));
    public void Push(ulong id, AccessKitNode node) => AccessKit.TreeUpdatePushNode(Handle, id, node.Handle);
    public string Debug() => AccessKit.Debug(Handle);
    public void Free() => AccessKit.TreeUpdateFree(Handle);
}

/// <summary>A node being described, before it is pushed to its update.</summary>
internal readonly unsafe struct AccessKitNode
{
    public readonly IntPtr Handle;
    public AccessKitNode(IntPtr handle) => Handle = handle;

    public void Label(ReadOnlySpan<char> s) => Text(s, 0);
    public void Value(ReadOnlySpan<char> s) => Text(s, 1);
    public void Description(ReadOnlySpan<char> s) => Text(s, 2);
    public void Placeholder(ReadOnlySpan<char> s) => Text(s, 3);

    /// <summary>Gives the platform's object for the node a name of its own, by which the node is found again: its id.</summary>
    public void Identifier(ulong id)
    {
        Span<byte> text = stackalloc byte[16];
        id.TryFormat(text, out int length, "x", CultureInfo.InvariantCulture);
        fixed (byte* p = text)
        {
            AccessKit.NodeSetAuthorId(Handle, p, (nuint)length);
        }
    }

    void Text(ReadOnlySpan<char> s, int which)
    {
        int max = Encoding.UTF8.GetMaxByteCount(s.Length) + 1;
        byte[]? rented = null;
        Span<byte> buffer = max <= 512 ? stackalloc byte[max] : (rented = System.Buffers.ArrayPool<byte>.Shared.Rent(max));
        int n = Encoding.UTF8.GetBytes(s, buffer);
        buffer[n] = 0;
        fixed (byte* p = buffer)
        {
            switch (which)
            {
                case 0: AccessKit.NodeSetLabel(Handle, p); break;
                case 1: AccessKit.NodeSetValue(Handle, p); break;
                case 2: AccessKit.NodeSetDescription(Handle, p); break;
                default: AccessKit.NodeSetPlaceholder(Handle, p); break;
            }
        }
        if (rented != null)
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(rented);
        }
    }

    public void Bounds(Bounds b) => AccessKit.NodeSetBounds(Handle, new AccessKit.Rect(b.X, b.Y, b.X + b.Width, b.Y + b.Height));
    public void Scale(double s) => AccessKit.NodeSetTransform(Handle, AccessKit.AffineScale(s));
    public void Transform(in Matrix3x2 m) =>
        AccessKit.NodeSetTransform(Handle, new AccessKit.Affine { A = m.M11, B = m.M12, C = m.M21, D = m.M22, E = m.M31, F = m.M32 });
    public void Children(ReadOnlySpan<ulong> ids)
    {
        fixed (ulong* p = ids)
        {
            AccessKit.NodeSetChildren(Handle, (nuint)ids.Length, p);
        }
    }
    public void Action(byte action) => AccessKit.NodeAddAction(Handle, action);
    public void CharacterLengths(ReadOnlySpan<byte> values) { fixed (byte* p = values) { AccessKit.NodeSetCharacterLengths(Handle, (nuint)values.Length, p); } }
    public void CharacterPositions(ReadOnlySpan<float> values) { fixed (float* p = values) { AccessKit.NodeSetCharacterPositions(Handle, (nuint)values.Length, p); } }
    public void CharacterWidths(ReadOnlySpan<float> values) { fixed (float* p = values) { AccessKit.NodeSetCharacterWidths(Handle, (nuint)values.Length, p); } }
    public void WordStarts(ReadOnlySpan<byte> values) { fixed (byte* p = values) { AccessKit.NodeSetWordStarts(Handle, (nuint)values.Length, p); } }
    public void TextDirection(byte direction) => AccessKit.NodeSetTextDirection(Handle, direction);
    public void TextSelection(ulong anchorNode, int anchorIndex, ulong focusNode, int focusIndex) =>
        AccessKit.NodeSetTextSelection(Handle, new AccessKit.TextSelection
        {
            Anchor = new AccessKit.TextPosition { Node = anchorNode, CharacterIndex = (nuint)anchorIndex },
            Focus = new AccessKit.TextPosition { Node = focusNode, CharacterIndex = (nuint)focusIndex },
        });
    public void Toggled(byte value) => AccessKit.NodeSetToggled(Handle, value);
    public void Disabled() => AccessKit.NodeSetDisabled(Handle);
    public void ReadOnly() => AccessKit.NodeSetReadOnly(Handle);
    public void Modal() => AccessKit.NodeSetModal(Handle);
    public void Required() => AccessKit.NodeSetRequired(Handle);
    public void Busy() => AccessKit.NodeSetBusy(Handle);
    public void Invalid() => AccessKit.NodeSetInvalid(Handle, AccessKit.InvalidTrue);
    public void Expanded(bool value) => AccessKit.NodeSetExpanded(Handle, value ? (byte)1 : (byte)0);
    public void Selected(bool value) => AccessKit.NodeSetSelected(Handle, value ? (byte)1 : (byte)0);
    public void Range(double value, double min, double max)
    {
        if (!double.IsNaN(value))
        {
            AccessKit.NodeSetNumericValue(Handle, value);
        }

        AccessKit.NodeSetMinNumericValue(Handle, min);
        AccessKit.NodeSetMaxNumericValue(Handle, max);
    }
    public void Level(int level) => AccessKit.NodeSetLevel(Handle, (nuint)level);
    public void Live(byte live) => AccessKit.NodeSetLive(Handle, live);
    /// <summary>The kind of popup it opens, numbered as AccessKit's has_popup (menu 0, listbox 1, tree 2, grid 3, dialog 4).</summary>
    public void HasPopup(byte kind) => AccessKit.NodeSetHasPopup(Handle, kind);
    public void AriaCurrent(byte current) => AccessKit.NodeSetAriaCurrent(Handle, current);
    public void Multiselectable() => AccessKit.NodeSetMultiselectable(Handle);
    public void ActiveDescendant(ulong id) => AccessKit.NodeSetActiveDescendant(Handle, id);
    public void Controls(ulong id) => AccessKit.NodePushControlled(Handle, id);
    public void Orientation(byte orientation) => AccessKit.NodeSetOrientation(Handle, orientation);

    /// <summary>Where the node's content is scrolled to, in the screen's pixels.</summary>
    public void Scroll(AccessScroll s, float scale)
    {
        if (s.MaxX > 0)
        {
            AccessKit.NodeSetScrollX(Handle, s.X * scale);
            AccessKit.NodeSetScrollXMin(Handle, 0);
            AccessKit.NodeSetScrollXMax(Handle, s.MaxX * scale);
        }

        if (s.MaxY > 0)
        {
            AccessKit.NodeSetScrollY(Handle, s.Y * scale);
            AccessKit.NodeSetScrollYMin(Handle, 0);
            AccessKit.NodeSetScrollYMax(Handle, s.MaxY * scale);
        }
    }
}

/// <summary>What a window's accessibility adapter needs from whatever draws in the window.</summary>
internal interface IAccessSource
{
    /// <summary>Write the tree into <paramref name="update"/>: all of it when <paramref name="full"/>, else what changed since the last write.</summary>
    void Write(AccessKitUpdate update, bool full);

    /// <summary>An assistive technology asks for <paramref name="action"/> on a node. Called on the UI thread.</summary>
    void Perform(byte action, ulong target, string? text, double? number);

    /// <summary>The names of what a node offers besides the usual actions. Called on the UI thread.</summary>
    IReadOnlyList<string> NamedActions(ulong target);

    /// <summary>An assistive technology asks for an action a node offers by name. Returns whether it does. Called on the UI thread.</summary>
    bool Perform(ulong target, string name);

    /// <summary>An assistive technology asks to select text in a field, from a character of one text run to one of another. Called on the UI thread.</summary>
    void SelectText(ulong target, ulong anchorRun, int anchorIndex, ulong focusRun, int focusIndex);

    /// <summary>
    /// What a finger finds at a place in the window, in its own pixels, if a node lies there that is drawn over ones that follow
    /// it (AccessKit takes the last in the tree for the uppermost): its id, or 0 for nothing that is read. Returns whether one does.
    /// Called on the UI thread.
    /// </summary>
    bool FindsOver(Point at, out ulong found);

    /// <summary>An assistive technology asks to leave what is open, as VoiceOver's scrub with two fingers does. Returns whether anything closed.</summary>
    bool Escape();

    /// <summary>An assistive technology asks for a command of a text field's menu. Returns whether it did anything. Called on the UI thread.</summary>
    bool Edit(ulong target, AccessEdit what);
}

/// <summary>
/// The AccessKit adapter of one platform window. Made before the window first shows (Windows requires it), it costs
/// nothing until an assistive technology connects: then it asks the window's <see cref="Source"/> for the whole tree,
/// and after that for what changed after each frame.
/// </summary>
internal sealed unsafe partial class WindowAccessibility : IDisposable
{
    /// <summary>The id of the window's root node, whatever draws in it.</summary>
    public const ulong RootId = 1;

    IntPtr _adapter;
    GCHandle _self;
    readonly int _thread = Environment.CurrentManagedThreadId;
    readonly Func<string> _title;
    readonly Func<float> _scale;
    IAccessSource? _source;
    volatile bool _active;
    bool _full, _disposed;

    WindowAccessibility(Func<string> title, Func<float> scale)
    {
        _title = title;
        _scale = scale;
    }

    /// <summary>An adapter for the window, or null where AccessKit's library isn't present or the platform has none.</summary>
    public static WindowAccessibility? TryCreate(IntPtr nsWindow, IntPtr hwnd, IntPtr uiView, Func<string> title, Func<float> scale)
    {
        if (!AccessKit.Available)
        {
            return null;
        }

        if (OperatingSystem.IsAndroid())
        {
            return AndroidShell.Current?.Access is { } android ? ForAndroid(android, title, scale) : null;
        }

        var a = new WindowAccessibility(title, scale);
        a._self = GCHandle.Alloc(a);
        var data = GCHandle.ToIntPtr(a._self);
        if (OperatingSystem.IsMacOS() && nsWindow != 0)
        {
            AddFocusForwarder(nsWindow);
            a._adapter = AccessKit.MacAdapterForWindow(nsWindow, &Activate, data, &Act, data);
        }
        else if (OperatingSystem.IsWindows() && hwnd != 0)
        {
            a._adapter = AccessKit.WinAdapterNew(hwnd, &Activate, data, &Act, data);
        }
        else if (OperatingSystem.IsIOS() && uiView != 0)
        {
            a._adapter = AccessKit.IosAdapterNew(uiView, &Activate, data, &Act, data, &Deactivate, data);
            a.Answer(uiView);
        }
        else if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
        {
            a._adapter = AccessKit.UnixAdapterNew(&Activate, data, &Act, data, &Deactivate, data);
        }

        if (a._adapter == 0)
        {
            a._self.Free();
            return null;
        }
        return a;
    }

    /// <summary>Whether an assistive technology has asked for the tree.</summary>
    public bool Active => _active;

    /// <summary>What describes the window. Setting it sends the whole tree, if an assistive technology is listening.</summary>
    public IAccessSource? Source
    {
        get => _source;
        set
        {
            _source = value;
            if (_active) { _full = true; Update(); }
        }
    }

    /// <summary>Send what changed, if an assistive technology is listening. Call on the window's thread, after a frame.</summary>
    public void Update()
    {
        if (!_active || _disposed)
        {
            return;
        }

        if (_android is { } android)
        {
            Send(android);
            return;
        }

        var data = GCHandle.ToIntPtr(_self);
        if (OperatingSystem.IsMacOS())
        {
            Raise(AccessKit.MacUpdateIfActive(_adapter, &Factory, data));
        }
        else if (OperatingSystem.IsWindows())
        {
            RaiseWin(AccessKit.WinUpdateIfActive(_adapter, &Factory, data));
        }
        else if (OperatingSystem.IsIOS())
        {
            RaisePhone(AccessKit.IosUpdateIfActive(_adapter, &Factory, data));
        }
        else
        {
            AccessKit.UnixUpdateIfActive(_adapter, &Factory, data);
        }
    }

    /// <summary>The window gained or lost keyboard focus (Windows, iOS and Android track this themselves).</summary>
    public void FocusChanged(bool focused)
    {
        if (_disposed || _android is not null)
        {
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            Raise(AccessKit.MacUpdateFocusState(_adapter, focused ? (byte)1 : (byte)0));
        }
        else if (!OperatingSystem.IsWindows() && !OperatingSystem.IsIOS())
        {
            AccessKit.UnixUpdateFocusState(_adapter, focused ? (byte)1 : (byte)0);
        }
    }

    /// <summary>Where the window is on screen, with and without its frame: AT-SPI can't ask the window (X11 only).</summary>
    public void WindowBounds(Bounds outer, Bounds inner)
    {
        if (_disposed || _android is not null || OperatingSystem.IsMacOS() || OperatingSystem.IsWindows() || OperatingSystem.IsIOS())
        {
            return;
        }

        AccessKit.UnixSetRootWindowBounds(_adapter, new AccessKit.Rect(outer.X, outer.Y, outer.X + outer.Width, outer.Y + outer.Height),
            new AccessKit.Rect(inner.X, inner.Y, inner.X + inner.Width, inner.Y + inner.Height));
    }

    static void Raise(IntPtr events)
    {
        if (events != 0)
        {
            AccessKit.MacRaise(events);
        }
    }
    static void RaiseWin(IntPtr events)
    {
        if (events != 0)
        {
            AccessKit.WinRaise(events);
        }
    }

    /// <summary>The tree as it stands: the source's, or the bare window until something draws in it.</summary>
    IntPtr Build(bool full, AccessNews? news = null)
    {
        news?.Scale = _scale();
        if (_source == null)
        {
            var u = AccessKitUpdate.Create(1, RootId);
            if (full)
            {
                u.SetRoot(RootId);
            }

            var root = u.Node(AccessKit.RoleWindow);
            root.Label(_title());
            root.Scale(_scale());
            u.Push(RootId, root);
            news?.Nodes.Add(new AccessFacts(RootId, AccessKit.RoleWindow));
            return u.Handle;
        }
        var update = AccessKitUpdate.Create(0, RootId, news);
        if (full)
        {
            update.SetRoot(RootId);
        }

        _source.Write(update, full);
        return update.Handle;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Activate(IntPtr data)
    {
        try
        {
            if (GCHandle.FromIntPtr(data).Target is not WindowAccessibility a || a._disposed)
            {
                return 0;
            }

            if (Environment.CurrentManagedThreadId == a._thread)
            {
                a._active = true;
                return a.Build(full: true);
            }
            Platform.Post(() => { if (a._disposed) { return; } a._active = true; a._full = true; a.Update(); });
            return 0;
        }
        catch (Exception e) { Report(e); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Factory(IntPtr data)
    {
        try
        {
            var a = (WindowAccessibility)GCHandle.FromIntPtr(data).Target!;
            bool full = a._full;
            a._full = false;
            return a.Build(full);
        }
        catch (Exception e)
        {
            Report(e);
            return AccessKitUpdate.Create(0, RootId).Handle;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Act(IntPtr request, IntPtr data)
    {
        try
        {
            var (action, target, text, number) = AccessKit.ReadRequest(request);
            var selection = action == AccessKit.ActionSetTextSelection ? AccessKit.ReadSelection(request) : default;
            AccessKit.ActionRequestFree(request);
            if (GCHandle.FromIntPtr(data).Target is not WindowAccessibility a)
            {
                return;
            }

            if (action == AccessKit.ActionSetTextSelection)
            {
                Platform.Post(() =>
                {
                    if (!a._disposed)
                    {
                        a._source?.SelectText(target, selection.Anchor.Node, (int)selection.Anchor.CharacterIndex, selection.Focus.Node, (int)selection.Focus.CharacterIndex);
                    }
                });
                return;
            }

            Platform.Post(() => { if (!a._disposed) { a._source?.Perform(action, target, text, number); } });
        }
        catch (Exception e) { Report(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Deactivate(IntPtr data)
    {
        try
        {
            if (GCHandle.FromIntPtr(data).Target is WindowAccessibility a)
            {
                a._active = false;
            }
        }
        catch (Exception e) { Report(e); }
    }

    internal static void Report(Exception e) => Diagnostics.Report(DiagnosticOrigin.Accessibility, "The accessibility adapter failed: " + e.Message, e);

    static string? s_forwarded;
    static void AddFocusForwarder(IntPtr nsWindow)
    {
        var name = ObjC.ClassName(nsWindow);
        if (name == null || name == s_forwarded)
        {
            return;
        }

        var utf8 = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* n = utf8)
        {
            AccessKit.MacAddFocusForwarder(n);
        }

        s_forwarded = name;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _active = false;
        if (_android is { } android)
        {
            android.Detach(this);
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            AccessKit.MacAdapterFree(_adapter);
        }
        else if (OperatingSystem.IsWindows())
        {
            AccessKit.WinAdapterFree(_adapter);
        }
        else if (OperatingSystem.IsIOS())
        {
            DisposePhone();
        }
        else
        {
            AccessKit.UnixAdapterFree(_adapter);
        }

        _adapter = 0;
        _self.Free();
    }
}

/// <summary>The Objective-C runtime, for what the macOS adapter and its self-check need.</summary>
internal static unsafe partial class ObjC
{
    const string Lib = "/usr/lib/libobjc.A.dylib";
    [LibraryImport(Lib, EntryPoint = "object_getClassName")] private static partial byte* object_getClassName(IntPtr obj);
    [LibraryImport(Lib, EntryPoint = "sel_registerName")] public static partial IntPtr Selector(byte* name);
    [LibraryImport(Lib, EntryPoint = "objc_msgSend")] public static partial IntPtr Send(IntPtr receiver, IntPtr selector);
    [LibraryImport(Lib, EntryPoint = "objc_msgSend")] public static partial IntPtr Send(IntPtr receiver, IntPtr selector, nuint arg);
    [LibraryImport(Lib, EntryPoint = "objc_msgSend")] public static partial IntPtr Send(IntPtr receiver, IntPtr selector, NSRange arg);
    [LibraryImport(Lib, EntryPoint = "objc_msgSend")] public static partial NSRange SendRange(IntPtr receiver, IntPtr selector);

    /// <summary>A method that answers with a rectangle. An Intel Mac returns one through another function, so this is for Apple silicon.</summary>
    [LibraryImport(Lib, EntryPoint = "objc_msgSend")] public static partial AppleView.Rect SendRect(IntPtr receiver, IntPtr selector, NSRange arg);

    [StructLayout(LayoutKind.Sequential)]
    public struct NSRange { public nuint Location, Length; }

    /// <summary>An autoreleased NSString holding <paramref name="s"/>.</summary>
    public static IntPtr NSString(string s)
    {
        fixed (byte* p = Utf8(s, stackalloc byte[NameBytes]))
        {
            return SendUtf8(Class("NSString"), Selector("stringWithUTF8String:"), p);
        }
    }
    [LibraryImport(Lib, EntryPoint = "objc_autoreleasePoolPush")] public static partial IntPtr PoolPush();
    [LibraryImport(Lib, EntryPoint = "objc_autoreleasePoolPop")] public static partial void PoolPop(IntPtr pool);

    public static string? ClassName(IntPtr obj) => obj == 0 ? null : Marshal.PtrToStringUTF8((IntPtr)object_getClassName(obj));

    public static IntPtr Selector(string name)
    {
        fixed (byte* n = Utf8(name, stackalloc byte[NameBytes]))
        {
            return Selector(n);
        }
    }

    public static IntPtr Send(IntPtr receiver, string selector) => Send(receiver, Selector(selector));

    /// <summary>An NSString's characters, or null for nil.</summary>
    public static string? String(IntPtr nsString) =>
        nsString == 0 ? null : Marshal.PtrToStringUTF8(Send(nsString, Selector("UTF8String")));
}

/// <summary>The window as the OS's accessibility API presents it to a screen reader (macOS), for checking the adapter.</summary>
internal static class NativeAccessibility
{
    /// <summary>One line per element, indented by depth: role, title, label and value.</summary>
    public static string Describe(IntPtr nsWindow, int maxElements)
    {
        var sb = new StringBuilder();
        int count = 0;
        var pool = ObjC.PoolPush();
        try { Walk(ObjC.Send(nsWindow, "contentView"), 0); }
        finally { ObjC.PoolPop(pool); }
        return sb.ToString();

        void Walk(IntPtr element, int depth)
        {
            if (count++ >= maxElements)
            {
                return;
            }

            sb.Append(' ', depth * 2).Append(ObjC.String(ObjC.Send(element, "accessibilityRole")) ?? "?");
            if (ObjC.String(ObjC.Send(element, "accessibilityTitle")) is { Length: > 0 } title)
            {
                sb.Append(" title=\"").Append(title).Append('"');
            }

            if (ObjC.String(ObjC.Send(element, "accessibilityLabel")) is { Length: > 0 } label)
            {
                sb.Append(" label=\"").Append(label).Append('"');
            }

            var value = ObjC.Send(element, "accessibilityValue");
            if (value != 0 && ObjC.String(ObjC.Send(value, "description")) is { Length: > 0 } v)
            {
                sb.Append(" value=\"").Append(v).Append('"');
            }

            sb.Append('\n');
            var children = ObjC.Send(element, "accessibilityChildren");
            if (children == 0)
            {
                return;
            }

            nuint n = (nuint)ObjC.Send(children, "count");
            for (nuint i = 0; i < n; i++)
            {
                Walk(ObjC.Send(children, ObjC.Selector("objectAtIndex:"), i), depth + 1);
            }
        }
    }

    /// <summary>The first text field, or text area: its value, the selected range, the text in that range and the size of its outline, as VoiceOver reads them. Null if there is none.</summary>
    public static string? FieldText(IntPtr nsWindow, bool multiline)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var field = FindField(ObjC.Send(nsWindow, "contentView"), multiline ? "AXTextArea" : "AXTextField");
            if (field == 0)
            {
                return null;
            }

            var value = ObjC.String(ObjC.Send(field, "accessibilityValue")) ?? "";
            var range = ObjC.SendRange(field, ObjC.Selector("accessibilitySelectedTextRange"));
            var selected = ObjC.String(ObjC.Send(field, ObjC.Selector("accessibilityStringForRange:"), range)) ?? "";
            nuint count = (nuint)ObjC.Send(field, "accessibilityNumberOfCharacters");
            var outline = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? ObjC.SendRect(field, ObjC.Selector("accessibilityFrameForRange:"), range) : default;
            return string.Create(CultureInfo.InvariantCulture,
                $"value=\"{value}\" characters={count} selected=({range.Location},{range.Length}) \"{selected}\" outline=({outline.Width:0},{outline.Height:0})");
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Set the first text field's value (unless null), then select a range of it, as VoiceOver does. False if there is no field.</summary>
    public static bool EditField(IntPtr nsWindow, bool multiline, string? value, int start, int length)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var field = FindField(ObjC.Send(nsWindow, "contentView"), multiline ? "AXTextArea" : "AXTextField");
            if (field == 0)
            {
                return false;
            }

            if (value != null)
            {
                ObjC.Send(field, ObjC.Selector("setAccessibilityValue:"), ObjC.NSString(value));
            }
            else
            {
                ObjC.Send(field, ObjC.Selector("setAccessibilitySelectedTextRange:"), new ObjC.NSRange { Location = (nuint)start, Length = (nuint)length });
            }

            return true;
        }
        finally { ObjC.PoolPop(pool); }
    }

    static IntPtr FindField(IntPtr element, string role)
    {
        if (ObjC.String(ObjC.Send(element, "accessibilityRole")) == role)
        {
            return element;
        }

        var children = ObjC.Send(element, "accessibilityChildren");
        if (children == 0)
        {
            return 0;
        }

        nuint n = (nuint)ObjC.Send(children, "count");
        for (nuint i = 0; i < n; i++)
        {
            if (FindField(ObjC.Send(children, ObjC.Selector("objectAtIndex:"), i), role) is var f && f != 0)
            {
                return f;
            }
        }

        return 0;
    }

    /// <summary>Press the first element titled or labelled <paramref name="name"/>, as VoiceOver does. False if none would.</summary>
    public static bool Press(IntPtr nsWindow, string name)
    {
        var pool = ObjC.PoolPush();
        try { return Find(ObjC.Send(nsWindow, "contentView")) is var e && e != 0 && (byte)ObjC.Send(e, "accessibilityPerformPress") != 0; }
        finally { ObjC.PoolPop(pool); }

        IntPtr Find(IntPtr element)
        {
            if (ObjC.String(ObjC.Send(element, "accessibilityTitle")) == name || ObjC.String(ObjC.Send(element, "accessibilityLabel")) == name)
            {
                return element;
            }

            var children = ObjC.Send(element, "accessibilityChildren");
            if (children == 0)
            {
                return 0;
            }

            nuint n = (nuint)ObjC.Send(children, "count");
            for (nuint i = 0; i < n; i++)
            {
                if (Find(ObjC.Send(children, ObjC.Selector("objectAtIndex:"), i)) is var f && f != 0)
                {
                    return f;
                }
            }

            return 0;
        }
    }
}
