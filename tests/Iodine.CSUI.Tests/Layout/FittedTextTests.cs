using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A box as wide as its text has room for that text, whatever fractions its padding comes to on the way. The room is the
/// box's width less its padding, which floats round to a hair under the text's own width now and then.
/// </summary>
public class FittedTextTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static IEnumerable<float> Paddings => Enumerable.Range(0, 1601).Select(static i => 12 + i / 100f);

    [Theory]
    [InlineData("padding"), InlineData("Réglages 設定"), InlineData("padding\npad")]
    public void Text_gets_no_more_lines_in_a_box_made_to_fit_it(string words) => TestWindow.Run(() =>
    {
        var padding = Signal(12f);
        Node text = default;
        using var w = new TestWindow(() => Div().SizeFull().Flex().ItemsCenter().Children(
            Div().TextSm().P(() => padding.Value).Child(text = Text(words))));
        float height = text.BoundsIn().Size.Height;
        var broken = new List<float>();
        foreach (float p in Paddings)
        {
            padding.Value = p;
            w.Draw();
            if (text.BoundsIn().Size.Height > height + 1)
            {
                broken.Add(p);
            }
        }

        broken.Should().BeEmpty();
    });

    [Fact]
    public void Text_that_fits_ends_in_no_dots()
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            foreach (float p in Paddings.Where(static (_, i) => i % 20 is 10 or 0))
            {
                Picture Shown(bool cut)
                {
                    using var w = new TestWindow(() => Div().SizeFull().Flex().ItemsStart().Children(
                        Div().TextSm().P(p).Child(cut ? Text("padding").Truncate() : Text("padding"))), new Size(160, 90));
                    return w.Picture();
                }

                Shown(cut: true).DifferenceFrom(Shown(cut: false)).Pixels.Should().Be(0, $"nothing is cut off with {p} px of padding");
            }
        });
    }
}
