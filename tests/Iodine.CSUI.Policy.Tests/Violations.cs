namespace Iodine.CSUI.Policy.Tests;

internal sealed class Violations
{
    readonly List<string> _items = [];

    public int Count => _items.Count;

    public void Add(string location, string message) => _items.Add(location + ": " + message);

    public void AssertNone(string policy)
    {
        if (_items.Count > 0)
        {
            throw new Xunit.Sdk.XunitException(policy + " — " + _items.Count + " violation(s):\n  " + string.Join("\n  ", _items.Order(StringComparer.Ordinal)));
        }
    }
}
