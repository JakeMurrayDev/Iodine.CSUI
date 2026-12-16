using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Iodine.CSUI.Charter;

/// <summary>The kinds of voyage.</summary>
public enum Voyage
{
    /// <summary>Out and back, the same harbour each night.</summary>
    Harbour,

    /// <summary>From one harbour to another.</summary>
    Passage,

    /// <summary>Out of sight of land, with more to carry.</summary>
    Expedition,
}

/// <summary>A boat to charter.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Berths">How many it sleeps.</param>
/// <param name="Day">What a day costs, in euros.</param>
public sealed record Boat(string Name, int Berths, int Day)
{
    /// <summary>What there is to know before choosing it.</summary>
    public string Says => $"sleeps {Berths}, €{Day}";
}

/// <summary>Something to take along.</summary>
/// <param name="Name">What it is.</param>
/// <param name="Price">What it costs, in euros.</param>
/// <param name="Offshore">Whether an expedition can't leave without it.</param>
public sealed record Extra(string Name, int Price, bool Offshore = false);

/// <summary>What there is to choose from.</summary>
public static class Catalogue
{
    /// <summary>The boats, smallest first.</summary>
    public static IReadOnlyList<Boat> Boats { get; } =
        [new("Wren", 2, 90), new("Kittiwake", 4, 160), new("Fulmar", 6, 240), new("Great Skua", 8, 390), new("Albatross", 12, 720)];

    /// <summary>The harbours, by name.</summary>
    public static IReadOnlyList<string> Harbours { get; } =
    [
        "Argostoli", "Astakos", "Corfu", "Fiskardo", "Frikes", "Gaios", "Galaxidi", "Igoumenitsa", "Itea", "Katakolo",
        "Kioni", "Kyparissia", "Lakka", "Lefkada", "Messolonghi", "Mytikas", "Nafpaktos", "Nidri", "Palairos", "Parga",
        "Patras", "Plataria", "Poros", "Preveza", "Pylos", "Sami", "Sivota", "Trizonia", "Vathy", "Vasiliki", "Zakynthos",
    ];

    /// <summary>The certificates a skipper can hold, the least first.</summary>
    public static IReadOnlyList<string> Certificates { get; } = ["Day Skipper", "Coastal Skipper", "Yachtmaster Offshore", "Yachtmaster Ocean"];

    /// <summary>What there is to take along.</summary>
    public static IReadOnlyList<Extra> Extras { get; } =
        [new("Bedding", 40), new("Dinghy with an engine", 120), new("Fishing rods", 25), new("Life raft", 180, Offshore: true), new("Satellite phone", 95, Offshore: true)];
}

/// <summary>One of the crew.</summary>
/// <param name="Name">Their name.</param>
/// <param name="Swims">Whether they can swim.</param>
public sealed record Hand(string Name, bool Swims);

/// <summary>A booking as far as it has been filled in: what is kept between one day and the next.</summary>
public sealed record Draft
{
    /// <summary>The kind of voyage.</summary>
    public Voyage Voyage { get; init; }

    /// <summary>The boat's name.</summary>
    public string Boat { get; init; } = "";

    /// <summary>The day it leaves, as typed.</summary>
    public string Day { get; init; } = "";

    /// <summary>The month it leaves, as typed.</summary>
    public string Month { get; init; } = "";

    /// <summary>The year it leaves, as typed.</summary>
    public string Year { get; init; } = "";

    /// <summary>How many days it is away.</summary>
    public double? Days { get; init; } = 7;

    /// <summary>The harbour it leaves from.</summary>
    public string From { get; init; } = "";

    /// <summary>The harbour it ends in, where that is another.</summary>
    public string To { get; init; } = "";

    /// <summary>Whether the person booking skippers.</summary>
    public bool Skippers { get; init; } = true;

    /// <summary>The skipper's certificate.</summary>
    public string Certificate { get; init; } = "";

    /// <summary>The certificate's number.</summary>
    public string Number { get; init; } = "";

    /// <summary>Who else comes.</summary>
    public ImmutableArray<Hand> Crew { get; init; } = [];

    /// <summary>What they take along.</summary>
    public ImmutableArray<string> Extras { get; init; } = [];

    /// <summary>The name of the person booking.</summary>
    public string Name { get; init; } = "";

    /// <summary>Their email address.</summary>
    public string Email { get; init; } = "";

    /// <summary>What else they have to say.</summary>
    public string Notes { get; init; } = "";

    /// <summary>Whether they agree to the terms.</summary>
    public bool Agrees { get; init; }

    /// <summary>The draft as text.</summary>
    public string Write() => JsonSerializer.Serialize(this, DraftJson.Default.Draft);

    /// <summary>The draft some text holds, or <see langword="null"/> if it holds none.</summary>
    public static Draft? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(text, DraftJson.Default.Draft);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

[JsonSerializable(typeof(Draft))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
sealed partial class DraftJson : JsonSerializerContext;

/// <summary>What the office answers to a booking: the number it goes by, or what is wrong with it.</summary>
/// <param name="Number">The booking's number, or an empty string if it was refused.</param>
/// <param name="Field">The name of the field that is wrong, or an empty string for the booking as a whole.</param>
/// <param name="Wrong">What is wrong with it, or an empty string if nothing is.</param>
public sealed record Reply(string Number, string Field = "", string Wrong = "");

/// <summary>Where a draft is kept.</summary>
public interface IShelf
{
    /// <summary>What is kept, or <see langword="null"/> if nothing is.</summary>
    string? Take();

    /// <summary>Keeps some text, in place of what was kept, or nothing more if it is <see langword="null"/>.</summary>
    void Put(string? text);
}

/// <summary>A draft kept in a file, written whole before it takes the old one's place.</summary>
/// <param name="path">The file.</param>
public sealed class FileShelf(string path) : IShelf
{
    /// <inheritdoc/>
    public string? Take() => File.Exists(path) ? File.ReadAllText(path) : null;

    /// <inheritdoc/>
    public void Put(string? text)
    {
        if (text is null)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path + ".new", text);
        File.Move(path + ".new", path, overwrite: true);
    }
}
