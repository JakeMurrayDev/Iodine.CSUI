namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    [ThreadStatic] static long t_framesDrawn, t_framesRun;
    internal static long FramesDrawn => t_framesDrawn;
    internal static long FramesRun => t_framesRun;

    /// <summary>
    /// Brings the window up to date: runs animations, lays out and paints or restyles what changed, and presents.
    /// </summary>
    /// <returns><see langword="true"/> if anything was drawn; <see langword="false"/> if nothing had changed, or the
    /// window is disposed.</returns>
    /// <remarks>A screen reader, if one is reading the window, hears of what changed.</remarks>
    public bool Draw()
    {
        if (_disposed)
        {
            return false;
        }

        if (_store.HasWindowDrag && !_answersHitTest && _windowHost != null)
        {
            _answersHitTest = true;
            _windowHost.SetHitTest(RegionAt);
        }

        bool drew = Profile is { } profile ? DrawProfiled(profile) : DrawFrame();
        if (drew)
        {
            t_framesDrawn++;
        }

        t_framesRun++;
        if (_textClientStale || drew && _textClient is { Node.Id: not 0 })
        {
            TellTextHost();
        }

        if (drew && _store.PasteButtons.Count > 0)
        {
            PlacePasteButtons();
        }

        if (_store.NativeNodes.Count > 0 && (drew || _store.AccessVersion != _nativesHeard))
        {
            HearNatives();
        }

        if (_store.InMotion.Count > 0)
        {
            WaitForRest();
        }

        if (_store.ScreenKeepers.Count > 0 || _keepsScreenOn)
        {
            KeepScreenOn(_store.KeepsScreenOn(_root.Id));
        }

        if (_platformAccess != null)
        {
            UpdatePlatformAccess(drew);
        }

        if (drew && _devtools != null)
        {
            _devtools.TargetDrew();
        }

        if (ChecksEachDraw)
        {
            CheckInvariants();
            if (drew && LayoutProblem is null && !NeedsLayout && !_store.TransformsMoved)
            {
                _store.ValidatePlaces(this);
            }
        }

        return drew;
    }

    /// <summary>Whether every <see cref="Draw"/> ends with <see cref="CheckInvariants"/>: in Debug builds, and in the framework's own tests.</summary>
#if DEBUG
    internal static bool ChecksEachDraw { get; set; } = true;
#else
    internal static bool ChecksEachDraw { get; set; }
#endif

    long _restAt;
    TimerHandle _restTimer;

    /// <summary>
    /// Has what transforms moved told to assistive technology once it rests: one timer, for when the first of it does, wakes the
    /// loop then. No frame is asked for, as there is nothing to draw.
    /// </summary>
    void WaitForRest()
    {
        long next = _store.SettleTransforms(this, _dispatcher.Now);
        if (next == _restAt && _restTimer.IsActive)
        {
            return;
        }

        _restTimer.Cancel();
        _restAt = next;
        if (next != long.MaxValue)
        {
            _restTimer = _dispatcher.Schedule(next, 0, s_wake);
        }
    }

    /// <summary>Nodes whose states or base style changed get their style, so layout and paint see it.</summary>
    void ResolveQueued()
    {
        if (_store.SafeAreasStale)
        {
            _store.FollowInsets();
        }

        if (_store.StatesQueued)
        {
            _store.ResolveStates();
        }

        _store.FlushTextWrites();
        _store.SweepTrackLists();
        if (_store.TransitionsQueued && _store.StartTransitions(_dispatcher.Now))
        {
            _windowHost?.RequestFrame();
        }

        _store.ForgetInheritedText();
    }

    /// <summary>How often virtual lists may have a window laid out again in one frame. One is enough as a list scrolls.</summary>
    const int ListPasses = 5;

    /// <summary>
    /// Lay the window out, and again for as long as a virtual list finds its rows of another height than it assumed, or
    /// its view showing more than it made rows for.
    /// </summary>
    void LayOut(Size vp)
    {
        Profile?.Layout();
        FlexLayout.Compute(_store.Tree, _root.Id, vp);
        for (int pass = 0; pass < ListPasses && _store.VirtualLists.Count > 0 && MeasureVirtualLists(); pass++)
        {
            _store.BeginTextPass();
            UpdateVirtualLists(vp);
            ResolveQueued();
            Profile?.Layout();
            FlexLayout.Compute(_store.Tree, _root.Id, vp);
        }
    }

    /// <summary>
    /// A view was scrolled after the lists had made rows for what showed: make those for what shows now. Without them the
    /// frame draws an empty list, and nothing asks for another.
    /// </summary>
    void FillLists(Size vp)
    {
        if (_store.VirtualLists.Count == 0)
        {
            return;
        }

        UpdateVirtualLists(vp);
        ResolveQueued();
        if (NeedsLayout)
        {
            LayOut(vp);
            TellWatches(vp);
        }
    }

    /// <summary>
    /// How often a window may be laid out again in one frame for the rules that read the layout. The longest chain a popup makes is
    /// four: it is measured, then as high as each side that turns out too small for it lets it be, then as high as the one it
    /// keeps, and then it is put there.
    /// </summary>
    const int RulePasses = 5;

    /// <summary>
    /// Tell the bindings watching where nodes are laid out and drawn what a layout changed, and lay out again for what they
    /// do, until they know what the frame shows. A virtual list can move its view without needing a layout, so one that did
    /// is looked at again too. Bindings that undo their own condition never agree: they are left after
    /// <see cref="RulePasses"/> layouts with nothing more to draw, and <see cref="LayoutProblem"/> says which.
    /// </summary>
    void TellWatches(Size vp)
    {
        for (int pass = 0; pass < RulePasses; pass++)
        {
            if (!_store.HasLayoutWatches || !_store.UpdateLayoutWatches())
            {
                LayoutProblem = null;
                return;
            }

            ResolveQueued();
            if (_store.VirtualLists.Count > 0)
            {
                UpdateVirtualLists(vp);
                ResolveQueued();
            }

            if (NeedsLayout)
            {
                LayOut(vp);
            }
            else if (_store.VirtualLists.Count == 0)
            {
                LayoutProblem = null;
                return;
            }
        }

        if (LayoutProblem is null && _store.Disagreement(this) is { } wrong)
        {
            LayoutProblem = $"a layout rule never settled. After five more layouts, what watches {wrong}. A rule that undoes its own condition does this, such as one that narrows a box for being wide and widens it for being narrow: decide from a box the rule doesn't change.";
            Diagnostics.Report(DiagnosticOrigin.Layout, LayoutProblem);
        }
    }

    /// <summary>
    /// Gets what is wrong when a rule of the app's that reads the layout, such as a binding on
    /// <see cref="NodeLayout.BoundsIn"/>, kept changing what it read until the window stopped laying out.
    /// </summary>
    /// <value>Which node, what the rule was told and what the frame shows; <see langword="null"/> when every rule knows what
    /// the last layout gave.</value>
    /// <remarks>
    /// The window goes on with the last layout, which is not the one the rule answered. It is also reported to
    /// <see cref="Diagnostics.Message"/>, once until the rule settles, and <c>TestWindow</c> throws on it.
    /// </remarks>
    public string? LayoutProblem { get; private set; }

    bool DrawFrame()
    {
        if (_store.Graph.HasCrossThreadWrites)
        {
            _store.Graph.DrainCrossThreadWrites();
        }

        IdleTrim.Touch();
        var animator = Animator.Current;
        bool asked = false;
        if (animator.HasActive)
        {
            animator.Tick(_dispatcher.Now);
            if (animator.HasActive)
            {
                _windowHost?.RequestFrame();
                asked = true;
            }
        }
        var vp = _host.LogicalSize;
        TakeInsets();
        TakeColors();
        ResolveQueued();
        if (_store.TransitionsRunning > 0)
        {
            _store.TickTransitions(_dispatcher.Now);
        }

        if (_store.UpdateTransformed())
        {
            ResolveQueued();
        }

        if (!Changed)
        {
            if (!_host.NeedsPresent) { return false; }
            Profile?.Reason(FrameReason.Host);
        }

        var tree = _store.Tree;
        _store.Text = _host.Text;
        var stats = new FrameStats();
        float scale = _host.ScaleFactor;
        if (_store.VirtualLists.Count > 0)
        {
            UpdateVirtualLists(vp);
            if (_store.StatesQueued || _store.SafeAreasStale)
            {
                ResolveQueued();
            }
        }

        if (_store.TellJoined())
        {
            ResolveQueued();
        }

        if (PendingPopupFocus is { } popup)
        {
            PendingPopupFocus = null;
            popup.RetryFocus();
            ResolveQueued();
        }

        if (_focus.Settle() && _store.StatesQueued)
        {
            ResolveQueued();
        }

        if (_store.HasTextWatches && _store.UpdateTextWatches())
        {
            ResolveQueued();
        }

        bool repaint = NeedsRepaint || NeedsLayout || vp != _lastViewport || scale != _lastScale || AtlasStale || _ringsReserved != RingShowsHere();
        if (Profile is { } profile) { RecordReasons(vp, scale, profile); }
        long t0 = Clock.Now, t1;
        _store.BeginTextPass();
        try
        {
            if (NeedsLayout || vp != _lastViewport)
            {
                if (vp != _lastViewport)
                {
                    tree.MarkDirty(_root.Id);
                }

                _store.FlushTextWrites();
                LayOut(vp);
                TellWatches(vp);
                for (int pass = 0; pass < 3 && _focus.Settle(); pass++)
                {
                    ResolveQueued();
                    if (NeedsLayout)
                    {
                        LayOut(vp);
                        TellWatches(vp);
                    }
                }
                _lastViewport = vp;
            }
            t1 = Clock.Now;
            if (!repaint && (_mouse != _hoverMouse || _hoverStale))
            {
                _hoverStale = false;
                UpdateHover(fireHandlers: false);
                if (_store.StatesQueued)
                {
                    _store.ResolveStates();
                    _store.FlushTextWrites();
                    if (_store.TransitionsQueued && _store.StartTransitions(_dispatcher.Now))
                    {
                        _windowHost?.RequestFrame();
                    }

                    if (NeedsLayout)
                    {
                        Profile?.Layout();
                        FlexLayout.Compute(tree, _root.Id, vp);
                    }
                }
                repaint = NeedsRepaint || NeedsLayout;
                if (repaint) { Profile?.Reason(FrameReason.Hover); }
            }
            if (_focus.Focused is { IsAlive: true } field && _store.TakeCaretToShow(field.Id) && ShowCaret(field))
            {
                Profile?.Reason(FrameReason.Caret);
                repaint = true;
                FillLists(vp);
            }

            if (_scrollRequests.Count > 0 && ScrollRequested())
            {
                Profile?.Reason(FrameReason.Scroll);
                repaint = true;
                FillLists(vp);
            }

            if (_dndPreview.IsAlive && !tree.IsLayoutValid(_dndPreview.Id))
            {
                Profile?.Reason(FrameReason.Preview);
                LayoutPreview(vp);
                repaint = true;
            }

            if (TextInputStale && _windowHost is { EditsText: true })
            {
                UpdateTextInput();
                repaint |= NeedsRepaint;
            }

            if (!repaint)
            {
                repaint = !Restyle(scale);
            }

            if (!repaint)
            {
                UpdateBars();
            }

            if (CaretMovedHere)
            {
                int moved = _store.MovedCaret.Id;
                _store.MovedCaret = default;
                if (!repaint && !MoveCaretInPlace(moved, scale))
                {
                    Profile?.Reason(FrameReason.Caret);
                    repaint = true;
                }
            }
            if (!repaint && _caretQuad >= 0)
            {
                bool show = CaretShows(_dispatcher.Now);
                if (show != _caretShown)
                {
                    var q = _scene.Quad(_caretQuad);
                    q.Background = show ? _caretColor : default;
                    _scene.RestyleQuad(_caretQuad, q);
                    _caretShown = show;
                }
            }
            if (repaint)
            {
                _lastScale = scale;
                for (int pass = 0; ; pass++)
                {
                    int generation = _host.Text.AtlasGeneration;
                    Profile?.Paint();
                    Paint(vp, scale);
                    if (_host.Text.AtlasGeneration == generation)
                    {
                        _atlasGeneration = generation;
                        break;
                    }
                    Profile?.Reason(FrameReason.Atlas);
                    if (pass == 1)
                    {
                        throw new InvalidOperationException("Iodine: One frame's glyphs and paths do not fit in the atlas.");
                    }
                }
                (_hovered, _paintHovered) = (_paintHovered, _hovered);
                _hoverMouse = _mouse;
                _hoverStale = false;
                SettleHover(scale);
                _hoverRecheck = true;
                FindImages();
            }
            if (_animated.Count > 0 ? repaint || AnimationDue || _streamDue : _streamDue)
            {
                Profile?.Reason(FrameReason.Animation);
                Animate();
            }

            _store.ClearRestyles(_root.Id);
        }
        finally { _store.EndTextPass(); }
        long t2 = Clock.Now;
        _repaint = false;
        _store.Ui[_root.Id].Flags &= ~UiFlags.PaintDirty;
        _host.Text.EndFrame();
        AskForNextBlink();
        AskForNextAnimationFrame();
        if (!asked && animator.HasActive)
        {
            _windowHost?.RequestFrame();
        }

        stats.LayoutMs = Clock.Between(t0, t1);
        stats.PaintMs = Clock.Between(t1, t2);
        var gpu = _host.Present(_scene);
        stats.GpuEncodeMs = gpu.EncodeMs;
        stats.GpuWaitMs = gpu.GpuWaitMs;
        stats.SurfaceWaitMs = gpu.SurfaceWaitMs;
        stats.DrawCalls = gpu.DrawCalls;
        stats.UploadedBytes = gpu.UploadedBytes;
        stats.Quads = _scene.QuadCount;
        stats.Sprites = _scene.SpriteCount;
        stats.Shadows = _scene.ShadowCount;
        LastStats = stats;
        if (repaint)
        {
            UpdateCursor();
            if (_store.HasPointerEffect && _mouse.X >= 0 && _windowHost is { AsksPointer: true } host)
            {
                var before = _look;
                if (PointerAt(_mouse) != before)
                {
                    host.PointerStale();
                }
            }
        }
        if (TextInputStale)
        {
            UpdateTextInput();
        }

        if (_hoverRecheck)
        {
            TellHoverLate();
        }

        return true;
    }
}
