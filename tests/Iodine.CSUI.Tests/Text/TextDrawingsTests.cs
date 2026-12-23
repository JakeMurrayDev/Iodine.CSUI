using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Images, SVG drawings and canvases inside text: where they sit in a line, and what they are where words are wanted.</summary>
public sealed class TextDrawingsTests
{
    static readonly Rgba Red = Rgba.Hex(0xFF0000), Blue = Rgba.Hex(0x0000FF);

    static ImageData Picture(int width, int height) => ImageData.FromRgba(width, height, new byte[width * height * 4], premultiplied: true);

    static void Show(Func<Node> content, Action<TestWindow> test, float width = 400) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(content()), new Size(width, 300), 1);
        w.Draw();
        test(w);
    });

    static void ShouldBe(Node drawing, float width, float height)
    {
        drawing.Layout.Width.Should().BeApproximately(width, 0.001f);
        drawing.Layout.Height.Should().BeApproximately(height, 0.001f);
    }

    static float Middle(Node node) => node.WindowPosition.Y + (node.Layout.Height / 2);

    [Fact]
    public void A_drawing_takes_its_room_between_the_words_around_it()
    {
        Node before = default, after = default, whole = default, wave = default;
        Show(() => Div().FlexCol().ItemsStart().Children(
            before = Text("Good morning "),
            after = Text(" all"),
            whole = Text("Good morning ", wave = Image(Picture(8, 8)).Size(20), " all")), _ =>
        {
            wave.Layout.Width.Should().Be(20);
            wave.Layout.Height.Should().Be(20);
            wave.Layout.X.Should().BeApproximately(before.Layout.Width, 0.05f);
            whole.Layout.Width.Should().BeApproximately(before.Layout.Width + 20 + after.Layout.Width, 0.05f);
        });
    }

    [Fact]
    public void A_drawing_is_level_with_the_letters_and_its_line_grows_only_for_a_taller_one()
    {
        Node plain = default, small = default, tall = default, icon = default, picture = default;
        Show(() => Div().FlexCol().ItemsStart().Children(
            plain = Text("words"),
            small = Text("words ", icon = Image(Picture(8, 8)).Size(12)),
            tall = Text("words ", picture = Image(Picture(8, 8)).Size(60))), _ =>
        {
            small.Layout.Height.Should().Be(plain.Layout.Height);
            Middle(icon).Should().BeApproximately(Middle(small), 2);
            tall.Layout.Height.Should().BeInRange(60, 64);
            picture.Layout.Y.Should().BeInRange(0, 4);
        });
    }

    [Fact]
    public void Drawings_wrap_with_the_words()
    {
        Node text = default;
        var icons = new Node[12];
        Show(() =>
        {
            var parts = new TextPart[24];
            for (int i = 0; i < 12; i++)
            {
                parts[2 * i] = "sail ";
                parts[(2 * i) + 1] = icons[i] = Image(Picture(8, 8)).Size(20);
            }

            return text = Text(parts).W(150);
        }, _ =>
        {
            icons.Select(i => i.Layout.Y).Distinct().Count().Should().BeGreaterThan(2);
            icons.Should().OnlyContain(i => i.Layout.X >= 0 && i.Layout.X + 20 <= 150.5f);
            text.Layout.Height.Should().BeGreaterThanOrEqualTo(icons[^1].Layout.Y + 20);
        });
    }

    [Fact]
    public void A_drawing_keeps_its_natural_size_and_its_shape_when_one_side_is_given()
    {
        Node natural = default, wide = default, high = default;
        Show(() => Text("a", natural = Image(Picture(30, 10)), "b", wide = Image(Picture(30, 10)).W(60), "c", high = Image(Picture(30, 10)).H(20).Mx(5)), _ =>
        {
            ShouldBe(natural, 30, 10);
            ShouldBe(wide, 60, 20);
            ShouldBe(high, 60, 20);
        });
    }

    [Fact]
    public void An_image_that_arrives_makes_its_room()
    {
        Node text = default, late = default;
        var image = new Signal<ImageData?>(null);
        Show(() => text = Text("a ", late = Image(() => image.Value), " b"), w =>
        {
            float empty = text.Layout.Width;
            image.Value = Picture(40, 20);
            w.Draw();
            late.Layout.Width.Should().Be(40);
            text.Layout.Width.Should().BeApproximately(empty + 40, 0.05f);
        });
    }

    [Fact]
    public void Words_that_change_move_the_drawing_after_them()
    {
        Node icon = default;
        var name = new Signal<string>("Al");
        Show(() => Text("Hello ", Text(() => name.Value), " ", icon = Image(Picture(8, 8)).Size(16), " and welcome\naboard"), w =>
        {
            float at = icon.Layout.X;
            name.Value = "Alexandrina";
            w.Draw();
            icon.Layout.X.Should().BeGreaterThan(at + 30);
            name.Value = "Al";
            w.Draw();
            icon.Layout.X.Should().BeApproximately(at, 0.01f);
        });
    }

    [Fact]
    public void A_drawing_that_starts_a_paragraph_leaves_the_words_after_it_as_they_are()
    {
        Node plain = default, led = default;
        Show(() => Div().FlexCol().ItemsStart().Children(
            plain = Text("مرحبا"),
            led = Text("one\n", Image(Picture(8, 8)).Size(10), "مرحبا")), _ =>
            led.Store.WrappedLines(led, 400, out float _)[1].Width.Should().BeApproximately(plain.Layout.Width + 10, 0.05f));
    }

    [Fact]
    public void A_drawing_in_a_link_is_in_the_links_place_and_gives_it_the_pointer()
    {
        Node link = default, icon = default;
        int followed = 0;
        Show(() => Text("Read ", link = Text("the chart ", icon = Image(Picture(8, 8)).Size(18)).Role(Role.Link).OnClick(_ => followed++), " first"), w =>
        {
            (icon.WindowPosition.X + 18).Should().BeApproximately(link.WindowPosition.X + link.Layout.Width, 0.05f);
            w.Click(icon);
            followed.Should().Be(1);
        });
    }

    [Fact]
    public void A_drawing_takes_the_pointer_for_itself()
    {
        Node icon = default;
        int pressed = 0;
        Show(() => Text("Press ", icon = Image(Picture(8, 8)).Size(18).OnClick(_ => pressed++).Label("the bell"), " to ring"), w =>
        {
            w.Click(icon);
            pressed.Should().Be(1);
            w.Get(Role.Image, "the bell");
        });
    }

    [Fact]
    public void Text_cut_short_draws_no_drawing_past_the_dots()
    {
        Node shown = default, hidden = default;
        Show(() => Text(shown = Image(Picture(8, 8)).Size(18), " a long road to the old harbour wall ", hidden = Image(Picture(8, 8)).Size(18)).W(120).Truncate(), w =>
        {
            shown.Layout.Width.Should().Be(18);
            hidden.Layout.Width.Should().Be(0);
            w.Window.Scene.ImageCount.Should().Be(1);
        });
    }

    [Fact]
    public void Each_drawing_draws_once_where_layout_put_it()
    {
        Node a = default, b = default;
        Show(() => Div().P(10).Child(Text("x ", a = Image(Picture(8, 8)).Size(16), " y ", Text("z ", b = Image(Picture(8, 8)).Size(16)))), w =>
        {
            var scene = w.Window.Scene;
            var drawn = Enumerable.Range(0, scene.ImageCount).Select(i => scene.SortedImages[i].Bounds.X).Order().ToArray();
            drawn.Should().HaveCount(2);
            drawn[0].Should().BeApproximately(a.WindowPosition.X, 0.51f);
            drawn[1].Should().BeApproximately(b.WindowPosition.X, 0.51f);
        });
    }

    [Fact]
    public void An_icon_takes_the_colour_of_the_words_and_a_box_its_own_background()
    {
        Show(() => Text("Wind ", Canvas(c => c.FillRect(new Bounds(0, 0, 10, 10), Blue)).Size(10).Bg(Red)).TextColor(Blue), w =>
        {
            var scene = w.Window.Scene;
            Enumerable.Range(0, scene.QuadCount).Select(i => scene.SortedQuads[i].Background).Should().Contain([Red, Blue]);
        });
    }

    [Fact]
    public void Text_is_read_and_copied_with_what_its_drawings_are_called()
    {
        Node text = default;
        Show(() => text = Text("Well done ", Image(Picture(8, 8)).Size(16).Label(":anchor:"), " crew", Image(Picture(8, 8)).Size(16)).Selectable(), w =>
        {
            w.GetByText("Well done :anchor: crew");
            w.Click(text).Key("secondary-a").Key("secondary-c");
            w.Window.Clipboard.GetText().Should().Be("Well done :anchor: crew");
        });
    }

    [Fact]
    public void Other_nodes_dont_go_in_text()
    {
        Show(() => Div(), _ => FluentActions.Invoking(() => Text("a", Div())).Should().Throw<InvalidOperationException>().WithMessage("*images, SVG drawings and canvases*"));
    }
}
