using System.Globalization;

using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>Where the money stands: what there is, this month's, and where it goes.</summary>
sealed class OverviewPage(PurserApp app)
{
    const int Months = 12;
    const float ChartHeight = 150;

    public Node Build()
    {
        var month = DateRange.MonthOf(app.Today);
        var thisMonth = Memo<IReadOnlyList<Transaction>>(() => [.. app.Book.All.Where(t => month.Contains(t.Date))]);
        decimal holdings = app.Book.Holdings.Sum(static h => h.Value);
        return Div().FlexCol().Flex1().MinH(0).OverflowYScroll().Child(Div().FlexCol().Gap(20).P(24).Children(
            Win.TextBlock("Overview", WinTextStyle.Title).Heading(),
            Div().FlexRow().FlexWrap().Gap(16).Children(
                Figure("Cash and holdings", () => Money.Plain(app.Book.All.Sum(static t => t.Amount) + holdings), () => $"{Money.Plain(holdings)} of it held"),
                Figure("In this month", () => Money.Plain(thisMonth.Value.Where(static t => t.Amount > 0).Sum(static t => t.Amount)), () => month.First.ToString("MMMM yyyy", CultureInfo.InvariantCulture)),
                Figure("Out this month", () => Money.Plain(-thisMonth.Value.Where(static t => t.Amount < 0).Sum(static t => t.Amount)), () => $"{thisMonth.Value.Count(static t => t.Amount < 0)} payments"),
                Uncategorised()),
            Div().FlexRow().FlexWrap().Gap(16).ItemsStretch().Children(SpentByMonth(), SpentOn(thisMonth)),
            Latest()));
    }

    static Node Panel(string title, Node content) => Look.Card(Div().FlexCol().Gap(14).P(20)).Role(Role.Group).Label(title).Children(
        Win.TextBlock(title, WinTextStyle.BodyStrong), content);

    static Node Figure(string name, Func<string> value, Func<string> more) => Look.Card(Div().FlexCol().Gap(4).P(20).Flex1().MinW(200)).Role(Role.Group).Label(name).Children(
        Look.Muted(Text(name)), Win.TextBlock(value, WinTextStyle.Subtitle).NoWrap(), Look.Muted(Text(more).TextSize(12)));

    Node Uncategorised() => Look.Card(Div().FlexCol().Gap(4).P(20).Flex1().MinW(200)).Role(Role.Group).Label("Without a category").Children(
        Look.Muted(Text("Without a category")),
        Win.TextBlock(() => app.Book.All.Count(static t => t.Category == Categories.None).ToString("N0", CultureInfo.InvariantCulture), WinTextStyle.Subtitle),
        Win.HyperlinkButton("Show them").Ms(-11).SelfStart().OnClick(_ =>
        {
            app.Ledger.Filter.Clear();
            app.Ledger.Filter.OnlyUncategorised.Value = true;
            app.Page.Value = Page.Transactions;
        }));

    Node SpentByMonth()
    {
        var first = new DateOnly(app.Today.Year, app.Today.Month, 1).AddMonths(1 - Months);
        var spent = Memo<IReadOnlyList<decimal>>(() =>
        {
            var by = new decimal[Months];
            foreach (var t in app.Book.All)
            {
                int at = (t.Date.Year - first.Year) * 12 + t.Date.Month - first.Month;
                if (t.Amount < 0 && at is >= 0 and < Months)
                {
                    by[at] -= t.Amount;
                }
            }

            return by;
        });
        // one line across the chart, at a round number under the highest
        decimal Most() => Math.Max(spent.Value.Max(), 1);
        decimal Mark() => Math.Max(Math.Floor(Most() / 1000) * 1000, 500);
        float Tall(decimal amount) => (float)(amount / Most()) * (ChartHeight - Preferences.TextSizeOf(20));
        return Panel("Spent each month", Div().FlexCol().Gap(6).Children(
            Div().H(ChartHeight).Children(
                Div().Absolute().Start(0).End(0).Bottom(0).H(() => Tall(Mark())).BorderT(1).BorderColor(static t => t.Border)
                    .Child(Look.Muted(Text(() => Money.Whole(Mark())).TextSize(11)).Absolute().Start(0).Top(static () => -Preferences.TextSizeOf(16))),
                Div().HFull().FlexRow().ItemsEnd().Gap(6).Children([.. Enumerable.Range(0, Months).Select(i => Bar(first.AddMonths(i), () => spent.Value[i], () => Tall(spent.Value[i])))])),
            Div().FlexRow().Gap(6).Children([.. Enumerable.Range(0, Months).Select(i =>
                Look.Caption(first.AddMonths(i).ToString("MMM", CultureInfo.InvariantCulture)).Flex1().TextAlign(TextAlign.Center).AccessibilityHidden())]))).FlexGrow(3).FlexBasis(480).MinW(Length.Text(400));
    }

    static Node Bar(DateOnly month, Func<decimal> spent, Func<Length> height)
    {
        string name = month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        string Says() => $"{name}: {Money.Plain(spent())}";
        return Win.ToolTip(Div().Flex1().H(ChartHeight).FlexCol().JustifyEnd().ItemsCenter().Role(Role.Image).Label(Says).Child(
            Div().W(Length.Fraction(0.7f)).MaxW(28).Rounded(new Corners(4, 4, 0, 0)).Bg(static t => t.Accent).H(height)), Says);
    }

    static Node SpentOn(Memo<IReadOnlyList<Transaction>> thisMonth)
    {
        var by = Memo<IReadOnlyList<(string Category, decimal Spent)>>(() =>
        {
            var spent = new Dictionary<string, decimal>();
            foreach (var t in thisMonth.Value)
            {
                foreach (var (category, amount) in t.IsSplit ? t.Splits.Select(static s => (s.Category, s.Amount)) : [(t.Category, t.Amount)])
                {
                    if (amount < 0)
                    {
                        spent[category] = spent.GetValueOrDefault(category) - amount;
                    }
                }
            }

            return [.. spent.OrderByDescending(static s => s.Value).Take(6).Select(static s => (s.Key, s.Value))];
        });
        return Panel("Where it went this month", Div().FlexCol().Gap(12).For(() => by.Value, item => Div().FlexCol().Gap(6).Children(
                Div().FlexRow().Children(Text(item.Category).Flex1(), Text(Money.Plain(item.Spent)).NoWrap()),
                Win.ProgressBar(() => (double)item.Spent, 0, (double)by.Peek()[0].Spent).WFull().Label(item.Category)))
            .Show(() => by.Value.Count == 0, static () => Look.Muted(Text("Nothing yet this month.")))).FlexGrow(2).FlexBasis(300).MinW(Length.Text(200));
    }

    Node Latest()
    {
        var latest = Memo<IReadOnlyList<Transaction>>(() => [.. app.Book.All.OrderByDescending(static t => t.Date).ThenByDescending(static t => t.Id).Take(6)]);
        return Panel("Latest", Div().FlexCol().Gap(12).Children(
            Div().FlexCol().Gap(10).Role(Role.List).Label("Latest transactions").For(() => latest.Value, static t => Div().FlexRow().Gap(12).Role(Role.ListItem).Children(
                Look.Muted(Text(DateRange.Day(t.Date)).NoWrap()).W(Length.Text(96)).FlexNone(),
                Text(t.Payee).NoWrap().Truncate().Flex1().MinW(0),
                Look.Muted(Text(t.IsSplit ? "Split" : t.Category).NoWrap()).W(Length.Text(120)).FlexNone(),
                Div().W(Length.Text(104)).FlexNone().FlexRow().JustifyEnd().Child(Look.Tinted(Text(Money.Signed(t.Amount)), () => t.Amount)))),
            Win.HyperlinkButton("See every transaction").Ms(-11).SelfStart().OnClick(_ => app.Page.Value = Page.Transactions)));
    }
}
