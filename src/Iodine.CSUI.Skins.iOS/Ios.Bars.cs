using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>The height of the bar at the top, under what the system covers, and from there to its glass.</summary>
    internal const float BarHeight = 54, BarGlass = 44;

    /// <summary>From the screen's side to the bar's glass, and between two pieces of it.</summary>
    const float BarSide = 16, BarGap = 12;

    /// <summary>UIKit's bars grow no further than the largest of the usual text sizes.</summary>
    const float LargestBars = 23 / 17f;

    static float BarScale => Math.Min(Preferences.TextScale, LargestBars);

    /// <summary>How high the large title's place is at the text size the person has.</summary>
    internal static float TitleZone => Math.Max(52, TextSizes.Height(IosTextStyle.LargeTitle, Preferences.TextScale) + (Preferences.TextScale >= LargestText ? 3.333f : 6));

    /// <summary>Builds a stack of screens with iOS's navigation bar over it, as a <c>UINavigationController</c> does.</summary>
    /// <remarks>
    /// <para>Each screen builds its content with <see cref="Page"/>, which says what the bar has for it. As screens move the bar stays:
    /// titles and buttons fade into each other, with the finger in a swipe back. The button that goes back is VoiceOver's under the
    /// title of the screen it goes to.</para>
    /// <para>The stack fills what it is in, up to the window's edges: turn the root's own insets off with
    /// <c>.SafeArea(SafeAreaEdges.None)</c>. Host popups that are to outlast a move of the screens outside it.</para>
    /// </remarks>
    /// <param name="stack">The stack, whose screens' titles are the bar's.</param>
    /// <returns>The node that holds the screens and the bars.</returns>
    public static Node NavigationStack(ScreenStack stack)
    {
        ArgumentNullException.ThrowIfNull(stack);
        var host = new BarHost(stack);
        var room = BarRoom.Current.Value;
        if (TabPage.Current.Value is { } tab)
        {
            tab.Host.Value = host;
        }

        return Div().SizeFull().Relative().OverflowHidden().Children(
            Div().Absolute().Top(0).Left(0).Right(0).OverSiblings().Children(
                room.Clear(Div().Absolute().Top(0).Start(0), SafeAreaEdges.Top | SafeAreaEdges.Horizontal | SafeAreaEdges.RowCorners).OverSiblings().Child(BackButton(stack)),
                Div().Absolute().Top(0).Left(0).Right(0).For(() => host.Pages.Value, static page => TopBar(page))),
            Provide(BarHost.Current, host, () => stack.Host(Div().Absolute().Top(0).Left(0).Right(0).Bottom(0))),
            Div().Absolute().Bottom(0).Left(0).Right(0).For(() => host.Pages.Value, static page => BottomBar(page)));
    }

    static Node BackButton(ScreenStack stack)
    {
        float Shown() => PageBar.Shows(stack.Behind is not { } behind ? Has(stack.Front) : Has(stack.Front) * stack.Cover + Has(behind) * (1 - stack.Cover));
        var button = Capsule(Div().Size(BarGlass)).FlexRow().ItemsCenter().JustifyCenter().TextColor(static t => t.Text)
            .Glass(Iodine.CSUI.Glass.Regular with { Interactive = true })
            .Child(Directed(ScreenGlyphs.Back, 17.5f * 1.05f));
        return Fading(stack.Back(button.Label(() => (stack.Arriving ?? stack.Front).Below?.Title is { Length: > 0 } title ? title : IosStrings.Back)), Shown)
            .Hidden(() => Shown() == 0).Inert(() => stack.Arriving is { Index: 0 }).Bind(() => SideOfBar(button), static (n, side) => n.Ms(side));

        static float Has(Screen screen) => screen.Index > 0 ? 1 : 0;
    }

    /// <summary>A picture that points along the way text reads, as large as it is told and growing with the bars.</summary>
    static Node Directed(SvgDocument glyph, float size)
    {
        var node = Svg(glyph).FlexNone().AccessibilityHidden().Size(() => size * TextSizes.Of(IosTextStyle.Body, BarScale) / 17);
        return Mirrored ? node.Transform(Transform.Scale(-1, 1)) : node;
    }

    /// <summary>
    /// Glass that comes and goes with a page, from a little larger than it is, as UIKit's does. It can be pressed once more than
    /// half of it is seen. Until then its place keeps a press, so that it doesn't reach the page beneath.
    /// </summary>
    static Node Fading(Node glass, Func<float> shown)
    {
        const float Grows = 8;
        glass.Inert(() => shown() < 0.5f).Opacity(shown).TransformGoal(Transform.Identity).Transform(() =>
        {
            float s = shown();
            return s >= 1 || Preferences.ReduceMotion ? Transform.Identity : Transform.Scale(1 + (1 - s) * Grows / BarGlass);
        });
        return KeepsPlace(Div().FlexNone().KeepsFocus().Child(glass));
    }

    /// <summary>A button of a bar that another takes the place of, as Edit becomes Done, leaves the keyboard's focus to that one.</summary>
    static Node KeepsPlace(Node place)
    {
        Node had = default;
        return place.OnWindowFocus(now =>
        {
            bool gone = had != default && !had.IsAlive;
            had = place.Contains(now) ? now : default;
            if (gone && !now.IsAlive)
            {
                place.FocusFirst();
            }
        });
    }

    /// <summary>Builds a page: content that scrolls under the bars, and what it has in them.</summary>
    /// <remarks>
    /// <para>In a <see cref="NavigationStack"/> each screen is a page. By itself, in a tab or a sheet, it has the same bar without a
    /// button that goes back.</para>
    /// <para>The content scrolls between the bars and under them. One that scrolls by itself, such as a list of any length, is taken as
    /// the page's scroll view. A list gives the page its gray.</para>
    /// </remarks>
    /// <param name="bar">What the page has in the bars.</param>
    /// <param name="content">Builds the content.</param>
    /// <returns>The page's node, which fills what it is in.</returns>
    public static Node Page(IosBar bar, Func<Node> content)
    {
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentNullException.ThrowIfNull(content);
        var host = BarHost.Current.Value;
        var room = BarRoom.Current.Value;
        var screen = host is null ? null : Screen.Current;
        var page = new PageBar(bar, host, screen, room);
        var held = Provide(BarHost.Current, null, () => Provide(TabPage.Current, null, () => Provide(PageBar.Current, page, content)));
        var top = Div().Absolute().Top(0).Left(0).Right(0).OverSiblings();
        var node = Font(Div().SizeFull().Relative().OverflowHidden(), IosTextStyle.Body).Bg(page.Fill).Child(top);
        bool scrolls = held.Style.Scrolls;
        var scroller = (scrolls ? held.SizeFull() : Div().SizeFull().OverflowYScroll().FlexCol()).AlwaysStretches();
        page.Follow(scroller);
        scroller.SafeArea(room.Edges | SafeAreaEdges.Keyboard).MoreSafeArea(() =>
        {
            var around = room.Covered;
            return new(around.Top + BarHeight + page.Above, around.Right, around.Bottom + (HasBottom(bar) ? BottomRoom : 0), around.Left);
        });
        scroller.Focusable().TabStop(false);
        if (room.Scrolls is { } can)
        {
            scroller.Bind(can, static (n, on) => { if (on) { n.OverflowYScroll(); } else { n.OverflowHidden(); } });
        }

        if (page.Pull is { } pull)
        {
            node.OnWindowKeyDown(e =>
            {
                if (e is not { Key: Key.R, IsRepeat: false } || e.Modifiers != ModifierKeys.Primary || !node.IsInReach())
                {
                    return false;
                }

                pull.Begin(null);
                return true;
            });
            node.Child(room.Clear(Div().Absolute().Top(0).Left(0).Right(0), SafeAreaEdges.Top).PointerPassThrough().Child(Div().Pt(BarHeight).Child(pull.Spinner())));
            if (scrolls)
            {
                scroller.Bg(Rgba.Transparent);
            }
        }

        if (!scrolls)
        {
            node.Child(scroller);
            if (Header(page) is { } header)
            {
                scroller.Child(header);
            }

            scroller.Child(held);
        }
        else if (Header(page) is { } over)
        {
            scroller.Bg(Rgba.Transparent).Pt(() => HeaderZone(bar));
            node.Child(room.Clear(Div().Absolute().Top(0).Left(0).Right(0), SafeAreaEdges.Top | SafeAreaEdges.Horizontal).PointerPassThrough(bar.Search is not { Stacked: true })
                .Transform(() => { var s = scroller.ScrollState(); return Transform.Translate(0, page.Above - s.Offset.Y - s.Past.Y); }).Child(over.Pt(BarHeight)));
            node.Child(scroller);
        }
        else
        {
            node.Child(scroller);
        }

        node.Child(TopEdge(page));
        if (host is null)
        {
            top.Child(TopBar(page));
            node.Child(BottomBar(page));
            if (TabPage.Current.Value is { } tab)
            {
                tab.Page.Value = page;
            }
        }
        else
        {
            host.Pages.Value = [.. host.Pages.Peek(), page];
            OnCleanup(() => host.Pages.Value = [.. host.Pages.Peek().Where(p => p != page)]);
        }

        return node;
    }

    static bool HasBottom(IosBar bar) => bar.Toolbar is not null || bar.Search is { Stacked: false };

    /// <summary>What the glass at the bottom takes above the home indicator, with a little air over it.</summary>
    const float BottomRoom = 50;

    /// <summary>How high the place of a page's large title is, and of the line under it.</summary>
    internal static float LargeZone(IosBar bar) => TitleZone + (bar.Subtitle is null ? 0 : TextSizes.Height(IosTextStyle.Caption2, Preferences.TextScale) + 6.1f);

    /// <summary>How far UIKit pulls the line under a large title into the title's own.</summary>
    static float UnderTitle => 2.24f + 0.1955f * (TextSizes.Height(IosTextStyle.LargeTitle, Preferences.TextScale) - 40.57f);

    static float OverTitle(IosBar bar) =>
        Math.Max(0, (52 - TextSizes.Height(IosTextStyle.LargeTitle, Preferences.TextScale)) / 3.1f) + (bar.Subtitle is null ? 0 : Math.Max(3, 1.06f * UnderTitle));

    static float HeaderZone(IosBar bar) => (bar.Large ? LargeZone(bar) : 0) + (bar.Search is { Stacked: true } ? 54 : 0);

    /// <summary>What begins the page and goes with it: the large title, and the field that searches it if it has it there.</summary>
    static Node? Header(PageBar page)
    {
        var bar = page.Bar;
        if (!bar.Large && bar.Search is not { Stacked: true })
        {
            return null;
        }

        var header = Div().FlexCol().FlexNone().WFull();
        if (bar.Large)
        {
            var large = Font(Text(() => page.Title), IosTextStyle.LargeTitle).Bold().Truncate().Bind(() => SideOf(page.Scroller), static (n, side) => n.Px(side)).Heading().Pt(() => OverTitle(bar))
                .H(() => bar.Subtitle is null ? TitleZone : OverTitle(bar) + TextSizes.Height(IosTextStyle.LargeTitle, Preferences.TextScale));
            header.Child((page.Pull?.Reach(large) ?? large).AccessibilityHidden(() => page.Small >= 0.5f));
            if (bar.Subtitle is { } subtitle)
            {
                header.Child(Div().Relative().FlexNone().H(() => LargeZone(bar) - OverTitle(bar) - TextSizes.Height(IosTextStyle.LargeTitle, Preferences.TextScale)).Child(
                    Font(Text(subtitle), IosTextStyle.Caption2).Medium().TextColor(IosColors.SecondaryLabel).Truncate().Absolute().Left(0).Right(0)
                        .Bind(() => (Side: SideOf(page.Scroller), Over: UnderTitle), static (n, at) => n.Px(at.Side).Top(-at.Over))));
            }
        }

        if (bar.Search is { Stacked: true } search)
        {
            header.Child(Div().FlexNone().H(54).Bind(() => SideOf(page.Scroller), static (n, side) => n.Px(side)).Child(SearchField(search.Text, search.Placeholder ?? IosStrings.Search)
                .Glass(static () => null).Bg(IosColors.TertiarySystemFill).Also(field => EndsByEscape(field, search.Text, () => page.Scroller))));
        }

        return header;
    }

    /// <summary>The band under the bar where the page goes under it, in UIKit's hard style: what is there blurred, under a veil of the page's color that ends in a line.</summary>
    static Node TopEdge(PageBar page)
    {
        var band = Div().H(BarHeight).FlexNone();
        return page.Room.Clear(Div().Absolute().Top(0).Left(0).Right(0), SafeAreaEdges.Top).PointerPassThrough().AccessibilityHidden()
            .BackdropBlur(() => page.Edge > 0 && !Preferences.ReduceTransparency ? EdgeBlur : 0).Bg(t => EdgeVeil(t, page.Color(t))).Opacity(() => page.Edge)
            .Children(band, Div().Absolute().Bottom(0).Left(0).Right(0).H(1 / 3f).Bg(EdgeLine));
    }

    const float EdgeBlur = 7.5f;

    static Rgba EdgeVeil(Theme theme, Rgba page) => Preferences.ReduceTransparency || IosColors.Theirs ? page : page.WithAlpha(theme.IsDark ? 0.5f : IosColors.Strong ? 0.55f : 0.6f);

    static Rgba EdgeLine(Theme theme) => (theme.IsDark ? Rgba.White : Rgba.Black).WithAlpha(IosColors.Strong ? 0.4f : 0.1f);

    /// <summary>
    /// A page's part of the bar at the top: its title in the middle, and its buttons at the ends. A press between them stays
    /// with the bar and does nothing, as in UIKit; beside a toolbar's glass and the tabs' it goes to the page.
    /// </summary>
    static Node TopBar(PageBar page)
    {
        var bar = page.Bar;
        var parts = new BarParts(toolbar: false, page);
        bool back = page.Screen is { Index: > 0 };
        Node start = default, end = default, title = default;
        var row = Div().Relative().H(BarHeight).FlexNone().WFull().FlexRow().ItemsStart().JustifyBetween().KeepsFocus();
        var place = Div().Absolute().Top(0).H(BarGlass).FlexCol().JustifyCenter().PointerPassThrough();
        row.Children(
            start = Pieces(page, parts, bar.Leading).Bind(() => SideOfBar(row) + (back ? BarGlass + (bar.Leading is null ? 0 : BarGap) : 0), static (n, side) => n.Ps(side)),
            place,
            end = Pieces(page, parts, bar.Trailing).Bind(() => SideOfBar(row) + (back ? 0 : page.Room.AtEnd?.Invoke() ?? 0), static (n, side) => n.Pe(side)));
        title = Div().FlexCol();
        bool two = bar.Subtitle is not null;
        var name = InBar(Text(() => page.Title), two ? IosTextStyle.Subheadline : IosTextStyle.Headline).SemiBold().Truncate();
        title.Child((page.Pull?.Reach(name) ?? name).Heading().AccessibilityHidden(() => page.Small < 0.5f));
        if (bar.Subtitle is { } subtitle)
        {
            title.Child(InBar(Text(subtitle), IosTextStyle.Caption1).TextColor(IosColors.SecondaryLabel).Truncate());
        }

        title.MaxW(() => Math.Max(0, Free().Width));
        place.Child(title).Bind(() =>
        {
            var free = Free();
            float all = row.BoundsIn(row).Width, width = title.BoundsIn(place).Width, middle = (all - width) / 2;
            return middle >= free.X - 0.5f && middle + width <= free.Right + 0.5f ? (0, 0, true) : (free.X, all - free.Right, false);
        }, static (n, at) =>
        {
            n.Left(at.Item1).Right(at.Item2);
            _ = at.Item3 ? n.ItemsCenter() : n.ItemsStart();
        });
        place.Opacity(() => page.Shown * page.Small).TransformGoal(Transform.Identity).Transform(() => Transform.Translate(0, Preferences.ReduceMotion ? 0 : (1 - page.Small) * 15));
        return page.Room.Clear(Div().Absolute().Top(0).Left(0).Right(0), SafeAreaEdges.Top | SafeAreaEdges.Horizontal | SafeAreaEdges.RowCorners)
            .Hidden(() => page.Weight == 0).Inert(() => !page.Stays).Child(row);

        Bounds Free()
        {
            var (a, b) = (start.BoundsIn(row), end.BoundsIn(row));
            bool startsLeft = a.X <= b.X;
            var (left, right) = startsLeft ? (a, b) : (b, a);
            float from = left.Right + (left.Width > BarSide ? BarGap : 0), to = right.X - (right.Width > BarSide ? BarGap : 0);
            if (page.Room.Middle?.Invoke() is > 0 and var taken)
            {
                float half = (row.BoundsIn(row).Width - taken) / 2 - BarGap;
                (from, to) = startsLeft ? (from, Math.Min(to, half)) : (Math.Max(from, row.BoundsIn(row).Width - half), to);
            }

            return new(from, 0, Math.Max(0, to - from), BarGlass);
        }
    }

    /// <summary>Text of the bars', which stops growing where UIKit's does.</summary>
    static Node InBar(Node text, IosTextStyle style) => text.FixedTextSize().Bind(static () => BarScale, (n, scale) =>
    {
        float size = TextSizes.Of(style, scale);
        n.TextSize(size).Leading(TextSizes.Height(style, scale) / size).Tracking(TextSizes.Tracking(size));
    });

    /// <summary>The pieces at one end of a bar, each on its glass.</summary>
    static Node Pieces(PageBar page, BarParts parts, Func<IReadOnlyList<Node>>? build)
    {
        var pieces = Div().FlexRow().FlexNone().Gap(BarGap);
        if (build is not null)
        {
            foreach (var piece in Within(page, parts, build))
            {
                pieces.Child(piece);
            }
        }

        return pieces;
    }

    static List<Node> Within(PageBar page, BarParts parts, Func<IReadOnlyList<Node>> build)
    {
        List<Node> made = [];
        Provide(BarParts.Current, parts, () =>
        {
            foreach (var node in build())
            {
                made.Add(parts.Spacers.Contains(node) ? node : Fading(parts.Grouped.Contains(node) ? node : OnGlass(parts, node), () => page.Shown));
            }

            return Div();
        });
        return made;
    }

    static Node OnGlass(BarParts parts, params ReadOnlySpan<Node> buttons)
    {
        Func<bool>? off = null;
        bool prominent = buttons is [var one] && parts.Prominent.TryGetValue(one, out off), circle = buttons is [var only] && parts.Pictures.Contains(only);
        var glass = Capsule(Div().FlexRow().ItemsCenter().JustifyCenter().FlexNone().H(parts.Height).MinW(parts.Height)).Gap(parts.Between).TextColor(prominent ? static t => t.TextOnAccent : static t => t.Text)
            .Glass(t => Iodine.CSUI.Glass.Regular with { Interactive = true, Tint = !prominent ? null : off is not null && off() ? ButtonColors.DisabledGlass(t) : t.Accent });
        if (!circle)
        {
            glass.Px(parts.Inset);
        }

        foreach (var button in buttons)
        {
            glass.Child(circle ? button.Size(parts.Height).Px(0) : button);
        }

        parts.Grouped.Add(glass);
        return glass;
    }

    /// <summary>Builds a button for a bar, with a picture or a word.</summary>
    /// <remarks>Each stands on glass of its own, unless a <see cref="BarGroup"/> holds several. An iPhone's bars have pictures where one is known to everybody.</remarks>
    /// <param name="title">The word. With a picture it is what VoiceOver calls the button.</param>
    /// <param name="onClick">What the button does; <see langword="null"/> for one that something else handles, such as a menu's.</param>
    /// <param name="icon">The picture, drawn in the text's color in place of the word; <see langword="null"/> for the word.</param>
    /// <param name="disabled">Whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node.</returns>
    public static Node BarButton(string title, Action? onClick = null, SvgDocument? icon = null, Func<bool>? disabled = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        var parts = BarParts.Current.Value ?? new(toolbar: false);
        if (icon is null)
        {
            return Pressed(Div().Px(parts.BesideWords), parts, onClick, disabled).Child(InBar(Text(title), IosTextStyle.Body).Medium().NoWrap());
        }

        var button = Pressed(Div().Px(parts.BesidePicture).MinW(parts.Height - 2 * parts.Inset).Label(title), parts, onClick, disabled)
            .Child(Svg(icon).FlexNone().AccessibilityHidden().Size(static () => 26 * TextSizes.Of(IosTextStyle.Body, BarScale) / 17));
        parts.Pictures.Add(button);
        return button;
    }

    static Node Pressed(Node button, BarParts parts, Action? onClick, Func<bool>? disabled)
    {
        button.FlexRow().ItemsCenter().JustifyCenter().FlexNone().H(parts.Height - 2 * parts.Inset).HitOutset(parts.Between / 2, parts.Inset);
        if (onClick is not null)
        {
            button.OnClick(_ => onClick());
        }

        if (disabled is not null)
        {
            button.Disabled(disabled).When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel));
        }

        return button;
    }

    /// <summary>Builds a bar's main button, which finishes what the page is for: on glass in the app's tint, with a check mark.</summary>
    /// <remarks>⌘Return presses it from anywhere on the page. Return alone doesn't, so that it can end a field without sending what is half written.</remarks>
    /// <param name="label">What VoiceOver calls the button.</param>
    /// <param name="onClick">What the button does.</param>
    /// <param name="icon">A picture in the check mark's place; <see langword="null"/> for the check mark.</param>
    /// <param name="disabled">Whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The button's node. A bar has one at most.</returns>
    public static Node BarDone(string label, Action onClick, SvgDocument? icon = null, Func<bool>? disabled = null)
    {
        ArgumentNullException.ThrowIfNull(onClick);
        var button = BarButton(label, onClick, icon ?? BarGlyphs.Done, disabled);
        button.OnWindowKeyDown(e =>
        {
            if (e is not { Key: Key.Enter, IsRepeat: false } || e.Modifiers != ModifierKeys.Primary || !button.IsInReach())
            {
                return false;
            }

            onClick();
            return true;
        });
        BarParts.Current.Value?.Prominent.Add(button, disabled);
        return button;
    }

    /// <summary>Builds a bar's button that closes the page, with a cross.</summary>
    /// <param name="label">What VoiceOver calls the button.</param>
    /// <param name="onClick">What the button does.</param>
    /// <returns>The button's node, which Escape presses too.</returns>
    public static Node BarClose(string label, Action onClick)
    {
        ArgumentNullException.ThrowIfNull(onClick);
        var button = BarButton(label, onClick, BarGlyphs.Close).CancelButton();
        if (BarParts.Current.Value?.Page is { } page)
        {
            page.Close = (button, onClick);
        }

        return button;
    }

    /// <summary>Builds a group of buttons that belong together, on one piece of glass.</summary>
    /// <param name="buttons">The buttons, each a <see cref="BarButton(string, Action, SvgDocument, Func{bool})"/> or another that <see cref="IosBar"/> takes.</param>
    /// <returns>The group's node.</returns>
    public static Node BarGroup(params ReadOnlySpan<Node> buttons) => OnGlass(BarParts.Current.Value ?? new(toolbar: false), buttons);

    /// <summary>Builds the room between two groups of a toolbar: with two of them, what is between stands in the middle.</summary>
    /// <returns>The spacer's node, for <see cref="IosBar.Toolbar"/>.</returns>
    public static Node BarSpacer()
    {
        var spacer = Div().Flex1();
        BarParts.Current.Value?.Spacers.Add(spacer);
        return spacer;
    }

    /// <summary>A page's part of what floats at the bottom: its toolbar, and the field that searches it.</summary>
    static Node BottomBar(PageBar page)
    {
        var bar = page.Bar;
        var floor = Div().Absolute().Bottom(0).Left(0).Right(0).Hidden(() => page.Weight == 0 || !HasBottom(bar)).Inert(() => !page.Stays);
        if (page.Room.Sinks is { } sinks)
        {
            floor.TransformGoal(Transform.Identity).Transform(() => Transform.Translate(0, sinks()));
        }

        if (!HasBottom(bar))
        {
            return floor;
        }

        var parts = new BarParts(toolbar: true, page);
        page.Room.Clear(floor, SafeAreaEdges.Horizontal);
        var row = Div().FlexRow().ItemsCenter().FlexNone().Px(28).Pb(() => page.Room.Below(floor));
        List<Node> pieces = bar.Toolbar is { } build ? Within(page, parts, build) : [];
        if (bar.Search is { Stacked: false } search)
        {
            var field = SearchCapsule(page, search);
            int at = pieces.FindIndex(parts.Spacers.Contains);
            pieces.RemoveAll(parts.Spacers.Contains);
            pieces.Insert(at < 0 ? pieces.Count : at, field);
            return floor.Child(row.Gap(BarGap).Children([.. pieces]));
        }

        List<List<Node>> groups = [[]];
        foreach (var piece in pieces)
        {
            if (parts.Spacers.Contains(piece))
            {
                groups.Add([]);
            }
            else
            {
                groups[^1].Add(piece);
            }
        }

        bool middle = groups.Count == 3;
        row.JustifyBetween().Gap(8);
        for (int i = 0; i < groups.Count; i++)
        {
            var group = Div().FlexRow().Gap(BarGap).FlexNone().Children([.. groups[i]]);
            row.Child(middle && i != 1 ? (i == 0 ? group.JustifyStart() : group.JustifyEnd()).Flex1() : group);
        }

        return floor.Child(row);
    }

    /// <summary>The field at the bottom. While it has the keyboard a button beside it gives up the search.</summary>
    static Node SearchCapsule(PageBar page, IosSearch search)
    {
        var active = Signal(false);
        var field = SearchField(search.Text, search.Placeholder ?? IosStrings.Search).H(SmallTab);
        Focuses(field, active);
        EndsByEscape(field, search.Text, () => page.Scroller);
        return Div().Flex1().MinW(0).FlexRow().ItemsCenter().Gap(8).Children(
            Fading(field, () => page.Shown).Flex1().MinW(0),
            Fading(GivesUp(search.Text, active, () => page.Scroller).Bind(() => search.Text.Value.Length > 0, static (n, stays) => n.TabStop(stays)), () => page.Shown).Hidden(() => !active.Value && search.Text.Value.Length == 0));
    }
}

/// <summary>The bars' own pictures, with the room around them that an app's have.</summary>
internal static class BarGlyphs
{
    public static readonly SvgDocument Done = SvgDocument.Parse("""<svg viewBox="0 0 26 26"><path d="M5.2 13.9 L10.6 20.4 L20.6 5.8" fill="none" stroke="currentColor" stroke-width="2.3" stroke-linecap="round" stroke-linejoin="round"/></svg>""");
    public static readonly SvgDocument Close = SvgDocument.Parse("""<svg viewBox="0 0 26 26"><path d="M6 6 L20 20 M20 6 L6 20" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round"/></svg>""");
}
