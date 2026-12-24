using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>The open community's people: the crew, those who are there, and those who aren't.</summary>
sealed class PeopleView(Fleet fleet)
{
    public const float RowHeight = 40;

    /// <summary>A roster at one moment, which is another one after each change, so that the list looks again.</summary>
    sealed class Now(Roster roster) : IReadOnlyList<RosterLine>
    {
        public int Count => roster.Count;

        public RosterLine this[int index] => roster[index];

        public IEnumerator<RosterLine> GetEnumerator() => roster.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    VirtualList<RosterLine>? _list;

    public VirtualList<RosterLine> List => _list!;

    public Node Build()
    {
        _list = VirtualList(IReadOnlyList<RosterLine> () =>
        {
            if (fleet.Open?.Community.People is not { } people)
            {
                return [];
            }

            _ = people.Version.Value;
            return new Now(people);
        }, RowHeight, Row);
        Node view = _list;
        Effect(() =>
        {
            _ = fleet.Open?.Community;
            Untrack(() => _list.ScrollToIndex(0));
        });
        return Div().W(236).FlexNone().MinH(0).FlexCol().BorderS(1).BorderColor(static t => t.Border).Bg(static t => t.Surface)
            .Child(view.Flex1().MinH(0).Px(8).Py(6).Focusable().Role(Role.List).Label("People"));
    }

    Node Row(VirtualRow<RosterLine> row)
    {
        var person = Memo(() =>
        {
            if (row.Item is not { Kind: LineKind.Person, Of: { } people })
            {
                return default;
            }

            _ = people.Version.Value;
            return people.At(row.Item.At);
        });
        bool Is(LineKind kind) => row.Item.Kind == kind;
        return Div().MinH(RowHeight).FlexCol().Role(Role.ListItem).Children(
            Div().MinH(RowHeight).Px(8).Pb(6).FlexRow().ItemsEnd().Hidden(() => Is(LineKind.Person)).Child(
                Text(t =>
                {
                    if (!Is(LineKind.Person))
                    {
                        t.Append(row.Item.Kind switch { LineKind.Crew => "Crew, ", LineKind.Here => "Here, ", _ => "Away from harbor, " }).Append(row.Item.At, "N0");
                    }
                }).TextSize(12).SemiBold().TextColor(static t => t.TextMuted)),
            Div().MinH(RowHeight).Px(8).Gap(10).FlexRow().ItemsCenter().Rounded(6).Hidden(() => !Is(LineKind.Person)).Hover(static s => s.Bg(static t => t.SurfaceRaised)).Children(
                Div().Relative().Opacity(() => person.Value.Presence == Attendance.Offline ? 0.45f : 1).Children(
                    Look.Face(fleet, () => Is(LineKind.Person) && person.Value.Name is not null ? person.Value.Person : -1, 28),
                    Div().Absolute().End(-3).Bottom(-3).Size(11).RoundedFull().Border(2).BorderColor(static t => t.Surface).Bg(t => Look.Of(t, person.Value.Presence))),
                Text(() => person.Value.Name ?? "").TextSize(13.5f).NoWrap().Truncate().MinW(0).Flex1()
                    .TextColor(t => person.Value.Presence == Attendance.Offline ? t.TextMuted : t.Text)
                    .Description(() => person.Value.Presence switch { Attendance.Online => "online", Attendance.Away => "away", Attendance.Busy => "busy", _ => "offline" })));
    }
}
