using Iodine.CSUI;
using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>An app that shows a window's frames itself, as a game engine does, is told what the window would ask of the OS.</summary>
public class EmbeddedHostTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    [Fact]
    public void The_host_says_the_pointers_shape_and_where_text_is_typed_as_they_change()
    {
        using var host = new HeadlessHost(gpu.Gpu ?? throw gpu.Missing(), TextSystem.CreateDefault(), new Size(400, 200), 2f);
        var shapes = new List<CursorStyle>();
        var areas = new List<TextInputArea?>();
        host.CursorChanged += shapes.Add;
        host.TextInputChanged += areas.Add;
        Node field = default, secret = default;
        var window = SignalWindow.Mount(host, () => Div().SizeFull().FlexCol().P(20).Gap(10).Children(
            field = TextField("abc").W(200).H(30),
            secret = SecureField("xy").W(200).H(30),
            Div().W(200).H(30).Cursor(CursorStyle.Pointer)));
        Draw();
        host.Cursor.Should().Be(CursorStyle.Arrow);
        host.TextInput.Should().BeNull();
        shapes.Should().BeEmpty();
        areas.Should().BeEmpty("nothing has focus, which is how the host began");

        window.Dispatch(new MouseMoveEvent(new Point(40, 115)));
        Draw();
        window.Dispatch(new MouseMoveEvent(new Point(390, 190)));
        Draw();
        shapes.Should().Equal(CursorStyle.Pointer, CursorStyle.Arrow);

        field.Focus();
        Draw();
        var at = host.TextInput.Should().BeOfType<TextInputArea>().Subject;
        at.Kind.Should().Be(TextInputKind.Text);
        at.Line.X.Should().Be(20);
        at.Line.Width.Should().Be(200);
        at.Line.Y.Should().BeInRange(20, 50);
        at.CaretX.Should().BePositive("the caret is after the text");
        areas.Should().HaveElementAt(areas.Count - 1, at);

        int told = areas.Count;
        Draw();
        areas.Should().HaveCount(told, "nothing moved");
        window.Dispatch(new KeyDownEvent(Key.Left, Modifiers.None));
        Draw();
        areas.Should().HaveCount(told + 1);
        host.TextInput!.Value.CaretX.Should().BeLessThan(at.CaretX);

        secret.Focus();
        Draw();
        host.TextInput!.Value.Kind.Should().Be(TextInputKind.Password);
        host.TextInput!.Value.Line.Y.Should().BeGreaterThan(at.Line.Y);

        window.ClearFocus();
        Draw();
        host.TextInput.Should().BeNull();
        areas[^1].Should().BeNull();
        window.Dispose();

        void Draw()
        {
            for (int i = 0; i < 3 && window.IsDirty; i++)
            {
                window.Draw();
            }
        }
    }
}
