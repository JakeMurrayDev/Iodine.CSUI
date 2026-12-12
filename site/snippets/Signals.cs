using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Signals;

static class Basics
{
    static void Cells()
    {
        #region signal
        var count = Signal(0);

        count.Value = 1;              // a write
        count.Value++;                // a read, then a write
        count.Update(n => n * 2);     // a write worked out from the value before
        int now = count.Peek();       // a read that subscribes nothing
        #endregion
        Console.WriteLine(now);
    }

    static void Equal()
    {
        #region signal-equal
        var name = Signal("Ada");
        name.Value = "Ada";            // equal to what it holds: nothing runs

        var tags = new Signal<string>("a", StringComparer.OrdinalIgnoreCase);
        tags.Value = "A";              // equal by its comparer: nothing runs
        #endregion
    }

    static void Mutable()
    {
        #region signal-mutate
        var log = Signal(new List<string>());
        log.Mutate(lines => lines.Add("started"));   // changed in place: readers run, always
        #endregion
    }

    static void Memos()
    {
        #region memo
        var first = Signal("Ada");
        var last = Signal("Lovelace");
        var full = Memo(() => $"{first.Value} {last.Value}");

        Text(() => full.Value);       // runs again when either name changes
        #endregion
    }

    static void MemoStops()
    {
        #region memo-stops
        var count = Signal(1);
        var isEven = Memo(() => count.Value % 2 == 0);

        Effect(() => Console.WriteLine(isEven.Value ? "even" : "odd"));

        count.Value = 3;    // isEven works itself out again: still false, so the effect does not run
        count.Value = 4;    // now true: the effect runs
        #endregion
    }

    static void Effects()
    {
        #region effect
        var count = Signal(0);
        // Runs at once, printing "count is 0", then again after each change.
        var effect = Effect(() => Console.WriteLine($"count is {count.Value}"));

        count.Value = 1;      // prints "count is 1"
        effect.Dispose();
        count.Value = 2;      // prints nothing
        #endregion
    }

    static void Dynamic()
    {
        #region effect-dynamic
        var showEmail = Signal(false);
        var name = Signal("Ada");
        var email = Signal("ada@example.com");

        Effect(() => Console.WriteLine(showEmail.Value ? email.Value : name.Value));
        // While showEmail is false, the effect depends on showEmail and name only:
        // a change to email does not run it.
        #endregion
    }

    static Node ValueOrFunction()
    {
        #region value-or-function
        var label = Signal("Draft");

        return Div().Children(
            Text(label.Value),          // reads "Draft" once, now: never changes
            Text(() => label.Value),    // a function: runs again when label changes
            Text(label));               // the signal itself: bound with no closure
        #endregion
    }

    static void Batching()
    {
        var first = Signal("Ada");
        var last = Signal("Lovelace");
        Effect(() => Console.WriteLine($"{first.Value} {last.Value}"));

        #region batch
        Batch(() =>
        {
            first.Value = "Grace";
            last.Value = "Hopper";
        });   // the effect that reads both runs once, here

        using (BatchScope())   // the same, without a closure
        {
            first.Value = "Ada";
            last.Value = "Lovelace";
        }
        #endregion
    }

    static void Owners()
    {
        var count = Signal(0);
        #region owner
        Owner owner = Root(root =>
        {
            Effect(() => Console.WriteLine(count.Value));
            OnCleanup(() => Console.WriteLine("cleaned up"));
            return root;
        });

        owner.Dispose();   // disposes the effect and prints "cleaned up"
        #endregion
    }

    static void Refresh(int id) => Console.WriteLine(id);

    static void Rerun()
    {
        #region owner-rerun
        var selectedId = Signal(1);

        Effect(() =>
        {
            int id = selectedId.Value;
            // Made inside the effect, so owned by it: when selectedId changes, this timer
            // is cancelled before the effect runs again and makes a new one.
            UI.Every(TimeSpan.FromSeconds(5), () => Refresh(id));
        });
        #endregion
    }

    static void Untracked()
    {
        var query = Signal("");
        var pageSize = Signal(20);
        var sort = Signal("title");
        var newestFirst = Signal(false);
        #region untrack
        string Order() => newestFirst.Value ? $"{sort.Value}, newest first" : sort.Value;

        Effect(() =>
        {
            string q = query.Value;                  // a dependency
            int size = pageSize.Peek();              // one signal read, not a dependency
            string order = Untrack(Order);           // a whole function: neither of its reads is one
            Console.WriteLine($"search {q}, {size} a page, sorted by {order}");
        });
        #endregion
    }

    static readonly Rgba SelectedBg = Rgba.Hex(0x23395C);

    #region set-selector
    static Node Checklist(IReadOnlyList<int> ids)
    {
        var checkedIds = Signal(System.Collections.Immutable.ImmutableArray<int>.Empty);
        var isChecked = new SetSelector<int>(checkedIds);
        var list = Div();
        foreach (int id in ids)
        {
            list.Child(Div().H(28)
                .Bg(() => isChecked.Contains(id) ? SelectedBg : Rgba.Transparent)
                .OnClick(_ => checkedIds.Value = isChecked.Contains(id)
                    ? checkedIds.Value.Remove(id)
                    : checkedIds.Value.Add(id)));
        }

        return list;
    }
    #endregion

    #region selector
    static Node List(IReadOnlyList<int> ids)
    {
        var selected = Signal(-1);
        var isSelected = new Selector<int>(selected);

        var list = Div();
        foreach (int id in ids)
        {
            list.Child(Div().H(28)
                .Bg(() => isSelected.IsSelected(id) ? SelectedBg : Rgba.Transparent)
                .OnClick(_ => selected.Value = id)
                .Child(Text(id)));
        }

        return list;
    }
    #endregion

    static Node Bindings(Signal<bool> on)
    {
        #region bind
        return Div().Border()
            .Bind(() => on.Value,
                  static (node, value) => node.StyleRef.BorderWidths = Edges.All(value ? 2 : 1));
        #endregion
    }
}
