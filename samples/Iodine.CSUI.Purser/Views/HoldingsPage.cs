using System.Globalization;

using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>What is held, in the skin's own table.</summary>
sealed class HoldingsPage(Book book)
{
    public Node Build()
    {
        var sort = Signal<SortDescriptor?>(new SortDescriptor("value", SortDirection.Descending));
        var held = Memo<IReadOnlyList<Holding>>(() => Sorted(book.Holdings, sort.Value));
        var rows = new ListCollection<Holding, string>(() => held.Value, static h => h.Symbol, static h => h.Name);
        var (value, cost) = (book.Holdings.Sum(static h => h.Value), book.Holdings.Sum(static h => h.Cost));
        return Div().FlexCol().Flex1().MinH(0).Gap(20).P(24).Children(
            Div().FlexCol().Gap(4).FlexNone().Children(
                Win.TextBlock("Holdings", WinTextStyle.Title).Heading(),
                Text($"{Money.Plain(value)} held, {Money.Signed(value - cost)} on {Money.Plain(cost)} paid"),
                Look.Caption("The prices are made up and don’t move.")),
            Win.Table(new Table<string>(rows, sort: sort), rows,
            [
                new("Symbol", static h => Text(h.Symbol).SemiBold(), 90, "symbol"),
                new("Name", static h => Text(h.Name).NoWrap().Truncate(), 180, "name", Fills: true),
                new("Kind", static h => Look.Muted(Text(h.Kind)), 110, "kind"),
                new("Quantity", static h => Text(h.Quantity.ToString("N2", CultureInfo.InvariantCulture)).NoWrap(), 100, "quantity") { Align = Alignment.End },
                new("Price", static h => Text(Money.Plain(h.Price)).NoWrap(), 100, "price") { Align = Alignment.End },
                new("Value", static h => Text(Money.Plain(h.Value)).NoWrap(), 120, "value") { Align = Alignment.End },
                new("Gain", static h => Look.Tinted(Text(Money.Signed(h.Gain)), () => h.Gain), 120, "gain") { Align = Alignment.End },
            ], new WinTableOptions<Holding> { Label = "Holdings" }).Flex1().MinH(0));
    }

    static IReadOnlyList<Holding> Sorted(IReadOnlyList<Holding> all, SortDescriptor? sort)
    {
        IEnumerable<Holding> up = sort?.Column switch
        {
            "symbol" => all.OrderBy(static h => h.Symbol, StringComparer.Ordinal),
            "name" => all.OrderBy(static h => h.Name, StringComparer.OrdinalIgnoreCase),
            "kind" => all.OrderBy(static h => h.Kind, StringComparer.OrdinalIgnoreCase),
            "quantity" => all.OrderBy(static h => h.Quantity),
            "price" => all.OrderBy(static h => h.Price),
            "gain" => all.OrderBy(static h => h.Gain),
            _ => all.OrderBy(static h => h.Value),
        };
        return [.. sort?.Direction == SortDirection.Descending ? up.Reverse() : up];
    }
}
