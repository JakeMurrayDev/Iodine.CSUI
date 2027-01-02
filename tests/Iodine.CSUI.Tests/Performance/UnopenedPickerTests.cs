using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a picker costs while nobody opens it, as most of a form's are: its button, and nothing of what it opens.</summary>
[Collection(AllocationBudgets.Name)]
public sealed class UnopenedPickerTests
{
    /// <summary>The bytes it takes to make a part of a window once more, and to take it away.</summary>
    static long ToMake(Func<Node> build)
    {
        const int Times = 50;
        var shown = Signal(false);
        using var w = new TestWindow(() => Win.Root(Div().SizeFull().FlexCol()).Child(Div().W(300).Show(() => shown.Value, build)), new Size(400, 300));
        return Allocation.Steady(
            _ =>
            {
                shown.Value = true;
                w.Draw();
                shown.Value = false;
                w.Draw();
            },
            Times, Times) / Times;
    }

    /// <summary>It made two texts for each option, to be as wide as the widest.</summary>
    [Fact]
    public void A_combo_box_costs_the_same_however_many_options_it_has() => TestWindow.Run(() =>
    {
        static long Of(int count)
        {
            string[] names = [.. Enumerable.Range(1, count).Select(static i => "Option " + i)];
            var items = new ListCollection<string, string>(() => names, static n => n, static n => n);
            return ToMake(() => Win.ComboBox(items, new SelectionModel<string>(SelectionMode.Single), "Choose one"));
        }

        long few = Of(2), many = Of(30);
        (many - few).Should().BeLessThan(500, "{0} bytes with 2 options, {1} with 30", few, many);
    });

    /// <summary>It made the 42 days of a month with the calendar: 4,300 bytes of 11,800.</summary>
    [Fact]
    public void A_date_picker_makes_no_days_before_it_opens() => TestWindow.Run(() =>
    {
        var day = Signal(new DateOnly(2027, 1, 2));
        long bytes = ToMake(() => Win.CalendarDatePicker(new Calendar(day)));
        bytes.Should().BeLessThan(8_500);
    });
}
