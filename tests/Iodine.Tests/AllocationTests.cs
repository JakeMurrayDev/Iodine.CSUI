using Theme = Iodine.Apps.Theme;
using Iodine.Apps;
using Iodine.Rendering;
using Iodine.Signals;

namespace Iodine.Tests;

/// <summary>
/// The zero-allocation gate: once a signals UI is mounted, frames driven by interaction (hover,
/// click, scroll, selection, recolouring) must allocate nothing at all, CPU side and GPU side.
/// With no allocation there is nothing for the GC to collect, so there are no GC pauses.
/// </summary>
public class AllocationTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const int Warmup = 120, Frames = 240;

    /// <summary>
    /// Warm-up also lasts at least this long. Tiered compilation starts counting calls only after 100 ms
    /// without new tier-0 code, and the move to optimized code then allocated about 4.6 KB once on the
    /// thread running the frames. Restyle frames take microseconds, so 120 of them finished before that
    /// and the gate counted it. With tiering off, or that delay set to 0, the bytes did not appear.
    /// Native AOT has no JIT, so an AOT app never sees them.
    /// </summary>
    static readonly TimeSpan WarmupTime = TimeSpan.FromMilliseconds(400);

    public static TheoryData<string> SteadyFrames =>
    [
        "idle", "hover", "click select", "select", "scroll", "counter", "relabel",
        "grid recolor 1 cell", "grid recolor 1%", "grid recolor all",
        "field type", "field caret", "field drag", "field blink",
        "area type", "area undo", "area compose", "area lines", "area scroll",
        "rich type", "rich undo", "rich format", "rich colour",
        "text rewrap", "text select",
        "animate colors", "animate widths", "timer text", "frame callback",
        "draw fade", "draw spin", "draw scrollbars", "draw glide", "draw fling", "draw images", "draw svg", "draw colour glyphs", "draw subpixel text",
        "draw gif kept", "draw gif streamed",
        "layout virtual", "layout virtual heights", "layout virtual sideways", "layout grid", "layout grid areas", "layout wrap",
        "services hover styles", "services actions", "services drag", "services theme",
        "services activate", "services provided theme", "services transitions", "services focus ring",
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
        if (gpu.Gpu == null) Assert.Skip($"No GPU adapter: {gpu.Error}");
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
        using var app = Models.CreateTable(Model.Signals, new CpuHost(TextSystem.CreateDefault()));
        app.Create(1000);
        app.Draw();
        long bytes = Measure(_ => { app.SwapRows(); app.Draw(); });
        long appListCopy = 32 + 24 + 1000 * IntPtr.Size;   // List object + backing array
        Assert.InRange(bytes / Frames, appListCopy, appListCopy + 128);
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
        using (var first = Models.CreateTable(Model.Signals, host)) { first.Create(1000); first.Draw(); first.SwapRows(); first.Remove(5); first.Draw(); }

        using var app = Models.CreateTable(Model.Signals, host);
        app.Create(1000);
        app.Draw();
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        app.SwapRows();
        app.Draw();
        long swap = GC.GetAllocatedBytesForCurrentThread() - a0;
        a0 = GC.GetAllocatedBytesForCurrentThread();
        app.Remove(5);
        app.Draw();
        long remove = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.InRange(swap, appListCopy, appListCopy + 128);
        Assert.InRange(remove, appListCopy, appListCopy + 128);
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
        var table = new Iodine.Apps.Signals.SignalsTableApp(new CpuHost(TextSystem.CreateDefault()));
        try
        {
            table.Create(1000);
            table.Draw();
            var window = table.Window;
            Action update = AccessKit.Available ? () => window.AccessKitWriteOnly(full: false) : () => window.UpdateAccess(full: false);
            if (AccessKit.Available) window.AccessKitWriteOnly(full: true);
            else window.UpdateAccess(full: true);
            Action<int> frame = scenario switch
            {
                "select" => i => { table.Select(i % 20); table.Draw(); },
                "hover" => i => { table.Dispatch(new MouseMoveEvent(new Point(500, Theme.RowCenterY(3 + i % 10)))); table.Draw(); },
                "scroll" => i => { table.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, i % 2 == 0 ? -56 : 56), Precise: true)); table.Draw(); },
                _ => _ => { table.SwapRows(); table.Draw(); },
            };
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            int n = 0;
            while (n < Warmup || System.Diagnostics.Stopwatch.GetElapsedTime(start) < WarmupTime) { frame(n++); update(); }
            long bytes = 0;
            for (int i = n; i < n + Frames; i++)
            {
                frame(i);
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                update();
                bytes += GC.GetAllocatedBytesForCurrentThread() - a0;
            }
            Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over {Frames} updates ({bytes / (double)Frames:0.#} B/update)");
            if (scenario is "scroll" or "swap")
            {
                // The updates found something to send each time, so the zero is not for want of looking.
                var kept = window.UpdateAccess(full: false);
                Assert.Equal(kept.Pass, kept.LastChange);
            }
        }
        finally { table.Dispose(); }
    }

    static void AssertZero(string scenario, IRenderHost host)
    {
        var frame = Scenario(scenario, host, out var dispose);
        try
        {
            long bytes = Measure(frame);
            Assert.True(bytes == 0, $"{scenario}: {bytes} bytes over {Frames} frames ({bytes / (double)Frames:0.#} B/frame)");
        }
        finally { dispose.Dispose(); }
    }

    static long Measure(Action<int> frame)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int n = 0;
        while (n < Warmup || System.Diagnostics.Stopwatch.GetElapsedTime(start) < WarmupTime) frame(n++);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = n; i < n + Frames; i++) frame(i);
        return GC.GetAllocatedBytesForCurrentThread() - a0;
    }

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

    /// <summary>
    /// Framework services: a sweep over forty buttons with hover and press styles; a key binding dispatching an
    /// action to a handler on the focus path; a card dragged with a preview over drop targets that restyle; and the
    /// theme switching between light and dark under a hundred token-bound rows.
    /// </summary>
    static Action<int> ServicesScenario(string name, IRenderHost host, out IDisposable app)
    {
        var U = (Func<Node>)Iodine.Signals.UI.Div;
        switch (name)
        {
            case "services hover styles":
            {
                var window = SignalWindow.Mount(host, () =>
                {
                    var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                    for (int i = 0; i < 40; i++)
                        root.Child(U().W(80).H(30).Bg(Rgba.Hex(0x333333)).Hover(static s => s.Bg(Rgba.Hex(0x4C8DFF)))
                            .Active(static s => s.Bg(Rgba.Hex(0x2752C4))).Child(Iodine.Signals.UI.Text("Button")));
                    return root;
                });
                app = window;
                window.Draw();
                return i =>
                {
                    var p = new Point(12 + i * 13 % 700, 12 + i / 50 % 3 * 34);
                    window.Dispatch(new MouseMoveEvent(p));
                    if (i % 20 == 0) window.Dispatch(new MouseDownEvent(p, MouseButton.Left));
                    if (i % 20 == 5) window.Dispatch(new MouseUpEvent(p, MouseButton.Left));
                    window.Draw();
                };
            }
            case "services focus ring":
            {
                // Tab walks forty focusable buttons, each showing its focus ring (restyled in place), every frame.
                var window = SignalWindow.Mount(host, () =>
                {
                    var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                    for (int i = 0; i < 40; i++) root.Child(U().W(80).H(30).Bg(Rgba.Hex(0x333333)).Rounded(6).Focusable().Child(Iodine.Signals.UI.Text("Button")));
                    return root;
                });
                app = window;
                window.Draw();
                return i =>
                {
                    window.Dispatch(new KeyDownEvent(Key.Tab, i % 7 == 6 ? Modifiers.Shift : Modifiers.None));   // now and then back a step
                    window.Draw();
                };
            }
            case "services transitions":
            {
                // The pointer sweeping forty buttons whose background, border and text colours move on hover and
                // press (time moves 16 ms a frame): transitions start, turn back half way and settle, every frame.
                var d = Dispatcher.Current;
                d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                var window = SignalWindow.Mount(host, () =>
                {
                    var root = U().SizeFull().Flex().FlexWrap().Gap(4).P(8);
                    for (int i = 0; i < 40; i++)
                        root.Child(U().W(80).H(30).Bg(Rgba.Hex(0x333333)).Border(1).BorderColor(Rgba.Hex(0x444444))
                            .Hover(static s => s.Bg(Rgba.Hex(0x4C8DFF)).BorderColor(Rgba.Hex(0x7AA7FF)))
                            .Active(static s => s.Bg(Rgba.Hex(0x2752C4)))
                            .Transition(StyleProps.Colors, 120)
                            .Child(Iodine.Signals.UI.Text("Button")));
                    return root;
                });
                app = new Timed(window, d);
                window.Draw();
                var spots = new List<Point>();
                foreach (var c in window.Root.ChildNodes) spots.Add(c.WindowPosition + new Point(10, 10));
                long step = System.Diagnostics.Stopwatch.Frequency / 1000 * 16;
                return i =>
                {
                    d.UseManualTime(d.Now + step);
                    var p = spots[i * 7 % spots.Count];   // on a button every frame, a different one each time
                    window.Dispatch(new MouseMoveEvent(p));
                    if (i % 20 == 0) window.Dispatch(new MouseDownEvent(p, MouseButton.Left));
                    if (i % 20 == 5) window.Dispatch(new MouseUpEvent(p, MouseButton.Left));
                    window.Draw();
                };
            }
            case "services actions":
            {
                int count = 0;
                Node field = default;
                var mode = Iodine.Signals.UI.Signal("normal");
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
                Assert.Equal(3, count);   // the binding in the List context, the sequence, then the expression
                return i =>
                {
                    if (i % 3 == 0) window.Dispatch(new KeyDownEvent(Key.K, ModifierKeys.Primary));
                    if (i % 4 == 0) mode.Value = i % 8 == 0 ? "visual" : "normal";   // a bound context value
                    window.Dispatch(new KeyDownEvent(Key.Down));
                    window.Dispatch(new KeyDownEvent(Key.Up));
                    window.Draw();
                };
            }
            case "services activate":
            {
                // A focused button pressed from the keyboard: Enter clicks it, Space presses it and clicks on release.
                int clicks = 0;
                Node button = default;
                var window = SignalWindow.Mount(host, () => U().SizeFull().P(8).Child(
                    button = U().W(100).H(30).Focusable().Bg(Rgba.Hex(0x333333)).Active(static s => s.Bg(Rgba.Hex(0x2752C4)))
                        .OnClick(_ => clicks++).Child(Iodine.Signals.UI.Text("Save"))));
                app = window;
                window.Draw();
                button.Focus();
                window.Dispatch(new KeyDownEvent(Key.Enter));
                window.Dispatch(new KeyDownEvent(Key.Space));
                window.Dispatch(new KeyUpEvent(Key.Space));
                Assert.Equal(2, clicks);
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
                // A provided theme that follows a signal, over rows that bind tokens, a hovered row whose state style
                // reads the node's theme, a text field following it, and a virtual list binding a token.
                var dark = new Signal<bool>(false);
                IReadOnlyList<int> items = [1, 2, 3, 4, 5, 6, 7, 8];
                Node first = default;
                var window = SignalWindow.Mount(host, () => U().SizeFull().Bg(static t => t.Background).P(8).Child(
                    Iodine.Signals.UI.ProvideTheme(() => dark.Value ? Iodine.Signals.Theme.Dark : Iodine.Signals.Theme.Light, () =>
                    {
                        var panel = U().FlexCol().Gap(2).Bg(static t => t.Surface);
                        for (int r = 0; r < 50; r++)
                        {
                            var row = U().H(6).Bg(static t => t.Surface)
                                .Hover(static s => s.Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Focus));
                            if (r == 0) first = row;
                            panel.Child(row);
                        }
                        panel.Child(Iodine.Signals.UI.TextField("search").W(200));
                        panel.Child(Iodine.Signals.UI.VirtualList(() => items, 10, static _ => Iodine.Signals.UI.Div().H(10))
                            .H(40).Bg(static t => t.SurfaceRaised));
                        return panel;
                    })));
                app = window;
                window.Draw();
                window.Dispatch(new MouseMoveEvent(new Point(first.WindowPosition.X + 2, first.WindowPosition.Y + 2)));
                window.Draw();
                Assert.Equal(Iodine.Signals.Theme.Light.SurfaceRaised, first.Style.Background);
                dark.Value = true;
                window.Draw();
                Assert.Equal(Iodine.Signals.Theme.Dark.SurfaceRaised, first.Style.Background);
                return i =>
                {
                    if (i % 4 == 0) dark.Value = !dark.Peek();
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
                        static c => Iodine.Signals.UI.Div().W(80).H(40).Bg(Rgba.Hex(0x4C8DFF)).Child(Iodine.Signals.UI.Text(c))));
                    for (int t = 0; t < targets.Length; t++)
                        root.Child(targets[t] = U().W(100).H(100).Bg(Rgba.Hex(0x222222)).OnDrop<string>(static (_, _) => { })
                            .DragOver(static s => s.Bg(Rgba.Hex(0x30A46C))));
                    return root;
                });
                app = window;
                window.Draw();
                var start = new Point(source.WindowPosition.X + 10, source.WindowPosition.Y + 10);
                window.Dispatch(new MouseDownEvent(start, MouseButton.Left));
                window.Dispatch(new MouseMoveEvent(new Point(start.X + 40, start.Y)));
                window.Draw();
                Assert.True(window.IsDragging);
                return i =>
                {
                    window.Dispatch(new MouseMoveEvent(new Point(140 + i * 7 % 640, 50)));
                    window.Draw();
                };
            }
            default:
            {
                var window = SignalWindow.Mount(host, () =>
                {
                    var root = U().SizeFull().Bg(static t => t.Background).P(8);
                    for (int r = 0; r < 100; r++)
                        root.Child(U().H(6).Bg(static t => t.Surface).BorderColor(static t => t.Border).Border()
                            .Hover(static s => s.Bg(Themes.App.SurfaceRaised)));
                    return root;
                });
                app = new Restore(window);
                window.Draw();
                return i =>
                {
                    if (i % 4 == 0) Themes.Mode = Themes.Mode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
                    window.Draw();
                };
            }
        }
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
                for (int i = 0; i < labels.Length; i++) labels[i] = "Row " + i;
                bool mixed = name == "layout virtual heights";
                Iodine.Signals.VirtualList<string> list = null!;
                var window = SignalWindow.Mount(host, () => Iodine.Signals.UI.Div().SizeFull().Child(
                    list = Iodine.Signals.UI.VirtualList<string>(() => labels, 24, r =>
                    {
                        var row = Iodine.Signals.UI.Div().H(24).Px(8).Child(Iodine.Signals.UI.Text(() => r.Item));
                        if (mixed) Reactive.Bind(row, () => 24f + r.Index % 3 * 12, static (n, h) => n.StyleRef.Height = h);
                        return row;
                    }).W(400).H(600)));
                app = window;
                window.Draw();
                var at = new Point(100, 300);
                // Down far enough to have reused rows and met every height, then back.
                for (int k = 0; k < 120; k++) { window.Dispatch(new ScrollWheelEvent(at, new Point(0, -7), Precise: true)); window.Draw(); }
                for (int k = 0; k < 120; k++) { window.Dispatch(new ScrollWheelEvent(at, new Point(0, 7), Precise: true)); window.Draw(); }
                Assert.True(list.Rendered.First == 0);
                return i =>
                {
                    window.Dispatch(new ScrollWheelEvent(at, new Point(0, i % 240 < 120 ? -7 : 7), Precise: true));
                    window.Draw();
                };
            }
            case "layout virtual sideways":
            {
                // A horizontal list whose items keep a per-item value (every fifth open, wider) as items are
                // reused, scrolled far enough to reuse every item and meet every width, then back and forth.
                var labels = new string[100_000];
                for (int i = 0; i < labels.Length; i++) labels[i] = "Card " + i;
                var open = Iodine.Signals.UI.RowState(false, (string s) => s);
                for (int i = 0; i < 400; i += 5) open[labels[i]] = true;
                Iodine.Signals.VirtualList<string> list = null!;
                var window = SignalWindow.Mount(host, () => Iodine.Signals.UI.Div().SizeFull().Child(
                    list = Iodine.Signals.UI.VirtualList<string>(() => labels, 80, r =>
                    {
                        var wide = open.For(r);
                        var card = Iodine.Signals.UI.Div().W(80).P(8).Child(Iodine.Signals.UI.Text(() => r.Item));
                        Reactive.Bind(card, () => wide.Value, static (n, v) => n.StyleRef.Width = v ? 160 : 80);
                        return card;
                    }, orientation: Orientation.Horizontal).W(600).H(100)));
                app = window;
                window.Draw();
                var at = new Point(300, 50);
                for (int k = 0; k < 120; k++) { window.Dispatch(new ScrollWheelEvent(at, new Point(-60, 0), Precise: true)); window.Draw(); }
                for (int k = 0; k < 120; k++) { window.Dispatch(new ScrollWheelEvent(at, new Point(60, 0), Precise: true)); window.Draw(); }
                Assert.True(list.Rendered.First == 0);
                return i =>
                {
                    window.Dispatch(new ScrollWheelEvent(at, new Point(i % 240 < 120 ? -60 : 60, 0), Precise: true));
                    window.Draw();
                };
            }
            case "layout grid":
            {
                var width = Iodine.Signals.UI.Animated(600f);
                var window = SignalWindow.Mount(host, () =>
                {
                    var grid = Iodine.Signals.UI.Div().GridColsFill(120).Gap(8).P(8);
                    Reactive.Bind(grid, () => width.Value, static (n, w) => n.StyleRef.Width = w);
                    for (int i = 0; i < 60; i++)
                        grid.Child(Iodine.Signals.UI.Div().AspectSquare().Bg(blue).Rounded(6).Child(Iodine.Signals.UI.Text("Card")));
                    return Iodine.Signals.UI.Div().SizeFull().ItemsStart().Child(grid);
                });
                app = window;
                window.Draw();
                width.AnimateTo(1000, TimeSpan.FromSeconds(10));
                window.Draw();
                Thread.Sleep(2);
                window.Draw();
                return i =>
                {
                    if (i % 30 == 0) width.AnimateTo(i % 60 == 0 ? 1000 : 400, TimeSpan.FromMilliseconds(40));
                    window.Draw();
                };
            }
            case "layout grid areas":
            {
                // A page of named areas whose main area holds cards sharing their rows with it (subgrids),
                // and a list of label and value rows sharing its columns, relaid out at a new width.
                var width = Iodine.Signals.UI.Animated(600f);
                var window = SignalWindow.Mount(host, () =>
                {
                    var page = Iodine.Signals.UI.Div().GridAreas("head head", "side main").GridCols(GridTracks.Named("side-line", 160, "main-line", GridTrack.Fr(1))).Gap(8);
                    Reactive.Bind(page, () => width.Value, static (n, w) => n.StyleRef.Width = w);
                    page.Child(Iodine.Signals.UI.Div().GridArea("head").Child(Iodine.Signals.UI.Text("Title")));
                    var side = Iodine.Signals.UI.Div().GridArea("side").GridCols(GridTrack.Auto, GridTrack.Fr(1)).Gap(4);
                    for (int i = 0; i < 8; i++)
                        side.Child(Iodine.Signals.UI.Div().GridCols(GridTracks.Subgrid).ColSpan(2).Children(Iodine.Signals.UI.Text(i % 2 == 0 ? "Label" : "A longer label"), Iodine.Signals.UI.Text("Value")));
                    var main = Iodine.Signals.UI.Div().GridArea("main").GridColsFill(140).Gap(8).GridDense();
                    for (int i = 0; i < 12; i++)
                        main.Child(Iodine.Signals.UI.Div().GridRows(GridTracks.Subgrid).RowSpan(2).ColSpan(i % 5 == 0 ? 2 : 1).P(6).Bg(blue).Children(
                            Iodine.Signals.UI.Text(i % 3 == 0 ? "A card with a longer title" : "Card"), Iodine.Signals.UI.Text("Its body")));
                    page.Child(side);
                    page.Child(main);
                    return Iodine.Signals.UI.Div().SizeFull().ItemsStart().Child(page);
                });
                app = window;
                window.Draw();
                width.AnimateTo(1000, TimeSpan.FromSeconds(10));
                window.Draw();
                Thread.Sleep(2);
                window.Draw();
                return i =>
                {
                    if (i % 30 == 0) width.AnimateTo(i % 60 == 0 ? 1000 : 400, TimeSpan.FromMilliseconds(40));
                    window.Draw();
                };
            }
            default:
            {
                var width = Iodine.Signals.UI.Animated(600f);
                var window = SignalWindow.Mount(host, () =>
                {
                    var tags = Iodine.Signals.UI.Div().Flex().FlexWrap().Gap(6).P(8);
                    Reactive.Bind(tags, () => width.Value, static (n, w) => n.StyleRef.Width = w);
                    for (int i = 0; i < 80; i++)
                        tags.Child(Iodine.Signals.UI.Div().Px(8).Py(4).Bg(blue).Rounded(10).Child(Iodine.Signals.UI.Text(i % 3 == 0 ? "tag" : i % 3 == 1 ? "a longer tag" : "#42")));
                    return Iodine.Signals.UI.Div().SizeFull().ItemsStart().Child(tags);
                });
                app = window;
                window.Draw();
                width.AnimateTo(1000, TimeSpan.FromSeconds(10));
                window.Draw();
                Thread.Sleep(2);
                window.Draw();
                return i =>
                {
                    if (i % 30 == 0) width.AnimateTo(i % 60 == 0 ? 1000 : 300, TimeSpan.FromMilliseconds(40));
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
                // Subpixel text (three coverages a texel, three passes on the GPU) repainted as its colour alternates,
                // and turned a little each frame by a live transform (grey there).
                var colour = new Signal<Rgba>(new Rgba(0, 0, 0, 1));
                var turn = new Signal<Transform>(Transform.Identity);
                var window = SignalWindow.Mount(host, () => Iodine.Signals.UI.Div().SizeFull().Bg(Rgba.White).Children(
                    Iodine.Signals.UI.Text("Subpixel text, drawn per colour channel: 0123456789").TextSize(13).TextColor(() => colour.Value),
                    Iodine.Signals.UI.Div().W(300).Transform(() => turn.Value).Child(Iodine.Signals.UI.Text("Turned text, in grey").TextSize(13))));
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
                // COLRv1 and COLRv0 glyphs (gradients, composites, glyphs in the text colour) whose text colour
                // alternates between two colours and two alphas: each frame repaints from cached tiles.
                var family = host.Text.Fonts.AddFile(TestColorFont.Path, "Iodine Test Color");
                Rgba[] colours = [new Rgba(0, 0, 0, 1), new Rgba(1, 1, 1, 0.5f), new Rgba(1, 1, 1, 1), new Rgba(0, 0, 0, 0.5f)];
                var colour = new Signal<Rgba>(colours[0]);
                var window = SignalWindow.Mount(host, () => Iodine.Signals.UI.Div().SizeFull().Child(
                    Iodine.Signals.UI.Text("ABCDEFGHIJ ABCDEFGHIJ").Font(family).TextSize(32).TextColor(() => colour.Value)));
                app = window;
                window.Draw();
                return i => { colour.Value = colours[i & 3]; window.Draw(); };
            }
            case "draw fade":
            {
                var opacity = new Animated<float>[100];
                var window = SignalWindow.Mount(host, () =>
                {
                    var root = Iodine.Signals.UI.Div().SizeFull().Flex().P(10).Gap(4);
                    for (int i = 0; i < opacity.Length; i++)
                    {
                        var o = opacity[i] = Iodine.Signals.UI.Animated(1f);
                        root.Child(Iodine.Signals.UI.Div().W(40).H(40).Bg(red).Rounded(6).Opacity(() => o.Value)
                            .Child(Iodine.Signals.UI.Text("A")));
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
                Assert.NotEqual(1f, opacity[0].Peek());
                Assert.Equal(version, window.Scene.Version);   // faded in place, never repainted
                return i =>
                {
                    if (i % 20 == 0) foreach (var o in opacity) o.AnimateTo(i % 40 == 0 ? 0.2f : 1f, TimeSpan.FromMilliseconds(30));
                    window.Draw();
                };
            }
            case "draw spin":
            {
                var angle = Iodine.Signals.UI.Animated(0f);
                var window = SignalWindow.Mount(host, () =>
                {
                    var root = Iodine.Signals.UI.Div().SizeFull().Flex().P(20).Gap(20);
                    for (int i = 0; i < 20; i++)
                        root.Child(Iodine.Signals.UI.Div().W(40).H(40).Bg(blue).Rounded(8).OverflowHidden()
                            .Transform(() => Transform.Rotate(angle.Value))
                            .Child(Iodine.Signals.UI.Div().W(20).H(60).Bg(red)));
                    return root;
                });
                app = window;
                window.Draw();
                angle.AnimateTo(360, TimeSpan.FromSeconds(10));
                window.Draw();
                Thread.Sleep(2);
                window.Draw();
                Assert.NotEqual(0f, angle.Peek());
                return i =>
                {
                    if (i % 20 == 0) angle.AnimateTo(i % 40 == 0 ? 360 : 0, TimeSpan.FromMilliseconds(30));
                    window.Draw();
                };
            }
            case "draw scrollbars" or "draw glide" or "draw fling":
            {
                Node list = default;
                var window = SignalWindow.Mount(host, () =>
                {
                    list = Iodine.Signals.UI.Div().W(400).H(600).OverflowYScroll();
                    if (name == "draw fling") list.DragScroll();
                    for (int i = 0; i < 200; i++)
                        list.Child(Iodine.Signals.UI.Div().H(30).FlexNone().Bg(i % 2 == 0 ? red : blue).Child(Iodine.Signals.UI.Text("row")));
                    return Iodine.Signals.UI.Div().SizeFull().Child(list);
                });
                app = window;
                window.ScrollbarLinger = TimeSpan.Zero;   // fading from the first frame after a scroll
                window.Draw();
                var at = new Point(100, 300);
                window.Dispatch(new ScrollWheelEvent(at, new Point(0, -30), Precise: true));
                window.Draw();
                Assert.Equal(30, list.ScrollOffset.Y);
                return name switch
                {
                    // Every tenth frame a precise scroll (a repaint); between, the thumb fades (restyles).
                    "draw scrollbars" => i =>
                    {
                        if (i % 10 == 0) window.Dispatch(new ScrollWheelEvent(at, new Point(0, i % 20 == 0 ? -30 : 30), Precise: true));
                        window.Draw();
                    },
                    // Every tenth frame a wheel notch, eased over the frames between.
                    "draw glide" => i =>
                    {
                        if (i % 10 == 0) window.Dispatch(new ScrollWheelEvent(at, new Point(0, i % 20 == 0 ? -60 : 60)));
                        window.Draw();
                    },
                    // Every thirty frames a press, a quick drag and a release; it coasts between.
                    _ => i =>
                    {
                        int k = i % 30;
                        float dir = i % 60 < 30 ? -1 : 1;
                        if (k == 0) window.Dispatch(new MouseDownEvent(new Point(100, 300), MouseButton.Left));
                        else if (k < 5) window.Dispatch(new MouseMoveEvent(new Point(100, 300 + dir * 25 * k)));
                        else if (k == 5) window.Dispatch(new MouseUpEvent(new Point(100, 300 + dir * 100), MouseButton.Left));
                        window.Draw();
                    },
                };
            }
            case "draw gif kept":
            case "draw gif streamed":
            {
                // Twenty GIFs playing (time moves 40 ms a frame, so most frames show some of them a new frame):
                // a layer chosen or a frame uploaded, the scene presented again without a repaint.
                if (name == "draw gif streamed") host.Text.Images.ResidentAnimationBytes = 0;
                var gifs = new ImageData[4];
                for (int g = 0; g < gifs.Length; g++)
                    gifs[g] = ImageData.Decode(AnimatedImageTests.Gif(32, 32, 0, Enumerable.Range(0, 6)
                        .Select(f => new AnimatedImageTests.GifFrame(0, 0, 32, 32, Enumerable.Repeat((byte)((f + g) % 4), 32 * 32).ToArray(), 3 + g)).ToArray()));
                var d = Dispatcher.Current;
                d.UseManualTime(System.Diagnostics.Stopwatch.GetTimestamp());
                var window = SignalWindow.Mount(host, () =>
                {
                    var root = Iodine.Signals.UI.Div().SizeFull().Flex().FlexWrap().P(10).Gap(6);
                    for (int i = 0; i < 20; i++) root.Child(Iodine.Signals.UI.Image(gifs[i % gifs.Length]).W(64).H(64));
                    return root;
                });
                app = new Timed(window, d);
                window.Draw();
                int version = window.Scene.Version;
                long step = System.Diagnostics.Stopwatch.Frequency / 25;
                return i =>
                {
                    d.UseManualTime(d.Now + step);
                    if (window.IsDirty) window.Draw();
                    if (window.Scene.Version != version) throw new InvalidOperationException("A GIF's frame repainted the window.");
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
                    root = Iodine.Signals.UI.Div().SizeFull().Flex().P(10).Gap(6);
                    for (int i = 0; i < 100; i++)
                        root.Child(Iodine.Signals.UI.Image(images[i % images.Length], ImageFit.Cover).W(48).H(48).Rounded(24));
                    return root.Child(Iodine.Signals.UI.Image(big).W(300));
                });
                app = window;
                window.Draw();
                Assert.Equal(101, window.Scene.ImageCount);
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
                    root = Iodine.Signals.UI.Div().SizeFull().Flex().P(10).Gap(6);
                    for (int i = 0; i < 100; i++) root.Child(Iodine.Signals.UI.Svg(svg).W(24).H(24).TextColor(i % 2 == 0 ? red : blue));
                    return root;
                });
                app = window;
                window.Draw();
                Assert.Equal(300, window.Scene.SpriteCount);   // the diamond, the ring and the text in each
                return i => { root.InvalidatePaint(); window.Draw(); };
            }
        }
    }

    static Action<int> Scenario(string name, IRenderHost host, out IDisposable app)
    {
        if (name.StartsWith("field"))
        {
            // The form's note field reports edits as spans to a counter, so typing there makes no string.
            var form = new Iodine.Apps.Signals.SignalsFormApp(host);
            app = form;
            var note = form.NoteField;
            note.Focus();
            // Long enough to scroll: every caret move also re-scrolls the line.
            foreach (var r in "Analytical engine notes, the long version that runs well past the edge".EnumerateRunes())
                form.Dispatch(new TextInputEvent(r));
            form.Draw();
            Assert.True(note.IsFocused);
            Assert.Equal(70, form.NoteLength);   // the keys reached the field, so a zero below means something
            var at = note.WindowPosition;
            float y = at.Y + 12;
            return name switch
            {
                // A character typed, then erased: the line's arena run is rewritten in place.
                "field type" => i =>
                {
                    InputEvent e = i % 2 == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace);
                    form.Dispatch(e);
                    form.Draw();
                },
                // Back a word, forward a word, select a character, collapse: back where it started.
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
                },
                "field drag" => i =>
                {
                    form.Dispatch(new MouseDownEvent(new Point(at.X + 30, y), MouseButton.Left));
                    form.Dispatch(new MouseMoveEvent(new Point(at.X + 120 + i % 7 * 15, y)));
                    form.Dispatch(new MouseUpEvent(new Point(at.X + 120 + i % 7 * 15, y), MouseButton.Left));
                    form.Draw();
                },
                // The caret blinks every frame or so: its quad is restyled, nothing redrawn.
                "field blink" => SetBlink(form, TimeSpan.FromMilliseconds(1), i => form.Draw()),
                _ => throw new ArgumentException(name),
            };
        }

        if (name.StartsWith("area"))
        {
            // The form's text area: several paragraphs, wrapped, scrolled, reporting edits as spans.
            var form = new Iodine.Apps.Signals.SignalsFormApp(host);
            app = form;
            var area = form.BioField;
            area.Focus();
            const string bio = "Augusta Ada King, Countess of Lovelace, was an English mathematician and writer.\n"
                + "She is chiefly known for her work on Charles Babbage's proposed mechanical general-purpose computer, the Analytical Engine.\n"
                + "She was the first to recognise that the machine had applications beyond pure calculation.\n\n"
                + "Notes: 你好, مرحبا, 😀 and a long tail of words so that the area must scroll to show them all.";
            foreach (var r in bio.EnumerateRunes())
                form.Dispatch(r.Value == '\n' ? new KeyDownEvent(Key.Enter) : new TextInputEvent(r));
            form.Draw();
            Assert.Equal(bio.Length, form.BioLength);   // the keys reached the area
            // Into the middle of the second paragraph.
            for (int k = 0; k < 3; k++) form.Dispatch(new KeyDownEvent(Key.Up));
            form.Draw();
            var at = area.WindowPosition;
            string[] composing = ["k", "か", "かn", "かな"];
            return name switch
            {
                // A character typed then erased mid-paragraph: one paragraph reshaped, the undo step kept and dropped.
                "area type" => i =>
                {
                    form.Dispatch(i % 2 == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace));
                    form.Draw();
                },
                "area undo" => Prime(form, i =>
                {
                    form.Dispatch(new KeyDownEvent(Key.Z, i % 2 == 0 ? ModifierKeys.Primary : ModifierKeys.Primary | Modifiers.Shift));
                    form.Draw();
                }),
                // An input method composes two characters, commits them, and they are erased.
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
                },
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
                },
                "area scroll" => i =>
                {
                    form.Dispatch(new ScrollWheelEvent(new Point(at.X + 40, at.Y + 20), new Point(0, i % 2 == 0 ? 18 : -18), Precise: true));
                    form.Draw();
                },
                _ => throw new ArgumentException(name),
            };
        }

        if (name.StartsWith("rich"))
        {
            // A rich text area: paragraphs with bold, italic, a heading size and a colour, the caret mid-paragraph.
            const string doc = "Notes on the engine\nThe Analytical Engine weaves algebraic patterns just as the Jacquard loom weaves flowers and leaves.\n"
                + "It might act upon other things besides number, were objects found whose mutual relations could be expressed.\n"
                + "مرحبا 你好 😀 and a tail of words long enough to wrap onto several lines in a narrow area.";
            Node area = default;
            var window = SignalWindow.Mount(host, () => Iodine.Signals.UI.Div().SizeFull().P(20)
                .Child(area = Iodine.Signals.UI.RichTextArea(doc, rows: 12).W(360)));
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
            Assert.True(area.Formatting.At(55).Has(FormatFlags.Bold));   // the commands reach the text, so a zero below means something
            area.Formatting.Toggle(FormatFlags.Bold);
            Assert.False(area.Formatting.At(55).Has(FormatFlags.Bold));
            Assert.Equal(24, area.Formatting.At(3).Size);
            area.Select(60, 60);
            window.Draw();
            var red = new Rgba(0.9f, 0.1f, 0.1f, 1);
            var blue = new Rgba(0.1f, 0.1f, 0.9f, 1);
            return name switch
            {
                // A character typed then erased mid-paragraph: its formats spliced, one paragraph reshaped.
                "rich type" => i =>
                {
                    window.Dispatch(i % 2 == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace));
                    window.Draw();
                },
                "rich undo" => RichPrime(window, i =>
                {
                    window.Dispatch(new KeyDownEvent(Key.Z, i % 2 == 0 ? ModifierKeys.Primary : ModifierKeys.Primary | Modifiers.Shift));
                    window.Draw();
                }),
                // Bold on a selected word and off again: a format step each, the paragraph reshaped.
                "rich format" => FullHistory(i =>
                {
                    area.Select(52, 62);
                    window.Dispatch(new KeyDownEvent(Key.B, ModifierKeys.Primary));
                    window.Draw();
                }),
                // A colour on the selection: painted again, not shaped.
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
            const string paragraph = "Wrapped text keeps its glyphs, and breaking it into lines again for a new width "
                + "reuses the line records it already holds: nothing here should need the garbage collector. مرحبا 你好 😀";
            Node box = default, text = default;
            var window = SignalWindow.Mount(host, () => Iodine.Signals.UI.Div().SizeFull().ItemsStart().P(20)
                .Child(box = Iodine.Signals.UI.Div().W(260).Child(text = Iodine.Signals.UI.Text(paragraph).Selectable())));
            window.Draw();
            app = window;
            float wide = text.Layout.Height;
            box.StyleRef.Width = 180;
            window.Draw();
            Assert.True(text.Layout.Height > wide);   // narrower, more lines: the rewrap below is real
            box.StyleRef.Width = 260;
            window.Draw();
            var at = text.WindowPosition;
            return name switch
            {
                // The box narrows and widens: the paragraph breaks into a different number of lines each time.
                "text rewrap" => i => { box.StyleRef.Width = i % 2 == 0 ? 180 : 260; window.Draw(); },
                "text select" => i =>
                {
                    window.Dispatch(new MouseDownEvent(new Point(at.X + 5, at.Y + 5), MouseButton.Left));
                    window.Dispatch(new MouseMoveEvent(new Point(at.X + 40 + i % 5 * 30, at.Y + 25 + i % 3 * 18)));
                    window.Dispatch(new MouseUpEvent(new Point(at.X + 40 + i % 5 * 30, at.Y + 25 + i % 3 * 18), MouseButton.Left));
                    window.Draw();
                },
                _ => throw new ArgumentException(name),
            };
        }

        if (name.StartsWith("animate") || name is "timer text" or "frame callback")
        {
            // A hundred rows: tweened backgrounds, sprung widths, a counter a timer moves, or one a frame callback does.
            const int Rows = 100;
            var colors = new Animated<Rgba>[Rows];
            var widths = new Animated<float>[Rows];
            var count = new Signal<int>(0);
            var window = SignalWindow.Mount(host, () =>
            {
                var root = Iodine.Signals.UI.Div().SizeFull().FlexCol().P(10);
                for (int r = 0; r < Rows; r++)
                {
                    var c = colors[r] = Iodine.Signals.UI.Animated(Rgba.Hex(0x223344));
                    var w = widths[r] = Iodine.Signals.UI.Animated(100f);
                    var row = Iodine.Signals.UI.Div().H(6).Bg(() => c.Value);
                    Reactive.Bind(row, () => w.Value, static (n, v) => n.StyleRef.Width = v);
                    root.Child(row);
                }
                if (name == "frame callback") Iodine.Signals.UI.EveryFrame(_ => count.Value++);
                return root.Child(Iodine.Signals.UI.Text(t => t.Append("ticks: ").Append(count.Value)));
            });
            window.Draw();
            app = window;
            var dispatcher = Dispatcher.Current;
            var timer = name == "timer text" ? dispatcher.Every(TimeSpan.FromTicks(1), () => count.Value++) : default;
            Rgba a = Rgba.Hex(0x223344), b = Rgba.Hex(0x4C8DFF);
            // The motion below is real: a value moves between two frames, and the timer and callback run.
            colors[0].AnimateTo(b, TimeSpan.FromSeconds(10));
            widths[0].SpringTo(300);
            window.Draw();
            Thread.Sleep(2);
            if (name == "timer text") dispatcher.RunDue();
            window.Draw();
            Assert.NotEqual(Rgba.Hex(0x223344), colors[0].Peek());
            Assert.NotEqual(100f, widths[0].Peek());
            if (name is "timer text" or "frame callback") Assert.True(count.Peek() > 0);
            return name switch
            {
                // Every 20 frames all hundred head the other way, mid-motion as often as not.
                "animate colors" => i =>
                {
                    if (i % 20 == 0) foreach (var c in colors) c.AnimateTo(i % 40 == 0 ? b : a, TimeSpan.FromMilliseconds(30), Easing.EaseInOut);
                    window.Draw();
                },
                "animate widths" => i =>
                {
                    if (i % 20 == 0) foreach (var w in widths) w.SpringTo(i % 40 == 0 ? 300 : 100, SpringOptions.Stiff);
                    window.Draw();
                },
                "timer text" => i =>
                {
                    Thread.SpinWait(50);
                    dispatcher.RunDue();
                    window.Draw();
                },
                _ => i => window.Draw(),
            };
        }

        if (name.StartsWith("draw")) return DrawScenario(name, host, out app);
        if (name.StartsWith("layout")) return LayoutScenario(name, host, out app);
        if (name.StartsWith("services")) return ServicesScenario(name, host, out app);

        if (name.StartsWith("grid"))
        {
            var grid = Models.CreateGrid(Model.Signals, host, 100, 100);
            grid.Draw();
            app = grid;
            var all = Enumerable.Range(0, 100 * 100).ToArray();
            var rng = new Random(1);
            var sets = Enumerable.Range(0, 16).Select(_ => Enumerable.Range(0, 100).Select(_ => rng.Next(all.Length)).Distinct().ToArray()).ToArray();
            return name switch
            {
                "grid recolor 1 cell" => i => { grid.Recolor(all.AsSpan((int)((long)i * 7919 % all.Length), 1), 0.05f); grid.Draw(); },
                "grid recolor 1%" => i => { grid.Recolor(sets[i % sets.Length], 0.05f); grid.Draw(); },
                _ => i => { grid.Recolor(all, 0.01f); grid.Draw(); },
            };
        }

        var table = Models.CreateTable(Model.Signals, host);
        table.Create(1000);
        table.Draw();
        app = table;
        // Two labels per row to switch between, made up front: a short one and one that needs a bigger run.
        var labels = Enumerable.Range(0, 10).Select(i => (Short: $"row {i}", Long: $"row {i} with a much longer label than before")).ToArray();
        var signals = (table as Iodine.Apps.Signals.SignalsTableApp)!;
        static float Y(int i) => Theme.RowCenterY(3 + i % 10);
        return name switch
        {
            "idle" => _ => table.Draw(),
            "hover" => i => { table.Dispatch(new MouseMoveEvent(new Point(500, Y(i)))); table.Draw(); },
            "click select" => i =>
            {
                table.Dispatch(new MouseDownEvent(new Point(500, Y(i)), MouseButton.Left));
                table.Dispatch(new MouseUpEvent(new Point(500, Y(i)), MouseButton.Left));
                table.Draw();
            },
            "select" => i => { table.Select(i % 20); table.Draw(); },
            "scroll" => i => { table.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, i % 2 == 0 ? -56 : 56), Precise: true)); table.Draw(); },
            // The counter text is written by a TextBuilder: formatting, comparing, reshaping, relayout.
            "counter" => _ => { table.IncrementCounter(); table.Draw(); },
            // Ten labels change length back and forth: their arena runs are freed and taken again.
            "relabel" => i =>
            {
                using (Reactive.BatchScope())
                    for (int r = 0; r < labels.Length; r++)
                        signals.LabelAt(r * 3).Value = i % 2 == 0 ? labels[r].Long : labels[r].Short;
                table.Draw();
            },
            _ => throw new ArgumentException(name),
        };
    }

    /// <summary>Type a character first, so undo and redo have a step to move over.</summary>
    static Action<int> Prime(Iodine.Apps.Signals.SignalsFormApp form, Action<int> frame)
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
        for (int i = 0; i < Iodine.Signals.UndoHistory.MaxSteps + 2; i++) frame(i);
        return frame;
    }

    static Action<int> RichPrime(SignalWindow window, Action<int> frame)
    {
        window.Dispatch(new TextInputEvent(new System.Text.Rune('x')));
        window.Draw();
        return frame;
    }

    static Action<int> SetBlink(Iodine.Apps.Signals.SignalsFormApp form, TimeSpan interval, Action<int> frame)
    {
        form.Window.CaretBlinkInterval = interval;
        return frame;
    }
}
