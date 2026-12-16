using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Galley;

/// <summary>A ring of the stove.</summary>
/// <param name="name">Where it is.</param>
/// <param name="heat">How hot it is, from 0 to 9.</param>
public sealed class Ring(string name, int heat)
{
    /// <summary>Where it is.</summary>
    public string Name => name;

    /// <summary>How hot it is, from 0 to 9.</summary>
    public Signal<double> Heat { get; } = Signal((double)heat);
}

/// <summary>Something that is on the boil for so long.</summary>
/// <param name="name">What it is.</param>
/// <param name="takes">How many seconds it takes.</param>
/// <param name="left">How many of them are left.</param>
public sealed class Boil(string name, int takes, int left)
{
    /// <summary>What it is.</summary>
    public string Name => name;

    /// <summary>How many seconds are left.</summary>
    public Signal<int> Left { get; } = Signal(left);

    /// <summary>Whether the time runs.</summary>
    public Signal<bool> Runs { get; } = Signal(left < takes && left > 0);

    /// <summary>Start it, hold it, or set it back once it is done.</summary>
    public void Press()
    {
        if (Left.Peek() == 0)
        {
            Left.Value = takes;
            return;
        }

        Runs.Value = !Runs.Peek();
    }
}

/// <summary>Something in the store.</summary>
/// <param name="name">What it is.</param>
/// <param name="one">What one of it is called, or nothing.</param>
/// <param name="more">What more than one is called.</param>
/// <param name="left">How many there are.</param>
public sealed class Provision(string name, string one, string more, int left)
{
    /// <summary>What it is.</summary>
    public string Name => name;

    /// <summary>What it is counted in, as many as there are.</summary>
    public string Unit => Left.Value == 1 ? one : more;

    /// <summary>How many there are.</summary>
    public Signal<int> Left { get; } = Signal(left);

    /// <summary>Whether it is on the list of what to buy ashore.</summary>
    public Signal<bool> Wanted { get; } = Signal(left == 0);

    /// <summary>Take one out of the store.</summary>
    public void Use() => Left.Value = Math.Max(0, Left.Peek() - 1);
}

/// <summary>One thing to do for a dish.</summary>
/// <param name="words">What to do.</param>
/// <param name="done">Whether it has been done.</param>
public sealed class Step(string words, bool done)
{
    /// <summary>What to do.</summary>
    public string Words => words;

    /// <summary>Whether it has been done.</summary>
    public Signal<bool> Done { get; } = Signal(done);
}

/// <summary>What is in the galley as the cook comes on watch.</summary>
public sealed class Stores
{
    /// <summary>The rings of the stove.</summary>
    public IReadOnlyList<Ring> Rings { get; } = [new("Fore port", 6), new("Fore starboard", 0), new("Aft port", 3), new("Aft starboard", 0)];

    /// <summary>What is on the boil.</summary>
    public IReadOnlyList<Boil> Boils { get; } = [new("Potatoes", 1200, 754), new("Stock", 3600, 2310), new("Eggs", 420, 420), new("Bread", 2100, 2100), new("Tea", 240, 240)];

    /// <summary>What is in the store.</summary>
    public IReadOnlyList<Provision> Provisions { get; } =
    [
        new("Potatoes", "kg", "kg", 14), new("Onions", "kg", "kg", 4), new("Salt cod", "fillet", "fillets", 9), new("Ship's biscuit", "tin", "tins", 6), new("Butter", "block", "blocks", 2),
        new("Lemons", "", "", 0), new("Peas", "bag", "bags", 5), new("Flour", "kg", "kg", 11), new("Coffee", "tin", "tins", 1), new("Pickled cabbage", "jar", "jars", 7),
    ];

    /// <summary>The dish that is being made.</summary>
    public string Dish => "Fish stew for eight";

    /// <summary>What there is to do for it.</summary>
    public IReadOnlyList<Step> Steps { get; } =
    [
        new("Soak the salt cod in cold water overnight, and change the water twice.", true),
        new("Cut the potatoes as big as walnuts and boil them until a knife goes in.", true),
        new("Soften four onions in butter on a low ring. They should not brown.", false),
        new("Pour on the stock, and bring it up slowly.", false),
        new("Lay the cod in, skin down, and take the pan half off the heat.", false),
        new("Put the potatoes in, and a bag of peas.", false),
        new("Leave it for ten minutes. Don't stir, or the fish falls apart.", false),
        new("Taste before you salt it. Serve in deep bowls, two thirds full if there is any sea.", false),
    ];
}
