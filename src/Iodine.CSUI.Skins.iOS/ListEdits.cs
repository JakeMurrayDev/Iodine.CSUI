using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>What the rows of one section share while they are deleted and moved.</summary>
internal sealed class ListEdits<T>(Node group, Func<IReadOnlyList<T>> items, Func<T, Node> build, Func<bool>? editing, Action<T>? onDelete, Action<int, int>? onMove,
    ListLook look, bool mirrored)
    where T : notnull
{
    /// <summary>How large UIKit draws the minus sign and the lines at the usual text size.</summary>
    const float Minus = 19.67f, Lines = 27;

    /// <summary>How much larger they are at the text's size: they grow with it, and less at the accessibility sizes, as measured at each.</summary>
    static float Grown => Preferences.TextScale is var scale && scale < 1.5f ? Math.Max(0.83f, scale) : scale * (scale < 2 ? 0.775f : 0.615f);

    /// <summary>How far a row's content goes aside for its minus sign and for its lines.</summary>
    static float Shift => 14.33f + 25.67f * Grown;

    static float Handle => 14 + Lines * Grown;

    /// <summary>How near to an end of what shows of the page the finger makes it scroll, in points, and how fast at the end itself, in points a second.</summary>
    const float Near = 60, Fastest = 720;

    static readonly SpringOptions Settle = new(435, 41.7f, 1, 0.2f);

    /// <summary>The items while one of them is dragged, or <see langword="null"/>. They may change under the finger.</summary>
    readonly Signal<IReadOnlyList<T>?> _all = Signal<IReadOnlyList<T>?>(null);

    /// <summary>The place of the row that is dragged, where it would go, and how far down the group it is drawn.</summary>
    readonly Signal<int> _from = Signal(-1), _to = Signal(-1);
    readonly Signal<float> _top = Signal(0f);

    readonly Dictionary<T, int> _places = [];

    /// <summary>The items in the order they were last placed in, and the row of each. What else is beside a row, such as the popup that follows it, isn't one.</summary>
    IReadOnlyList<T> _placed = [];
    readonly Dictionary<T, Node> _rows = [];

    /// <summary>Where each row begins, and where the last one ends.</summary>
    readonly List<float> _tops = [];

    /// <summary>What is dragged, how high its row is, which finger has it, where that is in the window, and how far down the row it took it.</summary>
    T? _dragged;
    float _height, _finger, _grip;
    byte _pointer;

    /// <summary>What scrolls the group, whether the finger is near enough to one of its ends to scroll it, and how fast.</summary>
    Node _view;
    readonly Signal<bool> _scrolls = Signal(false);
    float _speed;

    /// <summary>1 while the rows are edited, and in between as they turn.</summary>
    Animated<float>? _aside;

    public Node Rows()
    {
        if (editing is not null)
        {
            _aside = Spring(() => editing() ? 1f : 0, Settle);
        }

        group.Relative().For(items, Row);
        return onMove is null ? group : group.Show(() => _all.Value is not null, Lifted);
    }

    int IndexOf(T item)
    {
        var all = items();
        for (int i = 0; i < all.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(all[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    Node Row(T item)
    {
        var parts = new RowParts();
        var row = Provide(ListLook.Parts, parts, () => build(item));
        var swipe = parts.Swipe ?? (onDelete is null ? null
            : new RowSwipe(row, () => new IosSwipeAction[] { new(IosStrings.Delete, () => onDelete(item)) { Destructive = true } }, null, true, look, mirrored));
        Edited(row, swipe is null ? null : swipe.Reveal, item, parts.HasEnd);
        if (onMove is not null)
        {
            Movable(row, item);
        }

        return row;
    }

    /// <summary>Gives a row what it shows while the list is edited.</summary>
    void Edited(Node row, Action? delete, T item, bool parted)
    {
        if (_aside is not { } aside)
        {
            return;
        }

        var content = row.Role(Role.ListItem).FirstChild;
        if (delete is not null)
        {
            content.Ps(() => look.Pad + aside.Value * Shift);
            content.Show(() => aside.Value > 0, () => Div().Absolute().Top(0).Bottom(0).Start(look.Pad).W(static () => 24 * Grown).FlexRow().ItemsCenter().JustifyCenter().HitOutset(10, 10)
                .Opacity(() => Math.Clamp(aside.Value, 0, 1)).Label(IosStrings.Delete).OnClick(_ => delete())
                .Child(Ios.Capsule(Div().FlexNone().Size(static () => Minus * Grown).FlexRow().ItemsCenter().JustifyCenter().Bg(IosColors.SystemRed).TextColor(Rgba.White))
                    .Child(Svg(ScreenGlyphs.Minus).Size(static () => Minus * Grown))));
        }

        if (onMove is not null)
        {
            content.Pe(() => look.Pad + aside.Value * Handle);
            content.Show(() => aside.Value > 0, () => Div().Absolute().Top(0).Bottom(0).End(look.Pad - 10).W(static () => 17 + Lines * Grown).FlexRow().ItemsCenter().JustifyCenter()
                .Opacity(() => Math.Clamp(aside.Value, 0, 1)).Label(IosStrings.Reorder).OnPan(e => Dragged(e, item), Orientation.Vertical).Role(Role.Image)
                .Child(Svg(ScreenGlyphs.Lines).Size(static () => Lines * Grown).TextColor(IosColors.TertiaryLabel)));
            if (parted)
            {
                content.Show(() => aside.Value > 0, () => Div().Absolute().Top(0).Bottom(0).W(1).Bg(static t => t.Border)
                    .Bind(() => look.Pad + 5 + Lines * Grown, static (n, end) => n.End(end))
                    .Opacity(() => Math.Clamp(aside.Value, 0, 1)).PointerPassThrough());
            }
        }
    }

    /// <summary>
    /// The row under the finger, built once more over the others, whose place it leaves empty. It goes when its item does, or
    /// when the rows are no longer edited, and follows its item if others come and go around it.
    /// </summary>
    Node Lifted()
    {
        var item = _dragged!;
        var parts = new RowParts();
        var row = Provide(ListLook.Parts, parts, () => build(item));
        Edited(row, parts.Swipe is null && onDelete is null ? null : static () => { }, item, parts.HasEnd);
        Effect(() =>
        {
            var all = items();
            bool edited = editing!();
            _ = group.WindowBounds();
            using (UntrackScope())
            {
                Changed(edited ? all : []);
            }
        });
        Effect(() =>
        {
            if (_scrolls.Value)
            {
                EveryFrame(Scroll);
            }
        });
        return row.Absolute().Start(0).End(0).Top(0).AccessibilityHidden().Inert().Bg(IosColors.TertiarySystemGroupedBackground)
            .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.18f), new(0, 4), 18, 0)).Transform(() => Transform.Translate(0, _top.Value));
    }

    void Movable(Node row, T item)
    {
        _rows[item] = row;
        OnCleanup(() =>
        {
            if (_rows.TryGetValue(item, out var now) && now == row)
            {
                _rows.Remove(item);
            }
        });
        row.OnAccessAction(() => IndexOf(item) > 0 ? IosStrings.MoveUp : null, () => Move(item, -1));
        row.OnAccessAction(() => IndexOf(item) is >= 0 and var at && at < items().Count - 1 ? IosStrings.MoveDown : null, () => Move(item, 1));
        row.OnKeyDown(e =>
        {
            if (e.Modifiers != Modifiers.Alt || e.Key is not (Key.Up or Key.Down))
            {
                return false;
            }

            Move(item, e.Key == Key.Up ? -1 : 1);
            return true;
        });
        var aside = Spring(() => Aside(item), Settle);
        row.Transform(() => Transform.Translate(0, _all.Value is null ? 0 : aside.Value))
            .Opacity(() => _all.Value is not null && EqualityComparer<T>.Default.Equals(item, _dragged) ? 0 : 1);
    }

    /// <summary>How far a row makes way for the one that is dragged.</summary>
    float Aside(T item)
    {
        int from = _from.Value, to = _to.Value;
        if (_all.Value is null || !_places.TryGetValue(item, out int at))
        {
            return 0;
        }

        return at > from && at <= to ? -_height : at < from && at >= to ? _height : 0;
    }

    void Move(T item, int by)
    {
        int at = IndexOf(item), to = at + by;
        if (at >= 0 && to >= 0 && to < items().Count)
        {
            onMove!(at, to);
        }
    }

    bool Dragged(PanEvent e, T item)
    {
        if (e.Phase == PanPhase.Began ? _all.Peek() is not null : e.PointerId != _pointer)
        {
            return false;
        }

        _finger = e.Position.Y;
        switch (e.Phase)
        {
            case PanPhase.Began:
                return Take(e, item);
            case PanPhase.Changed when _all.Peek() is null:
                break;
            case PanPhase.Changed:
                if (Follow())
                {
                    Haptics.Answer(e.Pointer, Haptic.Selection);
                }

                Steer();

                break;
            default:
                Drop(moves: e.Phase == PanPhase.Ended);
                break;
        }

        return true;
    }

    bool Take(PanEvent e, T item)
    {
        var all = items();
        Place(all);
        Measure();
        if (!_places.TryGetValue(item, out int at) || at + 1 >= _tops.Count)
        {
            return false;
        }

        (_dragged, _pointer, _height, _view) = (item, e.PointerId, _tops[at + 1] - _tops[at], group.Parent);
        while (_view.IsAlive && !_view.Style.Scrolls)
        {
            _view = _view.Parent;
        }

        _grip = InGroup(_finger - e.Moved.Y) - _tops[at];
        Haptics.Answer(e.Pointer, Haptic.LightImpact);
        using (BatchScope())
        {
            (_from.Value, _to.Value, _all.Value) = (at, at, all);
            Follow();
        }

        return true;
    }

    /// <summary>The items or the group's place have changed under the finger.</summary>
    void Changed(IReadOnlyList<T> all)
    {
        Place(all);
        if (!_places.ContainsKey(_dragged!))
        {
            Drop(moves: false);
            return;
        }

        using (BatchScope())
        {
            _all.Value = all;
            Follow();
        }
    }

    void Place(IReadOnlyList<T> all)
    {
        _placed = all;
        _places.Clear();
        for (int i = 0; i < all.Count; i++)
        {
            _places.TryAdd(all[i], i);
        }
    }

    void Measure()
    {
        _tops.Clear();
        float top = 0;
        for (int i = 0; i < _placed.Count; i++)
        {
            _tops.Add(top);
            top += _rows.TryGetValue(_placed[i], out var row) && row.IsAlive ? row.Layout.Height : 0;
        }

        _tops.Add(top);
    }

    /// <summary>How far down the group a place in the window is.</summary>
    float InGroup(float y)
    {
        using var untracked = UntrackScope();
        var box = group.WindowBounds().Box;
        return box.Height <= 0 ? 0 : (y - box.Y) * group.Layout.Height / box.Height;
    }

    /// <summary>Puts the row under the finger, and returns whether it would go to another place than before.</summary>
    bool Follow()
    {
        Measure();
        int last = _tops.Count - 2;
        if (_all.Peek() is null || !_places.TryGetValue(_dragged!, out int from) || from > last)
        {
            return false;
        }

        float top = Math.Clamp(InGroup(_finger) - _grip, 0, Math.Max(0, _tops[last + 1] - _height)), middle = top + _height / 2;
        int to = 0, before = _to.Peek();
        while (to < last && middle > _tops[to + 1])
        {
            to++;
        }

        using (BatchScope())
        {
            (_top.Value, _from.Value, _to.Value) = (top, from, to);
        }

        return to != before;
    }

    /// <summary>Says how fast the page scrolls for where the finger is: faster the nearer it is to the end of what the bars leave clear.</summary>
    void Steer()
    {
        _speed = 0;
        if (_view.IsAlive)
        {
            using var untracked = UntrackScope();
            var view = _view.WindowBounds().Box;
            var clear = _view.Style.Padding;
            float above = view.Y + clear.Top + Near - _finger, below = _finger - (view.Bottom - clear.Bottom - Near);
            _speed = Fastest * (below > 0 ? Math.Min(1, below / Near) : above > 0 ? -Math.Min(1, above / Near) : 0);
        }

        _scrolls.Value = _speed != 0;
    }

    /// <summary>Scrolls the page under the finger, until the end of the group shows. The row stays with the finger, as it follows where the group is.</summary>
    void Scroll(TimeSpan since)
    {
        using var untracked = UntrackScope();
        var (view, all) = (_view.WindowBounds().Box, group.WindowBounds().Box);
        var (clear, state) = (_view.Style.Padding, _view.ScrollState());
        float left = _speed > 0 ? Math.Max(0, all.Bottom - (view.Bottom - clear.Bottom)) : Math.Min(0, all.Y - (view.Y + clear.Top));
        float by = _speed * (float)since.TotalSeconds, to = Math.Clamp(state.Offset.Y + (_speed > 0 ? Math.Min(by, left) : Math.Max(by, left)), 0, state.Range.Height);
        if (to != state.Offset.Y)
        {
            _view.ScrollTo(new(state.Offset.X, to));
        }
    }

    void Drop(bool moves)
    {
        _scrolls.Value = false;
        if (_all.Peek() is null)
        {
            return;
        }

        int to = Math.Min(_to.Peek(), _places.Count - 1);
        moves &= _places.TryGetValue(_dragged!, out int from) && to >= 0 && to != from;
        using var batch = BatchScope();
        (_all.Value, _from.Value, _to.Value, _dragged) = (null, -1, -1, default);
        if (moves)
        {
            onMove!(from, to);
        }
    }
}
