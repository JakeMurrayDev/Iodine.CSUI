namespace Iodine.CSUI;

/// <summary>
/// The items a native menu bar shows, by the number each has there, from 1. A submenu made as it opens gives back the numbers of what
/// it held last, so that they don't grow with each opening.
/// </summary>
internal sealed class MenuNumbers
{
    readonly List<NativeMenuItem?> _items = new();
    readonly Stack<int> _free = new();
    readonly Dictionary<IntPtr, Menu> _menus = new();

    /// <summary>A native menu: the item whose submenu it is, if that is made as it opens, what it holds and the menus kept apart inside it.</summary>
    sealed class Menu(NativeMenuItem? made)
    {
        public readonly NativeMenuItem? Made = made;
        public readonly List<int> Numbers = new();
        public List<IntPtr>? Inner;
        public bool Open, HasKeys;
    }

    /// <summary>The item with a number, or null if none has it now.</summary>
    public NativeMenuItem? this[int number] => number > 0 && number <= _items.Count ? _items[number - 1] : null;

    /// <summary>How many numbers were ever in use at once, for the tests.</summary>
    public int Highest => _items.Count;

    /// <summary>How many menus are kept apart, for the tests.</summary>
    public int Menus => _menus.Count;

    public void Clear()
    {
        _items.Clear();
        _free.Clear();
        _menus.Clear();
    }

    /// <summary>Keeps a menu's items apart from the others'. <paramref name="outer"/> is the one kept apart that it is in, or 0.</summary>
    public void Keep(IntPtr menu, IntPtr outer, NativeMenuItem? made = null)
    {
        _menus.Add(menu, new Menu(made));
        if (_menus.TryGetValue(outer, out var holder))
        {
            (holder.Inner ??= new()).Add(menu);
        }
    }

    /// <summary>Gives an item a number no other has, in a menu kept apart or in none.</summary>
    public int Add(NativeMenuItem item, IntPtr menu)
    {
        if (_free.TryPop(out int number))
        {
            _items[number - 1] = item;
        }
        else
        {
            _items.Add(item);
            number = _items.Count;
        }

        if (_menus.TryGetValue(menu, out var holder))
        {
            holder.Numbers.Add(number);
        }

        return number;
    }

    /// <summary>The item whose submenu a menu is, if that is made as it opens.</summary>
    public NativeMenuItem? MadeBy(IntPtr menu) => _menus.TryGetValue(menu, out var held) ? held.Made : null;

    /// <summary>Notes that a menu made as it opens has been filled, with items whose keys the system would act on.</summary>
    public void Filled(IntPtr menu)
    {
        if (_menus.TryGetValue(menu, out var held))
        {
            held.HasKeys = true;
        }
    }

    /// <summary>Notes that a menu made as it opens shows, or no longer does.</summary>
    public void Shows(IntPtr menu, bool open)
    {
        if (_menus.TryGetValue(menu, out var held))
        {
            held.Open = open;
        }
    }

    /// <summary>Whether a menu that doesn't show has items with keys from when it did. They are to be taken from it: the next time it says no.</summary>
    public bool LosesKeys(IntPtr menu)
    {
        if (!_menus.TryGetValue(menu, out var held) || held.Open || !held.HasKeys)
        {
            return false;
        }

        held.HasKeys = false;
        return true;
    }

    /// <summary>The numbers of the items in a menu kept apart.</summary>
    public ReadOnlySpan<int> In(IntPtr menu) =>
        _menus.TryGetValue(menu, out var held) ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(held.Numbers) : default;

    /// <summary>Lets go of a menu's items, and of the menus inside it, which are gone.</summary>
    public void Empty(IntPtr menu)
    {
        if (!_menus.TryGetValue(menu, out var held))
        {
            return;
        }

        foreach (int number in held.Numbers)
        {
            _items[number - 1] = null;
            _free.Push(number);
        }

        held.Numbers.Clear();
        if (held.Inner is { } inner)
        {
            held.Inner = null;
            foreach (var gone in inner)
            {
                Remove(gone);
            }
        }
    }

    /// <summary>Lets go of a menu that is gone.</summary>
    public void Remove(IntPtr menu)
    {
        Empty(menu);
        _menus.Remove(menu);
    }
}
