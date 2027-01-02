namespace Iodine.CSUI;

public sealed partial class SelectableList<TKey>
{
    /// <summary>What only a list with <see cref="RowMenu"/> or <see cref="SelectOnRemoval"/> keeps.</summary>
    sealed class Extras
    {
        public Func<TKey, NativeMenu?>? RowMenu;

        /// <summary>What every row's node has for its menu.</summary>
        public Func<NativeMenu?>? Opens;

        /// <summary>Opens the focused item's menu once its row, which was out of view, is laid out; and how many more frames it waits.</summary>
        public FrameCallback? Waits;
        public int Frames;

        /// <summary>What last asked for a menu in the list.</summary>
        public PointerKind By;
        public bool SelectsOnRemoval;

        /// <summary>The first item selected that is in the list, and where it was, when <see cref="Noted"/>.</summary>
        public TKey First = default!;
        public int At;
        public bool Noted;

        /// <summary>The items around the first one selected in a tree, the nearest first.</summary>
        public List<TKey>? Around;
    }

    /// <summary>
    /// While something in the list is selected, notes where. Once all of it has been removed, selects what is in its place.
    /// </summary>
    /// <param name="c">The items.</param>
    /// <param name="heir">The item that has just taken focus from one that went, or -1.</param>
    void FollowRemoval(IKeyedCollection<TKey> c, int heir)
    {
        var x = _extras!;
        var selected = Selected;
        if (selected.Count > 0)
        {
            (x.At, x.Noted) = (selected.IndexAt(0), true);
            x.First = c.KeyAt(x.At);
            NoteAround(x, c);
            return;
        }

        if (!x.Noted)
        {
            return;
        }

        x.Noted = false;
        using (Reactive.UntrackScope())
        {
            if (!Selection.Keys.HoldsUntracked(x.First) || StartedOver || IsHidden(x, c))
            {
                return;
            }

            var details = new ChangeDetails(ChangeReason.Missing);
            int at = heir >= 0 ? heir : Nearby(c, x.At);
            if (at >= 0)
            {
                Selection.Replace(c.KeyAt(at), ref details);
            }
            else
            {
                Selection.Clear(ref details);
            }
        }
    }

    static void NoteAround(Extras x, IKeyedCollection<TKey> c)
    {
        if (c is not ITreeRows<TKey> tree)
        {
            return;
        }

        var around = x.Around ??= new List<TKey>();
        around.Clear();
        for (int i = tree.ParentAt(x.At); i >= 0; i = tree.ParentAt(i))
        {
            around.Add(c.KeyAt(i));
        }
    }

    /// <summary>Whether what was selected only doesn't show: a filter leaves some of it out, or a branch around it has collapsed.</summary>
    bool IsHidden(Extras x, IKeyedCollection<TKey> c)
    {
        if (c is FilteredCollection<TKey> { Source: var all })
        {
            foreach (var key in Selection.Keys.Keys)
            {
                if (all.IndexOf(key) >= 0)
                {
                    return true;
                }
            }
        }

        if (c is ITreeRows<TKey> tree)
        {
            foreach (var key in x.Around!)
            {
                if (c.IndexOf(key) is var at and >= 0)
                {
                    return tree.HasChildrenAt(at) && !tree.IsExpanded(key);
                }
            }
        }

        return false;
    }
}
