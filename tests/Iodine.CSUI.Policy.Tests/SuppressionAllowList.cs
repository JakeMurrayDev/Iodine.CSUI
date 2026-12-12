namespace Iodine.CSUI.Policy.Tests;

internal static class SuppressionAllowList
{
    static readonly HashSet<string> Entries = File
        .ReadAllLines(Path.Combine(Repository.Root, "eng", "policy", "allowed-suppressions.txt"))
        .Select(l => l.Trim())
        .Where(l => l.Length > 0)
        .ToHashSet(StringComparer.Ordinal);

    public static bool Allows(string relativePath, string id) => Entries.Contains(relativePath + "|" + id);
}
