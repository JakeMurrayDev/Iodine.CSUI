using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The rule <see cref="BackgroundDeclarationTests"/> holds for a background, for every property that can be bound: the
/// last declaration on a node replaces the one before it, and the binding it replaces is gone. Each case is compared with
/// a node that only ever had the last declaration.
/// </summary>
public class DeclarationTests
{
    static readonly Rgba Red = new(1, 0, 0, 1), Blue = new(0, 0, 1, 1);

    /// <summary>One property: how it is bound to a flag, how it is set to what a flag gives, if it can be, and how it reads back.</summary>
    public sealed record Property(string Name, Func<Node, Func<bool>, Node> Bind, Func<Node, bool, Node>? Set, Func<Node, object?> Read, Func<Node>? Make = null)
    {
        public override string ToString() => Name;
    }

    static Rgba Color(bool on) => on ? Red : Blue;

    static string Words(bool on) => on ? "on" : "off";

    static Node ChildOf(Node n, int index) => index == 0 ? n.FirstChild : n.FirstChild.NextSibling;

    static Func<Node, object?> Access(Func<AccessInfo, object?> read) => n => n.Store.AccessOf(n.Id) is { } a ? read(a) : null;

    static Func<Node, object?> Effect(Func<NodeEffects, object?> read) => n => read(n.Store.EffectsRef(n.Id));

    static object? SideColors(Node n) =>
        (n.Style.BorderColor, n.Style.BorderTopColor, n.Style.BorderRightColor, n.Style.BorderBottomColor, n.Style.BorderLeftColor);

    static readonly Property[] All =
    [
        new("TextColor", static (n, on) => n.TextColor(() => Color(on())), static (n, on) => n.TextColor(Color(on)), static n => n.Store.TextColorOf(n.Id)),
        new("TextColor token", static (n, on) => n.TextColor(_ => Color(on())), static (n, on) => n.TextColor(Color(on)), static n => n.Store.TextColorOf(n.Id)),
        new("BorderColor", static (n, on) => n.BorderColor(() => Color(on())), static (n, on) => n.BorderColor(Color(on)), static n => n.Style.BorderColor),
        new("BorderColor token", static (n, on) => n.BorderColor(_ => Color(on())), static (n, on) => n.BorderColor(Color(on)), static n => n.Style.BorderColor),
        new("BorderTColor", static (n, on) => n.BorderTColor(() => Color(on())), static (n, on) => n.BorderTColor(Color(on)), SideColors),
        new("BorderRColor", static (n, on) => n.BorderRColor(() => Color(on())), static (n, on) => n.BorderRColor(Color(on)), SideColors),
        new("BorderBColor", static (n, on) => n.BorderBColor(() => Color(on())), static (n, on) => n.BorderBColor(Color(on)), SideColors),
        new("BorderLColor", static (n, on) => n.BorderLColor(() => Color(on())), static (n, on) => n.BorderLColor(Color(on)), SideColors),
        new("BorderSColor", static (n, on) => n.BorderSColor(() => Color(on())), static (n, on) => n.BorderSColor(Color(on)), SideColors),
        new("BorderEColor", static (n, on) => n.BorderEColor(() => Color(on())), static (n, on) => n.BorderEColor(Color(on)), SideColors),
        new("BorderTColor token", static (n, on) => n.BorderTColor(_ => Color(on())), static (n, on) => n.BorderTColor(Color(on)), SideColors),
        new("BorderSColor token", static (n, on) => n.BorderSColor(_ => Color(on())), static (n, on) => n.BorderSColor(Color(on)), SideColors),
        new("BorderTColor, then BorderColor", static (n, on) => n.BorderTColor(() => Color(on())), static (n, on) => n.BorderColor(Color(on)), SideColors),
        new("Hidden", static (n, on) => n.Hidden(on), static (n, on) => n.Hidden(on), static n => n.Style.Hidden),
        new("PartHidden", static (n, on) => n.PartHidden(on), null, static n => n.Style.Hidden),
        new("MoreSafeArea", static (n, on) => n.MoreSafeArea(() => new Edges(on() ? 8 : 4, 0, 0, 0)), static (n, on) => n.MoreSafeArea(new Edges(on ? 8 : 4, 0, 0, 0)), static n => n.Style.Padding),
        new("Opacity", static (n, on) => n.Opacity(() => on() ? 0.5f : 0.25f), static (n, on) => n.Opacity(on ? 0.5f : 0.25f), Effect(static e => e.Opacity)),
        new("Transform", static (n, on) => n.Transform(() => CSUI.Transform.Scale(on() ? 2 : 3)), static (n, on) => n.Transform(CSUI.Transform.Scale(on ? 2 : 3)), Effect(static e => e.Transform)),
        new("BackdropBlur", static (n, on) => n.BackdropBlur(() => on() ? 4 : 8), static (n, on) => n.BackdropBlur(on ? 4 : 8), Effect(static e => e.Backdrop)),
        new("Glass", static (n, on) => n.Glass(() => on() ? Glass.Clear : Glass.Regular), static (n, on) => n.Glass(on ? Glass.Clear : Glass.Regular), Effect(static e => e.Glass?.Paint)),
        new("PointerPassThrough", static (n, on) => n.PointerPassThrough(on), static (n, on) => n.PointerPassThrough(on), Effect(static e => e.PassThrough)),
        new("Inert", static (n, on) => n.Inert(on), static (n, on) => n.Inert(on), Effect(static e => e.Inert)),
        new("KeepScreenOn", static (n, on) => n.KeepScreenOn(on), static (n, _) => n.KeepScreenOn(), static n => n.Store.ScreenKeepers.Contains(n)),
        new("Disabled", static (n, on) => n.Disabled(on), static (n, on) => n.Disabled(on), static n => n.Store.IsDisabled(n.Id)),
        new("ReadOnly", static (n, on) => n.ReadOnly(on), static (n, on) => n.ReadOnly(on), static n => n.Store.EditorRef(n.Id).ReadOnly, static () => TextField()),
        new("Revealed", static (n, on) => n.Revealed(on), static (n, on) => n.Revealed(on), static n => n.Store.EditorRef(n.Id).Secret!.Revealed, static () => SecureField()),
        new("Label", static (n, on) => n.Label(() => Words(on())), static (n, on) => n.Label(Words(on)), Access(static a => a.Label)),
        new("Description", static (n, on) => n.Description(() => Words(on())), static (n, on) => n.Description(Words(on)), Access(static a => a.Description)),
        new("PartDescription", static (n, on) => n.PartDescription(() => Words(on())), null, Access(static a => a.PartDescription)),
        new("AccessibilityHidden", static (n, on) => n.AccessibilityHidden(on), static (n, on) => n.AccessibilityHidden(on), static n => n.Store.AccessOf(n.Id)?.Hidden ?? false),
        new("AccessibilityModal", static (n, on) => n.AccessibilityModal(on), null, Access(static a => a.Modal)),
        new("AccessValue", static (n, on) => n.AccessValue(() => Words(on())), null, Access(static a => a.Value)),
        new("AccessValue written", static (n, on) => n.AccessValue(t => t.Append(Words(on()))), null, Access(static a => a.Value)),
        new("AccessLevel", static (n, on) => n.AccessLevel(() => on() ? 1 : 2), null, Access(static a => a.Level)),
        new("Range", static (n, on) => n.Range(() => on() ? 1 : 2, 0, 9), null, Access(static a => a.Range)),
        new("Current", static (n, on) => n.Current(on), null, Access(static a => a.Current)),
        new("Checked", static (n, on) => n.Checked(() => on()), null, static n => (n.Store.AccessOf(n.Id)!.Checked, n.Store.StatesNow(n.Id))),
        new("Selected", static (n, on) => n.Selected(on), null, static n => (n.Store.AccessOf(n.Id)!.Selected, n.Store.StatesNow(n.Id))),
        new("Expanded", static (n, on) => n.Expanded(on), null, static n => (n.Store.AccessOf(n.Id)!.Expanded, n.Store.StatesNow(n.Id))),
        new("Expandable", static (n, on) => n.Expandable(() => on()), null, static n => (n.Store.AccessOf(n.Id)!.Expanded, n.Store.StatesNow(n.Id))),
        new("W", static (n, on) => n.W(() => on() ? 30 : 60), static (n, on) => n.W(on ? 30 : 60), static n => n.Style.Width),
        new("H", static (n, on) => n.H(() => on() ? 30 : 60), static (n, on) => n.H(on ? 30 : 60), static n => n.Style.Height),
        new("Size", static (n, on) => n.Size(() => on() ? 30 : 60), static (n, on) => n.Size(on ? 30 : 60), static n => (n.Style.Width, n.Style.Height)),
        new("MinW", static (n, on) => n.MinW(() => on() ? 30 : 60), static (n, on) => n.MinW(on ? 30 : 60), static n => n.Style.MinWidth),
        new("MinH", static (n, on) => n.MinH(() => on() ? 30 : 60), static (n, on) => n.MinH(on ? 30 : 60), static n => n.Style.MinHeight),
        new("MaxW", static (n, on) => n.MaxW(() => on() ? 30 : 60), static (n, on) => n.MaxW(on ? 30 : 60), static n => n.Style.MaxWidth),
        new("MaxH", static (n, on) => n.MaxH(() => on() ? 30 : 60), static (n, on) => n.MaxH(on ? 30 : 60), static n => n.Style.MaxHeight),
        new("P", static (n, on) => n.P(() => on() ? 30 : 60), static (n, on) => n.P(on ? 30 : 60), static n => n.Style.Padding),
        new("Px", static (n, on) => n.Px(() => on() ? 30 : 60), static (n, on) => n.Px(on ? 30 : 60), static n => n.Style.Padding),
        new("Py", static (n, on) => n.Py(() => on() ? 30 : 60), static (n, on) => n.Py(on ? 30 : 60), static n => n.Style.Padding),
        new("Pt", static (n, on) => n.Pt(() => on() ? 30 : 60), static (n, on) => n.Pt(on ? 30 : 60), static n => n.Style.Padding),
        new("Pr", static (n, on) => n.Pr(() => on() ? 30 : 60), static (n, on) => n.Pr(on ? 30 : 60), static n => n.Style.Padding),
        new("Pb", static (n, on) => n.Pb(() => on() ? 30 : 60), static (n, on) => n.Pb(on ? 30 : 60), static n => n.Style.Padding),
        new("Pl", static (n, on) => n.Pl(() => on() ? 30 : 60), static (n, on) => n.Pl(on ? 30 : 60), static n => n.Style.Padding),
        new("Ps", static (n, on) => n.Ps(() => on() ? 30 : 60), static (n, on) => n.Ps(on ? 30 : 60), static n => n.Style.Padding),
        new("Pe", static (n, on) => n.Pe(() => on() ? 30 : 60), static (n, on) => n.Pe(on ? 30 : 60), static n => n.Style.Padding),
        new("Ms", static (n, on) => n.Ms(() => on() ? 30 : 60), static (n, on) => n.Ms(on ? 30 : 60), static n => n.Style.Margin),
        new("Me", static (n, on) => n.Me(() => on() ? 30 : 60), static (n, on) => n.Me(on ? 30 : 60), static n => n.Style.Margin),
        new("M", static (n, on) => n.M(() => on() ? 30 : 60), static (n, on) => n.M(on ? 30 : 60), static n => n.Style.Margin),
        new("Mt", static (n, on) => n.Mt(() => on() ? 30 : 60), static (n, on) => n.Mt(on ? 30 : 60), static n => n.Style.Margin),
        new("Mr", static (n, on) => n.Mr(() => on() ? 30 : 60), static (n, on) => n.Mr(on ? 30 : 60), static n => n.Style.Margin),
        new("Mb", static (n, on) => n.Mb(() => on() ? 30 : 60), static (n, on) => n.Mb(on ? 30 : 60), static n => n.Style.Margin),
        new("Ml", static (n, on) => n.Ml(() => on() ? 30 : 60), static (n, on) => n.Ml(on ? 30 : 60), static n => n.Style.Margin),
        new("Mx", static (n, on) => n.Mx(() => on() ? 30 : 60), static (n, on) => n.Mx(on ? 30 : 60), static n => n.Style.Margin),
        new("My", static (n, on) => n.My(() => on() ? 30 : 60), static (n, on) => n.My(on ? 30 : 60), static n => n.Style.Margin),
        new("Top", static (n, on) => n.Top(() => on() ? 30 : 60), static (n, on) => n.Top(on ? 30 : 60), static n => n.Style.Inset),
        new("Right", static (n, on) => n.Right(() => on() ? 30 : 60), static (n, on) => n.Right(on ? 30 : 60), static n => n.Style.Inset),
        new("Bottom", static (n, on) => n.Bottom(() => on() ? 30 : 60), static (n, on) => n.Bottom(on ? 30 : 60), static n => n.Style.Inset),
        new("Left", static (n, on) => n.Left(() => on() ? 30 : 60), static (n, on) => n.Left(on ? 30 : 60), static n => n.Style.Inset),
        new("Start", static (n, on) => n.Start(() => on() ? 30 : 60), static (n, on) => n.Start(on ? 30 : 60), static n => n.Style.Inset),
        new("End", static (n, on) => n.End(() => on() ? 30 : 60), static (n, on) => n.End(on ? 30 : 60), static n => n.Style.Inset),
        new("FlexBasis", static (n, on) => n.FlexBasis(() => on() ? 30 : 60), static (n, on) => n.FlexBasis(on ? 30 : 60), static n => n.Style.FlexBasis),
        new("Gap", static (n, on) => n.Gap(() => on() ? 30 : 60), static (n, on) => n.Gap(on ? 30 : 60), static n => (n.Style.RowGap, n.Style.ColumnGap)),
        new("GapX", static (n, on) => n.GapX(() => on() ? 30 : 60), static (n, on) => n.GapX(on ? 30 : 60), static n => (n.Style.RowGap, n.Style.ColumnGap)),
        new("GapY", static (n, on) => n.GapY(() => on() ? 30 : 60), static (n, on) => n.GapY(on ? 30 : 60), static n => (n.Style.RowGap, n.Style.ColumnGap)),
        new("TextSize", static (n, on) => n.TextSize(() => on() ? 30 : 60), static (n, on) => n.TextSize(on ? 30 : 60), static n => n.Style.FontSize),
        new("TextSize, then a named size", static (n, on) => n.TextSize(() => on() ? 22 : 60), static (n, _) => n.TextXl(), static n => n.Style.FontSize),
        new("ActiveDescendant", static (n, on) => n.ActiveDescendant(() => ChildOf(n, on() ? 0 : 1)), null,
            static n => n.Store.ActiveDescendantOf(n.Id) == ChildOf(n, 0), static () => Div().Focusable().Children(Div().Role(Role.Option), Div().Role(Role.Option))),
        new("Controls", static (n, on) => n.Controls(() => ChildOf(n, on() ? 0 : 1)), null,
            static n => n.Store.ControlsOf(n.Id) == ChildOf(n, 0), static () => Div().Role(Role.Button).Children(Div().Role(Role.Group), Div().Role(Role.Group))),
        new("Expanded, then Expandable", static (n, on) => n.Expandable(() => on()), static (n, on) => n.Expanded(() => on), static n => (n.Store.AccessOf(n.Id)!.Expanded, n.Store.StatesNow(n.Id))),
    ];

    public static TheoryData<string, bool, bool> Cases()
    {
        var data = new TheoryData<string, bool, bool>();
        foreach (var p in All)
        {
            data.Add(p.Name, true, false);
            data.Add(p.Name, true, true);
            if (p.Set is not null)
            {
                data.Add(p.Name, false, false);
                data.Add(p.Name, false, true);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_last_declaration_of_a_property_replaces_the_one_before_it(string name, bool bound, bool mounted) => TestWindow.Run(() =>
    {
        var p = All.Single(x => x.Name == name);
        Signal<bool> first = Signal(true), second = Signal(true);
        int runs = 0;
        Node tested = default, reference = default;
        Node Make() => (p.Make?.Invoke() ?? Div()).Size(40).Border();
        Node Second(Node n) => bound ? p.Bind(n, () => second.Value) : p.Set!(n, true);

        using var w = new TestWindow(() =>
        {
            tested = p.Bind(Make(), () => { runs++; return first.Value; });
            reference = Second(Make());
            return Div().Children(mounted ? tested : Second(tested), reference);
        });
        if (mounted)
        {
            first.Value = false;
            w.Draw();
            Second(tested);
        }

        void Same(string when) => Describe(p.Read(tested)).Should().Be(Describe(p.Read(reference)), when);
        w.Draw();
        Same("the last declaration shows");

        int before = runs;
        first.Value = !first.Peek();
        w.Draw();
        Same("a replaced binding doesn't come back");
        first.Value = !first.Peek();
        w.Draw();
        Same("a replaced binding doesn't come back");
        runs.Should().Be(before, "a replaced binding never runs again");

        second.Value = false;
        w.Draw();
        Same("the last declaration goes on");
    });

    [Fact]
    public void A_later_declaration_takes_only_what_it_sets() => TestWindow.Run(() =>
    {
        var v = Signal(8f);
        Node sides = default, size = default, gap = default, rest = default;
        using var w = new TestWindow(() => Div().Children(
            sides = Div().P(() => v.Value).Px(4),
            size = Div().Size(() => v.Value).H(50),
            gap = Div().Gap(() => v.Value).GapX(() => v.Value * 2),
            rest = Div().M(() => v.Value).Mx(1).My(2)));
        int live = sides.Store.Graph.LiveNodes;
        foreach (float now in new[] { 8f, 12f, 8f })
        {
            v.Value = now;
            w.Draw();
            sides.Style.Padding.Should().Be(new Edges(now, 4, now, 4));
            (size.Style.Width, size.Style.Height).Should().Be((now, 50));
            (gap.Style.RowGap, gap.Style.ColumnGap).Should().Be((now, now * 2));
            rest.Style.Margin.Should().Be(new Edges(2, 1, 2, 1));
        }

        sides.Py(3);
        sides.Store.Graph.LiveNodes.Should().Be(live - 1, "the binding goes once nothing it set is left to it");
        v.Value = 20;
        w.Draw();
        sides.Style.Padding.Should().Be(new Edges(3, 4, 3, 4));
    });

    [Fact]
    public void A_general_binding_declares_when_it_is_made_and_only_writes_after() => TestWindow.Run(() =>
    {
        Signal<float> a = Signal(10f), b = Signal(20f);
        Node later = default, earlier = default;
        using var w = new TestWindow(() => Div().Children(
            later = Div().W(() => a.Value).Bind(() => b.Value, static (n, v) => n.W(v)),
            earlier = Div().Bind(() => b.Value, static (n, v) => n.W(v)).W(() => a.Value)));
        a.Value = 11;
        w.Draw();
        later.Style.Width.Should().Be((Length)20, "the general binding came last, so it replaced the bound width");
        earlier.Style.Width.Should().Be((Length)11);

        b.Value = 21;
        a.Value = 12;
        w.Draw();
        later.Style.Width.Should().Be((Length)21);
        earlier.Style.Width.Should().Be((Length)12, "running again doesn't take the width from a later declaration");
    });

    [Fact]
    public void A_plain_text_colour_recolours_the_text_under_a_node_that_had_a_bound_one() => TestWindow.Run(() =>
    {
        Node box = default;
        using var w = new TestWindow(() => Div().Child(box = Div().TextColor(static () => Blue).Child(Text("words"))));
        w.Draw();
        box.TextColor(Red);
        w.Draw();
        var scene = w.Window.Scene;
        Enumerable.Range(0, scene.SpriteCount).Select(scene.SpriteColor).Distinct().Should().Equal(Red);
    });

    [Fact]
    public void A_bound_size_moves_with_its_transition_and_shares_its_style_again() => TestWindow.Run(() =>
    {
        var wide = Signal(false);
        var boxes = new Node[50];
        Node moving = default;
        using var w = new TestWindow(() =>
        {
            var root = Div().Children(
                moving = Div().W(() => wide.Value ? 200 : 100).Transition(StyleProps.Width, 100, Easing.Linear),
                Div().W(40).H(5));
            for (int i = 0; i < boxes.Length; i++)
            {
                root.Child(boxes[i] = Div().W(() => wide.Value ? 80 : 40).H(5));
            }

            return root;
        });
        w.Draw();
        int styles = UI.LiveCounts.Styles;
        wide.Value = true;
        w.Draw();
        boxes[7].WindowBounds().Box.Width.Should().Be(80);
        w.Advance(TimeSpan.FromMilliseconds(50));
        moving.Style.Width.Value.Should().BeInRange(120, 180);
        w.Advance(TimeSpan.FromMilliseconds(80));
        moving.Style.Width.Should().Be((Length)200);

        wide.Value = false;
        w.Advance(TimeSpan.FromMilliseconds(130));
        UI.LiveCounts.Styles.Should().Be(styles, "a size back where it was shares the style of the box that kept it");
    });

    [Fact]
    public void A_bound_size_under_a_state_style_is_the_base_it_goes_back_to() => TestWindow.Run(() =>
    {
        var width = Signal(40f);
        Node box = default;
        using var w = new TestWindow(() => Div().Child(box = Div().H(40).W(() => width.Value).Hover(static s => s.W(99))));
        w.Draw();
        w.Hover(box);
        box.Style.Width.Should().Be((Length)99);
        width.Value = 50;
        w.Draw();
        box.Style.Width.Should().Be((Length)99);
        w.Hover(new Point(300, 300));
        box.Style.Width.Should().Be((Length)50);
    });

    [Fact]
    public void A_later_modal_layer_or_bound_signal_replaces_the_one_before_it() => TestWindow.Run(() =>
    {
        Signal<bool> first = Signal(true), second = Signal(false);
        Node box = default;
        using var w = new TestWindow(() => Div().Child(box = Div().Size(40)
            .Hidden(first).Hidden(second)
            .Modal(() => first.Value ? ModalMode.TrapFocus : ModalMode.None)
            .Modal(() => second.Value ? ModalMode.TrapFocus : ModalMode.None)));
        foreach (var (a, b) in new[] { (true, false), (false, false), (true, true), (false, true), (true, false) })
        {
            first.Value = a;
            second.Value = b;
            w.Draw();
            (box.Style.Hidden, box.Store.HasModals).Should().Be((b, b), "only the last declaration counts, with {0} and {1}", a, b);
        }
    });

    /// <summary>Methods that take a function or a signal and bind no property: they build children, carry data or handle events. That the last counts for a field that commits, <see cref="CommittingFieldTests"/> says.</summary>
    static readonly string[] NotProperties = ["Bind", "Commits", "DragOut", "Draggable", "ErrorBoundary", "For", "NativeContextMenu", "OnAccessAction", "OnPenGesture", "OnWindowKeyDown", "Show", "ShowFollowing", "Suspense"];

    [Fact]
    public void Every_property_that_can_be_bound_is_held_to_the_rule_here()
    {
        var bound =
            from type in typeof(Node).Assembly.GetExportedTypes()
            from m in type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            where m.IsDefined(typeof(ExtensionAttribute), false)
            let p = m.GetParameters()
            where p.Length > 1 && m.ReturnType == p[0].ParameterType && p[1].ParameterType is { IsGenericType: true } second
                && (second.Name.StartsWith("Func`", StringComparison.Ordinal) || second.GetGenericTypeDefinition() == typeof(Signal<>))
                && (p[0].ParameterType == typeof(Node) || p[0].ParameterType.IsGenericMethodParameter)
            select m.Name;
        var held = All.Select(p => p.Name.Split(' ', ',')[0]).Append(nameof(NodeExtensions.Bg)).Append(nameof(ModalLayers.Modal));

        bound.Except(NotProperties).Distinct().Order().Should().Equal(held.Distinct().Order());
    }

    static string Describe(object? value) => string.Create(CultureInfo.InvariantCulture, $"{value}");
}
