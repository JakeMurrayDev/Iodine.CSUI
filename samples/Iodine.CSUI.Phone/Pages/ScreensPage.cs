using static Iodine.CSUI.UI;
using Dialog = Iodine.CSUI.Components.Popup;

namespace Iodine.CSUI.Phone;

/// <summary>
/// Screens pushed over each other and swiped away: one with what takes a sideways drag itself, one with a field, one that asks
/// before it is left, and a path that opens several deep. The bar over them is this page's own, and moves with the finger.
/// </summary>
static class ScreensPage
{
    enum Place
    {
        Start,
        Sideways,
        Field,
        Draft,
        Deeper,
    }

    static readonly ScreenPath<Place> s_path = new(Place.Start);
    static readonly Signal<float> s_level = Signal(0.4f);
    static readonly Signal<string> s_note = Signal(""), s_draft = Signal("Not sent yet");
    static readonly Signal<bool> s_asks = Signal(false);

    /// <summary>The stack shown last, for the check.</summary>
    public static ScreenStack? Stack { get; private set; }

    /// <summary>Goes back to the first screen, whatever the others hold.</summary>
    public static void Restart()
    {
        s_draft.Value = "";
        s_path.PopToRoot();
        s_draft.Value = "Not sent yet";
    }

    /// <summary>Puts something in the field.</summary>
    public static void Write(string note) => s_note.Value = note;

    /// <summary>Goes on to a screen by its name.</summary>
    public static void Push(string place) => s_path.Push(Enum.Parse<Place>(place));

    public static Node Build()
    {
        s_fills = false;
        var stack = Make();
        return Div().SizeFull().FlexCol().Children(Bar(stack), stack.Host(Div().Flex1().MinH(0)), Ask());
    }

    /// <summary>The stack alone, from edge to edge of the window with the bar over it, as an app for a phone has it.</summary>
    public static Node Fill()
    {
        s_fills = true;
        var stack = Make();
        return Div().SizeFull().SafeArea(SafeAreaEdges.None).Bg(static t => t.Background).TextColor(static t => t.Text).Children(
            stack.Host(Div().SizeFull()),
            Div().Absolute().Top(0).Left(0).Right(0).SafeArea(SafeAreaEdges.Top).Child(Bar(stack)),
            Ask());
    }

    static bool s_fills;

    static ScreenStack Make()
    {
        var stack = new ScreenStack<Place>(s_path, static screen => screen.Value switch
        {
            Place.Start => Start(),
            Place.Sideways => Sideways(),
            Place.Field => Field(),
            Place.Draft => Draft(screen),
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
            stack.Back(Div().Absolute().Top(0).Start(8).H(44).Px(12).FlexRow().ItemsCenter()).TextColor(static t => t.Accent)
                .Label(() => "Back to " + stack.Front.Below?.Title).Opacity(() => stack.CanGoBack ? 1 : stack.Front.Below != null ? stack.Cover : 0)
                .Child(Text(() => "‹ " + stack.Front.Below?.Title)));

    static Node Title(Func<string?> title, Func<float> opacity, Func<float> shift) =>
        Div().Absolute().Top(0).Left(0).Right(0).H(44).FlexRow().ItemsCenter().JustifyCenter().PointerPassThrough().Opacity(opacity)
            .Transform(() => Transform.Translate(shift(), 0)).Child(Text(() => title() ?? "").SemiBold());

    static Node Start() => Page().Children(
        Button("Sideways", static () => s_path.Push(Place.Sideways)),
        Button("Field", static () => s_path.Push(Place.Field)),
        Button("Draft", static () => s_path.Push(Place.Draft)),
        Button("Four deep", static () => s_path.Set(Place.Start, Place.Deeper, Place.Deeper, Place.Field)),
        Rows("Start"));

    static Node Sideways() => Page().Children(
        Text("A list across, and a slider. A finger on them moves them. At the list's start, or from the edge, it goes back."),
        Div().FlexRow().FlexNone().Gap(8).OverflowXScroll().Role(Role.List).Label("Cards").Children(
            [.. Enumerable.Range(1, 20).Select(static i => Div().Role(Role.ListItem).FlexNone().W(96).H(64).Rounded(12).FlexRow().ItemsCenter().JustifyCenter()
                .Bg(static t => t.Surface).Child(Text("Card " + i)))]),
        Slider(),
        Button("Deeper", static () => s_path.Push(Place.Deeper)),
        Rows("Sideways"));

    static Node Field() => Page().Children(
        Text("The keyboard goes away as this screen starts to leave, and comes back if it stays."),
        TextField(s_note, "Type here").Label("Note").H(44).Px(12).Rounded(10).Border(1).BorderColor(static t => t.Border).FlexNone(),
        Button("Deeper", static () => s_path.Push(Place.Deeper)),
        Rows("Field"));

    static Node Draft(Screen screen)
    {
        screen.OnLeaving = static (_, ref details) =>
        {
            if (s_draft.Peek().Length > 0)
            {
                details.Cancel();
                s_asks.Value = true;
            }
        };
        return Page().Children(
            Text("While the field has something in it, this screen asks before it is left."),
            TextField(s_draft).Label("Draft").H(44).Px(12).Rounded(10).Border(1).BorderColor(static t => t.Border).FlexNone(),
            Rows("Draft"));
    }

    static Node Deeper(Screen screen) => Page().Children(
        Text(t => t.Append("Level ").Append(screen.Index)).TextSize(28).SemiBold(),
        Button("Deeper", static () => s_path.Push(Place.Deeper)),
        Button("All the way back", static () => s_path.PopToRoot()),
        Rows("Deeper"));

    static Node Ask() =>
        Dialog.Root(new Popup(s_asks) { Modality = PopupModal.Modal }, static () => Dialog.Portal(static () => Div().Children(
            Dialog.Backdrop(Div().Bg(static t => t.Overlay)),
            Dialog.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().Child(
                Dialog.Surface(Div().W(280).P(20).FlexCol().Gap(12).Rounded(16).Bg(static t => t.SurfaceRaised), Role.Dialog).Children(
                    Dialog.Title(Text("Discard the draft?").SemiBold()),
                    Button("Discard", static () =>
                    {
                        s_draft.Value = "";
                        s_asks.Value = false;
                        s_path.Pop();
                    }),
                    Dialog.Close(Button("Keep writing", static () => { }))))))));

    static Node Page()
    {
        var page = Div().SizeFull().FlexCol().Gap(12).Px(20).Bg(static t => t.Background);
        return s_fills ? page.Pt(44).SafeArea(SafeAreaEdges.Top) : page;
    }

    static Node Rows(string name) =>
        Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Role(Role.List).Label("Rows of " + name).Children(
            [.. Enumerable.Range(1, 60).Select(i => Div().Role(Role.ListItem).Py(12).FlexNone().BorderT(1).BorderColor(static t => t.Border).Child(Text($"{name} {i}")))]);

    static Node Slider()
    {
        Node track = default;
        track = Div().H(28).FlexNone().Rounded(14).Role(Role.Slider).Label("Level").Focusable().Bg(static t => t.Border)
            .Range(static () => s_level.Value, 0, 1)
            .OnPan(e =>
            {
                s_level.Value = Math.Clamp(e.LocalPosition.X / Math.Max(1, track.BoundsIn().Width), 0, 1);
                return true;
            }, Orientation.Horizontal)
            .Child(Div().H(28).Rounded(14).Bg(static t => t.Accent).W(static () => Length.Percent(s_level.Value * 100)));
        return track;
    }

    static Node Button(string label, Action press) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().JustifyCenter().H(44).Rounded(12).FlexNone()
            .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Active(static s => s.Opacity(0.6f))
            .OnClick(_ => press()).Child(Text(label).SemiBold());
}
