using AwesomeAssertions;

using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.TeardownTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A window opened with its content: the content hears the window, goes with it, and may close it from wherever its code runs.
/// </summary>
[Collection(AllocationBudgets.Name)]
public class OpenedWindowTests
{
    static readonly TextSystem Fonts = TextSystem.CreateDefault();

    /// <summary>A window as the platform runs one, without the system's: it closes at the end of a pass, or at once if disposed.</summary>
    internal sealed class Stand : IOpenWindow, IWindowHost
    {
        bool _closing;

        public bool JudgesClicks { get; init; }

        public event Action<InputEvent>? Input;
        public event Action? Frame;
        public event Action? Closed;

        public int Presented { get; private set; }
        public int Closes { get; private set; }
        public Size LogicalSize => new(400, 300);
        public float ScaleFactor => 2;
        public TextSystem Text => Fonts;

        GpuFrameStats IRenderHost.Present(Scene scene)
        {
            Presented++;
            return default;
        }

        public void SetCursor(CursorStyle cursor) { }
        public void StartTextInput(Bounds area, float cursor) { }
        public void StopTextInput() { }
        public void RequestFrame() { }
        public void Close() => _closing = true;
        public void Send(InputEvent e) => Input?.Invoke(e);

        public void Pass()
        {
            if (!_closing)
            {
                Frame?.Invoke();
            }

            if (_closing)
            {
                Dispose();
            }
        }

        public void Dispose()
        {
            _closing = true;
            if (Closes++ == 0)
            {
                var closed = Closed;
                Closed = null;
                closed?.Invoke();
            }
        }
    }

    static ((int, int, int) Graph, int Nodes, int Boundaries) Counts() =>
        (Reactive.LiveCounts, UiStore.Current.LiveCounts.Nodes, UiStore.Current.Boundaries.Count);

    [Fact]
    public void Its_content_hears_input_is_drawn_when_something_changed_and_goes_as_it_closes() => TestWindow.Run(() =>
    {
        var before = Counts();
        int pressed = 0, cleaned = 0;
        var wide = Signal(40f);
        Node button = default;
        var host = new Stand();
        var content = SignalWindow.Fill(host, () =>
        {
            OnCleanup(() => cleaned++);
            return Div().SizeFull().ItemsStart().Child(button = Div().W(() => wide.Value).H(20).OnClick(_ => pressed++));
        });
        host.Pass();
        host.Presented.Should().Be(1);
        host.Pass();
        host.Presented.Should().Be(1, "nothing changed");
        wide.Value = 60;
        host.Pass();
        host.Presented.Should().Be(2);

        var at = button.MiddleInWindow;
        host.Send(new MouseDownEvent(at, MouseButton.Left, Modifiers.None, 1));
        host.Send(new MouseUpEvent(at, MouseButton.Left, Modifiers.None));
        pressed.Should().Be(1);

        int cleanedAsTheAppHeard = -1;
        host.Closed += () => cleanedAsTheAppHeard = cleaned;
        host.Close();
        cleaned.Should().Be(0, "the window goes at the end of the pass");
        host.Pass();
        (cleaned, cleanedAsTheAppHeard, host.Closes).Should().Be((1, 1, 1));
        content.Dispose();
        host.Send(new KeyDownEvent(Key.A, Modifiers.None));
        Counts().Should().Be(before);
    });

    [Fact]
    public void Disposing_the_content_closes_the_window_once() => TestWindow.Run(() =>
    {
        var host = new Stand();
        var content = SignalWindow.Fill(host, static () => Div());
        content.Dispose();
        content.Dispose();
        host.Closes.Should().Be(0);
        host.Pass();
        host.Closes.Should().Be(1);
    });

    public static TheoryData<string, string> Places()
    {
        var data = new TheoryData<string, string>();
        foreach (string from in (string[])["builder", "late builder", "handler", "effect", "cleanup", "frame"])
        {
            foreach (string how in (string[])["close", "dispose", "content"])
            {
                data.Add(from, how);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Places))]
    public void It_may_be_closed_from_wherever_the_contents_code_runs(string from, string how) => TestWindow.Run(() =>
    {
        var before = Counts();
        var on = Signal(false);
        int cleaned = 0;
        Node button = default;
        SignalWindow? content = null;
        var host = new Stand();
        void End()
        {
            switch (how)
            {
                case "close":
                    host.Close();
                    break;
                case "dispose":
                    host.Dispose();
                    break;
                default:
                    content?.Dispose();
                    break;
            }
        }

        content = SignalWindow.Fill(host, () =>
        {
            OnCleanup(() => cleaned++);
            if (from == "builder")
            {
                End();
            }

            return Div().SizeFull().ItemsStart()
                .Child(button = Div().Size(20).OnClick(_ => End()))
                .Show(() => on.Value, () =>
                {
                    if (from == "late builder")
                    {
                        End();
                    }

                    Effect(() =>
                    {
                        if (from == "effect")
                        {
                            End();
                        }
                    });
                    OnCleanup(() =>
                    {
                        if (from == "cleanup")
                        {
                            End();
                        }
                    });
                    return Div().Size(10);
                })
                .Child(Canvas(_ =>
                {
                    if (from == "frame")
                    {
                        End();
                    }
                }).Size(10));
        });
        host.Pass();
        if (from == "handler")
        {
            var at = button.MiddleInWindow;
            host.Send(new MouseDownEvent(at, MouseButton.Left, Modifiers.None, 1));
            host.Send(new MouseUpEvent(at, MouseButton.Left, Modifiers.None));
        }

        Caught(() => on.Value = true).Should().BeNull();
        host.Pass();
        Caught(() => on.Value = false).Should().BeNull();
        host.Pass();
        host.Pass();
        if (from == "builder" && how == "content")
        {
            host.Closes.Should().Be(0, "there is no content to dispose yet");
            content.Dispose();
            host.Pass();
        }

        (cleaned, host.Closes >= 1).Should().Be((1, true));
        Counts().Should().Be(before);
        Graph.Current.Validate();
    });

    [Fact]
    public void A_builder_that_throws_closes_the_window_and_leaves_nothing() => TestWindow.Run(() =>
    {
        var before = Counts();
        var host = new Stand();
        FluentActions.Invoking(() => SignalWindow.Fill(host, static () =>
        {
            _ = Div().Size(5);
            throw new InvalidOperationException("no fonts");
        })).Should().ThrowExactly<InvalidOperationException>().WithMessage("no fonts");
        host.Closes.Should().Be(1);
        Counts().Should().Be(before);
    });

    [Fact]
    public void A_cleanup_that_throws_leaves_the_content_disposed_and_the_apps_handlers_told() => TestWindow.Run(() =>
    {
        var before = Counts();
        bool told = false;
        Exception? heard = null;
        void Hear(object? sender, UnhandledErrorEventArgs e)
        {
            if (e.Error is InvalidOperationException { Message: "cleanup" })
            {
                heard = e.Error;
                e.Handled = true;
            }
        }

        var host = new Stand();
        _ = SignalWindow.Fill(host, static () =>
        {
            OnCleanup(static () => throw new InvalidOperationException("cleanup"));
            return Div();
        });
        host.Closed += () => told = true;
        Diagnostics.UnhandledError += Hear;
        try
        {
            host.Close();
            host.Pass();
        }
        finally { Diagnostics.UnhandledError -= Hear; }

        (told, heard is not null).Should().Be((true, true));
        Counts().Should().Be(before);
    });

    [Fact]
    public void What_is_still_open_as_the_loop_ends_closes_the_newest_first_and_an_error_keeps_none_open() => TestWindow.Run(() =>
    {
        var before = Counts();
        var heard = new List<string>();
        Stand Open(string name, Action? closed = null)
        {
            var host = new Stand();
            _ = SignalWindow.Fill(host, () =>
            {
                OnCleanup(() => heard.Add(name + " cleaned"));
                return Div();
            });
            host.Closed += () =>
            {
                heard.Add(name + " closed");
                closed?.Invoke();
            };
            return host;
        }

        Stand first = Open("first"), gone = Open("gone"), second = Open("second", static () => throw new InvalidOperationException("no disk")), third = Open("third");
        var own = new Stand();
        var byHand = SignalWindow.Mount(own, static () => Div());
        gone.Close();
        gone.Pass();
        heard.Clear();

        FluentActions.Invoking(Platform.CloseFilled).Should().ThrowExactly<InvalidOperationException>().WithMessage("no disk");

        heard.Should().Equal("third cleaned", "third closed", "second cleaned", "second closed", "first cleaned", "first closed");
        (first.Closes, gone.Closes, second.Closes, third.Closes, own.Closes).Should().Be((1, 1, 1, 1, 0), "a window the app made itself is the app's");
        Platform.CloseFilled();
        first.Closes.Should().Be(1);
        byHand.Dispose();
        Counts().Should().Be(before);
    });

    [Fact]
    public void One_that_closes_another_as_the_loop_ends_closes_each_once() => TestWindow.Run(() =>
    {
        Stand owner = new(), palette = new(), last = new();
        var content = SignalWindow.Fill(owner, static () => Div());
        var tools = SignalWindow.Fill(palette, static () => Div());
        _ = SignalWindow.Fill(last, static () => Div());
        last.Closed += () =>
        {
            tools.Dispose();
            content.Dispose();
        };
        Platform.CloseFilled();
        (owner.Closes, palette.Closes, last.Closes).Should().Be((1, 1, 1));
    });

    [Fact]
    public void DevTools_goes_as_its_window_is_closed_from_outside_and_can_be_opened_again() => TestWindow.Run(() =>
    {
        var before = Counts();
        Stand app = new(), tools = new(), again = new();
        var content = SignalWindow.Fill(app, static () => Div().SizeFull());
        app.Pass();
        var dev = new DevTools(content, tools, tools);
        content.DevTools.Should().BeSameAs(dev);
        tools.Pass();

        tools.Close();
        tools.Pass();
        content.DevTools.Should().BeNull("a DevTools without its window would answer the shortcut with nothing");
        app.Pass();

        content.DevTools.Should().BeNull();
        dev = new DevTools(content, again, again);
        again.Pass();
        app.Close();
        app.Pass();
        again.Pass();
        (tools.Closes, again.Closes, content.DevTools is null).Should().Be((1, 1, true), "it goes with the window it looks at");
        Counts().Should().Be(before);
    });

    [Fact]
    public void Windows_opened_one_after_another_without_fonts_of_their_own_share_the_systems() => TestWindow.Run(() =>
    {
        Platform.SharedText.Should().BeNull("no window is open");
        SignalWindow.SharedText.Should().BeSameAs(SignalWindow.SharedText, "they are made once, and not again for each window that opens after the last has closed");
    });

    [Fact]
    public void Passes_and_moves_of_the_pointer_allocate_nothing() => TestWindow.Run(() =>
    {
        var host = new Stand();
        var content = SignalWindow.Fill(host, static () => Div().SizeFull().Child(Div().Size(50).Hover(static s => s.Bg(Rgba.White))));
        host.Pass();
        InputEvent[] moves = [new MouseMoveEvent(new Point(10, 10), Modifiers.None), new MouseMoveEvent(new Point(200, 200), Modifiers.None)];
        void Step(int i)
        {
            host.Send(moves[i & 1]);
            host.Pass();
            host.Pass();
        }

        Allocation.Measure(Step, Allocation.WarmUp(Step, 60), 60, 0, out _).Should().Be(0);
        content.Dispose();
    });
}
