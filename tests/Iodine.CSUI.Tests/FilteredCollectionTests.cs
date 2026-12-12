using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.Reactive;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A collection narrowed by a query: what it matches, how its indexes map to the source's, and how a binding reading it
/// follows the query and the items.
/// </summary>
public class FilteredCollectionTests
{
    static readonly string[] Fruits = ["Apple", "Apricot", "Banana", "Café au lait", "Cherry", "Date"];

    static ListCollection<string, string> Source(Func<string, bool>? disabled = null) =>
        new(() => Fruits, static s => s, static s => s, disabled);

    [Fact]
    public void An_empty_query_or_one_of_spaces_passes_every_item_through() => Root(owner =>
    {
        var query = Signal<string?>(null);
        var f = new FilteredCollection<string>(Source(), () => query.Value);
        f.IsUnfiltered.Should().BeTrue();
        f.Count.Should().Be(6);
        query.Value = "   ";
        f.IsUnfiltered.Should().BeTrue();
        f.ToArray().Should().Equal(Fruits);
        f.SourceIndex(4).Should().Be(4);
        f.IndexOf("Kiwi").Should().Be(-1);
        owner.Dispose();
        return 0;
    });

    [Fact]
    public void The_query_is_trimmed_and_matched_against_each_items_text_as_the_text_filter_reads_it() => Root(owner =>
    {
        var query = Signal<string?>("  CAFE ");
        var f = new FilteredCollection<string>(Source(), () => query.Value);
        f.IsUnfiltered.Should().BeFalse();
        f.ToArray().Should().Equal(["Café au lait"]);
        query.Value = " ap";
        f.ToArray().Should().Equal(["Apple", "Apricot"]);
        query.Value = "aulait";
        f.ToArray().Should().Equal(["Café au lait"]);
        query.Value = "zz";
        f.Count.Should().Be(0);
        owner.Dispose();
        return 0;
    });

    [Fact]
    public void A_custom_match_is_given_the_key_and_the_trimmed_query_in_place_of_the_text() => Root(owner =>
    {
        var seen = new HashSet<string>();
        var query = Signal<string?>("  na ");
        var f = new FilteredCollection<string>(Source(), () => query.Value)
        {
            Match = (key, q) =>
            {
                seen.Add(q);
                return key.EndsWith(q, StringComparison.Ordinal);
            },
        };
        f.ToArray().Should().Equal(["Banana"]);
        seen.Should().Equal(["na"]);
        query.Value = "NA";
        f.Count.Should().Be(0);
        owner.Dispose();
        return 0;
    });

    [Fact]
    public void The_culture_given_is_the_one_its_matching_reads_case_by() => Root(owner =>
    {
        var query = Signal<string?>("ÉCLAIR");
        var source = new ListCollection<string, string>(() => ["eclair", "Éclair", "ECLAIRS", "Clair"], static s => s, static s => s);
        var f = new FilteredCollection<string>(source, () => query.Value) { Culture = CultureInfo.InvariantCulture };
        f.Culture.Should().BeSameAs(CultureInfo.InvariantCulture);
        f.ToArray().Should().Equal(["eclair", "Éclair", "ECLAIRS"]);
        owner.Dispose();
        return 0;
    });

    [Fact]
    public void Its_indexes_map_to_the_sources_and_back() => Root(owner =>
    {
        var query = Signal<string?>("e");
        var f = new FilteredCollection<string>(Source(disabled: static s => s == "Cherry"), () => query.Value);
        f.ToArray().Should().Equal(["Apple", "Café au lait", "Cherry", "Date"]);
        f.KeyAt(1).Should().Be("Café au lait");
        f[3].Should().Be("Date");
        f.SourceIndex(1).Should().Be(3);
        f.SourceIndex(3).Should().Be(5);
        f.IndexOf("Cherry").Should().Be(2);
        f.IndexOf("Banana").Should().Be(-1);
        f.IndexOf("Kiwi").Should().Be(-1);
        f.TextAt(3).Should().Be("Date");
        f.IsDisabled(2).Should().BeTrue();
        f.IsDisabled(3).Should().BeFalse();
        owner.Dispose();
        return 0;
    });

    [Fact]
    public void Keys_read_in_a_binding_follow_the_query_and_the_items() => Root(owner =>
    {
        var query = Signal<string?>("");
        var items = Signal<IReadOnlyList<string>>(Fruits);
        var source = new ListCollection<string, string>(() => items.Value, static s => s, static s => s);
        var f = new FilteredCollection<string>(source, () => query.Value);
        f.Keys.Should().BeSameAs(f);
        var counts = new List<int>();
        Effect(() => counts.Add(f.Keys.Count));
        query.Value = "ap";
        query.Value = "zz";
        query.Value = "ap";
        items.Value = [.. Fruits, "Apricot jam"];
        counts.Should().Equal([6, 2, 0, 2, 3]);
        f.ToArray().Should().Equal(["Apple", "Apricot", "Apricot jam"]);
        owner.Dispose();
        return 0;
    });

    [Fact]
    public void Matches_read_in_a_binding_says_whether_one_item_shows_as_the_query_and_the_items_change() => Root(owner =>
    {
        var query = Signal<string?>("");
        var items = Signal<IReadOnlyList<string>>(Fruits);
        var source = new ListCollection<string, string>(() => items.Value, static s => s, static s => s);
        var f = new FilteredCollection<string>(source, () => query.Value);
        var seen = new List<bool>();
        Effect(() => seen.Add(f.Matches("Kiwi")));
        f.Matches("Apple").Should().BeTrue();
        query.Value = "ki";
        items.Value = [.. Fruits, "Kiwi"];
        query.Value = "ap";
        f.Matches("Apple").Should().BeTrue();
        f.Matches("Banana").Should().BeFalse();
        f.Matches("Plum").Should().BeFalse();
        query.Value = "";
        seen.Should().Equal([false, false, true, false, true]);
        owner.Dispose();
        return 0;
    });
}
