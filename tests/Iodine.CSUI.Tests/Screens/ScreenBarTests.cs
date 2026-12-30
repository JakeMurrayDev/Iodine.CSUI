using System.Runtime.CompilerServices;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The bars a skin puts around a stack of screens, made here with nothing but the public API: one with a large title that shrinks
/// as its page scrolls and changes with the finger in a swipe back, and one with tabs that each have a stack of their own.
/// </summary>
public class ScreenBarTests
{
    /// <summary>A bar over a stack, and the pages under it. A page says which of its nodes scrolls, and the bar reads that.</summary>
    sealed class Titled
    {
        const float Small = 44, Large = 52;
        readonly ConditionalWeakTable<Screen, Scroller> _scrollers = [];
        public ScreenStack Stack = null!;
        public Node Bar, Back;

        sealed record Scroller(Node Node);

        /// <summary>A page that scrolls under the bar.</summary>
        public Node Page(Node content)
        {
            var scroller = Div().SizeFull().OverflowYScroll().FlexCol().Pt(Small + Large).Child(content);
            _scrollers.Add(Screen.Current!, new Scroller(scroller));
            return scroller;
        }

        /// <summary>How tall a screen has the bar: its large title goes as it scrolls.</summary>
        float HeightOf(Screen? screen) =>
            screen != null && _scrollers.TryGetValue(screen, out var s) ? Small + Math.Clamp(Large - s.Node.ScrollState().Offset.Y, 0, Large) : Small + Large;

        public float Height => Stack.Behind is { } behind ? (HeightOf(Stack.Front) * Stack.Cover) + (HeightOf(behind) * (1 - Stack.Cover)) : HeightOf(Stack.Front);

        public Node Build(ScreenStack stack)
        {
            Stack = stack;
            Back = stack.Back(Div().Absolute().Top(0).Left(0).Size(Small)).Label(() => "Back to " + stack.Front.Below?.Title);
            Bar = Div().Absolute().Top(0).Left(0).Right(0).H(Small + Large).Transform(() => Transform.Translate(0, Height - Small - Large)).Children(
                Div().Opacity(() => stack.Cover).Child(Text(() => stack.Front.Title ?? "")),
                Div().Opacity(() => 1 - stack.Cover).Child(Text(() => stack.Behind?.Title ?? "")));
            return Div().SizeFull().Children(stack.Host(Div().SizeFull()), Bar, Back);
        }
    }

    [Fact]
    public void A_large_title_shrinks_with_its_page_and_goes_with_the_finger() => OnPhone(() =>
    {
        var path = new ScreenPath<string>("Mail", "Inbox");
        var bar = new Titled();
        using var w = new TestWindow(() => bar.Build(new ScreenStack<string>(path, s => bar.Page(Div().H(5000).FlexNone().Child(Text("In " + s.Value)))) { Title = static s => s }),
            new Size(400, 800));
        w.Draw();
        bar.Height.Should().Be(96);
        w.Wheel(new Point(200, 400), 300);
        w.Advance(TimeSpan.FromSeconds(1));
        bar.Height.Should().Be(44, "Inbox is scrolled");
        w.Get(Role.Button, "Back to Mail").Node.Should().Be(bar.Back);

        var root = w.Window;
        root.Dispatch(new MouseDownEvent(new(5, 400), MouseButton.Left, Pointer: PointerKind.Touch));
        for (int x = 20; x <= 200; x += 20)
        {
            w.Advance(Ms(10));
            root.Dispatch(new MouseMoveEvent(new(5 + x, 400), Pointer: PointerKind.Touch));
        }

        w.Draw();
        bar.Stack.Cover.Should().BeApproximately(0.5f, 0.001f);
        bar.Height.Should().BeApproximately(70, 0.1f, "halfway between Inbox's and Mail's, which isn't scrolled");
        ShiftY(bar.Bar).Should().BeApproximately(-26, 0.1f);
        using (var profile = root.StartFrameProfile(20))
        {
            for (int x = 220; x <= 300; x += 20)
            {
                w.Advance(Ms(10));
                root.Dispatch(new MouseMoveEvent(new(5 + x, 400), Pointer: PointerKind.Touch));
                w.Draw();
            }

            for (int i = 0; i < profile.Count; i++)
            {
                (profile[i].LayoutPasses, profile[i].PaintPasses).Should().Be((0, 0), "the bar moves with the finger as the screens do");
            }
        }

        root.Dispatch(new MouseUpEvent(new(305, 400), MouseButton.Left, Pointer: PointerKind.Touch));
        w.Advance(TimeSpan.FromSeconds(1));
        path.Current.Should().Be("Mail");
        bar.Height.Should().Be(96);

        path.Push("Inbox");
        w.Advance(TimeSpan.FromSeconds(1));
        w.Wheel(new Point(200, 400), 20);
        w.Advance(TimeSpan.FromSeconds(1));
        bar.Height.Should().BeApproximately(76, 0.5f);
        path.Push("Message");
        w.Advance(TimeSpan.FromSeconds(1));
        bar.Height.Should().Be(96);
        path.Pop();
        w.Advance(TimeSpan.FromSeconds(1));
        bar.Height.Should().BeApproximately(76, 0.5f, "a covered page keeps how far it is scrolled, and its bar with it");
    });

    static float ShiftY(Node n) => n.Store.EffectsRef(n.Id).Transform is { } t ? t.Matrix.M32 : 0;

    [Fact]
    public void Each_tab_has_a_stack_of_its_own_and_keeps_where_it_was() => OnPhone(() =>
    {
        ScreenPath<string>[] paths = [new("Home"), new("Search")];
        var stacks = new ScreenStack<string>[2];
        var tab = Signal(0);
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Div().Flex1().MinH(0).Children([.. paths.Select((path, i) =>
                (stacks[i] = new ScreenStack<string>(path, static s => Div().SizeFull().Child(TextField(Signal("")).H(40).Label("Field of " + s.Value)))).Host(
                    Div().SizeFull().Hidden(() => tab.Value != i)))]),
            Div().H(50).FlexNone().FlexRow().Children([.. paths.Select((path, i) =>
                Div().Flex1().H(50).Role(Role.Tab).Label("Tab " + i).OnClick(_ =>
                {
                    if (tab.Peek() == i)
                    {
                        path.PopToRoot();
                    }

                    tab.Value = i;
                }))])), new Size(400, 800));
        w.Draw();
        paths[0].Push("Song");
        w.Advance(TimeSpan.FromSeconds(1));
        w.Click(w.Get(Role.TextField, "Field of Song"));
        w.Type("abc");
        w.Click(w.Get(Role.Tab, "Tab 1"));
        w.Draw();
        w.QueryAll(Role.TextField, "Field of Song").Should().BeEmpty();
        w.Get(Role.TextField, "Field of Search");

        paths[0].Push("Artist");
        stacks[0].Front.Value.Should().Be("Artist");
        stacks[0].IsMoving.Should().BeFalse("a hidden stack goes there at once");
        w.Draw();
        w.Focused.Store.Within(w.Focused.Id, stacks[0].HostNode.Id).Should().BeFalse("and asks for no focus");
        paths[0].Pop();
        stacks[0].IsMoving.Should().BeFalse();
        w.Click(w.Get(Role.Tab, "Tab 0"));
        w.Draw();
        w.Get(Role.TextField, "Field of Song");
        stacks[0].Front.Value.Should().Be("Song");
        w.Click(w.Get(Role.Tab, "Tab 0"));
        w.Advance(TimeSpan.FromSeconds(1));
        paths[0].Current.Should().Be("Home", "a second press goes to the root");
        w.Get(Role.TextField, "Field of Home");
    });
}
