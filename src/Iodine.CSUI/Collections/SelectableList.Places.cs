namespace Iodine.CSUI;

public sealed partial class SelectableList<TKey>
{
    /// <summary>
    /// Where an item is, told by the keys around it: once it has gone from the list, they say what is in its place. It is the
    /// nearest of those that followed it that is still there, or else of those that went before it. Focus and what is selected go by
    /// the same rule, so they come to the same item.
    /// </summary>
    /// <remarks>
    /// <para>Nothing else says where the others were once the items have changed, and an index doesn't: with two gone from above
    /// it too, or three come, another item has it.</para>
    /// <para>The keys of the sixteen on each side are kept, then of six ever farther ones up to the last, so a long list costs what
    /// a short one does. Where all sixteen went at once on both sides, the place is that of a farther one that followed.</para>
    /// </remarks>
    sealed class Place
    {
        /// <summary>How many items on each side are kept, and how many are left on a side before they are noted anew as the place moves.</summary>
        const int Near = 16, Least = 8;

        /// <summary>How many farther ones are kept on each side.</summary>
        const int Far = 6;

        /// <summary>The items from <see cref="_from"/> up to <see cref="_to"/>, then the farther ones that follow, then the farther ones before, each nearest first.</summary>
        TKey[] _keys = [];
        int _from, _to, _after, _before;

        /// <summary>The <see cref="ItemsVersion"/> the keys were noted at.</summary>
        int _items;

        /// <summary>The run of selected items around the place, between two that stay or an end, and the versions of the items and the selection it was found at.</summary>
        int _runFrom, _runTo, _runItems, _runChosen;

        /// <summary>The nearest item that isn't selected, when <see cref="_hasStay"/>, where all the near ones are selected and go with it: one that follows, or else one before.</summary>
        TKey _stay = default!;
        bool _hasStay, _stayFollows;

        /// <summary>The index it had.</summary>
        public int At { get; private set; } = -1;

        public void Forget() => (At, _items) = (-1, 0);

        /// <summary>Notes the item at an index, and those around it unless they are noted already.</summary>
        public void Note(SelectableList<TKey> list, int at)
        {
            var c = list.Collection;
            int items = list.ItemsVersion, count = c.Count;
            At = at;
            if (items != _items || at < _from || at >= _to || _from > 0 && at - _from < Least || _to < count && _to - at <= Least)
            {
                _items = items;
                Take(c, at, count);
            }

            NoteRun(list, c, at, count);
        }

        void Take(IKeyedCollection<TKey> c, int at, int count)
        {
            (_from, _to) = (Math.Max(0, at - Near), Math.Min(count, at + Near + 1));
            int follow = count - 1 - at, k = _to - _from;
            (_after, _before) = (follow > Near ? Far : 0, at > Near ? Far : 0);
            int needed = k + _after + _before;
            if (_keys.Length < needed)
            {
                _keys = new TKey[needed];
            }

            for (int i = 0; i < k; i++)
            {
                _keys[i] = c.KeyAt(_from + i);
            }

            for (int i = 1; i <= _after; i++)
            {
                _keys[k++] = c.KeyAt(at + Away(i, follow));
            }

            for (int i = 1; i <= _before; i++)
            {
                _keys[k++] = c.KeyAt(at - Away(i, at));
            }
        }

        /// <summary>How far away a farther one is, each as many times as far as the one before it, and the last of them at the end of the items on that side.</summary>
        static int Away(int i, int items) => i == Far ? items : (int)(Near * Math.Pow((double)items / Near, (double)i / Far));

        /// <summary>
        /// Where the item is one of many that are selected, and would go with them, notes the nearest that stays unless it is among
        /// the near ones.
        /// </summary>
        /// <remarks>
        /// What stays at the ends of a run of selected items is the same from each of them, so a key held down in a long selection
        /// looks through it once. Nothing stays when every item is selected, which a box over them all has found out already.
        /// </remarks>
        void NoteRun(SelectableList<TKey> list, IKeyedCollection<TKey> c, int at, int count)
        {
            var chosen = list.Selection.Keys;
            _hasStay = false;
            if (list.Selection.Mode != SelectionMode.Multiple || chosen.Keys.Length < 2 || !chosen.HoldsUntracked(_keys[at - _from])
                || OneStays(chosen, at + 1, _to) || _to == count && (_from == 0 || OneStays(chosen, _from, at))
                || chosen.Keys.Length >= count && list.Selected.All == true)
            {
                return;
            }

            if (_runItems != _items || _runChosen != chosen.Version)
            {
                (_runItems, _runChosen, _runFrom, _runTo) = (_items, chosen.Version, at, at);
            }

            if (at <= _runFrom || at >= _runTo)
            {
                int to = NextToStay(list, c, at, 1);
                (_runFrom, _runTo) = (to < count ? at - 1 : NextToStay(list, c, at, -1), to);
            }

            _stayFollows = _runTo < count;
            int stay = _stayFollows ? _runTo : _runFrom;
            if (stay >= 0)
            {
                (_stay, _hasStay) = (c.KeyAt(stay), true);
            }
        }

        bool OneStays(KeySet<TKey> chosen, int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                if (!chosen.HoldsUntracked(_keys[i - _from]))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The nearest enabled item one way from another that isn't selected, or the index past the end. It passes over the run already known.</summary>
        int NextToStay(SelectableList<TKey> list, IKeyedCollection<TKey> c, int from, int by)
        {
            int count = c.Count, i = from + by;
            while (i >= 0 && i < count)
            {
                if (i > _runFrom && i < _runTo)
                {
                    i = by > 0 ? _runTo : _runFrom;
                }
                else if (list.Selection.Keys.HoldsUntracked(c.KeyAt(i)))
                {
                    i = list.SelectOnRemoval ? list.Selected.PastRun(i, by) : i + by;
                }
                else if (c.IsDisabled(i))
                {
                    i += by;
                }
                else
                {
                    break;
                }
            }

            return i;
        }

        /// <summary>The item that is in the place now: the nearest enabled one that followed, or else one before; or -1 where nothing that was around it is left.</summary>
        public int Find(IKeyedCollection<TKey> c)
        {
            if (At < 0)
            {
                return -1;
            }

            int count = c.Count, next = Following(c);
            for (int i = next; i >= 0 && i < count; i++)
            {
                if (!c.IsDisabled(i))
                {
                    return i;
                }
            }

            int before = NearBefore(c);
            if (before < 0 && _hasStay && !_stayFollows)
            {
                before = c.IndexOf(_stay);
            }

            for (int k = _to - _from + _after, end = k + _before; k < end && before < 0; k++)
            {
                before = c.IndexOf(_keys[k]);
            }

            for (int i = before >= 0 ? before : next; i >= 0; i--)
            {
                if (!c.IsDisabled(i))
                {
                    return i;
                }
            }

            return -1;
        }

        int Following(IKeyedCollection<TKey> c)
        {
            for (int i = At + 1; i < _to; i++)
            {
                if (c.IndexOf(_keys[i - _from]) is var near and >= 0)
                {
                    return near;
                }
            }

            if (_hasStay && _stayFollows && c.IndexOf(_stay) is var stay and >= 0)
            {
                return stay;
            }

            for (int k = _to - _from, end = k + _after; k < end; k++)
            {
                if (c.IndexOf(_keys[k]) is var far and >= 0)
                {
                    return NearBefore(c) is var before and >= 0 && before < far ? before + 1 : far;
                }
            }

            return -1;
        }

        int NearBefore(IKeyedCollection<TKey> c)
        {
            for (int i = At - 1; i >= _from; i--)
            {
                if (c.IndexOf(_keys[i - _from]) is var near and >= 0)
                {
                    return near;
                }
            }

            return -1;
        }
    }

    /// <summary>A number that is another one after each change of the items, and so tells whether what was noted of them still holds.</summary>
    /// <remarks>The framework's collections count their changes. For another one a memo does, made the first time.</remarks>
    int ItemsVersion => Collection is ICountsChanges counts ? counts.Changes : (_itemsVersion ??= new LateMemo<int>(CountItems, _under)).Peek();

    int CountItems()
    {
        _ = Collection.Count;
        return ++_itemsCounted;
    }
}

/// <summary>A collection that counts the changes of its items, which then costs no memo more.</summary>
internal interface ICountsChanges
{
    /// <summary>A number that is another one after each change, read without following it.</summary>
    int Changes { get; }
}
