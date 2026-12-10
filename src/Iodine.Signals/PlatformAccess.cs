using System.Globalization;

namespace Iodine.Signals;

/// <summary>
/// The accessibility tree, handed to the OS. A window on the platform has an AccessKit adapter (made by
/// <see cref="PlatformWindow"/>); this window describes itself to it. Nothing happens until an assistive technology
/// connects. Then the whole tree goes across once, and after each frame only the nodes that changed, with the focus.
/// Requests from the screen reader come back as <see cref="AccessAction"/>s, on the UI thread.
/// </summary>
public sealed partial class SignalWindow
{
    WindowAccessibility? _platformAccess;
    AccessBridge? _accessBridge;
    bool _accessDirty;

    /// <summary>Whether a screen reader or other assistive technology is reading this window.</summary>
    public bool AccessibilityActive => _platformAccess?.Active ?? false;

    void AttachAccessibility(WindowAccessibility access)
    {
        _accessBridge = new AccessBridge(this);
        _platformAccess = access;
        access.Source = _accessBridge;
    }

    void DetachAccessibility()
    {
        if (_platformAccess is { } access && access.Source == _accessBridge) access.Source = null;
        _platformAccess = null;
        _accessBridge = null;
    }

    void UpdatePlatformAccess()
    {
        _accessDirty = false;
        _platformAccess!.Update();
    }

    /// <summary>The update the adapter would be sent, as AccessKit prints it: for tests, which have no adapter.</summary>
    internal string AccessKitUpdate(bool full)
    {
        _accessBridge ??= new AccessBridge(this);
        var update = Iodine.AccessKitUpdate.Create(0, WindowAccessibility.RootId);
        try
        {
            if (full) update.SetRoot(WindowAccessibility.RootId);
            ((IAccessSource)_accessBridge).Write(update, full);
            return update.Debug();
        }
        finally { update.Free(); }
    }

    /// <summary>Write an update as the adapter would be sent, then drop it: for the benchmark.</summary>
    internal void AccessKitWriteOnly(bool full)
    {
        _accessBridge ??= new AccessBridge(this);
        var update = Iodine.AccessKitUpdate.Create(0, WindowAccessibility.RootId);
        if (full) update.SetRoot(WindowAccessibility.RootId);
        ((IAccessSource)_accessBridge).Write(update, full);
        update.Free();
    }

    /// <summary>Act on a request as if the adapter had passed it on: for tests.</summary>
    internal void AccessKitRequest(byte action, ulong target, string? text = null, double? number = null)
    {
        _accessBridge ??= new AccessBridge(this);
        ((IAccessSource)_accessBridge).Perform(action, target, text, number);
    }

    /// <summary>The id AccessKit knows a node by: the window's root is 1, other nodes their handle (slot and generation).</summary>
    internal static ulong AccessKitId(Node node, Node root) =>
        node == root ? WindowAccessibility.RootId : 1UL << 63 | (ulong)(uint)node.Gen << 32 | (uint)node.Id;

    sealed class AccessBridge(SignalWindow window) : IAccessSource
    {
        const ulong AnnouncementId = 2;

        AccessTree? _sent;           // what the adapter has
        float _sentScale;
        Size _sentSize;
        string? _announcement;
        LiveRegion _announcementPriority;
        bool _announcementChanged;
        ulong[] _ids = new ulong[16];

        public void Announce(string message, LiveRegion priority)
        {
            // A live node of its own under the window: AccessKit announces a live node's text when it changes.
            _announcement = message;
            _announcementPriority = priority == LiveRegion.Off ? LiveRegion.Polite : priority;
            _announcementChanged = true;
            window._accessDirty = true;
            window._windowHost?.RequestFrame();
        }

        void IAccessSource.Write(AccessKitUpdate update, bool full)
        {
            var tree = window.Accessibility();
            float scale = window._host.ScaleFactor;
            var size = window._host.LogicalSize;
            if (full) _sent = null;
            bool rootChanged = _sent == null || scale != _sentScale || size != _sentSize || _announcementChanged;
            foreach (var n in tree.All)
            {
                var was = _sent?.Find(n.Node);
                if (was != null && Same(was, n) && !(n == tree.Root && rootChanged)) continue;
                update.Push(Id(n), Describe(update, n, tree, scale, size));
            }
            if (_announcement != null && (full || _announcementChanged))
            {
                var a = update.Node(AccessKit.RoleLabel);
                a.Value(_announcement);
                a.Live((byte)_announcementPriority);
                update.Push(AnnouncementId, a);
            }
            update.Focus(tree.Focus is { } f ? Id(f) : WindowAccessibility.RootId);
            _sent = tree;
            _sentScale = scale;
            _sentSize = size;
            _announcementChanged = false;
        }

        void IAccessSource.Perform(byte action, ulong target, string? text, double? number)
        {
            Node node;
            if (target == WindowAccessibility.RootId) node = window._root;
            else if (target >> 63 == 1) node = new Node(window._store, (int)(uint)target, (int)(uint)(target >> 32) & int.MaxValue);
            else return;
            if (!node.IsAlive) return;
            AccessAction? a = action switch
            {
                AccessKit.ActionClick => AccessAction.Click,
                AccessKit.ActionFocus => AccessAction.Focus,
                AccessKit.ActionScrollIntoView => AccessAction.ScrollIntoView,
                AccessKit.ActionSetValue => AccessAction.SetValue,
                AccessKit.ActionIncrement => AccessAction.Increment,
                AccessKit.ActionDecrement => AccessAction.Decrement,
                AccessKit.ActionExpand => AccessAction.Expand,
                AccessKit.ActionCollapse => AccessAction.Collapse,
                _ => null,
            };
            if (a == null) return;
            window.DoAccessAction(node, a.Value, text ?? number?.ToString(CultureInfo.InvariantCulture));
            // What it did shows in the next frame, and is sent then; focus may move without anything to draw.
            window._accessDirty = true;
            window._windowHost?.RequestFrame();
        }

        ulong Id(AccessNode n) => AccessKitId(n.Node, window._root);

        /// <summary>Whether the adapter's copy of a node is still right. Focus isn't a node property for AccessKit.</summary>
        static bool Same(AccessNode a, AccessNode b)
        {
            if (a.Role != b.Role || a.Name != b.Name || a.Value != b.Value || a.Description != b.Description || a.Placeholder != b.Placeholder
                || ((a.States ^ b.States) & ~AccessStates.Focused) != 0 || a.Level != b.Level || a.Range != b.Range || a.Live != b.Live || a.Bounds != b.Bounds
                || a.Children.Count != b.Children.Count) return false;
            for (int i = 0; i < a.Children.Count; i++)
                if (a.Children[i].Node != b.Children[i].Node) return false;
            return true;
        }

        AccessKitNode Describe(AccessKitUpdate update, AccessNode n, AccessTree tree, float scale, Size size)
        {
            bool root = n == tree.Root;
            var node = update.Node(RoleOf(n.Role));
            // AccessKit reads a label node's text from its value, and every other node's name from its label.
            if (n.Role == Role.Label) { if (n.Name.Length > 0) node.Value(n.Name); }
            else if (n.Name.Length > 0) node.Label(n.Name);
            if (n.Value != null && n.Role != Role.Label) node.Value(n.Value);
            if (n.Description != null) node.Description(n.Description);
            if (n.Placeholder != null) node.Placeholder(n.Placeholder);
            if (root)
            {
                // Bounds and children are in logical px; the root's scale takes them to the physical px AccessKit uses.
                node.Scale(scale);
                node.Bounds(new Bounds(0, 0, size.Width, size.Height));
                if (n.Name.Length == 0 && window._host is PlatformWindow platform) node.Label(platform.Title);
            }
            else node.Bounds(n.Bounds);

            int count = n.Children.Count + (root && _announcement != null ? 1 : 0);
            if (_ids.Length < count) _ids = new ulong[Math.Max(count, _ids.Length * 2)];
            for (int i = 0; i < n.Children.Count; i++) _ids[i] = Id(n.Children[i]);
            if (count > n.Children.Count) _ids[count - 1] = AnnouncementId;
            if (count > 0) node.Children(_ids.AsSpan(0, count));

            var s = n.States;
            if ((s & AccessStates.Disabled) != 0) node.Disabled();
            if ((s & AccessStates.ReadOnly) != 0) node.ReadOnly();
            if ((s & AccessStates.Required) != 0) node.Required();
            if ((s & AccessStates.Busy) != 0) node.Busy();
            if ((s & AccessStates.Invalid) != 0) node.Invalid();
            if ((s & AccessStates.Mixed) != 0) node.Toggled(AccessKit.ToggledMixed);
            else if ((s & AccessStates.Checked) != 0) node.Toggled(AccessKit.ToggledTrue);
            else if (n.Role is Role.CheckBox or Role.Switch or Role.RadioButton) node.Toggled(AccessKit.ToggledFalse);
            if ((s & AccessStates.Expanded) != 0) node.Expanded(true);
            else if ((s & AccessStates.Collapsed) != 0) node.Expanded(false);
            if ((s & AccessStates.Selected) != 0) node.Selected(true);
            if (n.Level > 0) node.Level(n.Level);
            if (n.Range is { } r) node.Range(r.Value, r.Min, r.Max);
            if (n.Live != LiveRegion.Off) node.Live((byte)n.Live);

            if (!root && (s & AccessStates.Disabled) == 0) Actions(node, n);
            return node;
        }

        /// <summary>What a screen reader may ask of the node: what <see cref="DoAccessAction"/> would do something for.</summary>
        void Actions(AccessKitNode node, AccessNode n)
        {
            var store = window._store;
            int id = n.Node.Id;
            var handlers = store.AccessOf(id)?.Handlers;
            bool Has(AccessAction a)
            {
                if (handlers != null) foreach (var (action, _) in handlers) if (action == a) return true;
                return false;
            }
            if ((n.States & AccessStates.Focusable) != 0) node.Action(AccessKit.ActionFocus);
            if (store.Clicks[id] != null || Has(AccessAction.Click)
                || n.Role is Role.Button or Role.Link or Role.CheckBox or Role.Switch or Role.RadioButton or Role.MenuItem or Role.Tab)
                node.Action(AccessKit.ActionClick);
            if (((n.Role is Role.TextField or Role.TextArea) && (n.States & AccessStates.ReadOnly) == 0) || Has(AccessAction.SetValue))
                node.Action(AccessKit.ActionSetValue);
            if (Has(AccessAction.Increment)) node.Action(AccessKit.ActionIncrement);
            if (Has(AccessAction.Decrement)) node.Action(AccessKit.ActionDecrement);
            if (Has(AccessAction.Expand)) node.Action(AccessKit.ActionExpand);
            if (Has(AccessAction.Collapse)) node.Action(AccessKit.ActionCollapse);
            node.Action(AccessKit.ActionScrollIntoView);
        }

        static byte RoleOf(Role role) => role switch
        {
            Role.Generic => AccessKit.RoleGenericContainer,
            Role.Window => AccessKit.RoleWindow,
            Role.Group => AccessKit.RoleGroup,
            Role.Region => AccessKit.RoleRegion,
            Role.Dialog => AccessKit.RoleDialog,
            Role.Alert => AccessKit.RoleAlert,
            Role.Status => AccessKit.RoleStatus,
            Role.Toolbar => AccessKit.RoleToolbar,
            Role.Separator => AccessKit.RoleSplitter,
            Role.Tooltip => AccessKit.RoleTooltip,
            Role.Button => AccessKit.RoleButton,
            Role.Link => AccessKit.RoleLink,
            Role.CheckBox => AccessKit.RoleCheckBox,
            Role.Switch => AccessKit.RoleSwitch,
            Role.RadioButton => AccessKit.RoleRadioButton,
            Role.MenuItem => AccessKit.RoleMenuItem,
            Role.Tab => AccessKit.RoleTab,
            Role.Label => AccessKit.RoleLabel,
            Role.Heading => AccessKit.RoleHeading,
            Role.Image => AccessKit.RoleImage,
            Role.TextField => AccessKit.RoleTextInput,
            Role.TextArea => AccessKit.RoleMultilineTextInput,
            Role.Slider => AccessKit.RoleSlider,
            Role.ProgressBar => AccessKit.RoleProgressIndicator,
            Role.List => AccessKit.RoleList,
            Role.ListItem => AccessKit.RoleListItem,
            Role.Menu => AccessKit.RoleMenu,
            Role.TabList => AccessKit.RoleTabList,
            Role.TabPanel => AccessKit.RoleTabPanel,
            Role.ScrollView => AccessKit.RoleScrollView,
            Role.Table => AccessKit.RoleTable,
            Role.Row => AccessKit.RoleRow,
            Role.Cell => AccessKit.RoleCell,
            Role.ColumnHeader => AccessKit.RoleColumnHeader,
            _ => AccessKit.RoleUnknown,
        };
    }
}
