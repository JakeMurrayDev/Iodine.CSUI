using System.Runtime.InteropServices;

namespace Iodine.CSUI;

public sealed partial class SelectableList<TKey>
{
    /// <summary>What only a list with <see cref="RowMenu"/> or <see cref="SelectOnRemoval"/> keeps.</summary>
    sealed class Extras
    {
        public Func<TKey, NativeMenu?>? RowMenu;

        /// <summary>What every row's node has for its menu.</summary>
        public Func<NativeMenu?>? Opens;

        /// <summary>What the menu made last belongs to.</summary>
        public ItemInList? Opened;

        /// <summary>The item whose selection was refused as a secondary press went down on it, when <see cref="HasRefused"/>: its menu isn't to ask again.</summary>
        public TKey Refused = default!;
        public bool HasRefused;

        /// <summary>Opens the focused item's menu once its row, which was out of view, is laid out; and how many more frames it waits.</summary>
        public FrameCallback? Waits;
        public int Frames;

        /// <summary>What the list notes to follow removals, when it does.</summary>
        public Chosen? Chosen;
    }

    /// <summary>What was selected in the list when it was last looked at, which the next change of the items is held against.</summary>
    sealed class Chosen
    {
        /// <summary>The versions of the items and of the selection this was noted at.</summary>
        public int Items, Selection;

        /// <summary>The items selected that were in the list.</summary>
        public readonly List<TKey> Held = [];

        /// <summary>The place of the first of them.</summary>
        public readonly Place First = new();

        /// <summary>Whether focus went since then from one of them, which has gone, to what is in its place (<see cref="SelectableList{TKey}.Focus()"/>).</summary>
        public bool HasMoved;

        /// <summary>In a tree, the items around those in <see cref="Held"/>, each with its index and its own parent here, or -1; and which of them each is in.</summary>
        public List<(TKey Key, int At, int Up)>? Branches;
        public List<int>? In;

        /// <summary>The other lists shown that share the selection, while the list looks for what has gone.</summary>
        public List<SelectableList<TKey>>? Others;
    }

    /// <summary>
    /// Takes what has gone from the list out of the selection. If nothing else is selected then, selects what is in its place.
    /// </summary>
    /// <param name="c">The items.</param>
    /// <param name="over">Whether the list shows another thing since it was last looked at.</param>
    /// <param name="leads">Whether an item selected that has gone had focus, so that what is selected next is what has focus now.</param>
    /// <param name="at">The item that has focus now, or -1 where nothing is in the place of the one that had it.</param>
    void FollowRemoval(IKeyedCollection<TKey> c, bool over, bool leads, int at)
    {
        var x = _extras!.Chosen!;
        var selected = Selected;
        int stay = selected.Count;
        x.HasMoved = false;
        using (Reactive.UntrackScope())
        {
            int items = ItemsVersion;
            bool changed = items != x.Items;
            x.Items = items;
            if (changed && x.Held.Count > 0 && (over || FindGone(x, c, stay)))
            {
                x.Selection = -1;
                if (!over && x.Held.Count > 0)
                {
                    bool all = x.Held.Count == Selection.Keys.Keys.Length;
                    int next = !all ? -1 : leads ? at : x.First.Find(c);
                    var details = new ChangeDetails(ChangeReason.Missing);
                    Selection.Drop(CollectionsMarshal.AsSpan(x.Held), next >= 0, next >= 0 ? c.KeyAt(next) : default!, ref details);
                    stay = selected.Count;
                }
            }

            int chosen = Selection.Keys.Version;
            bool same = x.Selection == chosen && x.Held.Count == stay;
            if (!changed && same)
            {
                return;
            }

            x.Selection = chosen;
            if (!same)
            {
                x.Held.Clear();
                for (int i = 0; i < stay; i++)
                {
                    x.Held.Add(c.KeyAt(selected.IndexAt(i)));
                }
            }

            if (stay > 0)
            {
                x.First.Note(this, selected.IndexAt(0));
                NoteBranches(x, c);
            }
        }
    }

    /// <summary>
    /// Leaves in <see cref="Chosen.Held"/> the items that have gone: that are still selected and neither in the list, nor left out by
    /// its filter, nor in a branch that has collapsed, nor in another list with this selection. Returns whether it had to look.
    /// </summary>
    bool FindGone(Chosen x, IKeyedCollection<TKey> c, int stay)
    {
        var held = CollectionsMarshal.AsSpan(x.Held);
        var chosen = Selection.Keys;
        bool same = x.Selection == chosen.Version;
        if (same && held.Length == stay && held.Length == chosen.Keys.Length)
        {
            return false;
        }

        foreach (var holder in _root.Store.RowHolders)
        {
            if (holder is SelectableList<TKey> other && other != this && other.Selection == Selection)
            {
                (x.Others ??= []).Add(other);
            }
        }

        int gone = 0;
        for (int i = 0; i < held.Length; i++)
        {
            var key = held[i];
            if ((same || chosen.HoldsUntracked(key)) && (stay == 0 || c.IndexOf(key) < 0) && !IsHidden(x, c, i) && !IsInAnother(x, key))
            {
                held[gone++] = key;
            }
        }

        x.Held.RemoveRange(gone, held.Length - gone);
        x.Others?.Clear();
        return true;
    }

    /// <summary>Whether an item selected only doesn't show: a filter leaves it out, or a branch around it has collapsed.</summary>
    static bool IsHidden(Chosen x, IKeyedCollection<TKey> c, int held)
    {
        if (c is FilteredCollection<TKey> && IsLeftOut(ref c, x.Held[held]))
        {
            return true;
        }

        if (c is ITreeRows<TKey> tree)
        {
            for (int i = x.In![held]; i >= 0; i = x.Branches![i].Up)
            {
                var around = x.Branches![i].Key;
                if (c.IndexOf(around) is var at and >= 0)
                {
                    return tree.HasChildrenAt(at) && !tree.IsExpanded(around);
                }
            }
        }

        return false;
    }

    /// <summary>Whether a filter leaves an item out, or one that what it filters has. Gives the collection under them all if none does.</summary>
    static bool IsLeftOut(ref IKeyedCollection<TKey> c, TKey key)
    {
        while (c is FilteredCollection<TKey> { Source: var all })
        {
            if (all.IndexOf(key) >= 0)
            {
                return true;
            }

            c = all;
        }

        return false;
    }

    static bool IsInAnother(Chosen x, TKey key)
    {
        for (int i = 0; x.Others is { } others && i < others.Count; i++)
        {
            var c = others[i].Collection;
            if (c.IndexOf(key) >= 0 || IsLeftOut(ref c, key))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Notes what is around each item selected in a tree, as a branch that collapses hides the items in it and one that is deleted removes them.</summary>
    static void NoteBranches(Chosen x, IKeyedCollection<TKey> c)
    {
        while (c is FilteredCollection<TKey> { Source: var all })
        {
            c = all;
        }

        if (c is not ITreeRows<TKey> tree)
        {
            return;
        }

        var around = x.Branches ??= [];
        var of = x.In ??= [];
        around.Clear();
        of.Clear();
        int last = -1;
        foreach (var key in x.Held)
        {
            last = Branch(around, tree, c, tree.ParentAt(c.IndexOf(key)), last);
            of.Add(last);
        }
    }

    /// <summary>Where the item at an index is in <paramref name="around"/>, added with those around it. What it shares with the last one is there.</summary>
    static int Branch(List<(TKey Key, int At, int Up)> around, ITreeRows<TKey> tree, IKeyedCollection<TKey> c, int at, int last)
    {
        if (at < 0)
        {
            return -1;
        }

        for (int i = last; i >= 0; i = around[i].Up)
        {
            if (around[i].At == at)
            {
                return i;
            }
        }

        int up = Branch(around, tree, c, tree.ParentAt(at), last);
        around.Add((c.KeyAt(at), at, up));
        return around.Count - 1;
    }
}
