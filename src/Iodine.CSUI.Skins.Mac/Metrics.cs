namespace Iodine.CSUI.Skins.Mac;

internal readonly record struct Metrics(
    float Height,
    float FontSize,
    float Radius,
    float PaddingX,
    float Box,
    float Dot,
    float TrackWidth,
    float TrackHeight,
    float KnobWidth,
    float KnobHeight)
{
    static readonly Metrics MiniSize = new(16, 9, 4, 8, 12, 4, 34, 16, 20, 12);
    static readonly Metrics SmallSize = new(20, 11, 5, 10, 14, 4.5f, 44, 20, 26, 16);
    static readonly Metrics RegularSize = new(24, 13, 6, 12, 16, 5, 54, 24, 32, 20);
    static readonly Metrics LargeSize = new(28, 13, 14, 14, 16, 5, 54, 24, 32, 20);

    public static Metrics Of(MacControlSize size) => size switch
    {
        MacControlSize.Mini => MiniSize,
        MacControlSize.Small => SmallSize,
        MacControlSize.Large => LargeSize,
        _ => RegularSize,
    };

    public float Inset => (TrackHeight - KnobHeight) / 2;

    public float Travel => TrackWidth - KnobWidth - 2 * Inset;
}
