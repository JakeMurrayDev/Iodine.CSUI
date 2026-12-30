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

    static readonly SpringOptions Settle = new(435, 41.7f, 1, 0.2f);

    /// <summary>The place of the row that is dragged, and where it would go; -1 for none.</summary>
    readonly Signal<int> _from = Signal(-1), _to = Signal(-1);

    /// <summary>How far the dragged row is from its place.</summary>
    readonly Animated<float> _moved = new(0);

    /// <summary>Where each row began as the drag did, and where the last one ended.</summary>
    readonly List<float> _tops = [];

    /// <summary>1 while the rows are edited, and in between as they turn.</summary>
    Animated<float>? _aside;

    public Node Rows()
    {
        if (editing is not null)
        {
            _aside = Spring(() => editing() ? 1f : 0, Settle);
        }

        group.Relative().For(items, Row);
        return onMove is null ? group : group.Show(() => _from.Value >= 0, Lifted);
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

    /// <summary>The row under the finger, built once more over the others, whose place it leaves empty.</summary>
    Node Lifted()
    {
        int from = _from.Peek();
        var item = items()[from];
        var parts = new RowParts();
        var row = Provide(ListLook.Parts, parts, () => build(item));
        Edited(row, parts.Swipe is null && onDelete is null ? null : static () => { }, item, parts.HasEnd);
        return row.Absolute().Start(0).End(0).Top(_tops[from]).AccessibilityHidden().Inert().Bg(IosColors.TertiarySystemGroupedBackground)
            .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.18f), new(0, 4), 18, 0)).Transform(() => Transform.Translate(0, _moved.Value));
    }

    void Movable(Node row, T item)
    {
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
        row.Transform(() => Transform.Translate(0, _from.Value < 0 ? 0 : aside.Value))
            .Opacity(() => _from.Value >= 0 && Untrack(() => IndexOf(item)) == _from.Value ? 0 : 1);
    }

    /// <summary>How far a row makes way for the one that is dragged.</summary>
    float Aside(T item)
    {
        int from = _from.Value, to = _to.Value;
        if (from < 0)
        {
            return 0;
        }

        int at = Untrack(() => IndexOf(item));
        float height = _tops[from + 1] - _tops[from];
        return at > from && at <= to ? -height : at < from && at >= to ? height : 0;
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
        switch (e.Phase)
        {
            case PanPhase.Began:
                int at = IndexOf(item);
                if (at < 0)
                {
                    return false;
                }

                Measure();
                _moved.Set(0);
                Haptics.Answer(e.Pointer, Haptic.LightImpact);
                using (BatchScope())
                {
                    (_from.Value, _to.Value) = (at, at);
                }

                Follow(e);
                break;
            case PanPhase.Changed:
                Follow(e);
                break;
            case PanPhase.Ended:
                Drop(moves: true);
                break;
            default:
                Drop(moves: false);
                break;
        }

        return true;
    }

    void Measure()
    {
        _tops.Clear();
        float top = 0;
        int count = items().Count;
        var row = group.FirstChild;
        for (int i = 0; i < count && row.IsAlive; i++, row = row.NextSibling)
        {
            _tops.Add(top);
            top += row.Layout.Height;
        }

        _tops.Add(top);
    }

    void Follow(PanEvent e)
    {
        int from = _from.Peek(), last = _tops.Count - 2;
        if (from < 0)
        {
            return;
        }

        float height = _tops[from + 1] - _tops[from];
        float top = Math.Clamp(_tops[from] + e.Moved.Y, 0, _tops[last + 1] - height), middle = top + height / 2;
        _moved.Set(top - _tops[from]);
        int to = 0;
        while (to < last && middle > _tops[to + 1])
        {
            to++;
        }

        if (to != _to.Peek())
        {
            _to.Value = to;
            Haptics.Answer(e.Pointer, Haptic.Selection);
        }
    }

    void Drop(bool moves)
    {
        int from = _from.Peek(), to = _to.Peek();
        using var batch = BatchScope();
        (_from.Value, _to.Value) = (-1, -1);
        if (moves && from >= 0 && to != from)
        {
            onMove!(from, to);
        }
    }
}
