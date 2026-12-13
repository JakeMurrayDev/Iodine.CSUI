using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tracker;

/// <summary>What a card carries while it is dragged.</summary>
public sealed record CardDrag(int Id);

public sealed partial class TrackerApp
{
    /// <summary>The current cycle's issues of one status, in board order.</summary>
    public List<Issue> Column(IssueStatus status, int without = 0)
    {
        var list = new List<Issue>();
        foreach (var issue in Store.ById)
        {
            if (issue is { Cycle: true } && issue.Status == status && issue.Id != without)
            {
                list.Add(issue);
            }
        }

        list.Sort(static (a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Id.CompareTo(b.Id));
        return list;
    }

    /// <summary>
    /// Moves a card to a column, saving it now: dropped on another card it takes that card's place, landing after it
    /// when moved down its own column and before it otherwise; dropped on the column it goes last.
    /// </summary>
    public void MoveCard(int id, IssueStatus status, int onto = 0)
    {
        if (Store.Peek(id) is not { } issue)
        {
            return;
        }

        var column = Column(status, without: id);
        double rank;
        int at = onto == 0 ? -1 : column.FindIndex(i => i.Id == onto);
        if (at < 0)
        {
            rank = column.Count == 0 ? 1 : column[^1].Rank + 1;
        }
        else
        {
            bool down = issue.Status == status && issue.Rank < column[at].Rank;
            if (down)
            {
                double next = at + 1 < column.Count ? column[at + 1].Rank : column[at].Rank + 2;
                rank = (column[at].Rank + next) / 2;
            }
            else
            {
                double previous = at > 0 ? column[at - 1].Rank : column[at].Rank - 2;
                rank = (previous + column[at].Rank) / 2;
            }
        }

        var moved = issue with { Status = status, Rank = rank, Updated = DateTime.UtcNow.Ticks };
        Store.Put(moved);
        Rebase(moved);
        _status.Value = $"Moved {issue.Key} to {Names.Of(status)}";
    }

    Node Board()
    {
        Node Card(Issue issue) =>
            Div().FlexCol().Gap(4).Px(10).Py(8).Rounded(8).Border(1).Cursor(CursorStyle.Grab).FlexNone()
                .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
                .Hover(static s => s.BorderColor(static t => t.BorderStrong))
                .Draggable(() => new CardDrag(issue.Id), _ => Div().W(240).Px(10).Py(8).Rounded(8).ShadowLg()
                    .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Child(Text(issue.Title).TextSm()))
                .DragOut(static (CardDrag c) => DragData.Text("TRK-" + c.Id))
                .OnDrop<CardDrag>((moved, _) => MoveCard(moved.Id, issue.Status, issue.Id), accept: moved => moved.Id != issue.Id)
                .DragOver(static s => s.BorderColor(static t => t.Accent))
                .OnClick(c =>
                {
                    if (c.ClickCount == 2)
                    {
                        OpenWindow(issue.Id);
                    }
                })
                .Role(Role.ListItem).Label($"{issue.Key}, {issue.Title}, {Names.Of(issue.Priority)}")
                .Children(
                    Look.Muted(Text(issue.Key).FontMono().TextXs()),
                    Text(issue.Title).TextSm().LineClamp(2),
                    Look.Muted(Text(Names.Of(issue.Priority)).TextXs()));

        Node Lane(IssueStatus status)
        {
            var cards = Memo<IReadOnlyList<Issue>>(() =>
            {
                _ = Store.Version;
                return Column(status);
            });
            return Div().Flex1().MinW(0).FlexCol().Gap(8).P(10).Rounded(10).Border(2).Role(Role.List).Label(Names.Of(status))
                .Bg(static t => t.Background).BorderColor(static t => t.Border)
                .OnDrop<CardDrag>((moved, _) => MoveCard(moved.Id, status), accept: moved => Store.Peek(moved.Id)?.Status != status)
                .DragOver(static s => s.BorderColor(static t => t.Accent).Bg(static t => t.Selection))
                .Children(
                    Look.Muted(Text(b => b.Append(Names.Of(status)).Append(" · ").Append(cards.Value.Count)).TextXs().SemiBold()),
                    Div().Flex1().MinH(0).FlexCol().Gap(6).OverflowYScroll().For<Issue>(() => cards.Value, Card));
        }

        return Div().Flex1().MinH(0).Flex().Gap(12).P(16).Children([.. Names.Statuses.Select(Lane)]);
    }
}
