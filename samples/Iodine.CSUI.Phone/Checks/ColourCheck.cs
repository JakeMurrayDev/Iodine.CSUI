using CoreAnimation;

using CoreGraphics;

using Metal;

using UIKit;

using static Iodine.CSUI.Phone.PhoneCheck;

namespace Iodine.CSUI.Phone;

/// <summary>Looks at the page "Colour": what the window has of its screen's colours, that asking costs nothing, and that each window asks for itself.</summary>
static class ColourCheck
{
    static CAMetalLayer Layer(PlatformWindow window) => Layers(RootOf(window).Layer).First();

    static IEnumerable<CAMetalLayer> Layers(CALayer under) =>
        (under is CAMetalLayer found ? [found] : Array.Empty<CAMetalLayer>()).Concat((under.Sublayers ?? []).SelectMany(Layers));

    static UIWindow Holder(PlatformWindow window) => RootOf(window).Window!;

    static bool HasP3(UIWindow window) => window.WindowScene!.Screen.TraitCollection.DisplayGamut == UIDisplayGamut.P3;

    public static async Task Run()
    {
        bool p3 = HasP3(Holder(Host));
        Same("the page has its window ask for all its screen has", ColorRange.High, Host.ColorRange);
        await Drawn("a window that asks", Host, p3);
        await Free("a window that asks");

        await Tap("Standard");
        await Drawn("one that no longer does", Host, false);
        await Free("one that no longer does");
        await Tap("Wide");
        await Drawn("one that asks for wide colours alone", Host, p3);
        await Tap("High");

        await Drawn("one that asks for all again", Host, p3);
        var (holder, layer) = (Holder(Host), Layer(Host));
        var scene = holder.WindowScene!;
        holder.WindowScene = null;
        for (int i = 0; i < 5; i++)
        {
            Host.RequestFrame();
            await Frames();
        }

        Same("a window whose scene went keeps the colours it had", p3, Host.ScreenColors.IsWide);
        Same("and its layer", p3 ? MTLPixelFormat.RGBA16Float : MTLPixelFormat.BGRA8Unorm, layer.PixelFormat);
        holder.WindowScene = scene;
        holder.MakeKeyAndVisible();
        await Frames();
        await Drawn("back in a scene", Host, p3);

        if (WindowsPage.Besides(Host).FirstOrDefault() is { } other)
        {
            await Beside(other, p3);
        }
    }

    /// <summary>Another window shows the page too, out of sight: what one asks for changes nothing in the other.</summary>
    static async Task Beside(PlatformWindow other, bool p3)
    {
        Same("another window is out of sight", WindowState.Minimized, other.State);
        Same("and asks for itself", ColorRange.High, other.ColorRange);
        other.ColorRange = ColorRange.Standard;
        await Frames();
        await Drawn("the window here, when the other asks for no more", Host, p3);
        other.Activate();
        await Until(() => other.State != WindowState.Minimized);
        await Task.Delay(1500);
        await Drawn("the other, once it is seen", other, false);
        other.ColorRange = ColorRange.High;
        await Drawn("and once it asks again", other, p3);
        await Free("with two windows, each", other);
        other.Close();
        await Until(() => Host.State != WindowState.Minimized);
        await Task.Delay(500);
        await Drawn("the window here, when the other closed", Host, p3);
        await Free("and it alone again");
    }

    /// <summary>What a window says of its colours is what its layer has: 16-bit floats that are tagged so, or 8 bits as in any app.</summary>
    static async Task Drawn(string what, PlatformWindow window, bool wide)
    {
        await Until(() => window.ScreenColors.IsWide == wide && Layer(window).PixelFormat == (wide ? MTLPixelFormat.RGBA16Float : MTLPixelFormat.BGRA8Unorm));
        var layer = Layer(window);
        Same($"{what} shows Display P3's colours: {wide}", wide, window.ScreenColors.IsWide);
        Same("  drawn in", wide ? MTLPixelFormat.RGBA16Float : MTLPixelFormat.BGRA8Unorm, layer.PixelFormat);
        string? space = layer.ColorSpace?.Name;
        That("  and tagged so", window.ColorMatched == true && space == (wide ? CGColorSpaceNames.ExtendedSrgb : CGColorSpaceNames.Srgb), space);
        if (OperatingSystem.IsIOSVersionAtLeast(16))
        {
            bool room = window.ColorRange == ColorRange.High && Holder(window).WindowScene!.Screen.PotentialEdrHeadroom > 1;
            Same("  with light above white only where there is some", room, layer.WantsExtendedDynamicRangeContent);
        }
    }

    static async Task Tap(string label)
    {
        That($"{label} takes a double tap", Is(Element(label)!, "accessibilityActivate"));
        await Frames();
    }

    static Task Free(string what) => Free(what, Host);

    /// <summary>
    /// Says that a pass of the app's loop leaves nothing for the garbage collector while the window is still. Whatever a window
    /// asks the system about its screen, it asks at each. This check's own waiting allocates in some of the passes, so the
    /// middle one counts.
    /// </summary>
    static async Task Free(string what, PlatformWindow window)
    {
        const int Passes = 90;
        var bytes = new long[Passes];
        long before = 0;
        int pass = -1;
        void Pass()
        {
            long now = GC.GetAllocatedBytesForCurrentThread();
            if (pass is >= 0 and < Passes)
            {
                bytes[pass] = now - before;
            }

            if (++pass < Passes)
            {
                window.RequestFrame();
            }

            before = GC.GetAllocatedBytesForCurrentThread();
        }

        window.Frame += Pass;
        window.RequestFrame();
        await Until(() => pass >= Passes);
        window.Frame -= Pass;
#if DEBUG
        Console.WriteLine($"Iodine check: --   {what} is measured in a Release build");
#else
        Array.Sort(bytes);
        That($"{what} allocates nothing as the loop goes round", pass >= Passes && bytes[Passes / 2] == 0, $"{bytes[Passes / 2]} bytes a pass, of {pass}");
#endif
    }
}
