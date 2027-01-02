using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What an opening of an alert allocates, by where its message comes from.</summary>
[Collection(AllocationBudgets.Name)]
public sealed class AlertBytesTests
{
    const string Message = "A file of that name exists.";

    static readonly TimeSpan s_frame = TimeSpan.FromMilliseconds(1000 / 60.0);

    /// <summary>The bytes from opening an alert to when it has gone, once the code is warm.</summary>
    static long Opened(Func<Signal<bool>, Node> alert)
    {
        var open = Signal(false);
        using var w = new TestWindow(() => Div().SizeFull().Child(alert(open)));
        void Once(int round)
        {
            open.Value = true;
            w.Draw();
            w.Key(Key.Enter);
            for (int i = 0; i < 40; i++)
            {
                w.Advance(s_frame);
            }
        }

        Allocation.WarmUp(Once, 200);
        long least = long.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Once(i);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        open.Value.Should().BeFalse();
        return least;
    }

    [Theory]
    [InlineData("Mac")]
    [InlineData("Win")]
    [InlineData("Adw")]
    [InlineData("Ios")]
    public void A_message_that_is_a_function_costs_no_opening_more_than_words(string skin) => TestWindow.Run(() =>
    {
        long words = Opened(open => skin switch
        {
            "Mac" => Mac.Alert(open, "Replace it?", Message, [new("OK", MacButtonRole.Default)]),
            "Win" => Win.ContentDialog(open, "Replace it?", Message, [new("OK", IsDefault: true)]),
            "Adw" => Adw.AlertDialog(open, "Replace it?", Message, [new("OK", IsDefault: true)]),
            _ => Ios.Alert(open, "Replace it?", Message, [new("OK", IosButtonRole.Primary)]),
        });
        long said = Opened(open => skin switch
        {
            "Mac" => Mac.Alert(open, "Replace it?", static () => Message, [new("OK", MacButtonRole.Default)]),
            "Win" => Win.ContentDialog(open, "Replace it?", static () => Message, [new("OK", IsDefault: true)]),
            "Adw" => Adw.AlertDialog(open, "Replace it?", static () => Message, [new("OK", IsDefault: true)]),
            _ => Ios.Alert(open, "Replace it?", static () => Message, [new("OK", IosButtonRole.Primary)]),
        });
        said.Should().Be(words);
    });
}
