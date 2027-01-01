using AwesomeAssertions;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class PictureTests(GpuFixture gpu) : IClassFixture<GpuFixture>, IDisposable
{
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("iodine-pictures-");

    public void Dispose() => _folder.Delete(recursive: true);

    static readonly Rgba White = Rgba.Hex(0xFFFFFF), Black = Rgba.Hex(0x000000);
    static readonly Size Small = new(240, 120);

    void Show(Func<Node> app, Action<TestWindow> test, float scale = 2)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(app, Small, scale);
            test(w);
        });
    }

    static Node Page() => Div().SizeFull().Bg(White).TextColor(Black).P(10);

    [Fact]
    public void A_picture_is_the_window_as_it_is_now()
    {
        Rgba red = Rgba.Hex(0xFF0000), blue = Rgba.Hex(0x0000FF);
        var on = new Signal<bool>[1];
        Show(() =>
        {
            on[0] = Signal(false);
            return Page().Child(Div().W(50).H(50).Bg(() => on[0].Value ? blue : red));
        }, w =>
        {
            var before = w.Picture();
            (before.Width, before.Height, before.Scale).Should().Be((480, 240, 2f));
            before.ColorAt(new Point(20, 20)).Should().Be(red);
            before.ColorAt(new Point(100, 100)).Should().Be(White);

            on[0].Value = true;
            var after = w.Picture();
            after.ColorAt(new Point(20, 20)).Should().Be(blue);
            after.DifferenceFrom(before).Should().Be(new PictureDifference(100 * 100, 255, new Bounds(10, 10, 50, 50)));
        });
    }

    [Fact]
    public void A_picture_is_what_a_headless_host_draws()
    {
        static Node App() => Page().Children(Text("Pictures of text"), Div().W(60).H(30).Rounded(8).Bg(Rgba.Hex(0x336699)).Opacity(0.5f));
        Show(App, w =>
        {
            using var text = TextSystem.CreateDefault();
            using var host = new HeadlessHost(gpu.Gpu!, text, Small, 2);
            using var window = SignalWindow.Mount(host, App);
            window.Draw();
            w.Picture().Pixels.ToArray().Should().Equal(host.ReadPixels());
        });
    }

    [Fact]
    public void A_picture_is_compared_with_the_one_kept()
    {
        string path = Path.Combine(_folder.FullName, "page.png"), now = Path.Combine(_folder.FullName, "page.new.png"), where = Path.Combine(_folder.FullName, "page.difference.png");
        var shade = new Signal<Rgba>[1];
        Show(() =>
        {
            shade[0] = Signal(Rgba.Hex(0x808080));
            return Page().Children(Text("Kept"), Div().Absolute().Left(100).Top(40).W(20).H(10).Bg(() => shade[0].Value));
        }, w =>
        {
            FluentActions.Invoking(() => w.Picture().ShouldMatch(path)).Should().Throw<InvalidOperationException>().WithMessage("*no picture at*page.new.png*");
            File.Exists(path).Should().BeFalse();
            File.Move(now, path);
            w.Picture().ShouldMatch(path, tolerance: 0);

            shade[0].Value = Rgba.Hex(0x838383);
            w.Picture().ShouldMatch(path);

            shade[0].Value = Rgba.Hex(0x909090);
            FluentActions.Invoking(() => w.Picture().ShouldMatch(path)).Should().Throw<InvalidOperationException>().WithMessage("*in 800 of 115,200 pixels, by up to 16 of 255*");
            w.Picture().ShouldMatch(path, allowed: 800);
            w.Picture().ShouldMatch(path, tolerance: 16);
            Picture.Load(now, 2).DifferenceFrom(w.Picture()).Pixels.Should().Be(0);
            var marked = Picture.Load(where, 2);
            marked.ColorAt(new Point(110, 45)).Should().Be(Rgba.Hex(0xFF0000));
            marked.ColorAt(new Point(200, 100)).G.Should().BeGreaterThan(0.7f);

            Environment.SetEnvironmentVariable(Picture.UpdateVariable, "1");
            try { w.Picture().ShouldMatch(path); }
            finally { Environment.SetEnvironmentVariable(Picture.UpdateVariable, null); }
            w.Picture().ShouldMatch(path, tolerance: 0);
        });

        Show(Page, w => FluentActions.Invoking(() => w.Picture().ShouldMatch(path)).Should().Throw<InvalidOperationException>().WithMessage("*480 × 240*240 × 120*"), scale: 1);
    }

    [Theory]
    [InlineData(0x767676, 0xFFFFFF, 4.54)]
    [InlineData(0x777777, 0xFFFFFF, 4.48)]
    [InlineData(0x000000, 0xFFFFFF, 21)]
    [InlineData(0x3366CC, 0x3366CC, 1)]
    [InlineData(0xFF0000, 0x00FF00, 2.91)]
    public void Contrast_is_by_the_colors_whatever_the_size_of_the_letters(int ink, int ground, double ratio)
    {
        TextContrast.Between(Rgba.Hex((uint)ink), Rgba.Hex((uint)ground)).Should().BeApproximately(ratio, 0.01);
        foreach (float scale in new[] { 1f, 1.25f, 2f })
        {
            Show(() => Page().Bg(Rgba.Hex((uint)ground)).TextColor(Rgba.Hex((uint)ink)).Children(Text("The quick brown fox").TextSize(11), Text("Large").TextSize(40)), w =>
            {
                var found = w.TextContrasts();
                found.Select(t => t.Node.Name).Should().Equal("The quick brown fox", "Large");
                found.Should().OnlyContain(t => Math.Abs(t.Ratio - ratio) < 0.03);
            }, scale);
        }
    }

    [Fact]
    public void Contrast_is_with_what_shows_behind_the_text()
    {
        static Node Over(Node around, string text) => around.W(200).H(20).FlexNone().Child(Text(text));
        Rgba grey = Rgba.Hex(0x808080);
        Show(() => Page().P(0).Children(
            Over(Div().Bg(() => Rgba.Hex(0x222222)).TextColor(White), "bound"),
            Over(Div().TextColor(Black.WithAlpha(0.5f)), "see-through"),
            Over(Div().Opacity(0.5f), "faded"),
            Over(Div().Bg(Gradient.Linear(90, White, Black)).TextColor(grey), "over a gradient from white to black"),
            Over(Div().Transform(Transform.Scale(0.8f)).Bg(Black).TextColor(grey), "scaled")), w =>
        {
            var found = w.TextContrasts().ToDictionary(t => t.Node.Name, t => t.Ratio);
            found["bound"].Should().BeApproximately(TextContrast.Between(White, Rgba.Hex(0x222222)), 0.05);
            found["see-through"].Should().BeApproximately(TextContrast.Between(grey, White), 0.1);
            found["faded"].Should().BeApproximately(TextContrast.Between(grey, White), 0.1);
            found["over a gradient from white to black"].Should().BeLessThan(1.3, "the text crosses the grey in the middle");
            found["scaled"].Should().BeApproximately(TextContrast.Between(grey, Black), 0.1);
        });
    }

    [Fact]
    public void Contrast_over_a_video_is_that_of_one_of_its_frames()
    {
        var video = new ImageStream(8, 8);
        byte[] Grey(byte level) => [.. Enumerable.Range(0, 8 * 8 * 4).Select(i => i % 4 == 3 ? (byte)255 : level)];
        byte[] dark = Grey(0), light = Grey(0x70);
        using var over = new CancellationTokenSource();
        var camera = new Thread(() =>
        {
            while (!over.IsCancellationRequested)
            {
                video.Write(dark);
                Thread.Sleep(1);
                video.Write(light);
                Thread.Sleep(1);
            }
        });
        video.Write(dark);
        camera.Start();
        try
        {
            Show(() => Page().P(0).Child(Div().Relative().W(200).H(40).Children(
                Image(video).Fit(ImageFit.Fill).SizeFull(),
                Div().Absolute().Left(0).Top(0).W(200).H(40).Child(Text("Somebody's name").TextColor(White)))), w =>
            {
                for (int i = 0; i < 20; i++)
                {
                    w.Advance(TimeSpan.FromMilliseconds(16)).CheckContrast();
                }
            });
        }
        finally
        {
            over.Cancel();
            camera.Join();
        }

        video.FramesShown.Should().BeGreaterThan(1);
    }

    [Fact]
    public void Text_that_does_not_show_has_no_contrast_to_check_and_text_the_color_of_its_background_fails()
    {
        Show(() => Page().P(0).Children(
            Div().H(20).Relative().Children(Text("covered").TextColor(White), Div().Absolute().Left(0).Top(0).W(240).H(20).Bg(Black)),
            Div().H(20).OverflowYScroll().Children(Div().H(40).FlexNone(), Text("scrolled away").TextColor(White)),
            Div().Opacity(0).Child(Text("gone").TextColor(White)),
            Text("there")), w =>
        {
            w.TextContrasts().Select(t => t.Node.Name).Should().Equal("there");
            w.CheckContrast();
        });

        Show(() => Page().Child(Text("white on white").TextColor(White)), w =>
            FluentActions.Invoking(() => w.CheckContrast()).Should().Throw<InvalidOperationException>().WithMessage("*1 nodes*1.00:1, #FFFFFF on #FFFFFF*white on white*"));
    }

    [Fact]
    public void Text_covered_by_a_box_with_text_of_its_own_has_no_contrast_to_check()
    {
        Show(() => Page().P(0).Children(
            Div().H(20).Relative().Children(
                Text("XXXXXXXX covered").TextColor(White),
                Div().Absolute().Left(0).Top(0).W(240).H(20).Bg(White).Child(Text("XXXXXXXX on top").TextColor(Black))),
            Div().H(20).Relative().Children(
                Text("XXXXXXXX under").TextColor(Rgba.Hex(0x767676)),
                Div().Absolute().Left(0).Top(0).FlexRow().H(20).Child(Text("XX").TextColor(Black)))), w =>
        {
            var found = w.TextContrasts();
            found.Select(t => t.Node.Name).Should().Equal("XXXXXXXX on top", "XXXXXXXX under", "XX");
            found.Select(t => Math.Round(t.Ratio, 1)).Should().Equal(21, 4.5, 21);
        });
    }

    [Theory]
    [InlineData(""), InlineData("Arial"), InlineData("Verdana")]
    public void What_is_behind_thin_letters_is_the_color_drawn_there(string font)
    {
        foreach (int fill in new[] { 0xFBD5D9, 0xFBD1CC, 0xD5E4FC, 0x402020 })
        {
            Show(() => (font.Length > 0 ? Page().Font(FontFamily.Named(font)) : Page()).Children(
                [.. new[] { 11, 13, 17, 20 }.Select(size => Div().Bg(Rgba.Hex((uint)fill)).Child(Text($"Delete {size}").TextSize(size).TextColor(Rgba.Hex(0xBA1124))))]), w =>
                w.TextContrasts().Select(static t => t.Background).Should().OnlyContain(b => b == Rgba.Hex((uint)fill), $"it is drawn on {fill:X6}"));
        }
    }

    [Fact]
    public void A_shadow_or_a_dimming_over_text_is_not_held_against_it()
    {
        Show(() => Page().P(0).Relative().Children(
            Text("XXXXXXXX in a shadow").TextColor(Rgba.Hex(0x767676)),
            Text("XXXXXXXX dimmed").TextColor(Rgba.Hex(0x767676)),
            Div().Absolute().Left(0).Top(0).W(240).H(20).Bg(Black.WithAlpha(0.3f)),
            Div().Absolute().Left(0).Top(20).W(240).H(40).Bg(Rgba.Hex(0x0000FF, 0.4f))), w =>
            w.TextContrasts().Select(t => Math.Round(t.Ratio, 1)).Should().Equal(4.5, 4.5));
    }

    static Node Save(bool disabled) =>
        Div().Role(Role.Button).Focusable().Disabled(disabled).SelfStart().Child(Text("Save").TextColor(Rgba.Hex(0xCCCCCC)));

    static Node Over(Node dialog) => Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexCol().ItemsEnd().JustifyEnd().Bg(Black.WithAlpha(0.2f))
        .Modal(static () => ModalMode.BlockPointer | ModalMode.TrapFocus | ModalMode.HideOthers)
        .Child(dialog.Role(Role.Dialog).Label("Sure?").W(120).H(50).Bg(White).TextColor(Black).Child(Text("Really?")));

    public static TheoryData<string> Covers => ["a modal layer", "a modal layer built first", "a dialog", "a page made inert"];

    static Node Covered(string cover, Node page)
    {
        switch (cover)
        {
            case "a modal layer": return Div().SizeFull().Relative().Children(page, Over(Div()));
            case "a modal layer built first": return Div().SizeFull().Relative().Children(Over(Div()).Overlay(), page);
            case "a page made inert": return Div().SizeFull().Child(page.Inert());
            default:
                var dialog = new Headless.CSUI.Dialog(open: true);
                return Div().SizeFull().Children(dialog.Portal(() => dialog.Viewport(Div().FlexCol().ItemsEnd().JustifyEnd()).Child(
                    dialog.Popup(Div().W(120).H(50).Bg(White).TextColor(Black).Label("Sure?")).Child(Text("Really?")))), page);
        }
    }

    [Theory]
    [MemberData(nameof(Covers))]
    public void A_disabled_control_behind_a_dialog_is_let_off_too(string cover)
    {
        Show(() => Covered(cover, Page().Children(Save(disabled: true), Text("Plain"))), w =>
        {
            w.Advance(TimeSpan.FromSeconds(1)).CheckContrast();
            w.TextContrasts().Should().Contain(static t => t.Node.Name == "Save" && t.Ratio < 2).And.Contain(static t => t.Node.Name == "Plain");
        });
    }

    [Theory]
    [MemberData(nameof(Covers))]
    public void Faint_text_behind_a_dialog_is_named_by_its_own_control(string cover)
    {
        Show(() => Covered(cover, Page().Child(Save(disabled: false))), w =>
        {
            w.Advance(TimeSpan.FromSeconds(1));
            FluentActions.Invoking(() => w.CheckContrast()).Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("1 nodes").And.Contain("button \"Save\"");
        });
    }

    [Fact]
    public void Faint_text_over_a_disabled_control_isnt_let_off_for_it()
    {
        Show(() => Div().SizeFull().Relative().Children(
            Over(Div().TextColor(Rgba.Hex(0xCCCCCC))).Overlay(),
            Page().P(0).Child(Div().Role(Role.Button).Label("Under").Disabled(true).SizeFull())), w =>
        {
            w.TextContrasts().Select(static t => t.Node.Name).Should().Equal("Really?");
            FluentActions.Invoking(() => w.CheckContrast()).Should().NotThrow("the text is black");
        });
        Show(() => Div().SizeFull().Relative().Children(
            Div().Absolute().Left(0).Top(0).Overlay().Child(Text("Faint").TextColor(Rgba.Hex(0xCCCCCC))),
            Page().P(0).Child(Div().Role(Role.Button).Label("Under").Disabled(true).SizeFull())), w =>
            FluentActions.Invoking(() => w.CheckContrast()).Should().Throw<InvalidOperationException>().WithMessage("*Faint*"));
    }

    [Fact]
    public void Text_that_reaches_out_of_its_control_is_still_the_controls()
    {
        Show(() => Page().P(0).Children(
            Div().Role(Role.Button).Label("Narrow").Disabled(true).W(20).H(20).Child(Text("A long title").NoWrap().FlexNone().TextColor(Rgba.Hex(0xCCCCCC))),
            Text("Beside")), w =>
        {
            w.TextContrasts().Select(static t => t.Node.Name).Should().Equal("Narrow", "Beside");
            w.CheckContrast();
        });
    }

    [Fact]
    public void A_disabled_control_is_let_off_and_measuring_changes_nothing()
    {
        Show(() => Page().Children(
            Div().Role(Role.Button).Focusable().Disabled(true).Child(Text("Save").TextColor(Rgba.Hex(0xCCCCCC))),
            TextField("", "Placeholder").W(200)), w =>
        {
            var before = w.Picture();
            w.TextContrasts().Should().HaveCount(2).And.Contain(t => t.Ratio < 2);
            w.CheckContrast();
            w.Picture().DifferenceFrom(before).Pixels.Should().Be(0);
        });
    }
}
