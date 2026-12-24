namespace Iodine.CSUI;

/// <summary>
/// Represents the accent color the user picked with the three lighter and three darker shades Windows makes of it, which
/// its apps draw controls and links in.
/// </summary>
/// <remarks>
/// Windows works the shades out itself, by no rule it publishes, and keeps them. <see cref="Platform.AccentShades"/> gives
/// them.
/// </remarks>
/// <param name="Light3">The lightest shade.</param>
/// <param name="Light2">The second lighter shade, which fills controls in dark mode.</param>
/// <param name="Light1">The shade just lighter than the accent.</param>
/// <param name="Accent">The accent color itself.</param>
/// <param name="Dark1">The shade just darker than the accent, which fills controls in light mode.</param>
/// <param name="Dark2">The second darker shade.</param>
/// <param name="Dark3">The darkest shade.</param>
public readonly record struct AccentShades(Rgba Light3, Rgba Light2, Rgba Light1, Rgba Accent, Rgba Dark1, Rgba Dark2, Rgba Dark3);
