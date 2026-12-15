namespace Iodine.CSUI.Bridge;

/// <summary>Where a ship is: what the side panel filters by.</summary>
public enum ShipState : byte { Expected, Moored, Loading, Departed }

/// <summary>A ship as the harbour knows it: immutable, so a change is a new record under the same number.</summary>
public sealed record Ship(int Id, string Name, string Owner, ShipState State, int Berth, int Tons, string Note, bool Cleared);

/// <summary>The harbour's ships: made from their number, so every run has the same ones.</summary>
public static class Ships
{
    static readonly string[] Firsts =
    [
        "Amber", "Bonny", "Cedar", "Distant", "Eastern", "Faithful", "Golden", "Harbour", "Island", "Jolly", "Kindly", "Lucky",
        "Morning", "Northern", "Ocean", "Patient", "Quiet", "Restless", "Silver", "Twilight",
    ];

    static readonly string[] Seconds =
    [
        "Anchor", "Breeze", "Current", "Dawn", "Ensign", "Fulmar", "Gull", "Heron", "Islander", "Kestrel", "Lantern", "Mariner",
        "Petrel", "Runner", "Spray", "Tern", "Wake",
    ];

    static readonly string[] Owners = ["Alder & Co.", "Brightwater", "Coastal Lines", "Dunmore", "Evenkeel", "Fairlead", "Gannet Freight"];

    /// <summary>The states, in the order the side panel lists them.</summary>
    public static readonly ShipState[] States = [ShipState.Expected, ShipState.Moored, ShipState.Loading, ShipState.Departed];

    /// <summary>Make the first ships.</summary>
    public static Ship[] Make(int count)
    {
        var ships = new Ship[count];
        for (int i = 0; i < count; i++)
        {
            uint mixed = (uint)(i + 1) * 2654435761;
            ships[i] = new Ship(
                i + 1,
                $"{Firsts[mixed % (uint)Firsts.Length]} {Seconds[mixed / 32 % (uint)Seconds.Length]} {i + 1}",
                Owners[mixed / 512 % (uint)Owners.Length],
                States[mixed / 4096 % 4],
                (int)(mixed / 16384 % 48) + 1,
                (int)(mixed / 65536 % 900) * 100 + 500,
                "",
                false);
        }

        return ships;
    }
}
