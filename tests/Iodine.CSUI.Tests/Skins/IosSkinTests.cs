using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The iPhone skin's controls, driven as a person would: each is the headless control underneath, so these check what the
/// skin adds (names, roles, sizes measured from UIKit, what a finger reaches) and that the look it binds costs nothing per
/// interaction.
/// </summary>
public class IosSkinTests
{
    static TestWindow Window(Func<Node> build) => new(() => Ios.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(20).P(20).Child(build())));

    [Theory]
    [InlineData(IosControlSize.Small, 28, 35.33)]
    [InlineData(IosControlSize.Medium, 34.33, 41.67)]
    [InlineData(IosControlSize.Large, 50.33, 57.67)]
    public void A_button_is_as_high_as_UIKits_at_the_usual_text_size_and_the_largest_ordinary_one(IosControlSize size, double usual, double large) => TestWindow.Run(() =>
    {
        using var w = Window(() => Ios.Button("Save", IosButtonStyle.Filled, size: size));
        w.Get(Role.Button, "Save").Bounds.Height.Should().BeApproximately((float)usual, 0.01f);
        Preferences.TextScale = 23 / 17f;
        w.Draw();
        w.Get(Role.Button, "Save").Bounds.Height.Should().BeApproximately((float)large, 0.01f);
    });

    [Theory]
    [InlineData(IosTextStyle.LargeTitle, 34, 40, 60)]
    [InlineData(IosTextStyle.Headline, 17, 23, 53)]
    [InlineData(IosTextStyle.Body, 17, 23, 53)]
    [InlineData(IosTextStyle.Caption2, 11, 17, 40)]
    public void A_text_style_grows_in_its_own_steps(IosTextStyle style, float usual, float large, float largest) => TestWindow.Run(() =>
    {
        using var w = Window(() => Ios.Label("Text", style).Role(Role.Label));
        foreach (var (body, size) in new[] { (17, usual), (23, large), (53, largest) })
        {
            Preferences.TextScale = body / 17f;
            w.Draw();
            w.Get(Role.Label, "Text").Node.Style.FontSize!.Value.Should().BeApproximately(size, 0.01f);
        }
    });

    [Fact]
    public void Every_size_of_button_takes_a_finger_within_44_points() => TestWindow.Run(() =>
    {
        foreach (var size in Enum.GetValues<IosControlSize>())
        {
            int presses = 0;
            using var w = Window(() => Ios.Button("Save", size: size).OnClick(_ => presses++));
            var box = w.Get(Role.Button, "Save").Bounds;
            float reach = MathF.Max(0, 44 - box.Height) / 2 - 0.5f;
            w.TouchDown(1, new Point(box.X + box.Width / 2, box.Y - reach)).TouchUp(1);
            w.TouchDown(1, new Point(box.X + box.Width / 2, box.Bottom + reach)).TouchUp(1);
            presses.Should().Be(2, size.ToString());
        }
    });

    [Fact]
    public void A_pressed_button_takes_UIKits_shades_and_a_disabled_one_does_nothing() => TestWindow.Run(() =>
    {
        Ios.UseThemes();
        Themes.Mode = ThemeMode.Light;
        int offs = 0;
        using var w = Window(() => Div().FlexCol().Gap(20).Children(
            Ios.Button("Save", IosButtonStyle.Filled), Ios.Button("Off", IosButtonStyle.Filled, disabled: static () => true).OnClick(_ => offs++)));
        var save = w.Get(Role.Button, "Save");
        save.Node.Style.Background.Should().Be(Rgba.Hex(0x0088FF));
        w.Press(save);
        save.Node.Style.Background.Should().Be(Rgba.Hex(0x0088FF, 0.75f));
        w.Release();
        w.Click(w.Get(Role.Button, "Off"));
        offs.Should().Be(0);
        w.Get(Role.Button, "Off").Has(AccessStates.Disabled).Should().BeTrue();
    });

    [Fact]
    public void Return_presses_the_primary_button_and_Escape_the_one_that_cancels() => TestWindow.Run(() =>
    {
        int saves = 0, cancels = 0;
        using var w = Window(() => Div().FlexRow().Gap(8).Children(
            Ios.Button("Cancel", role: IosButtonRole.Cancel).OnClick(_ => cancels++),
            Ios.Button("Save", IosButtonStyle.Filled, IosButtonRole.Primary).OnClick(_ => saves++)));
        w.Key(Key.Enter);
        w.Key(Key.Escape);
        (saves, cancels).Should().Be((1, 1));
    });
}
