using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// Moves a popup from one content's size to the next: held at the size it had, then given the next content's for a
/// transition on its width and height to run, then its content's size again. Its positioner takes the size the popup is
/// going to at once, so it is placed where the popup ends up, and the popup keeps to its edge nearest the trigger.
/// </summary>
internal sealed class PopupSizes
{
    enum Sizing : byte { Free, Measuring, Held, Moving }

    static readonly Size AutoSize = new(float.NaN, float.NaN);
    readonly Popup _store;
    readonly Signal<Size> _popupSize = Signal(AutoSize), _positionerSize = Signal(AutoSize);
    readonly LateStart _start;
    FrameCallback _frame = null!;
    Ticker _resizing = null!;
    Sizing _sizing;
    Size _current, _measured, _held, _remembered;
    (Size Size, WindowInsets Insets) _window;
    long _sizedAt;
    Node _popup, _positioner;
    int _popupCount;
    bool _autoWidth, _autoHeight;
    Action? _clearPopup;

    public PopupSizes(Popup store)
    {
        _store = store;
        _start = new LateStart(() =>
        {
            _resizing = Ticker(static () => { });
            _frame = EveryFrame(_ => Tick());
            _frame.Pause();
        });
    }

    /// <summary>Makes the positioner the size the popup is going to while it changes size, keeping the popup at its edge nearest the trigger.</summary>
    public void Positioner(Node node)
    {
        _start.Ensure();
        _positioner = node;
        node.FlexCol();
        Reactive.Bind(node, this, static (n, p) => p.ApplySide(n));
        node.Bind(_positionerSize, static (n, size) => Size(n, size, true, true));
    }

    void ApplySide(Node n)
    {
        var side = _store.Placement.PhysicalSide;
        ref var s = ref n.StyleRef;
        s.JustifyContent = side == Side.Top ? Justify.End : Justify.Start;
        s.AlignItems = side == Side.Left ? Align.End : Align.Start;
    }

    /// <summary>Makes the popup's surface the box whose size moves, unless it has a width or height of its own.</summary>
    public void Popup(Node node)
    {
        _start.Ensure();
        _popup = node;
        _popupCount++;
        _autoWidth = node.Style.Width.Kind == LengthKind.Auto;
        _autoHeight = node.Style.Height.Kind == LengthKind.Auto;
        node.StyleRef.FlexShrink = 0;
        Reactive.Bind(node, this, static (n, p) => Size(n, p._popupSize.Value, p._autoWidth, p._autoHeight));
        Reactive.Bind(node, this, static (n, p) => p.Laid(n.BoundsIn(n)));
        OnCleanup(_clearPopup ??= () => { if (--_popupCount == 0) { _popup = default; } });
    }

    static void Size(Node n, Size size, bool width, bool height)
    {
        ref var s = ref n.StyleRef;
        if (width)
        {
            s.Width = float.IsNaN(size.Width) ? Length.Auto : Length.Px(size.Width);
        }

        if (height)
        {
            s.Height = float.IsNaN(size.Height) ? Length.Auto : Length.Px(size.Height);
        }
    }

    /// <summary>The content is about to change: hold the popup at the size it has, and measure the next content's.</summary>
    public void Measure()
    {
        if (!_popup.IsAlive)
        {
            return;
        }

        var box = _popup.Layout;
        if (box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        _current = new Size(box.Width, box.Height);
        _sizing = Sizing.Measuring;
        _sizedAt = FramesRun;
        using (BatchScope())
        {
            _popupSize.Value = AutoSize;
            _positionerSize.Value = AutoSize;
        }
        _frame.Resume();
    }

    void Laid(Bounds box)
    {
        var size = new Size(box.Width, box.Height);
        var at = _popup.IsAlive ? _popup.WindowBounds() : default;
        var window = (at.Window, at.Insets);
        if (window != _window)
        {
            if (_window.Size.Width > 0)
            {
                _resizing.Start(TimeSpan.FromMilliseconds(100));
            }

            _window = window;
        }

        if (_sizing == Sizing.Free && size.Width > 0 && size.Height > 0 && _remembered.Width > 0 && !_resizing.IsRunning
            && (MathF.Abs(size.Width - _remembered.Width) > 0.5f || MathF.Abs(size.Height - _remembered.Height) > 0.5f) && ShowingStill())
        {
            Follow(size);
            return;
        }

        if (_sizing == Sizing.Measuring && FramesRun == _sizedAt)
        {
            _measured = new Size(size.Width > 0 ? size.Width : _remembered.Width, size.Height > 0 ? size.Height : _remembered.Height);
            var p = _positioner.IsAlive ? _positioner.Layout : default;
            _held = p.Width > 0 && p.Height > 0 ? new Size(p.Width, p.Height) : _measured;
            _sizing = Sizing.Held;
            using (BatchScope())
            {
                _popupSize.Value = _current;
                _positionerSize.Value = _held;
            }
            return;
        }
        if (size.Width > 0 && size.Height > 0)
        {
            _remembered = size;
        }
    }

    bool ShowingStill()
    {
        using (UntrackScope())
        {
            return _store.IsOpenNow && _store.Status == TransitionStatus.None;
        }
    }

    void Follow(Size size)
    {
        _current = _remembered;
        _measured = size;
        var p = _positioner.IsAlive ? _positioner.Layout : default;
        _held = p.Width > 0 && p.Height > 0 ? new Size(p.Width, p.Height) : size;
        _remembered = size;
        _sizing = Sizing.Held;
        _sizedAt = FramesRun;
        using (BatchScope())
        {
            _popupSize.Value = _current;
            _positionerSize.Value = _held;
        }

        _frame.Resume();
    }

    void Tick()
    {
        if (FramesRun <= _sizedAt)
        {
            return;
        }

        switch (_sizing)
        {
            case Sizing.Held:
                _sizing = Sizing.Moving;
                _sizedAt = FramesRun;
                _popupSize.Value = _measured;
                return;
            case Sizing.Moving when _popup.IsAlive && _popup.IsTransitioning():
                return;
            default:
                Release();
                return;
        }
    }

    /// <summary>The popup has closed: it measures afresh the next time it opens.</summary>
    public void Closed()
    {
        Release();
        _remembered = default;
    }

    void Release()
    {
        _sizing = Sizing.Free;
        _frame?.Pause();
        using (BatchScope())
        {
            _popupSize.Value = AutoSize;
            _positionerSize.Value = AutoSize;
        }
    }

    /// <summary>The popup is closing: keep it at the size it has while it leaves.</summary>
    public void Freeze()
    {
        _sizing = Sizing.Free;
        _frame?.Pause();
        if (!_popup.IsAlive)
        {
            return;
        }

        var box = _popup.Layout;
        var p = _positioner.IsAlive ? _positioner.Layout : default;
        if (box.Width <= 0 || box.Height <= 0)
        {
            return;
        }

        using (BatchScope())
        {
            _popupSize.Value = new Size(box.Width, box.Height);
            if (p.Width > 0 && p.Height > 0)
            {
                _positionerSize.Value = new Size(p.Width, p.Height);
            }
        }
    }
}
