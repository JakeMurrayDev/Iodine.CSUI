using System.Numerics;

using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Builds a wheel of titles of which the one in the middle is chosen, as a <c>UIPickerView</c> draws one.</summary>
    /// <remarks>
    /// The value changes as the wheel comes to rest, with a tick for a finger at each row that passes. A value that no row has shows
    /// the first row and stays as it is until a person turns the wheel. For several wheels over one band, such as an hour and a
    /// minute, see <see cref="Wheels"/>.
    /// </remarks>
    /// <typeparam name="T">The type of the value the wheel chooses.</typeparam>
    /// <param name="value">The signal that holds the chosen row's value.</param>
    /// <param name="rows">Each row's value and title, in order.</param>
    /// <param name="label">What the wheel chooses, which names it to assistive technology.</param>
    /// <param name="disabled">A function that says whether the wheel is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The wheel's node, 216 points high. It fills a column as any box does, and is 320 points wide where nothing sizes it and there is room.</returns>
    public static Node Picker<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title)> rows, string label, Func<bool>? disabled = null)
    {
        var values = new T[rows.Length];
        var titles = new string[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            (values[i], titles[i]) = rows[i];
        }

        var row = Signal(Array.IndexOf(values, value.Peek()));
        Effect(() => row.Value = Array.IndexOf(values, value.Value));
        return Wheels(Column(new HL.Wheel(row, () => titles.Length)
        {
            RowText = i => titles[i],
            Disabled = disabled,
            OnChange = (to, ref _) => value.Value = values[to],
        }, label));
    }

    /// <summary>Builds one wheel of a <see cref="Wheels"/>, which shares its width with the others.</summary>
    /// <param name="row">The signal that holds the number of the chosen row, from 0. It changes as the wheel comes to rest.</param>
    /// <param name="count">A function that gives how many rows there are, read as a signal.</param>
    /// <param name="title">A function from a row's number to its title. It is called as a row comes into sight, so give it strings made ahead.</param>
    /// <param name="label">What the wheel chooses, which names it to assistive technology.</param>
    /// <param name="loops">Whether the first row comes after the last, as the minutes of an hour do.</param>
    /// <param name="disabled">A function that says whether the wheel is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The wheel's node.</returns>
    public static Node Wheel(Signal<int> row, Func<int> count, Func<int, string> title, string label, bool loops = false, Func<bool>? disabled = null) =>
        Column(new HL.Wheel(row, count) { RowText = title, Loops = loops, Disabled = disabled }, label);

    static Node Column(HL.Wheel wheel, string label) => Wheel(wheel, null, TextAlign.Center, 9, 9).Flex1().Label(label);

    /// <summary>Lays wheels side by side with one band behind the rows they choose, as the columns of a <c>UIPickerView</c>.</summary>
    /// <param name="wheels">The wheels, made with <see cref="Wheel(Signal{int}, Func{int}, Func{int, string}, string, bool, Func{bool})"/>, in order.</param>
    /// <returns>The node, 216 points high. It fills a column as any box does, and is 320 points wide where nothing sizes it and there is room.</returns>
    public static Node Wheels(params ReadOnlySpan<Node> wheels) =>
        WheelFrame(Div().FlexRow().JustifyCenter().Gap(5).Px(9).Children(wheels));

    const float WheelHeight = 216, RowHeight = 32, BandHeight = 34;

    static Node WheelFrame(Node columns) => Div().H(WheelHeight).MinW(0).FlexCol().Role(Role.Group).Children(
        Div().W(320).H(0),
        columns.Flex1(),
        Capsule(Div().Absolute().Top((WheelHeight - BandHeight) / 2).Left(9).Right(9).H(BandHeight).PointerPassThrough().Bg(IosColors.QuaternarySystemFill)));

    /// <summary>How strong a row is by its distance from the middle, as UIKit's are: 0.447, less what fades the wheel's ends.</summary>
    static float Faded(float off)
    {
        ReadOnlySpan<float> strengths = [1, 0.353f, 0.327f, 0.192f, 0.08f, 0, 0];
        int i = Math.Min((int)off, strengths.Length - 2);
        return float.Lerp(strengths[i], strengths[i + 1], Math.Min(1, off - i));
    }

    /// <summary>
    /// A column of rows on a cylinder. The measures are those of UIKit's rows, whose places and heights fit a cylinder of 87.5
    /// points across the middle that turns by 21 degrees a row: 31.3, 58.4, 77.9 and 87 points from the middle, where UIKit
    /// has them at 31.3, 58.3, 77.6 and 87.3.
    /// </summary>
    /// <param name="wheel">The wheel.</param>
    /// <param name="widest">The widest title, which gives the column its width; <see langword="null"/> where it fills its share.</param>
    /// <param name="align">Where a title stands among wider ones.</param>
    /// <param name="lead">The space before the titles.</param>
    /// <param name="trail">The space after them.</param>
    /// <param name="write">Writes a row's title where there are too many for strings; <see langword="null"/> for the wheel's own.</param>
    static Node Wheel(HL.Wheel wheel, string? widest, TextAlign align, float lead, float trail, Action<TextBuilder, int>? write = null)
    {
        const float radius = 87.5f, turn = 0.3658f, small = 21 / 23.5f;
        var column = Div().H(WheelHeight).OverflowHidden().FixedTextSize().TextSize(23.5f).Tracking(TextSizes.Tracking(23.5f)).TextColor(IosColors.Label)
            .When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel));
        if (widest is not null)
        {
            column.FlexNone().Child(Div().H(0).OverflowHidden().Ps(lead).Pe(trail).AccessibilityHidden().Child(Text(widest).NoWrap()));
        }

        var aside = Memo(() =>
        {
            var box = column.BoundsIn(default);
            if (box.Width <= 0)
            {
                return 0;
            }

            var whole = column.Parent.BoundsIn(default);
            return box.X + box.Width / 2 - whole.X - whole.Width / 2;
        });
        return wheel.Root(wheel.Rows(column, 9, row =>
        {
            var node = Div().Absolute().Left(0).Right(0).Top((WheelHeight - RowHeight) / 2).H(RowHeight).Ps(lead).Pe(trail).FlexRow().ItemsCenter();
            node = align switch { TextAlign.Center => node.JustifyCenter(), TextAlign.End => node.JustifyEnd(), _ => node };
            return node.Child((write is null ? Text(() => row.Text) : Text(text =>
                {
                    if (row.Index is >= 0 and var i)
                    {
                        write(text, i);
                    }
                })).NoWrap())
                .Opacity(() => Faded(MathF.Abs(row.Place)))
                .Transform(() =>
                {
                    float place = row.Place, angle = Math.Clamp(place * turn, -MathF.PI / 2, MathF.PI / 2), away = 1 - MathF.Cos(angle);
                    float across = float.Lerp(1, small, Math.Min(1, MathF.Abs(place))) * (1 - 0.066f * away);
                    return new Transform(Matrix3x2.CreateScale(across, across * MathF.Cos(angle)) * Matrix3x2.CreateTranslation(aside.Value * -0.066f * away, radius * MathF.Sin(angle)));
                });
        }));
    }
}
