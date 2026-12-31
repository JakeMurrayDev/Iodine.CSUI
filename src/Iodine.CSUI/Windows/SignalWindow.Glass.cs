using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    GlassMotion? _glassMotion;

    /// <summary>
    /// Put a node's glass into the scene, between the shadows its style asks for and its background, and say whether the
    /// shadows are drawn already.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    bool PaintGlass(int id, in Style st, in Bounds b, in Bounds mask, float scale)
    {
        if (_store.GlassOf(id) is not { Paint: { } paint } glass)
        {
            return false;
        }

        if (!st.Shadows.IsNone)
        {
            Painter.PaintShadows(_scene, in st, in b, in mask, scale, inset: false);
        }

        if (!glass.MadeLive)
        {
            glass.IsNative = DrawsNative(in paint, in b, scale);
        }

        glass.Stamp = _stamp;
        if (glass.IsNative)
        {
            var item = glass.Native ??= NativeItem.Glass();
            item.Look = LookOf(in paint);
            _scene.InsertNative(item, b.Scale(scale), mask, CornerCurves.Scaled(st.CornerRadii, scale), _nativeGroup);
            glass.Index = paint.Glass.Interactive
                ? _scene.InsertQuad(new QuadPrim { Bounds = b.Scale(scale), ContentMask = mask, CornerRadii = CornerCurves.Scaled(st.CornerRadii, scale), Background = glass.Light(in b) })
                : -1;
            return true;
        }

        var prim = new GlassPrim { Shape = new QuadPrim { Bounds = b.Scale(scale), ContentMask = mask, CornerRadii = CornerCurves.Scaled(st.CornerRadii, scale) }, Scale = scale };
        Fill(ref prim, glass, in paint, _scene.LayerTransform, scale);
        glass.Index = _scene.InsertGlass(prim, SceneGlassReach * scale);
        return true;
    }

    NativeItem? _nativeGroup;
    List<(int Id, int Gen)>? _nativePath;

    bool HasNativeGlass => _windowHost is { HasNativeGlass: true };

    /// <summary>Whether the system draws a node's glass: it can, and was asked to, or a view the app hosts lies under it, which only the system's shows.</summary>
    bool DrawsNative(in GlassPaint paint, in Bounds b, float scale) => paint.Glass.Drawing != GlassDrawing.Rendered && HasNativeGlass && paint.Glass.Drawing switch
    {
        GlassDrawing.Native => true,
        GlassDrawing.Automatic => _scene.HostsUnder(b.Scale(scale)),
        _ => false,
    };

    /// <summary>
    /// Say who draws glass under a press before its layer begins, in which nothing tells what lies under it any more, and
    /// whether that layer is drawn where the glass lies: the system's glass would otherwise need a surface of its own for as
    /// long as it is pressed.
    /// </summary>
    bool StaysNative(GlassEffect glass, in Bounds b, float scale)
    {
        glass.IsNative = glass.Paint is { } paint && DrawsNative(in paint, in b, scale);
        return glass.IsNative && !_scene.IsTransformed;
    }

    void BeginGlassGroup(GlassEffect group, float scale)
    {
        _scene.BeginGlassGroup(group.Spacing * scale);
        if (HasNativeGlass)
        {
            _nativeGroup = group.Holder ??= NativeItem.GlassGroup(group.Spacing);
            _nativeGroup.Spacing = group.Spacing;
        }
    }

    static NativeGlassLook LookOf(in GlassPaint paint) =>
        new(paint.Glass.Variant == GlassVariant.Clear, (paint.Look & GlassLook.Dark) != 0, paint.Glass.Tint ?? default);

    NativeItem? IWindowContent.NativeAt(Point at, bool touch) => NativeAt(at, touch);

    void IWindowContent.NativePressed(MouseDownEvent press) => NativePressed(press);

    /// <summary>A field lets go of the focus, so that a tap brings the keyboard back to it.</summary>
    void IWindowContent.KeyboardTaken()
    {
        if (!_disposed && Focused.IsAlive && (_store.Ui[Focused.Id].Flags & UiFlags.Editor) != 0)
        {
            ClearFocus();
        }
    }

    /// <summary>
    /// After a frame: assistive technology finds the system's own views themselves, where the host can have it do so, in place of
    /// the nodes that show them.
    /// </summary>
    void HearNatives()
    {
        if (_windowHost is not { } host)
        {
            return;
        }

        foreach (var node in _store.NativeNodes)
        {
            if (_store.WindowOf(node.Id) != this || _store.ContentOf(node.Id)?.Native is not { } item)
            {
                continue;
            }

            var info = _store.AccessOf(node.Id);
            bool answers = host.HearNative(item, IsHeard(node.Id), info?.Label);
            if (answers != (info?.AnswersItself ?? false))
            {
                _store.AccessRef(node).AnswersItself = answers;
                _accessDirty = true;
            }
        }

        _nativesHeard = _store.AccessVersion;
    }

    /// <summary>What had been said about the nodes as the system's own views were last named in their place.</summary>
    int _nativesHeard;

    /// <summary>Whether nothing keeps a node from assistive technology: neither the app nor something modal over it.</summary>
    bool IsHeard(int id)
    {
        bool front = false;
        for (; id != 0; id = _store.Tree.Parent(id))
        {
            if (_store.AccessOf(id) is { Hidden: true } || _store.CutsOff(id, ref front))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Which view of the app's own a pointer meets at a point: one that is uppermost there. A finger that lands at the edge of a
    /// stack of screens with one to go back to is the stack's, as it is before any slider.
    /// </summary>
    internal NativeItem? NativeAt(Point at, bool touch = false)
    {
        if (_disposed)
        {
            return null;
        }

        var path = _nativePath ??= new(8);
        HitTest(at, path);
        return path.Count > 0 && path[^1] is var (id, gen) && _store.Tree.IsLive(id, gen) && !_store.IsDisabled(id)
            && _store.ContentOf(id)?.Native is { } native && !(touch && IsBackEdge(id, at)) ? native : null;
    }

    /// <summary>
    /// A pointer went down on one of the system's views, which takes it: whatever listens to the whole window hears it, as a
    /// popup does that closes when something outside it is pressed. When the pointer comes up isn't known, so that is said at once.
    /// </summary>
    internal void NativePressed(MouseDownEvent d)
    {
        NativePointer(new WindowPointerEvent(PointerPhase.Down, d.Position, default, d.Button, d.Modifiers, d.Pointer) { PointerId = d.PointerId });
        NativePointer(new WindowPointerEvent(PointerPhase.Up, d.Position, default, d.Button, d.Modifiers, d.Pointer) { PointerId = d.PointerId });
    }

    void NativePointer(in WindowPointerEvent e)
    {
        if (_disposed || !_store.HasWindowPointers)
        {
            return;
        }

        using var _ = Reactive.BatchScope();
        _handlerNode = default;
        IdleTrim.Touch();
        _focus.Settle();
        var path = _nativePath ??= new(8);
        HitTest(e.Position, path);
        try { WindowPointer(e with { Target = path.Count > 0 ? At(path, path.Count - 1) : default }); }
        catch (Exception error)
        {
            if (!Routed(error))
            {
                throw;
            }
        }
    }

    /// <summary>What is drawn this near a piece of glass, in logical pixels, is drawn before it if it comes before it: its frost reads that far.</summary>
    const float SceneGlassReach = 42;

    static void Fill(ref GlassPrim prim, GlassEffect glass, in GlassPaint paint, in Matrix3x2 layer, float scale)
    {
        prim.Tint = paint.Glass.Tint ?? default;
        prim.Look = paint.Look;
        if (glass.Pressed == 0)
        {
            prim.Glow = default;
            return;
        }

        Matrix3x2.Invert(layer, out var back);
        var at = Vector2.Transform(new Vector2(glass.Pointer.X, glass.Pointer.Y) * scale, back);
        prim.Glow = (new Point(at.X, at.Y), MathF.Max(0, glass.Pressed));
    }

    /// <summary>Paint a node's glass anew in the kept scene, its layer moved already.</summary>
    void RestyleGlass(GlassEffect glass, in Bounds box, float scale)
    {
        if (glass.Stamp != _stamp || glass.Paint is not { } paint)
        {
            return;
        }

        if (glass.IsNative)
        {
            glass.Native!.Look = LookOf(in paint);
        }

        if (glass.Index < 0)
        {
            return;
        }

        if (glass.IsNative)
        {
            _scene.RestyleQuad(glass.Index, _scene.Quad(glass.Index) with { Background = glass.Light(in box) });
            return;
        }

        var prim = _scene.Glass(glass.Index);
        Fill(ref prim, glass, in paint, _scene.Layers[prim.Shape.Layer].Transform, scale);
        _scene.RestyleGlass(glass.Index, prim);
    }

    /// <summary>A node a pointer presses, or lets go of, swells or settles if it is made of glass that answers.</summary>
    internal void PressGlass(int id, bool down, Point at)
    {
        if ((_store.Ui[id].Flags & UiFlags.Effects) == 0 || _store.GlassOf(id) is not { } glass || glass.Down == down
            || down && glass.Paint is not { Glass.Interactive: true })
        {
            return;
        }

        glass.Down = down;
        if (down)
        {
            glass.Pointer = at;
        }

        (_glassMotion ??= new GlassMotion(this)).Run(id, glass);
    }

    /// <summary>The glass under a press leans after the pointer.</summary>
    void GlassPointerMoved(PointerPress p) => _glassMotion?.Follow(p);

    /// <summary>Swells pressed glass and settles it again, on the spring the system's own was measured to have. Ticked by the animator at the start of each frame.</summary>
    sealed class GlassMotion(SignalWindow window) : IAnimation
    {
        /// <summary>The spring: it gets there in a fifth of a second, 7% too far, and comes back.</summary>
        const float Frequency = 20.6f, Damping = 0.645f;

        readonly List<(int Id, int Gen)> _moving = new(4);
        long _last;

        public int Slot { get; set; } = -1;

        public void Run(int id, GlassEffect glass)
        {
            var node = (id, window._store.Tree.Generation(id));
            if (!_moving.Contains(node))
            {
                _moving.Add(node);
            }

            ref var fx = ref window._store.EffectsRef(id);
            if (!fx.Live)
            {
                (fx.Live, glass.MadeLive) = (true, true);
                window._store.InvalidatePaint(id);
            }

            Wake();
        }

        void Wake()
        {
            if (Slot < 0)
            {
                _last = window._dispatcher.Now;
                Animator.Current.Start(this);
                window._windowHost?.RequestFrame();
            }
        }

        public void Follow(PointerPress p)
        {
            for (int i = 0; i < _moving.Count; i++)
            {
                if (p.Active.Contains(_moving[i]) && window._store.GlassOf(_moving[i].Id) is { Down: true } glass)
                {
                    glass.Pointer = p.At;
                    Wake();
                }
            }
        }

        public bool Tick(long now)
        {
            float dt = Math.Clamp((now - _last) / (float)Stopwatch.Frequency, 0, 0.1f);
            _last = now;
            bool moving = false;
            for (int i = _moving.Count - 1; i >= 0; i--)
            {
                var (id, gen) = _moving[i];
                if (!window._store.Tree.IsLive(id, gen) || window._store.GlassOf(id) is not { } glass)
                {
                    _moving.RemoveAt(i);
                    continue;
                }

                bool goes = Step(id, glass, dt);
                moving |= goes;
                if (!goes && !glass.Down)
                {
                    Settle(id, glass);
                    _moving.RemoveAt(i);
                }
                else
                {
                    window._store.InvalidateBox(id);
                }
            }

            return moving;
        }

        /// <summary>Move one piece on by <paramref name="dt"/> seconds. Returns whether it is still moving.</summary>
        bool Step(int id, GlassEffect glass, float dt)
        {
            var pull = Vector2.Zero;
            if (glass.Down && !Preferences.Still)
            {
                var box = window._store.EffectsOf(id).PaintBox;
                var by = new Vector2(glass.Pointer.X - box.X - box.Width / 2, glass.Pointer.Y - box.Y - box.Height / 2);
                pull = box.Contains(glass.Pointer) ? Vector2.Zero : by;
            }

            float to = glass.Down ? 1 : 0;
            for (float left = dt; left > 0; left -= 1 / 240f)
            {
                float h = MathF.Min(left, 1 / 240f);
                Spring(ref glass.Pressed, ref glass.PressSpeed, to, h);
                Spring(ref glass.Pull.X, ref glass.PullSpeed.X, pull.X, h);
                Spring(ref glass.Pull.Y, ref glass.PullSpeed.Y, pull.Y, h);
            }

            if (MathF.Abs(glass.Pressed - to) < 0.002f && MathF.Abs(glass.PressSpeed) < 0.02f
                && MathF.Abs(glass.Pull.X - pull.X) + MathF.Abs(glass.Pull.Y - pull.Y) < 0.5f
                && MathF.Abs(glass.PullSpeed.X) + MathF.Abs(glass.PullSpeed.Y) < 5)
            {
                (glass.Pressed, glass.PressSpeed, glass.Pull, glass.PullSpeed) = (to, 0, pull, Vector2.Zero);
                return false;
            }

            return true;
        }

        static void Spring(ref float at, ref float speed, float to, float h)
        {
            speed += (Frequency * Frequency * (to - at) - 2 * Damping * Frequency * speed) * h;
            at += speed * h;
        }

        /// <summary>The press is over: the layer it needed goes, so what is drawn beside it is drawn together with it again.</summary>
        void Settle(int id, GlassEffect glass)
        {
            if (!glass.MadeLive)
            {
                window._store.InvalidateBox(id);
                return;
            }

            glass.MadeLive = false;
            window._store.EffectsRef(id).Live = false;
            window._store.InvalidatePaint(id);
        }
    }
}
