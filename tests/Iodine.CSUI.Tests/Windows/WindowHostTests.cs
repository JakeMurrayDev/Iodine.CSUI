using System.Text;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What a signal window asks of a window on screen: the pointer's shape, and text input switched on only
/// while what has focus takes text. Also the window-level events: the pointer leaving, the window losing focus.
/// </summary>
public class WindowHostTests
{
    /// <summary>A host that records what the window asked of it instead of talking to an OS.</summary>
    internal sealed class RecordingHost(TextSystem text) : IRenderHost, IWindowHost
    {
        public Size LogicalSize => new(1280, 800);
        public float ScaleFactor => 2f;
        public TextSystem Text => text;
        GpuFrameStats IRenderHost.Present(Scene scene) => default;
        public CursorStyle Cursor = CursorStyle.Auto;
        public bool TextInput = true;
        public Bounds TextArea;
        public float TextCursor;
        public int FramesRequested;
        public void SetCursor(CursorStyle c) => Cursor = c;
        public TextInputKind TextKind;
        public void StartTextInput(Bounds area, float cursor) { TextInput = true; TextArea = area; TextCursor = cursor; }
        public void StartTextInput(Bounds area, float cursor, TextInputKind kind) { StartTextInput(area, cursor); TextKind = kind; }
        public void StopTextInput() => TextInput = false;
        public void RequestFrame() => FramesRequested++;
        public readonly List<DragData> SystemDrags = new();
        public bool TakesSystemDrags = true;
        public bool StartSystemDrag(DragData data) { SystemDrags.Add(data); return TakesSystemDrags; }
        public string Title { get; set; } = "";
        public readonly List<SystemTheme> Appearances = new();
        public void SetAppearance(SystemTheme appearance) => Appearances.Add(appearance);
    }

    static readonly TextSystem Text = TextSystem.CreateDefault();

    static Point Inside(Node n, float dx = 4, float dy = 4) => new(n.WindowPosition.X + dx, n.WindowPosition.Y + dy);

    sealed record Photo(string Path);

    [Fact]
    public void A_screen_reader_hears_the_window_by_its_title_as_it_is_now()
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }

        var host = new RecordingHost(Text) { Title = "Board · 42 ms" };
        var window = SignalWindow.Mount(host, () => Div().SizeFull().Child(Text("Board")));
        window.Draw();
        window.AccessKitUpdate(full: true).Should().Contain("label: \"Board · 42 ms\"");

        host.Title = "Board · 3 ms";
        window.AccessTitleChanged.Should().BeTrue("a changed title is news even in a frame that drew nothing");
        window.AccessKitUpdate(full: false).Should().Contain("label: \"Board · 3 ms\"", "the window's name follows its title");
        window.AccessTitleChanged.Should().BeFalse();
        window.AccessKitUpdate(full: false).Should().NotContain("Board", "a title already sent isn't sent again");
        window.Dispose();
    }

    [Fact]
    public void A_drag_that_leaves_the_window_passes_to_the_OS_with_what_DragOut_gives_and_ends_in_the_app()
    {
        var host = new RecordingHost(Text);
        var dropped = new List<string>();
        var file = Path.Combine(Path.GetTempPath(), "a.png");
        Node photo = default, note = default, target = default, plain = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().FlexCol().Gap(10).Children(
            photo = Div().W(100).H(40).Active(s => s.Bg(Rgba.Hex(0x808080)))
                .Draggable(() => new Photo(file), p => Div().W(80).H(30))
                .DragOut((Photo p) => DragData.Files(p.Path)),
            note = Div().W(100).H(40).Draggable(() => new Photo("")).DragOut((Photo p) => p.Path.Length > 0 ? DragData.Files(p.Path) : null),
            plain = Div().W(100).H(40).Draggable(() => new Photo("/tmp/b.png")),
            target = Div().W(200).H(100).OnDrop<Photo>((p, _) => dropped.Add(p.Path))));
        window.Draw();
        int mounted = UI.LiveCounts.Nodes;

        window.Dispatch(new MouseDownEvent(Inside(photo), MouseButton.Left));
        window.Dispatch(new MouseMoveEvent(Inside(target, 20, 20)));
        window.IsDragging.Should().BeTrue();
        UI.LiveCounts.Nodes.Should().Be(mounted + 1);
        photo.States().HasFlag(NodeStates.Active).Should().BeTrue();
        window.Dispatch(new MouseMoveEvent(new Point(-5, 300)));
        host.SystemDrags.Single().FilePaths!.Should().Equal([file]);
        window.IsDragging.Should().BeFalse();
        UI.LiveCounts.Nodes.Should().Be(mounted);
        photo.States().HasFlag(NodeStates.Active).Should().BeFalse();
        window.Dispatch(new MouseUpEvent(new Point(-5, 300), MouseButton.Left));
        dropped.Should().BeEmpty();

        window.Dispatch(new MouseDownEvent(Inside(note), MouseButton.Left));
        window.Dispatch(new MouseMoveEvent(new Point(1400, 300)));
        window.IsDragging.Should().BeTrue();
        host.SystemDrags.Should().ContainSingle();
        window.Dispatch(new MouseMoveEvent(Inside(target, 20, 20)));
        window.Dispatch(new MouseUpEvent(Inside(target, 20, 20), MouseButton.Left));
        dropped.Should().Equal([""]);

        window.Dispatch(new MouseDownEvent(Inside(plain), MouseButton.Left));
        window.Dispatch(new MouseMoveEvent(new Point(-5, 300)));
        window.IsDragging.Should().BeTrue();
        window.CancelDrag();
        window.Dispatch(new MouseUpEvent(new Point(-5, 300), MouseButton.Left));
        host.TakesSystemDrags = false;
        window.Dispatch(new MouseDownEvent(Inside(photo), MouseButton.Left));
        window.Dispatch(new MouseMoveEvent(new Point(-5, 300)));
        window.Dispatch(new MouseMoveEvent(new Point(-9, 300)));
        host.SystemDrags.Count.Should().Be(2);
        window.Dispatch(new MouseMoveEvent(Inside(target, 20, 20)));
        window.Dispatch(new MouseMoveEvent(new Point(-5, 300)));
        host.SystemDrags.Count.Should().Be(3);
        window.IsDragging.Should().BeTrue();
        window.Dispatch(new MouseUpEvent(Inside(target, 20, 20), MouseButton.Left));
        dropped.Should().Equal(["", file]);

        FluentActions.Invoking(() => Div().DragOut((Photo p) => null)).Should().ThrowExactly<InvalidOperationException>();
        FluentActions.Invoking(() => DragData.Files("relative.png")).Should().ThrowExactly<ArgumentException>();
        window.Dispose();
    }

    [Fact]
    public void A_drag_the_OS_gives_back_as_the_pointer_returns_keeps_its_preview_and_drops_what_was_picked_up()
    {
        var host = new RecordingHost(Text) { TakesSystemDrags = false };
        var picked = new Photo("a.png");
        var dropped = new List<Photo>();
        var texts = new List<string>();
        Node photo = default, target = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().FlexCol().Gap(10).Children(
            photo = Div().W(100).H(40).Draggable(() => picked, p => Div().W(80).H(30)).DragOut((Photo p) => DragData.Text(p.Path)),
            target = Div().W(200).H(100).OnDrop<Photo>((p, _) => dropped.Add(p)).OnDrop<DroppedText>((t, _) => texts.Add(t.Text))));
        window.Draw();
        int mounted = UI.LiveCounts.Nodes;

        window.Dispatch(new MouseDownEvent(Inside(photo), MouseButton.Left));
        for (int trip = 1; trip <= 2; trip++)
        {
            window.Dispatch(new MouseMoveEvent(new Point(-5, 300)));
            host.SystemDrags.Count.Should().Be(trip, "each time it leaves, the OS has it again");
            window.Dispatch(new MouseMoveEvent(Inside(target, 20, 20)));
            window.DragPayload.Should().BeSameAs(picked);
            window.DropTarget.Should().Be(target);
            UI.LiveCounts.Nodes.Should().Be(mounted + 1, "the preview follows the pointer again");
            window.Draw().Should().BeTrue();
        }

        window.Dispatch(new MouseUpEvent(Inside(target, 20, 20), MouseButton.Left));
        dropped.Should().Equal([picked]);
        texts.Should().BeEmpty();

        window.Dispatch(new MouseDownEvent(Inside(photo), MouseButton.Left));
        window.Dispatch(new MouseMoveEvent(new Point(-5, 300)));
        window.Dispatch(new MouseMoveEvent(Inside(target, 20, 20)));
        window.Dispatch(new KeyDownEvent(Key.Escape));
        window.Dispatch(new MouseUpEvent(Inside(target, 20, 20), MouseButton.Left));
        dropped.Should().ContainSingle("Escape cancels a drag that came back");
        UI.LiveCounts.Nodes.Should().Be(mounted);
        window.Dispose();
    }

    [Fact]
    public void A_drag_that_leaves_again_and_again_carries_the_same_file_until_it_ends()
    {
        var host = new RecordingHost(Text) { TakesSystemDrags = false };
        int asked = 0;
        Node report = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().Child(
            report = Div().W(100).H(40).Draggable(() => new Photo("")).DragOut((Photo p) => ++asked == 1 ? null : DragData.Promise("Report.txt", _ => { }))));
        window.Draw();

        for (int drag = 1; drag <= 2; drag++)
        {
            window.Dispatch(new MouseDownEvent(Inside(report), MouseButton.Left));
            for (int trip = 1; trip <= 3; trip++)
            {
                window.Dispatch(new MouseMoveEvent(new Point(-5, 300)));
                window.Dispatch(new MouseMoveEvent(new Point(300, 300)));
            }

            window.Dispatch(new MouseUpEvent(new Point(300, 300), MouseButton.Left));
        }

        asked.Should().Be(3, "it is asked until it gives something, once for each drag");
        host.SystemDrags.Should().HaveCount(5);
        host.SystemDrags.Take(2).Distinct().Should().ContainSingle();
        host.SystemDrags.Skip(2).Distinct().Should().ContainSingle().Which.Should().NotBeSameAs(host.SystemDrags[0]);
        window.Dispose();
    }

    [Fact]
    public void The_cursor_comes_from_the_innermost_node_that_sets_one_and_a_field_shows_an_I_beam()
    {
        var host = new RecordingHost(Text);
        Node button = default, label = default, field = default, plain = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().FlexCol().P(20).Gap(10)
            .Child(button = Div().W(200).H(30).Cursor(CursorStyle.Pointer).OnClick(_ => { })
                .Child(label = Div().W(50).H(20).OnHover(_ => { })))
            .Child(field = TextField("hello").W(200))
            .Child(plain = Div().W(200).H(30).OnClick(_ => { })));
        window.Draw();

        window.Dispatch(new MouseMoveEvent(Inside(button, 150)));
        host.Cursor.Should().Be(CursorStyle.Pointer);
        window.Dispatch(new MouseMoveEvent(Inside(label)));
        host.Cursor.Should().Be(CursorStyle.Pointer);
        window.Dispatch(new MouseMoveEvent(Inside(field)));
        host.Cursor.Should().Be(CursorStyle.Text);
        window.Dispatch(new MouseMoveEvent(Inside(plain)));
        host.Cursor.Should().Be(CursorStyle.Arrow);

        window.Dispatch(new MouseDownEvent(Inside(field), MouseButton.Left));
        window.Dispatch(new MouseMoveEvent(Inside(button, 150)));
        host.Cursor.Should().Be(CursorStyle.Text);
        window.Dispatch(new MouseUpEvent(Inside(button, 150), MouseButton.Left));
        host.Cursor.Should().Be(CursorStyle.Pointer);

        window.Dispatch(new PointerLeaveEvent());
        host.Cursor.Should().Be(CursorStyle.Arrow);
        window.Dispatch(new MouseMoveEvent(Inside(button, 150)));
        host.Cursor.Should().Be(CursorStyle.Pointer);
        window.Dispose();
    }

    [Fact]
    public void Text_input_is_on_only_while_a_field_or_a_text_handler_has_focus()
    {
        var host = new RecordingHost(Text);
        Node field = default, button = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().FlexCol().P(20)
            .Child(field = TextField("hi").W(300))
            .Child(button = Div().W(100).H(30).Focusable()));
        window.Draw();
        host.TextInput.Should().BeFalse();

        window.Dispatch(new MouseDownEvent(Inside(field), MouseButton.Left));
        window.Dispatch(new MouseUpEvent(Inside(field), MouseButton.Left));
        host.TextInput.Should().BeTrue();
        host.TextArea.X.Should().Be(field.WindowPosition.X);
        host.TextArea.Y.Should().Be(field.WindowPosition.Y);
        host.TextArea.Width.Should().Be(300);

        window.Dispatch(new KeyDownEvent(Key.Tab));
        window.Focused.Should().Be(button);
        host.TextInput.Should().BeFalse();
        window.Dispose();

        var host2 = new RecordingHost(Text);
        Node early = default;
        var window2 = SignalWindow.Mount(host2, () => Div().SizeFull().P(40).Child(early = TextField("x").W(250)));
        early.Focus();
        window2.Draw();
        host2.TextInput.Should().BeTrue();
        host2.TextArea.Should().Be(new Bounds(early.WindowPosition.X, early.WindowPosition.Y, 250, host2.TextArea.Height));
        (host2.TextArea.Height > 0).Should().BeTrue();
        window2.Dispose();

        var host3 = new RecordingHost(Text);
        var typed = new StringBuilder();
        var window3 = SignalWindow.Mount(host3, () => Div().SizeFull().OnTextInput(t => { typed.Append(t.Text.ToString()); return true; }));
        window3.Draw();
        host3.TextInput.Should().BeTrue();
        window3.Dispatch(new TextInputEvent(new Rune('q'))).Should().BeTrue();
        typed.ToString().Should().Be("q");
        window3.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_jump_gets_there_with_no_frame_but_those_it_asks_for(bool list)
    {
        var host = new RecordingHost(Text);
        Node view = default, foot = default;
        VirtualList<string>? rows = null;
        var items = Enumerable.Range(0, 500).Select(static i => $"Row {i}").ToArray();
        var window = SignalWindow.Mount(host, () => Div().SizeFull().Child(view = list
            ? (rows = VirtualList<string>(() => items, 20, static _ => Div().H(20)).W(200).H(100)).Node
            : Div().W(200).H(100).OverflowYScroll().Children(Div().H(2000).FlexNone(), foot = Div().H(20).FlexNone())));
        for (int i = 0; i < 5; i++)
        {
            window.Draw();
        }

        if (list)
        {
            rows!.ScrollToEnd(animate: true);
        }
        else
        {
            foot.ScrollIntoView(animate: true);
        }

        int drawn = 0;
        do
        {
            host.FramesRequested = 0;
            Thread.Sleep(1);
            window.Draw();
            drawn++;
        }
        while (host.FramesRequested > 0 && drawn < 2000);

        view.ScrollOffset.Y.Should().Be(list ? 9900 : 1920, "each frame of a jump asks for the next, with no input to bring one");
        window.Dispose();
    }

    [Fact]
    public void The_pointer_leaving_the_window_ends_hover()
    {
        var host = new RecordingHost(Text);
        var log = new List<bool>();
        Node box = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().P(10).Child(box = Div().W(100).H(100).OnHover(log.Add)));
        window.Draw();
        window.Dispatch(new MouseMoveEvent(Inside(box)));
        log.Should().Equal([true]);
        window.Dispatch(new PointerLeaveEvent()).Should().BeTrue();
        log.Should().Equal([true, false]);
        window.Dispatch(new PointerLeaveEvent()).Should().BeFalse();
        window.Dispose();
    }

    [Fact]
    public void A_node_built_or_moved_under_a_still_pointer_hears_it_come_and_go()
    {
        var host = new RecordingHost(Text);
        var log = new List<bool>();
        var shown = Signal(false);
        var left = Signal(0f);
        Node spot = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().P(10).Children(
            spot = Div().Absolute().Left(10).Top(10).W(100).H(100),
            Div().Show(() => shown.Value, () => Div().W(100).H(100).Mx(() => left.Value).OnHover(log.Add))));
        window.Draw();
        window.Dispatch(new MouseMoveEvent(Inside(spot)));
        log.Should().BeEmpty();
        shown.Value = true;
        window.Draw();
        log.Should().Equal([true]);
        window.Draw();
        log.Should().Equal([true]);
        left.Value = 300;
        window.Draw();
        log.Should().Equal([true, false]);
        window.Dispatch(new MouseMoveEvent(Inside(spot, 20)));
        log.Should().Equal([true, false]);
        window.Dispose();
    }

    [Fact]
    public void Losing_window_focus_ends_a_drag_the_release_would_never_reach()
    {
        var host = new RecordingHost(Text);
        Node field = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().P(20).Child(field = TextField("hello world").W(300)));
        window.Draw();
        var start = Inside(field, 1);
        window.Dispatch(new MouseDownEvent(start, MouseButton.Left));
        window.Dispatch(new MouseMoveEvent(Inside(field, 40)));
        var during = field.Selection;
        during.Caret.Should().NotBe(during.Anchor);

        window.Dispatch(new WindowFocusEvent(false)).Should().BeFalse();
        window.IsWindowFocused.Should().BeFalse();
        window.Dispatch(new MouseMoveEvent(Inside(field, 280)));
        field.Selection.Should().Be(during);
        window.Dispatch(new WindowFocusEvent(true));
        window.IsWindowFocused.Should().BeTrue();
        window.Dispose();
    }
}
