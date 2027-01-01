using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Lists;

#region todo-model
public sealed class Todo(int id, string title)
{
    public int Id { get; } = id;
    public Signal<string> Title { get; } = new(title);
    public Signal<bool> Done { get; } = new(false);
}
#endregion

static class Keyed
{
    static readonly Rgba Muted = Rgba.Hex(0x8B93A1), Line = Rgba.Hex(0x2C3038);
    static int s_next = 100;

    #region for
    static Node TodoList(Signal<IReadOnlyList<Todo>> todos) =>
        Div().Gap(4).For(todos, todo =>
            Div().Flex().ItemsCenter().Gap(8).H(32).Px(8).BorderB().BorderColor(Line)
                .OnClick(_ => todo.Done.Value = !todo.Done.Peek())
                .Child(Text(() => todo.Done.Value ? "✓" : "○"))
                .Child(Text(todo.Title)));
    #endregion

    static void Edits(Signal<IReadOnlyList<Todo>> todos, Todo gone)
    {
        #region for-edits
        // Add: a new list with one more item. Existing rows stay as they are.
        todos.Value = [.. todos.Peek(), new Todo(s_next++, "Write the docs")];

        // Remove: a new list without it. Its row and everything the row made are freed.
        todos.Value = todos.Peek().Where(t => t != gone).ToArray();

        // Reorder: the rows move; none is rebuilt.
        todos.Value = todos.Peek().OrderBy(t => t.Title.Peek()).ToArray();

        // Change one: write its own signal. The list does not run at all.
        todos.Peek()[0].Title.Value = "Write better docs";
        #endregion
    }

    #region for-records
    sealed record Contact(int Id, string Name, string Email);

    static Node Contacts(Signal<IReadOnlyList<Contact>> contacts) =>
        Div().For(contacts, c =>
            Div().Flex().Gap(12).H(28)
                .Child(Div().W(220).Child(Text(c.Name)))
                .Child(Text(c.Email).TextColor(Muted)));
    #endregion

    static void ReplaceRecord(Signal<IReadOnlyList<Contact>> contacts)
    {
        #region for-record-replace
        var list = contacts.Peek().ToArray();
        list[0] = list[0] with { Email = "ada@new.example" };   // a different value, so a different key:
        contacts.Value = list;                                   // its row is freed and built again
        #endregion
    }

    static Node FromFunction(Signal<IReadOnlyList<Todo>> todos, Signal<bool> hideDone)
    {
        #region for-func
        return Div().For(
            () => hideDone.Value ? todos.Value.Where(t => !t.Done.Value).ToArray() : todos.Value,
            todo => Text(todo.Title));
        #endregion
    }

    static Node AroundList(Signal<IReadOnlyList<Todo>> todos)
    {
        #region for-siblings
        return Div().Gap(4)
            .Child(Text("To do").SemiBold())
            .For(todos, todo => Text(todo.Title))
            // Added after the list: stays after its rows.
            .Child(Text(t => t.Append($"{todos.Value.Count} items")).TextColor(Muted));
        #endregion
    }
}

static class Conditional
{
    static readonly Rgba Muted = Rgba.Hex(0x8B93A1);

    static Node Details(Signal<bool> expanded, Signal<string?> error)
    {
        #region show
        return Div().Gap(8)
            .Child(Text("Advanced").OnClick(_ => expanded.Value = !expanded.Peek()))
            .Show(() => expanded.Value,
                () => Div().Gap(4).Children(Text("Retries"), Text("Timeout")))
            .Show(() => error.Value is not null,
                () => Text(() => error.Value ?? "").TextColor(Rgba.Hex(0xE5484D)),
                () => Text("No errors").TextColor(Muted));
        #endregion
    }

    sealed record Person(string Name, string Email);

    static Node Contact(Signal<Person?> selected)
    {
        #region show-value
        return Div().Show(() => selected.Value,
            person => Div().Gap(4).Children(Text(person.Name), Text(person.Email).TextColor(Muted)),
            () => Text("Pick someone from the list").TextColor(Muted));
        #endregion
    }

    static Node Hiding(Signal<bool> expanded)
    {
        #region hidden
        return Div().Hidden(() => !expanded.Value).Children(Text("Retries"), Text("Timeout"));
        #endregion
    }
}

static class Virtual
{
    static readonly Rgba Muted = Rgba.Hex(0x8B93A1), Line = Rgba.Hex(0x2C3038);

    #region virtual-model
    public sealed record Message(string From, string Body);
    #endregion

    #region virtual
    static VirtualList<Message> Inbox(Signal<IReadOnlyList<Message>> inbox) =>
        VirtualList(inbox, 56, row =>
            Div().Px(12).Py(8).Gap(2).BorderB().BorderColor(Line).Children(
                Text(() => row.Item.From).SemiBold(),
                Text(() => row.Item.Body).TextColor(Muted)));
    #endregion

    static Node Page(Signal<IReadOnlyList<Message>> inbox)
    {
        #region virtual-use
        var list = Inbox(inbox);
        return Div().SizeFull().Children(
            Div().Flex().Gap(8).P(8).Children(
                Text("Top").OnClick(_ => list.ScrollToIndex(0, ScrollAlign.Start, animate: true)),
                Text("End").OnClick(_ => list.ScrollToIndex(list.Count - 1, ScrollAlign.End))),
            list.Flex1());                  // the list is its own scroll view: give it a height
        #endregion
    }

    static Node Log(Signal<IReadOnlyList<string>> lines)
    {
        #region virtual-end
        return VirtualList(lines, itemSize: 20, row => Text(() => row.Item))
            .StayAtEnd()
            .Flex1();
        #endregion
    }

    static void Report(VirtualList<Message> list)
    {
        #region virtual-report
        var (first, end) = list.Rendered;            // the items that have rows now
        float top = list.OffsetOf(500);              // where item 500 starts in the content
        Console.WriteLine($"{list.Count} items, rows for {first}–{end}, item 500 at {top} px");
        #endregion
    }

    static VirtualList<string> Source(Signal<IReadOnlyList<string>> lines)
    {
        #region virtual-wide
        return VirtualList(lines, 19, row =>
            Div().H(19).Px(8).HoverBg(Line).Child(Text(() => row.Item).FontMono().NoWrap()))
            .OverflowScroll().Flex1();            // both ways; by itself a list scrolls down only
        #endregion
    }

    static VirtualList<string> Album(string[] photos)
    {
        #region virtual-grid
        return VirtualList<string>(() => photos, 180, row =>
            Div().P(8).Rounded(8).Bg(Line).Child(Text(() => row.Item)))
            .GridColsFill(160).Gap(12).Flex1();   // as many columns as fit, each at least 160 px
        #endregion
    }

    static VirtualList<string> Strip(string[] photos)
    {
        #region virtual-horizontal
        return VirtualList<string>(() => photos, 160, row =>
            Div().W(160).P(4).Child(Text(() => row.Item)),
            orientation: Orientation.Horizontal).H(120);   // scrolls sideways; give it a width
        #endregion
    }

    #region virtual-row-state-model
    public sealed record Mail(int Id, string From, string Subject, string Body);
    #endregion

    static VirtualList<Mail> Threads(Signal<IReadOnlyList<Mail>> mails)
    {
        #region virtual-row-state
        var expanded = RowState(false, (Mail m) => m.Id);   // one value per mail, kept by its id
        return VirtualList(mails, 48, row =>
        {
            var open = expanded.For(row);                    // the value for whichever mail the row shows
            var body = Text(() => row.Item.Body).TextColor(Muted).Hidden(() => !open.Value);
            return Div().Px(12).Py(8).BorderB().BorderColor(Line)
                .OnClick(_ => open.Value = !open.Value)
                .Children(Text(() => row.Item.Subject).SemiBold(), body);
        });
        #endregion
    }

    static void Collapse(RowState<Mail, int, bool> expanded, Mail first)
    {
        #region virtual-row-state-use
        expanded[first] = true;   // open one, whether a row shows it or not
        expanded.Clear();         // close them all
        #endregion
    }

    static VirtualList<string> FromFunction(string[] lines)
    {
        #region virtual-func
        return VirtualList<string>(() => lines, 24, row =>
            Div().Flex().Gap(12).Children(
                Text(t => t.Append(row.Index + 1)).TextColor(Muted).W(48),   // the row's index, tracked
                Text(() => row.Item)));
        #endregion
    }
}
