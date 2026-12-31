using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>Which edges of the window what is being built reaches, and what bars around it cover of them: a tab bar the bottom, a sheet nothing of the top.</summary>
/// <param name="Edges">The edges of the window it reaches.</param>
/// <param name="More">What the bars around it cover beyond the system's own.</param>
internal sealed record BarRoom(SafeAreaEdges Edges, Func<Edges>? More)
{
    public const SafeAreaEdges Around = SafeAreaEdges.Vertical | SafeAreaEdges.Horizontal;

    public static readonly Context<BarRoom> Current = new(new(Around, null));

    /// <summary>What a page lies on unless it has a color of its own, for a sheet; <see langword="null"/> for the theme's background.</summary>
    public Func<Theme, Rgba>? Ground { get; init; }

    /// <summary>From the bottom of what the bars are in to a row of glass there, where that isn't the window's.</summary>
    public Func<float>? Floor { get; init; }

    /// <summary>Whether a page here scrolls: in a sheet that can grow a finger makes it grow first.</summary>
    public Func<bool>? Scrolls { get; init; }

    /// <summary>How far what is at the bottom goes with an edge that moves, as a sheet's does while a finger has it.</summary>
    public Func<float>? Sinks { get; init; }

    /// <summary>How wide what lies in the middle of the bar at the top is, read as a signal: an iPad's tabs.</summary>
    public Func<float>? Middle { get; init; }

    /// <summary>How much of a tab's first page's end of the bar at the top is taken, read as a signal: by an iPad's search field.</summary>
    public Func<float>? AtEnd { get; init; }

    /// <summary>What all the bars around cover beyond the system's own, read as a signal.</summary>
    public Edges Covered => More?.Invoke() ?? Iodine.CSUI.Edges.Zero;

    /// <summary>Keeps a bar's node clear along some of its edges.</summary>
    /// <remarks>With <see cref="SafeAreaEdges.RowCorners"/> it keeps clear of the controls an iPad's window has at one end, not of
    /// the display's corners, which UIKit's bars leave to their own margin.</remarks>
    public Node Clear(Node node, SafeAreaEdges edges)
    {
        node.SafeArea(edges & Edges & ~SafeAreaEdges.RowCorners);
        bool corners = (edges & SafeAreaEdges.RowCorners) != 0;
        return More is null && !corners ? node : node.MoreSafeArea(() =>
        {
            var e = Covered;
            float left = (edges & SafeAreaEdges.Left) != 0 ? e.Left : 0, right = (edges & SafeAreaEdges.Right) != 0 ? e.Right : 0;
            if (corners && node.WindowBounds().Insets is { SafeArea: var safe, RowCorners: var row } && MathF.Min(row.Left, row.Right) is var both)
            {
                left += (Edges & SafeAreaEdges.Left) != 0 ? MathF.Max(0, row.Left - both - safe.Left) : 0;
                right += (Edges & SafeAreaEdges.Right) != 0 ? MathF.Max(0, row.Right - both - safe.Right) : 0;
            }

            return new((edges & SafeAreaEdges.Top) != 0 ? e.Top : 0, right, (edges & SafeAreaEdges.Bottom) != 0 ? e.Bottom : 0, left);
        });
    }

    /// <summary>From the bottom of the window to a row of glass there: 28 points above an iPhone's home indicator, which is where its corners leave room.</summary>
    public float Below(Node bar, Func<bool>? rises = null)
    {
        if (Floor is { } floor)
        {
            return floor();
        }

        var insets = bar.WindowBounds().Insets;
        float keyboard = rises is null || rises() ? insets.Keyboard : 0;
        if ((Edges & SafeAreaEdges.Bottom) == 0)
        {
            return 16 + Covered.Bottom;
        }

        float rest = insets.SafeArea.Bottom, bars = Covered.Bottom;
        return Math.Max(keyboard > 0 ? keyboard + 8 : 0, bars > 0 ? rest + bars + 6 : rest > 0 ? Math.Max(8, rest - 6) : 16);
    }
}

/// <summary>What of the bars is being built: buttons are a little larger in a toolbar than at the top.</summary>
internal sealed class BarParts(bool toolbar, PageBar? page = null)
{
    public static readonly Context<BarParts?> Current = new(null);

    public bool Toolbar => toolbar;

    public PageBar? Page => page;

    /// <summary>How high its glass is, from the glass to a button, and what a button leaves beside a picture and beside words.</summary>
    public float Height => toolbar ? 48 : 44;

    public float Inset => toolbar ? 5 : 4;

    public float BesidePicture => toolbar ? 9 : 6;

    public float BesideWords => toolbar ? 11 : 12;

    public float Between => toolbar ? 14 : 16;

    /// <summary>The groups that have their glass already, and the spacers.</summary>
    public readonly HashSet<Node> Grouped = [], Spacers = [];

    /// <summary>The main buttons, whose glass is tinted.</summary>
    public readonly Dictionary<Node, Func<bool>?> Prominent = [];

    /// <summary>Buttons with a picture alone, which stand in a circle when nothing is beside them.</summary>
    public readonly HashSet<Node> Pictures = [];
}

/// <summary>The bars around the pages of a stack, which don't move with them.</summary>
internal sealed class BarHost(ScreenStack stack)
{
    public static readonly Context<BarHost?> Current = new(null);

    public ScreenStack Stack => stack;

    public readonly Signal<PageBar[]> Pages = Signal<PageBar[]>([]);
}

/// <summary>A page and its part of the bars.</summary>
internal sealed class PageBar
{
    readonly BarHost? _host;
    Animated<float>? _small;

    public PageBar(IosBar bar, BarHost? host, Screen? screen, BarRoom room) => (Bar, _host, Screen, Room) = (bar, host, screen, room);

    public IosBar Bar { get; }

    public Screen? Screen { get; }

    public BarRoom Room { get; }

    /// <summary>What scrolls in the page.</summary>
    public Node Scroller { get; private set; }

    /// <summary>The pull that loads the page again, if it can be.</summary>
    public PagePull? Pull { get; private set; }

    /// <summary>The button that closes the page, if its bars have one, and what it does.</summary>
    public (Node Button, Action? Press) Close { get; set; }

    /// <summary>What a page that is loading has above its content.</summary>
    public float Above => Pull?.Room ?? 0;

    /// <summary>What the page is filled with: a list in it says, as UIKit's gray goes on above and below its rows.</summary>
    public readonly Signal<Func<Theme, Rgba>?> Ground = Signal<Func<Theme, Rgba>?>(null);

    public static readonly Context<PageBar?> Current = new(null);

    /// <summary>The page's color.</summary>
    public Rgba Color(Theme theme) => Ground.Value is { } ground ? ground(theme) : theme.Background;

    /// <summary>What the page is filled with: nothing on a sheet that has its own.</summary>
    public Rgba Fill(Theme theme) => Ground.Value is null && Room.Ground is { } under ? under(theme) : Color(theme);

    public string Title => Bar.Title?.Invoke() ?? Screen?.Title ?? "";

    /// <summary>UIKit's spring for the small title and the edge under the bar, read from its layers: critically damped, 18 a second.</summary>
    static readonly SpringOptions Rise = new(324, 36, 1, 0.002f);

    /// <summary>From here on the page's scroll view is known: the small title and the edge follow it.</summary>
    public void Follow(Node scroller)
    {
        Scroller = scroller;
        Pull = Bar.Refresh is { } work ? new(scroller, work) : null;
        _small = Motion.Follow(() => scroller.ScrollState().Offset.Y > Above + (Bar.Large ? Ios.LargeZone(Bar) - 0.5f : 0.5f) ? 1 : 0, Rise);
    }

    /// <summary>How much of the edge shows under the bar: none while the page is at its top.</summary>
    public float Edge => Math.Clamp(_small?.Value ?? 0, 0, 1);

    /// <summary>How much of the small title shows: all of it where there is no large one.</summary>
    public float Small => Bar.Large ? Edge : 1;

    /// <summary>How much of the page's part of the bars there is: all, none, or something between while pages move.</summary>
    public float Weight
    {
        get
        {
            if (_host is not { Stack: var stack } || Screen is not { } screen)
            {
                return 1;
            }

            return stack.Behind is not { } behind ? stack.Front == screen ? 1 : 0
                : stack.Front == screen ? stack.Cover
                : behind == screen ? 1 - stack.Cover : 0;
        }
    }

    /// <summary>Whether the page is the one that is there or is coming. What the bars have of another can't be pressed, reached or read.</summary>
    public bool Stays => _host is not { Stack: var stack } || Screen is null || (stack.Arriving ?? stack.Front) == Screen;

    /// <summary>The same as UIKit fades it: what goes is gone before what comes is there, so that two pieces of glass in one place don't mix.</summary>
    public float Shown => Shows(Weight);

    public static float Shows(float weight)
    {
        float t = Math.Clamp((weight - 0.25f) / 0.75f, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
