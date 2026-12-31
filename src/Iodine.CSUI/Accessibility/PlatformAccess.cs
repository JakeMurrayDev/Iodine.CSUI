using System.Globalization;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    WindowAccessibility? _platformAccess;
    AccessBridge? _accessBridge;
    bool _accessDirty, _accessScrolled, _accessHeld;

    /// <summary>
    /// Gets a value indicating whether a screen reader or other assistive technology is reading this window.
    /// </summary>
    /// <value><see langword="true"/> if an assistive technology is connected; otherwise,
    /// <see langword="false"/>.</value>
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

    /// <summary>Whether the host's title has changed since the adapter was last sent the window's name.</summary>
    internal bool AccessTitleChanged => _accessBridge?.TitleChanged ?? false;

    void UpdatePlatformAccess(bool drew)
    {
        if (!_platformAccess!.Active)
        {
            _accessDirty = false;
        }
        else if (!_accessDirty && _platformAccess.Rests)
        {
            _accessHeld |= drew;
            if (_accessHeld)
            {
                _windowHost?.RequestFrame();
            }
        }
        else if (AccessIsDue(drew || _accessHeld))
        {
            _accessHeld = false;
            _platformAccess.Update();
        }
        else
        {
            _accessHeld = false;
        }

        if (_accessScrolled)
        {
            _accessScrolled = false;
            _platformAccess.Scrolled();
        }
    }

    /// <summary>
    /// Whether the adapter is to be sent an update once a frame has run: something was asked for, or the frame drew, or found
    /// something changed or moved that needs no drawing, and there is news of it. What was asked for is taken with it.
    /// </summary>
    internal bool AccessIsDue(bool drew)
    {
        bool asked = _accessDirty;
        _accessDirty = false;
        return asked || (drew || AccessTitleChanged || _store.Tree.HasMoves(_root.Id) || _store.Tree.HasChanges(_root.Id)) && AccessKitHasNews;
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

    /// <summary>What Android would be sent, and the update with it as AccessKit prints it: for tests, which have no adapter.</summary>
    internal (AccessNews News, string Update) AccessKitNews(bool full)
    {
        _accessBridge ??= new AccessBridge(this);
        var news = new AccessNews { IsFull = full, Scale = _host.ScaleFactor };
        var update = Iodine.CSUI.AccessKitUpdate.Create(0, WindowAccessibility.RootId, news);
        try
        {
            if (full)
            {
                update.SetRoot(WindowAccessibility.RootId);
            }

            ((IAccessSource)_accessBridge).Write(update, full);
            return (news, update.Debug());
        }
        finally { update.Free(); }
    }

    /// <summary>Whether a frame that ended now would send the adapter an update: for tests, which have no adapter.</summary>
    internal bool AccessKitHasNews => _accessBridge?.HasNews ?? true;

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

    /// <summary>A screen reader asks to select text in a field, as the adapter would pass it on: for tests, which have no adapter.</summary>
    internal void AccessKitSelectText(Node field, int anchorRun, int anchorIndex, int focusRun, int focusIndex)
    {
        _accessBridge ??= new AccessBridge(this);
        ((IAccessSource)_accessBridge).SelectText(AccessKitId(field, _root), AccessKitRunId(field, anchorRun), anchorIndex, AccessKitRunId(field, focusRun), focusIndex);
    }

    /// <summary>The id AccessKit knows run <paramref name="run"/> of an editor's text by: bit 62, the editor's slot and the low byte of its generation, and the run's index.</summary>
    internal static ulong AccessKitRunId(Node field, int run) =>
        1UL << 62 | (ulong)(uint)field.Id << 28 | (ulong)((uint)field.Gen & 0xFF) << 20 | (uint)run;

    /// <summary>The id AccessKit knows a node by: the window's root is 1, other nodes their handle (slot and generation).</summary>
    internal static ulong AccessKitId(Node node, Node root) =>
        node == root ? WindowAccessibility.RootId : 1UL << 63 | (ulong)(uint)node.Gen << 32 | (uint)node.Id;

    sealed partial class AccessBridge(SignalWindow window) : IAccessSource
    {
        const ulong AnnouncementId = 2;

        int _sent = -1;
        float _sentScale;
        Size _sentSize;
        string _sentTitle = "";
        string? _announcement;
        LiveRegion _announcementPriority;
        bool _announcementChanged;
        ulong[] _ids = new ulong[16];
        int _writes;
        Node _sentFocus;

        /// <summary>Send the whole tree with the next update: the window's tree was made again.</summary>
        public void SendAll() => _sent = -1;

        /// <summary>Gets whether the host's title differs from the window's name the adapter was last sent.</summary>
        public bool TitleChanged => _sent >= 0 && Title != _sentTitle;

        string Title => window._windowHost?.Title ?? "";

        bool RootChanged => _sent < 0 || window._host.ScaleFactor != _sentScale || window._host.LogicalSize != _sentSize || _announcementChanged || Title != _sentTitle;

        /// <summary>
        /// Gets whether an update would say anything new. Most frames change nothing that is told, such as those of an
        /// animation, and for them nothing is sent.
        /// </summary>
        public bool HasNews
        {
            get
            {
                if (RootChanged || window.AccessIsStale || window._access is not { } tree || tree.LastChange > _sent || Focus(tree) != _sentFocus)
                {
                    return true;
                }

                int rec = tree.FocusRecord;
                return rec >= 0 && IsEditor(tree.Records[rec].Node) && Unsent(tree, rec) || NamesChanged(null);
            }
        }

        static Node Focus(AccessRecords tree) => tree.FocusRecord >= 0 ? tree.Records[tree.FocusRecord].Node : default;

        /// <summary>Whether an editor whose record did not change has a new selection or runs, after a caret move or a scroll of its text.</summary>
        bool Unsent(AccessRecords tree, int rec)
        {
            var runs = tree.FieldRuns(rec);
            window._store.TextRuns(tree.Records[rec].Node.Id, runs.Box, runs);
            return runs.Unsent();
        }

        public void Announce(string message, LiveRegion priority)
        {
            _announcement = message;
            _announcementPriority = priority == LiveRegion.Off ? LiveRegion.Polite : priority;
            _announcementChanged = true;
            window._accessDirty = true;
            window._windowHost?.RequestFrame();
        }

        void IAccessSource.Write(AccessKitUpdate update, bool full)
        {
            _writes++;
            _news = update.News;
            var tree = window.UpdateAccess(full);
            float scale = window._host.ScaleFactor;
            var size = window._host.LogicalSize;
            if (full)
            {
                _sent = -1;
                Forget();
            }

            string title = Title;
            bool rootChanged = RootChanged;
            if (tree.LastChange > _sent || rootChanged)
            {
                Push(update, tree, tree.RootRecord, scale, size, rootChanged);
            }

            if (_news is { } news)
            {
                news.Announcement = _announcementChanged && !full ? _announcement : null;
                Renew(update, tree, scale, size);
            }
            else if (_announcement != null && (full || _announcementChanged))
            {
                var a = update.Node(AccessKit.RoleLabel);
                a.Value(_announcement);
                a.Live((byte)_announcementPriority);
                update.Push(AnnouncementId, a);
            }
            if (tree.FocusRecord >= 0 && IsEditor(tree.Records[tree.FocusRecord].Node))
            {
                Recheck(update, tree, tree.FocusRecord, scale, size);
            }

            if (tree.RecordOf(_sentFocus) is var left and >= 0 && left != tree.FocusRecord && IsEditor(_sentFocus))
            {
                Recheck(update, tree, left, scale, size);
            }

            _sentFocus = Focus(tree);
            update.Focus(tree.FocusRecord >= 0 ? Id(_sentFocus) : WindowAccessibility.RootId);
            _sent = tree.Pass;
            _sentScale = scale;
            _sentSize = size;
            _sentTitle = title;
            _announcementChanged = false;
            _news = null;
        }

        /// <summary>Push an editor's record that did not change if its selection or runs did.</summary>
        void Recheck(AccessKitUpdate update, AccessRecords tree, int rec, float scale, Size size)
        {
            if (tree.FieldRuns(rec).DescribedAt != _writes && Unsent(tree, rec))
            {
                update.Push(Id(tree.Records[rec].Node), Describe(update, tree, rec, false, scale, size));
            }
        }

        /// <summary>Push the records below and at <paramref name="rec"/> that changed since the adapter's copy.</summary>
        void Push(AccessKitUpdate update, AccessRecords tree, int rec, float scale, Size size, bool rootChanged)
        {
            ref readonly var r = ref tree.Records[rec];
            bool root = rec == tree.RootRecord;
            if (r.Changed > _sent || (root && rootChanged) || ScrollChanged(r.Node))
            {
                update.Push(Id(r.Node), Describe(update, tree, rec, root, scale, size));
            }

            for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
            {
                Push(update, tree, tree.KidRecord(k), scale, size, rootChanged);
            }
        }

        /// <summary>
        /// The node of an id, or none if this window doesn't have it. The windows share one store, and iOS tells all of them where
        /// VoiceOver's cursor went.
        /// </summary>
        Node NodeOf(ulong target)
        {
            if (target == WindowAccessibility.RootId)
            {
                return window._root;
            }

            var node = target >> 63 == 1 ? new Node(window._store, (int)(uint)target, (int)(uint)(target >> 32) & int.MaxValue) : default;
            return node.IsAlive && window.Contains(node.Id) ? node : default;
        }

        void IAccessSource.SelectText(ulong target, ulong anchorRun, int anchorIndex, ulong focusRun, int focusIndex)
        {
            var node = NodeOf(target);
            if (!node.IsAlive || (window._store.Ui[node.Id].Flags & UiFlags.Editor) == 0 || node.IsDisabled
                || (anchorRun & ~0xFFFFFUL) != (AccessKitRunId(node, 0) & ~0xFFFFFUL) || (focusRun & ~0xFFFFFUL) != (AccessKitRunId(node, 0) & ~0xFFFFFUL))
            {
                return;
            }

            var tree = window.UpdateAccess(false);
            int rec = tree.RecordOf(node);
            if (rec < 0)
            {
                return;
            }

            var runs = tree.FieldRuns(rec);
            var store = window._store;
            store.TextRuns(node.Id, runs.Box, runs);
            int anchor = store.TextRunOffset(node.Id, runs, (int)(anchorRun & 0xFFFFF), anchorIndex);
            int caret = store.TextRunOffset(node.Id, runs, (int)(focusRun & 0xFFFFF), focusIndex);
            node.Select(anchor, caret);
            _selected = node;
            window._accessDirty = true;
            window._windowHost?.RequestFrame();
        }

        void IAccessSource.Perform(byte action, ulong target, string? text, double? number)
        {
            var node = NodeOf(target);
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
                AccessKit.ActionScrollUp => AccessAction.ScrollUp,
                AccessKit.ActionScrollDown => AccessAction.ScrollDown,
                AccessKit.ActionScrollLeft => AccessAction.ScrollLeft,
                AccessKit.ActionScrollRight => AccessAction.ScrollRight,
                _ => null,
            };
            if (a == null)
            {
                return;
            }

            bool did = window.DoAccessAction(node, a.Value, text ?? number?.ToString(CultureInfo.InvariantCulture));
            window._accessScrolled |= did && a is >= AccessAction.ScrollUp and <= AccessAction.ScrollRight;
            window._accessDirty = true;
            window._windowHost?.RequestFrame();
        }

        IReadOnlyList<string> IAccessSource.NamedActions(ulong target) => window._store.NamedActions(NodeOf(target));

        bool IAccessSource.Perform(ulong target, string name)
        {
            if (!window.DoAccessAction(NodeOf(target), name))
            {
                return false;
            }

            window._accessDirty = true;
            window._windowHost?.RequestFrame();
            return true;
        }

        bool IAccessSource.FindsOver(Point at, out ulong found)
        {
            found = 0;
            if (!window._store.HasOver)
            {
                return false;
            }

            var path = new List<(int, int)>();
            window.HitTest(at, path);
            if (path.Count == 0 || window.At(path, path.Count - 1) is not { IsAlive: true } top || window._store.OverAround(top.Id) is not (var over and not 0))
            {
                return false;
            }

            var bar = window._store.NodeOf(over);
            var all = window.Accessibility().All;
            for (int i = all.Count - 1; i > 0; i--)
            {
                if (all[i].Bounds.Contains(at) && bar.Contains(all[i].Node))
                {
                    found = Id(all[i].Node);
                    break;
                }
            }

            return true;
        }

        bool IAccessSource.Escape() => window.Dispatch(new KeyDownEvent(Key.Escape));

        bool IAccessSource.Edit(ulong target, AccessEdit what)
        {
            var node = NodeOf(target);
            if (!node.IsAlive || window._store.IsInertWithin(node.Id))
            {
                return false;
            }

            window._accessDirty = true;
            window._windowHost?.RequestFrame();
            return what switch
            {
                AccessEdit.Copy => window.DispatchAction(node, new Edit.Copy()),
                AccessEdit.Cut => window.DispatchAction(node, new Edit.Cut()),
                _ => window.DispatchAction(node, new Edit.Paste()),
            };
        }

        ulong Id(Node n) => AccessKitId(n, window._root);

        AccessKitNode Describe(AccessKitUpdate update, AccessRecords tree, int rec, bool root, float scale, Size size)
        {
            ref readonly var n = ref tree.Records[rec];
            var node = update.Node(n.Role == Role.ComboBox && (window._store.Ui[n.Node.Id].Flags & UiFlags.Editor) != 0
                ? AccessKit.RoleEditableComboBox : RoleOf(n.Role));
            if (!root && OperatingSystem.IsIOS())
            {
                node.Identifier(Id(n.Node));
            }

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

            if (n.Value != null && _news is null && n.Role != Role.Label && !(IsEditor(n.Node) && n.Role != Role.TextArea))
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
                node.Scale(scale);
                node.Bounds(new Bounds(0, 0, size.Width, size.Height));
                if (n.Name.Length == 0 && Title is { Length: > 0 } title)
                {
                    node.Label(title);
                }
            }
            else
            {
                node.Bounds(n.Bounds);
            }

            AccessRuns? runs = null;
            if (IsEditor(n.Node))
            {
                runs = tree.FieldRuns(rec);
                runs.Place(window._store.RestingPlaceOf(n.Node.Id));
                window._store.TextRuns(n.Node.Id, runs.Box, runs);
                ref readonly var ed = ref window._store.EditorRef(n.Node.Id);
                runs.Told = runs.Told with { Anchor = ed.Anchor, Caret = ed.Caret };
            }

            bool announces = root && _announcement != null && _news is null;
            int count = n.KidCount + (announces ? 1 : 0) + (runs?.Count ?? 0);
            if (_ids.Length < count)
            {
                _ids = new ulong[Math.Max(count, _ids.Length * 2)];
            }

            for (int i = 0; i < n.KidCount; i++)
            {
                _ids[i] = Id(tree.Kids[n.Kids + i]);
            }

            if (runs != null)
            {
                for (int i = 0; i < runs.Count; i++)
                {
                    _ids[n.KidCount + i] = AccessKitRunId(n.Node, i);
                }
            }

            if (announces)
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

            if (tree.ControlledBy(rec) is { IsAlive: true } controlled && tree.Holds(controlled))
            {
                node.Controls(Id(controlled));
            }

            if (n.Range is { } r)
            {
                node.Range(r.Value, r.Min, r.Max);
            }

            if (n.Live != LiveRegion.Off && _news is null)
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

            _offered = 0;
            var scroll = _news is null ? null : ScrollOf(n.Node.Id);
            if (!root && (s & AccessStates.Disabled) == 0)
            {
                Actions(node, n.Node.Id, n.Role, s, scroll, n.KidCount > 0);
            }

            if (runs != null)
            {
                Runs(update, node, n.Node, runs);
            }

            if (_news is { } news)
            {
                news.Nodes.Add(Facts(tree, rec, root, size, scroll));
                if (scroll is { } at)
                {
                    node.Scroll(at, scale);
                }
            }

            return node;
        }

        /// <summary>Whether a node holds text that is edited. Its role doesn't say: a select's trigger is a combo box too.</summary>
        bool IsEditor(Node node) => (window._store.Ui[node.Id].Flags & UiFlags.Editor) != 0;

        /// <summary>Push the runs of an editor's text that changed since they were last sent, and say where its selection is.</summary>
        void Runs(AccessKitUpdate update, AccessKitNode field, Node node, AccessRuns runs)
        {
            if (runs.Count > 0)
            {
                field.TextSelection(AccessKitRunId(node, runs.AnchorRun), runs.AnchorChar, AccessKitRunId(node, runs.FocusRun), runs.FocusChar);
                if ((window._store.Ui[node.Id].Flags & UiFlags.Editor) != 0 && !node.IsDisabled)
                {
                    field.Action(AccessKit.ActionSetTextSelection);
                }
            }

            bool all = _sent < 0 || runs.SentCount < 0;
            var text = window._store.LineChars(window._store.EditorRef(node.Id).Line);
            for (int i = 0; i < runs.Count; i++)
            {
                ref readonly var r = ref runs.Runs[i];
                if (!all && i < runs.SentCount && runs.Sent[i] == r.Hash)
                {
                    continue;
                }

                var run = update.Node(AccessKit.RoleTextRun);
                run.Value(text[r.TextStart..r.TextEnd]);
                run.Bounds(r.Bounds);
                if (!runs.Transform.IsIdentity)
                {
                    run.Transform(runs.Transform);
                }

                run.CharacterLengths(r.Lengths.AsSpan(0, r.Chars));
                run.CharacterPositions(r.Positions.AsSpan(0, r.Chars));
                run.CharacterWidths(r.Widths.AsSpan(0, r.Chars));
                run.WordStarts(r.WordStarts.AsSpan(0, r.Words));
                run.TextDirection(runs.RightToLeft ? AccessKit.TextDirectionRightToLeft : AccessKit.TextDirectionLeftToRight);
                update.Push(AccessKitRunId(node, i), run);
            }

            runs.MarkSent();
            runs.DescribedAt = _writes;
        }

        /// <summary>What a screen reader may ask of the node: what <see cref="DoAccessAction(Node, AccessAction, string)"/> would do something for.</summary>
        void Actions(AccessKitNode node, int id, Role role, AccessStates states, AccessScroll? scroll, bool hasKids)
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

            void Offer(byte action)
            {
                _offered |= 1u << action;
                node.Action(action);
            }

            bool clicks = store.HasClick(id) || Has(AccessAction.Click)
                || role is Role.Button or Role.Link or Role.CheckBox or Role.Switch or Role.RadioButton or Role.MenuItem or Role.Tab
                    or Role.MenuItemCheckBox or Role.MenuItemRadio or Role.ComboBox or Role.Option
                || (OperatingSystem.IsIOS() || _news is not null) && (store.Ui[id].Flags & UiFlags.Editor) != 0;
            if ((states & AccessStates.Focusable) != 0 && (_news is null || clicks || !hasKids || !AccessWording.IsContainer(RoleOf(role))))
            {
                Offer(AccessKit.ActionFocus);
            }

            if (clicks)
            {
                Offer(AccessKit.ActionClick);
            }

            if (((role is Role.TextField or Role.TextArea or Role.SearchBox or Role.PasswordField) && (states & AccessStates.ReadOnly) == 0) || Has(AccessAction.SetValue))
            {
                Offer(AccessKit.ActionSetValue);
            }

            if (Has(AccessAction.Increment))
            {
                Offer(AccessKit.ActionIncrement);
            }

            if (Has(AccessAction.Decrement))
            {
                Offer(AccessKit.ActionDecrement);
            }

            if (Has(AccessAction.Expand))
            {
                Offer(AccessKit.ActionExpand);
            }

            if (Has(AccessAction.Collapse))
            {
                Offer(AccessKit.ActionCollapse);
            }

            ref readonly var style = ref store.Tree.StyleOf(id);
            if (LayoutTree.IsScrollContainer(style))
            {
                if (style.OverflowY == Overflow.Scroll)
                {
                    if (scroll is not { Up: false })
                    {
                        Offer(AccessKit.ActionScrollUp);
                    }

                    if (scroll is not { Down: false })
                    {
                        Offer(AccessKit.ActionScrollDown);
                    }
                }

                if (style.OverflowX == Overflow.Scroll)
                {
                    if (scroll is not { Left: false })
                    {
                        Offer(AccessKit.ActionScrollLeft);
                    }

                    if (scroll is not { Right: false })
                    {
                        Offer(AccessKit.ActionScrollRight);
                    }
                }
            }

            Offer(AccessKit.ActionScrollIntoView);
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
            Role.PasswordField => AccessKit.RolePasswordInput,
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
