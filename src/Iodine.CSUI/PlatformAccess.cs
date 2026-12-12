using System.Globalization;

namespace Iodine.CSUI;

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
        if (_platformAccess is { } access && access.Source == _accessBridge)
        {
            access.Source = null;
        }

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
        var update = Iodine.CSUI.AccessKitUpdate.Create(0, WindowAccessibility.RootId);
        try
        {
            if (full)
            {
                update.SetRoot(WindowAccessibility.RootId);
            }

            ((IAccessSource)_accessBridge).Write(update, full);
            return update.Debug();
        }
        finally { update.Free(); }
    }

    /// <summary>Write an update as the adapter would be sent, then drop it: for the benchmark.</summary>
    internal void AccessKitWriteOnly(bool full)
    {
        _accessBridge ??= new AccessBridge(this);
        var update = Iodine.CSUI.AccessKitUpdate.Create(0, WindowAccessibility.RootId);
        if (full)
        {
            update.SetRoot(WindowAccessibility.RootId);
        }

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

        int _sent = -1;              // the kept tree's update the adapter has; -1 before the whole tree went
        float _sentScale;
        Size _sentSize;
        string? _announcement;
        LiveRegion _announcementPriority;
        bool _announcementChanged;
        ulong[] _ids = new ulong[16];

        /// <summary>Send the whole tree with the next update: the window's tree was made again.</summary>
        public void SendAll() => _sent = -1;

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
            // The kept tree, brought up to date if a frame or a setter may have changed it; every record it changed
            // since the adapter's copy is stamped later than that copy.
            var tree = window.UpdateAccess(full);
            float scale = window._host.ScaleFactor;
            var size = window._host.LogicalSize;
            if (full)
            {
                _sent = -1;
            }

            bool rootChanged = _sent < 0 || scale != _sentScale || size != _sentSize || _announcementChanged;
            if (tree.LastChange > _sent || rootChanged)
            {
                Push(update, tree, tree.RootRecord, scale, size, rootChanged);
            }

            if (_announcement != null && (full || _announcementChanged))
            {
                var a = update.Node(AccessKit.RoleLabel);
                a.Value(_announcement);
                a.Live((byte)_announcementPriority);
                update.Push(AnnouncementId, a);
            }
            update.Focus(tree.FocusRecord >= 0 ? Id(tree.Records[tree.FocusRecord].Node) : WindowAccessibility.RootId);
            _sent = tree.Pass;
            _sentScale = scale;
            _sentSize = size;
            _announcementChanged = false;
        }

        /// <summary>Push the records below and at <paramref name="rec"/> that changed since the adapter's copy.</summary>
        void Push(AccessKitUpdate update, AccessRecords tree, int rec, float scale, Size size, bool rootChanged)
        {
            ref readonly var r = ref tree.Records[rec];
            bool root = rec == tree.RootRecord;
            if (r.Changed > _sent || (root && rootChanged))
            {
                update.Push(Id(r.Node), Describe(update, tree, rec, root, scale, size));
            }

            for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
            {
                Push(update, tree, tree.KidRecord(k), scale, size, rootChanged);
            }
        }

        void IAccessSource.Perform(byte action, ulong target, string? text, double? number)
        {
            Node node;
            if (target == WindowAccessibility.RootId)
            {
                node = window._root;
            }
            else if (target >> 63 == 1)
            {
                node = new Node(window._store, (int)(uint)target, (int)(uint)(target >> 32) & int.MaxValue);
            }
            else
            {
                return;
            }

            if (!node.IsAlive)
            {
                return;
            }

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
            if (a == null)
            {
                return;
            }

            window.DoAccessAction(node, a.Value, text ?? number?.ToString(CultureInfo.InvariantCulture));
            // What it did shows in the next frame, and is sent then; focus may move without anything to draw.
            window._accessDirty = true;
            window._windowHost?.RequestFrame();
        }

        ulong Id(Node n) => AccessKitId(n, window._root);

        AccessKitNode Describe(AccessKitUpdate update, AccessRecords tree, int rec, bool root, float scale, Size size)
        {
            ref readonly var n = ref tree.Records[rec];
            // A combo box the user types into is an editable one: a screen reader reads its text as it would a field's.
            var node = update.Node(n.Role == Role.ComboBox && (window._store.Ui[n.Node.Id].Flags & UiFlags.Editor) != 0
                ? AccessKit.RoleEditableComboBox : RoleOf(n.Role));
            // AccessKit reads a label node's text from its value, and every other node's name from its label.
            if (n.Role == Role.Label)
            {
                if (n.Name.Length > 0)
                {
                    node.Value(n.Name);
                }
            }
            else if (n.Name.Length > 0)
            {
                node.Label(n.Name);
            }

            if (n.Value != null && n.Role != Role.Label)
            {
                node.Value(n.Value);
            }

            if (n.Description != null)
            {
                node.Description(n.Description);
            }

            if (n.Placeholder != null)
            {
                node.Placeholder(n.Placeholder);
            }

            if (root)
            {
                // Bounds and children are in logical px; the root's scale takes them to the physical px AccessKit uses.
                node.Scale(scale);
                node.Bounds(new Bounds(0, 0, size.Width, size.Height));
                if (n.Name.Length == 0 && window._host is PlatformWindow platform)
                {
                    node.Label(platform.Title);
                }
            }
            else
            {
                node.Bounds(n.Bounds);
            }

            int count = n.KidCount + (root && _announcement != null ? 1 : 0);
            if (_ids.Length < count)
            {
                _ids = new ulong[Math.Max(count, _ids.Length * 2)];
            }

            for (int i = 0; i < n.KidCount; i++)
            {
                _ids[i] = Id(tree.Kids[n.Kids + i]);
            }

            if (count > n.KidCount)
            {
                _ids[count - 1] = AnnouncementId;
            }

            if (count > 0)
            {
                node.Children(_ids.AsSpan(0, count));
            }

            var s = n.States;
            if ((s & AccessStates.Disabled) != 0)
            {
                node.Disabled();
            }

            if ((s & AccessStates.ReadOnly) != 0)
            {
                node.ReadOnly();
            }

            if ((s & AccessStates.Required) != 0)
            {
                node.Required();
            }

            if ((s & AccessStates.Busy) != 0)
            {
                node.Busy();
            }

            if ((s & AccessStates.Invalid) != 0)
            {
                node.Invalid();
            }

            if ((s & AccessStates.Mixed) != 0)
            {
                node.Toggled(AccessKit.ToggledMixed);
            }
            else if ((s & AccessStates.Checked) != 0)
            {
                node.Toggled(AccessKit.ToggledTrue);
            }
            else if (n.Role is Role.CheckBox or Role.Switch or Role.RadioButton or Role.MenuItemCheckBox or Role.MenuItemRadio)
            {
                node.Toggled(AccessKit.ToggledFalse);
            }

            if ((s & AccessStates.Expanded) != 0)
            {
                node.Expanded(true);
            }
            else if ((s & AccessStates.Collapsed) != 0)
            {
                node.Expanded(false);
            }

            if ((s & AccessStates.Selected) != 0)
            {
                node.Selected(true);
            }

            if (n.Level > 0)
            {
                node.Level(n.Level);
            }

            if (n.Popup != AccessPopup.None)
            {
                node.HasPopup((byte)(n.Popup - 1));
            }

            if (n.Current)
            {
                node.AriaCurrent(AccessKit.AriaCurrentPage);
            }

            if (n.Multiselectable)
            {
                node.Multiselectable();
            }

            if (tree.ActiveOf(rec) is { IsAlive: true } active && tree.Holds(active))
            {
                node.ActiveDescendant(Id(active));
            }

            if (n.Range is { } r)
            {
                node.Range(r.Value, r.Min, r.Max);
            }

            if (n.Live != LiveRegion.Off)
            {
                node.Live((byte)n.Live);
            }

            if ((s & AccessStates.Horizontal) != 0)
            {
                node.Orientation(AccessKit.OrientationHorizontal);
            }
            else if ((s & AccessStates.Vertical) != 0)
            {
                node.Orientation(AccessKit.OrientationVertical);
            }

            if ((s & AccessStates.Modal) != 0)
            {
                node.Modal();
            }

            if (!root && (s & AccessStates.Disabled) == 0)
            {
                Actions(node, n.Node.Id, n.Role, s);
            }

            return node;
        }

        /// <summary>What a screen reader may ask of the node: what <see cref="DoAccessAction"/> would do something for.</summary>
        void Actions(AccessKitNode node, int id, Role role, AccessStates states)
        {
            var store = window._store;
            var handlers = store.AccessOf(id)?.Handlers;
            bool Has(AccessAction a)
            {
                if (handlers != null)
                {
                    foreach (var (action, _) in handlers)
                    {
                        if (action == a)
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
            if ((states & AccessStates.Focusable) != 0)
            {
                node.Action(AccessKit.ActionFocus);
            }

            if (store.Clicks[id] != null || Has(AccessAction.Click)
                || role is Role.Button or Role.Link or Role.CheckBox or Role.Switch or Role.RadioButton or Role.MenuItem or Role.Tab
                    or Role.MenuItemCheckBox or Role.MenuItemRadio or Role.ComboBox or Role.Option)
            {
                node.Action(AccessKit.ActionClick);
            }

            if (((role is Role.TextField or Role.TextArea or Role.SearchBox) && (states & AccessStates.ReadOnly) == 0) || Has(AccessAction.SetValue))
            {
                node.Action(AccessKit.ActionSetValue);
            }

            if (Has(AccessAction.Increment))
            {
                node.Action(AccessKit.ActionIncrement);
            }

            if (Has(AccessAction.Decrement))
            {
                node.Action(AccessKit.ActionDecrement);
            }

            if (Has(AccessAction.Expand))
            {
                node.Action(AccessKit.ActionExpand);
            }

            if (Has(AccessAction.Collapse))
            {
                node.Action(AccessKit.ActionCollapse);
            }

            node.Action(AccessKit.ActionScrollIntoView);
        }

        static byte RoleOf(Role role) => role switch
        {
            Role.Generic => AccessKit.RoleGenericContainer,
            Role.Window => AccessKit.RoleWindow,
            Role.Group => AccessKit.RoleGroup,
            Role.Region => AccessKit.RoleRegion,
            Role.Dialog => AccessKit.RoleDialog,
            Role.AlertDialog => AccessKit.RoleAlertDialog,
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
            Role.SearchBox => AccessKit.RoleSearchInput,
            Role.Tree => AccessKit.RoleTree,
            Role.TreeItem => AccessKit.RoleTreeItem,
            Role.Grid => AccessKit.RoleGrid,
            Role.RowHeader => AccessKit.RoleRowHeader,
            Role.Form => AccessKit.RoleForm,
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
            Role.Meter => AccessKit.RoleMeter,
            Role.RadioGroup => AccessKit.RoleRadioGroup,
            Role.SpinButton => AccessKit.RoleSpinButton,
            Role.MenuBar => AccessKit.RoleMenuBar,
            Role.MenuItemCheckBox => AccessKit.RoleMenuItemCheckBox,
            Role.MenuItemRadio => AccessKit.RoleMenuItemRadio,
            Role.Navigation => AccessKit.RoleNavigation,
            Role.ComboBox => AccessKit.RoleComboBox,
            Role.ListBox => AccessKit.RoleListBox,
            Role.Option => AccessKit.RoleListBoxOption,
            _ => AccessKit.RoleUnknown,
        };
    }
}
