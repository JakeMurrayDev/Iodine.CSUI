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
            // the skin's columns grow with the text and its table doesn't scroll sideways, so this does
            Div().FlexCol().Flex1().MinH(0).OverflowXScroll().Child(Win.Table(rows,
            [
                new("Symbol", static h => Text(h.Symbol).SemiBold(), 90, "symbol"),
                new("Name", static h => Text(h.Name).NoWrap().Truncate(), 180, "name", Fills: true),
                new("Kind", static h => Look.Muted(Text(h.Kind)), 110, "kind"),
                new("Quantity", static h => Number(h.Quantity.ToString("N2", CultureInfo.InvariantCulture)), 100, "quantity"),
                new("Price", static h => Number(Money.Plain(h.Price)), 100, "price"),
                new("Value", static h => Number(Money.Plain(h.Value)), 120, "value"),
                new("Gain", static h => Number(Look.Tinted(Text(Money.Signed(h.Gain)), () => h.Gain)), 120, "gain"),
            ], new SelectionModel<string>(SelectionMode.Single), sort, "Holdings").Flex1().MinH(0).MinW(() => 900 * Preferences.TextSizeOf(14) / 14)));
    }

    static Node Number(string text) => Number(Text(text).NoWrap());

    /// <remarks>The skin starts every column's title at its start, so numbers that end their column stand apart from their title.</remarks>
    static Node Number(Node text) => Div().Flex1().FlexRow().JustifyEnd().Child(text);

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
