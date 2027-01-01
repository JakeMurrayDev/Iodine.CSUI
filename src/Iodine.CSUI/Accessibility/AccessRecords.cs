using System.Numerics;

namespace Iodine.CSUI;

/// <summary>
/// A window's accessibility tree, kept between frames as one record per accessible node in plain arrays, and brought
/// up to date in place. The first update walks the store as a fresh tree would. After that, an update looks only
/// where the store's change marks lead (text, children, styles, what apps said, disabling, focus), redoes those
/// nodes and the children lists around them, and checks positions only after a frame that repainted. Each record
/// is stamped with the update that last changed it, so an adapter sends just the records stamped since it last
/// sent. A string is made only for text that changed: an update that finds nothing new allocates nothing.
/// </summary>
internal sealed class AccessRecords(UiStore store, Node root)
{
    /// <summary>
    /// Whether a view that can scroll is in the tree before it first has. TalkBack scrolls the views it finds, and asks
    /// nothing of a node whose view it can't see.
    /// </summary>
    readonly bool _tellsOfViews = PlatformConventions.Current.Platform == PlatformKind.Android;

    /// <summary>Whether what an inert part holds is in the tree too, for a tool that looks at what shows rather than at what can be reached.</summary>
    internal bool WithInert;

    /// <summary>Records whose positions were summed again after a move, all told. For tests.</summary>
    internal int PositionsSummed;

    internal struct Record
    {
        public Node Node;
        public int Seen;
        public int Changed;
        public int Parent;
        public int Kept;
        public int Refill, Regroup;
        public Role Role;
        public LiveRegion Live;
        public bool Listening;
        public int HeardAt;
        public AccessStates States;
        public int Level;
        public AccessPopup Popup;
        public bool Current, Multiselectable;
        public int Kids, KidCount;
        public string Name;
        public string? Value, Placeholder, Description;
        public string? LiveText;
        public AccessRange? Range;
        public Bounds Bounds;
    }

    internal Record[] Records = [];
    /// <summary>Children lists, one span per record. An update that regathers a list writes it anew at the end.</summary>
    internal Node[] Kids = [];
    Node[] _oldKids = [];
    bool _full;
    int _kidCount, _count, _free = -1;
    int[] _of = [];
    int[] _live = [];
    int _liveCount;
    int[] _path = new int[32];
    int[] _chain = new int[16];
    int _depth;
    readonly List<int> _refill = new(), _regroup = new();
    char[] _name = new char[256], _collapsed = new char[256], _field = new char[64];

    /// <summary>How many updates there have been; a record's stamps are these.</summary>
    internal int Pass;
    /// <summary>The last update that changed any record.</summary>
    internal int LastChange;
    /// <summary>Records in the tree.</summary>
    internal int Count;
    internal int RootRecord, FocusRecord = -1;
    /// <summary>Live nodes whose text changed in the last update: what to announce.</summary>
    internal List<(string Text, LiveRegion Live)>? Heard;

    /// <summary>The record of the child at <paramref name="k"/> in <see cref="Kids"/>.</summary>
    internal int KidRecord(int k) => _of[Kids[k].Id] - 1;

    Dictionary<int, Node>? _actives;
    Dictionary<int, Node>? _controlled;

    /// <summary>The option record <paramref name="rec"/>'s node has highlighted while it keeps focus, or default.</summary>
    internal Node ActiveOf(int rec) => _actives is { } a && a.TryGetValue(rec, out var n) ? n : default;

    /// <summary>The node record <paramref name="rec"/>'s node controls, or default.</summary>
    internal Node ControlledBy(int rec) => _controlled is { } c && c.TryGetValue(rec, out var n) ? n : default;

    Dictionary<int, AccessRuns>? _fields;

    /// <summary>The text runs kept for an editor's record, made the first time they are asked for.</summary>
    internal AccessRuns FieldRuns(int rec)
    {
        var field = Records[rec].Node;
        if ((_fields ??= new()).TryGetValue(rec, out var runs) && runs.Field == field)
        {
            return runs;
        }

        runs = new AccessRuns { Field = field };
        _fields[rec] = runs;
        return runs;
    }

    /// <summary>The record of a node in the tree now, or -1.</summary>
    internal int RecordOf(Node n) => Holds(n) ? _of[n.Id] - 1 : -1;

    /// <summary>Whether <paramref name="n"/> is in the tree now, as the node it is (not a later one in its slot).</summary>
    internal bool Holds(Node n) => n.IsAlive && n.Id < _of.Length && _of[n.Id] > 0 && Records[_of[n.Id] - 1].Node == n;

    /// <summary>The modal layer that hides the rest of the window (its id and generation), or 0: the tree shows only it.</summary>
    internal int Hide, HideGen, OverVersion;
    int[] _hidePath = new int[16];
    int _hideDepth;

    /// <summary>
    /// Walk every node, as a fresh tree would, comparing each with its record. With <paramref name="hide"/> a modal
    /// layer, a node that holds it shows only the child on the way to it.
    /// </summary>
    internal void Update(Node focused, int hide = 0, int hideGen = 0)
    {
        var tree = store.Tree;
        Hide = hide;
        HideGen = hideGen;
        _hideDepth = 0;
        KeepPath(hide);
        if (hide != 0 && store.OverModalNodes is { } over)
        {
            foreach (var kept in over)
            {
                KeepPath(kept.Id);
            }
        }

        OverVersion = store.OverModalVersion;
        Pass++;
        _full = true;
        (Kids, _oldKids) = (_oldKids, Kids);
        _kidCount = 0;
        if (_of.Length < tree.Capacity)
        {
            Array.Resize(ref _of, tree.Capacity);
        }

        int r = Take(root, -1);
        RootRecord = r;
        Fill(r, root.Id, Role.Window, store.AccessOf(root.Id), store.RestingPlaceOf(root.Id));
        Build(r);
        Sweep();
        _full = false;
        Unmark(root.Id);
        tree.ClearMoves(root.Id);
        Finish(focused, all: true);
    }

    /// <summary>The children of a record new to the tree (or in a full update, any): gathered, compared with last time, then each built.</summary>
    void Build(int rec)
    {
        int start = _kidCount, id = Records[rec].Node.Id;
        if (!SignalWindow.Leaf(Records[rec].Role) && store.Tree.FirstChild(id) != 0)
        {
            Gather(rec, id, store.RestingPlaceOf(id), fill: true);
        }
        Relist(rec, start);
        ref readonly var r = ref Records[rec];
        for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
        {
            Build(KidRecord(k));
        }
    }

    /// <summary>Make the span from <paramref name="start"/> the record's children, stamping it if they differ from its last.</summary>
    void Relist(int rec, int start)
    {
        int count = _kidCount - start;
        ref var r = ref Records[rec];
        if (r.Changed != Pass && !(_full ? _oldKids : Kids).AsSpan(r.Kids, r.KidCount).SequenceEqual(Kids.AsSpan(start, count)))
        {
            Change(ref r);
        }

        r.Kids = start;
        r.KidCount = count;
    }

    /// <summary>Clear the change marks a full update has made moot.</summary>
    void Unmark(int id)
    {
        var tree = store.Tree;
        if ((tree.TakeChanges(id) & ChangeMarks.Below) == 0)
        {
            return;
        }

        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            Unmark(c);
        }
    }

    /// <summary>Free the records of nodes a full update did not find: they left the tree, or were freed.</summary>
    void Sweep()
    {
        for (int i = 0; i < _count; i++)
        {
            ref var r = ref Records[i];
            if (r.Seen == Pass || r.Seen == 0)
            {
                continue;
            }

            Release(i);
        }
    }

    /// <summary>
    /// Look again where the store's change marks lead, and at the positions its move marks lead to.
    /// </summary>
    internal void Refresh(Node focused)
    {
        var tree = store.Tree;
        Pass++;
        if (_of.Length < tree.Capacity)
        {
            Array.Resize(ref _of, tree.Capacity);
        }

        if (_kidCount > 2 * Count + 256)
        {
            Compact();
        }

        _refill.Clear();
        _regroup.Clear();
        _depth = 0;
        if (tree.HasChanges(root.Id))
        {
            Look(root.Id, all: false);
        }

        for (int i = 0; i < _refill.Count; i++)
        {
            Redo(_refill[i]);
        }

        for (int i = 0; i < _regroup.Count; i++)
        {
            Regroup(_regroup[i]);
        }

        if (tree.HasMoves(root.Id))
        {
            if ((tree.Moves(root.Id) & (MoveMarks.Moved | MoveMarks.Scrolled)) != 0)
            {
                Move(RootRecord, store.RestingPlaceOf(root.Id));
                tree.ClearMoves(root.Id);
            }
            else
            {
                tree.TakeMoves(root.Id);
                FollowMoves(root.Id, store.RestingPlaceOf(root.Id));
            }
        }
        Finish(focused, all: false);
    }

    /// <summary>
    /// Follow the move marks down from <paramref name="id"/>, drawn at <paramref name="at"/>, taking them: a node that
    /// moved, or an editor whose line did, has the positions in it summed again; one not marked is skipped.
    /// </summary>
    void FollowMoves(int id, DrawnPlace at)
    {
        var tree = store.Tree;
        var from = store.Enter(id, ref at);
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            var marks = tree.Moves(c);
            if (marks == MoveMarks.None)
            {
                continue;
            }

            var place = at;
            store.PlaceIn(c, from, ref place);
            if ((marks & (MoveMarks.Moved | MoveMarks.Scrolled)) != 0 || (store.Ui[c].Flags & UiFlags.Editor) != 0)
            {
                Moved(c, place);
                tree.ClearMoves(c);
            }
            else
            {
                tree.TakeMoves(c);
                FollowMoves(c, place);
            }
        }
    }

    /// <summary>Everything in <paramref name="id"/>, drawn at <paramref name="at"/>, may have moved: bring its records' positions up to date.</summary>
    void Moved(int id, DrawnPlace at)
    {
        int rec = RecordIn(id);
        if (rec >= 0)
        {
            Move(rec, at);
            return;
        }
        var tree = store.Tree;
        if (tree.StyleOf(id).Hidden)
        {
            return;
        }

        var from = store.Enter(id, ref at);
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            var place = at;
            store.PlaceIn(c, from, ref place);
            Moved(c, place);
        }
    }

    /// <summary>Follow the change marks down from <paramref name="id"/>, queueing the records they touch.</summary>
    void Look(int id, bool all)
    {
        var tree = store.Tree;
        var marks = tree.TakeChanges(id);
        if ((marks & ChangeMarks.Below) == 0 && !all)
        {
            return;
        }

        all |= (marks & ChangeMarks.StatesWithin) != 0;
        int rec = RecordIn(id);
        if ((marks & ChangeMarks.Changed) != 0)
        {
            if (rec >= 0) { Queue(_refill, ref Records[rec].Refill, rec); Queue(_regroup, ref Records[rec].Regroup, rec); }
            if (_depth > 0)
            {
                int above = _path[_depth - 1];
                Queue(_refill, ref Records[above].Refill, above);
                Queue(_regroup, ref Records[above].Regroup, above);
                for (int i = 0; i < _depth - 1; i++)
                {
                    if (SignalWindow.NamedByContent(Records[_path[i]].Role))
                    {
                        Queue(_refill, ref Records[_path[i]].Refill, _path[i]);
                    }
                }
            }
            if (store.AnyLabels)
            {
                QueueLabelled(id);
            }
        }
        else if (rec >= 0 && (all || (marks & ChangeMarks.States) != 0))
        {
            Queue(_refill, ref Records[rec].Refill, rec);
        }

        if (rec >= 0)
        {
            if (_depth == _path.Length)
            {
                Array.Resize(ref _path, _depth * 2);
            }

            _path[_depth++] = rec;
        }
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            Look(c, all);
        }

        if (rec >= 0)
        {
            _depth--;
        }
    }

    void QueueLabelled(int id)
    {
        var tree = store.Tree;
        for (int a = id; a != 0; a = tree.Parent(a))
        {
            QueueAll(store.LabelForOf(a));
            QueueAll(store.DescriptionForOf(a));
        }
    }

    void QueueAll(ReadOnlySpan<Node> nodes)
    {
        foreach (var node in nodes)
        {
            int rec = node.IsAlive ? RecordIn(node.Id) : -1;
            if (rec >= 0)
            {
                Queue(_refill, ref Records[rec].Refill, rec);
            }
        }
    }

    void Queue(List<int> list, ref int stamp, int rec)
    {
        if (stamp == Pass)
        {
            return;
        }

        stamp = Pass;
        list.Add(rec);
    }

    /// <summary>The record of a node in the tree, or -1.</summary>
    int RecordIn(int id)
    {
        int i = _of[id] - 1;
        return i >= 0 && Records[i].Node.Gen == store.Tree.Generation(id) ? i : -1;
    }

    /// <summary>Work a queued record out again. One that is now a plain box, or hidden, its parent's regroup drops.</summary>
    void Redo(int rec)
    {
        ref readonly var r = ref Records[rec];
        if (r.Seen == 0 || !r.Node.IsAlive)
        {
            return;
        }

        int id = r.Node.Id;
        var info = store.AccessOf(id);
        Role role;
        if (rec == RootRecord)
        {
            role = Role.Window;
        }
        else
        {
            if (store.Tree.StyleOf(id).Hidden || info is { Unheard: true })
            {
                return;
            }

            role = RoleOf(id, info);
            if (role == Role.Generic)
            {
                return;
            }
        }
        bool leaf = SignalWindow.Leaf(r.Role), named = SignalWindow.NamedByContent(r.Role);
        Fill(rec, id, role, info, store.RestingPlaceOf(id));
        if (SignalWindow.Leaf(role) != leaf || SignalWindow.NamedByContent(role) != named)
        {
            Queue(_regroup, ref Records[rec].Regroup, rec);
        }
    }

    /// <summary>Gather a queued record's children again: new ones are built, ones that left are freed.</summary>
    void Regroup(int rec)
    {
        if (Records[rec].Seen == 0)
        {
            return;
        }

        int start = _kidCount, id = Records[rec].Node.Id;
        if (!SignalWindow.Leaf(Records[rec].Role))
        {
            Gather(rec, id, store.RestingPlaceOf(id), fill: false);
        }
        int wasAt = Records[rec].Kids, wasCount = Records[rec].KidCount;
        for (int k = wasAt, end = wasAt + wasCount; k < end; k++)
        {
            int kid = _of[Kids[k].Id] - 1;
            if (kid >= 0 && Records[kid].Node == Kids[k] && Records[kid].Parent == rec && Records[kid].Kept != Pass)
            {
                Release(kid);
            }
        }
        Relist(rec, start);
        ref var r = ref Records[rec];
        if (r.KidCount <= wasCount)
        {
            Kids.AsSpan(start, r.KidCount).CopyTo(Kids.AsSpan(wasAt));
            _kidCount = start;
            r.Kids = wasAt;
        }
        for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
        {
            int kid = KidRecord(k);
            if (Records[kid].Seen == Pass)
            {
                Build(kid);
            }
        }
    }

    /// <summary>
    /// Bring the record's and its descendants' positions up to date, the record's node drawn at <paramref name="at"/>.
    /// </summary>
    void Move(int rec, DrawnPlace at)
    {
        PositionsSummed++;
        var tree = store.Tree;
        ref var r = ref Records[rec];
        int id = r.Node.Id;
        var bounds = at.Drawn;
        if ((store.Ui[id].Flags & UiFlags.Editor) != 0 && TextMoved(rec, id, at) || r.Bounds != bounds)
        {
            r.Bounds = bounds;
            Change(ref r);
        }
        if (r.KidCount == 0)
        {
            return;
        }

        var inside = store.Enter(id, ref at);
        for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
        {
            int c = Kids[k].Id, depth = 0;
            var (place, from) = (at, inside);
            for (int n = c; n != id; n = tree.Parent(n))
            {
                if (n == 0)
                {
                    (place, depth) = (store.RestingPlaceOf(c), 0);
                    break;
                }
                if (depth == _chain.Length)
                {
                    Array.Resize(ref _chain, depth * 2);
                }

                _chain[depth++] = n;
            }
            for (int i = depth - 1; i >= 0; i--)
            {
                store.PlaceIn(_chain[i], from, ref place);
                if (i > 0)
                {
                    from = store.Enter(_chain[i], ref place);
                }
            }
            Move(KidRecord(k), place);
        }
    }

    /// <summary>Write the children lists out again without the space regrouped lists left behind.</summary>
    void Compact()
    {
        (Kids, _oldKids) = (_oldKids, Kids);
        if (Kids.Length < _oldKids.Length)
        {
            Kids = new Node[_oldKids.Length];
        }

        _kidCount = 0;
        Copy(RootRecord);

        void Copy(int rec)
        {
            ref var r = ref Records[rec];
            int start = _kidCount;
            _oldKids.AsSpan(r.Kids, r.KidCount).CopyTo(Kids.AsSpan(start));
            _kidCount += r.KidCount;
            r.Kids = start;
            for (int k = start, end = start + r.KidCount; k < end; k++)
            {
                Copy(KidRecord(k));
            }
        }
    }

    /// <summary>
    /// The accessible nodes below <paramref name="id"/>, drawn at <paramref name="at"/>, plain boxes passed through,
    /// added to the children being listed for <paramref name="rec"/>. With <paramref name="fill"/> each is
    /// worked out; else only those new to the tree, or whose role changed. Of what is <paramref name="inert"/> only the popups
    /// that show over the window are.
    /// </summary>
    void Gather(int rec, int id, DrawnPlace at, bool fill, bool inert = false)
    {
        var tree = store.Tree;
        var from = store.Enter(id, ref at);
        bool textIsName = SignalWindow.NamedByContent(Records[rec].Role);
        bool narrow = Hide != 0 && id != Hide && OnHidePath(id) && store.OverModalAround(id) == 0;
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            if (narrow && !OnHidePath(c))
            {
                continue;
            }

            if (tree.StyleOf(c).Hidden)
            {
                continue;
            }

            var info = store.AccessOf(c);
            if (info is { Hidden: true } or { AnswersItself: true })
            {
                continue;
            }

            var place = at;
            if (!WithInert && (info is { Inert: true } || inert && !store.IsInFront(c)))
            {
                if (store.HasFrontIn(c) && !store.IsInertWithPopups(c))
                {
                    store.PlaceIn(c, from, ref place);
                    Gather(rec, c, place, fill, inert: true);
                }

                continue;
            }

            var role = RoleOf(c, info);
            if (textIsName && IsPlainText(c, role, info))
            {
                continue;
            }

            store.PlaceIn(c, from, ref place);
            if (role == Role.Generic)
            {
                Gather(rec, c, place, fill);
                continue;
            }

            var node = store.NodeOf(c);
            int kid = Take(node, rec);
            if (fill || Records[kid].Seen == Pass)
            {
                Fill(kid, c, role, info, place);
            }
            else if (Records[kid].Role != role)
            {
                Fill(kid, c, role, info, place);
                Queue(_regroup, ref Records[kid].Regroup, kid);
            }
            if (_kidCount == Kids.Length)
            {
                Array.Resize(ref Kids, Math.Max(64, Kids.Length * 2));
            }

            Kids[_kidCount++] = node;
        }
    }

    void KeepPath(int from)
    {
        var tree = store.Tree;
        for (int n = from; n != 0; n = tree.Parent(n))
        {
            if (_hideDepth == _hidePath.Length)
            {
                Array.Resize(ref _hidePath, _hideDepth * 2);
            }

            _hidePath[_hideDepth++] = n;
        }
    }

    bool OnHidePath(int id)
    {
        for (int i = 0; i < _hideDepth; i++)
        {
            if (_hidePath[i] == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The node's record, gathered into <paramref name="parent"/>'s children: the one it had, or a new one, stamped as changed.</summary>
    int Take(Node node, int parent)
    {
        int i = _of[node.Id] - 1;
        if (i >= 0 && Records[i].Node == node)
        {
            Records[i].Parent = parent;
            Records[i].Kept = Pass;
            return i;
        }
        if (i >= 0)
        {
            if (!_full)
            {
                Release(i);
            }
            else
            {
                Reset(i);
            }
        }
        if (i < 0 || !_full)
        {
            if (_free >= 0)
            {
                i = _free;
                _free = Records[i].Kids;
            }
            else
            {
                if (_count == Records.Length)
                {
                    Array.Resize(ref Records, Math.Max(64, Records.Length * 2));
                }

                i = _count++;
            }
            _of[node.Id] = i + 1;
            Count++;
        }
        ref var r = ref Records[i];
        r = default;
        _actives?.Remove(i);
        _controlled?.Remove(i);
        r.Node = node;
        r.Name = "";
        r.Parent = parent;
        r.Kept = Pass;
        r.Seen = Pass;
        Change(ref r);
        return i;
    }

    void Reset(int i)
    {
        ref var r = ref Records[i];
        r = default;
        _actives?.Remove(i);
        _controlled?.Remove(i);
    }

    /// <summary>Free a record, and (outside a full update) the records of its children still listed under it.</summary>
    void Release(int rec)
    {
        ref var r = ref Records[rec];
        if (r.Seen == 0)
        {
            return;
        }

        if (!_full)
        {
            for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
            {
                int kid = _of[Kids[k].Id] - 1;
                if (kid >= 0 && Records[kid].Node == Kids[k] && Records[kid].Parent == rec)
                {
                    Release(kid);
                }
            }
        }

        if (_of[r.Node.Id] == rec + 1)
        {
            _of[r.Node.Id] = 0;
        }

        r = default;
        _actives?.Remove(rec);
        _controlled?.Remove(rec);
        _fields?.Remove(rec);
        r.Kids = _free;
        _free = rec;
        Count--;
    }

    void Change(ref Record r)
    {
        r.Changed = Pass;
        LastChange = Pass;
    }

    /// <summary>Work out what the node says now, and stamp its record if that differs from what it said.</summary>
    void Fill(int rec, int id, Role role, AccessInfo? info, in DrawnPlace at)
    {
        var flags = store.Ui[id].Flags;
        var states = AccessStates.None;
        if ((flags & UiFlags.Focusable) != 0)
        {
            states |= AccessStates.Focusable;
        }

        if ((flags & UiFlags.Focused) != 0)
        {
            states |= AccessStates.Focused;
        }

        if (store.IsDisabled(id))
        {
            states |= AccessStates.Disabled;
        }

        var held = store.StatesNow(id) & UiStore.AccessibleStates;
        if (held != 0 && !store.StandsForAnother(id))
        {
            if ((held & NodeStates.ReadOnly) != 0)
            {
                states |= AccessStates.ReadOnly;
            }

            if ((held & NodeStates.Required) != 0)
            {
                states |= AccessStates.Required;
            }

            if ((held & NodeStates.Invalid) != 0)
            {
                states |= AccessStates.Invalid;
            }
        }
        ref var r = ref Records[rec];
        if (_full)
        {
            r.Seen = Pass;
        }

        string? value = null, placeholder = null, description = null;
        if ((flags & UiFlags.Editor) != 0)
        {
            ref var ed = ref store.EditorRef(id);
            if (ed.Multiline)
            {
                states |= AccessStates.Multiline;
            }

            if (info?.Value == null)
            {
                value = Keep(r.Value, store.FieldChars(id, ref _field));
            }

            if (ed.Placeholder != 0)
            {
                placeholder = Keep(r.Placeholder, store.TextChars(ed.Placeholder));
            }
        }
        string name = "";
        int level = 0;
        var popup = AccessPopup.None;
        bool current = false, multi = false;
        var active = store.ActiveDescendantOf(id);
        var controls = store.ControlsOf(id);
        AccessRange? range = null;
        var live = LiveRegion.Off;
        if (info != null)
        {
            if (info.Checked >= 0)
            {
                states |= info.Checked == 1 ? AccessStates.Checked : info.Checked == 2 ? AccessStates.Mixed : 0;
            }

            if (info.Expanded >= 0)
            {
                states |= info.Expanded == 1 ? AccessStates.Expanded : AccessStates.Collapsed;
            }

            if (info.Selected == 1)
            {
                states |= AccessStates.Selected;
            }

            name = info.Label ?? "";
            if (store.AnyLabels && store.LabelledByOf(id) is { IsAlive: true } label && !(info.NamedByDefault && name.Length > 0))
            {
                int by = label.Id;
                bool isValue = store.AccessOf(by)?.Role == Role.ComboBox;
                var named = isValue ? "" : Name(r.Name, (store.Ui[by].Flags & UiFlags.Text) != 0 ? Said(by) : TextWithin(by, everything: true));
                if (named.Length == 0 && store.AccessOf(by)?.Label is { Length: > 0 } own)
                {
                    named = own;
                }

                if (named.Length > 0)
                {
                    name = named;
                }
            }
            if (info.Orientation >= 0)
            {
                states |= info.Orientation == 0 ? AccessStates.Horizontal : AccessStates.Vertical;
            }

            if (info.Modal)
            {
                states |= AccessStates.Modal;
            }

            bool described = false;
            description = info.Description;
            if (store.AnyLabels && store.DescribedByOf(id) is { IsEmpty: false } describers)
            {
                var text = Collapse(Told(describers));
                if (text.Length > 0)
                {
                    description = info.PartDescription is { } and ? Joined(r.Description, text, and) : Keep(r.Description, text);
                    described = true;
                }
            }

            if (!described && info.PartDescription is { } part)
            {
                description = description is { Length: > 0 } ? Joined(r.Description, description, part) : part;
            }

            level = info.Level;
            popup = info.Popup;
            current = info.Current;
            multi = info.Multiselectable;
            range = info.Range;
            live = info.Live;
            if (info.Value != null)
            {
                value = info.Value;
            }
        }
        if (name.Length == 0)
        {
            if ((flags & UiFlags.Text) != 0)
            {
                name = store.ReadInParts(id, role) ? "" : Name(r.Name, Said(id));
            }
            else if (SignalWindow.NamedByContent(role))
            {
                name = Name(r.Name, TextWithin(id, everything: SignalWindow.Leaf(role)));
            }
        }
        var bounds = at.Drawn;
        bool textMoved = (flags & UiFlags.Editor) != 0 && TextMoved(rec, id, at);
        if (r.Changed != Pass && (textMoved || r.Role != role || !string.Equals(r.Name, name) || !string.Equals(r.Value, value)
            || !string.Equals(r.Placeholder, placeholder) || !string.Equals(r.Description, description)
            || ((r.States ^ states) & ~AccessStates.Focused) != 0 || r.Level != level || r.Range != range || r.Live != live
            || r.Popup != popup || r.Current != current || r.Multiselectable != multi || r.Bounds != bounds
            || (_actives != null || active.IsAlive) && ActiveOf(rec) != active
            || (_controlled != null || controls.IsAlive) && ControlledBy(rec) != controls))
        {
            Change(ref r);
        }

        r.Role = role;
        r.Name = name;
        r.Value = value;
        r.Placeholder = placeholder;
        r.Description = description;
        r.States = states;
        r.Level = level;
        r.Popup = popup;
        r.Current = current;
        r.Multiselectable = multi;
        if (active.IsAlive)
        {
            (_actives ??= new())[rec] = active;
        }
        else
        {
            _actives?.Remove(rec);
        }

        if (controls.IsAlive)
        {
            (_controlled ??= new())[rec] = controls;
        }
        else
        {
            _controlled?.Remove(rec);
        }

        r.Range = range;
        r.Live = live;
        r.Bounds = bounds;
        if (live == LiveRegion.Off)
        {
            r.LiveText = null;
        }
        else if (!r.Listening)
        {
            r.Listening = true;
            if (_liveCount == _live.Length)
            {
                Array.Resize(ref _live, Math.Max(4, _live.Length * 2));
            }

            _live[_liveCount++] = rec;
        }
    }

    /// <summary>
    /// Whether an editor's text is somewhere else than its record last had it, which it has now. What the one with the focus has
    /// selected is left out: the adapter looks at that one in every frame.
    /// </summary>
    bool TextMoved(int rec, int id, in DrawnPlace at)
    {
        ref var ed = ref store.EditorRef(id);
        ref readonly var line = ref store.Tree.Box(ed.Line);
        var runs = FieldRuns(rec);
        bool focused = (store.Ui[id].Flags & UiFlags.Focused) != 0;
        var now = new FieldPlace(at.Transformed ? at.Transform : Matrix3x2.Identity,
            new Bounds(at.Box.X + line.X - ed.ScrollX, at.Box.Y + line.Y - ed.ScrollY, line.Width, line.Height),
            focused ? runs.Told.Anchor : ed.Anchor, focused ? runs.Told.Caret : ed.Caret);
        if (now == runs.Told)
        {
            return false;
        }

        runs.Told = now;
        return true;
    }

    Role RoleOf(int id, AccessInfo? info) => info is { Role: not Role.Unknown } ? info.Role : Derive(id, info);

    bool IsPlainText(int id, Role role, AccessInfo? info) =>
        role == Role.Label && (store.Ui[id].Flags & UiFlags.Text) != 0 && info is null or { Live: LiveRegion.Off };

    /// <summary>Whether text has a part that is more than words, such as a link, and so has to be a node of its own.</summary>
    bool HasPartToReach(int id)
    {
        var tree = store.Tree;
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            if (tree.StyleOf(c).Hidden || store.AccessOf(c) is { Unheard: true })
            {
                continue;
            }

            var role = RoleOf(c, store.AccessOf(c));
            bool said = role is Role.Label or Role.Generic || role == Role.Image && !store.HasClick(c);
            if ((store.Ui[c].Flags & UiFlags.Focusable) != 0 || !said)
            {
                return true;
            }
        }

        return false;
    }

    Role Derive(int id, AccessInfo? info)
    {
        var flags = store.Ui[id].Flags;
        if ((flags & UiFlags.Editor) != 0)
        {
            ref var editor = ref store.EditorRef(id);
            return editor.Multiline ? Role.TextArea : editor.Secret != null ? Role.PasswordField : Role.TextField;
        }

        if ((flags & UiFlags.Text) != 0)
        {
            return Said(id).IsWhiteSpace() ? Role.Generic : HasPartToReach(id) ? Role.Group : Role.Label;
        }

        if ((flags & UiFlags.Content) != 0)
        {
            return info?.Label is { Length: > 0 } ? Role.Image : Role.Generic;
        }

        if (store.HasClick(id))
        {
            return Role.Button;
        }

        if (info is { DefaultRole: not Role.Unknown })
        {
            return info.DefaultRole;
        }

        if (((flags & UiFlags.Scroll) != 0 || _tellsOfViews) && LayoutTree.IsScrollContainer(store.Tree.StyleOf(id)))
        {
            return Role.ScrollView;
        }

        if ((flags & UiFlags.Focusable) != 0 || info is { Label: not null } or { Description: not null } or { PartDescription: not null }
            or { Checked: >= 0 } or { Expanded: >= 0 } or { Selected: >= 0 } or { Live: not LiveRegion.Off } or { ControlledBy: > 0 }
            || store.AnyLabels && (store.LabelledByOf(id).IsAlive || store.DescribedByOf(id).Length > 0))
        {
            return Role.Group;
        }

        return Role.Generic;
    }

    /// <summary>
    /// The text inside a node, labels standing for what they label, in one buffer. A leaf's name is all of it
    /// (<paramref name="everything"/>). A list item's, a cell's or a heading's leaves out what names itself, such as
    /// a button, a link, a field or an image, which a reader hears as a node of its own; it reads through plain
    /// boxes and groups, so a heading whose text sits in a focusable group is still named by it.
    /// </summary>
    ReadOnlySpan<char> TextWithin(int id, bool everything)
    {
        int length = 0;
        Gather(id);
        return _name.AsSpan(0, length);

        void Gather(int n)
        {
            var tree = store.Tree;
            for (int c = tree.FirstChild(n); c != 0; c = tree.NextSibling(c))
            {
                if (tree.StyleOf(c).Hidden)
                {
                    continue;
                }

                var info = store.AccessOf(c);
                if (info is { Unheard: true })
                {
                    continue;
                }

                var f = store.Ui[c].Flags;
                if (!everything)
                {
                    var role = RoleOf(c, info);
                    if (role == Role.Generic || store.ReadInParts(c, role)) { Gather(c); continue; }
                    if (SignalWindow.NamedByContent(role) || SignalWindow.Leaf(role) && !IsPlainText(c, role, info))
                    {
                        continue;
                    }
                }
                if (info is { Label: { } label })
                {
                    Append(label);
                }
                else if ((f & UiFlags.Text) != 0)
                {
                    Append(Said(c));
                }
                else if ((f & UiFlags.Editor) == 0)
                {
                    Gather(c);
                }
            }
        }

        void Append(ReadOnlySpan<char> part)
        {
            if (length + 1 + part.Length > _name.Length)
            {
                Array.Resize(ref _name, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(length + 1 + part.Length)));
            }

            _name[length++] = ' ';
            part.CopyTo(_name.AsSpan(length));
            length += part.Length;
        }
    }

    char[] _told = [];

    /// <summary>What the nodes that describe another say, one after the other.</summary>
    ReadOnlySpan<char> Told(ReadOnlySpan<Node> describers)
    {
        int length = 0;
        foreach (var describer in describers)
        {
            if (!describer.IsAlive)
            {
                continue;
            }

            int by = describer.Id;
            var text = (store.Ui[by].Flags & UiFlags.Text) != 0 ? Said(by) : TextWithin(by, everything: true);
            if (describers.Length == 1)
            {
                return text;
            }

            if (length + 1 + text.Length > _told.Length)
            {
                Array.Resize(ref _told, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(length + 1 + text.Length)));
            }

            _told[length++] = ' ';
            text.CopyTo(_told.AsSpan(length));
            length += text.Length;
        }

        return _told.AsSpan(0, length);
    }

    char[] _said = [];

    /// <summary>What text says: its characters, but for parts that are not heard or that have a label of their own.</summary>
    ReadOnlySpan<char> Said(int id)
    {
        if (store.InlineOf(id) == null || !SaysOtherwise(id))
        {
            return store.TextChars(id);
        }

        int length = 0;
        Say(id);
        return _said.AsSpan(0, length);

        void Say(int n)
        {
            for (int c = store.Tree.FirstChild(n); c != 0; c = store.Tree.NextSibling(c))
            {
                var info = store.AccessOf(c);
                if (store.Tree.StyleOf(c).Hidden || info is { Unheard: true })
                {
                    continue;
                }

                if (info?.Label == null && store.InlineOf(c) != null)
                {
                    Say(c);
                    continue;
                }

                var words = info?.Label is { } label ? label : (store.Ui[c].Flags & UiFlags.Content) != 0 ? default : store.TextChars(c);
                if (length + words.Length > _said.Length)
                {
                    Array.Resize(ref _said, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(length + words.Length)));
                }

                words.CopyTo(_said.AsSpan(length));
                length += words.Length;
            }
        }
    }

    bool SaysOtherwise(int id)
    {
        for (int c = store.Tree.FirstChild(id); c != 0; c = store.Tree.NextSibling(c))
        {
            if ((store.Ui[c].Flags & UiFlags.Content) != 0 || store.AccessOf(c) is { } info && (info.Unheard || info.Label != null) || SaysOtherwise(c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><paramref name="raw"/> as a name, whitespace collapsed and trimmed: <paramref name="was"/> if it is the same.</summary>
    string Name(string? was, ReadOnlySpan<char> raw) => Collapse(raw) is { IsEmpty: false } text ? Keep(was, text) : "";

    /// <summary><paramref name="raw"/> with whitespace collapsed and trimmed, until the next call.</summary>
    ReadOnlySpan<char> Collapse(ReadOnlySpan<char> raw)
    {
        var text = raw.Trim();
        if (text.IsEmpty)
        {
            return default;
        }

        if (_collapsed.Length < text.Length)
        {
            _collapsed = new char[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)text.Length)];
        }

        int n = 0;
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (space)
            {
                _collapsed[n++] = ' ';
            }

            space = false;
            _collapsed[n++] = c;
        }
        return _collapsed.AsSpan(0, n);
    }

    /// <summary>What an app says of a node and then what its control does: <paramref name="was"/> if it is the same.</summary>
    string Joined(string? was, ReadOnlySpan<char> app, string part)
    {
        var between = app[^1] is '.' or '!' or '?' or ':' or ';' or ',' ? " " : ", ";
        int length = app.Length + between.Length + part.Length;
        if (_told.Length < length)
        {
            _told = new char[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)length)];
        }

        app.CopyTo(_told);
        between.CopyTo(_told.AsSpan(app.Length));
        part.CopyTo(_told.AsSpan(app.Length + between.Length));
        return Keep(was, _told.AsSpan(0, length));
    }

    static string Keep(string? was, ReadOnlySpan<char> now) => was != null && now.SequenceEqual(was) ? was : new string(now);

    /// <summary>The focus, and what live nodes say now.</summary>
    void Finish(Node focused, bool all)
    {
        FocusRecord = -1;
        if (focused.IsAlive && focused.Id < _of.Length && _of[focused.Id] - 1 is var f and >= 0 && Records[f].Node == focused)
        {
            FocusRecord = f;
        }

        int kept = 0;
        for (int i = 0; i < _liveCount; i++)
        {
            int rec = _live[i];
            ref var r = ref Records[rec];
            if (r.Seen == 0 || !r.Listening || r.HeardAt == Pass)
            {
                continue;
            }

            if (r.Live == LiveRegion.Off)
            {
                r.Listening = false;
                continue;
            }
            r.HeardAt = Pass;
            _live[kept++] = rec;
            Hear(rec, all);
        }
        _liveCount = kept;
    }

    /// <summary>
    /// A live node's text: its name, or the names inside it. A change since the last update is to be announced, and so is a node
    /// that appeared with text, as AccessKit's adapters do, unless the whole tree is new or was under a dialog until now.
    /// </summary>
    void Hear(int rec, bool all)
    {
        int length = 0;
        ref var r = ref Records[rec];
        ReadOnlySpan<char> text = r.Name;
        if (text.IsEmpty)
        {
            Within(rec);
            text = _name.AsSpan(0, length);
        }
        if (r.LiveText != null && text.SequenceEqual(r.LiveText))
        {
            return;
        }

        bool said = r.LiveText != null || !all && !text.IsEmpty;
        r.LiveText = text.ToString();
        if (said)
        {
            (Heard ??= new()).Add((r.LiveText, r.Live));
        }

        void Within(int at)
        {
            ref readonly var p = ref Records[at];
            for (int k = p.Kids; k < p.Kids + p.KidCount; k++)
            {
                int kid = KidRecord(k);
                var name = Records[kid].Name;
                if (name.Length > 0)
                {
                    if (length + 1 + name.Length > _name.Length)
                    {
                        Array.Resize(ref _name, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(length + 1 + name.Length)));
                    }

                    if (length > 0)
                    {
                        _name[length++] = ' ';
                    }

                    name.CopyTo(_name.AsSpan(length));
                    length += name.Length;
                }
                Within(kid);
            }
        }
    }

    /// <summary>The tree as objects, for tools and tests: made now, from the records.</summary>
    internal AccessTree Snapshot()
    {
        AccessNode? focus = null;
        List<(AccessNode From, Node To)>? actives = null, controls = null;
        Dictionary<Node, AccessNode>? made = null;
        var top = Make(RootRecord, null);
        if (actives != null || controls != null)
        {
            made = new();
            Index(top);
            if (actives != null)
            {
                foreach (var (from, to) in actives)
                {
                    if (made.TryGetValue(to, out var a))
                    {
                        from.ActiveDescendant = a;
                    }
                }
            }

            if (controls != null)
            {
                foreach (var (from, to) in controls)
                {
                    if (made.TryGetValue(to, out var c))
                    {
                        from.Controls = c;
                    }
                }
            }
        }
        return new AccessTree(top, focus, Count);

        void Index(AccessNode n)
        {
            made![n.Node] = n;
            foreach (var c in n.Children)
            {
                Index(c);
            }
        }

        AccessNode Make(int rec, AccessNode? parent)
        {
            ref readonly var r = ref Records[rec];
            var n = new AccessNode(r.Node, r.Role, parent, r.KidCount)
            {
                Name = r.Name,
                Value = r.Value,
                States = r.States,
                Popup = r.Popup,
                Live = r.Live,
                Bounds = r.Bounds,
            };
            n.SetRare(r.Description, r.Placeholder, r.Level, r.Current, r.Multiselectable, r.Range);
            n.Actions = r.Node.Store.NamedActions(r.Node);
            if (rec == FocusRecord)
            {
                focus = n;
            }

            if (_actives != null && ActiveOf(rec) is { IsAlive: true } to)
            {
                (actives ??= new()).Add((n, to));
            }

            if (_controlled != null && ControlledBy(rec) is { IsAlive: true } target)
            {
                (controls ??= new()).Add((n, target));
            }

            for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
            {
                n.Add(Make(KidRecord(k), n));
            }

            return n;
        }
    }
}
