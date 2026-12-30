using CoreGraphics;

using CoreLocation;

using MapKit;

using static Iodine.CSUI.UI;
using Dialog = Iodine.CSUI.Components.Popup;

namespace Iodine.CSUI.Phone;

/// <summary>
/// Screens pushed over each other and swiped away: one with what takes a sideways drag itself, one with a field, one that asks
/// before it is left, one with a map of UIKit's and glass, and a path that opens several deep. The bar over them is this page's
/// own, and moves with the finger. Each window has a path of its own, kept while the window shows another page.
/// </summary>
sealed class ScreensPage
{
    enum Place
    {
        Start,
        Sideways,
        Field,
        Draft,
        Map,
        Deeper,
    }

    static readonly Dictionary<PlatformWindow, ScreensPage> s_pages = [];

    readonly ScreenPath<Place> _path = new(Place.Start);
    readonly Signal<float> _level = Signal(0.4f);
    readonly Signal<string> _note = Signal(""), _draft = Signal("Not sent yet");
    readonly Signal<bool> _asks = Signal(false);
    bool _fills;

    /// <summary>What a window's page holds.</summary>
    public static ScreensPage Of(PlatformWindow window)
    {
        if (!s_pages.TryGetValue(window, out var page))
        {
            s_pages[window] = page = new ScreensPage();
            window.Closed += () => s_pages.Remove(window);
        }

        return page;
    }

    public static Node Build() => Of(WindowsPage.Window.Value!).Show();

    /// <summary>The stack alone, from edge to edge of the window with the bar over it, as an app for a phone has it.</summary>
    public static Node Fill() => Of(WindowsPage.Window.Value!).ShowFilling();

    /// <summary>The stack shown last, for the check.</summary>
    public ScreenStack? Stack { get; private set; }

    /// <summary>Goes back to the first screen, whatever the others hold.</summary>
    public void Restart()
    {
        _draft.Value = "";
        _path.PopToRoot();
        _draft.Value = "Not sent yet";
    }

    /// <summary>Puts something in the field.</summary>
    public void Write(string note) => _note.Value = note;

    /// <summary>Goes on to a screen by its name.</summary>
    public void Push(string place) => _path.Push(Enum.Parse<Place>(place));

    Node Show()
    {
        _fills = false;
        var stack = Make();
        return Div().SizeFull().FlexCol().CornerCurve(CornerCurve.Continuous).Children(Bar(stack), stack.Host(Div().Flex1().MinH(0)), Ask());
    }

    Node ShowFilling()
    {
        _fills = true;
        var stack = Make();
        return Div().SizeFull().CornerCurve(CornerCurve.Continuous).SafeArea(SafeAreaEdges.None).Bg(static t => t.Background).TextColor(static t => t.Text).Children(
            stack.Host(Div().SizeFull()),
            Div().Absolute().Top(0).Left(0).Right(0).SafeArea(SafeAreaEdges.Top).Child(Bar(stack)),
            Ask());
    }

    ScreenStack Make()
    {
        var stack = new ScreenStack<Place>(_path, screen => screen.Value switch
        {
            Place.Start => Start(),
            Place.Sideways => Sideways(),
            Place.Field => Field(),
            Place.Draft => Draft(screen),
            Place.Map => Map(),
            _ => Deeper(screen),
        })
        { Title = static place => place == Place.Start ? "Screens" : place.ToString() };
        Stack = stack;
        return stack;
    }

    static Node Bar(ScreenStack stack) =>
        Div().H(44).FlexNone().OverflowHidden().Children(
            Title(() => stack.Front.Title, () => stack.Cover, () => (1 - stack.Cover) * 120),
            Title(() => stack.Behind?.Title, () => 1 - stack.Cover, () => stack.Cover * -120),
            stack.Back(Div().Absolute().Top(4).Start(12).H(36).Px(14).Rounded(18).FlexRow().ItemsCenter()).Glass(Glass.Regular with { Interactive = true }).TextColor(static t => t.Accent)
                .Label(() => "Back to " + stack.Front.Below?.Title).Opacity(() => stack.CanGoBack ? 1 : stack.Front.Below != null ? stack.Cover : 0)
                .Child(Text(() => "‹ " + stack.Front.Below?.Title)));

    static Node Title(Func<string?> title, Func<float> opacity, Func<float> shift) =>
        Div().Absolute().Top(0).Left(0).Right(0).H(44).FlexRow().ItemsCenter().JustifyCenter().PointerPassThrough().Opacity(opacity)
            .Transform(() => Transform.Translate(shift(), 0)).Child(Text(() => title() ?? "").SemiBold());

    Node Start() => Page().Children(
        Button("Sideways", () => _path.Push(Place.Sideways)),
        Button("Field", () => _path.Push(Place.Field)),
        Button("Draft", () => _path.Push(Place.Draft)),
        Button("Map", () => _path.Push(Place.Map)),
        Button("Four deep", () => _path.Set(Place.Start, Place.Deeper, Place.Deeper, Place.Field)),
        Rows("Start"));

    Node Sideways() => Page().Children(
        Text("A list across, and a slider. A finger on them moves them. At the list's start, or from the edge, it goes back."),
        Div().FlexRow().FlexNone().Gap(8).OverflowXScroll().Role(Role.List).Label("Cards").Children(
            [.. Enumerable.Range(1, 20).Select(static i => Div().Role(Role.ListItem).FlexNone().W(96).H(64).Rounded(12).FlexRow().ItemsCenter().JustifyCenter()
                .Bg(static t => t.Surface).Child(Text("Card " + i)))]),
        Slider(),
        Button("Deeper", () => _path.Push(Place.Deeper)),
        Rows("Sideways"));

    Node Field() => Page().Children(
        Text("The keyboard goes away as this screen starts to leave, and comes back if it stays."),
        TextField(_note, "Type here").Label("Note").H(44).Px(12).Rounded(10).Border(1).BorderColor(static t => t.Border).FlexNone(),
        Button("Deeper", () => _path.Push(Place.Deeper)),
        Rows("Field"));

    /// <summary>A map from side to side with a button of glass over it, and glass over rows: who draws each changes as they lie over a map or not.</summary>
    Node Map()
    {
        var map = new MKMapView(new CGRect(0, 0, 320, 220));
        map.SetRegion(MKCoordinateRegion.FromDistance(new CLLocationCoordinate2D(50.1503, -5.0697), 6000, 6000), false);
        return Page().Relative().Px(0).Children(
            Div().Relative().FlexNone().H(220).Children(
                NativeView(map.Handle).SizeFull().Label("Map"),
                Glassy("Over the map").Left(20).Bottom(16)),
            Div().Px(20).FlexCol().Gap(12).Children(Button("Deeper", () => _path.Push(Place.Deeper)), Rows("Map")),
            Glassy("Over the rows").Left(20).Bottom(40));
    }

    static Node Glassy(string name) =>
        Div().Absolute().H(44).Px(18).Rounded(22).FlexRow().ItemsCenter().Glass().Child(Text(name).SemiBold());

    Node Draft(Screen screen)
    {
        screen.OnLeaving = (_, ref details) =>
        {
            if (_draft.Peek().Length > 0)
            {
                details.Cancel();
                _asks.Value = true;
            }
        };
        return Page().Children(
            Text("While the field has something in it, this screen asks before it is left."),
            TextField(_draft).Label("Draft").H(44).Px(12).Rounded(10).Border(1).BorderColor(static t => t.Border).FlexNone(),
            Rows("Draft"));
    }

    Node Deeper(Screen screen) => Page().Children(
        Text(t => t.Append("Level ").Append(screen.Index)).TextSize(28).SemiBold(),
        Button("Deeper", () => _path.Push(Place.Deeper)),
        Button("All the way back", () => _path.PopToRoot()),
        Rows("Deeper"));

    Node Ask() =>
        Dialog.Root(new Popup(_asks) { Modality = PopupModal.Modal }, () => Dialog.Portal(() => Div().Children(
            Dialog.Backdrop(Div().Bg(static t => t.Overlay)),
            Dialog.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().Child(
                Dialog.Surface(Div().W(280).P(20).FlexCol().Gap(12).Rounded(16).Bg(static t => t.SurfaceRaised), Role.Dialog).Children(
                    Dialog.Title(Text("Discard the draft?").SemiBold()),
                    Button("Discard", () =>
                    {
                        _draft.Value = "";
                        _asks.Value = false;
                        _path.Pop();
                    }),
                    Dialog.Close(Button("Keep writing", static () => { }))))))));

    Node Page()
    {
        var page = Div().SizeFull().FlexCol().Gap(12).Px(20).Bg(static t => t.Background);
        return _fills ? page.Pt(44).SafeArea(SafeAreaEdges.Top) : page;
    }

    static Node Rows(string name) =>
        Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Role(Role.List).Label("Rows of " + name).Children(
            [.. Enumerable.Range(1, 60).Select(i => Div().Role(Role.ListItem).Py(12).FlexNone().BorderT(1).BorderColor(static t => t.Border).Child(Text($"{name} {i}")))]);

    Node Slider()
    {
        Node track = default;
        track = Div().H(28).FlexNone().Rounded(14).Role(Role.Slider).Label("Level").Focusable().Bg(static t => t.Border)
            .Range(() => _level.Value, 0, 1)
            .OnPan(e =>
            {
                _level.Value = Math.Clamp(e.LocalPosition.X / Math.Max(1, track.BoundsIn().Width), 0, 1);
                return true;
            }, Orientation.Horizontal)
            .Child(Div().H(28).Rounded(14).Bg(static t => t.Accent).W(() => Length.Percent(_level.Value * 100)));
        return track;
    }

    static Node Button(string label, Action press) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().JustifyCenter().H(44).Rounded(12).FlexNone()
            .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Active(static s => s.Opacity(0.6f))
            .OnClick(_ => press()).Child(Text(label).SemiBold());
}
