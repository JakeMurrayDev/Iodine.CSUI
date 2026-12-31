using CoreGraphics;

using Foundation;

using UIKit;

using static Iodine.CSUI.Phone.PhoneCheck;

namespace Iodine.CSUI.Phone;

/// <summary>Reads the page "VoiceOver" as VoiceOver does, and does what its gestures do.</summary>
static class VoiceOverCheck
{
    const nint Up = 3, Down = 4;

    public static async Task Run()
    {
        foreach (var e in Elements())
        {
            Console.WriteLine($"  {Traits(e)} \"{Said(e, "accessibilityLabel")}\" = \"{Said(e, "accessibilityValue")}\" at {e.ValueForKey(new NSString("accessibilityFrame"))}");
        }

        That("the title is a heading", Elements().Any(static e => Said(e, "accessibilityLabel") == "VoiceOver" && Traits(e).HasFlag(UIAccessibilityTrait.Header)));
        var volume = Element("Volume")!;
        That("a slider is adjustable", Traits(volume).HasFlag(UIAccessibilityTrait.Adjustable), Traits(volume));
        Do(volume, "accessibilityIncrement");
        await Frames();
        That("a flick up adds one", Said(Element("Volume")!, "accessibilityValue") is "5" or "50%", Said(Element("Volume")!, "accessibilityValue"));
        Do(volume, "accessibilityDecrement");
        Do(volume, "accessibilityDecrement");
        await Frames();
        That("a flick down takes one away", Said(Element("Volume")!, "accessibilityValue") is "3" or "30%", Said(Element("Volume")!, "accessibilityValue"));

        await Places();

        string? before = Said(Element("Quiet hours")!, "accessibilityValue");
        That("a switch takes a double tap", Is(Element("Quiet hours")!, "accessibilityActivate"));
        await Frames();
        That("and says it is on", Said(Element("Quiet hours")!, "accessibilityValue") != before, $"{before} to {Said(Element("Quiet hours")!, "accessibilityValue")}");

        var offers = Offers(Element("Quiet hours")!);
        That("it offers its action by name", offers.Length == 1 && offers[0].Name == "Silence everything", string.Join(", ", offers.Select(static o => o.Name)));
        That("other things offer none", Offers(Element("Count")!).Length == 0);
        That("the action is done", offers.Length > 0 && offers[0].Target is NSObject target && Is(target, offers[0].Selector!.Name, offers[0]));
        await Frames();
        That("and turns the volume off", Said(Element("Volume")!, "accessibilityValue") is "0" or "0%", Said(Element("Volume")!, "accessibilityValue"));

        That("a button takes a double tap", Is(Element("Count")!, "accessibilityActivate"));
        await Frames();
        That("and does its work", Element("Pressed 1 times") != null);

        That("a dialog's button is there", Is(Element("Open a dialog")!, "accessibilityActivate"));
        await Until(static () => Element("Count") == null && Element("Stay") != null);
        That("a dialog hides what is under it", Element("Count") == null && Element("Stay") != null, string.Join(", ", Elements().Select(static e => Said(e, "accessibilityLabel"))));
        That("a scrub closes it", Is(Root, "accessibilityPerformEscape"));
        await Until(static () => Element("Count") != null && Element("Stay") == null);
        That("and the page is back", Element("Count") != null && Element("Stay") == null);
        That("a scrub with nothing to close is left to the system", !Is(Root, "accessibilityPerformEscape"));

        var boat = Element("Boat 1")!;
        var top = Frame(boat).Y;
        That("three fingers up scroll by a page", Climb(boat, Up));
        await Task.Delay(400);
        That("to later rows", Frame(Element("Boat 1")).Y < top - 100, Frame(Element("Boat 1")));
        That("three fingers down scroll back", Climb(Element("Boat 9")!, Down));
        await Task.Delay(400);
        Same("to the first", top, Frame(Element("Boat 1")).Y);
        That("a row far down is out of sight", Frame(Element("Boat 40")).Y > Root.Bounds.Height, Frame(Element("Boat 40")));
        await Visit(Element("Boat 40")!);
        That("the cursor brings it into view", Root.Bounds.Contains(Frame(Element("Boat 40"))) && Frame(Element("Boat 40")).Y > top, Frame(Element("Boat 40")));

        var at = Element("Count")!;
        var frame = Frame(at);
        var hit = Root.HitTest(new CGPoint(frame.GetMidX(), frame.GetMidY()), null);
        That("a finger lands on the drawing view", hit?.Handle == Root.Handle, hit?.Class.Name);
        That("announcing breaks nothing", Is(Element("Announce")!, "accessibilityActivate"));
        await Frames();
    }

    /// <summary>What an element offers beside its usual actions.</summary>
    static UIAccessibilityCustomAction[] Offers(NSObject e) =>
        e.ValueForKey(new NSString("accessibilityCustomActions")) is NSArray all ? NSArray.FromArray<UIAccessibilityCustomAction>(all) ?? [] : [];

    /// <summary>Says whether VoiceOver's outline is where a slider's thumb and a turned vane are drawn, as they come to rest.</summary>
    static async Task Places()
    {
        await Drawn("a slider's outline is around its thumb", "Depth", VoiceOverPage.Thumb);
        var start = Frame(Element("Depth"));
        VoiceOverPage.Depth.Value = 90;
        await Until(() => Frame(Element("Depth")).X > start.X + 50);
        await Drawn("it follows when the app moves the thumb", "Depth", VoiceOverPage.Thumb);
        That("and has moved", Frame(Element("Depth")).X > start.X + 50, Frame(Element("Depth")));

        var from = Centre(VoiceOverPage.Thumb);
        await Drag(from, -100);
        await Until(() => Frame(Element("Depth")).X < from.X - 64);
        await Drawn("it follows when a finger moves the thumb", "Depth", VoiceOverPage.Thumb);
        That("and has moved back", Frame(Element("Depth")).X < from.X - 64, Frame(Element("Depth")));
        Same("a finger that explores finds the slider at its thumb", "Depth", Label(Under(Centre(VoiceOverPage.Thumb))));
        That("and not where the thumb was", Label(Under(from)) != "Depth");

        await Drawn("a turned node's outline is the box around it", "Vane", VoiceOverPage.Vane);
        var turned = Frame(Element("Vane"));
        That("which is taller than the node", turned.Height > 30, turned);
        VoiceOverPage.Wind.Value = 90;
        await Until(() => Frame(Element("Vane")).Height > 60);
        await Drawn("it is right again when the node has turned", "Vane", VoiceOverPage.Vane);
        Same("as wide as the node is thick", 12, (int)Math.Round((double)Frame(Element("Vane")).Width));
    }

    static CGPoint Centre(Node node)
    {
        var at = node.WindowBounds().Box;
        return new CGPoint(at.X + at.Width / 2, at.Y + at.Height / 2);
    }

    static string? Label(NSObject? e) => e == null ? null : Said(e, "accessibilityLabel");

    /// <summary>Waits until the frame UIKit is told is where a node is drawn, and says whether it is.</summary>
    static async Task Drawn(string what, string label, Node node)
    {
        bool So()
        {
            var (told, drawn) = (Frame(Element(label)), node.WindowBounds().Box);
            return Math.Abs(told.X - drawn.X) < 0.6 && Math.Abs(told.Y - drawn.Y) < 0.6
                && Math.Abs(told.Width - drawn.Width) < 0.6 && Math.Abs(told.Height - drawn.Height) < 0.6;
        }

        await Until(So);
        That(what, So(), $"told {Frame(Element(label))}, drawn {node.WindowBounds().Box}");
    }

    /// <summary>Asks an element to scroll, then what is around it, as UIKit does.</summary>
    static bool Climb(NSObject e, nint direction)
    {
        for (var at = e; at != null; at = at.ValueForKey(new NSString("accessibilityContainer")))
        {
            if (Is(at, "accessibilityScroll:", direction))
            {
                return true;
            }

            if (at.Handle == Root.Handle)
            {
                break;
            }
        }

        return false;
    }
}
