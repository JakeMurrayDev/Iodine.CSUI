using CoreAnimation;

using CoreGraphics;

using Foundation;

using UIKit;

using static Iodine.CSUI.Phone.PhoneCheck;

namespace Iodine.CSUI.Phone;

/// <summary>Looks at the page "NativeViews" as VoiceOver and a keyboard find it: UIKit's views are found themselves, among the framework's.</summary>
static class NativeViewsCheck
{
    static int s_hides;

    /// <summary>What the window names to assistive technology, before anything looks into it.</summary>
    static List<NSObject> Named => [.. NSArray.FromArray<NSObject>((NSArray)Root.ValueForKey(new NSString("accessibilityElements"))!)!];

    static UIView View(string className) => Views(className).Single();

    /// <summary>The corners a hosted view is cut to, which are those of the view around it.</summary>
    static (double Radius, CACornerCurve Curve) Corners(UIView view) => (view.Superview!.Layer.CornerRadius, view.Superview.Layer.CornerCurve);

    static CGRect Place(UIView view) => view.ConvertRectToView(view.Bounds, Root);

    static async Task Tap(string label)
    {
        That($"{label} takes a double tap", Is(Element(label)!, "accessibilityActivate"));
        await Task.Delay(500);
    }

    public static async Task Run()
    {
        foreach (var e in Named)
        {
            Console.WriteLine($"  {e.Class.Name} \"{Said(e, "accessibilityLabel")}\"");
        }

        foreach (var (view, name) in new[] { ("MKMapView", "Map"), ("WKWebView", "Web view"), ("UISwitch", "Switch"), ("UITextField", "UIKit's field") })
        {
            var shown = View(view);
            Same($"VoiceOver finds the {view} once", 1, Named.Count(e => e.Handle == shown.Handle));
            That($"and nothing else by the name of its node, {name}", !Elements().Any(e => e is not UIView && Said(e, "accessibilityLabel") == name));
        }

        Same("a view with no name has its node's", "Switch", Said(View("UISwitch"), "accessibilityLabel"));
        Same("a view has the corners its node has", (28d, CACornerCurve.Continuous), Corners(View("MKMapView")));
        That("glass is not named", !Named.Any(static e => e is UIVisualEffectView));

        var map = View("MKMapView");
        var over = Frame(Element("Over the map"));
        That("a finger on what lies over the map finds that", Said(Under(new(over.GetMidX(), over.GetMidY()))!, "accessibilityLabel") == "Over the map",
            Under(new(over.GetMidX(), over.GetMidY())));
        var free = Place(map);
        var met = Under(new(free.GetMidX(), free.Y + 60));
        That("a finger on the map finds something of the map's", met != null && Inside(met, map), met is null ? $"nothing, though it says it is at {Frame(map)}" : $"{met.Class.Name} {met}");

        await Tap("Show the map");
        That("a map that is gone is not named", Views("MKMapView").Count == 0 && !Named.Any(static e => e.Class.Name == "MKMapView"));
        await Tap("Show the map");
        Same("and one that comes back is", 1, Named.Count(static e => e.Class.Name == "MKMapView"));

        await Keyboard();
        Order();
        await Scrolled();
        if (WindowsPage.Besides(Host).FirstOrDefault() is { } other)
        {
            await Beside(other);
        }
    }

    /// <summary>
    /// Another window shows the same page, as an iPad can have several. It has views of its own, and what the page shows
    /// changes in both. A window nobody sees draws nothing, and still lets go of a view that is gone.
    /// </summary>
    static async Task Beside(PlatformWindow other)
    {
        int Maps() => Views("MKMapView", RootOf(other)).Count;

        That("another window is open, out of sight", other.State == WindowState.Minimized, other.State);
        Same("its map went when this window's did, though it draws nothing", 0, Maps());
        await Forward(other);
        That("one that came meanwhile shows once the person comes back to it", Maps() == 1, other.State);
        Same("the one here stays", 1, Views("MKMapView").Count);
        Same("and is out of sight", WindowState.Minimized, Host.State);

        await Tap("Show the map");
        Same("a map that is gone leaves the window out of sight", 0, Views("MKMapView").Count);
        await Until(() => Maps() == 0);
        Same("and the other with its next frame", 0, Maps());
        await Tap("Show the map");
        await Until(() => Maps() == 1);
        Same("it comes back where it is seen", 1, Maps());

        View("UITextField").BecomeFirstResponder();
        var theirs = Views("UITextField", RootOf(other)).Single();
        theirs.BecomeFirstResponder();
        await Frames();
        That("each has a field with the keyboard of its own", View("UITextField").IsFirstResponder && theirs.IsFirstResponder);

        var map = Views("MKMapView", RootOf(other)).Single();
        other.Close();
        await Until(() => Host.State != WindowState.Minimized && map.Window == null && Host.IsActive);
        That("one that closes takes its views with it", map.Window == null && map.Superview == null && theirs.Window == null);
        That("this one comes forward", Host.State != WindowState.Minimized && Host.IsActive, $"{Host.State}, {Host.IsActive}");
        That("its field has the keyboard still", View("UITextField").IsFirstResponder);
        await Tap("Our field");
        That("and hands it over to ours", TextView is { IsFirstResponder: true } && !View("UITextField").IsFirstResponder);
        Same("the map is found as before", 1, Named.Count(static e => e.Class.Name == "MKMapView"));
        await Tap("Show the map");
        That("and goes as before", Views("MKMapView").Count == 0);
        await Tap("Show the map");
        Same("and comes", 1, Views("MKMapView").Count);
    }

    /// <summary>The person comes to a window. The system takes no further wish of the kind until it has moved the windows.</summary>
    static async Task Forward(PlatformWindow window)
    {
        window.Activate();
        await Until(() => window.State != WindowState.Minimized);
        await Task.Delay(1500);
    }

    /// <summary>The keyboard goes from a field of the framework's to one of UIKit's in the page, and back.</summary>
    static async Task Keyboard()
    {
        using var hides = UIKeyboard.Notifications.ObserveWillHide(static (_, _) => s_hides++);
        var theirs = View("UITextField");
        await Tap("Our field");
        That("our field has the keyboard", TextView is { IsFirstResponder: true } && Focused.IsAlive);
        TypeInFramework("Ada");
        await Frames();

        theirs.BecomeFirstResponder();
        await Tap("Fade");
        That("UIKit's field takes it and keeps it through frames of ours", theirs.IsFirstResponder && TextView is not { IsFirstResponder: true });
        That("and ours has let go of the focus", TextView is null or { Hidden: true });

        s_hides = 0;
        await Tap("Our field");
        That("a tap brings it back to ours", TextView is { IsFirstResponder: true } && !theirs.IsFirstResponder);
        Same("without the keyboard leaving the screen", 0, s_hides);

        theirs.BecomeFirstResponder();
        await Tap("Fade");
        That("it goes over a second time", theirs.IsFirstResponder && TextView is not { IsFirstResponder: true });
        theirs.ResignFirstResponder();
        await Task.Delay(500);
        That("and nothing of ours takes it once UIKit's field lets go", TextView is not { IsFirstResponder: true });
        await Tap("Our field");
        That("until it is tapped", TextView is { IsFirstResponder: true });
    }

    /// <summary>From the back: the framework's drawing, UIKit's views and what is drawn over them, the paste buttons, the text's view.</summary>
    static void Order()
    {
        var all = Root.Subviews;
        int views = Array.FindIndex(all, static v => Views("MKMapView").Single().IsDescendantOfView(v));
        int paste = Array.FindIndex(all, static v => Views("UIPasteControl").Single().IsDescendantOfView(v));
        int text = Array.FindIndex(all, static v => v.Handle == TextView!.Handle);
        That("UIKit's views lie under the paste button, and both under the text's view", views >= 0 && views < paste && paste < text && text == all.Length - 1,
            $"{views}, {paste}, {text} of {all.Length}");
    }

    /// <summary>A view out of sight is not in the window, and its node stands for it, so the cursor can still go there.</summary>
    static async Task Scrolled()
    {
        await Visit(Elements().Last(static e => Said(e, "accessibilityLabel") == "Row 40"));
        That("a map scrolled out of sight is not named", !Named.Any(static e => e.Class.Name == "MKMapView"));
        var node = Element("Map");
        That("its node is", node is not null and not UIView);
        if (node != null)
        {
            await Visit(node);
        }

        Same("and brings it back into view", 1, Named.Count(static e => e.Class.Name == "MKMapView"));
        That("in place of the node", !Elements().Any(static e => e is not UIView && Said(e, "accessibilityLabel") == "Map"));
    }

    /// <summary>Whether something assistive technology found is a view, or in it.</summary>
    static bool Inside(NSObject found, UIView view)
    {
        for (var at = found; at != null; at = at is UIView v ? v.Superview : at.ValueForKey(new NSString("accessibilityContainer")))
        {
            if (at.Handle == view.Handle)
            {
                return true;
            }
        }

        return false;
    }
}
