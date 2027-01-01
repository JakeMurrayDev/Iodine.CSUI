using System.Globalization;

namespace Iodine.CSUI.Purser.Model;

/// <summary>Makes up two years of a household's money. Every name in it is invented.</summary>
static class Seed
{
    sealed record Shop(string Payee, string Category, decimal Least, decimal Most, string Account, string[] Memos, string[] Tags);

    static readonly Shop[] s_shops =
    [
        new("Harbour Grocers", "Groceries", 18, 140, "Everyday", ["Weekly shop", "Bread and milk", "Dinner for six", ""], ["shared"]),
        new("Saltmarsh Bakery", "Groceries", 4, 22, "Everyday", ["Loaf", "Rolls", ""], []),
        new("Northline Rail", "Transport", 6, 88, "Credit card", ["To the office", "Return ticket", ""], ["work", "reimburse"]),
        new("Kestrel Cabs", "Transport", 9, 46, "Credit card", ["Late train", ""], ["work"]),
        new("Gull & Anchor Café", "Eating out", 7, 38, "Credit card", ["Lunch", "Coffee with Sam", ""], ["shared"]),
        new("The Lantern Room", "Eating out", 32, 120, "Credit card", ["Birthday dinner", "Dinner", ""], ["shared"]),
        new("Fairwind Pharmacy", "Health", 5, 42, "Everyday", ["Prescription", ""], []),
        new("Marlow Dental", "Health", 60, 240, "Credit card", ["Check-up"], ["tax"]),
        new("Chandler & Rowe", "Shopping", 15, 260, "Credit card", ["Coat", "Lamp", "Desk chair", ""], []),
        new("Inkwell Books", "Shopping", 8, 54, "Credit card", ["Two paperbacks", ""], ["work", "tax"]),
        new("Blue Ferry Lines", "Travel", 45, 420, "Credit card", ["Crossing", "Cabin"], ["holiday"]),
        new("Pinewater Lodge", "Travel", 110, 640, "Credit card", ["Three nights", "Deposit"], ["holiday", "shared"]),
        new("SQ *MKT 4471", Categories.None, 6, 75, "Credit card", [""], []),
        new("Card payment 90213", Categories.None, 10, 180, "Everyday", [""], []),
    ];

    public static Book Make(DateOnly today, int seed = 7)
    {
        var random = new Random(seed);
        var made = new List<Transaction>();
        decimal Between(decimal least, decimal most) => decimal.Round(least + (most - least) * (decimal)Math.Pow(random.NextDouble(), 1.7), 2);
        void Add(DateOnly date, string payee, string category, string account, decimal amount, string memo, params string[] tags)
        {
            if (date > today)
            {
                return;
            }

            int age = today.DayNumber - date.DayNumber;
            made.Add(new Transaction(0, date, payee, category, account, amount, memo)
            {
                Tags = [.. tags],
                Clearing = age < 3 ? Clearing.Pending : age < 45 ? Clearing.Cleared : Clearing.Reconciled,
                Reference = random.Next(10_000_000, 99_999_999).ToString(CultureInfo.InvariantCulture),
            });
        }

        var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-23);
        for (; month <= today; month = month.AddMonths(1))
        {
            Add(month, "Quayside Lettings", "Rent", "Everyday", -1240, "Flat 4", "recurring", "shared");
            Add(month.AddDays(2), "Tidewater Energy", "Utilities", "Everyday", -Between(48, 160), "Gas and electricity", "recurring", "shared");
            Add(month.AddDays(4), "Skerry Broadband", "Utilities", "Everyday", -34.50m, "", "recurring");
            Add(month.AddDays(7), "Foghorn Radio", "Subscriptions", "Credit card", -9.99m, "", "recurring");
            Add(month.AddDays(11), "Paper Boat Press", "Subscriptions", "Credit card", -12m, "Monthly issue", "recurring", "tax");
            Add(month.AddDays(14), "Beacon Instruments", "Salary", "Everyday", 4_150, "Monthly pay", "work");
            Add(month.AddMonths(1).AddDays(-1), "Lighthouse Savings", "Interest", "Savings", Between(14, 31), "");
            for (int i = 0; i < 38; i++)
            {
                var shop = s_shops[Math.Min(random.Next(s_shops.Length + 5), random.Next(s_shops.Length + 5)) % s_shops.Length];
                var tags = shop.Tags.Where(_ => random.Next(3) == 0).ToArray();
                Add(month.AddDays(random.Next(DateTime.DaysInMonth(month.Year, month.Month))), shop.Payee, shop.Category, shop.Account,
                    -Between(shop.Least, shop.Most), shop.Memos[random.Next(shop.Memos.Length)], tags);
            }
        }

        var inOrder = made.OrderBy(static t => t.Date).ThenBy(static t => t.Payee, StringComparer.Ordinal).Select(static (t, i) => t with { Id = i + 1 }).ToList();
        int split = inOrder.FindLastIndex(static t => t.Payee == "Harbour Grocers" && t.Amount < -40);
        if (split >= 0)
        {
            var t = inOrder[split];
            decimal part = decimal.Round(t.Amount * 0.3m, 2);
            inOrder[split] = t with
            {
                Splits = [new("Groceries", t.Amount - part, "Food"), new("Health", part, "Plasters and vitamins")],
                Notes = "The till gave one receipt for both.",
            };
        }

        return new Book(inOrder,
        [
            new("HBR", "Harbour World Index", "Fund", 182.4m, 41.20m, 58.36m),
            new("TIDE", "Tidewater Bonds", "Bond fund", 240m, 24.85m, 23.91m),
            new("KEEL", "Keel Smaller Companies", "Fund", 96.75m, 30.10m, 37.42m),
            new("BEAC", "Beacon Instruments", "Share", 60m, 88.00m, 121.65m),
            new("NRTH", "Northline Rail", "Share", 110m, 17.35m, 14.08m),
            new("GULL", "Gull Foods", "Share", 45m, 52.60m, 55.12m),
        ],
        [
            new(1, "MKT 4471", "Groceries"),
            new(2, "Harbour Grocers", "Groceries"),
            new(3, "Rail", "Transport"),
            new(4, "Lodge", "Travel", enabled: false),
        ]);
    }
}
