using Iodine.CSUI;
using static Iodine.CSUI.UI;

using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>What a tab bar at the bottom covers above the home indicator, and how high its glass is.</summary>
    const float TabRoom = 49, TabHeight = 62, SmallTab = 48;

    /// <summary>How wide a tab is where there is room for all, and from the bar's end to the first.</summary>
    const float TabPitch = 86, TabPad = 8;

    const float SidebarWidth = 280;

    /// <summary>The bar's shrinking, and its coming back. UIKit shrinks it only under a finger, so this is the spring of its other bars.</summary>
    static readonly SpringOptions TabShrinks = new(324, 36, 1, 0.002f);

    /// <summary>Whether a window has the room that UIKit calls regular: an iPad's, unless it shares the screen with others.</summary>
    static bool IsRoomy(Bounds box) => box.Width >= 600 && box.Height >= 500;

    /// <summary>From a bar's side to its glass: less in a roomy window, where UIKit's bars stand ten points in.</summary>
    static float SideOfBar(Node bar) => bar.WindowBounds().Window is var window && IsRoomy(new(0, 0, window.Width, window.Height)) ? 10 : BarSide;

    /// <summary>From a page's side to what is on it: UIKit leaves more where there is more.</summary>
    static float SideOf(Node page) => page.BoundsIn(page).Width >= 600 ? 20 : BarSide;

    /// <summary>Builds the parts of an app and the bar that chooses between them, as a <c>UITabBarController</c> does.</summary>
    /// <remarks>
    /// <para>On an iPhone the bar floats at the bottom. A finger can slide over it, and chooses the tab it lets go of. In a wide
    /// window, such as an iPad's, it is at the top, between the page's own buttons, and may have a sidebar in its place.</para>
    /// <para>Each tab keeps what it shows, how far it is scrolled and the path of its stack while others are chosen. Pressing the
    /// chosen tab goes back to its stack's root, and at the root to its page's top.</para>
    /// <para>It fills what it is in, up to the window's edges: turn the root's own insets off with
    /// <c>.SafeArea(SafeAreaEdges.None)</c>.</para>
    /// </remarks>
    /// <param name="tabs">The tabs, and which is chosen.</param>
    /// <returns>The node that holds the pages and the bar.</returns>
    public static Node Tabs(IosTabs tabs)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        var root = Font(Div().SizeFull().Relative().OverflowHidden(), IosTextStyle.Body);
        var set = new TabSet(tabs, root, BarRoom.Current.Value);
        if (TabPage.Current.Value is { } around)
        {
            around.Tabs.Value = () => tabs.Chosen.Value is >= 0 and var i && i < set.Pages.Length ? set.Pages[i] : null;
        }

        var list = set.List;
        for (int i = 0; i < set.Pages.Length; i++)
        {
            int at = i;
            var built = Signal(false);
            Effect(() => built.Value |= tabs.Chosen.Value == at);
            var content = at < tabs.Tabs.Length ? tabs.Tabs[at].Content : tabs.Search!.Content;
            Node panel = default;
            list.Panel(root, at, () => panel = Div().Absolute().Top(0).Left(0).Right(0).Bottom(0).Show(() => built.Value,
                () => Provide(BarRoom.Current, set.Room, () => Provide(TabPage.Current, set.Pages[at], content))), keepMounted: true);
            panel.TabStop(false);
        }

        root.Show(() => set.Wide.Value, () => TopTabs(set), () => BottomTabs(set));
        return list.Root(tabs.Sidebar ? root.Show(() => set.Wide.Value, () => TabSidebar(set)) : root);
    }

    /// <summary>The bar at the bottom: glass with the tabs, which shrinks to the chosen one, and the search apart from it.</summary>
    static Node BottomTabs(TabSet set)
    {
        var tabs = set.Tabs;
        int count = tabs.Tabs.Length;
        bool searches = tabs.Search is not null;
        var tiny = Signal(false);
        var small = Motion.Follow(() => tiny.Value || set.Searching ? 1 : 0, TabShrinks);
        var search = Motion.Follow(() => set.Searching ? 1 : 0, TabShrinks);
        var under = Signal(-1);
        int Shown() => under.Value >= 0 ? under.Value : set.Last.Value;

        var row = set.List.List(Div().Relative().WFull().H(TabHeight).FlexNone());
        float All() => row.BoundsIn(row).Width;
        float Full() => searches ? Math.Max(0, All() - 42 - TabHeight - 8) : Math.Min(All() - 42, 2 * TabPad + TabPitch * count);
        float Lerp(float from, float to) => float.Lerp(from, to, small.Value);

        var at = Motion.Follow(() => Shown(), Motion.Slide);
        int onward = Mirrored ? -1 : 1;
        float pad = searches ? 9 : TabPad;
        float Pitch() => (Full() - 2 * pad) / count;
        var bar = Div().Absolute().Top(0).Start(0).H(TabHeight).W(() => Full()).Px(pad).FlexRow()
            .Opacity(() => Math.Clamp(1 - 3 * small.Value, 0, 1)).Hidden(() => small.Value > 0.34f);
        var held = Motion.Held(bar, null);
        var lifted = Motion.Follow(() => held.Value && !Preferences.ReduceMotion ? 1 : 0, Motion.Slide);
        bar.Child(Capsule(Div().Absolute().Top(4).Start(pad - 4).H(TabHeight - 8).W(() => Pitch() + 8)).Bg(ChosenTab)
            .Transform(() =>
            {
                float width = Pitch() + 8, up = lifted.Value;
                var moved = Transform.Translate(onward * at.Value * Pitch(), 0);
                return up == 0 || width <= 8 ? moved : Transform.Scale(1 + up * 8 / width, 1 + up * 4 / (TabHeight - 8)).Then(moved);
            }));
        for (int i = 0; i < count; i++)
        {
            int index = i;
            var tab = tabs.Tabs[i];
            bool On() => Shown() == index;
            var cell = Div().Relative().Flex1().H(TabHeight).TextColor(t => On() ? t.Accent : t.Text).Children(
                Div().Absolute().Top(10.7f).Left(0).Right(0).FlexRow().JustifyCenter().Child(TabPicture(tab, On)),
                Div().Absolute().Top(39).Left(0).Right(0).FlexRow().JustifyCenter()
                    .Child(Text(tab.Title).FixedTextSize().TextSize(10).Leading(1.2f).Tracking(TextSizes.Tracking(10)).NoWrap()
                        .State(NodeStates.Selected, On).Medium().When(NodeStates.Selected, static s => s.SemiBold())));
            if (tab.Badge is { } badge)
            {
                cell.Child(Div().Absolute().Top(6).Left(0).Right(0).FlexRow().JustifyCenter().Child(Div().Relative().W(0).H(19).Child(Badge(badge).Absolute().Top(0).Start(8.67f))));
            }

            bar.Child(set.Item(set.List, cell, index));
        }

        bar.OnPan(e =>
        {
            if (e.Phase is PanPhase.Began or PanPhase.Changed)
            {
                int now = Untrack(() => (int)MathF.Floor((e.LocalPosition.X - pad) / Math.Max(1, Pitch())));
                now = Math.Clamp(onward < 0 ? count - 1 - now : now, 0, count - 1);
                if (now != Untrack(Shown))
                {
                    Haptics.Answer(e.Pointer, Haptic.Selection);
                }

                under.Value = now;
                return true;
            }

            int chosen = under.Peek();
            if (e.Phase == PanPhase.Ended && chosen >= 0)
            {
                tabs.Chosen.Value = chosen;
            }

            under.Value = -1;
            return true;
        }, Orientation.Horizontal);

        var one = Div().Absolute().Top(0).Start(0).Size(SmallTab).FlexRow().ItemsCenter().JustifyCenter().Role(Role.Button)
            .Label(() => tabs.Tabs[set.Last.Value].Title()).Opacity(() => Math.Clamp((small.Value - 0.5f) * 2, 0, 1)).Hidden(() => small.Value < 0.5f)
            .TextColor(t => set.Searching ? t.Text : t.Accent)
            .OnClick(_ =>
            {
                tiny.Value = false;
                tabs.Chosen.Value = set.Last.Peek();
            });
        for (int i = 0; i < count; i++)
        {
            int index = i;
            one.Child(TabPicture(tabs.Tabs[i], () => !set.Searching).Hidden(() => set.Last.Value != index));
        }

        row.Child(Capsule(Div().Absolute()).Glass(Iodine.CSUI.Glass.Regular with { Interactive = true })
            .Bind(() => Lerp((All() - (searches ? Full() + TabHeight + 8 : Full())) / 2, 28), static (n, x) => n.Start(x)).Bind(() => Lerp(0, 7), static (n, y) => n.Bottom(y)).W(() => Lerp(Full(), SmallTab)).H(() => Lerp(TabHeight, SmallTab))
            .Children(bar, one));

        if (tabs.Search is { } find)
        {
            var active = Signal(false);
            float Taken() => All() - 28 - SmallTab - BarGap - 28 - (active.Value ? SmallTab + 8 : 0);
            var open = set.List.Tab(Div().SizeFull().FlexRow().ItemsCenter().JustifyCenter().Label(find.Placeholder ?? IosStrings.Search).HitOutset(4, 0), count)
                .Child(Directed(ScreenGlyphs.Search, 21)).Opacity(() => Math.Clamp(1 - 3 * search.Value, 0, 1)).Hidden(() => search.Value > 0.34f);
            row.Child(Capsule(Div().Absolute()).Glass(Iodine.CSUI.Glass.Regular with { Interactive = true })
                .Bind(() => Lerp(21, active.Value ? 28 + SmallTab + 8 : 28), static (n, x) => n.End(x)).Bind(() => Lerp(0, 7), static (n, y) => n.Bottom(y)).H(() => Lerp(TabHeight, SmallTab))
                .W(() => float.Lerp(Lerp(TabHeight, SmallTab), Taken(), search.Value))
                .Children(open, Plain(SearchField(find.Text, find.Placeholder ?? IosStrings.Search)).Absolute().Top(0).Start(0).H(SmallTab).W(() => Taken())
                    .Opacity(() => Math.Clamp((search.Value - 0.5f) * 2, 0, 1)).Hidden(() => search.Value < 0.5f).Also(field => Focuses(field, active))));
            row.Child(GivesUp(find.Text, active, () => set.Front?.Scroller ?? default).Absolute().End(28).Bottom(7).Hidden(() => !(set.Searching && active.Value)));
        }

        var floor = Div().Absolute().Left(0).Right(0);
        set.Around.Clear(floor, SafeAreaEdges.Horizontal).Child(row).Bind(() => set.Around.Below(floor, () => set.Searching) - 7, static (n, y) => n.Bottom(y));
        if (tabs.Minimizes)
        {
            Shrinks(set, tiny);
        }

        return floor;
    }

    /// <summary>The capsule under the chosen tab: UIKit darkens the glass there in both modes.</summary>
    static Rgba ChosenTab(Theme theme) => Rgba.Black.WithAlpha(theme.IsDark ? IosColors.Strong ? 0.42f : 0.27f : IosColors.Strong ? 0.18f : 0.11f);

    static Node TabPicture(IosTab tab, Func<bool> on)
    {
        var node = Div().FlexNone().Size(26).AccessibilityHidden();
        return tab.ChosenIcon is not { } chosen ? node.Child(Svg(tab.Icon).SizeFull())
            : node.Children(Svg(tab.Icon).SizeFull().Hidden(on), Svg(chosen).SizeFull().Hidden(() => !on()));
    }

    /// <summary>A search field without its own glass, for what lies on some already.</summary>
    static Node Plain(Node field) => field.Glass(static () => null);

    static void Focuses(Node field, Signal<bool> active) => field.FirstChild.NextSibling.OnFocus(on => active.Value = on);

    static Node Also(this Node node, Action<Node> then)
    {
        then(node);
        return node;
    }

    /// <summary>The round button beside a field at the bottom that gives up the search, and with it the keyboard.</summary>
    static Node GivesUp(Signal<string> text, Signal<bool> active, Func<Node> to) =>
        Capsule(Div().FlexNone().Size(SmallTab)).FlexRow().ItemsCenter().JustifyCenter().TextColor(static t => t.Text).Glass(Iodine.CSUI.Glass.Regular with { Interactive = true })
            .Role(Role.Button).Label(static () => IosStrings.Cancel).KeepsFocus()
            .OnClick(_ =>
            {
                text.Value = "";
                active.Value = false;
                if (to() is { IsAlive: true } page)
                {
                    page.Focus();
                }
            })
            .Child(Directed(ScreenGlyphs.Cross, 16));

    /// <summary>Shrinks the bar as the page of the chosen tab scrolls on, and brings it back as it scrolls back.</summary>
    static void Shrinks(TabSet set, Signal<bool> tiny)
    {
        const float on = 20, back = 8;
        PageBar? last = null;
        float from = 0;
        Effect(() =>
        {
            var page = set.Front;
            float at = page?.Scroller.ScrollState().Offset.Y ?? 0;
            if (page != last || at <= 0)
            {
                (last, from) = (page, at);
                tiny.Value = false;
                return;
            }

            bool now = Untrack(() => tiny.Value);
            from = now ? Math.Max(from, at) : Math.Min(from, at);
            if (now ? at < from - back : at > from + on)
            {
                from = at;
                tiny.Value = !now;
            }
        });
    }

    /// <summary>The bar at the top of a wide window: the tabs' words on glass, in the middle of the page's own bar.</summary>
    static Node TopTabs(TabSet set)
    {
        var tabs = set.Tabs;
        int count = tabs.Tabs.Length;
        var glass = Capsule(Div().FlexRow().ItemsCenter().FlexNone().H(BarGlass).Px(4)).Glass(Iodine.CSUI.Glass.Regular with { Interactive = true });
        if (tabs.Sidebar)
        {
            glass.Child(SidebarButton(set).W(56).H(36));
        }

        var list = set.List.List(Div().Relative().FlexRow().ItemsCenter().FlexNone().H(BarGlass));
        list.Child(set.List.Indicator(Capsule(Div().Top(4).H(36)).Bg(ChosenTab).Transition(StyleProps.Transform | StyleProps.Width, 250, Motion.Arrive)));
        for (int i = 0; i < count; i++)
        {
            var tab = tabs.Tabs[i];
            int index = i;
            bool On() => tabs.Chosen.Value == index;
            var cell = Capsule(Div().Relative().FlexNone().H(36).Px(16).FlexRow().ItemsCenter().JustifyCenter().TextColor(t => On() ? t.Accent : t.Text)).HitOutset(0, 4)
                .Child(InBar(Text(tab.Title), IosTextStyle.Body).NoWrap().State(NodeStates.Selected, On).Medium().When(NodeStates.Selected, static s => s.SemiBold()));
            if (tab.Badge is { } badge)
            {
                cell.Child(Badge(badge).Absolute().Top(-2).End(-3));
            }

            list.Child(set.Item(set.List, cell, index));
        }

        if (tabs.Search is { } find)
        {
            list.Child(set.List.Tab(Capsule(Div().FlexNone().W(48.5f).H(36).FlexRow().ItemsCenter().JustifyCenter()).HitOutset(0, 4)
                .TextColor(t => set.Searching ? t.Accent : t.Text).Label(find.Placeholder ?? IosStrings.Search).Child(Directed(ScreenGlyphs.Search, 19)), count));
        }

        set.Middle.Value = glass.Child(list);
        var row = Div().Relative().WFull().H(BarHeight).FlexRow().ItemsStart().JustifyCenter().Child(glass.Hidden(() => set.HasSidebar));
        if (tabs.Search is { } search)
        {
            float Beside() => (row.BoundsIn(row).Width - (set.HasSidebar ? 0 : glass.BoundsIn(row).Width)) / 2 - 20 - BarGap;
            row.Child(SearchField(search.Text, search.Placeholder ?? IosStrings.Search).W(() => Math.Clamp(Beside(), 120, 240)).H(BarGlass).Absolute().Top(0).End(20).Hidden(() => !set.Searching));
        }

        return set.Around.Clear(Div().Absolute().Top(0).Left(0).Right(0), SafeAreaEdges.Top | SafeAreaEdges.Horizontal).Child(row);
    }

    static Node SidebarButton(TabSet set) => Capsule(Div().FlexNone().FlexRow().ItemsCenter().JustifyCenter()).TextColor(static t => t.Text).Role(Role.Button)
        .Label(static () => IosStrings.Sidebar).Expanded(() => set.Tabs.SidebarOpen.Value).OnClick(_ => set.Tabs.SidebarOpen.Value = !set.Tabs.SidebarOpen.Peek())
        .Child(Directed(ScreenGlyphs.Sidebar, 24));

    /// <summary>An iPad's sidebar: the tabs one under another on glass as high as the window. In a window too narrow for it and a page it lies over the page.</summary>
    static Node TabSidebar(TabSet set)
    {
        var tabs = set.Tabs;
        int count = tabs.Tabs.Length;
        var open = Motion.Follow(() => tabs.SidebarOpen.Value ? 1 : 0, TabShrinks);
        var list = new HL.Tabs<int>(tabs.Chosen) { Orientation = Orientation.Vertical };
        var rows = list.List(Div().FlexCol().FlexNone().Pt(9).Ps(20).Pe(16));
        for (int i = 0; i <= count; i++)
        {
            int index = i;
            if (i == count && tabs.Search is null)
            {
                break;
            }

            bool On() => tabs.Chosen.Value == index;
            var tab = i < count ? tabs.Tabs[i] : null;
            var row = Capsule(Div().FlexRow().ItemsCenter().FlexNone().MinH(static () => Math.Max(44, TextSizes.Height(IosTextStyle.Body, Preferences.TextScale) + 14)).Px(16))
                .Bg(t => On() ? t.Accent : Rgba.Transparent).TextColor(t => On() ? t.TextOnAccent : t.Text);
            row.Child(Div().FlexNone().W(26).Me(12).TextColor(t => On() ? t.TextOnAccent : t.Accent)
                .Child(tab is null ? Svg(ScreenGlyphs.Search).Size(20).M(3).AccessibilityHidden() : TabPicture(tab, On)));
            row.Child((tab is null ? Text(tabs.Search!.Placeholder ?? IosStrings.Search) : Text(tab.Title)).Flex1().Truncate().State(NodeStates.Selected, On).When(NodeStates.Selected, static s => s.Medium()));
            if (tab?.Badge is { } badge)
            {
                row.Child(Text(badge).FlexNone().TextColor(t => On() ? t.TextOnAccent : IosColors.SecondaryLabel(t)).AccessibilityHidden());
            }

            rows.Child(tab is null ? list.Tab(row, index) : set.Item(list, row, index));
        }

        var panel = Div().Absolute().Top(0).Bottom(0).Start(0).W(SidebarWidth).Glass().FlexCol()
            .Transform(() => Transform.Translate((Mirrored ? 1 : -1) * (1 - open.Value) * SidebarWidth, 0));
        set.Around.Clear(panel, SafeAreaEdges.Vertical).Children(
            Div().FlexNone().H(BarGlass).Pe(16).FlexRow().JustifyEnd().Child(SidebarButton(set).Size(BarGlass)),
            Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Child(rows));
        return Div().Absolute().Top(0).Left(0).Right(0).Bottom(0).Hidden(() => open.Value <= 0).Children(
            Div().Absolute().Top(0).Left(0).Right(0).Bottom(0).Bg(Rgba.Black.WithAlpha(0.2f)).Opacity(() => Math.Clamp(open.Value, 0, 1)).Hidden(() => set.IsTiled)
                .AccessibilityHidden().OnClick(_ => tabs.SidebarOpen.Value = false),
            panel);
    }

    /// <summary>What the two bars and the sidebar have in common.</summary>
    sealed class TabSet
    {
        public TabSet(IosTabs tabs, Node root, BarRoom around)
        {
            (Tabs, Around) = (tabs, around);
            List = new(tabs.Chosen);
            Pages = new TabPage[tabs.Tabs.Length + (tabs.Search is null ? 0 : 1)];
            for (int i = 0; i < Pages.Length; i++)
            {
                Pages[i] = new();
            }

            Last = Signal(0);
            Effect(() =>
            {
                if (tabs.Chosen.Value is >= 0 and var i && i < tabs.Tabs.Length)
                {
                    Last.Value = i;
                }
            });
            Wide = Memo(() => IsRoomy(root.BoundsIn(root)));
            _tiled = Memo(() => root.BoundsIn(root).Width >= 1000);
            bool mirrored = Mirrored;
            Room = new BarRoom(around.Edges, () =>
            {
                var e = around.Covered;
                float side = HasSidebar && IsTiled ? SidebarWidth : 0;
                return !Wide.Value ? new(e.Top, e.Right, e.Bottom + TabRoom, e.Left) : new(e.Top, e.Right + (mirrored ? side : 0), e.Bottom, e.Left + (mirrored ? 0 : side));
            })
            {
                Middle = () => Wide.Value && !HasSidebar && Middle.Value is { IsAlive: true } bar ? bar.BoundsIn(bar).Width : 0,
            };
        }

        readonly Memo<bool> _tiled;

        public IosTabs Tabs { get; }

        public HL.Tabs<int> List { get; }

        /// <summary>The room around the tabs, and the room they leave a page.</summary>
        public BarRoom Around { get; }

        public BarRoom Room { get; }

        public TabPage[] Pages { get; }

        /// <summary>The last tab chosen that isn't the search.</summary>
        public Signal<int> Last { get; }

        /// <summary>Whether the bar is at the top.</summary>
        public Memo<bool> Wide { get; }

        /// <summary>The bar at the top while there is one.</summary>
        public Signal<Node> Middle { get; } = Signal<Node>(default);

        public bool Searching => Tabs.Chosen.Value >= Tabs.Tabs.Length;

        public bool HasSidebar => Tabs.Sidebar && Tabs.SidebarOpen.Value;

        /// <summary>Whether the window has room for the sidebar beside a page.</summary>
        public bool IsTiled => _tiled.Value;

        /// <summary>The page that shows.</summary>
        public PageBar? Front => Tabs.Chosen.Value is >= 0 and var i && i < Pages.Length ? Pages[i].Front : null;

        /// <summary>Makes a node a tab: pressing it while it is chosen goes back in it, or up.</summary>
        public Node Item(HL.Tabs<int> list, Node node, int index)
        {
            var tab = Tabs.Tabs[index];
            list.Tab(node, index).OnClick(e =>
            {
                if (Tabs.Chosen.Peek() == index)
                {
                    Pages[index].Again(ChangeDetails.From(e));
                }
            });
            return node.Label(tab.Badge is not { } badge ? tab.Title : () => badge() is { Length: > 0 } says ? $"{tab.Title()}, {says}" : tab.Title());
        }
    }
}

/// <summary>What a tab shows, once it has been built.</summary>
internal sealed class TabPage
{
    public static readonly Context<TabPage?> Current = new(null);

    /// <summary>The bars of its stack of screens, or its page by itself.</summary>
    public readonly Signal<BarHost?> Host = Signal<BarHost?>(null);

    public readonly Signal<PageBar?> Page = Signal<PageBar?>(null);

    /// <summary>If it has tabs of its own, what the chosen one shows.</summary>
    public readonly Signal<Func<TabPage?>?> Tabs = Signal<Func<TabPage?>?>(null);

    public PageBar? Front
    {
        get
        {
            if (Tabs.Value is { } tabs)
            {
                return tabs()?.Front;
            }

            if (Host.Value is not { } host)
            {
                return Page.Value;
            }

            foreach (var page in host.Pages.Value)
            {
                if (page.Screen == host.Stack.Front)
                {
                    return page;
                }
            }

            return null;
        }
    }

    /// <summary>Escape, or VoiceOver's scrub: presses the button that closes the page, or goes back from it. Returns whether there was either.</summary>
    public bool Escape(ChangeDetails details)
    {
        if (Tabs.Peek() is { } tabs)
        {
            return Untrack(tabs)?.Escape(details) ?? false;
        }

        if (Untrack(() => Front)?.Close is { Press: { } press, Button: { IsAlive: true } button })
        {
            if (button.IsInReach())
            {
                press();
            }

            return true;
        }

        if (Host.Peek()?.Stack is not { } stack || !Untrack(() => stack.CanGoBack))
        {
            return false;
        }

        stack.GoBack(ref details);
        return true;
    }

    /// <summary>Its tab was pressed while it shows: back to the root, and from there to the top.</summary>
    public void Again(ChangeDetails details)
    {
        if (Host.Peek()?.Stack is { } stack && Untrack(() => stack.CanGoBack))
        {
            stack.GoToRoot(ref details);
        }
        else if (Untrack(() => Front) is { } page)
        {
            page.Scroller.ScrollTo(default, animate: true);
        }
    }
}
