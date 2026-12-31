using System.Runtime.InteropServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a window learns of its screen's colours, and what it asks of the system for them.</summary>
public class ScreenColorsTests
{
    static readonly ScreenColors Phone = new(true, 4, 8);

    [Fact]
    public void A_window_has_what_it_asked_for_of_what_its_screen_shows()
    {
        Phone.Within(ColorRange.Standard, held: false).Should().Be(ScreenColors.Standard);
        Phone.Within(ColorRange.Wide, held: false).Should().Be(new ScreenColors(true, 1, 1));
        Phone.Within(ColorRange.High, held: false).Should().Be(Phone);
        Phone.Within(ColorRange.High, held: true).Should().Be(new ScreenColors(true, 1, 8), "Low Power Mode wins");
        (ScreenColors.Standard.NeedsWideTarget, new ScreenColors(true, 1, 1).NeedsWideTarget, new ScreenColors(false, 1, 2).NeedsWideTarget).Should().Be((false, true, true));
    }

    [Fact]
    public void Content_follows_the_screen_and_runs_once_for_each_change()
    {
        TestWindow.Run(() =>
        {
            var seen = new List<ScreenColors>();
            using var w = new TestWindow(() =>
            {
                var panel = Div().SizeFull();
                Effect(() => seen.Add(panel.ScreenColors()));
                return panel;
            });
            seen.Should().Equal([ScreenColors.Standard]);
            w.SetScreenColors(Phone);
            w.Draw();
            w.SetScreenColors(Phone);
            seen.Should().Equal([ScreenColors.Standard, Phone]);
            w.Window.ScreenColors.Should().Be(Phone);
            w.SetScreenColors(Phone with { Headroom = 2 });
            seen.Should().HaveCount(3);
            w.Window.ScreenColors.Headroom.Should().Be(2);
        });
    }

    [Fact]
    public void What_is_added_later_knows_the_screen_and_a_node_outside_a_window_has_srgbs()
    {
        TestWindow.Run(() =>
        {
            var shown = Signal(false);
            float headroom = 0;
            using var w = new TestWindow(() => Div().SizeFull().Show(() => shown.Value, () =>
            {
                var badge = Div().W(10).H(10);
                Effect(() => headroom = badge.ScreenColors().Headroom);
                return badge;
            }));
            w.SetScreenColors(Phone);
            shown.Value = true;
            w.Draw();
            headroom.Should().Be(4);
            Div().ScreenColors().Should().Be(ScreenColors.Standard);
        });
    }

    [Fact]
    public void The_systems_headroom_is_taken_in_steps_and_never_above_it()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("Apple's screens");
        }

        (AppleScreen.Headroom(1), AppleScreen.Headroom(0), AppleScreen.Headroom(double.NaN), AppleScreen.Headroom(double.PositiveInfinity)).Should().Be((1f, 1f, 1f, 1f));
        AppleScreen.Headroom(2.0101).Should().Be(2);
        AppleScreen.Headroom(16).Should().Be(16);
    }

    /// <summary>That there is no screen isn't that the screen has only sRGB's colors, which would have the window drawn in 8 bits.</summary>
    [Fact]
    public void A_window_on_no_screen_is_not_one_on_an_sRGB_screen()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("Apple's screens");
        }

        ObjC.LoadAppKit().Should().BeTrue();
        AppleScreen.Of(0, out bool held).Should().BeNull();
        held.Should().BeFalse();
    }

    [Fact]
    public void A_metal_layer_is_tagged_and_shows_light_above_white_only_while_asked()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("a Metal layer");
        }

        NativeLibrary.Load("/System/Library/Frameworks/QuartzCore.framework/QuartzCore");
        var layer = ObjC.Send(ObjC.Send(ObjC.Class("CAMetalLayer"), ObjC.Selector("alloc")), ObjC.Selector("init"));
        DisplayColor.TagSrgb(layer).Should().BeTrue();
        (DisplayColor.IsSrgb(layer), DisplayColor.IsSrgb(layer, extended: true)).Should().Be((true, false));
        DisplayColor.TagSrgb(layer, extended: true).Should().BeTrue();
        (DisplayColor.IsSrgb(layer), DisplayColor.IsSrgb(layer, extended: true)).Should().Be((false, true));
        AppleScreen.IsExtended(layer).Should().BeFalse();
        AppleScreen.SetExtended(layer, true);
        AppleScreen.IsExtended(layer).Should().BeTrue();
        AppleScreen.SetExtended(layer, false);
        AppleScreen.IsExtended(layer).Should().BeFalse();
        ObjC.Release(layer);
    }

    [Fact]
    public void A_layer_class_from_before_light_above_white_gets_the_property_wgpu_asks_for()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("Objective-C");
        }

        NativeLibrary.Load("/System/Library/Frameworks/QuartzCore.framework/QuartzCore");
        AppleScreen.EnsureExtended(ObjC.Class("CAMetalLayer")).Should().BeFalse("this system has it");
        var old = ObjC.DefineClass("NSObject", "IodineOldLayer", static _ => { });
        var layer = ObjC.Send(ObjC.Send(old, ObjC.Selector("alloc")), ObjC.Selector("init"));
        ObjC.Responds(layer, ObjC.Selector("setWantsExtendedDynamicRangeContent:")).Should().BeFalse();
        AppleScreen.EnsureExtended(old).Should().BeTrue();
        AppleScreen.SetExtended(layer, true);
        AppleScreen.IsExtended(layer).Should().BeFalse("it is there and does nothing");
        AppleScreen.EnsureExtended(old).Should().BeFalse();
        ObjC.Release(layer);
    }

    [Fact]
    public void Asking_the_system_what_it_has_allocates_nothing()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("Apple's runtime");
        }

        nint type = ObjC.Class("NSObject"), selector = ObjC.Selector("description");
        bool there = true;
        for (int i = 0; i < 100; i++)
        {
            there &= ObjC.Responds(type, selector);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            there &= ObjC.Responds(type, selector);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0, "a window with a range asks at every pass of the loop on iOS");
        there.Should().BeTrue();
    }
}
