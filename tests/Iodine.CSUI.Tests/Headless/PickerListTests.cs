using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The lists that selects, combo boxes and autocompletes open: as tall as their options and no taller than their room, with rows only for what shows.</summary>
public class PickerListTests
{
    const float Width = 800, Height = 600;

    /// <summary>A control that opens a list: how it is built over its options, and the greatest height its platform gives the list.</summary>
    sealed record Picker(Func<IKeyedCollection<int>, Node> Build, float Tallest = float.PositiveInfinity);

    static readonly Dictionary<string, Picker> s_pickers = new()
    {
        ["Win.ComboBox"] = new(static items => Win.ComboBox(items, Nothing()), 504),
        ["Win.EditableComboBox"] = new(static items => Win.EditableComboBox(items, Signal("")), 504),
        ["Win.AutoSuggestBox"] = new(static items => Win.AutoSuggestBox(items, Signal("")), 374),
        ["Mac.PopUpButton"] = new(static items => Mac.PopUpButton(items, Nothing())),
        ["Mac.ComboBox"] = new(static items => Mac.ComboBox(items, Signal(""))),
        ["Adw.DropDown"] = new(static items => Adw.DropDown(items, Nothing()), 400),
        ["Adw.SuggestionEntry"] = new(static items => Adw.SuggestionEntry(items, Signal("")), 400),
        ["Adw.SuggestionEntry with an arrow"] = new(static items => Adw.SuggestionEntry(items, Signal(""), arrow: true), 400),
        ["Select"] = new(static items => Bare(new Select<int>(items))),
        ["Select below its trigger"] = new(static items => Bare(new Select<int>(items) { AlignItemWithTrigger = false })),
        ["Combobox"] = new(static items => Bare(new Combobox<int>(items))),
        ["Autocomplete"] = new(static items => Bare(new Autocomplete<int>(items))),
    };

    public static TheoryData<string> Pickers => [.. s_pickers.Keys];

    public static TheoryData<string> SkinPickers => [.. s_pickers.Keys.Where(static name => name.Contains('.'))];

    public static TheoryData<string, int, float> Places()
    {
        var all = new TheoryData<string, int, float>();
        foreach (string name in s_pickers.Keys)
        {
            foreach (int count in (int[])[3, 24, 200])
            {
                all.Add(name, count, 20);
                all.Add(name, count, 280);
                all.Add(name, count, 540);
            }
        }

        return all;
    }

    static SelectionModel<int> Nothing() => new(SelectionMode.Single);

    static ListCollection<int, int> Options(int count)
    {
        int[] ids = [.. Enumerable.Range(0, count)];
        string[] titles = [.. ids.Select(static id => $"Option {id}")];
        return new(() => ids, static id => id, id => titles[id]);
    }

    static Node Row(IKeyedCollection<int> items, int key) => Div().H(24).FlexNone().Child(Text(items.TextAt(items.IndexOf(key)) ?? ""));

    static Node[] Rows(IKeyedCollection<int> items, Func<Node, int, Node> item)
    {
        var rows = new Node[items.Count];
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i] = item(Row(items, items.KeyAt(i)), items.KeyAt(i));
        }

        return rows;
    }

    static Node Bare(Select<int> select) => Div().FlexCol().Children(
        select.Trigger(Div().W(160).H(30).Child(select.ValueText(Div()))),
        select.Popover(() => Div().W(160).FlexCol().Py(4).Border(1).Children(Rows(select.Items, select.Item))));

    static Node Bare(ComboboxBase<int> combo) => Div().FlexCol().Children(
        combo.Input(TextField().W(160).H(30)),
        combo.Popover(() => Div().W(160).FlexCol().Py(4).Border(1).Children(Rows(combo.Filtered, combo.Item))));

    static TestWindow Window(string picker, int count, float top) =>
        new(() => Div().SizeFull().Relative().Child(Div().Absolute().Left(100).Top(top).FlexRow().Child(s_pickers[picker].Build(Options(count)))),
            new Size(Width, Height), 1);

    static TestWindow Settle(TestWindow w) => w.Draw().Advance(TimeSpan.FromMilliseconds(600)).Draw();

    /// <summary>Opens the list from the keyboard, as every one of them can be.</summary>
    static AccessNode Open(TestWindow w)
    {
        Settle(w);
        w.Get(Role.ComboBox).Node.Focus();
        w.Draw().Key(Key.Down);
        Settle(w);
        return w.Get(Role.ListBox);
    }

    static string? Highlighted(TestWindow w) => w.QueryAll(Role.Option).SingleOrDefault(static o => o.Node.States.HasFlag(NodeStates.Highlighted))?.Name;

    static Bounds Popup(TestWindow w)
    {
        var node = w.Get(Role.ListBox).Node;
        for (var up = node; up.IsAlive; up = up.Parent)
        {
            if (up.Style.Position == Position.Fixed && up.BoundsIn().Width > 0)
            {
                return up.WindowBounds().Box;
            }
        }

        return node.WindowBounds().Box;
    }

    static void Shows(TestWindow w, string name)
    {
        var option = w.Get(Role.Option, name).Node.WindowBounds().Box;
        var list = w.Get(Role.ListBox).Node.WindowBounds().Box;
        option.Y.Should().BeGreaterThanOrEqualTo(list.Y - 0.5f, name);
        option.Bottom.Should().BeLessThanOrEqualTo(list.Bottom + 0.5f, name);
    }

    [Theory]
    [MemberData(nameof(Places))]
    public void A_list_keeps_in_the_window_and_is_as_tall_as_its_options_need(string picker, int count, float top) => TestWindow.Run(() =>
    {
        using var w = Window(picker, count, top);
        Open(w);
        var box = Popup(w);
        box.Y.Should().BeGreaterThanOrEqualTo(0);
        box.Bottom.Should().BeLessThanOrEqualTo(Height);
        box.Height.Should().BeLessThanOrEqualTo(s_pickers[picker].Tallest);
        if (count == 3)
        {
            box.Height.Should().BeInRange(3 * 24, (3 * 40) + 20);
            w.Get(Role.ListBox).Node.ScrollState().Content.Height.Should().BeApproximately(w.Get(Role.ListBox).Node.ScrollState().View.Height, 0.5f);
        }
        else
        {
            box.Height.Should().BeGreaterThan(250);
        }
    });

    [Theory]
    [MemberData(nameof(Places))]
    public void The_keys_keep_the_highlighted_option_in_view(string picker, int count, float top) => TestWindow.Run(() =>
    {
        using var w = Window(picker, count, top);
        Open(w);
        if (Highlighted(w) is null)
        {
            w.Key(Key.Down).Draw();
        }

        for (int i = 0; i < Math.Min(count, 40); i++)
        {
            string name = $"Option {i}";
            Highlighted(w).Should().Be(name);
            Shows(w, name);
            w.Key(Key.Down).Draw();
        }

        for (int i = 0; i < count && Highlighted(w) != $"Option {count - 1}" && count <= 24; i++)
        {
            w.Key(Key.Down).Draw();
        }

        if (count <= 24)
        {
            Shows(w, $"Option {count - 1}");
        }

        Popup(w).Bottom.Should().BeLessThanOrEqualTo(Height);
        Popup(w).Height.Should().BeLessThanOrEqualTo(s_pickers[picker].Tallest);
    });

    [Theory]
    [MemberData(nameof(Pickers))]
    public void The_wheel_scrolls_a_long_list(string picker) => TestWindow.Run(() =>
    {
        using var w = Window(picker, 200, 20);
        var list = Open(w);
        float tallest = s_pickers[picker].Tallest;
        for (int i = 0; i < 300; i++)
        {
            w.Wheel(w.Get(Role.ListBox), 60);
        }

        Settle(w);
        Shows(w, "Option 199");
        Popup(w).Bottom.Should().BeLessThanOrEqualTo(Height);
        Popup(w).Y.Should().BeGreaterThanOrEqualTo(0);
        Popup(w).Height.Should().BeLessThanOrEqualTo(tallest);
        for (int i = 0; i < 300; i++)
        {
            w.Wheel(w.Get(Role.ListBox), -60);
        }

        Settle(w);
        Shows(w, "Option 0");
    });

    [Theory]
    [MemberData(nameof(SkinPickers))]
    public void Ten_thousand_options_make_rows_only_for_what_shows_and_none_while_closed(string picker) => TestWindow.Run(() =>
    {
        using var w = Window(picker, 10_000, 20);
        Settle(w);
        Nodes(w).Should().BeLessThan(150);
        Open(w);
        int options = w.QueryAll(Role.Option).Count;
        options.Should().BeInRange(8, 60);
        Nodes(w).Should().BeLessThan(600);
        w.Key(Key.Up).Key(Key.Up).Draw();
        string last = Highlighted(w)!;
        last.Should().BeOneOf("Option 9999", "Option 9998", "Option 0");
        Shows(w, last);
        w.QueryAll(Role.Option).Count.Should().BeLessThan(80);
    });

    [Theory]
    [InlineData("Win", 0, 280)]
    [InlineData("Win", 3, 280)]
    [InlineData("Win", 20, 100)]
    [InlineData("Win", 5_000, 280)]
    [InlineData("Win", 5_000, 60)]
    [InlineData("Win", 9_990, 500)]
    [InlineData("Win", 9_999, 280)]
    [InlineData("Mac", 0, 280)]
    [InlineData("Mac", 5_000, 280)]
    [InlineData("Mac", 5_000, 60)]
    [InlineData("Mac", 9_999, 280)]
    public void A_list_over_its_trigger_opens_with_the_chosen_option_there_however_far_down_it_is(string skin, int chosen, float top) => TestWindow.Run(() =>
    {
        foreach (float scale in (float[])[1, 1.5f, 2.25f])
        {
            var selection = Nothing();
            var picked = new ChangeDetails(ChangeReason.None);
            selection.Replace(chosen, ref picked);
            var items = Options(10_000);
            using var w = new TestWindow(() => Div().SizeFull().Relative().Child(Div().Absolute().Left(100).Top(top).FlexRow().Child(
                skin == "Win" ? Win.ComboBox(items, selection) : Mac.PopUpButton(items, selection))), new Size(Width, Height), 1);
            Preferences.TextScale = scale;
            Open(w);
            string name = $"Option {chosen}";
            Highlighted(w).Should().Be(name);
            Shows(w, name);
            TextCenter(w.Get(Role.Option, name).Node, name).Should().BeApproximately(TextCenter(w.Get(Role.ComboBox).Node, name), 1, $"at {scale}");
            Popup(w).Height.Should().BeLessThanOrEqualTo(skin == "Win" ? 504 : Height);
            Popup(w).Y.Should().BeGreaterThanOrEqualTo(0);
            Popup(w).Bottom.Should().BeLessThanOrEqualTo(Height);
        }
    });

    [Theory]
    [InlineData("Win.ComboBox")]
    [InlineData("Mac.PopUpButton")]
    [InlineData("Adw.DropDown")]
    public void A_list_is_as_wide_as_its_widest_option_before_that_has_a_row(string picker) => TestWindow.Run(() =>
    {
        int[] ids = [.. Enumerable.Range(0, 200)];
        var items = new ListCollection<int, int>(() => ids, static id => id, static id => id == 150 ? "An option with a rather longer title" : $"Option {id}");
        float[] widths = [0, 0];
        for (int narrow = 0; narrow < 2; narrow++)
        {
            using var w = new TestWindow(() =>
            {
                var box = s_pickers[picker].Build(items);
                return Div().SizeFull().P(200).FlexCol().ItemsStart().Child(narrow == 1 ? box.W(70) : box);
            }, new Size(Width, Height), 1);
            Open(w);
            float opened = Popup(w).Width;
            w.QueryAll(Role.Option, "An option with a rather longer title").Should().BeEmpty();
            w.Key(Key.End).Draw();
            for (int i = 0; i < 60 && w.Query(Role.Option, "An option with a rather longer title") is null; i++)
            {
                w.Key(Key.Up).Draw();
            }

            w.QueryAll(Role.Option, "An option with a rather longer title").Should().ContainSingle();
            Popup(w).Width.Should().BeApproximately(opened, 0.5f);
            widths[narrow] = opened;
        }

        widths[1].Should().BeInRange(200, widths[0] + 0.5f);
    });

    /// <summary>The widths go by small steps and the titles break at many places, as a fault here shows only where a line ends near the edge, and each system's font puts that elsewhere.</summary>
    [Theory]
    [InlineData("Win", "A rather longer title")]
    [InlineData("Win", "One two three four five six")]
    [InlineData("Win", "Internationalisation")]
    [InlineData("Win with a header", "A rather longer title")]
    [InlineData("Win with a header", "Internationalisation")]
    [InlineData("Adw", "A rather longer title")]
    [InlineData("Adw", "One two three four five six")]
    [InlineData("Adw", "Internationalisation")]
    public void In_a_place_narrower_than_its_widest_option_the_button_keeps_to_its_place(string skin, string title) => TestWindow.Run(() =>
    {
        int[] ids = [0, 1];
        var items = new ListCollection<int, int>(() => ids, static id => id, id => id == 0 ? title : "Short");
        var chosen = Nothing();
        var start = new ChangeDetails(ChangeReason.None);
        chosen.Set([0], ref start);
        var place = Signal(0f);
        foreach (bool row in (bool[])[false, true])
        {
            using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().ItemsStart().Child((row ? Div().FlexRow() : Div().FlexCol()).W(() => place.Value).Child(skin switch
            {
                "Win" => Win.ComboBox(items, chosen),
                "Adw" => Adw.DropDown(items, chosen),
                _ => Win.ComboBox(items, chosen, header: "Kind"),
            })), new Size(Width, Height), 1);
            var button = w.Get(Role.ComboBox).Node;
            for (place.Value = 80; place.Value <= 240; place.Value += 4)
            {
                w.Draw();
                string where = $"in a {(row ? "row" : "column")} {place.Value} wide";
                var box = button.WindowBounds().Box;
                box.Width.Should().BeLessThanOrEqualTo(place.Value + 0.5f, where);
                for (var child = button.FirstChild; child.IsAlive; child = child.NextSibling)
                {
                    var inside = child.WindowBounds().Box;
                    (inside.X + inside.Width).Should().BeLessThan(box.X + box.Width, where);
                }

                TextWidth(button, title).Should().BeLessThan(place.Value, where);
            }
        }
    });

    /// <summary>How wide the first text that says this is inside a node.</summary>
    static float TextWidth(Node node, string text)
    {
        for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
        {
            if ((child.Store.Ui[child.Id].Flags & UiFlags.Text) != 0 && child.Text == text)
            {
                return child.BoundsIn().Width;
            }

            if (TextWidth(child, text) is > 0 and var found)
            {
                return found;
            }
        }

        return 0;
    }

    public static TheoryData<string, float> Filtering()
    {
        var all = new TheoryData<string, float>();
        foreach (string name in (string[])["Win.AutoSuggestBox", "Adw.SuggestionEntry", "Combobox", "Autocomplete"])
        {
            all.Add(name, 20);
            all.Add(name, 540);
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(Filtering))]
    public void Typing_shows_the_matches_from_the_first_and_sizes_the_list_to_them(string picker, float top) => TestWindow.Run(() =>
    {
        using var w = Window(picker, 200, top);
        Open(w);
        float tall = Popup(w).Height;
        for (int i = 0; i < 40; i++)
        {
            w.Wheel(w.Get(Role.ListBox), 60);
        }

        Settle(w);
        w.QueryAll(Role.Option, "Option 1").Where(o => o.Bounds.Bottom > w.Get(Role.ListBox).Bounds.Y).Should().BeEmpty();
        w.Type("Option 1");
        Settle(w);
        Shows(w, "Option 1");
        Popup(w).Height.Should().Be(tall);
        w.Type("99");
        Settle(w);
        Shows(w, "Option 199");
        Popup(w).Height.Should().BeInRange(24, 60);
        var field = w.Get(Role.ComboBox).Node.WindowBounds().Box;
        (top < 300 ? Popup(w).Y - field.Bottom : field.Y - Popup(w).Bottom).Should().BeInRange(-1, 12);
        w.Key(Key.Backspace).Key(Key.Backspace);
        Settle(w);
        Popup(w).Height.Should().Be(tall);
        Popup(w).Y.Should().BeGreaterThanOrEqualTo(0);
        Popup(w).Bottom.Should().BeLessThanOrEqualTo(Height);
        Shows(w, "Option 1");
    });

    [Theory]
    [InlineData(false, 20)]
    [InlineData(false, 300)]
    [InlineData(true, 20)]
    [InlineData(true, 300)]
    public void An_app_says_how_tall_a_list_may_be(bool over, float top) => TestWindow.Run(() =>
    {
        var select = new Select<int>(Options(100)) { MaxHeight = 200, AlignItemWithTrigger = over };
        var combo = new Combobox<int>(Options(100)) { MaxHeight = 200 };
        using var w = new TestWindow(() => Div().SizeFull().Relative().Children(
            Div().Absolute().Left(20).Top(top).Child(Bare(select)),
            Div().Absolute().Left(400).Top(top).Child(Bare(combo))), new Size(Width, Height), 1);
        foreach (var opener in w.QueryAll(Role.ComboBox))
        {
            opener.Node.Focus();
            Settle(w.Draw().Key(Key.Down));
            Popup(w).Height.Should().Be(200);
            for (int i = 0; i < 30; i++)
            {
                w.Key(Key.Down).Draw();
                Popup(w).Height.Should().Be(200);
                Shows(w, Highlighted(w)!);
            }

            for (int i = 0; i < 20; i++)
            {
                w.Wheel(w.Get(Role.ListBox), i < 10 ? -40 : 40);
                Popup(w).Height.Should().Be(200);
            }

            Settle(w.Key(Key.Escape));
        }
    });

    [Fact]
    public void A_list_with_a_greatest_height_of_its_own_keeps_it() => TestWindow.Run(() =>
    {
        var items = Options(100);
        var select = new Select<int>(items) { AlignItemWithTrigger = false };
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().ItemsStart().Children(
            select.Trigger(Div().W(160).H(30).Child(select.ValueText(Div()))),
            select.Popover(() => Div().W(160).MaxH(150).FlexCol().Children(Rows(items, select.Item)))), new Size(Width, Height), 1);
        Open(w);
        Popup(w).Height.Should().Be(150);
    });

    /// <summary>A box that holds a search field over its list is kept in the window whole, and it is the list that gives way.</summary>
    [Fact]
    public void A_list_under_a_field_in_its_box_gives_way_to_the_room() => TestWindow.Run(() =>
    {
        var combo = new Combobox<int>(Options(5_000));
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().ItemsStart().Children(
            combo.Trigger(Div().W(160).H(30).Focusable()),
            combo.Popover(() =>
            {
                var rows = VirtualList(() => combo.Filtered.Keys, 24, row => combo.Item(Div().H(24).Child(Text(() => $"Option {row.Item}")), row, static key => key));
                combo.Layout = rows;
                return Div().W(200).FlexCol().Children(field = combo.Input(TextField().H(30).FlexNone()), combo.List(rows.Node));
            })), new Size(Width, Height), 1);
        w.Draw();
        w.Click(new Point(40, 30));
        Settle(w);
        var list = w.Get(Role.ListBox).Node.WindowBounds().Box;
        list.Bottom.Should().BeInRange(Height - 20, Height);
        list.Height.Should().BeInRange(450, Height - 50 - 30);
        field.BoundsIn().Height.Should().Be(30);
        w.QueryAll(Role.Option).Count.Should().BeInRange(15, 40);
        w.Type("Option 4999");
        Settle(w);
        w.Get(Role.ListBox).Node.WindowBounds().Box.Height.Should().Be(24);
    });

    /// <summary>The pickers of one value, whose list may lie over its trigger, and a select with a list that makes rows only for what shows.</summary>
    static Node Chooser(string picker, IKeyedCollection<int> items, SelectionModel<int> chosen)
    {
        if (picker != "Select")
        {
            return picker switch
            {
                "Win.ComboBox" => Win.ComboBox(items, chosen),
                "Mac.PopUpButton" => Mac.PopUpButton(items, chosen),
                _ => Adw.DropDown(items, chosen),
            };
        }

        var select = new Select<int>(items, chosen);
        return Div().FlexCol().Children(
            select.Trigger(Div().W(160).H(30).Child(select.ValueText(Div(), "Pick"))),
            select.Popover(() =>
            {
                var rows = VirtualList(() => Keys(items), 24, row => select.Item(Div().H(24).Child(select.ItemText(Text(() => $"Option {row.Item}"))), row, static key => key));
                select.Layout = rows;
                return rows.Node.W(160).Py(4);
            }));
    }

    static IReadOnlyList<int> Keys(IKeyedCollection<int> items)
    {
        int[] keys = new int[items.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = items.KeyAt(i);
        }

        return keys;
    }

    static ListCollection<int, int> Options(Signal<int> count) =>
        new(() => [.. Enumerable.Range(0, count.Value)], static id => id, static id => $"Option {id}");

    /// <summary>
    /// Over the trigger the list was given the height of its edges alone, in which a virtual list made no row and so never asked for more,
    /// then or the next time it opened.
    /// </summary>
    [Theory]
    [InlineData("Win.ComboBox")]
    [InlineData("Mac.PopUpButton")]
    [InlineData("Adw.DropDown")]
    [InlineData("Select")]
    public void A_list_shows_the_options_that_come_while_it_is_open_with_none(string picker) => TestWindow.Run(() =>
    {
        foreach (bool emptied in (bool[])[false, true])
        {
            var count = Signal(emptied ? 3 : 0);
            using var w = new TestWindow(() => Div().SizeFull().P(100).FlexCol().ItemsStart().Child(Chooser(picker, Options(count), Nothing())), new Size(Width, Height), 1);
            Open(w);
            w.QueryAll(Role.Option).Should().HaveCount(count.Value);
            count.Value = 0;
            Settle(w);
            w.QueryAll(Role.Option).Should().BeEmpty();
            count.Value = 3;
            Settle(w);
            w.QueryAll(Role.Option).Should().HaveCount(3);
            Shows(w, "Option 0");
            Shows(w, "Option 2");
            float tall = Popup(w).Height;
            Settle(w.Key(Key.Escape));
            w.Query(Role.ListBox).Should().BeNull();
            Open(w);
            w.QueryAll(Role.Option).Should().HaveCount(3);
            Popup(w).Height.Should().Be(tall);
        }
    });

    /// <summary>A list that had grown to show a later option kept that much, with nothing in it, once its options were few.</summary>
    [Theory]
    [InlineData("Win.ComboBox", 200, 3)]
    [InlineData("Win.ComboBox", 60, 5)]
    [InlineData("Win.ComboBox", 20, 3)]
    [InlineData("Mac.PopUpButton", 200, 3)]
    [InlineData("Mac.PopUpButton", 20, 3)]
    [InlineData("Adw.DropDown", 200, 3)]
    [InlineData("Select", 200, 3)]
    [InlineData("Select", 20, 3)]
    public void A_list_whose_options_become_few_is_as_tall_as_they_are(string picker, int from, int to) => TestWindow.Run(() =>
    {
        float Tall(int first)
        {
            var count = Signal(first);
            var chosen = Nothing();
            var details = new ChangeDetails(ChangeReason.None);
            chosen.Replace(first == to ? 0 : first * 3 / 4, ref details);
            using var w = new TestWindow(() => Div().SizeFull().Pt(250).Pl(100).FlexCol().ItemsStart().Child(Chooser(picker, Options(count), chosen)), new Size(600, 600), 1);
            w.Click(w.Get(Role.ComboBox));
            Settle(w);
            count.Value = to;
            Settle(w);
            w.QueryAll(Role.Option).Should().HaveCount(to);
            Shows(w, "Option 0");
            Shows(w, $"Option {to - 1}");
            return Popup(w).Height;
        }

        Tall(from).Should().Be(Tall(to));
    });

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(3, 60, 3)]
    [InlineData(5_000, 200, 18)]
    public void A_virtual_list_given_only_a_greatest_height_is_as_tall_as_its_rows(int count, float height, int most) => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, count)]);
        int made = 0;
        VirtualList<int> list = null!;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Child(
            (list = VirtualList(items, 30, row =>
            {
                made++;
                return Div().W(100).H(20).Child(Text(() => $"{row.Item}"));
            })).Node.MaxH(200)), new Size(Width, Height), 1);
        w.Draw();
        list.Node.BoundsIn().Height.Should().Be(height);
        made.Should().BeLessThanOrEqualTo(most);
        items.Value = [1, 2];
        w.Draw();
        list.Node.BoundsIn().Height.Should().Be(40);
        items.Value = [];
        w.Draw();
        list.Node.BoundsIn().Height.Should().Be(0);
        items.Value = [.. Enumerable.Range(0, 50)];
        w.Draw();
        list.Node.BoundsIn().Height.Should().Be(200);
        made.Should().BeLessThan(25);
    });

    static float TextCenter(Node node, string text)
    {
        var found = Find(node, text);
        found.IsAlive.Should().BeTrue(text);
        var box = found.WindowBounds().Box;
        return box.Y + (box.Height / 2);

        static Node Find(Node node, string text)
        {
            if ((node.Store.Ui[node.Id].Flags & UiFlags.Text) != 0 && node.Text == text)
            {
                return node;
            }

            for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
            {
                if (Find(child, text) is { IsAlive: true } found)
                {
                    return found;
                }
            }

            return default;
        }
    }

    static int Nodes(TestWindow w)
    {
        var top = w.Get(Role.ComboBox).Node;
        while (top.Parent.IsAlive)
        {
            top = top.Parent;
        }

        return Nodes(top);
    }

    static int Nodes(Node node)
    {
        int n = 1;
        for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
        {
            n += Nodes(child);
        }

        return n;
    }

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        public static TheoryData<string, string> Steps()
        {
            var all = new TheoryData<string, string>();
            foreach (string name in s_pickers.Keys.Where(static name => name.Contains('.')))
            {
                all.Add(name, "arrows");
                all.Add(name, "pages of arrows");
                all.Add(name, "wheel");
                all.Add(name, "hover");
            }

            return all;
        }

        /// <summary>The highlight and the wheel move through ten thousand options without allocating, rows made over included.</summary>
        [Theory]
        [MemberData(nameof(Steps))]
        public void Moving_through_ten_thousand_options_allocates_nothing(string picker, string scenario) => TestWindow.Run(() =>
        {
            using var w = Window(picker, 10_000, 20);
            var list = Open(w).Node;
            var box = list.WindowBounds().Box;
            Action<int> step = scenario switch
            {
                "arrows" => i => w.Key((i & 4) == 0 ? Key.Down : Key.Up),
                "pages of arrows" => i => w.Key((i & 64) == 0 ? Key.Down : Key.Up),
                "wheel" => i => w.Wheel(list, (i & 32) == 0 ? 30 : -30),
                _ => i => w.Hover(new Point(box.X + 30, box.Y + 20 + (i % 10 * 20))),
            };
            int n = Allocation.WarmUp(step, 400);
            Allocation.Measure(step, n, 400).Should().Be(0);
        });
    }
}
