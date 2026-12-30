using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>One row that is swiped aside. Its buttons are built as a swipe begins and freed as the row closes; in between things are only moved.</summary>
internal sealed class RowSwipe
{
    /// <summary>The space around the buttons and between them, and what is left above and below them.</summary>
    const float Gap = 10, Inset = 4;

    /// <summary>
    /// From this height on a row has its actions as circles with the words under them, or as capsules of <see cref="Low"/> where
    /// there is less room; below it the word is beside the picture. No button is higher than these, however high the row.
    /// </summary>
    const float Tall = 60, TallLarge = 66, Round = 50, Low = 60, Plain = 80;

    /// <summary>The text sizes a button's word has. It stays as it is but for one step at the second accessibility size, as UIKit's does.</summary>
    const float Word = 13, WordLarge = 15, LargeFrom = 1.9f;

    /// <summary>How much of the row's width a finger goes for the first action to take the whole of it. UIKit says it nowhere.</summary>
    const float FullShare = 0.6f;

    /// <summary>How fast a finger flicks for its direction to decide, in points a second.</summary>
    const float Flick = 100;

    /// <summary>UIKit's spring for a row that opens and closes by itself, read from its layers: critically damped, 14 a second.</summary>
    static readonly SpringOptions Glide = new(196, 28, 1, 0.2f);

    static readonly SpringOptions Quick = new(700, 53, 1, 0.005f), Closing = new(400, 40, 1, 0.4f);

    readonly Node _row, _content;
    readonly Func<IReadOnlyList<IosSwipeAction>>? _trailing, _leading;
    readonly bool _full, _mirrored;
    readonly ListLook _look;

    /// <summary>Which side shows: 1 the end's actions, -1 the start's, 0 none.</summary>
    readonly Signal<int> _side = Signal(0);

    /// <summary>How far the row is aside, how much of the buttons the first one has taken, and what is left of the height of a row that goes.</summary>
    Animated<float>? _open, _taken, _left;

    /// <summary>How far the row is aside when its buttons show at their own size; 0 before they are laid out.</summary>
    readonly Signal<float> _width = Signal(0f);

    IReadOnlyList<IosSwipeAction> _actions = [];
    Node _strip;
    float _from;
    bool _held, _dragged, _past, _leaves, _closes, _reveals;
    Action? _pending;

    public RowSwipe(Node row, Func<IReadOnlyList<IosSwipeAction>>? trailing, Func<IReadOnlyList<IosSwipeAction>>? leading, bool full, ListLook look, bool mirrored)
    {
        (_row, _content, _trailing, _leading, _full, _look, _mirrored) = (row, row.FirstChild, trailing, leading, full, look, mirrored);
        row.Role(Role.ListItem).OverflowHidden().Bg(t => _side.Value == 0 ? Rgba.Transparent : _look.Page(t)).OnPan(Panned, Orientation.Horizontal).Show(() => _side.Value != 0, Revealed).NativeContextMenu(Menu);
        if (_content.NextSibling is { IsAlive: true } line)
        {
            line.Opacity(() => _side.Value == 0 ? 1 : 0);
        }

        Offer(leading);
        Offer(trailing);
    }

    void Offer(Func<IReadOnlyList<IosSwipeAction>>? actions)
    {
        const int Most = 4;
        for (int i = 0; actions is not null && i < Most; i++)
        {
            int at = i;
            _row.OnAccessAction(() => actions() is var all && at < all.Count ? all[at].Title : null, () => actions()[at].Run());
        }
    }

    NativeMenu? Menu()
    {
        List<NativeMenuItem> items = [];
        Add(_leading);
        Add(_trailing);
        return items.Count == 0 ? null : new NativeMenu("", [.. items]);

        void Add(Func<IReadOnlyList<IosSwipeAction>>? actions)
        {
            foreach (var action in actions?.Invoke() ?? [])
            {
                var item = NativeMenuItem.Run(action.Title, action.Run);
                items.Add(action.Destructive ? item.Destructive() : item);
            }
        }
    }

    /// <summary>Opens the row at its end by itself, as a press on its minus sign does.</summary>
    public void Reveal()
    {
        _reveals = true;
        _reveals = Begin(1) && _reveals;
    }

    bool Begin(int side)
    {
        if (_side.Peek() != 0)
        {
            return true;
        }

        var actions = (side > 0 ? _trailing : _leading)?.Invoke();
        if (actions is not { Count: > 0 })
        {
            return false;
        }

        _actions = actions;
        (_open ??= new(0)).Set(0);
        (_taken ??= new(0)).Set(0);
        (_past, _leaves, _closes) = (false, false, false);
        _side.Value = side;
        return true;
    }

    /// <summary>How far a way to the right opens the side that shows, or that it would open.</summary>
    float Along(float x, int side) => _mirrored ? x * side : -x * side;

    float RowWidth => _row.Layout.Width;

    bool Panned(PanEvent e)
    {
        switch (e.Phase)
        {
            case PanPhase.Began:
                if (_leaves || e.Pointer == PointerKind.Mouse && PlatformConventions.Current.Platform == PlatformKind.IOS)
                {
                    return false;
                }

                _held = true;
                if (!Begin(Along(e.Moved.X, 1) > 0 ? 1 : -1))
                {
                    _held = false;
                    return false;
                }

                (_dragged, _reveals) = (true, false);
                _open!.Stop();
                _from = _open.Peek();
                Haptics.Expect(e.Pointer, Haptic.MediumImpact);
                Drag(e);
                break;
            case PanPhase.Changed:
                Drag(e);
                break;
            case PanPhase.Ended:
                Drag(e);
                _held = false;
                Released(Along(e.Velocity.X, _side.Peek()));
                break;
            default:
                _held = false;
                Go(0);
                break;
        }

        return true;
    }

    void Drag(PanEvent e)
    {
        float to = Math.Max(0, _from + Along(e.Moved.X, _side.Peek())), width = _width.Peek();
        if (!_full && width > 0 && to > width)
        {
            to = width + Stretched(to - width, RowWidth);
        }

        _open!.Set(to);
        bool past = _full && width > 0 && to > Math.Max(RowWidth * FullShare, width + 2 * Gap);
        if (past != _past)
        {
            _past = past;
            Haptics.Answer(e.Pointer, Haptic.MediumImpact);
            Animate(_taken!, past ? 1 : 0, Quick);
        }
    }

    /// <summary>How far UIKit lets something go that is dragged past where it ends, in what is as long as <paramref name="length"/>.</summary>
    internal static float Stretched(float past, float length) => length <= 0 ? 0 : (1 - 1 / (past * 0.55f / length + 1)) * length;

    void Released(float speed)
    {
        if (_past)
        {
            Do(_actions[0]);
            return;
        }

        float at = _open!.Peek(), width = _width.Peek();
        bool opens = Math.Abs(speed) > Flick ? speed > 0 : at > width / 2;
        Go(opens ? width : 0, speed);
    }

    void Go(float to, float speed = 0)
    {
        if (Preferences.ReduceMotion)
        {
            _open!.Set(to);
        }
        else
        {
            _open!.SpringOn(to, speed, Glide);
        }
    }

    static void Animate(Animated<float> value, float to, SpringOptions spring)
    {
        if (Preferences.ReduceMotion)
        {
            value.Set(to);
        }
        else
        {
            value.SpringTo(to, spring);
        }
    }

    /// <summary>
    /// Does an action. One that takes the row away waits for it to slide out and for its place to close, or for the row to be
    /// freed in another way meanwhile, so that it is always done, and once. A press on a button of a row that is closing does nothing.
    /// </summary>
    void Do(IosSwipeAction action)
    {
        if (_leaves || _open!.Target <= 0)
        {
            return;
        }

        if (!action.Destructive)
        {
            Go(0);
            action.Run();
            return;
        }

        (_leaves, _pending) = (true, action.Run);
        Animate(_taken!, 1, Quick);
        Go(RowWidth);
    }

    void Finish()
    {
        var run = _pending;
        _pending = null;
        run?.Invoke();
    }

    Node Revealed()
    {
        var open = _open!;
        var taken = _taken!;
        var left = _left ??= new(0);
        int side = _side.Peek(), count = _actions.Count;
        float height = _row.Layout.Height, scale = Untrack(static () => Preferences.TextScale), word = scale >= LargeFrom ? WordLarge : Word;
        bool under = height >= (scale > 1.5f ? TallLarge : Tall) && _actions.All(static a => a.Icon is not null);
        float line = MathF.Ceiling(word * 3.6f) / 3, free = under ? height - 2 * Inset - Inset - line : height - 2 * Inset;
        float high = Math.Clamp(free, 1, under || _actions.Any(static a => a.Icon is not null) ? Round : Plain);
        _strip = Div().Absolute().Top(0).Bottom(0).Grid().GridCols(count).Gap(Gap).Px(Gap).Py(Math.Max(0, (height - high - (under ? Inset + line : 0)) / 2)).OnWindowPointer(Pressed);
        _ = side > 0 ? _strip.End(0) : _strip.Start(0);
        _strip.W(() => _width.Value is > 0 and var width ? Math.Max(width, open.Value) : Length.Auto);
        for (int i = 0; i < count; i++)
        {
            int place = side > 0 ? count - 1 - i : i;
            _strip.Child(Button(_actions[place], place, count, side, under ? Beneath(_actions[place], high, word, line) : Beside(_actions[place], word)));
        }

        _content.Transform(() => Transform.Translate(open.Value * (_mirrored ? side : -side), 0)).Bg(IosColors.SystemGray5);
        _content.Bind(() => MathF.Min(MathF.Round(open.Value), Ios.Radius), static (n, r) => Ios.Corners(n, r));
        Effect(() =>
        {
            if (_width.Value > 0)
            {
                return;
            }

            _width.Value = _strip.BoundsIn(_row).Width;
            if (_reveals && _width.Peek() > 0)
            {
                _reveals = false;
                Go(_width.Peek());
            }
        });
        Effect(() =>
        {
            float at = open.Value;
            if (_leaves)
            {
                if (at >= RowWidth - 1 && !_closes)
                {
                    _closes = true;
                    left.Set(_row.Layout.Height);
                    Animate(left, 0, Closing);
                }
            }
            else if (at <= 0 && open.Target == 0 && !_held && !_reveals)
            {
                _side.Value = 0;
            }
        });
        Effect(() =>
        {
            float height = left.Value;
            if (_closes)
            {
                _row.H(height);
                if (height <= 0.5f)
                {
                    Untrack(Gone);
                }
            }
        });
        OnCleanup(() =>
        {
            open.Stop();
            taken.Stop();
            left.Stop();
            if (_content.IsAlive)
            {
                Ios.Corners(_content.Transform(Transform.Identity).Bg(Rgba.Transparent), 0);
            }

            _width.Value = 0;
            Finish();
        });
        return _strip;
    }

    /// <summary>
    /// One action's button. While the row opens it comes out of the edge, growing, and once the finger has gone far enough the
    /// first one stretches over the others.
    /// </summary>
    Node Button(IosSwipeAction action, int place, int count, int side, Node button)
    {
        var open = _open!;
        var taken = _taken!;
        button.Label(action.Title).OnClick(_ => Do(action));
        button.Transform(() =>
        {
            float width = _width.Value, opened = width == 0 ? 0 : Math.Clamp(open.Value / width, 0, 1);
            float cell = (width - Gap * (count + 1)) / count, center = Gap + cell / 2 + place * (cell + Gap);
            float aside = (1 - opened) * center * (_mirrored ? -side : side);
            return opened >= 1 ? Transform.Identity : Transform.Scale(0.6f + 0.4f * opened).Then(Transform.Translate(aside, 0));
        });
        button.Opacity(() =>
        {
            float width = _width.Value, opened = width == 0 ? 0 : Math.Clamp(open.Value / width, 0, 1);
            return place == 0 ? opened : opened * (1 - taken.Value);
        });
        if (place == 0 && count > 1)
        {
            float Covered() => taken.Value == 0 ? 0 : -taken.Value * (count - 1) * ((_strip.BoundsIn(_row).Width - Gap * (count + 1)) / count + Gap);
            _ = side > 0 ? button.Ms(Covered) : button.Me(Covered);
        }

        return button;
    }

    /// <summary>A button in a low row: the picture and the word side by side, or the word alone.</summary>
    static Node Beside(IosSwipeAction action, float word)
    {
        var button = Div().FlexRow().ItemsCenter().JustifyCenter().Gap(4).Px(12).OverflowHidden().Bg(action.Fill).TextColor(Rgba.White)
            .Active(s => s.Bg(t => Themed.Pressed(t, action.Fill(t))));
        _ = action.Icon is null ? Ios.Corners(button, 16) : Ios.Capsule(button);
        if (action.Icon is { } icon)
        {
            button.Child(Ios.Glyph(icon, IosTextStyle.Footnote, 1.4f));
        }

        return button.Child(Says(action, word));
    }

    /// <summary>A button in a higher row: the picture on its color, and the word on the page under it.</summary>
    static Node Beneath(IosSwipeAction action, float high, float word, float line)
    {
        var button = Div().FlexCol().Gap(Inset).MinW(high < Round ? Low : Round);
        var held = Motion.Held(button, null);
        return button.Children(
            Ios.Capsule(Div().FlexNone().WFull().H(high).FlexRow().ItemsCenter().JustifyCenter().TextColor(Rgba.White).Bg(t => held.Value ? Themed.Pressed(t, action.Fill(t)) : action.Fill(t)))
                .Child(Svg(action.Icon!).FlexNone().Size(26).AccessibilityHidden()),
            Div().FlexNone().H(line).FlexRow().JustifyCenter().Child(Says(action, word).TextColor(IosColors.SecondaryLabel)));
    }

    static Node Says(IosSwipeAction action, float size) => Text(action.Title).FixedTextSize().TextSize(size).Leading(1.2f).Tracking(TextSizes.Tracking(size)).NoWrap();

    /// <summary>A press anywhere but on the buttons closes the row, and does nothing else.</summary>
    void Pressed(WindowPointerEvent e)
    {
        if (_leaves || _strip.Contains(e.Target))
        {
            return;
        }

        bool here = _row.Contains(e.Target);
        if (e.Phase == PointerPhase.Down)
        {
            _dragged = false;
            if (e.Target.IsAlive)
            {
                e.Target.CancelClick();
            }
        }

        if (e.Phase == (here ? PointerPhase.Up : PointerPhase.Down) && !_dragged && _open!.Target > 0)
        {
            Go(0);
        }
    }

    /// <summary>The row's place has closed. If the row is still there after the action, it comes back.</summary>
    void Gone()
    {
        _closes = false;
        Finish();
        if (_row.IsAlive)
        {
            _leaves = false;
            _row.H(Length.Auto);
            Go(0);
        }
    }
}
