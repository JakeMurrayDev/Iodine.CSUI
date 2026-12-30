namespace Iodine.CSUI.Skins.iOS;

/// <summary>The size of a control: UIKit's paddings around its text, whose size they leave to the text style.</summary>
internal readonly record struct Metrics(IosTextStyle Text, float PaddingX, float PaddingY)
{
    /// <summary>The least a finger needs in each direction. What is drawn smaller takes the touches around it.</summary>
    public const float Touch = 44;

    /// <summary>The gap between a button's icon, or what turns while it is busy, and its title.</summary>
    public const float IconGap = 8;

    static readonly Metrics SmallSize = new(IosTextStyle.Subheadline, 10, 5);
    static readonly Metrics MediumSize = new(IosTextStyle.Body, 12, 7);
    static readonly Metrics LargeSize = new(IosTextStyle.Body, 20, 15);

    public static Metrics Of(IosControlSize size) => size switch
    {
        IosControlSize.Small => SmallSize,
        IosControlSize.Large => LargeSize,
        _ => MediumSize,
    };
}
