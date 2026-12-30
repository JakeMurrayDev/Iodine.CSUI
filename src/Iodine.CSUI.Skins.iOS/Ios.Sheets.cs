using Iodine.CSUI;
using static Iodine.CSUI.UI;

using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Adds a sheet that comes up from the bottom over what is there, as a <c>UISheetPresentationController</c> shows one.</summary>
    /// <remarks>
    /// <para>Its content is a <see cref="Page"/> or a <see cref="NavigationStack"/>, with bars of its own. A finger moves it between its
    /// detents from anywhere on it, and closes it below the smallest. What scrolls in it scrolls at the largest detent only, and
    /// from its top the finger takes the sheet along again.</para>
    /// <para>On an iPad it is a form in the middle of the window, or at its bottom if it has detents smaller than a large one.</para>
    /// <para>The node it returns takes no room. Put it outside a stack of screens, whose moves it is to outlast.</para>
    /// </remarks>
    /// <param name="open">Whether the sheet is open: the person's finger sets it, and so does the app.</param>
    /// <param name="content">Builds what is in the sheet, as it opens.</param>
    /// <param name="sheet">Its detents and what else is asked of it; <see langword="null"/> for a large sheet.</param>
    /// <returns>The node where the sheet lives.</returns>
    public static Node Sheet(Signal<bool> open, Func<Node> content, IosSheet? sheet = null)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(content);
        return new SheetMoves(open, sheet ?? new()).Build(content);
    }

    /// <summary>Adds a page that comes up from the bottom and covers the whole screen, with no way out but its own buttons.</summary>
    /// <param name="open">Whether the page is open.</param>
    /// <param name="content">Builds the page, as it opens: a <see cref="Page"/> or a <see cref="NavigationStack"/>.</param>
    /// <param name="label">What VoiceOver calls the page; <see langword="null"/> for its title.</param>
    /// <returns>The node where the page lives, which takes no room.</returns>
    public static Node FullScreenCover(Signal<bool> open, Func<Node> content, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(content);
        TabPage? shows = null;
        Node popup = default;
        var cover = new HL.Drawer(open)
        {
            Spring = SheetMoves.Spring,
            Resistance = static _ => 0,
            DisablePointerDismissal = true,
            OnChange = (wanted, ref details) =>
            {
                if (!wanted && !Escaped(popup, shows, ref details))
                {
                    details.Cancel();
                }
            },
        };
        return cover.Portal(() =>
        {
            shows = new TabPage();
            return popup = cover.Popup(Font(Div().Fixed().Top(0).Left(0).Right(0).Bottom(0).SafeArea(SafeAreaEdges.None), IosTextStyle.Body).Bg(static t => t.Background))
                .Label(() => label ?? shows.Front?.Title ?? "").Child(Alone(content, new BarRoom(BarRoom.Around, null), shows));
        });
    }

    /// <summary>
    /// Escape comes to whatever is open, and first to what was built last. If something lies over this one the key goes on to
    /// that; otherwise it is the button that closes the page's, or goes back a page. Returns whether it was used up so.
    /// </summary>
    static bool Escaped(Node popup, TabPage? shows, ref ChangeDetails details)
    {
        if (details.Reason != ChangeReason.EscapeKey)
        {
            return false;
        }

        if (!popup.IsInReach())
        {
            details.AllowPropagation();
        }
        else if (shows?.Escape(details) != true)
        {
            return false;
        }

        details.Cancel();
        return true;
    }

    /// <summary>Builds what lies over the app's screens: the bars around the place it is opened from aren't its own.</summary>
    static Node Alone(Func<Node> content, BarRoom room, TabPage shows) => Provide(BarRoom.Current, room, () => Provide(BarHost.Current, null, () =>
        Provide(TabPage.Current, shows, () => Provide(PageBar.Current, null, () => Provide(BarParts.Current, null, content)))));

    /// <summary>The corners of a sheet, which are rounder at the bottom where the screen's are.</summary>
    static Node Corners(Node node, Func<(float Top, float Bottom)> radius) => node.Bind(radius, static (n, r) => n.Rounded(new Corners(r.Top, r.Top, r.Bottom, r.Bottom)));

    /// <summary>
    /// Where a sheet is. The drawer has its place and the finger. The sheet's glass is given a box of its own at each frame, in
    /// which the content is scaled and never laid out: it is as large as at the largest detent, and what is cut off below is
    /// told to its page as covered.
    /// </summary>
    sealed class SheetMoves
    {
        /// <summary>UIKit's spring between two detents, read from its layers: critically damped, 14.5 a second.</summary>
        public static readonly SpringOptions Spring = new(210, 29);

        /// <summary>From a floating sheet to the screen's sides and bottom, how wide an iPad's is, and how high a form.</summary>
        const float Gap = 8, FormWidth = 580, FormHeight = 660, FormGap = 20, Top = 38;

        readonly Signal<bool> _open;
        readonly IosSheet _sheet;
        readonly IosDetent[] _detents;
        readonly HL.Drawer _drawer;
        readonly bool _large;
        Node _host, _popup;
        TabPage? _shows;

        public SheetMoves(Signal<bool> open, IosSheet sheet)
        {
            (_open, _sheet) = (open, sheet);
            _detents = sheet.Detents.IsDefaultOrEmpty ? [IosDetent.Large] : [.. sheet.Detents];
            _large = Array.Exists(_detents, static d => d.IsLarge);
            var points = new float[_detents.Length];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = i + 1;
            }

            int at = sheet.Detent is { } chosen ? Math.Max(0, Array.IndexOf(_detents, chosen.Peek())) : 0;
            _drawer = new(open)
            {
                Spring = Spring, SnapPoints = points, SnapHeight = p => Shown(_detents[(int)p - 1]), DefaultSnapPoint = at + 1, Resistance = Resist,
                OnSnapPointChange = (p, ref _) =>
                {
                    if (sheet.Detent is { } detent)
                    {
                        detent.Value = _detents[(int)p - 1];
                    }
                },
                OnChange = (wanted, ref details) =>
                {
                    if (!wanted && details.Reason == ChangeReason.OutsidePress && Untrack(Rises))
                    {
                        details.Cancel();
                    }
                    else if (!wanted && !Escaped(_popup, _shows, ref details) && Untrack(IsLocked))
                    {
                        details.Cancel();
                        sheet.OnLocked?.Invoke();
                    }
                },
            };
        }

        /// <summary>Whether it is still on its way up. A tap beside it may be meant for what isn't there yet, so it closes nothing.</summary>
        bool Rises() => _drawer.Position - _drawer.SnapOffset > 1;

        bool IsLocked() => _sheet.Locked is { } locked && locked();

        public Node Build(Func<Node> content)
        {
            if (_sheet.Detent is { } detent)
            {
                Effect(() =>
                {
                    int at = Array.IndexOf(_detents, detent.Value);
                    if (at >= 0 && _open.Value)
                    {
                        Untrack(() => _drawer.SnapTo(at + 1));
                    }
                });
            }

            return _drawer.Portal(() => ProvideTheme(static () => Elevated(Themes.App), () => Surface(content)));
        }

        Size Window => _host.WindowBounds().Window;

        WindowInsets Insets => _host.WindowBounds().Insets;

        bool Roomy => Window is var w && IsRoomy(new(0, 0, w.Width, w.Height));

        /// <summary>Whether it is a form in the middle of an iPad's window.</summary>
        bool Form => Roomy && _large && _detents.Length == 1;

        float Width => Roomy ? FormWidth : Window.Width;

        /// <summary>From the window's top to a large sheet, or to the form.</summary>
        float Highest
        {
            get
            {
                float height = Window.Height, clear = Math.Max(Insets.SafeArea.Top, 10);
                return Form ? Math.Max(clear, (height - Insets.Keyboard - FormHeight) / 2) : clear;
            }
        }

        /// <summary>How much smaller than the screen a floating sheet draws its content.</summary>
        float Small => Roomy ? 1 : (Window.Width - 2 * Gap) / Math.Max(1, Window.Width);

        /// <summary>How high the content may be, and what is at the window's bottom under it.</summary>
        float Most => Window.Height - Math.Max(Insets.SafeArea.Top, 10) - Home;

        float Home => Roomy ? FormGap : Insets.SafeArea.Bottom;

        /// <summary>From the window's bottom to a sheet's top at a detent.</summary>
        float Shown(IosDetent detent)
        {
            if (detent.IsLarge)
            {
                return Window.Height - Highest;
            }

            float height = detent.In(Most);
            return Roomy ? height + FormGap : (height + Home) * Small + Gap;
        }

        float All => Window.Height - Highest;

        /// <summary>How far down the sheet is at its smallest detent, and at the largest under a whole one.</summary>
        float Lowest => Math.Max(0, All - Shown(_detents[0]) - Insets.Keyboard);

        float Second
        {
            get
            {
                float most = 0;
                foreach (var detent in _detents)
                {
                    if (!detent.IsLarge)
                    {
                        most = Math.Max(most, Shown(detent));
                    }
                }

                return Math.Max(1, All - most);
            }
        }

        /// <summary>How whole the sheet is: 1 for a large one, which reaches the screen's sides, 0 for one that floats.</summary>
        float Whole(float at) => !_large || Roomy ? 0 : _detents.Length == 1 ? 1 : 1 - Math.Clamp(at / Second, 0, 1);

        /// <summary>How much of the way out it has gone.</summary>
        float Out(float at) => Math.Clamp((at - Lowest) / Math.Max(1, All - Lowest), 0, 1);

        /// <summary>The sheet's own box, in the drawer's.</summary>
        Bounds Box(float at)
        {
            float gap = Roomy ? 0 : Gap * (1 - Whole(at)), side = Roomy || Whole(at) == 1 ? 0 : gap + Gap * Out(at);
            float height = Form ? Math.Min(FormHeight, All) : All - Math.Min(at, Lowest) - (Roomy ? FormGap : gap);
            return new(side, 0, Math.Max(1, Width - 2 * side), Math.Max(1, height));
        }

        float ScaleOf(in Bounds box) => Width <= 0 ? 1 : box.Width / Width;

        float ContentHeight => Box(0) is var box ? box.Height / ScaleOf(box) : 0;

        /// <summary>Where the sheet's bottom edge is in its content.</summary>
        float Edge(float at) => Box(at) is var box ? box.Height / ScaleOf(box) : 0;

        /// <summary>What of the content's bottom is cut off, or under the keyboard, where the sheet is at rest.</summary>
        float Cut(float margin)
        {
            float at = _drawer.SnapOffset;
            var box = Box(at);
            float end = box.Height, keyboard = Insets.Keyboard;
            if (keyboard > 0)
            {
                end = Math.Min(end, All - at - keyboard);
            }

            return ContentHeight - end / ScaleOf(box) + (keyboard > 0 && end < box.Height ? Math.Min(margin, 8) : margin);
        }

        float Resist(float at)
        {
            float all = All, high = Math.Max(0, all - Shown(_detents[^1]) - Insets.Keyboard), low = IsLocked() ? Lowest : float.MaxValue;
            return at < high ? high - RowSwipe.Stretched(high - at, all) : at > low ? low + RowSwipe.Stretched(at - low, all) / 2 : at;
        }

        Node Surface(Func<Node> content)
        {
            _host = _drawer.Viewport(Div());
            var shows = _shows = new TabPage();
            var room = new BarRoom(SafeAreaEdges.None, () => new(Roomy ? 10 : 16, Roomy ? 0 : Insets.SafeArea.Right, Cut(Roomy ? 0 : Insets.SafeArea.Bottom), Roomy ? 0 : Insets.SafeArea.Left))
            {
                Ground = t => Rgba.Transparent,
                Floor = () => Cut(Roomy ? 20 : 28),
                Sinks = () => Edge(_drawer.Position) - Edge(_drawer.SnapOffset),
                Scrolls = () => _detents.Length == 1 || _drawer.SnapPoint == _detents.Length,
            };
            var inside = Div().Absolute().Top(0).Left(0).W(() => Width).H(() => ContentHeight)
                .Transform(() => Transform.Scale(ScaleOf(Box(_drawer.Position))).About(0, 0))
                .Bind(() => ScaleOf(Box(_drawer.SnapOffset)), static (n, scale) => n.TransformGoal(Transform.Scale(scale).About(0, 0))).Child(Alone(content, room, shows));
            if (_sheet.Grabber ?? _detents.Length > 1)
            {
                inside.Child(Div().Absolute().Top(0).Left(0).Right(0).H(16).FlexRow().JustifyCenter().Child(
                    Div().H(16).Pt(6).HitOutset(20, 14).Role(Role.Button).Label(static () => IosStrings.Grabber).OnClick(_ => Next())
                        .Child(Capsule(Div().W(60).H(4)).Bg(t => t.IsDark ? IosColors.TertiaryLabel(t).WithAlpha(IsClear(t) ? float.Lerp(0.6f, 0.34f, Whole(_drawer.Position)) : 0.34f) : IosColors.TertiaryLabel(t)))));
            }

            var glass = Corners(Div().Absolute().Top(0).OverflowHidden(), () => (Top, Roomy ? Top : (1 - Whole(_drawer.Position)) * Math.Max(Top, Insets.CornerRadius - Gap)))
                .BackdropBlur(() => IsClear(Themes.App) && Whole(_drawer.Position) < 1 ? 8 : 0).Bg(t => Fill(t, Whole(_drawer.Position)))
                .Bind(() => Box(_drawer.Position), static (n, b) => n.Left(b.X).W(b.Width).H(b.Height)).Child(inside);
            var popup = _drawer.Popup(Font(Div().Absolute().Bottom(0).SafeArea(SafeAreaEdges.None), IosTextStyle.Body))
                .Bind(() => ((Window.Width - Width) / 2, Width, All), static (n, b) => n.Left(b.Item1).W(b.Width).H(b.All)).Child(glass);
            _popup = popup.Label(() => _sheet.Label ?? shows.Front?.Title ?? "").OnScrollIntoView(Raise);
            return Div().Children(
                _drawer.Backdrop(Div().Bg(static t => Rgba.Black.WithAlpha(t.IsDark ? 0.48f : 0.2f)).Opacity(() => 1 - (_detents.Length == 1 && _large ? Math.Clamp(_drawer.Position / Math.Max(1, All), 0, 1) : Out(_drawer.Position)))),
                _host.Child(popup));
        }

        /// <summary>Whether a floating sheet lets what is behind it through, as UIKit's do in dark mode alone.</summary>
        static bool IsClear(Theme theme) => theme.IsDark && !Preferences.ReduceTransparency && !IosColors.Strong && !IosColors.Theirs;

        static Rgba Fill(Theme theme, float whole)
        {
            if (whole >= 1 || !IsClear(theme))
            {
                return theme.Background;
            }

            const float veil = 0.27f;
            float light = 1 - Math.Clamp(whole, 0, 1);
            var solid = theme.Background;
            return new(float.Lerp(solid.R, 1, light), float.Lerp(solid.G, 1, light), float.Lerp(solid.B, 1, light), float.Lerp(1, veil, light));
        }

        /// <summary>
        /// Something in the sheet is to be shown, by Tab, a screen reader or the app. If it lies under the sheet's edge the sheet
        /// goes up to the first detent that shows it, or to the largest, where its page scrolls.
        /// </summary>
        void Raise(Node shown)
        {
            using var untracked = UntrackScope();
            float at = _drawer.SnapOffset, end = Window.Height - Math.Max(Insets.Keyboard, Roomy ? FormGap : Gap);
            float hidden = shown.WindowBounds().Box.Bottom - (_drawer.Position - at) - end;
            int now = (int)(_drawer.SnapPoint ?? 1), to = now;
            while (hidden > 0 && to < _detents.Length && (to == now || hidden > at - (All - Shown(_detents[to - 1]) - Insets.Keyboard)))
            {
                to++;
            }

            _drawer.SnapTo(to);
        }

        void Next()
        {
            float now = Untrack(() => _drawer.SnapPoint ?? 1);
            if (_detents.Length > 1)
            {
                _drawer.SnapTo(now >= _detents.Length ? 1 : now + 1);
            }
            else
            {
                _drawer.Hide();
            }
        }
    }
}
