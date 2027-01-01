using Iodine.CSUI;
using Iodine.CSUI.Examples;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The zero-allocation gate: once a signals UI is mounted, frames driven by interaction (hover,
/// click, scroll, selection, recolouring) must allocate nothing at all, CPU side and GPU side.
/// With no allocation there is nothing for the GC to collect, so there are no GC pauses.
/// </summary>
[Collection(AllocationBudgets.Name)]
public class AllocationTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const int Warmup = 120, Frames = 240;

    public static TheoryData<string> SteadyFrames =>
    [
        "idle", "hover", "click select", "select", "scroll", "counter", "relabel",
        "grid recolor 1 cell", "grid recolor 1%", "grid recolor all",
        "field type", "field caret", "field drag", "field blink",
        "area type", "area undo", "area compose", "area lines", "area scroll",
        "rich type", "rich undo", "rich format", "rich colour",
        "text rewrap", "text select", "text long bidi line", "text parts", "text parts hover",
        "animate colors", "animate widths", "timer text", "frame callback",
        "draw fade", "draw spin", "draw scrollbars", "draw glide", "draw fling", "draw images", "draw svg", "draw colour glyphs", "draw subpixel text",
        "draw gif kept", "draw gif streamed", "draw backdrop", "draw backdrop moving", "draw glass", "draw glass press", "draw stretch", "draw trackpad", "draw pinch",
        "layout virtual", "layout virtual heights", "layout virtual sideways", "layout virtual grid", "layout grid", "layout grid dragged", "layout grid columns", "layout grid areas", "layout wrap", "layout sticky",
        "services hover styles", "services state signals", "services actions", "services drag", "services gestures", "services fingers", "services screens", "services screens push", "services pen", "services theme",
        "services activate", "services provided theme", "services transitions", "services state effects", "services focus ring",
        "services hover details", "services side transitions",
        "services slider", "services slider transformed",
    ];

    [Theory, MemberData(nameof(SteadyFrames))]
    public void Steady_frames_allocate_nothing_cpu(string scenario) =>
        AssertZero(scenario, new CpuHost(TextFor(scenario)));

    /// <summary>The text system a scenario draws with: subpixel text for the one about it, else the platform's.</summary>
    static TextSystem TextFor(string scenario) =>
        scenario.Contains("subpixel") ? new TextSystem(subpixel: SubpixelOrder.Rgb) : TextSystem.CreateDefault();

    [Theory, MemberData(nameof(SteadyFrames))]
    public void Steady_frames_allocate_nothing_gpu(string scenario)
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        using var host = new HeadlessHost(gpu.Gpu, TextFor(scenario), new Size(1280, 800), 2f);
        AssertZero(scenario, host);
    }

    /// <summary>
    /// Reordering a keyed list reuses the diff's buffers: a swap costs only the new list the app
    /// itself builds (a <c>List&lt;Row&gt;</c> of 1,000 references, about 8 KB). Its lower bound also
    /// proves the measurement sees allocations at all, so the zero gate above is not vacuous.
    /// </summary>
    [Fact]
    public void Keyed_list_reorder_allocates_only_the_apps_new_list()
    {
        using var app = new SignalsTableApp(new CpuHost(TextSystem.CreateDefault()));
        app.Create(1000);
        app.Draw();
        long appListCopy = 32 + 24 + 1000 * IntPtr.Size;
        long bytes = Measure(_ => { app.SwapRows(); app.Draw(); }, (appListCopy + 128) * Frames);
        (bytes / Frames).Should().BeInRange(appListCopy, appListCopy + 128);
    }

    /// <summary>
    /// A label that grows a little each frame, as one appended to does. The stores its text lives in grow by half when
    /// full, so what the frames allocate is in proportion to how far the text grew: under 512 bytes for each character
    /// the label ends with (it measured 388, 778 KB for 2,005 characters). A store grown only to the length it needs
    /// costs the whole length again on every frame whose text is longer: the line breaker's scratch did, and this label
    /// then allocated 8.8 MB. The app bench's session had grown its labels so, and that was most of what its window
    /// allocated.
    /// </summary>
    [Fact]
    public void A_label_that_grows_each_frame_allocates_in_proportion_to_how_far_it_grew()
    {
        const int Steps = 500;
        var label = new Signal<string>("Grows");
        var next = new string[Steps];
        for (int i = 0; i < Steps; i++)
        {
            next[i] = (i == 0 ? label.Peek() : next[i - 1]) + " !!!";
        }

        var window = SignalWindow.Mount(new CpuHost(TextSystem.CreateDefault()), () => Iodine.CSUI.UI.Div().SizeFull()
            .Child(Iodine.CSUI.UI.Text(() => label.Value).NoWrap()));
        window.Draw();
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Steps; i++)
        {
            label.Value = next[i];
            window.Draw();
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - a0;
        window.Dispose();
        allocated.Should().BeLessThan(512L * next[^1].Length);
    }

    [Fact]
    public void An_effect_that_makes_a_memo_and_an_effect_each_run_and_cleans_up_allocates_nothing()
    {
        var count = new Signal<int>(0);
        int sum = 0;
        Memo<int> doubled = default;
        Func<int> twice = () => count.Value * 2;
        Action save = () => sum += doubled.Value;
        Action saves = () => Reactive.OnCleanup(save);
        var effect = Reactive.Effect(() =>
        {
            doubled = Reactive.Memo(twice);
            sum += doubled.Value;
            Reactive.Effect(saves);
        });
        long allocated = Measure(_ => count.Value++);
        effect.Dispose();
        allocated.Should().Be(0);
    }

    /// <summary>
    /// Keyed lists on a thread share one set of diff buffers, so a new window's first reorder and
    /// removal find them already grown by an earlier window: they too cost only the app's new list.
    /// </summary>
    [Fact]
    public void A_new_windows_first_reorder_reuses_the_threads_diff_buffers()
    {
        var host = new CpuHost(TextSystem.CreateDefault());
        long appListCopy = 32 + 24 + 1000 * IntPtr.Size;
        using (var first = new SignalsTableApp(host)) { first.Create(1000); first.Draw(); first.SwapRows(); first.Remove(5); first.Draw(); }

        long swap = long.MaxValue, remove = long.MaxValue;
        for (int window = 0; window < 3 && (swap > appListCopy + 128 || remove > appListCopy + 128); window++)
        {
            using var app = new SignalsTableApp(host);
            app.Create(1000);
            app.Draw();
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            app.SwapRows();
            app.Draw();
            swap = Math.Min(swap, GC.GetAllocatedBytesForCurrentThread() - a0);
            a0 = GC.GetAllocatedBytesForCurrentThread();
            app.Remove(5);
            app.Draw();
            remove = Math.Min(remove, GC.GetAllocatedBytesForCurrentThread() - a0);
        }
        swap.Should().BeInRange(appListCopy, appListCopy + 128);
        remove.Should().BeInRange(appListCopy, appListCopy + 128);
    }

    /// <summary>
    /// With a screen reader reading the 1,000-row table, the window keeps its accessibility tree and brings it up to
    /// date after each frame, and (where AccessKit's library is shipped) writes the adapter's update. After a frame
    /// that selects a row, hovers, scrolls or swaps two rows, that allocates nothing: no name changed, so no string
    /// is made, and the tree is records, not objects. Only the update is measured; the frames are the gate above.
    /// </summary>
    [Theory]
    [InlineData("select"), InlineData("hover"), InlineData("scroll"), InlineData("swap")]
    public void A_screen_readers_update_after_a_frame_allocates_nothing(string scenario)
    {
        var table = new SignalsTableApp(new CpuHost(TextSystem.CreateDefault()));
        try
        {
            table.Create(1000);
            table.Draw();
            var window = table.Window;
            Action update = AccessKit.Available ? () => window.AccessKitWriteOnly(full: false) : () => window.UpdateAccess(full: false);
            if (AccessKit.Available)
            {
                window.AccessKitWriteOnly(full: true);
            }
            else
            {
                window.UpdateAccess(full: true);
            }

            Action<int> frame = scenario switch
            {
                "select" => i => { table.Select(i % 20); table.Draw(); }
                ,
                "hover" => i => { table.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(3 + i % 10)))); table.Draw(); }
                ,
                "scroll" => i => { table.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, i % 2 == 0 ? -56 : 56), Precise: true)); table.Draw(); }
                ,
                _ => _ => { table.SwapRows(); table.Draw(); }
                ,
            };
            int n = Allocation.WarmUp(i => { frame(i); update(); }, Warmup);
            long bytes = long.MaxValue;
            for (int pass = 0; pass < 3 && bytes > 0; pass++, n += Frames)
            {
                long sum = 0;
                for (int i = n; i < n + Frames; i++)
                {
                    frame(i);
                    long a0 = GC.GetAllocatedBytesForCurrentThread();
                    update();
                    sum += GC.GetAllocatedBytesForCurrentThread() - a0;
                }
                bytes = Math.Min(bytes, sum);
            }
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over {Frames} updates ({bytes / (double)Frames:0.#} B/update)");
            if (scenario is "scroll" or "swap")
            {
                var kept = window.UpdateAccess(full: false);
                kept.LastChange.Should().Be(kept.Pass);
            }
        }
        finally { table.Dispose(); }
    }

    /// <summary>
    /// With a screen reader reading the window, twenty cards, one of them with a field that has the focus, move by their
    /// transforms for nine frames and rest for one. The frames that move send nothing, the one after sends where all of them
    /// came to, and neither allocates.
    /// </summary>
    [Fact]
    public void Transforms_that_move_and_rest_while_a_screen_reader_reads_allocate_nothing() => TestWindow.Run(() =>
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }

        var x = UI.Signal(0f);
        Node field = default;
        using var window = SignalWindow.Mount(new CpuHost(TextSystem.CreateDefault()), () => UI.Div().SizeFull().FlexCol().Children(
            [.. Enumerable.Range(0, 20).Select(i => UI.Div().W(200).H(20).Label("Card " + i).Transform(() => Transform.Translate(x.Value, 0).Then(Transform.Rotate(x.Value)))
                .Child(i == 0 ? field = UI.TextField("Ada").Label("Name") : UI.Div().Size(10).Label("Dot " + i)))]));
        window.Draw();
        field.Focus();
        window.Draw();
        window.AccessKitWriteOnly(full: true);
        var time = Dispatcher.Current;
        time.UseManualTime(time.Now);
        int told = 0, summed = window.AccessPositionsSummed;
        Allocation.Steady(i =>
        {
            if (i % 10 != 9)
            {
                x.Value = (i % 10) + (i / 10 % 2 * 20);
            }

            time.UseManualTime(time.Now + (i % 10 != 9 ? Dispatcher.Ticks(TimeSpan.FromMilliseconds(16)) : UiStore.Rest));
            time.RunDue();
            window.Draw();
            if (window.AccessKitHasNews)
            {
                told++;
                window.AccessKitWriteOnly(full: false);
            }
        }, 200, 200).Should().Be(0);
        told.Should().BeGreaterThan(0);
        (window.AccessPositionsSummed - summed).Should().Be(told * 40, "each rest places the forty nodes once, and nothing else places any");
    });

    static void AssertZero(string scenario, IRenderHost host)
    {
        var frame = Scenario(scenario, host, out var dispose);
        try
        {
            long bytes = Measure(frame);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over {Frames} frames ({bytes / (double)Frames:0.#} B/frame)");
        }
        finally { dispose.Dispose(); }
    }

    static long Measure(Action<int> frame, long budget = 0) => Allocation.Steady(frame, Warmup, Frames, budget);

    /// <summary>
    /// Drawing beyond boxes: a hundred cards fading through their layers; twenty boxes turning (a repaint each
    /// frame); a list scrolled precisely with its scrollbar showing and fading; one eased by wheel notches; one
    /// flung by a drag; a grid of images; a grid of SVG icons (repainted each frame, from cached tiles).
    /// </summary>
    /// <summary>
    /// Layout beyond single-line flex: a 100,000-row virtual list scrolled 7 px a frame (rows reused every few
    /// frames), the same with rows of three heights (measured as they come into view), a grid that fills its
    /// width with columns as that width changes, and a wrapping row of tags as its width changes.
    /// </summary>
    sealed record Next;

    /// <summary>Disposes a window, then puts back what a scenario changed on the thread the tests share.</summary>
    sealed class Restoring(IDisposable inner, Action restore) : IDisposable
    {
        public void Dispose()
        {
            inner.Dispose();
            restore();
        }
    }

    /// <summary>
    /// Framework services: a sweep over forty buttons with hover and press styles; a key binding dispatching an
    /// action to a handler on the focus path; a card dragged with a preview over drop targets that restyle; whole
    /// gestures by finger, a press, its moves and its release each frame, that pan a card, then scroll the page around it,
    /// then hold it; screens swiped back by a finger and let go again, and one pushed over another; and the theme switching between light and dark under a hundred token-bound rows.
    /// </summary>
    static Action<int> ServicesScenario(string name, IRenderHost host, out IDisposable app)
    {
        var U = (Func<Node>)Iodine.CSUI.UI.Div;
        switch (name)
        {
            case "services hover styles":
                {
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                        for (int i = 0; i < 40; i++)
                        {
                            root.Child(U().W(80).H(30).Bg(Rgba.Hex(0x333333)).Hover(static s => s.Bg(Rgba.Hex(0x4C8DFF)))
                                .Active(static s => s.Bg(Rgba.Hex(0x2752C4))).Child(Iodine.CSUI.UI.Text("Button")));
                        }

                        return root;
                    });
                    app = window;
                    window.Draw();
                    return i =>
                    {
                        var p = new Point(12 + i * 13 % 700, 12 + i / 50 % 3 * 34);
                        window.Dispatch(new MouseMoveEvent(p));
                        if (i % 20 == 0)
                        {
                            window.Dispatch(new MouseDownEvent(p, MouseButton.Left));
                        }

                        if (i % 20 == 5)
                        {
                            window.Dispatch(new MouseUpEvent(p, MouseButton.Left));
                        }

                        window.Draw();
                    };
                }
            case "services hover details":
            case "services side transitions":
                {
                    var d = Dispatcher.Current;
                    d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                    bool fades = name == "services side transitions";
                    Rgba grey = Rgba.Hex(0x444444), blue = Rgba.Hex(0x4C8DFF), black = Rgba.Hex(0x000000, 0.4f);
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                        for (int i = 0; i < 40; i++)
                        {
                            var box = U().W(80).H(30).Border(1).BorderColor(grey).Bg(Gradient.Linear(180, grey, blue))
                                .Shadow(new BoxShadow(black, new Point(0, 1), 4, 0), new BoxShadow(black, new Point(0, 4), 12, 0))
                                .Hover(static s => s.BorderBColor(Rgba.Hex(0x7AA7FF)).Bg(Gradient.Linear(180, Rgba.Hex(0x4C8DFF), Rgba.Hex(0x2752C4)))
                                    .Underline().Tracking(0.02f).Shadow(new BoxShadow(Rgba.Hex(0x000000, 0.4f), new Point(0, 1), 4, 0, Inset: true)));
                            root.Child((fades ? box.Transition(StyleProps.Colors, 120) : box).Child(Iodine.CSUI.UI.Text("Button")));
                        }

                        return root;
                    });
                    app = new Timed(window, d);
                    window.Draw();
                    long step = System.Diagnostics.Stopwatch.Frequency / 1000 * 16;
                    return i =>
                    {
                        d.UseManualTime(d.Now + step);
                        window.Dispatch(new MouseMoveEvent(new Point(12 + i / 4 * 84 % 700, 12 + i / 50 % 3 * 34)));
                        window.Draw();
                    };
                }
            case "services state signals":
                {
                    var tint = Iodine.CSUI.UI.Signal(0);
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                        for (int i = 0; i < 40; i++)
                        {
                            root.Child(U().W(80).H(30).Bg(Rgba.Hex(0x333333))
                                .Hover(s => s.Bg(Rgba.Hex(tint.Value % 2 == 0 ? 0x4C8DFFu : 0x2752C4u))));
                        }

                        return root;
                    });
                    app = window;
                    window.Draw();
                    return i =>
                    {
                        window.Dispatch(new MouseMoveEvent(new Point(12 + i * 13 % 700, 12 + i / 50 % 3 * 34)));
                        window.Draw();
                        tint.Value = i;
                        window.Draw();
                    };
                }

            case "services focus ring":
                {
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                        for (int i = 0; i < 40; i++)
                        {
                            root.Child(U().W(80).H(30).Bg(Rgba.Hex(0x333333)).Rounded(6).Focusable().Child(Iodine.CSUI.UI.Text("Button")));
                        }

                        return root;
                    });
                    app = window;
                    window.Draw();
                    return i =>
                    {
                        window.Dispatch(new KeyDownEvent(Key.Tab, i % 7 == 6 ? Modifiers.Shift : Modifiers.None));
                        window.Draw();
                    };
                }
            case "services transitions":
                {
                    var d = Dispatcher.Current;
                    d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                        for (int i = 0; i < 40; i++)
                        {
                            root.Child(U().W(80).H(30).Bg(Rgba.Hex(0x333333)).Border(1).BorderColor(Rgba.Hex(0x444444))
                                .Hover(static s => s.Bg(Rgba.Hex(0x4C8DFF)).BorderColor(Rgba.Hex(0x7AA7FF)))
                                .Active(static s => s.Bg(Rgba.Hex(0x2752C4)))
                                .Transition(StyleProps.Colors, 120)
                                .Child(Iodine.CSUI.UI.Text("Button")));
                        }

                        return root;
                    });
                    app = new Timed(window, d);
                    window.Draw();
                    var spots = new List<Point>();
                    foreach (var c in window.Root.ChildNodes)
                    {
                        spots.Add(c.WindowPosition + new Point(10, 10));
                    }

                    long step = System.Diagnostics.Stopwatch.Frequency / 1000 * 16;
                    return i =>
                    {
                        d.UseManualTime(d.Now + step);
                        var p = spots[i * 7 % spots.Count];
                        window.Dispatch(new MouseMoveEvent(p));
                        if (i % 20 == 0)
                        {
                            window.Dispatch(new MouseDownEvent(p, MouseButton.Left));
                        }

                        if (i % 20 == 5)
                        {
                            window.Dispatch(new MouseUpEvent(p, MouseButton.Left));
                        }

                        window.Draw();
                    };
                }
            case "services state effects":
                {
                    var d = Dispatcher.Current;
                    d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                        for (int i = 0; i < 40; i++)
                        {
                            root.Child(U().W(80).H(30).Bg(Rgba.Hex(0x333333)).OnClick(static _ => { })
                                .Hover(static s => s.Opacity(0.7f))
                                .Active(static s => s.Scale(0.95f))
                                .Transition(StyleProps.Opacity | StyleProps.Transform, 120)
                                .Child(Iodine.CSUI.UI.Text("Button")));
                        }

                        return root;
                    });
                    app = new Timed(window, d);
                    window.Draw();
                    var spots = new List<Point>();
                    foreach (var c in window.Root.ChildNodes)
                    {
                        spots.Add(c.WindowPosition + new Point(10, 10));
                    }

                    long step = System.Diagnostics.Stopwatch.Frequency / 1000 * 16;
                    return i =>
                    {
                        d.UseManualTime(d.Now + step);
                        var p = spots[i * 7 % spots.Count];
                        window.Dispatch(new MouseMoveEvent(p));
                        if (i % 20 == 0)
                        {
                            window.Dispatch(new MouseDownEvent(p, MouseButton.Left));
                        }

                        if (i % 20 == 5)
                        {
                            window.Dispatch(new MouseUpEvent(p, MouseButton.Left));
                        }

                        window.Draw();
                    };
                }
            case "services actions":
                {
                    int count = 0;
                    Node field = default;
                    var mode = Iodine.CSUI.UI.Signal("normal");
                    var window = SignalWindow.Mount(host, () => U().SizeFull().KeyContext("Workspace").OnAction<Next>(_ => count++).Child(
                        U().KeyContext("List").KeyContext("mode", () => mode.Value).Child(field = U().W(100).H(40).Focusable())));
                    window.Keymap = new Keymap().Bind("down", new Next(), "List").Bind("secondary-k down", new Next())
                        .Bind("up", new Next(), "Workspace > List && (mode == normal || mode == visual) && !Editor");
                    app = window;
                    window.Draw();
                    field.Focus();
                    window.Dispatch(new KeyDownEvent(Key.Down));
                    window.Dispatch(new KeyDownEvent(Key.K, ModifierKeys.Primary));
                    window.Dispatch(new KeyDownEvent(Key.Down));
                    window.Dispatch(new KeyDownEvent(Key.Up));
                    count.Should().Be(3);
                    return i =>
                    {
                        if (i % 3 == 0)
                        {
                            window.Dispatch(new KeyDownEvent(Key.K, ModifierKeys.Primary));
                        }

                        if (i % 4 == 0)
                        {
                            mode.Value = i % 8 == 0 ? "visual" : "normal";
                        }

                        window.Dispatch(new KeyDownEvent(Key.Down));
                        window.Dispatch(new KeyDownEvent(Key.Up));
                        window.Draw();
                    };
                }
            case "services activate":
                {
                    int clicks = 0;
                    Node button = default;
                    var window = SignalWindow.Mount(host, () => U().SizeFull().P(8).Child(
                        button = U().W(100).H(30).Focusable().Bg(Rgba.Hex(0x333333)).Active(static s => s.Bg(Rgba.Hex(0x2752C4)))
                            .OnClick(_ => clicks++).Child(Iodine.CSUI.UI.Text("Save"))));
                    app = window;
                    window.Draw();
                    button.Focus();
                    window.Dispatch(new KeyDownEvent(Key.Enter));
                    window.Dispatch(new KeyDownEvent(Key.Space));
                    window.Dispatch(new KeyUpEvent(Key.Space));
                    clicks.Should().Be(2);
                    return i =>
                    {
                        switch (i % 4)
                        {
                            case 0: window.Dispatch(new KeyDownEvent(Key.Enter)); break;
                            case 1: window.Dispatch(new KeyDownEvent(Key.Space)); break;
                            case 2: window.Dispatch(new KeyDownEvent(Key.Space, IsRepeat: true)); break;
                            default: window.Dispatch(new KeyUpEvent(Key.Space)); break;
                        }
                        window.Draw();
                    };
                }
            case "services provided theme":
                {
                    var dark = new Signal<bool>(false);
                    IReadOnlyList<int> items = [1, 2, 3, 4, 5, 6, 7, 8];
                    Node first = default;
                    var window = SignalWindow.Mount(host, () => U().SizeFull().Bg(static t => t.Background).P(8).Child(
                        Iodine.CSUI.UI.ProvideTheme(() => dark.Value ? Iodine.CSUI.Theme.Dark : Iodine.CSUI.Theme.Light, () =>
                        {
                            var panel = U().FlexCol().Gap(2).Bg(static t => t.Surface);
                            for (int r = 0; r < 50; r++)
                            {
                                var row = U().H(6).Bg(static t => t.Surface)
                                    .Hover(static s => s.Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Focus));
                                if (r == 0)
                                {
                                    first = row;
                                }

                                panel.Child(row);
                            }
                            panel.Child(Iodine.CSUI.UI.TextField("search").W(200));
                            panel.Child(Iodine.CSUI.UI.VirtualList(() => items, 10, static _ => Iodine.CSUI.UI.Div().H(10))
                                .H(40).Bg(static t => t.SurfaceRaised));
                            return panel;
                        })));
                    app = window;
                    window.Draw();
                    window.Dispatch(new MouseMoveEvent(new Point(first.WindowPosition.X + 2, first.WindowPosition.Y + 2)));
                    window.Draw();
                    first.Style.Background.Should().Be(Iodine.CSUI.Theme.Light.SurfaceRaised);
                    dark.Value = true;
                    window.Draw();
                    first.Style.Background.Should().Be(Iodine.CSUI.Theme.Dark.SurfaceRaised);
                    return i =>
                    {
                        if (i % 4 == 0)
                        {
                            dark.Value = !dark.Peek();
                        }

                        window.Draw();
                    };
                }
            case "services slider":
            case "services slider transformed":
                {
                    var slider = new Iodine.Headless.CSUI.Slider(0);
                    Node control = default;
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().P(40).Child(slider.Root(U().W(400)).Child(
                            control = slider.Control(U().W(400).H(20)).Child(slider.Track(U().SizeFull().Bg(Rgba.Hex(0x333333))).Children(
                                slider.Indicator(U().Bg(Rgba.Hex(0x4C8DFF))), slider.Thumb(U().W(20).H(20).Bg(Rgba.Hex(0xFFFFFF)))))));
                        return name == "services slider" ? root : root.Transform(Transform.Scale(1.25f, 0.8f).About(0, 0));
                    });
                    app = window;
                    window.Draw();
                    window.Dispatch(new MouseDownEvent(control.ToWindow(new Point(20, 10)), MouseButton.Left));
                    window.Draw();
                    double before = slider.Value;
                    window.Dispatch(new MouseMoveEvent(control.ToWindow(new Point(300, 10))));
                    window.Draw();
                    slider.Value.Should().NotBe(before);
                    return i =>
                    {
                        window.Dispatch(new MouseMoveEvent(control.ToWindow(new Point(20 + i * 7 % 360, 10))));
                        window.Draw();
                    };
                }
            case "services drag":
                {
                    Node source = default;
                    var targets = new Node[6];
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().Flex().Gap(8).P(8);
                        root.Child(source = U().W(80).H(40).Bg(Rgba.Hex(0x333333)).Draggable(static () => "card",
                            static c => Iodine.CSUI.UI.Div().W(80).H(40).Bg(Rgba.Hex(0x4C8DFF)).Child(Iodine.CSUI.UI.Text(c))));
                        for (int t = 0; t < targets.Length; t++)
                        {
                            root.Child(targets[t] = U().W(100).H(100).Bg(Rgba.Hex(0x222222)).OnDrop<string>(static (_, _) => { })
                                .DragOver(static s => s.Bg(Rgba.Hex(0x30A46C))));
                        }

                        return root;
                    });
                    app = window;
                    window.Draw();
                    var start = new Point(source.WindowPosition.X + 10, source.WindowPosition.Y + 10);
                    window.Dispatch(new MouseDownEvent(start, MouseButton.Left));
                    window.Dispatch(new MouseMoveEvent(new Point(start.X + 40, start.Y)));
                    window.Draw();
                    window.IsDragging.Should().BeTrue();
                    return i =>
                    {
                        window.Dispatch(new MouseMoveEvent(new Point(140 + i * 7 % 640, 50)));
                        window.Draw();
                    };
                }
            case "services gestures":
                {
                    var d = Dispatcher.Current;
                    d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                    Node page = default;
                    int pans = 0, holds = 0;
                    var window = SignalWindow.Mount(host, () => page = U().SizeFull().FlexCol().OverflowYScroll().DragScroll().Children(
                        U().Size(200).FlexNone().OnMouseUp(static _ => { }).OnClick(static _ => { })
                            .OnPan(e => { pans += e.Phase == PanPhase.Ended ? 1 : 0; return true; }, Orientation.Horizontal)
                            .OnLongPress(_ => { holds++; return true; }),
                        U().H(4000).FlexNone()));
                    app = new Restoring(window, d.UseRealTime);
                    window.Draw();
                    return i =>
                    {
                        int taken = pans + holds;
                        page.ScrollOffset = default;
                        window.Draw();
                        bool across = i % 3 == 0, down = i % 3 == 1;
                        window.Dispatch(new MouseDownEvent(new Point(100, 100), MouseButton.Left, Modifiers.None, 1, PointerKind.Touch));
                        for (int step = 1; step <= 4; step++)
                        {
                            window.Dispatch(new MouseMoveEvent(new Point(across ? 100 + 10 * step : 100, down ? 100 - 10 * step : 100), Modifiers.None, PointerKind.Touch));
                            window.Draw();
                        }

                        if (!across && !down)
                        {
                            d.AdvanceTime(TimeSpan.FromMilliseconds(500));
                        }

                        float scrolled = page.ScrollOffset.Y;
                        window.Dispatch(new MouseUpEvent(new Point(across ? 140 : 100, down ? 60 : 100), MouseButton.Left, Modifiers.None, PointerKind.Touch));
                        window.Draw();
                        if (scrolled != (down ? 40 : 0) || pans + holds != taken + (down ? 0 : 1))
                        {
                            throw new InvalidOperationException($"frame {i}: scrolled {scrolled}, {pans} pans and {holds} long presses after {taken}");
                        }
                    };
                }
            case "services screens":
            case "services screens push":
                {
                    var d = Dispatcher.Current;
                    d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                    var before = PlatformConventions.Current;
                    PlatformConventions.Current = PlatformConventions.IOS;
                    bool pushes = name.EndsWith("push");
                    var path = new ScreenPath<int>(0, 1);
                    ScreenStack<int> stack = null!;
                    var window = SignalWindow.Mount(host, () =>
                    {
                        stack = new ScreenStack<int>(path, screen => U().SizeFull().FlexCol().Bg(Rgba.White).Children(
                            U().H(44).FlexNone().Child(Iodine.CSUI.UI.Text(screen.Value == 0 ? "All" : "One")),
                            U().Flex1().OverflowYScroll().Child(U().H(4000).FlexNone())))
                        { Title = static at => at == 0 ? "All" : "One" };
                        return U().SizeFull().Children(
                            stack.Host(U().SizeFull()),
                            U().Absolute().Top(0).Left(0).H(44).Child(Iodine.CSUI.UI.Text("Title")).Opacity(() => stack.Cover));
                    });
                    app = new Restoring(window, () =>
                    {
                        PlatformConventions.Current = before;
                        d.UseRealTime();
                    });
                    window.Draw();
                    ScreenPose placed = default, last = default;
                    if (pushes)
                    {
                        var slide = ScreenMotion.Slide;
                        stack.Motion = slide with { Front = (cover, size) => placed = slide.Front!(cover, size), Duration = TimeSpan.FromDays(1), Easing = Easing.Linear };
                        path.Push(2);
                        window.Draw();
                    }

                    void Touch(int step) => window.Dispatch(new MouseMoveEvent(new Point(5 + 40 * step, 300), Modifiers.None, PointerKind.Touch));

                    return i =>
                    {
                        int step = i % 40;
                        if (pushes)
                        {
                            if (!stack.IsMoving)
                            {
                                throw new InvalidOperationException($"frame {i}: the push is over");
                            }

                            if (placed == last)
                            {
                                throw new InvalidOperationException($"frame {i}: the one before moved nothing");
                            }

                            last = placed;
                        }
                        else if (step == 0)
                        {
                            if (stack.IsMoving)
                            {
                                throw new InvalidOperationException($"frame {i}: the last swipe goes on");
                            }

                            window.Dispatch(new MouseDownEvent(new Point(5, 300), MouseButton.Left, Modifiers.None, 1, PointerKind.Touch));
                        }
                        else if (step <= 10)
                        {
                            Touch(step);
                            if (!stack.IsSwiping)
                            {
                                throw new InvalidOperationException($"frame {i}: the finger swipes nothing");
                            }
                        }
                        else if (step == 11)
                        {
                            Touch(9);
                            window.Dispatch(new MouseUpEvent(new Point(365, 300), MouseButton.Left, Modifiers.None, PointerKind.Touch) { IsCanceled = true });
                        }

                        d.AdvanceTime(TimeSpan.FromMilliseconds(16));
                        window.Draw();
                    };
                }
            case "services fingers":
                {
                    var d = Dispatcher.Current;
                    d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                    var before = PlatformConventions.Current;
                    PlatformConventions.Current = PlatformConventions.IOS;
                    Node page = default;
                    int clicks = 0, pinches = 0;
                    var window = SignalWindow.Mount(host, () => U().SizeFull().FlexRow().Children(
                        page = U().Flex1().HFull().FlexCol().OverflowYScroll().DragScroll()
                            .OnPinch(e => { pinches += e.Phase == PinchPhase.Ended ? 1 : 0; return true; })
                            .Child(U().H(4000).FlexNone().OnMouseUp(static _ => { })),
                        U().Size(200).FlexNone().Active(static s => s.Opacity(0.5f)).OnClick(_ => clicks++)));
                    app = new Restoring(window, () =>
                    {
                        PlatformConventions.Current = before;
                        d.UseRealTime();
                    });
                    window.Draw();

                    void Down(byte finger, float x, float y) =>
                        window.Dispatch(new MouseDownEvent(new Point(x, y), MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = finger });
                    void Move(byte finger, float x, float y) =>
                        window.Dispatch(new MouseMoveEvent(new Point(x, y), Modifiers.None, PointerKind.Touch) { PointerId = finger });
                    void Up(byte finger, float x, float y, bool canceled = false) =>
                        window.Dispatch(new MouseUpEvent(new Point(x, y), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = finger, IsCanceled = canceled });

                    return i =>
                    {
                        int told = clicks + pinches;
                        bool pinch = i % 2 == 0;
                        Down(1, 100, 300);
                        Down(2, pinch ? 200 : 1200, pinch ? 300 : 100);
                        for (int step = 1; step <= 4; step++)
                        {
                            Move(1, pinch ? 100 - 10 * step : 100, 300 + 20 * step);
                            if (pinch)
                            {
                                Move(2, 200 + 10 * step, 300 - 20 * step);
                            }

                            d.AdvanceTime(TimeSpan.FromMilliseconds(8));
                            window.Draw();
                        }

                        Up(2, pinch ? 240 : 1200, pinch ? 220 : 100);
                        Down(3, 300, 400);
                        Up(1, pinch ? 60 : 100, 380);
                        Up(3, 300, 400, canceled: true);
                        d.AdvanceTime(TimeSpan.FromMilliseconds(8));
                        window.Draw();
                        if (clicks + pinches != told + 1 || page.ScrollOffset.Y != 0)
                        {
                            throw new InvalidOperationException($"frame {i}: {clicks} clicks and {pinches} pinches after {told}, scrolled {page.ScrollOffset.Y}");
                        }
                    };
                }
            default:
                {
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = U().SizeFull().Bg(static t => t.Background).P(8);
                        for (int r = 0; r < 100; r++)
                        {
                            root.Child(U().H(6).Bg(static t => t.Surface).BorderColor(static t => t.Border).Border()
                                .Hover(static s => s.Bg(Themes.App.SurfaceRaised)));
                        }

                        return root;
                    });
                    app = new Restore(window);
                    window.Draw();
                    return i =>
                    {
                        if (i % 4 == 0)
                        {
                            Themes.Mode = Themes.Mode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
                        }

                        window.Draw();
                    };
                }
        }
    }

    /// <summary>Text made of parts: one of them bound to a number, and links that a pointer moves across.</summary>
    static Action<int> TextParts(bool hover, IRenderHost host, out IDisposable app)
    {
        var said = new string[7];
        for (int i = 0; i < said.Length; i++)
        {
            said[i] = new string('x', i * 3) + " boats";
        }

        var boats = new Signal<int>(0);
        Node link = default, text = default;
        var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().ItemsStart().P(20).Child(text = Iodine.CSUI.UI.Text(
            "The harbour has ", Iodine.CSUI.UI.Text(() => said[boats.Value]).Bold(), " moored. Read ",
            link = Iodine.CSUI.UI.Text("the harbour master's notes").TextColor(Rgba.Hex(0x4C8DFF)).Bg(Rgba.Hex(0x222222)).Rounded(3)
                .Focusable().OnClick(static _ => { }).Hover(static s => s.Underline().Bg(Rgba.Hex(0x333333))),
            " before you go out, and ", Iodine.CSUI.UI.Text("مرحبا 你好 😀").Italic(), ".").W(220)));
        window.Draw();
        app = window;
        var over = link.MiddleInWindow;
        return hover
            ? i =>
            {
                window.Dispatch(new MouseMoveEvent(i % 2 == 0 ? over : new Point(600, 400)));
                if (i % 10 == 0)
                {
                    window.Dispatch(new MouseDownEvent(over, MouseButton.Left));
                    window.Dispatch(new MouseUpEvent(over, MouseButton.Left));
                }

                window.Draw();
            }
            : i => { boats.Value = i % said.Length; window.Draw(); };
    }

    sealed class Timed(SignalWindow window, Dispatcher dispatcher) : IDisposable
    {
        public void Dispose()
        {
            window.Dispose();
            dispatcher.UseRealTime();
        }
    }

    sealed class Restore(SignalWindow window) : IDisposable
    {
        public void Dispose()
        {
            window.Dispose();
            Themes.Mode = ThemeMode.System;
        }
    }

    static Action<int> LayoutScenario(string name, IRenderHost host, out IDisposable app)
    {
        var blue = Rgba.Hex(0x4C8DFF);
        switch (name)
        {
            case "layout virtual" or "layout virtual heights":
                {
                    var labels = new string[100_000];
                    for (int i = 0; i < labels.Length; i++)
                    {
                        labels[i] = "Row " + i;
                    }

                    bool mixed = name == "layout virtual heights";
                    Iodine.CSUI.VirtualList<string> list = null!;
                    var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().Child(
                        list = Iodine.CSUI.UI.VirtualList<string>(() => labels, 24, r =>
                        {
                            var row = Iodine.CSUI.UI.Div().H(24).Px(8).Child(Iodine.CSUI.UI.Text(() => r.Item));
                            if (mixed)
                            {
                                Reactive.Bind(row, () => 24f + r.Index % 3 * 12, static (n, h) => n.StyleRef.Height = h);
                            }

                            return row;
                        }).W(400).H(600)));
                    app = window;
                    window.Draw();
                    var at = new Point(100, 300);
                    for (int k = 0; k < 120; k++) { window.Dispatch(new ScrollWheelEvent(at, new Point(0, -7), Precise: true)); window.Draw(); }
                    for (int k = 0; k < 120; k++) { window.Dispatch(new ScrollWheelEvent(at, new Point(0, 7), Precise: true)); window.Draw(); }
                    (list.Rendered.First == 0).Should().BeTrue();
                    return i =>
                    {
                        window.Dispatch(new ScrollWheelEvent(at, new Point(0, i % 240 < 120 ? -7 : 7), Precise: true));
                        window.Draw();
                    };
                }
            case "layout virtual sideways":
                {
                    var labels = new string[100_000];
                    for (int i = 0; i < labels.Length; i++)
                    {
                        labels[i] = "Card " + i;
                    }

                    var open = Iodine.CSUI.UI.RowState(false, (string s) => s);
                    for (int i = 0; i < 400; i += 5)
                    {
                        open[labels[i]] = true;
                    }

                    Iodine.CSUI.VirtualList<string> list = null!;
                    var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().Child(
                        list = Iodine.CSUI.UI.VirtualList<string>(() => labels, 80, r =>
                        {
                            var wide = open.For(r);
                            var card = Iodine.CSUI.UI.Div().W(80).P(8).Child(Iodine.CSUI.UI.Text(() => r.Item));
                            Reactive.Bind(card, () => wide.Value, static (n, v) => n.StyleRef.Width = v ? 160 : 80);
                            return card;
                        }, orientation: Orientation.Horizontal).W(600).H(100)));
                    app = window;
                    window.Draw();
                    var at = new Point(300, 50);
                    for (int k = 0; k < 120; k++) { window.Dispatch(new ScrollWheelEvent(at, new Point(-60, 0), Precise: true)); window.Draw(); }
                    for (int k = 0; k < 120; k++) { window.Dispatch(new ScrollWheelEvent(at, new Point(60, 0), Precise: true)); window.Draw(); }
                    (list.Rendered.First == 0).Should().BeTrue();
                    return i =>
                    {
                        window.Dispatch(new ScrollWheelEvent(at, new Point(i % 240 < 120 ? -60 : 60, 0), Precise: true));
                        window.Draw();
                    };
                }
            case "layout virtual grid":
                {
                    var labels = new string[100_000];
                    for (int i = 0; i < labels.Length; i++)
                    {
                        labels[i] = "Card " + i;
                    }

                    Iodine.CSUI.VirtualList<string> list = null!;
                    var keys = new SelectableList<string>(new ListCollection<string, string>(() => labels, static s => s, static s => s));
                    var width = Iodine.CSUI.UI.Signal(600f);
                    var window = SignalWindow.Mount(host, () =>
                    {
                        list = Iodine.CSUI.UI.VirtualList<string>(() => labels, 80, r => keys.Row(Iodine.CSUI.UI.Div().P(8)
                            .Bind(() => 60f + r.Index % 3 * 12, static (n, h) => n.StyleRef.Height = h).Child(Iodine.CSUI.UI.Text(() => r.Item)), r, static s => s));
                        keys.Layout = list;
                        return Iodine.CSUI.UI.Div().SizeFull().ItemsStart().Child(
                            keys.Root(list.Node.GridColsFill(120).Gap(8).P(6).H(600).Bind(() => width.Value, static (n, w) => n.StyleRef.Width = w)));
                    });
                    app = window;
                    window.Draw();
                    var at = new Point(300, 300);
                    void Step(int i)
                    {
                        if (i % 60 == 0)
                        {
                            width.Value = i % 120 == 0 ? 400 : 600;
                        }
                        else if (i % 5 == 0)
                        {
                            window.Dispatch(new KeyDownEvent(i % 240 < 120 ? Key.Down : Key.Up));
                        }
                        else
                        {
                            window.Dispatch(new ScrollWheelEvent(at, new Point(0, i % 240 < 120 ? -40 : 40), Precise: true));
                        }

                        window.Draw();
                    }

                    window.Dispatch(new KeyDownEvent(Key.Tab));
                    for (int k = 0; k < 960; k++) { Step(k); }
                    return Step;
                }
            case "layout grid":
                {
                    var width = Iodine.CSUI.UI.Animated(600f);
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var grid = Iodine.CSUI.UI.Div().GridColsFill(120).Gap(8).P(8);
                        Reactive.Bind(grid, () => width.Value, static (n, w) => n.StyleRef.Width = w);
                        for (int i = 0; i < 60; i++)
                        {
                            grid.Child(Iodine.CSUI.UI.Div().AspectSquare().Bg(blue).Rounded(6).Child(Iodine.CSUI.UI.Text("Card")));
                        }

                        return Iodine.CSUI.UI.Div().SizeFull().ItemsStart().Child(grid);
                    });
                    app = window;
                    window.Draw();
                    width.AnimateTo(1000, TimeSpan.FromSeconds(10));
                    window.Draw();
                    Thread.Sleep(2);
                    window.Draw();
                    return i =>
                    {
                        if (i % 30 == 0)
                        {
                            width.AnimateTo(i % 60 == 0 ? 1000 : 400, TimeSpan.FromMilliseconds(40));
                        }

                        window.Draw();
                    };
                }
            case "layout grid dragged":
            case "layout grid columns":
                {
                    var width = Iodine.CSUI.UI.Signal(100f);
                    bool dragged = name == "layout grid dragged";
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var grid = Iodine.CSUI.UI.Div().SizeFull();
                        Reactive.Bind(grid, () => width.Value, dragged
                            ? static (n, w) => n.GridCols(GridTrack.Px(w), GridTrack.Fr(1), GridTrack.Px(400 - w))
                            : static (n, w) => n.GridCols((int)(w * 4) % 5 + 1));
                        for (int i = 0; i < 12; i++)
                        {
                            grid.Child(Iodine.CSUI.UI.Div().H(20).Bg(blue));
                        }

                        return grid;
                    });
                    app = window;
                    window.Draw();
                    return _ =>
                    {
                        width.Value += 0.25f;
                        window.Draw();
                    };
                }
            case "layout grid areas":
                {
                    var width = Iodine.CSUI.UI.Animated(600f);
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var page = Iodine.CSUI.UI.Div().GridAreas("head head", "side main").GridCols(GridTracks.Named("side-line", 160, "main-line", GridTrack.Fr(1))).Gap(8);
                        Reactive.Bind(page, () => width.Value, static (n, w) => n.StyleRef.Width = w);
                        page.Child(Iodine.CSUI.UI.Div().GridArea("head").Child(Iodine.CSUI.UI.Text("Title")));
                        var side = Iodine.CSUI.UI.Div().GridArea("side").GridCols(GridTrack.Auto, GridTrack.Fr(1)).Gap(4);
                        for (int i = 0; i < 8; i++)
                        {
                            side.Child(Iodine.CSUI.UI.Div().GridCols(GridTracks.Subgrid).ColSpan(2).Children(Iodine.CSUI.UI.Text(i % 2 == 0 ? "Label" : "A longer label"), Iodine.CSUI.UI.Text("Value")));
                        }

                        var main = Iodine.CSUI.UI.Div().GridArea("main").GridColsFill(140).Gap(8).GridDense();
                        for (int i = 0; i < 12; i++)
                        {
                            main.Child(Iodine.CSUI.UI.Div().GridRows(GridTracks.Subgrid).RowSpan(2).ColSpan(i % 5 == 0 ? 2 : 1).P(6).Bg(blue).Children(
                                Iodine.CSUI.UI.Text(i % 3 == 0 ? "A card with a longer title" : "Card"), Iodine.CSUI.UI.Text("Its body")));
                        }

                        page.Child(side);
                        page.Child(main);
                        return Iodine.CSUI.UI.Div().SizeFull().ItemsStart().Child(page);
                    });
                    app = window;
                    window.Draw();
                    width.AnimateTo(1000, TimeSpan.FromSeconds(10));
                    window.Draw();
                    Thread.Sleep(2);
                    window.Draw();
                    return i =>
                    {
                        if (i % 30 == 0)
                        {
                            width.AnimateTo(i % 60 == 0 ? 1000 : 400, TimeSpan.FromMilliseconds(40));
                        }

                        window.Draw();
                    };
                }
            default:
                {
                    var width = Iodine.CSUI.UI.Animated(600f);
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var tags = Iodine.CSUI.UI.Div().Flex().FlexWrap().Gap(6).P(8);
                        Reactive.Bind(tags, () => width.Value, static (n, w) => n.StyleRef.Width = w);
                        for (int i = 0; i < 80; i++)
                        {
                            tags.Child(Iodine.CSUI.UI.Div().Px(8).Py(4).Bg(blue).Rounded(10).Child(Iodine.CSUI.UI.Text(i % 3 == 0 ? "tag" : i % 3 == 1 ? "a longer tag" : "#42")));
                        }

                        return Iodine.CSUI.UI.Div().SizeFull().ItemsStart().Child(tags);
                    });
                    app = window;
                    window.Draw();
                    width.AnimateTo(1000, TimeSpan.FromSeconds(10));
                    window.Draw();
                    Thread.Sleep(2);
                    window.Draw();
                    return i =>
                    {
                        if (i % 30 == 0)
                        {
                            width.AnimateTo(i % 60 == 0 ? 1000 : 300, TimeSpan.FromMilliseconds(40));
                        }

                        window.Draw();
                    };
                }
        }
    }

    static Action<int> DrawScenario(string name, IRenderHost host, out IDisposable app)
    {
        var red = Rgba.Hex(0xE5484D);
        var blue = Rgba.Hex(0x4C8DFF);
        switch (name)
        {
            case "draw subpixel text":
                {
                    var colour = new Signal<Rgba>(new Rgba(0, 0, 0, 1));
                    var turn = new Signal<Transform>(Transform.Identity);
                    var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().Bg(Rgba.White).Children(
                        Iodine.CSUI.UI.Text("Subpixel text, drawn per colour channel: 0123456789").TextSize(13).TextColor(() => colour.Value),
                        Iodine.CSUI.UI.Div().W(300).Transform(() => turn.Value).Child(Iodine.CSUI.UI.Text("Turned text, in grey").TextSize(13))));
                    app = window;
                    window.Draw();
                    return i =>
                    {
                        colour.Value = (i & 1) == 0 ? new Rgba(0.1f, 0.1f, 0.1f, 1) : new Rgba(0, 0, 0, 1);
                        turn.Value = Transform.Rotate(i % 8);
                        window.Draw();
                    };
                }
            case "draw colour glyphs":
                {
                    var family = host.Text.Fonts.AddFile(TestColorFont.Path, "Iodine Test Color");
                    Rgba[] colours = [new Rgba(0, 0, 0, 1), new Rgba(1, 1, 1, 0.5f), new Rgba(1, 1, 1, 1), new Rgba(0, 0, 0, 0.5f)];
                    var colour = new Signal<Rgba>(colours[0]);
                    var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().Child(
                        Iodine.CSUI.UI.Text("ABCDEFGHIJ ABCDEFGHIJ").Font(family).TextSize(32).TextColor(() => colour.Value)));
                    app = window;
                    window.Draw();
                    return i => { colour.Value = colours[i & 3]; window.Draw(); };
                }
            case "draw fade":
                {
                    var opacity = new Animated<float>[100];
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = Iodine.CSUI.UI.Div().SizeFull().Flex().P(10).Gap(4);
                        for (int i = 0; i < opacity.Length; i++)
                        {
                            var o = opacity[i] = Iodine.CSUI.UI.Animated(1f);
                            root.Child(Iodine.CSUI.UI.Div().W(40).H(40).Bg(red).Rounded(6).Opacity(() => o.Value)
                                .Child(Iodine.CSUI.UI.Text("A")));
                        }
                        return root;
                    });
                    app = window;
                    window.Draw();
                    int version = window.Scene.Version;
                    opacity[0].AnimateTo(0.2f, TimeSpan.FromSeconds(10));
                    window.Draw();
                    Thread.Sleep(2);
                    window.Draw();
                    opacity[0].Peek().Should().NotBe(1f);
                    window.Scene.Version.Should().Be(version);
                    return i =>
                    {
                        if (i % 20 == 0)
                        {
                            foreach (var o in opacity)
                            {
                                o.AnimateTo(i % 40 == 0 ? 0.2f : 1f, TimeSpan.FromMilliseconds(30));
                            }
                        }

                        window.Draw();
                    };
                }
            case "draw backdrop":
            case "draw backdrop moving":
                {
                    var x = Iodine.CSUI.UI.Signal(0f);
                    bool moving = name.EndsWith("moving", StringComparison.Ordinal);
                    var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().Children(
                        Iodine.CSUI.UI.Div().Absolute().Top(40).W(120).H(120).Bg(red).Rounded(12).Transform(() => moving ? Transform.Identity : Transform.Translate(x.Value, 0)),
                        Iodine.CSUI.UI.Div().Absolute().Left(60).Top(60).W(300).H(160).Rounded(16).BackdropBlur(12).Bg(blue.WithAlpha(0.3f))
                            .Transform(() => moving ? Transform.Translate(x.Value, 0) : Transform.Identity)
                            .Child(Iodine.CSUI.UI.Text("Frosted")),
                        Iodine.CSUI.UI.Div().Absolute().Left(420).Top(60).W(200).H(160).Rounded(16).BackdropBlur(6).Bg(blue.WithAlpha(0.2f))));
                    app = window;
                    window.Draw();
                    return i =>
                    {
                        x.Value = i % 40 * 3;
                        window.Draw();
                    };
                }
            case "draw glass":
            case "draw glass press":
                {
                    var x = Iodine.CSUI.UI.Signal(0f);
                    bool press = name.EndsWith("press", StringComparison.Ordinal);
                    var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().Children(
                        Iodine.CSUI.UI.Div().Absolute().Top(40).W(120).H(120).Bg(red).Rounded(12).Transform(() => Transform.Translate(x.Value, 0)),
                        Iodine.CSUI.UI.Div().Absolute().Left(60).Top(60).W(300).H(200).Rounded(30).Glass()
                            .Child(Iodine.CSUI.UI.Text("Glass")),
                        Iodine.CSUI.UI.Div().Absolute().Left(0).Top(300).W(500).H(80).GlassGroup(40).Children(
                            Iodine.CSUI.UI.Div().Absolute().Left(100).Size(60).Rounded(30).Glass(() => new Glass { Tint = blue.WithAlpha(x.Value / 200) }),
                            Iodine.CSUI.UI.Div().Absolute().Left(180).Size(60).Rounded(30).Glass(Glass.Regular with { Interactive = true }).Transform(() => Transform.Translate(-x.Value / 4, 0)),
                            Iodine.CSUI.UI.Div().Absolute().Left(300).Size(60).Rounded(30).Glass(Glass.Clear with { Interactive = true }))));
                    app = window;
                    window.Draw();
                    return i =>
                    {
                        x.Value = i % 40 * 3;
                        if (press && i % 20 == 0)
                        {
                            var at = new Point(330, 330);
                            window.Dispatch(i % 40 == 0 ? new MouseDownEvent(at, MouseButton.Left) : new MouseUpEvent(at, MouseButton.Left));
                        }

                        window.Draw();
                    };
                }
            case "draw spin":
                {
                    var angle = Iodine.CSUI.UI.Animated(0f);
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = Iodine.CSUI.UI.Div().SizeFull().Flex().P(20).Gap(20);
                        for (int i = 0; i < 20; i++)
                        {
                            root.Child(Iodine.CSUI.UI.Div().W(40).H(40).Bg(blue).Rounded(8).OverflowHidden()
                                .Transform(() => Transform.Rotate(angle.Value))
                                .Child(Iodine.CSUI.UI.Div().W(20).H(60).Bg(red)));
                        }

                        return root;
                    });
                    app = window;
                    window.Draw();
                    angle.AnimateTo(360, TimeSpan.FromSeconds(10));
                    window.Draw();
                    Thread.Sleep(2);
                    window.Draw();
                    angle.Peek().Should().NotBe(0f);
                    return i =>
                    {
                        if (i % 20 == 0)
                        {
                            angle.AnimateTo(i % 40 == 0 ? 360 : 0, TimeSpan.FromMilliseconds(30));
                        }

                        window.Draw();
                    };
                }
            case "draw stretch":
                {
                    var conventions = PlatformConventions.Current;
                    PlatformConventions.Current = conventions with { ElasticScroll = true };
                    Node list = default;
                    var window = SignalWindow.Mount(host, () =>
                    {
                        list = Iodine.CSUI.UI.Div().W(400).H(600).OverflowYScroll();
                        for (int i = 0; i < 60; i++)
                        {
                            list.Child(Iodine.CSUI.UI.Div().H(30).FlexNone().Bg(i % 2 == 0 ? red : blue).Child(Iodine.CSUI.UI.Text("row")));
                        }

                        return Iodine.CSUI.UI.Div().SizeFull().Child(list);
                    });
                    app = new Restoring(window, () => PlatformConventions.Current = conventions);
                    window.Draw();
                    var at = new Point(100, 300);
                    return i =>
                    {
                        switch (i % 40)
                        {
                            case 0: window.Dispatch(new ScrollWheelEvent(at, new Point(0, 30), Precise: true) { Phase = ScrollPhase.Changed }); break;
                            case 10: window.Dispatch(new ScrollWheelEvent(at, new Point(0, 5), Precise: true) { Phase = ScrollPhase.Momentum }); break;
                            case 20: window.Dispatch(new ScrollWheelEvent(at, new Point(0, -2000), Precise: true) { Phase = ScrollPhase.Changed }); break;
                            case 30: window.Dispatch(new ScrollWheelEvent(at, new Point(0, -40), Precise: true) { Phase = ScrollPhase.Momentum }); break;
                            case 35: window.Dispatch(new ScrollWheelEvent(at, new Point(0, 2000), Precise: true) { Phase = ScrollPhase.Began }); break;
                        }

                        window.Draw();
                    };
                }

            case "services pen":
                {
                    var pen = new PenInput();
                    float width = 0;
                    Node sheet = default;
                    var window = SignalWindow.Mount(host, () =>
                        sheet = Iodine.CSUI.UI.Canvas(c => c.StrokeLine([new Point(10, 10), new Point(200, 10 + width)], 1 + width, blue)).W(400).H(400)
                            .OnMouseMove(e =>
                            {
                                foreach (var s in e.Pen!.Samples)
                                {
                                    width = s.Pressure * 20;
                                }

                                sheet.InvalidatePaint();
                            }));
                    app = window;
                    window.Draw();
                    window.Dispatch(new MouseDownEvent(new Point(20, 20), MouseButton.Left, Pointer: PointerKind.Pen) { Pen = pen });
                    return i =>
                    {
                        pen.Clear();
                        for (int k = 0; k < 4; k++)
                        {
                            pen.Add(new PenSample(new Point(20 + i % 90 + k, 60), (i % 10 + k) / 14f) { Altitude = 40, Azimuth = i % 360 });
                            pen.Predict(new PenSample(new Point(24 + i % 90 + k, 60), 0.5f));
                        }

                        window.Dispatch(new MouseMoveEvent(pen.Latest.Position, Pointer: PointerKind.Pen) { Pen = pen });
                        window.Draw();
                    };
                }

            case "draw trackpad":
                {
                    var conventions = PlatformConventions.Current;
                    PlatformConventions.Current = PlatformConventions.IOS;
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var list = Iodine.CSUI.UI.Div().W(400).H(600).OverflowYScroll();
                        for (int i = 0; i < 60; i++)
                        {
                            list.Child(Iodine.CSUI.UI.Div().H(30).FlexNone().Bg(i % 2 == 0 ? red : blue).Child(Iodine.CSUI.UI.Text("row")));
                        }

                        return Iodine.CSUI.UI.Div().SizeFull().Child(list);
                    });
                    app = new Restoring(window, () => PlatformConventions.Current = conventions);
                    window.Draw();
                    var at = new Point(100, 300);
                    return i =>
                    {
                        float way = i % 80 < 40 ? -1 : 1;
                        switch (i % 40)
                        {
                            case 0: window.Dispatch(new ScrollWheelEvent(at, new Point(0, 9 * way), Precise: true) { Phase = ScrollPhase.Began }); break;
                            case < 8: window.Dispatch(new ScrollWheelEvent(at, new Point(0, 9 * way), Precise: true) { Phase = ScrollPhase.Changed }); break;
                            case 8: window.Dispatch(new ScrollWheelEvent(at, default, Precise: true) { Phase = ScrollPhase.Ended, Velocity = new Point(0, 3000 * way) }); break;
                        }

                        window.Draw();
                    };
                }

            case "draw pinch":
                {
                    var zoom = Iodine.CSUI.UI.Signal(1f);
                    var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().Child(
                        Iodine.CSUI.UI.Div().W(400).H(300).Bg(blue)
                            .Transform(() => Transform.Scale(zoom.Value))
                            .OnPinch(p =>
                            {
                                zoom.Value = Math.Clamp(zoom.Value * p.Scale, 0.5f, 2f);
                                return true;
                            })
                            .Child(Iodine.CSUI.UI.Text("map"))));
                    app = window;
                    window.Draw();
                    var at = new Point(100, 100);
                    return i =>
                    {
                        int k = i % 20;
                        window.Dispatch(new PinchEvent(at, k == 0 || k == 19 ? 1 : i % 40 < 20 ? 1.02f : 0.98f,
                            k == 0 ? PinchPhase.Began : k == 19 ? PinchPhase.Ended : PinchPhase.Changed));
                        window.Draw();
                    };
                }

            case "layout sticky":
                {
                    Node list = default;
                    var window = SignalWindow.Mount(host, () =>
                    {
                        list = Iodine.CSUI.UI.Div().W(400).H(600).OverflowYScroll();
                        for (int s = 0; s < 20; s++)
                        {
                            var section = Iodine.CSUI.UI.Div().FlexNone().FlexCol().Child(
                                Iodine.CSUI.UI.Div().H(28).FlexNone().Bg(blue).Sticky(top: 0).Child(Iodine.CSUI.UI.Text("section")));
                            for (int i = 0; i < 10; i++)
                            {
                                section.Child(Iodine.CSUI.UI.Div().H(30).FlexNone().Bg(i % 2 == 0 ? red : Rgba.White).Child(Iodine.CSUI.UI.Text("row")));
                            }

                            list.Child(section);
                        }

                        return Iodine.CSUI.UI.Div().SizeFull().Child(list);
                    });
                    app = window;
                    window.Draw();
                    var at = new Point(100, 300);
                    return i =>
                    {
                        window.Dispatch(new ScrollWheelEvent(at, new Point(0, i % 80 < 40 ? -37 : 37), Precise: true));
                        window.Draw();
                    };
                }

            case "draw scrollbars" or "draw glide" or "draw fling":
                {
                    Node list = default;
                    var window = SignalWindow.Mount(host, () =>
                    {
                        list = Iodine.CSUI.UI.Div().W(400).H(600).OverflowYScroll();
                        if (name == "draw fling")
                        {
                            list.DragScroll();
                        }

                        for (int i = 0; i < 200; i++)
                        {
                            list.Child(Iodine.CSUI.UI.Div().H(30).FlexNone().Bg(i % 2 == 0 ? red : blue).Child(Iodine.CSUI.UI.Text("row")));
                        }

                        return Iodine.CSUI.UI.Div().SizeFull().Child(list);
                    });
                    app = window;
                    window.ScrollbarLinger = TimeSpan.Zero;
                    window.Draw();
                    var at = new Point(100, 300);
                    window.Dispatch(new ScrollWheelEvent(at, new Point(0, -30), Precise: true));
                    window.Draw();
                    list.ScrollOffset.Y.Should().Be(30);
                    return name switch
                    {
                        "draw scrollbars" => i =>
                        {
                            if (i % 10 == 0)
                            {
                                window.Dispatch(new ScrollWheelEvent(at, new Point(0, i % 20 == 0 ? -30 : 30), Precise: true));
                            }

                            window.Draw();
                        }
                        ,
                        "draw glide" => i =>
                        {
                            if (i % 10 == 0)
                            {
                                window.Dispatch(new ScrollWheelEvent(at, new Point(0, i % 20 == 0 ? -60 : 60)));
                            }

                            window.Draw();
                        }
                        ,
                        _ => i =>
                        {
                            int k = i % 30;
                            float dir = i % 60 < 30 ? -1 : 1;
                            if (k == 0)
                            {
                                window.Dispatch(new MouseDownEvent(new Point(100, 300), MouseButton.Left));
                            }
                            else if (k < 5)
                            {
                                window.Dispatch(new MouseMoveEvent(new Point(100, 300 + dir * 25 * k)));
                            }
                            else if (k == 5)
                            {
                                window.Dispatch(new MouseUpEvent(new Point(100, 300 + dir * 100), MouseButton.Left));
                            }

                            window.Draw();
                        }
                        ,
                    };
                }
            case "draw gif kept":
            case "draw gif streamed":
                {
                    if (name == "draw gif streamed")
                    {
                        host.Text.Images.ResidentAnimationBytes = 0;
                    }

                    var gifs = new ImageData[4];
                    for (int g = 0; g < gifs.Length; g++)
                    {
                        gifs[g] = ImageData.Decode(AnimatedImageTests.Gif(32, 32, 0, Enumerable.Range(0, 6)
                        .Select(f => new AnimatedImageTests.GifFrame(0, 0, 32, 32, Enumerable.Repeat((byte)((f + g) % 4), 32 * 32).ToArray(), 3 + g)).ToArray()));
                    }

                    var d = Dispatcher.Current;
                    d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                    var window = SignalWindow.Mount(host, () =>
                    {
                        var root = Iodine.CSUI.UI.Div().SizeFull().Flex().FlexWrap().P(10).Gap(6);
                        for (int i = 0; i < 20; i++)
                        {
                            root.Child(Iodine.CSUI.UI.Image(gifs[i % gifs.Length]).W(64).H(64));
                        }

                        return root;
                    });
                    app = new Timed(window, d);
                    window.Draw();
                    int version = window.Scene.Version;
                    long step = System.Diagnostics.Stopwatch.Frequency / 25;
                    return i =>
                    {
                        d.UseManualTime(d.Now + step);
                        if (window.IsDirty)
                        {
                            window.Draw();
                        }

                        if (window.Scene.Version != version)
                        {
                            throw new InvalidOperationException("A GIF's frame repainted the window.");
                        }
                    };
                }
            case "draw images":
                {
                    var images = new ImageData[10];
                    for (int i = 0; i < images.Length; i++)
                    {
                        var px = new byte[64 * 64 * 4];
                        for (int p = 0; p < px.Length; p += 4) { px[p] = (byte)(i * 25); px[p + 1] = (byte)p; px[p + 3] = 255; }
                        images[i] = ImageData.FromRgba(64, 64, px, premultiplied: true);
                    }
                    var big = ImageData.FromRgba(600, 400, new byte[600 * 400 * 4], premultiplied: true);
                    Node root = default;
                    var window = SignalWindow.Mount(host, () =>
                    {
                        root = Iodine.CSUI.UI.Div().SizeFull().Flex().P(10).Gap(6);
                        for (int i = 0; i < 100; i++)
                        {
                            root.Child(Iodine.CSUI.UI.Image(images[i % images.Length], ImageFit.Cover).W(48).H(48).Rounded(24));
                        }

                        return root.Child(Iodine.CSUI.UI.Image(big).W(300));
                    });
                    app = window;
                    window.Draw();
                    window.Scene.ImageCount.Should().Be(101);
                    return i => { root.InvalidatePaint(); window.Draw(); };
                }
            default:
                {
                    var svg = SvgDocument.Parse("""
                    <svg viewBox="0 0 24 24"><path d="M12 2 L22 12 L12 22 L2 12 Z" fill="currentColor"/>
                    <circle cx="12" cy="12" r="4" fill="none" stroke="url(#g)" stroke-width="2"/>
                    <text x="12" y="23" font-size="5" text-anchor="middle" fill="currentColor" clip-path="url(#c)">Hi</text>
                    <defs><radialGradient id="g" fx="0.3"><stop offset="0" stop-color="currentColor"/><stop offset="1" stop-color="#fff"/></radialGradient>
                    <clipPath id="c"><rect width="24" height="21.5"/></clipPath></defs></svg>
                    """);
                    Node root = default;
                    var window = SignalWindow.Mount(host, () =>
                    {
                        root = Iodine.CSUI.UI.Div().SizeFull().Flex().P(10).Gap(6);
                        for (int i = 0; i < 100; i++)
                        {
                            root.Child(Iodine.CSUI.UI.Svg(svg).W(24).H(24).TextColor(i % 2 == 0 ? red : blue));
                        }

                        return root;
                    });
                    app = window;
                    window.Draw();
                    window.Scene.SpriteCount.Should().Be(300);
                    return i => { root.InvalidatePaint(); window.Draw(); };
                }
        }
    }

    static Action<int> Scenario(string name, IRenderHost host, out IDisposable app)
    {
        if (name.StartsWith("field"))
        {
            var form = new Iodine.CSUI.Examples.SignalsFormApp(host);
            app = form;
            var note = form.NoteField;
            note.Focus();
            foreach (var r in "Analytical engine notes, the long version that runs well past the edge".EnumerateRunes())
            {
                form.Dispatch(new TextInputEvent(r));
            }

            form.Draw();
            note.IsFocused.Should().BeTrue();
            form.NoteLength.Should().Be(70);
            var at = note.WindowPosition;
            float y = at.Y + 12;
            return name switch
            {
                "field type" => i =>
                {
                    InputEvent e = i % 2 == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace);
                    form.Dispatch(e);
                    form.Draw();
                }
                ,
                "field caret" => i =>
                {
                    form.Dispatch((i % 4) switch
                    {
                        0 => new KeyDownEvent(Key.Left, ModifierKeys.Word),
                        1 => new KeyDownEvent(Key.Right, ModifierKeys.Word),
                        2 => new KeyDownEvent(Key.Left, Modifiers.Shift),
                        _ => new KeyDownEvent(Key.Right),
                    });
                    form.Draw();
                }
                ,
                "field drag" => i =>
                {
                    form.Dispatch(new MouseDownEvent(new Point(at.X + 30, y), MouseButton.Left));
                    form.Dispatch(new MouseMoveEvent(new Point(at.X + 120 + i % 7 * 15, y)));
                    form.Dispatch(new MouseUpEvent(new Point(at.X + 120 + i % 7 * 15, y), MouseButton.Left));
                    form.Draw();
                }
                ,
                "field blink" => SetBlink(form, TimeSpan.FromMilliseconds(1), i => form.Draw()),
                _ => throw new ArgumentException(name),
            };
        }

        if (name.StartsWith("area"))
        {
            var form = new Iodine.CSUI.Examples.SignalsFormApp(host);
            app = form;
            var area = form.BioField;
            area.Focus();
            const string bio = "Augusta Ada King, Countess of Lovelace, was an English mathematician and writer.\n"
                + "She is chiefly known for her work on Charles Babbage's proposed mechanical general-purpose computer, the Analytical Engine.\n"
                + "She was the first to recognise that the machine had applications beyond pure calculation.\n\n"
                + "Notes: 你好, مرحبا, 😀 and a long tail of words so that the area must scroll to show them all.";
            foreach (var r in bio.EnumerateRunes())
            {
                form.Dispatch(r.Value == '\n' ? new KeyDownEvent(Key.Enter) : new TextInputEvent(r));
            }

            form.Draw();
            form.BioLength.Should().Be(bio.Length);
            for (int k = 0; k < 3; k++)
            {
                form.Dispatch(new KeyDownEvent(Key.Up));
            }

            form.Draw();
            var at = area.WindowPosition;
            string[] composing = ["k", "か", "かn", "かな"];
            return name switch
            {
                "area type" => i =>
                {
                    form.Dispatch(i % 2 == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace));
                    form.Draw();
                }
                ,
                "area undo" => Prime(form, i =>
                {
                    form.Dispatch(new KeyDownEvent(Key.Z, i % 2 == 0 ? ModifierKeys.Primary : ModifierKeys.Primary | Modifiers.Shift));
                    form.Draw();
                }),
                "area compose" => i =>
                {
                    int step = i % 8;
                    form.Dispatch(step switch
                    {
                        < 4 => new CompositionEvent(composing[step], composing[step].Length, 0),
                        4 => new TextInputEvent(new System.Text.Rune('仮')),
                        5 => new TextInputEvent(new System.Text.Rune('名')),
                        _ => new KeyDownEvent(Key.Backspace),
                    });
                    form.Draw();
                }
                ,
                "area lines" => i =>
                {
                    form.Dispatch((i % 6) switch
                    {
                        0 => new KeyDownEvent(Key.Down),
                        1 => new KeyDownEvent(Key.End),
                        2 => new KeyDownEvent(Key.Up),
                        3 => new KeyDownEvent(Key.Home),
                        4 => new KeyDownEvent(Key.Down, Modifiers.Shift),
                        _ => new KeyDownEvent(Key.Up, Modifiers.Shift),
                    });
                    form.Draw();
                }
                ,
                "area scroll" => i =>
                {
                    form.Dispatch(new ScrollWheelEvent(new Point(at.X + 40, at.Y + 20), new Point(0, i % 2 == 0 ? 18 : -18), Precise: true));
                    form.Draw();
                }
                ,
                _ => throw new ArgumentException(name),
            };
        }

        if (name.StartsWith("rich"))
        {
            const string doc = "Notes on the engine\nThe Analytical Engine weaves algebraic patterns just as the Jacquard loom weaves flowers and leaves.\n"
                + "It might act upon other things besides number, were objects found whose mutual relations could be expressed.\n"
                + "مرحبا 你好 😀 and a tail of words long enough to wrap onto several lines in a narrow area.";
            Node area = default;
            var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().P(20)
                .Child(area = Iodine.CSUI.UI.RichTextArea(doc, rows: 12).W(360)));
            app = window;
            area.Focus();
            area.Formatting.SetText(doc, [
                new FormatRun(0, 19, new TextFormat(FormatFlags.Bold, 24)),
                new FormatRun(24, 10, new TextFormat(FormatFlags.Italic)),
                new FormatRun(40, 8, new TextFormat(FormatFlags.Underline, Color: new Rgba(0.8f, 0.1f, 0.1f, 1))),
                new FormatRun(130, 30, new TextFormat(Size: 18)),
            ]);
            window.Draw();
            area.Select(52, 62);
            area.Formatting.Toggle(FormatFlags.Bold);
            area.Formatting.At(55).Has(FormatFlags.Bold).Should().BeTrue();
            area.Formatting.Toggle(FormatFlags.Bold);
            area.Formatting.At(55).Has(FormatFlags.Bold).Should().BeFalse();
            area.Formatting.At(3).Size.Should().Be(24);
            area.Select(60, 60);
            window.Draw();
            var red = new Rgba(0.9f, 0.1f, 0.1f, 1);
            var blue = new Rgba(0.1f, 0.1f, 0.9f, 1);
            return name switch
            {
                "rich type" => i =>
                {
                    window.Dispatch(i % 2 == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace));
                    window.Draw();
                }
                ,
                "rich undo" => RichPrime(window, i =>
                {
                    window.Dispatch(new KeyDownEvent(Key.Z, i % 2 == 0 ? ModifierKeys.Primary : ModifierKeys.Primary | Modifiers.Shift));
                    window.Draw();
                }),
                "rich format" => FullHistory(i =>
                {
                    area.Select(52, 62);
                    window.Dispatch(new KeyDownEvent(Key.B, ModifierKeys.Primary));
                    window.Draw();
                }),
                "rich colour" => FullHistory(i =>
                {
                    area.Select(52, 62);
                    area.Formatting.SetColor(i % 2 == 0 ? red : blue);
                    window.Draw();
                }),
                _ => throw new ArgumentException(name),
            };
        }

        if (name.StartsWith("text"))
        {
            if (name == "text long bidi line")
            {
                return LongBidiLine(host, out app);
            }

            if (name.StartsWith("text parts"))
            {
                return TextParts(name == "text parts hover", host, out app);
            }

            const string paragraph = "Wrapped text keeps its glyphs, and breaking it into lines again for a new width "
                + "reuses the line records it already holds: nothing here should need the garbage collector. مرحبا 你好 😀";
            Node box = default, text = default;
            var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().ItemsStart().P(20)
                .Child(box = Iodine.CSUI.UI.Div().W(260).Child(text = Iodine.CSUI.UI.Text(paragraph).Selectable())));
            window.Draw();
            app = window;
            float wide = text.Layout.Height;
            box.StyleRef.Width = 180;
            window.Draw();
            (text.Layout.Height > wide).Should().BeTrue();
            box.StyleRef.Width = 260;
            window.Draw();
            var at = text.WindowPosition;
            return name switch
            {
                "text rewrap" => i => { box.StyleRef.Width = i % 2 == 0 ? 180 : 260; window.Draw(); }
                ,
                "text select" => i =>
                {
                    window.Dispatch(new MouseDownEvent(new Point(at.X + 5, at.Y + 5), MouseButton.Left));
                    window.Dispatch(new MouseMoveEvent(new Point(at.X + 40 + i % 5 * 30, at.Y + 25 + i % 3 * 18)));
                    window.Dispatch(new MouseUpEvent(new Point(at.X + 40 + i % 5 * 30, at.Y + 25 + i % 3 * 18), MouseButton.Left));
                    window.Draw();
                }
                ,
                _ => throw new ArgumentException(name),
            };
        }

        if (name.StartsWith("animate") || name is "timer text" or "frame callback")
        {
            const int Rows = 100;
            var colors = new Animated<Rgba>[Rows];
            var widths = new Animated<float>[Rows];
            var count = new Signal<int>(0);
            var window = SignalWindow.Mount(host, () =>
            {
                var root = Iodine.CSUI.UI.Div().SizeFull().FlexCol().P(10);
                for (int r = 0; r < Rows; r++)
                {
                    var c = colors[r] = Iodine.CSUI.UI.Animated(Rgba.Hex(0x223344));
                    var w = widths[r] = Iodine.CSUI.UI.Animated(100f);
                    var row = Iodine.CSUI.UI.Div().H(6).Bg(() => c.Value);
                    Reactive.Bind(row, () => w.Value, static (n, v) => n.StyleRef.Width = v);
                    root.Child(row);
                }
                if (name == "frame callback")
                {
                    Iodine.CSUI.UI.EveryFrame(_ => count.Value++);
                }

                return root.Child(Iodine.CSUI.UI.Text(t => t.Append("ticks: ").Append(count.Value)));
            });
            window.Draw();
            app = window;
            var dispatcher = Dispatcher.Current;
            var timer = name == "timer text" ? dispatcher.Every(TimeSpan.FromTicks(1), () => count.Value++) : default;
            Rgba a = Rgba.Hex(0x223344), b = Rgba.Hex(0x4C8DFF);
            colors[0].AnimateTo(b, TimeSpan.FromSeconds(10));
            widths[0].SpringTo(300);
            window.Draw();
            Thread.Sleep(2);
            if (name == "timer text")
            {
                dispatcher.RunDue();
            }

            window.Draw();
            colors[0].Peek().Should().NotBe(Rgba.Hex(0x223344));
            widths[0].Peek().Should().NotBe(100f);
            if (name is "timer text" or "frame callback")
            {
                (count.Peek() > 0).Should().BeTrue();
            }

            return name switch
            {
                "animate colors" => i =>
                {
                    if (i % 20 == 0)
                    {
                        foreach (var c in colors)
                        {
                            c.AnimateTo(i % 40 == 0 ? b : a, TimeSpan.FromMilliseconds(30), Easing.EaseInOut);
                        }
                    }

                    window.Draw();
                }
                ,
                "animate widths" => i =>
                {
                    if (i % 20 == 0)
                    {
                        foreach (var w in widths)
                        {
                            w.SpringTo(i % 40 == 0 ? 300 : 100, SpringOptions.Stiff);
                        }
                    }

                    window.Draw();
                }
                ,
                "timer text" => i =>
                {
                    Thread.SpinWait(50);
                    dispatcher.RunDue();
                    window.Draw();
                }
                ,
                _ => i => window.Draw(),
            };
        }

        if (name.StartsWith("draw"))
        {
            return DrawScenario(name, host, out app);
        }

        if (name.StartsWith("layout"))
        {
            return LayoutScenario(name, host, out app);
        }

        if (name.StartsWith("services"))
        {
            return ServicesScenario(name, host, out app);
        }

        if (name.StartsWith("grid"))
        {
            var grid = new SignalsGridApp(host, 100, 100);
            grid.Draw();
            app = grid;
            var all = Enumerable.Range(0, 100 * 100).ToArray();
            var rng = new Random(1);
            var sets = Enumerable.Range(0, 16).Select(_ => Enumerable.Range(0, 100).Select(_ => rng.Next(all.Length)).Distinct().ToArray()).ToArray();
            return name switch
            {
                "grid recolor 1 cell" => i => { grid.Recolor(all.AsSpan((int)((long)i * 7919 % all.Length), 1), 0.05f); grid.Draw(); }
                ,
                "grid recolor 1%" => i => { grid.Recolor(sets[i % sets.Length], 0.05f); grid.Draw(); }
                ,
                _ => i => { grid.Recolor(all, 0.01f); grid.Draw(); }
                ,
            };
        }

        var table = new SignalsTableApp(host);
        table.Create(1000);
        table.Draw();
        app = table;
        var labels = Enumerable.Range(0, 10).Select(i => (Short: $"row {i}", Long: $"row {i} with a much longer label than before")).ToArray();
        static float Y(int i) => AppTheme.RowCenterY(3 + i % 10);
        return name switch
        {
            "idle" => _ => table.Draw(),
            "hover" => i => { table.Dispatch(new MouseMoveEvent(new Point(500, Y(i)))); table.Draw(); }
            ,
            "click select" => i =>
            {
                table.Dispatch(new MouseDownEvent(new Point(500, Y(i)), MouseButton.Left));
                table.Dispatch(new MouseUpEvent(new Point(500, Y(i)), MouseButton.Left));
                table.Draw();
            }
            ,
            "select" => i => { table.Select(i % 20); table.Draw(); }
            ,
            "scroll" => i => { table.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, i % 2 == 0 ? -56 : 56), Precise: true)); table.Draw(); }
            ,
            "counter" => _ => { table.IncrementCounter(); table.Draw(); }
            ,
            "relabel" => i =>
            {
                using (Reactive.BatchScope())
                {
                    for (int r = 0; r < labels.Length; r++)
                    {
                        table.LabelAt(r * 3).Value = i % 2 == 0 ? labels[r].Long : labels[r].Short;
                    }
                }

                table.Draw();
            }
            ,
            _ => throw new ArgumentException(name),
        };
    }

    /// <summary>
    /// One line of 200 words, Arabic and English in turn, with a selection dragged across it each frame. Finding the
    /// character under the pointer, and painting the line, put its words in visual order; up to 128 words that is done
    /// on the stack, and past that it once took three new arrays every time.
    /// </summary>
    static Action<int> LongBidiLine(IRenderHost host, out IDisposable app)
    {
        var words = new System.Text.StringBuilder();
        for (int w = 0; w < 100; w++)
        {
            words.Append("word مرحبا ");
        }

        Node text = default;
        var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().P(10)
            .Child(text = Iodine.CSUI.UI.Text(words.ToString()).NoWrap().Selectable()));
        window.Draw();
        app = window;
        text.Layout.Height.Should().BeLessThan(40, "the 200 words are one line");
        var at = text.WindowPosition;
        return i =>
        {
            window.Dispatch(new MouseDownEvent(new Point(at.X + 5, at.Y + 8), MouseButton.Left));
            window.Dispatch(new MouseMoveEvent(new Point(at.X + 100 + i % 7 * 90, at.Y + 8)));
            window.Dispatch(new MouseUpEvent(new Point(at.X + 100 + i % 7 * 90, at.Y + 8), MouseButton.Left));
            window.Draw();
        };
    }

    /// <summary>Type a character first, so undo and redo have a step to move over.</summary>
    static Action<int> Prime(Iodine.CSUI.Examples.SignalsFormApp form, Action<int> frame)
    {
        form.Dispatch(new TextInputEvent(new System.Text.Rune('x')));
        form.Draw();
        return frame;
    }

    /// <summary>
    /// For a frame that adds an undo step each time: run it until the history holds as many steps as it keeps, as a
    /// long session would, so the measurement starts there however few frames the warm-up runs on a slow machine.
    /// Until then the history's arrays grow, by doubling, up to their caps.
    /// </summary>
    static Action<int> FullHistory(Action<int> frame)
    {
        for (int i = 0; i < Iodine.CSUI.UndoHistory.MaxSteps + 2; i++)
        {
            frame(i);
        }

        return frame;
    }

    static Action<int> RichPrime(SignalWindow window, Action<int> frame)
    {
        window.Dispatch(new TextInputEvent(new System.Text.Rune('x')));
        window.Draw();
        return frame;
    }

    static Action<int> SetBlink(Iodine.CSUI.Examples.SignalsFormApp form, TimeSpan interval, Action<int> frame)
    {
        form.Window.CaretBlinkInterval = interval;
        return frame;
    }
}
