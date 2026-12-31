namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>What Android is told of the tree besides what AccessKit passes on. The other platforms have no use for it, and it isn't made there.</summary>
    sealed partial class AccessBridge
    {
        readonly Dictionary<Node, AccessScroll> _scrolls = [];
        readonly Dictionary<Node, string[]> _named = [];
        AccessNews? _news;
        uint _offered;

        /// <summary>The editor whose text was selected for assistive technology: Android already took the selection for done, wherever it ended.</summary>
        Node _selected;

        void Forget()
        {
            _scrolls.Clear();
            _named.Clear();
        }

        /// <summary>Whether a view scrolled since it was last told of. Its record says nothing of that.</summary>
        bool ScrollChanged(Node node) => _news is not null && _scrolls.TryGetValue(node, out var was) && ScrollOf(node.Id) is { } now && now != was;

        /// <summary>
        /// Whether a node offers its actions by other names than it was last told with. The names are asked for, not kept in
        /// the node's record: iOS asks as the person does, but Android's main thread can't wait for the app's.
        /// </summary>
        /// <param name="which">Where to put the nodes that do, or <see langword="null"/> to stop at the first.</param>
        bool NamesChanged(List<Node>? which)
        {
            bool any = false;
            foreach (var (node, was) in _named)
            {
                if (node.IsAlive && !window._store.NamedActions(node).SequenceEqual(was))
                {
                    any = true;
                    if (which is null)
                    {
                        return true;
                    }

                    which.Add(node);
                }
            }

            return any;
        }

        /// <summary>Push what no record's change led to: other names for actions, and a selection as it came out.</summary>
        void Renew(AccessKitUpdate update, AccessRecords tree, float scale, Size size)
        {
            List<Node> due = [];
            NamesChanged(due);
            if (_selected.IsAlive && tree.RecordOf(_selected) is >= 0 and var rec && tree.FieldRuns(rec).DescribedAt != _writes)
            {
                due.Add(_selected);
            }

            _selected = default;
            foreach (var node in due)
            {
                if (tree.RecordOf(node) is >= 0 and var at)
                {
                    update.Push(Id(node), Describe(update, tree, at, at == tree.RootRecord, scale, size));
                }
                else
                {
                    _named.Remove(node);
                }
            }
        }

        AccessScroll? ScrollOf(int id)
        {
            var store = window._store;
            ref readonly var style = ref store.Tree.StyleOf(id);
            if (!LayoutTree.IsScrollContainer(style))
            {
                return null;
            }

            ref readonly var box = ref store.Tree.Box(id);
            var content = store.WholeContent(id);
            var at = store.WholeOffset(id, store.Tree.ClampScroll(id, store.ScrollOf(id)));
            float across = style.OverflowX == Overflow.Scroll ? MathF.Max(0, content.Width - box.Width) : 0;
            float down = style.OverflowY == Overflow.Scroll ? MathF.Max(0, content.Height - box.Height) : 0;
            bool rightToLeft = store.Tree.IsRightToLeft(id);
            return new AccessScroll(across == 0 ? 0 : rightToLeft ? across + at.X : at.X, down == 0 ? 0 : at.Y, across, down, rightToLeft);
        }

        AccessFacts Facts(AccessRecords tree, int rec, bool root, Size size, AccessScroll? scroll)
        {
            ref readonly var n = ref tree.Records[rec];
            var store = window._store;
            var node = n.Node;
            int id = node.Id;
            var kids = n.KidCount == 0 ? [] : new ulong[n.KidCount];
            for (int i = 0; i < kids.Length; i++)
            {
                kids[i] = Id(tree.Kids[n.Kids + i]);
            }

            string[] named = root || store.NamedActions(node) is not { Count: > 0 } names ? [] : [.. names];
            if (named.Length > 0 || store.AccessOf(id)?.Named is { Count: > 0 })
            {
                _named[node] = named;
            }

            if (scroll is { } at)
            {
                _scrolls[node] = at;
            }

            bool editor = IsEditor(node);
            var (setSize, setIndex) = InSet(tree, n);
            return new AccessFacts(Id(node), n.Role == Role.ComboBox && editor ? AccessKit.RoleEditableComboBox : RoleOf(n.Role))
            {
                Traits = TraitsOf(n, editor, editor && !store.LineChars(store.EditorRef(id).Line).IsEmpty,
                    editor && store.EditorRef(id).Anchor != store.EditorRef(id).Caret, store.Tree.StyleOf(id).ClipsContent),
                Bounds = root ? new Bounds(0, 0, size.Width, size.Height) : n.Bounds,
                Kids = kids,
                Name = n.Name,
                Value = n.Value,
                Placeholder = n.Placeholder,
                Description = n.Description,
                Live = (byte)n.Live,
                Actions = _offered,
                Named = named,
                Scroll = scroll,
                SetSize = setSize,
                SetIndex = setIndex,
                Over = root ? null : OverOf(id, tree.Records[n.Parent].Node.Id),
            };
        }

        /// <summary>What a node is or has. A field's label is in the field's states to be drawn by them, but it is the field that is to be filled in or is wrong.</summary>
        static AccessTraits TraitsOf(in AccessRecords.Record n, bool editor, bool hasText, bool selects, bool clips)
        {
            var traits = AccessTraits.None;
            void Note(bool on, AccessTraits trait) => traits |= on ? trait : AccessTraits.None;
            var s = n.States;
            Note((s & AccessStates.Disabled) != 0, AccessTraits.Disabled);
            Note((s & AccessStates.Mixed) != 0, AccessTraits.Mixed);
            Note((s & AccessStates.Expanded) != 0, AccessTraits.Expanded);
            Note((s & AccessStates.Collapsed) != 0, AccessTraits.Collapsed);
            bool filled = n.Role is not (Role.Label or Role.Heading);
            Note(filled && (s & AccessStates.Required) != 0, AccessTraits.Required);
            Note(filled && (s & AccessStates.Invalid) != 0, AccessTraits.Invalid);
            Note((s & AccessStates.Selected) != 0, AccessTraits.Selected);
            Note((s & AccessStates.Horizontal) != 0, AccessTraits.Horizontal);
            Note(n.Multiselectable, AccessTraits.Multiselectable);
            Note(n.Range is not null, AccessTraits.HasRange);
            Note(editor, AccessTraits.Editor);
            Note(hasText, AccessTraits.HasText);
            Note(selects, AccessTraits.HasSelection);
            Note(clips, AccessTraits.Clips);
            return traits;
        }

        /// <summary>How many items a list has whose rows are made as they show, and for what is in such a row which item it is; -1 for neither.</summary>
        (int Size, int Index) InSet(AccessRecords tree, in AccessRecords.Record n)
        {
            var store = window._store;
            int size = -1, index = -1, id = n.Node.Id;
            if (n.Parent < 0)
            {
                return (size, index);
            }

            int holder = tree.Records[n.Parent].Node.Id;
            foreach (var list in store.VirtualLists)
            {
                if (list.Node.Id == id)
                {
                    size = list.ItemCount;
                }
                else if (list.Node.Id == holder)
                {
                    int row = id;
                    while (row != 0 && list.ItemOf(row) < 0 && store.Tree.Parent(row) != holder)
                    {
                        row = store.Tree.Parent(row);
                    }

                    index = list.ItemOf(row);
                }
            }

            return (size, index);
        }

        /// <summary>The bounds of what is drawn over the nodes beside it that a node belongs to and its parent in the tree doesn't, or null: a bar, or what sticks to a scroll view's edge.</summary>
        Bounds? OverOf(int id, int parent)
        {
            var store = window._store;
            for (; id != 0 && id != parent; id = store.Tree.Parent(id))
            {
                if (store.IsLate(id))
                {
                    return store.RestingPlaceOf(id).Drawn;
                }
            }

            return null;
        }
    }
}
