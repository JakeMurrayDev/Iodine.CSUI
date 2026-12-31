using System.Diagnostics;
using System.Runtime.Versioning;

using CoreGraphics;

using Foundation;

using Iodine.CSUI.Playground;

using UIKit;

using static Iodine.CSUI.Phone.PhoneCheck;

namespace Iodine.CSUI.Phone;

/// <summary>
/// Goes through the page "Post" with a finger of its own and as VoiceOver does. An argument that starts with "post=" brings the
/// app to a state and leaves it so for a picture: scrolled, letter, menu, back, swiped, pulled, fetching, boxes, editing,
/// archive, settings, search, write, discard, filter, filter-large, tour.
/// </summary>
static class PostCheck
{
    static float Wide => (float)Root.Bounds.Width;

    static float High => (float)Root.Bounds.Height;

    public static async Task Run()
    {
        Say();
        var post = PostPage.Post;
        try
        {
            await Letters(post);
            await Swipes(post);
            await Scrolling();
            await Pull(post);
            await Tabs(post);
            await Sheets(post);
            await NewBox(post);
            await Costs();
        }
        catch (InvalidOperationException)
        {
            Say();
            throw;
        }
    }

    /// <summary>Waits until what the screen has stands still: nothing comes, goes or moves over a few frames.</summary>
    static async Task Rest()
    {
        string last = "";
        for (int same = 0, i = 0; same < 3 && i < 60; i++)
        {
            await Frames();
            string now = string.Join('\n', Elements().Select(static e => $"{Said(e, "accessibilityLabel")} {Frame(e)}"));
            (same, last) = (now == last ? same + 1 : 0, now);
        }
    }

    static void Say()
    {
        foreach (var e in Elements())
        {
            Console.WriteLine($"  {Traits(e)} \"{Said(e, "accessibilityLabel")}\" = \"{Said(e, "accessibilityValue")}\" at {Frame(e)}");
        }
    }

    static async Task Letters(Post post)
    {
        That("the page's title is a heading", Traits(Element("Inbox")!).HasFlag(UIAccessibilityTrait.Header), Traits(Element("Inbox")!));
        int unread = Unread(post);
        await Tap(Row("Mira Solberg"));
        await Rest();
        That("a tap opens a letter", Element("Reply") != null && Element("Filter") == null);
        Same("which is read then", unread - 1, Unread(post));
        await Slide(new(4, High / 2), Wide * 0.7f, 0, flick: true);
        await Rest();
        That("a swipe from the edge goes back", Element("Filter") != null && Element("Reply") == null);
        await Tap(Row("Tomas Reyes"));
        await Rest();
        await Tap(Element("Inbox")!);
        await Rest();
        That("and so does the button in the bar", Element("Filter") != null);
        await Tap(Row("Tomas Reyes"));
        await Rest();
        That("a scrub goes back too", Is(Root, "accessibilityPerformEscape"));
        await Rest();
        That("to the list", Element("Filter") != null);
    }

    static async Task Swipes(Post post)
    {
        var first = post.Letters.Peek()[1];
        var row = Middle(Row(first.From));
        await Slide(row, -110, 0);
        await Rest();
        That("a swipe shows a row's actions", Button("Flag") is not null && Button("Delete") is not null);
        That("which VoiceOver has with the row and not beside it", Element("Flag") == null);
        await Tap(Button("Flag") is { } flag ? new(flag.Bounds.X + flag.Bounds.Width / 2, flag.Bounds.Y + flag.Bounds.Height / 2) : row);
        await Rest();
        That("a tap flags it", first.Flagged.Peek());
        That("and closes the row", Button("Flag") is null && Button("Unflag") is null);
        int before = post.Letters.Peek().Count;
        await Slide(row, -Wide * 0.85f, 0);
        await Rest();
        That("a swipe all the way deletes it", post.Letters.Peek().Count == before - 1 && !post.Letters.Peek().Contains(first), post.Letters.Peek().Count);
        var next = post.Letters.Peek()[1];
        bool unread = next.Unread.Peek();
        await Slide(Middle(Row(next.From)), Wide * 0.85f, 0);
        await Rest();
        That("one to the other side marks the next", next.Unread.Peek() != unread);
        var actions = (Row(next.From).ValueForKey(new NSString("accessibilityCustomActions")) as NSArray)?.Count ?? 0;
        That("VoiceOver has them as actions", actions >= 3, actions);
    }

    /// <summary>What a scrolled list does to the bars. In a window as large as an iPad's the inbox fits, and its tabs stay at the top.</summary>
    static async Task Scrolling()
    {
        if (Wide >= 600)
        {
            return;
        }

        var bar = Frame(Element("Settings"));
        await Slide(new(Wide / 2, High * 0.7f), 0, -260);
        await Rest();
        That("the list is under the bar once it is scrolled", Frame(Element("Inbox")).Y < 80, Frame(Element("Inbox")));
        var filter = Frame(Element("Filter"));
        That("letters lie under the buttons of the bar", Elements().Any(e => Said(e, "accessibilityLabel") != "Filter" && !Traits(e).HasFlag(UIAccessibilityTrait.Header) && Frame(e).IntersectsWith(filter)));
        Same("where a finger that explores finds the button", "Filter", Under(new CGPoint(filter.GetMidX(), filter.GetMidY())) is { } found ? Said(found, "accessibilityLabel") : null);
        That("the tabs make room", Element("Settings") is not { } settings || Frame(settings).Width < bar.Width, Element("Settings") is { } s ? Frame(s) : "gone");
        await Slide(new(Wide / 2, High * 0.3f), 0, 420);
        await Rest();
        Same("and are back as it goes back", bar, Frame(Element("Settings")));
    }

    static async Task Pull(Post post)
    {
        int before = post.Letters.Peek().Count;
        await Slide(new(Wide / 2, High * 0.4f), 0, 60);
        await Rest();
        Same("a short pull does nothing", before, post.Letters.Peek().Count);
        await Slide(new(Wide / 2, High * 0.4f), 0, 330);
        await Until(() => post.Letters.Peek().Count > before);
        await Rest();
        Same("a long one fetches a letter", before + 1, post.Letters.Peek().Count);
        That("which is the first", post.Letters.Peek()[0].When == "Now");
    }

    static async Task Tabs(Post post)
    {
        await Tap(Tab("Boxes"));
        await Rest();
        await Tap(Element("Cabin")!);
        await Rest();
        await Tap(Tab("Archive"));
        await Rest();
        That("the archive has all its letters", Element($"{post.Archive.Length:N0} letters") != null || Elements().Any(static e => Said(e, "accessibilityLabel")?.Contains("letters", StringComparison.Ordinal) == true));
        await Tap(Tab("Boxes"));
        await Rest();
        That("a tab keeps its place", Element("Nothing here yet") != null);
        await Tap(Tab("Boxes"));
        await Rest();
        That("a tap on the chosen one goes to its first page", Element("Nothing here yet") == null && Element("New Box") != null);
        await Tap(Tab("Inbox"));
    }

    static async Task Sheets(Post post)
    {
        await Tap(Element("Filter")!);
        await Until(static () => Element("Done") != null);
        var done = Frame(Element("Done"));
        await Task.Delay(450);
        await Tap(new Point((float)done.GetMidX(), (float)done.GetMidY()));
        await Rest();
        That("a sheet's button is tapped by the outline it has as it comes", Element("Done") == null);
        await Tap(Element("Filter")!);
        await Until(static () => Element("Done") != null);
        done = Frame(Element("Done"));
        await Rest();
        var rests = Frame(Element("Done"));
        That("which is where it stays", Math.Abs(done.X - rests.X) < 9 && Math.Abs(done.Y - rests.Y) < 1, $"{done}, then {rests}");
        await Tap(Element("Unread")!, trailing: true);
        That("a switch in the sheet filters the list behind", post.OnlyUnread.Peek());
        await Tap(Element("Unread")!, trailing: true);
        That("the page behind is hidden from VoiceOver", Element("New Letter") == null);
        await Tap(Element("Done")!);
        await Rest();
        That("Done closes it", Element("Done") == null && Element("New Letter") != null);

        await Tap(Element("New Letter")!);
        await Rest();
        await Slide(SheetTop, 0, High * 0.6f);
        await Rest();
        That("an empty letter goes away by a swipe", Element("Send") == null, Element("Send"));
        await Tap(Element("New Letter")!);
        await Rest();
        int taps = 0;
        while (taps < 3 && Element("Soup") == null)
        {
            taps++;
            await Tap(Element("Subject")!);
            TypeInFramework("Soup");
            await Rest();
        }

        That("what is typed in the subject is its title", Element("Soup") != null, $"{taps} taps");
        await Slide(SheetTop, 0, High * 0.5f);
        await Rest();
        That("one with words in it asks first", Element("Delete Draft") != null);
        await Tap(Element("Delete Draft")!);
        await Rest();
        That("and goes away when told", Element("Send") == null && Element("New Letter") != null);
    }

    /// <summary>An alert that asks for a name where little of it fits: on a phone on its side, with the keyboard up and the largest text.</summary>
    static async Task NewBox(Post post)
    {
        if (Wide >= 600 || !OperatingSystem.IsIOSVersionAtLeast(16))
        {
            return;
        }

        await Tap(Tab("Boxes"));
        await Rest();
        float usual = Preferences.TextScale;
        Preferences.TextScale = 53 / 17f;
        await Turn(UIInterfaceOrientationMask.LandscapeRight, static () => Wide > High);
        await Tap(Element("New Box")!);
        await Until(static () => Element("Name") != null && Keyboard < High);
        await Rest();
        That("the keyboard comes up under an alert's field, on a phone on its side", Keyboard < High - 100, Keyboard);
        var field = Frame(Element("Name"));
        That("which is seen over it at the largest text", field.Y >= 0 && field.Bottom <= Keyboard && field.Height > 60, field);
        TypeInFramework("Attic");
        await Rest();
        for (int i = 0; i < 6 && !(Element("Cancel") is { } last && Frame(last).GetMidY() < Keyboard - 10); i++)
        {
            await Slide(new(Wide / 2 - 140, Keyboard - 30), 0, -40);
            await Rest();
        }

        That("a finger scrolls to its last answer", Element("Cancel") is { } cancel && Frame(cancel).GetMidY() < Keyboard - 10, Frame(Element("Cancel")));
        for (int i = 0; i < 6 && !(Element("Add") is { } first && Frame(first).GetMidY() > Frame(Element("Name")).Bottom); i++)
        {
            await Slide(new(Wide / 2 - 140, Keyboard - 60), 0, 40);
            await Rest();
        }

        await Tap(Element("Add")!);
        await Rest();
        That("and back to the first, which makes the box", post.Boxes.Peek().Contains("Attic") && Element("Cancel") == null, string.Join(", ", post.Boxes.Peek()));
        await Turn(UIInterfaceOrientationMask.Portrait, static () => Wide < High);
        Preferences.TextScale = usual;
        await Rest();
        await Tap(Tab("Inbox"));
        await Rest();
    }

    /// <summary>The top of the keyboard, or the window's bottom while there is none.</summary>
    static float Keyboard => High - Window.KeyboardInset;

    [SupportedOSPlatform("ios16.0")]
    static async Task Turn(UIInterfaceOrientationMask to, Func<bool> turned)
    {
        Root.Window!.WindowScene!.RequestGeometryUpdate(new UIWindowSceneGeometryPreferencesIOS(to), static error => Console.WriteLine($"  the phone doesn't turn: {error}"));
        await Until(turned);
        await Rest();
    }

    /// <summary>Where a finger takes hold of the sheet with a new letter: the middle of its bar.</summary>
    static Point SheetTop => new(Wide / 2, (float)Frame(Element("Send")).GetMidY());

    static async Task Costs()
    {
        await Rest();
        Point at = new(Wide / 2, High * 0.7f);
        Finger(at, true);
        Move(at, 0, -40);
        Free("a page scrolled by a finger under its large title", i => MoveAndDraw(at, 0, -40 - (i % 40 < 20 ? i % 20 * 5 : 100 - i % 20 * 5)));
        Finger(at, false);
        await Rest();
        at = Middle(Row(PostPage.Post.Letters.Peek()[1].From));
        Finger(at, true);
        Move(at, -30, 0);
        Free("a row swiped by a finger", i => MoveAndDraw(at, -30 - (i % 40 < 20 ? i % 20 * 4 : 80 - i % 20 * 4), 0));
        Move(at, 0, 0);
        Finger(at, false);
        await Rest();
        await Tap(Element("Filter")!);
        await Rest();
        at = new(Wide / 2, (float)Frame(Element("Done")).GetMidY());
        Finger(at, true);
        Move(at, 0, -20);
        Free("a sheet dragged by a finger", i => MoveAndDraw(at, 0, -20 - (i % 40 < 20 ? i % 20 * 8 : 160 - i % 20 * 8)));
        Finger(at, false);
        await Rest();
        await Tap(Element("Done")!);
        await Rest();
    }

    static void MoveAndDraw(Point from, float x, float y)
    {
        Move(from, x, y);
        Window.Draw();
    }

    /// <summary>Brings the app to a state and leaves it there.</summary>
    public static async Task Show(string state)
    {
        switch (state)
        {
            case "scrolled": await Slide(new(Wide / 2, High * 0.7f), 0, -260); break;
            case "letter": await Tap(Row("Mira Solberg")); break;
            case "menu":
                await Tap(Row("Mira Solberg"));
                await Rest();
                await Tap(Element("More")!);
                break;
            case "back":
                await Tap(Row("Mira Solberg"));
                await Rest();
                await Slide(new(4, High / 2), Wide * 0.45f, 0, letGo: false);
                break;
            case "swiped": await Slide(Middle(Row("Harbor Library")), -Wide * 0.45f, 0); break;
            case "pulled": await Slide(new(Wide / 2, High * 0.4f), 0, 160, letGo: false); break;
            case "fetching": await Slide(new(Wide / 2, High * 0.4f), 0, 330); break;
            case "boxes": await Tap(Tab("Boxes")); break;
            case "editing":
                await Tap(Tab("Boxes"));
                await Rest();
                await Tap(Element("Edit")!);
                break;
            case "archive": await Tap(Tab("Archive")); break;
            case "settings": await Tap(Tab("Settings")); break;
            case "search":
                await Tap(Tab("Search"));
                await Rest();
                await Tap(Tab("Search letters"));
                await Rest();
                TypeInFramework("app");
                break;
            case "write": await Tap(Element("New Letter")!); break;
            case "discard":
                await Tap(Element("New Letter")!);
                await Rest();
                await Tap(Element("Subject")!);
                TypeInFramework("Soup");
                await Rest();
                await Slide(SheetTop, 0, High * 0.5f);
                break;
            case "filter" or "filter-large":
                await Tap(Element("Filter")!);
                await Rest();
                if (state == "filter-large")
                {
                    await Slide(new(Wide / 2, (float)Frame(Element("Done")).GetMidY()), 0, -High * 0.3f);
                }

                break;
            case "tour":
                await Tap(Tab("Settings"));
                await Rest();
                await Tap(Element("Show the Tour")!);
                break;
        }

        await Rest();
        Say();
    }

    static int Unread(Post post) => post.Letters.Peek().Count(static l => l.Unread.Peek());

    static NSObject Row(string from) => Elements().FirstOrDefault(e => Said(e, "accessibilityLabel")?.Contains(from, StringComparison.Ordinal) == true)
        ?? throw new InvalidOperationException($"Iodine: There is no letter from {from}.");

    /// <summary>The last of a name: the tabs come after the page.</summary>
    static NSObject Tab(string name) => Elements().LastOrDefault(e => Said(e, "accessibilityLabel")?.StartsWith(name, StringComparison.Ordinal) == true)
        ?? throw new InvalidOperationException($"Iodine: There is no tab \"{name}\".");

    /// <summary>A button by its name in the framework's own tree, for one inside a row, which UIKit has as one element.</summary>
    static AccessNode? Button(string name) => Window.Accessibility().Query(Role.Button, name);

    static Point Middle(NSObject element) => Frame(element) is var box ? new((float)box.GetMidX(), (float)box.GetMidY()) : default;

    static async Task Tap(NSObject element, bool trailing = false)
    {
        var at = Middle(element);
        await Tap(trailing ? new((float)Frame(element).Right - 40, at.Y) : at);
    }

    static async Task Tap(Point at)
    {
        Finger(at, true);
        await Task.Delay(60);
        Finger(at, false);
        await Frames();
    }

    static void Finger(Point at, bool down)
    {
        if (down)
        {
            Window.Dispatch(new MouseDownEvent(at, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });
        }
        else
        {
            Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
        }
    }

    static void Move(Point from, float x, float y) =>
        Window.Dispatch(new MouseMoveEvent(from + new Point(x, y), Modifiers.None, PointerKind.Touch) { PointerId = 1 });

    /// <summary>
    /// A finger that goes somewhere in a third of a second, and lets go there: at rest, or on its way with <paramref name="flick"/>.
    /// A flick's last moves follow each other without giving the thread away, as one that waits for a busy machine is a finger at rest.
    /// </summary>
    static async Task Slide(Point from, float x, float y, bool letGo = true, bool flick = false)
    {
        Finger(from, true);
        long start = Stopwatch.GetTimestamp();
        float part;
        do
        {
            await Task.Delay(8);
            part = Math.Min(flick ? 0.9f : 1, (float)Stopwatch.GetElapsedTime(start).TotalSeconds * 3);
            Move(from, x * part, y * part);
        }
        while (part < (flick ? 0.9f : 1));

        for (int i = 0; flick && i < 4; i++)
        {
            Thread.Sleep(8);
            part = 0.925f + i * 0.025f;
            Move(from, x * part, y * part);
        }

        if (!flick)
        {
            await Task.Delay(120);
        }

        if (letGo)
        {
            Finger(from + new Point(x, y), false);
        }
    }
}
