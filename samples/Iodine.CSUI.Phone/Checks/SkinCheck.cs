using CoreGraphics;

using Foundation;

using UIKit;

using static Iodine.CSUI.Phone.PhoneCheck;

namespace Iodine.CSUI.Phone;

/// <summary>Goes through the page "Skin" with a finger of its own and as VoiceOver does, on the simulator and in Native AOT as in an app.</summary>
static class SkinCheck
{
    public static async Task Run()
    {
        foreach (var e in Elements().Skip(Program.PageCount))
        {
            Console.WriteLine($"  {Traits(e)} \"{Said(e, "accessibilityLabel")}\" = \"{Said(e, "accessibilityValue")}\" at {Frame(e)}");
        }

        var s = SkinPage.State;
        await Buttons(s);
        await Values(s);
        await Pickers(s);
        await Popups(s);
    }

    /// <summary>An element of the page by what VoiceOver calls it, past the tabs above it, one of which is a "Glass" too.</summary>
    static NSObject? Element(string label) =>
        Elements().Skip(Program.PageCount).FirstOrDefault(e => Said(e, "accessibilityLabel") == label) ?? PhoneCheck.Element(label);

    static async Task Buttons(Playground.IosControls.State s)
    {
        foreach (string name in (string[])["Plain", "Gray", "Tinted", "Filled", "Glass", "Prominent", "New"])
        {
            int before = s.Presses.Peek();
            await Tap(name);
            That($"a tap presses {name}", s.Presses.Peek() == before + 1);
        }

        int presses = s.Presses.Peek();
        await Tap("Plain", y: 21);
        That("and 21 points under the middle too", s.Presses.Peek() == presses + 1);
        That("the disabled one says so", Traits(Element("Disabled")!).HasFlag(UIAccessibilityTrait.NotEnabled), Traits(Element("Disabled")!));
        var at = await Middle("Filled");
        Free("a button pressed and let go", i => Finger(at, i % 2 == 0));
    }

    static async Task Values(Playground.IosControls.State s)
    {
        bool on = s.Wifi.Peek();
        await Tap("Wi-Fi", trailing: true);
        That("a tap flips a switch", s.Wifi.Peek() == !on);
        Is(Element("Wi-Fi")!, "accessibilityActivate");
        await Frames();
        That("VoiceOver flips it back", s.Wifi.Peek() == on);

        double volume = s.Volume.Peek();
        await Visit(Element("Volume")!);
        Do(Element("Volume")!, "accessibilityIncrement");
        await Frames();
        That("a flick up turns the volume up by a tenth", s.Volume.Peek() == volume + 10, s.Volume.Peek());
        var knob = await Middle("Volume");
        knob.X += (nfloat)((Root.Bounds.Width - 40 - 37) * s.Volume.Peek() / 100);
        Slide(knob, (float)Root.Bounds.Width / 7, 0);
        That("a finger drags the knob", s.Volume.Peek() > volume + 15, s.Volume.Peek());

        await Tap("Increment");
        That("a tap adds a guest", s.Guests.Peek() == 3, s.Guests.Peek());
        await Tap("Week");
        Same("a tap chooses a segment", "Week", s.View.Peek());
        await Visit(Element("Page")!);
        That("the pages are adjustable", Traits(Element("Page")!).HasFlag(UIAccessibilityTrait.Adjustable), Traits(Element("Page")!));
        Do(Element("Page")!, "accessibilityIncrement");
        await Frames();
        Same("a flick up turns a page", 1, s.Page.Peek());
    }

    static async Task Pickers(Playground.IosControls.State s)
    {
        var at = await Middle("Fruit");
        Same("the picker says its row", "Cherry", Said(Element("Fruit")!, "accessibilityValue"));
        That("it is adjustable", Traits(Element("Fruit")!).HasFlag(UIAccessibilityTrait.Adjustable), Traits(Element("Fruit")!));
        Slide(at, 0, -64);
        await Until(() => s.Fruit.Peek() is not "Cherry");
        That("a finger turns it on", s.Fruit.Peek() is not "Cherry", s.Fruit.Peek());
        string before = s.Fruit.Peek();
        Do(Element("Fruit")!, "accessibilityDecrement");
        await Until(() => s.Fruit.Peek() != before);
        That("a flick down takes the row before", string.CompareOrdinal(s.Fruit.Peek(), before) < 0, s.Fruit.Peek());
        Finger(at, true);
        Free("a wheel turned by a finger", i => Move(at, 0, i % 40 < 20 ? -i % 20 * 4 : i % 20 * 4 - 80));
        Finger(at, false);
        await Frames();

        var date = s.When.Peek();
        await Tap("Date, Dec 30, 2026");
        await Shown("Tuesday, December 15, 2026");
        await Tap("Tuesday, December 15, 2026");
        Same("a day in the calendar that opened is taken", date.AddDays(-15), s.When.Peek());
        That("a scrub closes the calendar", Is(Root, "accessibilityPerformEscape"));
        await Gone("Tuesday, December 15, 2026");
    }

    static async Task Popups(Playground.IosControls.State s)
    {
        await Tap("Options");
        await Shown("Copy");
        That("a menu is inside the window", Root.Bounds.Contains(Frame(Element("Copy"))) && Root.Bounds.Contains(Frame(Element("Duplicate"))), Frame(Element("Copy")));
        That("and an iPad puts no microphone beside it", TextView is { IsFirstResponder: true, InputAssistantItem: { LeadingBarButtonGroups.Length: 0, TrailingBarButtonGroups.Length: 0 } });
        await Tap("Duplicate", visit: false);
        await Gone("Copy");
        Same("a tap on an item does it", "Duplicate", s.Said.Peek());
        That("and closes the menu", Element("Copy") == null);

        var options = await Middle("Options");
        Finger(options, true);
        await Shown("Copy");
        That("a finger that stays on the button opens the menu", Element("Copy") != null);
        var copy = Frame(Element("Copy"));
        Lift(options, (float)(copy.GetMidX() - options.X), (float)(copy.GetMidY() - options.Y));
        await Gone("Copy");
        Same("and does the item it slides to and lifts from", "Copy", s.Said.Peek());

        var card = await Middle("Hold here");
        Finger(card, true);
        await Shown("Share");
        That("a finger that holds opens the context menu", Element("Share") != null);
        Finger(card, false);
        await Frames();
        await Tap("Share", visit: false);
        await Gone("Share");
        Same("and a tap on an item does it", "Share", s.Said.Peek());

        await Tap("Two buttons");
        await Shown("Allow");
        CGRect cancel = Frame(Element("Cancel")), allow = Frame(Element("Allow"));
        That("an alert has its buttons side by side", cancel.Y == allow.Y && cancel.Right < allow.X, $"{cancel} {allow}");
        That("in the middle of the window", Math.Abs((cancel.X + allow.Right) / 2 - Root.Bounds.Width / 2) < 1, $"{cancel} {allow}");
        That("which hides the page from VoiceOver", Element("Three buttons") == null);
        await Tap("Allow", visit: false);
        await Shown("Two buttons");
        Same("a tap answers it", "Allowed", s.Said.Peek());

        await Tap("Sheet by its button");
        await Shown("Hide Photo");
        That("a sheet by its button has no Cancel", Element("Cancel") == null && Element("Hide Photo") != null);
        Finger(new CGPoint(8, Root.Bounds.Height - 60), true);
        Finger(new CGPoint(8, Root.Bounds.Height - 60), false);
        await Gone("Hide Photo");
        Same("a tap beside it cancels", "Canceled", s.Said.Peek());
    }

    /// <summary>Waits for what opens to be there for VoiceOver, and drawn.</summary>
    static async Task Shown(string name)
    {
        await Until(() => Element(name) != null);
        await Frames();
    }

    /// <summary>Waits for what closes to be gone.</summary>
    static async Task Gone(string name)
    {
        await Until(() => Element(name) == null);
        await Frames();
    }

    /// <summary>Taps what the arguments name, one after another, and leaves the app so for a picture.</summary>
    public static async Task Taps(IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            bool holds = name.StartsWith("hold ", StringComparison.Ordinal);
            string at = holds ? name[5..] : name;
            await Shown(at);
            if (holds)
            {
                Finger(await Middle(at), true);
            }
            else
            {
                await Tap(at);
            }
        }
    }

    static async Task<CGPoint> Middle(string name)
    {
        var e = Element(name) ?? throw new InvalidOperationException($"Iodine: There is no \"{name}\" on the page.");
        await Visit(e);
        var box = Frame(Element(name));
        return new CGPoint(box.GetMidX(), box.GetMidY());
    }

    static async Task Tap(string name, float y = 0, bool trailing = false, bool visit = true)
    {
        var at = visit ? await Middle(name) : Frame(Element(name)) is var box ? new CGPoint(box.GetMidX(), box.GetMidY()) : default;
        if (trailing)
        {
            at.X = Frame(Element(name)).Right - 20;
        }

        at.Y += y;
        Finger(at, true);
        Finger(at, false);
        await Frames();
    }

    static Point In(CGPoint at) => new((float)at.X, (float)at.Y);

    static void Finger(CGPoint at, bool down)
    {
        if (down)
        {
            Window.Dispatch(new MouseDownEvent(In(at), MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });
        }
        else
        {
            Window.Dispatch(new MouseUpEvent(In(at), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
        }
    }

    static void Move(CGPoint from, float x, float y) =>
        Window.Dispatch(new MouseMoveEvent(In(from) + new Point(x, y), Modifiers.None, PointerKind.Touch) { PointerId = 1 });

    static void Slide(CGPoint from, float x, float y)
    {
        Finger(from, true);
        for (int i = 1; i <= 8; i++)
        {
            Move(from, x * i / 8, y * i / 8);
        }

        Lift(from, x, y);
    }

    static void Lift(CGPoint from, float x, float y)
    {
        Move(from, x, y);
        Window.Dispatch(new MouseUpEvent(In(from) + new Point(x, y), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
    }
}
