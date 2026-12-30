using CoreGraphics;

using Foundation;

using ObjCRuntime;

using UIKit;

using static Iodine.CSUI.Phone.PhoneCheck;

namespace Iodine.CSUI.Phone;

/// <summary>Goes through the page "Screens" by itself: fingers as the framework hears of them, VoiceOver's scrub, the keyboard and the focus.</summary>
static class ScreensCheck
{
    const float Middle = 500;

    static ScreensPage Page => ScreensPage.Of(Host);

    static ScreenStack Stack => Page.Stack!;

    static string Shown => Stack.Front.Title!;

    static float Width => (float)Root.Bounds.Width;

    public static async Task Run()
    {
        Page.Restart();
        await Settled();

        That("a button pushes a screen", Is(Element("Sideways")!, "accessibilityActivate"));
        float seen = Stack.Cover;
        for (int i = 0; i < 100 && seen is 0 or 1; i++)
        {
            await Task.Delay(5);
            seen = Stack.Cover;
        }

        That("it slides in", seen is > 0 and < 1, seen);
        await Settled();
        Same("it is there", "Sideways", Shown);
        That("what is under it can't be read", Element("Four deep") == null && Element("Deeper") != null);
        That("the cursor is sent to the new screen", Focused.IsAlive);

        await Swipe(5, Middle, 0.5f);
        That("the screen follows a finger from the edge", Stack.IsSwiping && MathF.Abs(Stack.Cover - 0.5f) < 0.01f, Stack.Cover);
        await Lift(0.5f, Middle, back: true);
        await Settled();
        Same("moving on it goes back", "Screens", Shown);

        Page.Push("Sideways");
        await Settled();
        var button = Frame(Element("Deeper"));
        await Tap((float)button.GetMidX(), (float)button.GetMidY(), straying: 12);
        await Settled();
        Same("a tap that strays presses", "Deeper", Shown);
        That("a scrub goes back", Is(Root, "accessibilityPerformEscape"));
        await Settled();
        var slider = Frame(Element("Level"));
        await Swipe(100, (float)slider.GetMidY(), 0.4f);
        That("a slider keeps a finger that lands on it", !Stack.IsMoving);
        await Lift(0.4f, (float)slider.GetMidY(), back: false);
        await Swipe(5, (float)slider.GetMidY(), 0.4f);
        That("but not one from the edge", Stack.IsSwiping);
        await Lift(0.4f, (float)slider.GetMidY(), back: false);
        await Settled();
        Same("let go standing still, it stays", "Sideways", Shown);

        await Swipe(120, Middle, 0.4f);
        That("a finger in the middle of the page swipes too", Stack.IsSwiping);
        await Lift(0.4f, Middle, back: true);
        await Settled();
        Same("and goes back", "Screens", Shown);

        Page.Push("Field");
        await Settled();
        That("a field takes the focus", Is(Element("Note")!, "accessibilityActivate"));
        await Task.Delay(800);
        That("the keyboard is up", KeyboardUp);
        await Swipe(5, Middle - 100, 0.3f);
        That("it starts to go as the screen does", !KeyboardUp);
        await Lift(0.3f, Middle - 100, back: false);
        await Settled();
        await Task.Delay(600);
        That("it comes back as the screen stays", KeyboardUp);
        Page.Push("Deeper");
        await Settled();
        That("a push sends it away", !KeyboardUp);
        await Swipe(5, Middle - 100, 0.4f);
        That("a swipe back to the field brings it", KeyboardUp);
        That("with UIKit's caret out of sight, which would lie over the screen in front", TextView!.Alpha == 0);
        await Lift(0.4f, Middle - 100, back: false);
        await Settled();
        await Task.Delay(600);
        That("given up, it goes again", Shown == "Deeper" && !KeyboardUp);
        That("a scrub goes back", Is(Root, "accessibilityPerformEscape"));
        await Settled();
        await Task.Delay(600);
        Same("to the field", "Field", Shown);
        That("with its keyboard and caret", KeyboardUp && TextView!.Alpha == 1);
        Page.Restart();
        await Settled();

        Page.Push("Draft");
        await Settled();
        await Swipe(5, Middle, 0.6f);
        await Lift(0.6f, Middle, back: true);
        await Task.Delay(700);
        That("a screen that asks springs back", Shown == "Draft" && !Stack.IsMoving && Element("Keep writing") != null);
        That("a scrub goes to the question", Is(Root, "accessibilityPerformEscape"));
        await Task.Delay(500);
        That("and not to the stack", Shown == "Draft" && Element("Keep writing") == null);
        Page.Restart();
        await Settled();
        That("at the first screen a scrub is left to the system", !Is(Root, "accessibilityPerformEscape"));

        await OverAMap();

        That("a path opens four deep", Is(Element("Four deep")!, "accessibilityActivate"));
        await Settled();
        Same("the last of them", 3, Stack.Front.Index);
        Page.Restart();
        await Settled();
    }

    /// <summary>A screen with a map of UIKit's on it, which goes under the next, and from whose edge a finger still goes back.</summary>
    static async Task OverAMap()
    {
        Page.Push("Map");
        await Settled();
        var map = Views("MKMapView").Single();
        var at = map.ConvertRectToView(map.Bounds, Root);
        That("a map takes a finger", Hit(at.GetMidX(), at.Y + 40)?.IsDescendantOfView(map) == true);
        That("but not at the edge, which goes back", Hit(5, at.Y + 40)?.IsDescendantOfView(map) == false);
        Page.Push("Deeper");
        await Settled();
        That("covered, it is out of the window", map.Window == null);
        await Swipe(5, Middle, 0.4f);
        That("it slides in under the screen in front", map.Window != null && Math.Abs(map.ConvertRectToView(map.Bounds, Root).X + (0.3 * 0.6 * Width)) < 1,
            map.ConvertRectToView(map.Bounds, Root).X);
        await Lift(0.4f, Middle, back: true);
        await Settled();
        That("and is still there", Shown == "Map" && map.Window != null);
        await Swipe(5, Middle, 0.4f);
        await Lift(0.4f, Middle, back: true);
        await Settled();
        That("it goes with its screen", Shown == "Screens" && Views("MKMapView").Count == 0);
    }

    static UIView? Hit(nfloat x, nfloat y) => Root.HitTest(new CGPoint(x, y), null);

    /// <summary>
    /// Holds a screen partly swiped away, for a picture: "show 40" for four tenths, "show field" for one over a field that was
    /// being typed in, "show map" for one with a map of UIKit's on it, and "show overmap" for one over that.
    /// </summary>
    public static async Task Show(string what)
    {
        Page.Restart();
        if (what == "field")
        {
            Page.Write("Long enough to reach the other side");
            Page.Push("Field");
            await Settled();
            _ = Is(Element("Note")!, "accessibilityActivate");
            await Task.Delay(800);
            TextView!.PerformSelector(new Selector("selectAll:"), null, 0);
            await Task.Delay(300);
            Page.Push("Deeper");
        }
        else
        {
            Page.Push(what.EndsWith("map") ? "Map" : "Sideways");
        }

        if (what == "overmap")
        {
            await Settled();
            await Task.Delay(2000);
            Page.Push("Deeper");
        }

        await Settled();
        await Swipe(5, Middle - 100, int.TryParse(what, out int percent) ? percent / 100f : 0.4f);
        Console.WriteLine($"Iodine check: held at {Stack.Cover}");
    }

    static bool KeyboardUp => TextView is { IsFirstResponder: true };

    static async Task Settled()
    {
        await Task.Delay(100);
        for (int i = 0; i < 60 && Stack.IsMoving; i++)
        {
            await Task.Delay(50);
        }

        await Frames();
    }

    /// <summary>
    /// A finger that lands and moves right until the screen has gone a part of the width. A swipe begins once the finger has gone
    /// 15 points from the edge, or 30 elsewhere, and the screen counts from there: it goes just under that first.
    /// </summary>
    static async Task Swipe(float x, float y, float part)
    {
        Land(x, y);
        s_from = x + (x < 20 ? 14 : 29);
        Move(s_from, y);
        x = s_from;
        for (int i = 1; i <= 20; i++)
        {
            await Task.Delay(8);
            Move(x + (part * Width * i / 20), y);
        }

        await Frames();
    }

    /// <summary>A finger that lands, strays to the right and lifts.</summary>
    static async Task Tap(float x, float y, float straying)
    {
        Land(x, y);
        for (int i = 1; i <= 4; i++)
        {
            await Task.Delay(8);
            Move(x + (straying * i / 4), y);
        }

        PhoneCheck.Window.Dispatch(new MouseUpEvent(new Point(x + straying, y), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
    }

    static float s_from;

    static void Land(float x, float y) =>
        PhoneCheck.Window.Dispatch(new MouseDownEvent(new Point(x, y), MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });

    static void Move(float x, float y) =>
        PhoneCheck.Window.Dispatch(new MouseMoveEvent(new Point(x, y), Modifiers.None, PointerKind.Touch) { PointerId = 1 });

    /// <summary>The finger lifts, while it moves on toward the end or at rest.</summary>
    static async Task Lift(float part, float y, bool back)
    {
        float x = s_from + (part * Width);
        for (int i = 1; back && i <= 4; i++)
        {
            await Task.Delay(8);
            Move(x += 6, y);
        }

        PhoneCheck.Window.Dispatch(new MouseUpEvent(new Point(x, y), MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
    }
}
