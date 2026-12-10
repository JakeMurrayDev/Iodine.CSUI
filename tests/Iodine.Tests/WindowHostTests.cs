using System.Text;
using Iodine.Rendering;
using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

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
        public GpuFrameStats Present(Scene scene) => default;
        public CursorStyle Cursor = CursorStyle.Auto;
        public bool TextInput = true;
        public Bounds TextArea;
        public float TextCursor;
        public int FramesRequested;
        public void SetCursor(CursorStyle c) => Cursor = c;
        public void StartTextInput(Bounds area, float cursor) { TextInput = true; TextArea = area; TextCursor = cursor; }
        public void StopTextInput() => TextInput = false;
        public void RequestFrame() => FramesRequested++;
    }

    static readonly TextSystem Text = TextSystem.CreateDefault();

    static Point Inside(Node n, float dx = 4, float dy = 4) => new(n.WindowPosition.X + dx, n.WindowPosition.Y + dy);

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
        Assert.Equal(CursorStyle.Pointer, host.Cursor);
        // An interactive child that sets no cursor shows its container's.
        window.Dispatch(new MouseMoveEvent(Inside(label)));
        Assert.Equal(CursorStyle.Pointer, host.Cursor);
        window.Dispatch(new MouseMoveEvent(Inside(field)));
        Assert.Equal(CursorStyle.Text, host.Cursor);
        window.Dispatch(new MouseMoveEvent(Inside(plain)));
        Assert.Equal(CursorStyle.Arrow, host.Cursor);

        // Dragging a selection out of the field keeps the I-beam until the release.
        window.Dispatch(new MouseDownEvent(Inside(field), MouseButton.Left));
        window.Dispatch(new MouseMoveEvent(Inside(button, 150)));
        Assert.Equal(CursorStyle.Text, host.Cursor);
        window.Dispatch(new MouseUpEvent(Inside(button, 150), MouseButton.Left));
        Assert.Equal(CursorStyle.Pointer, host.Cursor);

        window.Dispatch(new PointerLeaveEvent());
        Assert.Equal(CursorStyle.Arrow, host.Cursor);
        window.Dispatch(new MouseMoveEvent(Inside(button, 150)));
        Assert.Equal(CursorStyle.Pointer, host.Cursor);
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
        Assert.False(host.TextInput);   // nothing focused takes text: keys arrive as keys alone

        window.Dispatch(new MouseDownEvent(Inside(field), MouseButton.Left));
        window.Dispatch(new MouseUpEvent(Inside(field), MouseButton.Left));
        Assert.True(host.TextInput);
        // The input method's window is placed by the field.
        Assert.Equal(field.WindowPosition.X, host.TextArea.X);
        Assert.Equal(field.WindowPosition.Y, host.TextArea.Y);
        Assert.Equal(300, host.TextArea.Width);

        window.Dispatch(new KeyDownEvent(Key.Tab));
        Assert.Equal(button, window.Focused);
        Assert.False(host.TextInput);
        window.Dispose();

        // A field focused while the tree is built gets text input once the first frame has laid it out.
        var host2 = new RecordingHost(Text);
        Node early = default;
        var window2 = SignalWindow.Mount(host2, () => Div().SizeFull().P(40).Child(early = TextField("x").W(250)));
        early.Focus();
        window2.Draw();
        Assert.True(host2.TextInput);
        Assert.Equal(new Bounds(early.WindowPosition.X, early.WindowPosition.Y, 250, host2.TextArea.Height), host2.TextArea);
        Assert.True(host2.TextArea.Height > 0);
        window2.Dispose();

        // With nothing focused, a text handler on the root takes what is typed, so text input stays on.
        var host3 = new RecordingHost(Text);
        var typed = new StringBuilder();
        var window3 = SignalWindow.Mount(host3, () => Div().SizeFull().OnTextInput(t => { typed.Append(t.Text.ToString()); return true; }));
        window3.Draw();
        Assert.True(host3.TextInput);
        Assert.True(window3.Dispatch(new TextInputEvent(new Rune('q'))));
        Assert.Equal("q", typed.ToString());
        window3.Dispose();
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
        Assert.Equal([true], log);
        Assert.True(window.Dispatch(new PointerLeaveEvent()));
        Assert.Equal([true, false], log);
        Assert.False(window.Dispatch(new PointerLeaveEvent()));   // nothing was hovered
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
        Assert.NotEqual(during.Anchor, during.Caret);

        Assert.False(window.Dispatch(new WindowFocusEvent(false)));
        Assert.False(window.IsWindowFocused);
        window.Dispatch(new MouseMoveEvent(Inside(field, 280)));
        Assert.Equal(during, field.Selection);   // no longer dragging
        window.Dispatch(new WindowFocusEvent(true));
        Assert.True(window.IsWindowFocused);
        window.Dispose();
    }
}
