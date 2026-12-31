using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Playground;

/// <summary>
/// Post, a made-up app for letters, to judge the iPhone skin's screens as a whole: tabs, pages with large titles, lists that are
/// swiped and edited, sheets, a cover and a pull to refresh. The Phone sample's Post page fills the window with it.
/// </summary>
static class IosScreens
{
    static readonly SvgDocument s_tray = Glyph("M2.5 11 V15.2 A1.8 1.8 0 0 0 4.3 17 H15.7 A1.8 1.8 0 0 0 17.5 15.2 V11 L14.9 4.2 A1.8 1.8 0 0 0 13.2 3 H6.8 A1.8 1.8 0 0 0 5.1 4.2 Z M2.5 11 H6.8 L8 13.2 H12 L13.2 11 H17.5"),
        s_folder = Glyph("M2.2 6.2 V14.6 A1.8 1.8 0 0 0 4 16.4 H16 A1.8 1.8 0 0 0 17.8 14.6 V7.4 A1.8 1.8 0 0 0 16 5.6 H10 L8.2 3.6 H4 A1.8 1.8 0 0 0 2.2 5.4 Z"),
        s_archive = Glyph("M2.6 3.6 H17.4 V7.2 H2.6 Z M3.8 7.2 V15.2 A1.6 1.6 0 0 0 5.4 16.8 H14.6 A1.6 1.6 0 0 0 16.2 15.2 V7.2 M7.8 10.4 H12.2"),
        s_sliders = Glyph("M2.6 6 H9.6 M14.4 6 H17.4 M12 6 m-2.2 0 a2.2 2.2 0 1 0 4.4 0 a2.2 2.2 0 1 0 -4.4 0 M2.6 14 H5.6 M10.4 14 H17.4 M8 14 m-2.2 0 a2.2 2.2 0 1 0 4.4 0 a2.2 2.2 0 1 0 -4.4 0"),
        s_write = Glyph("M16.4 9.6 V15 A2 2 0 0 1 14.4 17 H5 A2 2 0 0 1 3 15 V5.6 A2 2 0 0 1 5 3.6 H10.4 M8 12 L8.6 9.4 L15.6 2.4 A1.3 1.3 0 0 1 17.6 4.4 L10.6 11.4 Z"),
        s_filter = Glyph("M3 5.6 H17 M5.6 10 H14.4 M8.2 14.4 H11.8"), s_flag = Glyph("M4.6 17.4 V3.4 C7.6 1.8 11 5 15.4 3.4 V11.2 C11 12.8 7.6 9.6 4.6 11.2"),
        s_more = SvgDocument.Parse("""<svg viewBox="0 0 20 20"><g fill="currentColor"><circle cx="4" cy="10" r="1.6"/><circle cx="10" cy="10" r="1.6"/><circle cx="16" cy="10" r="1.6"/></g></svg>"""),
        s_bin = Glyph("M3.4 5.2 H16.6 M8 5 V3.2 H12 V5 M5 5.2 L5.8 15.6 A1.5 1.5 0 0 0 7.3 17 H12.7 A1.5 1.5 0 0 0 14.2 15.6 L15 5.2 M8.4 8.4 V13.6 M11.6 8.4 V13.6"),
        s_reply = Glyph("M8.4 4 L3 9 L8.4 14 V11 C12.4 11 15 12 17 15.6 C16.6 10.4 13.6 7.2 8.4 7 Z"), s_letter = Glyph("M2.4 5 H17.6 V15 H2.4 Z M2.4 5.4 L10 11 L17.6 5.4");

    static SvgDocument Glyph(string path) =>
        SvgDocument.Parse($"""<svg viewBox="0 0 20 20"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    /// <summary>What a screen of the app shows.</summary>
    abstract record Place(string Title);

    sealed record Inbox() : Place("Inbox");

    sealed record Reading(Letter Letter) : Place(Letter.Subject);

    sealed record Boxed(string Name) : Place(Name);

    sealed record AllBoxes() : Place("Boxes");

    sealed record Old() : Place("Archive");

    sealed record Options() : Place("Settings");

    sealed record Swipes() : Place("Swipe Actions");

    /// <summary>What is open over the app, so that it outlasts a move between its screens.</summary>
    sealed class Over
    {
        public readonly Signal<bool> Writing = Signal(false), Filter = Signal(false), Tour = Signal(false), Discard = Signal(false), Leaving = Signal(false);
        public readonly Signal<string> To = Signal(""), Subject = Signal(""), Text = Signal("");
        public readonly Signal<int> Card = Signal(0);

        public bool Written => Text.Value.Length > 0 || Subject.Value.Length > 0;

        public void Write(string to = "", string subject = "") => (To.Value, Subject.Value, Text.Value, Writing.Value) = (to, subject, "", true);
    }

    /// <summary>Builds the app.</summary>
    /// <param name="post">Its letters and settings.</param>
    /// <param name="leave">What "Leave Post" in its settings does; <see langword="null"/> for no such row.</param>
    public static Node Build(Post post, Action? leave = null)
    {
        var over = new Over();
        return Div().SizeFull().Children(
            Ios.Tabs(new(Signal(0),
            [
                new(static () => "Inbox", s_tray, () => Stack(post, over, new Inbox(), leave)) { Badge = () => post.Unread },
                new(static () => "Boxes", s_folder, () => Stack(post, over, new AllBoxes(), leave)),
                new(static () => "Archive", s_archive, () => Stack(post, over, new Old(), leave)),
                new(static () => "Settings", s_sliders, () => Stack(post, over, new Options(), leave)),
            ])
            {
                Search = new(post.Words, () => Search(post, over)) { Placeholder = "Search letters" }, Minimizes = true, Sidebar = true,
            }),
            Writing(post, over), Filter(post, over), Tour(over));
    }

    static Node Stack(Post post, Over over, Place root, Action? leave)
    {
        var path = new ScreenPath<Place>(root);
        return Ios.NavigationStack(new ScreenStack<Place>(path, screen => screen.Value switch
        {
            Inbox => Letters(post, over, path),
            Reading reading => Read(post, over, path, reading.Letter),
            Boxed box => Ios.Page(new() { Large = true }, () => Ios.List(IosListStyle.InsetGrouped,
                () => Ios.Section(() => post.In(box.Name), letter => Summary(post, letter).OnClick(_ => Open(path, letter))).Hidden(() => post.In(box.Name).Count == 0),
                () => Ios.Section(null, $"Letters you put in {box.Name} show here.", Ios.Row("Nothing here yet", icon: s_letter)).Hidden(() => post.In(box.Name).Count > 0))),
            AllBoxes => Boxes(post, path),
            Old => Archive(post, path),
            Swipes => Ios.Page(new(), () => Ios.List(IosListStyle.InsetGrouped, () => Ios.Section(null, "The other action stays under “More”.",
                [.. new[] { "Flag", "Archive", "Nothing" }.Select(choice => Ios.Row(choice, accessory: IosAccessory.Checkmark, selected: () => post.Swipe.Value == choice).OnClick(_ => post.Swipe.Value = choice))]))),
            _ => Settings(post, over, path, leave),
        }) { Title = static place => place.Title });
    }

    static Node Letters(Post post, Over over, ScreenPath<Place> path) => Ios.Page(new()
    {
        Large = true,
        Refresh = post.Fetch,
        Trailing = () => [Ios.BarGroup(Ios.BarButton("Filter", () => over.Filter.Value = true, s_filter), Ios.BarButton("New Letter", () => over.Write(), s_write))],
    }, () => Ios.List(IosListStyle.Plain,
        () => Ios.Section(() => post.Shown, letter => Actions(post, letter, Summary(post, letter).OnClick(_ => Open(path, letter)))),
        () => Ios.Label(() => post.Shown.Count == 0 ? "No Letters" : post.Filters ? "Some letters are hidden by the filter" : post.Updated.Value, IosTextStyle.Footnote)
            .TextColor(IosColors.SecondaryLabel).TextCenter().Px(16).Py(20)));

    static void Open(ScreenPath<Place> path, Letter letter)
    {
        letter.Unread.Value = false;
        path.Push(new Reading(letter));
    }

    static Node Actions(Post post, Letter letter, Node row) => Ios.SwipeActions(row,
        () => post.Swipe.Peek() == "Flag"
            ? [new("Delete", () => post.Delete(letter)) { Icon = s_bin, Destructive = true }, new(letter.Flagged.Peek() ? "Unflag" : "Flag", () => letter.Flagged.Value = !letter.Flagged.Peek()) { Icon = s_flag, Color = IosColors.SystemOrange }]
            : [new("Delete", () => post.Delete(letter)) { Icon = s_bin, Destructive = true }],
        () => [new(letter.Unread.Peek() ? "Read" : "Unread", () => letter.Unread.Value = !letter.Unread.Peek()) { Icon = s_letter, Color = IosColors.SystemBlue }]);

    static Node Summary(Post post, Letter letter) => Ios.Row(Div().FlexRow().Py(10).Children(
        Div().FlexNone().W(18).Pt(6).Child(Div().Size(10).RoundedFull().Bg(static t => t.Accent).Hidden(() => !letter.Unread.Value).Role(Role.Image).Label("Unread")),
        Div().Flex1().MinW(0).FlexCol().Gap(1).Children(
            Beside(Ios.Label(letter.From, IosTextStyle.Headline).Truncate(), Div().FlexRow().FlexNone().ItemsCenter().Gap(6).Children(
                Svg(s_flag).Size(15).FlexNone().TextColor(IosColors.SystemOrange).Hidden(() => !letter.Flagged.Value).Role(Role.Image).Label("Flagged"),
                Ios.Label(letter.When, IosTextStyle.Subheadline).TextColor(IosColors.SecondaryLabel))),
            Ios.Label(letter.Subject, IosTextStyle.Subheadline).Truncate(),
            Ios.Label(letter.Text, IosTextStyle.Subheadline).TextColor(IosColors.SecondaryLabel).LineClamp(2).Hidden(() => !post.Previews.Value))), IosAccessory.Chevron);

    /// <summary>Whether the text is too large for two things on a line.</summary>
    static bool IsLarge => Preferences.TextScale >= 1.6f;

    /// <summary>A name with what is said of it at the end of its line, or under it where the text is too large for both.</summary>
    static Node Beside(Node name, Node about) => Div().Children(name, about).Bind(static () => IsLarge, (n, large) =>
    {
        _ = large ? n.FlexCol().ItemsStart() : n.FlexRow().ItemsCenter().JustifyBetween().Gap(6);
        name.MinW(0).MaxW(Length.Full).FlexShrink(1);
    });

    static Node Read(Post post, Over over, ScreenPath<Place> path, Letter letter)
    {
        void Leave(Action<Letter> then)
        {
            path.Pop();
            then(letter);
        }

        Node More()
        {
            var menu = new HL.Menu<string>(new ListCollection<string, string>(static () => ["Unread", "Flag", "Move to Cabin", "Delete"], static k => k, static k => k))
            {
                OnAction = (key, _) =>
                {
                    switch (key)
                    {
                        case "Unread": letter.Unread.Value = true; break;
                        case "Flag": letter.Flagged.Value = !letter.Flagged.Peek(); break;
                        case "Move to Cabin": Leave(l => post.Move(l, "Cabin")); break;
                        default: Leave(post.Delete); break;
                    }
                },
            };
            return Ios.MenuButton(Ios.BarButton("More", icon: s_more), menu, () =>
                [Ios.MenuItem(menu, "Unread", s_letter), Ios.MenuItem(menu, "Flag", s_flag), Ios.MenuItem(menu, "Move to Cabin", s_folder), Ios.MenuSeparator(menu), Ios.MenuItem(menu, "Delete", s_bin, IosButtonRole.Destructive)]);
        }

        return Ios.Page(new()
        {
            Title = () => letter.From,
            Subtitle = () => letter.When,
            Trailing = () => [Ios.BarGroup(Ios.BarButton("Reply", () => over.Write(letter.From, "Re: " + letter.Subject), s_reply), More())],
        }, () => Div().FlexCol().Gap(16).Px(16).Py(12).Children(
            Ios.Label(letter.Subject, IosTextStyle.Title1).Bold().Heading(1),
            Div().FlexRow().ItemsCenter().Gap(12).Children(
                Div().FlexNone().Size(44).RoundedFull().Bg(IosColors.SystemIndigo).TextColor(Rgba.White).FlexRow().ItemsCenter().JustifyCenter().AccessibilityHidden().Child(Text(letter.Initials).TextSize(17).FixedTextSize().SemiBold()),
                Div().FlexCol().MinW(0).Children(Ios.Label(letter.From, IosTextStyle.Headline).Truncate(), Ios.Label("To you, " + letter.When, IosTextStyle.Subheadline).TextColor(IosColors.SecondaryLabel))),
            Div().H(1).Bg(static t => t.Border),
            Ios.Label(letter.Text, IosTextStyle.Body).Selectable()));
    }

    static Node Boxes(Post post, ScreenPath<Place> path)
    {
        Signal<bool> editing = Signal(false), adding = Signal(false);
        var name = Signal("");
        return Div().SizeFull().Children(
            Ios.Page(new()
            {
                Large = true,
                Leading = () => [Ios.BarButton("New Box", () => adding.Value = true, s_folder)],
                Trailing = () => [Div().Show(() => editing.Value, () => Ios.BarButton("Done", () => editing.Value = false), () => Ios.BarButton("Edit", () => editing.Value = true))],
            }, () => Ios.List(IosListStyle.InsetGrouped,
                () => Ios.Section("Post", null,
                    Ios.Row("Inbox", value: () => post.Unread, icon: s_tray, accessory: IosAccessory.Chevron).OnClick(_ => path.Push(new Inbox())),
                    Ios.Row("Archive", value: () => post.Archive.Length.ToString("N0", CultureInfo.CurrentCulture), icon: s_archive, accessory: IosAccessory.Chevron).OnClick(_ => path.Push(new Old()))),
                () => Ios.Section(() => post.Boxes.Value, box => Ios.Row(box, icon: s_folder, accessory: IosAccessory.Chevron).OnClick(_ =>
                    {
                        if (!editing.Peek())
                        {
                            path.Push(new Boxed(box));
                        }
                    }), "Your Boxes", "Swipe a box aside to delete it, or press Edit to put them in another order.",
                    () => editing.Value, box => post.Boxes.Value = [.. post.Boxes.Peek().Where(b => b != box)], (from, to) =>
                    {
                        List<string> boxes = [.. post.Boxes.Peek()];
                        string moved = boxes[from];
                        boxes.RemoveAt(from);
                        boxes.Insert(to, moved);
                        post.Boxes.Value = boxes;
                    }))),
            Ios.Alert(adding, "New Box", static () => "Letters can be moved to it from their menu.",
                [new("Cancel", IosButtonRole.Cancel), new("Add", IosButtonRole.Primary, () =>
                {
                    string box = name.Peek().Trim();
                    name.Value = "";
                    if (box.Length > 0 && !post.Boxes.Peek().Contains(box, StringComparer.CurrentCulture))
                    {
                        post.Boxes.Value = [.. post.Boxes.Peek(), box];
                    }
                })], () => Ios.AlertField(name, "Name")));
    }

    static Node Archive(Post post, ScreenPath<Place> path) => Ios.Page(new() { Large = true, Subtitle = () => $"{post.Archive.Length:N0} letters" }, () =>
    {
        var keys = post.Archive.ToDictionary(static l => l.Id);
        var list = new HL.ListBox<int>(new ListCollection<Letter, int>(() => post.Archive, static l => l.Id, static l => l.From + ", " + l.Subject)) { OnAction = id => path.Push(new Reading(keys[id])) };
        return Ios.List(IosListStyle.Plain, list, () => post.Archive, static l => l.Id, (float)Math.Ceiling(24 + (IsLarge ? 62 : 42) * Preferences.TextScale), static row => Ios.Row(Div().FlexCol().Gap(1).Children(
            Beside(Ios.Label(() => row.Item.From, IosTextStyle.Headline).Truncate(), Ios.Label(() => row.Item.When, IosTextStyle.Subheadline).TextColor(IosColors.SecondaryLabel).NoWrap().FlexNone()),
            Ios.Label(() => row.Item.Subject, IosTextStyle.Subheadline).TextColor(IosColors.SecondaryLabel).Truncate()), IosAccessory.Chevron));
    });

    static Node Search(Post post, Over over)
    {
        var path = new ScreenPath<Place>(new Inbox());
        return Ios.NavigationStack(new ScreenStack<Place>(path, screen => screen.Value is Reading reading
            ? Read(post, over, path, reading.Letter)
            : Ios.Page(new() { Title = static () => "Search", Large = true }, () => Ios.List(IosListStyle.Plain,
                () => Ios.Section(() => post.Found, letter => Summary(post, letter).OnClick(_ => Open(path, letter))),
                () => Ios.Label(() => post.Words.Value.Length == 0 ? "Look for a sender, a subject or a word in a letter." : post.Found.Count == 0 ? $"Nothing for “{post.Words.Value}”" : "", IosTextStyle.Subheadline)
                    .TextColor(IosColors.SecondaryLabel).TextCenter().Px(32).Py(24)))) { Title = static _ => "Search" });
    }

    static Node Settings(Post post, Over over, ScreenPath<Place> path, Action? leave) => Div().SizeFull().Children(
        Ios.Page(new() { Large = true }, () => Ios.List(IosListStyle.InsetGrouped,
        [
            () => Ios.Section("Letters", "Previews show the first two lines of a letter under its subject.",
                Ios.Row("Show Previews", control: Ios.Switch(post.Previews)),
                Ios.Row("Group by Subject", control: Ios.Switch(post.Threads)),
                Ios.Row("Swipe Actions", value: () => post.Swipe.Value, accessory: IosAccessory.Chevron).OnClick(_ => path.Push(new Swipes()))),
            () => Ios.Section("Sounds", null,
                Ios.Row("Play Sounds", control: Ios.Switch(post.Sounds)),
                Ios.Row(Div().Py(8).Child(Ios.Slider(post.Volume, disabled: () => !post.Sounds.Value).Label("Volume")), IosAccessory.None)),
            () => Ios.Section("Sending", "How long a letter waits before it leaves, so that you can change your mind.",
                Ios.Row("Undo Send", value: () => $"{post.Undo.Value:0} s", control: Ios.Stepper(post.Undo, 0, 30, 5))),
            () => Ios.Section(null, null,
                Ios.Row("Show the Tour", icon: s_letter).OnClick(_ => (over.Card.Value, over.Tour.Value) = (0, true)),
                Ios.Row("Version", value: static () => "1.0")),
            .. leave is null ? Array.Empty<Func<Node>>() : [() => Ios.Section(null, null, Ios.Row(Ios.Label("Leave Post", IosTextStyle.Body).TextColor(IosColors.SystemRed).Py(15), IosAccessory.None).OnClick(_ => over.Leaving.Value = true))],
        ])),
        Ios.Alert(over.Leaving, "Leave Post?", "The letters are as they were when you come back.",
            [new("Cancel", IosButtonRole.Cancel), new("Leave", IosButtonRole.Destructive, () => leave?.Invoke())]));

    /// <summary>A letter being written, which doesn't go away by a swipe once there is something in it.</summary>
    static Node Writing(Post post, Over over)
    {
        void Close()
        {
            if (over.Written)
            {
                over.Discard.Value = true;
            }
            else
            {
                over.Writing.Value = false;
            }
        }

        return Ios.Sheet(over.Writing, () => Div().SizeFull().Children(
            Ios.Page(new()
            {
                Title = () => over.Subject.Value.Length > 0 ? over.Subject.Value : "New Letter",
                Leading = () => [Ios.BarClose("Close", Close)],
                Trailing = () => [Ios.BarDone("Send", () =>
                {
                    post.Send(over.To.Peek(), over.Subject.Peek(), over.Text.Peek());
                    over.Writing.Value = false;
                }, disabled: () => over.To.Value.Length == 0)],
            }, () => Div().FlexCol().Gap(12).Px(16).Py(12).Children(
                Ios.TextField(over.To, "To"), Ios.TextField(over.Subject, "Subject"), Ios.TextArea(over.Text, "Your letter", rows: 9))),
            Ios.ActionSheet(over.Discard, "Delete this draft?", null,
                [new("Delete Draft", IosButtonRole.Destructive, () => over.Writing.Value = false), new("Keep Writing", IosButtonRole.Cancel)])),
            new() { Locked = () => over.Written, OnLocked = () => over.Discard.Value = true });
    }

    static Node Filter(Post post, Over over) => Ios.Sheet(over.Filter, () => Ios.Page(new()
    {
        Title = static () => "Filter",
        Trailing = () => [Ios.BarDone("Done", () => over.Filter.Value = false)],
    }, () => Ios.List(IosListStyle.InsetGrouped,
        () => Ios.Section("Show Only", null,
            Ios.Row("Unread", icon: s_letter, control: Ios.Switch(post.OnlyUnread)),
            Ios.Row("Flagged", icon: s_flag, control: Ios.Switch(post.OnlyFlagged))),
        () => Ios.Section("From", "Pull the sheet up for all of them.",
            [.. post.Letters.Peek().Select(static l => l.From).Distinct(StringComparer.Ordinal).Select(static name => Ios.Row(name))]))),
        new() { Detents = [IosDetent.Medium, IosDetent.Large] });

    static Node Tour(Over over)
    {
        (SvgDocument Icon, string Title, string Text)[] cards =
        [
            (s_tray, "Pull for new letters", "Pull the inbox down until the wheel turns, then let go."),
            (s_flag, "Swipe a letter", "To the left to flag or delete it, to the right to mark it as read."),
            (s_folder, "Keep what matters", "Make boxes of your own and put them in the order you like."),
        ];
        return Ios.FullScreenCover(over.Tour, () => Ios.Page(new()
        {
            Title = static () => "Tour",
            Leading = () => [Ios.BarClose("Close", () => over.Tour.Value = false)],
        }, () => Div().FlexCol().ItemsCenter().Gap(20).Px(32).Pt(80).Children(
            Div().FlexCol().ItemsCenter().Gap(20).For<int>(() => [over.Card.Value], card => Div().FlexCol().ItemsCenter().Gap(20).Children(
                Svg(cards[card].Icon).Size(96).TextColor(static t => t.Accent).AccessibilityHidden(),
                Ios.Label(cards[card].Title, IosTextStyle.Title1).Bold().TextCenter().Heading(1),
                Ios.Label(cards[card].Text, IosTextStyle.Body).TextCenter().TextColor(IosColors.SecondaryLabel))),
            Ios.PageControl(over.Card, () => cards.Length, background: true),
            Div().For<bool>(() => [over.Card.Value == cards.Length - 1], last => Ios.Button(last ? "Start" : "Continue", IosButtonStyle.Filled, size: IosControlSize.Large).OnClick(_ =>
            {
                if (last)
                {
                    over.Tour.Value = false;
                }
                else
                {
                    over.Card.Value++;
                }
            })))));
    }
}
