using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.CSUI.Typography;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Tests that register fonts run alone: a registered font is the whole process's, and every open window opens it at its
/// next frame, which a test counting another window's bytes beside it would count.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RegisteredFonts
{
    public const string Name = "Registered fonts";
}

[Collection(RegisteredFonts.Name)]
public sealed class FontRegistryTests
{
    [Fact]
    public void A_font_file_registered_by_path_is_found_by_its_familys_name_in_every_text_system()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"iodine-registered-{Environment.ProcessId}.ttf");
        File.WriteAllBytes(path, TestColorFont.Bytes("Iodine Registered File", ''));
        var families = Fonts.Register(path);
        families.Should().Equal(FontFamily.Named("Iodine Registered File"));
        TestWindow.Run(() =>
        {
            var text = TextSystem.CreateDefault();
            text.Fonts.FaceFor(FontFamily.Named("iodine registered file"), FontWeight.Normal, false).Path.Should().Be(path);
            text.Fonts.FaceFor(FontFamily.Named("Iodine Registered File"), FontWeight.Bold, true).Path.Should().Be(path);
            text.Dispose();
        });
    }

    [Fact]
    public void A_font_registered_from_memory_is_tried_in_fallback_before_the_systems_fonts()
    {
        Fonts.Register(TestColorFont.Bytes("Iodine Registered Memory", ''));
        TestWindow.Run(() =>
        {
            var text = TextSystem.CreateDefault();
            var primary = text.Fonts.FaceFor(FontFamily.SystemUI, FontWeight.Normal, false);
            if (primary.Covers(0xE200))
            {
                throw Xunit.Sdk.SkipException.ForSkip("the system font has U+E200");
            }

            text.Shaper.Shape("ab", TextFont.Default, 16);
            var glyphs = text.Shaper.Glyphs.AsSpan(0, text.Shaper.GlyphCount);
            text.Fonts.Slots[glyphs[1].Font].Face.Path.Should().StartWith("memory:");
            text.Fonts.Slots[glyphs[1].Font].Face.IsColor.Should().BeTrue();
            text.Fonts.Slots[glyphs[0].Font].Face.Should().BeSameAs(primary);
            text.Dispose();
        });
    }

    [Fact]
    public void A_text_node_in_a_registered_family_draws_its_glyphs_from_it()
    {
        var family = Fonts.Register(TestColorFont.Bytes("Iodine Registered Node", ''))[0];
        TestWindow.Run(() =>
        {
            Node label = default;
            using var w = new TestWindow(() => Div().SizeFull().P(10).Child(label = Text("").Font(family).TextSize(32)));
            var run = label.Store.Runs[label.Store.Tree.Payload(label.Id)];
            var glyphs = label.Store.Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
            glyphs.Length.Should().Be(2);
            foreach (var g in glyphs)
            {
                w.Window.Host.Text.Fonts.Slots[g.Font].Face.Path.Should().StartWith("memory:");
            }
        });
    }

    [Fact]
    public void A_line_holding_glyphs_from_a_colour_font_that_stands_far_off_keeps_its_height()
    {
        Fonts.Register(TestColorFont.Bytes("Iodine Registered Tall Color", '\uE500', ascender: 1600));
        TestWindow.Run(() =>
        {
            Node plain = default, emoji = default;
            using var w = new TestWindow(() => Div().SizeFull().P(10).FlexCol().ItemsStart().Children(
                plain = Text("Line"),
                emoji = Text("Line \uE500")));
            var store = plain.Store;
            float lh = store.Runs[store.Tree.Payload(plain.Id)].LineHeight;
            var run = store.Runs[store.Tree.Payload(emoji.Id)];
            w.Window.Host.Text.Fonts.Slots[store.Glyphs.Items[run.GlyphOffset + run.GlyphCount - 1].Font].Face.IsColor.Should().BeTrue();
            run.Tall.Should().BeFalse();
            store.Tree.Box(emoji.Id).Height.Should().Be(lh);
        });
    }

    [Fact]
    public void A_line_holding_glyphs_from_a_taller_fallback_font_grows_and_the_lines_below_move_down()
    {
        Fonts.Register(TestColorFont.Bytes("Iodine Registered Tall", '\uE400', ascender: 1600, color: false));
        TestWindow.Run(() =>
        {
            Node plain = default, tall = default, para = default;
            using var w = new TestWindow(() => Div().SizeFull().P(10).FlexCol().ItemsStart().Children(
                plain = Text("Line"),
                tall = Text("Line \uE400"),
                para = Text("One two three four five six seven \uE400 eight nine ten eleven twelve thirteen fourteen").W(120).Selectable()));
            var store = plain.Store;
            float lh = store.Runs[store.Tree.Payload(plain.Id)].LineHeight;
            store.Tree.Box(plain.Id).Height.Should().Be(lh);
            var tallRun = store.Runs[store.Tree.Payload(tall.Id)];
            tallRun.Tall.Should().BeTrue();
            float grown = store.Tree.Box(tall.Id).Height;
            grown.Should().BeGreaterThan(lh + 4);

            ref var run = ref store.Runs[store.Tree.Payload(para.Id)];
            TextLine single = default;
            var view = store.Paragraph(ref run, ref single);
            view.Lines.Length.Should().BeGreaterThan(2);
            int with = -1;
            for (int i = 0; i < view.Lines.Length; i++)
            {
                if (view.Text[view.Lines[i].TextStart..view.Lines[i].TextEnd].Contains('\uE400'))
                {
                    with = i;
                }
            }

            with.Should().BeGreaterThan(0).And.BeLessThan(view.Lines.Length - 1);
            for (int i = 0; i < view.Lines.Length; i++)
            {
                view.LineHeightOf(i, lh).Should().Be(i == with ? grown : lh);
            }

            view.LineTop(with + 1, lh).Should().Be(view.LineTop(with, lh) + grown);
            store.Tree.Box(para.Id).Height.Should().Be(view.Height(lh));

            var origin = para.WindowPosition;
            w.DoubleClick(new Point(origin.X + 2, origin.Y + view.LineTop(with + 1, lh) + 2));
            para.Selection.Anchor.Should().Be(view.Lines[with + 1].TextStart);
        });
    }

    [Fact]
    public void What_is_not_a_font_is_refused()
    {
        FluentActions.Invoking(() => Fonts.Register(new byte[64])).Should().Throw<ArgumentException>().WithMessage("Iodine: *");
        FluentActions.Invoking(() => Fonts.Register(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-font.ttf"))).Should().Throw<FileNotFoundException>().WithMessage("Iodine: *");
    }
}
