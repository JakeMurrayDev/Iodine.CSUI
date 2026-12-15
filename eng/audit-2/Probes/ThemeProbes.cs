using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

public static class ThemeProbes
{
    static readonly Rgba Red = Rgba.Hex(0xFF0000), Green = Rgba.Hex(0x00FF00), Blue = Rgba.Hex(0x0000FF), Gold = Rgba.Hex(0xFFCC00);

    static Finding Box(Func<Node, Node> style, Func<TestWindow, Node, Finding> test)
    {
        Node box = default;
        return Kit.Bare(() => Div().P(20).Child(box = style(Div().Size(60))), w => test(w, box));
    }

    /// <summary>Reads the colour that reached the screen, as a bound colour is not in the node's <c>Style</c>.</summary>
    static Finding Painted(Func<Node, Node> style, Func<Node, Func<string>, Finding> test)
    {
        Node box = default;
        return Kit.Gpu(() => Div().P(20).Child(box = style(Div().Size(60))), (window, host) => test(box, () =>
        {
            window.Draw();
            var (r, g, b) = host.Pixel(50, 50);
            return $"#{r:X2}{g:X2}{b:X2}";
        }), 100, 100);
    }

    static Finding Is(Rgba expected, Node box, string note = "") => new(Kit.Near(box.Style.Background, expected), $"background {Kit.Hex(box.Style.Background)}, expected {Kit.Hex(expected)}{note}");

    public static void Register()
    {
        Runner.Add("cascade.last-setter", Outcome.Holds, "Of two plain setters the later call wins", () => Box(static n => n.Bg(Red).Bg(Green), static (_, b) => Is(Green, b)));

        Runner.Add("cascade.setter-over-binding", Outcome.Holds, "A plain setter written after a binding wins, as it does over another setter", () => Painted(static n => n.Bg(static t => Blue).Bg(Red), static (_, read) => new(read() == "#FF0000", $"painted {read()}")));

        Runner.Add("cascade.setter-later.hover", Outcome.Holds, "A plain setter on a mounted node acts the same whether or not the node has a hover style", () =>
        {
            string without = "", with = "";
            Painted(static n => n.Bg(static t => Blue), (box, read) => { box.Bg(Red); without = read(); return default; });
            Painted(static n => n.Bg(static t => Blue).Hover(static s => s.Opacity(1)), (box, read) => { box.Bg(Red); with = read(); return default; });
            return new(without == with, $"node.Bg(red) over a bound blue paints {without} without a hover style and {with} with one");
        });

        Runner.Add("cascade.setter-over-binding.width", Outcome.Holds, "A general Bind only writes: a setter over the width it wrote holds until its signal changes", () =>
        {
            var from = Signal(100f);
            return Box(n => n.Bind(() => from.Value, static (b, v) => b.W(v)), (w, b) =>
            {
                float bound = b.WindowBounds().Box.Width;
                b.W(30);
                w.Draw();
                float set = b.WindowBounds().Box.Width;
                from.Value = 80;
                w.Draw();
                float again = b.WindowBounds().Box.Width;
                return new(bound == 100 && set == 30 && again == 80, $"bound {bound}, set over it {set}, after the signal changes {again}");
            });
        });

        Runner.Add("cascade.replaced", Outcome.Holds, "The last declaration of a property replaces the one before it, as a later prop does in React or a later spread in Svelte", () =>
        {
            string border = "", width = "", two = "", background = "";
            string Read(Node b) => Kit.Near(b.Style.BorderColor, Red) ? "red" : Kit.Near(b.Style.BorderColor, Blue) ? "blue" : Kit.Near(b.Style.BorderColor, Green) ? "green" : "?";
            void Run(Func<Node, Signal<bool>, Node> style, Action<Node> read)
            {
                Signal<bool> on = null!;
                Box(n => style(n, on = Signal(false)), (w, b) => { read(b); on.Value = true; w.Draw(); read(b); return default; });
            }

            Run(static (n, on) => n.Border().BorderColor(() => on.Value ? Green : Blue).BorderColor(Red), b => border += Read(b) + " ");
            Run(static (n, on) => n.W(() => on.Value ? 80 : 100).W(30), b => width += b.WindowBounds().Box.Width + " ");
            Run(static (n, on) => n.Border().BorderColor(() => on.Value ? Green : Blue).BorderColor(static () => Red), b => two += Read(b) + " ");
            Signal<bool> bg = null!;
            Painted(n => { bg = Signal(false); return n.Bg(() => bg.Value ? Green : Blue).Bg(Red); }, (_, read) => { background = read() + " "; bg.Value = true; background += read(); return default; });
            return new(border == "red red " && width == "30 30 " && two == "red red " && background == "#FF0000 #FF0000", $"at first and after the signal changed: border {border}, width {width}, two bindings {two}, background {background}; a replaced declaration would stay red, 30 wide, red and #FF0000");
        });

        Runner.Add("cascade.style-reads", Outcome.Fails, "node.Style reads back a bound background", () => Painted(static n => n.Bg(static () => Blue), static (box, read) =>
            new(Kit.Near(box.Style.Background, Blue), $"painted {read()}, Style.Background reads {Kit.Hex(box.Style.Background)}; with a state style on the node it reads the colour")));

        Runner.Add("cascade.override-by-none", Outcome.Holds, "When(None) is an override layer: over every binding, under every state, through a theme switch", () => Box(static n => n.Bg(static t => t.Accent).When(NodeStates.None, static s => s.Bg(Red)).Hover(static s => s.Bg(Green)), static (w, b) =>
        {
            Themes.Mode = ThemeMode.Dark;
            w.Draw();
            bool kept = Kit.Near(b.Style.Background, Red);
            w.Hover(b);
            bool hover = Kit.Near(b.Style.Background, Green);
            w.Hover(new Point(390, 290));
            return new(kept && hover && Kit.Near(b.Style.Background, Red), $"after the switch override={kept}, hover over it={hover}, back to {Kit.Hex(b.Style.Background)}");
        }));

        Runner.Add("cascade.two-bindings", Outcome.Holds, "Of two bindings to one property the later one always wins", () =>
        {
            var first = Signal(Red);
            var second = Signal(Green);
            return Painted(n => n.Bg(() => first.Value).Bg(() => second.Value), (_, read) =>
            {
                string start = read();
                first.Value = Blue;
                string then = read();
                return new(start == "#00FF00" && then == "#00FF00", $"painted {start} at first, {then} after the first binding's signal changed");
            });
        });

        Runner.Add("cascade.state-order", Outcome.Holds, "States apply in the order of NodeStates, whatever order they are written in", () => Box(static n => n.Bg(Red).Focusable()
            .State(NodeStates.Checked, true).When(NodeStates.Checked, static s => s.Bg(Blue)).Hover(static s => s.Bg(Green)), static (w, b) =>
        {
            w.Hover(b);
            return Is(Blue, b, "; Checked is declared first and still beats Hover");
        }));

        Runner.Add("cascade.same-state", Outcome.Holds, "Two styles for one state merge, the later winning where they clash", () => Box(static n => n.Hover(static s => s.Bg(Red).Rounded(9)).Hover(static s => s.Bg(Green)), static (w, b) =>
        {
            w.Hover(b);
            return new(Kit.Near(b.Style.Background, Green) && b.Style.CornerRadii.TopLeft == 9, $"background {Kit.Hex(b.Style.Background)}, radius {b.Style.CornerRadii.TopLeft}");
        }));

        Runner.Add("cascade.combined", Outcome.Holds, "When(A | B) needs both, and ranks by its highest state", () => Box(static n => n.Bg(Red).State(NodeStates.Open, true)
            .When(NodeStates.Hover | NodeStates.Open, static s => s.Bg(Gold)), static (w, b) =>
        {
            bool one = Kit.Near(b.Style.Background, Red);
            w.Hover(b);
            return Is(Gold, b, $"; with Open alone it stayed the base ({one})");
        }));

        Runner.Add("cascade.negated", Outcome.Fails, "A style can apply while a state is off", () =>
        {
            var when = typeof(NodeExtensions).GetMethods().Where(static m => m.Name is "When" or "Unless" or "Not").Select(static m => m.Name + "(" + string.Join(", ", m.GetParameters().Skip(1).Select(static p => p.ParameterType.Name)) + ")");
            return new(false, string.Join(" ", when) + ": no negation; compose by writing the off style as the base and undoing it in the on state");
        });

        Runner.Add("cascade.base-under-state", Outcome.Holds, "A base written while a state covers it waits, and shows when the state ends", () => Box(static n => n.Bg(Red).Hover(static s => s.Bg(Green)), static (w, b) =>
        {
            w.Hover(b);
            b.Bg(Blue);
            w.Draw();
            bool covered = Kit.Near(b.Style.Background, Green);
            w.Hover(new Point(390, 290));
            return Is(Blue, b, $"; hover covered it meanwhile={covered}");
        }));

        Runner.Add("cascade.disabled", Outcome.Holds, "Disabled beats hover, press and component states, and a disabled node hears no clicks", () =>
        {
            var off = Signal(false);
            int clicks = 0;
            return Box(n => n.Bg(Red).OnClick(_ => clicks++).Hover(static s => s.Bg(Green)).State(NodeStates.Selected, true).When(NodeStates.Selected, static s => s.Bg(Blue)).Disabled(() => off.Value, static s => s.Bg(Gold)), (w, b) =>
            {
                w.Press(b);
                off.Value = true;
                w.Draw().Release();
                return new(Kit.Near(b.Style.Background, Gold) && clicks == 0, $"background {Kit.Hex(b.Style.Background)}, clicks {clicks} after a press held into disabling");
            });
        });

        Runner.Add("cascade.inherit-reset", Outcome.Holds, "Text properties inherit, override locally and inherit again once cleared", () =>
        {
            Node text = default;
            return Kit.Bare(() => Div().TextSize(20).TextColor(Red).Child(text = Text("Hi")), w =>
            {
                float big = text.Layout.Height;
                text.TextSize(10);
                w.Draw();
                float small = text.Layout.Height;
                text.StyleRef.FontSize = null;
                text.InvalidateLayout();
                w.Draw();
                return new(small < big && text.Layout.Height == big, $"line height {big} → {small} → {text.Layout.Height}; clearing goes through StyleRef, there is no builder for it");
            });
        });

        Runner.Add("cascade.recipe-twice", Outcome.Holds, "A recipe applied to a node that has one already replaces it where they clash", () => Kit.Window(() => Div().P(20).Child(s_node = Div().ButtonLook(Tone.Brand).ButtonLook(Tone.Danger).Child(Text("Go"))), w =>
        {
            w.Hover(s_node);
            w.Advance(TimeSpan.FromMilliseconds(200));
            return new(Kit.Near(s_node.Style.Background, Tokens.Desk.Bad), $"hovered background {Kit.Hex(s_node.Style.Background)}: the second recipe's, though both recipes' functions still run");
        }));

        Runner.Add("state.signal-read", Outcome.Fails, "A signal read inside a state style restyles the node while the state holds", () =>
        {
            var tint = Signal(Green);
            return Box(n => n.Bg(Red).Hover(s => s.Bg(tint.Value)), (w, b) =>
            {
                w.Hover(b);
                tint.Value = Blue;
                w.Draw().Draw();
                string still = Kit.Hex(b.Style.Background);
                w.Hover(new Point(390, 290)).Hover(b);
                return new(still == Kit.Hex(Blue), $"stayed {still} while hovered; hovering again gives {Kit.Hex(b.Style.Background)}");
            });
        });

        Runner.Add("state.signal-poked", Outcome.Holds, "Binding the same signal to any base property of the node works around it", () =>
        {
            var tint = Signal(Green);
            return Box(n => n.Bg(Red).Bind(() => tint.Value, static (b, _) => { _ = b.StyleRef.Background; }).Hover(s => s.Bg(tint.Value)), (w, b) =>
            {
                w.Hover(b);
                tint.Value = Blue;
                w.Draw();
                return Is(Blue, b, "; works because any StyleRef access queues the node's states, which no document says");
            });
        });

        Runner.Add("tokens.context-in-state", Outcome.Fails, "A context read inside a state style gives the value provided above the node", () => Kit.Bare(() => Provide(Tokens.Plain, Signal(Tokens.Deck), () => Div().P(20).Child(s_node = Div().Size(60).Bg(Red)
            .Hover(static s => s.Bg(Tokens.Plain.Value?.Value.Brand ?? Gold)))), w =>
        {
            w.Hover(s_node);
            return Is(Tokens.Deck.Brand, s_node, "; the state style runs outside the tree, so the context gives its default");
        }));

        Runner.Add("tokens.by-theme", Outcome.Holds, "Tokens keyed by a provided Theme reach bindings and state styles, and switch while hovered", () =>
        {
            return TestWindow.Run(() =>
            {
                var tokens = Signal(Tokens.Desk);
                int elsewhere = 0;
                Node button = default, outside = default;
                using var w = new TestWindow(() => Div().Children(
                    HarborUI.Provide(() => tokens.Value, () => Div().P(20).Child(button = Recipes.Button("Dock", static () => { }, Tone.Brand))),
                    HarborUI.Provide(static () => Tokens.Desk, () => outside = Div().Size(20).Bg(t => { elsewhere++; return t.Accent; }))), new Size(400, 300));
                w.Hover(button).Advance(TimeSpan.FromMilliseconds(300));
                string desk = $"{Kit.Hex(button.Style.Background)} h{button.Style.Height.Value}";
                int before = elsewhere;
                tokens.Value = Tokens.Deck;
                w.Draw().Advance(TimeSpan.FromMilliseconds(400));
                string deck = $"{Kit.Hex(button.Style.Background)} h{button.Style.Height.Value}";
                bool right = Kit.Near(button.Style.Background, Tokens.Deck.BrandDeep) && button.Style.Height.Value == 48;
                return new Finding(right && elsewhere == before, $"hovered {desk} → {deck}; a neighbour under another provider re-ran {elsewhere - before} times");
            });
        });

        Runner.Add("context.virtual-rows", Outcome.Holds, "A context, and so a provided theme, reaches a virtual list's rows as it reaches For rows", () =>
        {
            string inFor = "", inVirtual = "";
            return Kit.Bare(() => Provide(s_where, "provided", () => HarborUI.Provide(static () => Tokens.Deck, () => Div().SizeFull().FlexCol().Children(
                Div().For(static () => s_one, _ => { inFor = s_where.Value + " " + Themes.Current.RadiusMd; return Div().H(20); }),
                VirtualList<int>(static () => s_one, 20, _ => { inVirtual = s_where.Value + " " + Themes.Current.RadiusMd; return Div().H(20); }).Flex1()))), _ =>
                new(inFor == inVirtual, $"For reads \"{inFor}\", VirtualList reads \"{inVirtual}\" (a string context, then Theme.Radius)"));
        });

        Runner.Add("context.virtual-rows.errors", Outcome.Holds, "An error boundary above a virtual list catches a row that throws, as it does for For", () =>
        {
            string Try(Func<Func<int, Node>, Node> list)
            {
                try
                {
                    string shown = "";
                    Kit.Bare(() => Div().SizeFull().ErrorBoundary(() => list(static _ => throw new FormatException("bad row")), static (e, _) => Text("caught " + e.Message)), w => { shown = w.Tree.Dump(); return default; });
                    return shown.Contains("caught bad row", StringComparison.Ordinal) ? "caught" : "nothing shown";
                }
                catch (FormatException)
                {
                    return "thrown out of the window's frame";
                }
            }

            string inFor = Try(static row => Div().For(static () => s_one, row)), inVirtual = Try(static row => VirtualList<int>(static () => s_one, 20, r => row(r.Item)).SizeFull());
            return new(inFor == inVirtual, $"For: {inFor}; VirtualList: {inVirtual}");
        });

        Runner.Add("context.drag-preview", Outcome.Holds, "A drag preview is built with the theme provided around its source", () =>
        {
            string seen = "never built";
            Node source = default;
            return Kit.Bare(() => HarborUI.Provide(static () => Tokens.Deck, () => source = Div().Size(40).Draggable(static () => "cargo", _ => { seen = "radius " + Themes.Current.RadiusMd; return Div().Size(10); })), w =>
            {
                w.Press(source).Hover(new Point(120, 120)).Hover(new Point(160, 160));
                w.Release();
                return new(seen == "radius " + Tokens.Deck.Theme.RadiusMd, $"the preview read {seen}; its source's theme has radius {Tokens.Deck.Theme.RadiusMd}");
            });
        });

        Runner.Add("theme.default-text", Outcome.Holds, "Text in a window that sets no colours is readable in light mode", () => Contrast(static () => Div().SizeFull().P(20).Child(TextField("MMMMMMMM"))));

        Runner.Add("theme.default-text.composed", Outcome.Holds, "One TextColor token on the root makes it readable", () => Contrast(static () => Div().SizeFull().P(20).TextColor(static t => t.Text).Child(TextField("MMMMMMMM"))));

        Runner.Add("tokens.typed", Outcome.Holds, "An app can add its own tokens to Theme", () =>
        {
            var theme = Theme.Light.With(Tokens.Desk) with { Name = "Derived" };
            bool found = theme.TryGet<Tokens>(out var tokens);
            return new(found && ReferenceEquals(tokens, Tokens.Desk), $"a theme derived from one given Harbor's tokens has them={found}");
        });

        Runner.Add("motion.interrupt", Outcome.Holds, "A transition cut short turns back from where it was, without a jump", () => Box(static n => n.Bg(Rgba.Black).Hover(static s => s.Bg(Rgba.White)).Transition(StyleProps.Background, 200, new Easing(0, 0, 1, 1)), static (w, b) =>
        {
            w.Hover(b).Advance(TimeSpan.FromMilliseconds(100));
            float target = b.Style.Background.R;
            w.Hover(new Point(390, 290));
            w.Advance(TimeSpan.FromMilliseconds(16));
            bool moving = b.IsTransitioning();
            w.Advance(TimeSpan.FromMilliseconds(100));
            return new(moving && !b.IsTransitioning(), $"mid-way Style reads the target ({target:0.#}); reversed and settled within 116 ms={!b.IsTransitioning()}");
        }));

        Runner.Add("motion.token-change", Outcome.Holds, "A token change during a running transition continues from the shown colour to the new target", () =>
        {
            var tokens = Signal(s_slow);
            Node button = default;
            using var gpu = Iodine.CSUI.Rendering.GpuContext.CreateHeadless();
            using var text = TextSystem.CreateDefault();
            using var host = new HeadlessHost(gpu, text, new Size(160, 80), 2) { WaitForGpu = true };
            using var window = SignalWindow.Mount(host, () => HarborUI.Provide(() => tokens.Value, () => Div().P(20).Child(button = Recipes.Button("Dock", static () => { }, Tone.Brand).W(80).H(30))));
            window.Draw();
            (byte, byte, byte) Step(int ms)
            {
                Thread.Sleep(ms);
                Dispatcher.Current.RunDue();
                window.Draw();
                return host.Pixel(24, 30);
            }

            var rest = host.Pixel(24, 30);
            window.Dispatch(new MouseMoveEvent(new Point(40, 35), Modifiers.None));
            window.Draw();
            var half = Step(150);
            bool running = button.IsTransitioning();
            tokens.Value = s_slow with { BrandDeep = Rgba.Hex(0x5B2A86) };
            window.Draw();
            var after = host.Pixel(24, 30);
            Kit.Until(() => !button.IsTransitioning(), () => window.Draw());
            var end = host.Pixel(24, 30);
            int jump = Math.Abs(after.R - half.Item1) + Math.Abs(after.G - half.Item2) + Math.Abs(after.B - half.Item3);
            return new Finding(running && jump < 24 && end == (0x5B, 0x2A, 0x86), $"rest {rest}, half-way {half}, first frame after the change {after} (a step of {jump} levels), settled {end}");
        });

        Runner.Add("theme.trace", Outcome.Fails, "A provided theme's change re-runs only the styles under that provider", () => TestWindow.Run(() =>
        {
            var tokens = Signal(Tokens.Desk);
            int[] runs = new int[4];
            Node Part(int at) => Div().Size(30).Bg(t => { runs[at]++; return t.Accent; }).State(NodeStates.Selected, true).When(NodeStates.Selected, s => { runs[at + 1]++; s.BorderColor(static t => t.Danger); });
            using var w = new TestWindow(() => Div().Children(HarborUI.Provide(() => tokens.Value, () => Part(0)), HarborUI.Provide(static () => Tokens.DeskNight, () => Part(2))), new Size(200, 200));
            Array.Clear(runs);
            tokens.Value = Tokens.Deck;
            w.Draw();
            return new Finding(runs[2] == 0 && runs[3] == 0, $"under the changed provider: binding {runs[0]}×, state style {runs[1]}×; under the other: binding {runs[2]}×, state style {runs[3]}×. Bindings are tracked; every node holding a state on the thread is queued again");
        }));

        Runner.Add("theme.trace.input", Outcome.Holds, "After a switch to the other treatment a press lands on the control as now drawn, and its role and name stay", () => TestWindow.Run(() =>
        {
            var tokens = Signal(Tokens.Desk);
            int presses = 0;
            Node button = default;
            using var w = new TestWindow(() => HarborUI.Provide(() => tokens.Value, () => Div().P(20).ItemsStart().FlexCol().Child(button = Recipes.Button("Dock", () => presses++, Tone.Brand))), new Size(400, 300));
            var small = button.WindowBounds().Box;
            tokens.Value = Tokens.Deck;
            w.Advance(TimeSpan.FromSeconds(1));
            w.Draw();
            var large = button.WindowBounds().Box;
            w.Click(new Point(large.X + large.Width - 4, large.Y + large.Height / 2));
            var found = w.Get(Role.Button, "Dock").Node;
            return new Finding(presses == 1 && large.Width > small.Width && found == button, $"{small.Width:0}×{small.Height:0} became {large.Width:0}×{large.Height:0}; a press at its new right edge, outside the old box={large.X + large.Width - 4 > small.X + small.Width}, pressed it {presses}×; still the button named Dock={found == button}");
        }));

        Runner.Add("motion.reduced", Outcome.Holds, "The framework reports the person's reduced-motion, contrast and transparency preferences, beside a text scale the app sets, and its own motion obeys the first", () => TestWindow.Run(() =>
        {
            Node box = default, view = default, text = default;
            using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
                box = Div().Size(50).FlexNone().Bg(Rgba.Black).Transition(StyleProps.All, 200),
                text = Text("Larger").TextSize(() => (Preferences.IncreaseContrast ? 12 : 10) * Preferences.TextScale * (Preferences.ReduceTransparency ? 2 : 1)),
                view = Div().Flex1().MinH(0).OverflowYScroll().Child(Div().H(3000).FlexNone())), new Size(400, 300));
            w.Advance(TimeSpan.FromSeconds(1));
            (Preferences.ReduceMotion, Preferences.IncreaseContrast, Preferences.ReduceTransparency, Preferences.TextScale) = (true, true, true, 1.5f);
            box.W(150);
            w.Hover(view).Window.Dispatch(new ScrollWheelEvent(new Point(200, 200), new Point(0, -1), Precise: false));
            w.Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(16));
            bool jumps = !box.IsTransitioning();
            float at = view.ScrollOffset.Y;
            w.Advance(TimeSpan.FromSeconds(1));
            bool lands = at > 0 && at == view.ScrollOffset.Y;
            box.Bg(Rgba.White);
            w.Draw();
            bool fades = box.IsTransitioning();
            return new Finding(jumps && lands && fades && text.Style.FontSize == 36, $"a width jumps={jumps}, a wheel notch lands by the second frame={lands}, a colour still fades={fades}; text bound to the other three is {text.Style.FontSize} px, not 10");
        }));

        Runner.Add("motion.reduced.composed", Outcome.Holds, "A consumer can zero its own transitions through a token", () => TestWindow.Run(() =>
        {
            Node button = default;
            using var w = new TestWindow(() => HarborUI.Provide(static () => s_still, () => Div().P(20).Child(button = Recipes.Button("Dock", static () => { }, Tone.Brand))), new Size(400, 300));
            w.Hover(button);
            return new Finding(!button.IsTransitioning() && Kit.Near(button.Style.Background, s_still.BrandDeep), $"hover lands at once={!button.IsTransitioning()}");
        }));
    }

    /// <summary>The WCAG contrast between a field's background and the darkest pixel of its text, in a light window.</summary>
    static Finding Contrast(Func<Node> app) => TestWindow.Run(() =>
    {
        Themes.Mode = ThemeMode.Light;
        using var gpu = Iodine.CSUI.Rendering.GpuContext.CreateHeadless();
        using var text = TextSystem.CreateDefault();
        using var host = new HeadlessHost(gpu, text, new Size(280, 80), 2) { WaitForGpu = true };
        using var window = SignalWindow.Mount(host, app);
        window.Draw();
        var ground = host.Pixel(200, 35);
        var ink = ground;
        for (float x = 30; x < 110; x++)
        {
            for (float y = 24; y < 46; y++)
            {
                var p = host.Pixel(x, y);
                ink = p.G < ink.G ? p : ink;
            }
        }

        double ratio = (Luminance(ground) + 0.05) / (Luminance(ink) + 0.05);
        return new Finding(ratio >= 4.5, $"field {ground}, text {ink}: contrast {ratio:0.0}:1, where WCAG 2.2 asks 4.5:1");
    });

    static double Luminance((byte R, byte G, byte B) c)
    {
        static double Linear(byte v) => v / 255.0 is var s && s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    static readonly Context<string> s_where = new("default");
    static readonly IReadOnlyList<int> s_one = [1];
    static readonly Tokens s_slow = Tokens.Desk with { Name = "Slow", Quick = TimeSpan.FromMilliseconds(400) };
    static readonly Tokens s_still = Tokens.Desk with { Name = "Still", Quick = TimeSpan.Zero };
    [ThreadStatic] static Node s_node;
}
