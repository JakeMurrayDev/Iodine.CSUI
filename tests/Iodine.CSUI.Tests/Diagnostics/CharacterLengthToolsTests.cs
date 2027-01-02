using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A length counted in characters is shown, stepped and written as code by the tools as one, and not as automatic.</summary>
public sealed class CharacterLengthToolsTests
{
    [Fact]
    public void The_style_panel_steps_it_and_writes_it_as_code()
    {
        StyleEdit.Step(StyleField.Width, "80 ch", 1).Should().Be("81 ch");
        StyleEdit.Step(StyleField.Width, "0 ch", -1).Should().Be("0 ch");
        StyleEdit.Code(StyleField.MinWidth, "80 ch").Should().Be(".MinW(Length.Characters(80))");
    }

    [Fact]
    public void The_inspector_names_it() => TestWindow.Run(() =>
    {
        Node box = default;
        using var w = new TestWindow(() => box = Div().W(Length.Characters(80)).H(10));
        SignalWindow.Len(box.Store.Tree.StyleOf(box.Id).Width).Should().Be("80 characters");
    });
}
