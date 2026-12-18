using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Logbook;

/// <summary>
/// A document in one long text. Beside it are an outline that says where one is, and comments level with the words they
/// are about; over what is selected, the tools to format it or to say something about it. Where the window is too narrow,
/// the outline and the comments are in popups.
/// </summary>
public sealed class LogbookApp
{
    /// <summary>How wide the window must be for the outline to stand beside the page.</summary>
    public const float OutlineFrom = 1120;

    /// <summary>How wide the window must be for the comments to stand beside their words.</summary>
    public const float MarginFrom = 800;

    const float ToolsAway = 8;

    readonly string _text;
    readonly FormatRun[] _runs;
    readonly Signal<bool> _open = Signal(false), _writing = Signal(false), _inText = Signal(false), _inTools = Signal(false);
    readonly Signal<(int, int)> _dismissed = Signal((0, 0));
    readonly Signal<string> _words = Signal("");
    readonly Signal<float> _marginEnd = Signal(0f);
    readonly Popup _tools;
    readonly Toolbar _bar = new() { Loop = true };
    Node _paper, _grip, _firstTool;
    Memo<Chapter?> _here;
    Memo<Remark?> _near;
    Memo<(Bounds Box, bool Shows)> _held;

    /// <summary>Make the app over a document and what was said about it.</summary>
    public LogbookApp(string text, FormatRun[] runs, IEnumerable<Remark> remarks)
    {
        (_text, _runs) = (text, runs);
        Document = new LogDocument(remarks);
        _tools = new Popup(_open)
        {
            DefaultSide = Side.Top,
            DefaultAlign = Alignment.Center,
            PointerDismissal = false,
            OnChange = (bool open, ref ChangeDetails details) =>
            {
                if (!open && details.Reason == ChangeReason.EscapeKey)
                {
                    _dismissed.Value = Editor.Selection;
                    Back();
                }
            },
        };
    }

    /// <summary>The look.</summary>
    public Signal<Theme> Treatment { get; } = Signal(Treatments.FairCopy);

    /// <summary>The headings and the comments.</summary>
    public LogDocument Document { get; }

    /// <summary>The text.</summary>
    public Node Editor { get; private set; }

    /// <summary>The view that scrolls the text and what is beside it.</summary>
    public Node Page { get; private set; }

    /// <summary>The heading one is under.</summary>
    public Chapter? Here => _here.Value;

    /// <summary>The comment on the words the caret is in.</summary>
    public Remark? Near => _near.Value;

    /// <summary>Build the window's content.</summary>
    public Node Build() => ProvideTheme(() => Treatment.Value, Desk);

    Node Desk()
    {
        var window = Div().SizeFull().FlexCol().Bg(static t => t.Background).Set(static t => t.Body, static (n, size) => n.TextSize(size));
        var outline = Memo(() => window.BoundsIn().Width >= OutlineFrom);
        var margin = Memo(() => window.BoundsIn().Width >= MarginFrom);
        Editor = RichTextArea(changed: text => Document.Changed(text, Editor))
            .Label("The log").Description("Alt+F10 goes to the tools for what is selected")
            .H(Length.Auto).FlexNone().Border(0).Bg(default(Rgba))
            .Bind(static () => Treatments.Tokens, static (n, t) => n.TextSize(t.Page).Leading(t.Leading).Px(t.Unit * 8).Py(t.Unit * 7))
            .FilterEdits(Document.Edit)
            .OnFocus(on => _inText.Value = on)
            .PassKeys(static (in KeyDownEvent k, int _, int _, int _) => ToTools(k))
            .OnKeyDown(k =>
            {
                if (ToTools(k) && _open.Peek())
                {
                    _firstTool.Focus();
                }

                return ToTools(k);
            });
        Editor.Formatting.SetText(_text, _runs);
        Document.Changed(_text, Editor);
        Effect(() => Document.Formatted(Editor));
        (Page, _paper) = (Div(), Div());
        _near = Memo(FindNear);
        _here = Memo(FindHere);
        _held = Memo(Grip);
        var sheet = Div().Relative().FlexRow().FlexNone().WFull().Bind(() => margin.Value ? Treatments.Tokens.Unit * 4 : 0, static (n, gap) => n.Gap(gap));
        Page.Flex1().MinW(0).FlexCol().ItemsCenter().OverflowYScroll().Role(Role.Region).Label("Page")
            .Bind(() => (Treatments.Tokens.Unit, margin.Value), static (n, t) => n.Px(t.Value ? t.Unit * 6 : 0).Pt(t.Value ? t.Unit * 6 : 0))
            .Bind(RoomBelow, static (n, room) => n.Pb(room))
            .Child(sheet.Bind(() => margin.Value, static (n, beside) => n.MaxW(beside ? 1000 : 720)).Children(
                _paper.Relative().FlexCol().Flex1().MinW(0).Bg(static t => t.Surface).Children(
                    Div().Absolute().Left(0).Top(0).For(Document.Chapters, MarkOf),
                    Div().Absolute().Left(0).Top(0).For(Document.Remarks, MarkOf),
                    Held(),
                    Editor,
                    _grip = Div().Absolute().AccessibilityHidden().Bind(() => _held.Value.Box, static (n, box) => Put(n, box))),
                Div().FlexNone().Show(() => margin.Value, Margin)));
        _tools.AddTrigger(_grip);
        Effect(() =>
        {
            var (anchor, caret) = Editor.Selection;
            bool shows = anchor != caret && (_inText.Value || _inTools.Value) && _dismissed.Value != (anchor, caret);
            using (UntrackScope())
            {
                Offer(shows);
            }
        });
        return window.Children(
            Header(outline, margin),
            Div().FlexRow().Flex1().MinH(0).Children(
                Div().FlexNone().FlexCol().MinH(0).Show(() => outline.Value, () => Outline(null).H(Length.Full).W(static () => 232 * MathF.Min(Preferences.TextScale, 1.3f)).OverflowYScroll()),
                Page),
            Footer(),
            Tools());
    }

    /// <summary>An unseen box at a heading, to scroll to.</summary>
    Node MarkOf(Chapter chapter) => chapter.Mark = Band(() => Document.Edits >= 0 ? Editor.TextBounds(chapter.Start, 0, _paper) : default);

    /// <summary>
    /// What is behind the words a comment is about: their first line from where they start, their last up to where they
    /// end, all of the lines in between, and a bar at the edge of the page.
    /// </summary>
    Node MarkOf(Remark remark)
    {
        var lines = Memo(() => Document.Edits >= 0 && remark.Length > 0 ? Spread(remark.Start, remark.Length) : default);
        static Node Tint(Func<Bounds> box) => Band(box).Bg(static t => t.Get<LogTokens>().Mark).Rounded(2);
        remark.Mark = Tint(() => lines.Value.First);
        return Div().Children(
            remark.Mark, Tint(() => lines.Value.Between), Tint(() => lines.Value.Last),
            Div().Absolute().Bg(static t => t.Get<LogTokens>().MarkBar).Bind(() => (lines.Value.First, lines.Value.Last, Treatments.Tokens.Unit), static (n, at) =>
                Put(n, new Bounds(at.Unit * 3, at.First.Y, at.First.Height > 0 ? 3 : 0, Math.Max(at.First.Bottom, at.Last.Bottom) - at.First.Y))));
    }

    /// <summary>What is selected, while the tools have focus: a text area shows it only while it has focus itself.</summary>
    Node Held()
    {
        var lines = Memo(() => _open.Value && !_inText.Value && Selected() is var (from, to) && from < to ? Spread(from, to - from) : default);
        static Node Tint(Func<Bounds> box) => Band(box).Bg(static t => t.Selection);
        return Div().Absolute().Left(0).Top(0).Children(Tint(() => lines.Value.First), Tint(() => lines.Value.Between), Tint(() => lines.Value.Last));
    }

    (Bounds First, Bounds Between, Bounds Last) Spread(int start, int length)
    {
        var all = Editor.TextBounds(start, length, _paper);
        var (first, last) = (Editor.TextBounds(start, 1, _paper), Editor.TextBounds(start + length - 1, 1, _paper));
        if (last.Y < first.Bottom)
        {
            return (all, default, default);
        }

        bool mirrored = Editor.TextBounds(start, 0, _paper).X > first.X + (first.Width / 2);
        return (
            mirrored ? new Bounds(all.X, first.Y, first.Right - all.X, first.Height) : new Bounds(first.X, first.Y, all.Right - first.X, first.Height),
            new Bounds(all.X, first.Bottom, all.Width, last.Y - first.Bottom),
            mirrored ? new Bounds(last.X, last.Y, all.Right - last.X, last.Height) : new Bounds(all.X, last.Y, last.Right - all.X, last.Height));
    }

    static bool ToTools(in KeyDownEvent k) => k.Key == Key.F10 && k.Modifiers.Has(Modifiers.Alt);

    static Node Band(Func<Bounds> box) => Div().Absolute().Bind(box, static (n, box) => Put(n, box));

    static void Put(Node node, Bounds box) => node.Left(box.X).Top(box.Y).W(box.Width).H(box.Height);

    Node Header(Memo<bool> outline, Memo<bool> margin) =>
        Div().FlexRow().FlexWrap().ItemsCenter().FlexNone().BorderB(1).Bg(static t => t.Surface).BorderColor(static t => t.Border)
            .Set(static t => t.Unit, static (n, unit) => n.Px(unit * 4).Py(unit * 2).Gap(unit * 2))
            .Children(
                Text("Logbook").SemiBold().Heading().NoWrap().FlexGrow(1).Set(static t => t.Body, static (n, size) => n.TextSize(size + 2)),
                Div().Show(() => !outline.Value, () => InPopup("Contents", () => Text("Contents"), close => Outline(close))),
                Div().Show(() => !margin.Value, () => InPopup("Comments", () => Text(t => t.Append("Comments, ").Append(Document.Remarks.Value.Count)).TabularNums(), Comments)),
                Div().ButtonLook().Role(Role.Button).Focusable().Label(() => Treatment.Value.IsDark ? "Look: Night watch" : "Look: Fair copy")
                    .OnClick(_ => Treatment.Value = Treatment.Peek() == Treatments.FairCopy ? Treatments.NightWatch : Treatments.FairCopy)
                    .Child(Text(() => Treatment.Value.Name).NoWrap()));

    Node Footer() => Div().FlexRow().FlexWrap().FlexNone().JustifyBetween().BorderT(1).Bg(static t => t.Surface).BorderColor(static t => t.Border)
        .Set(static t => t.Unit, static (n, unit) => n.Px(unit * 4).Py(unit).GapX(unit * 4))
        .Children(
            Text(() => Here?.Title.Value ?? "").Soft().LineClamp(1).MinW(0),
            Text(t => t.Append(Document.Words, "N0").Append(" words, ").Append(Document.Remarks.Value.Count).Append(Document.Remarks.Value.Count == 1 ? " comment" : " comments")).Soft().TabularNums().NoWrap());

    static Node InPopup(string name, Func<Node> says, Func<Action, Node> content)
    {
        var popup = new Popover();
        return Div().Children(
            popup.Trigger(Div().ButtonLook()).Child(says().NoWrap()),
            popup.Portal(() => popup.Positioner(Div(), new PositionerOptions { Align = Alignment.End, SideOffset = 4, CollisionPadding = Edges.All(8) }).Child(
                popup.Popup(Div().Floating().FlexCol().Label(name).W(300).MaxH(440).OverflowYScroll()).Child(content(popup.Hide)))));
    }

    /// <summary>The headings. Pressing one goes there; the one above what shows is marked.</summary>
    Node Outline(Action? close) => Div().FlexCol().Role(Role.Navigation).Label("Contents").Set(static t => t.Unit, static (n, unit) => n.P(unit * 3).Gap(unit / 2))
        .For(Document.Chapters, chapter => Div().Role(Role.Link).Focusable().KeepsFocus().FlexNone().FlexCol().JustifyCenter().Cursor(CursorStyle.Pointer)
            .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Treatments.Tokens.Edge, Themes.Current.RadiusSm), static (n, t) => n.MinH(t.Control).Px(t.Unit * 2).Py(t.Unit).BorderS(t.Edge).Rounded(t.RadiusSm))
            .BorderColor(default(Rgba)).TextColor(static t => t.TextMuted)
            .Hover(static s => s.Bg(static t => t.Selection).TextColor(static t => t.Text))
            .Current(() => Here == chapter).State(NodeStates.Selected, () => Here == chapter)
            .When(NodeStates.Selected, static s => s.BorderColor(static t => t.Accent).TextColor(static t => t.Text))
            .OnClick(_ =>
            {
                Go(chapter);
                close?.Invoke();
            })
            .Child(Text(() => chapter.Title.Value).LineClamp(2)));

    /// <summary>The comments level with their words, none over another.</summary>
    Node Margin()
    {
        OnCleanup(() => _marginEnd.Value = 0);
        Effect(() =>
        {
            _ = Document.Edits;
            float end = 0, gap = Treatments.Tokens.Unit * 2;
            var all = Document.Remarks.Value;
            for (int i = 0; i < all.Count; i++)
            {
                var remark = all[i];
                float top = Math.Max(end, Editor.TextBounds(remark.Start, remark.Length, _paper).Y);
                remark.Top.Value = top;
                end = top + (remark.Card.Value is { IsAlive: true } card ? card.BoundsIn(_paper).Height : 0) + gap;
            }

            _marginEnd.Value = end;
        });
        return Div().Relative().FlexNone().W(252).Role(Role.Region).Label("Comments").Bind(() => _marginEnd.Value, static (n, end) => n.MinH(end))
            .For(Document.Remarks, remark =>
            {
                var card = Card(remark, () => Go(remark), Back).Absolute().Start(0).End(0).Bind(() => remark.Top.Value, static (n, top) => n.Top(top));
                remark.Card.Value = card;
                OnCleanup(() => remark.Card.Value = default);
                return card;
            });
    }

    Node Comments(Action close)
    {
        Node list = default;
        return list = Div().FlexCol().Role(Role.Group).Label("All comments").Focusable().TabStop(false).Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
            Text("No comments").Soft().Hidden(() => Document.Remarks.Value.Count > 0),
            Div().FlexCol().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).For(Document.Remarks, remark => Card(remark, () =>
            {
                close();
                Go(remark);
            }, () => list.Focus())));
    }

    Node Card(Remark remark, Action go, Action gone)
    {
        bool Lost() => Document.Edits >= 0 && remark.Length == 0;
        return Div().FlexCol().FlexNone().Role(Role.Group).Label($"{remark.By}’s comment").Border(1).Bg(static t => t.SurfaceRaised)
            .Bind(() => Near == remark ? Themes.Current.Accent : Themes.Current.Border, static (n, edge) => n.BorderColor(edge))
            .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) => n.P(t.Unit * 2).Gap(t.Unit).Rounded(t.RadiusMd))
            .Children(
                Text(remark.By).SemiBold(),
                Text(remark.Words),
                Div().FlexRow().ItemsCenter().JustifyBetween().Set(static t => t.Unit, static (n, unit) => n.Gap(unit)).Children(
                    Div().Quiet().Flex1().MinW(0).JustifyStart().Role(Role.Button).Focusable().Disabled(Lost).Label(() => Lost() ? "Its words are gone" : "Go to its words").Description(remark.Quote).OnClick(_ => go())
                        .Child(Text(() => Lost() ? "Its words are gone" : remark.Quote).Soft().LineClamp(1).MinW(0)),
                    Div().Quiet().Role(Role.Button).Focusable().Label($"Resolve {remark.By}’s comment").Child(Text("Resolve").NoWrap())
                        .OnClick(_ =>
                        {
                            Document.Resolve(remark);
                            gone();
                            Editor.Announce("Comment resolved");
                        })));
    }

    /// <summary>What is over the selection: buttons, or the comment being written.</summary>
    Node Tools() => _tools.Portal(() => _tools.Positioner(Div(), new PositionerOptions { SideOffset = ToolsAway, CollisionPadding = Edges.All(8) }).Child(
        _tools.Surface(Div().Floating().FlexRow().KeepsFocus().Label("What is selected"), Role.Group).Hidden(() => !_held.Value.Shows && !_inTools.Value)
            .When(NodeStates.Starting | NodeStates.Ending, static s => s.Opacity(0)).Transition(StyleProps.Opacity, 90)
            .Show(() => _writing.Value, CommentForm, Buttons)));

    Node Buttons()
    {
        Node Tool(string name, Node sign, Func<bool>? on, Action press)
        {
            var button = _bar.Button(Div().Quiet()).Label(name).OnFocus(has => _inTools.Value = has).OnClick(_ => press()).Child(sign.AccessibilityHidden());
            return on is null ? button : button.Checked(() => on());
        }

        Node Flag(string name, FormatFlags flag, Node sign) => Tool(name, sign, () => Editor.Formatting.Has(flag), () => Editor.Formatting.Toggle(flag));
        return _bar.Root(Div().FlexRow().FlexWrap().Label("Format what is selected")).Children(
            _firstTool = Flag("Bold", FormatFlags.Bold, Text("B").Bold()),
            Flag("Italic", FormatFlags.Italic, Text("I").Italic()),
            Flag("Underline", FormatFlags.Underline, Text("U").Underline()),
            Flag("Strikethrough", FormatFlags.Strikethrough, Text("S").Strikethrough()),
            Tool("Heading", Text("Heading").NoWrap(), IsHeading, ToggleHeading),
            Tool("Comment", Text("Comment").NoWrap(), null, () => (_words.Value, _writing.Value) = ("", true)));
    }

    Node CommentForm()
    {
        var field = TextField(_words, "Say something about it").Label("Comment").W(220).OnFocus(has => _inTools.Value = has)
            .Bind(static () => (Treatments.Tokens.Control, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).Rounded(t.RadiusMd))
            .OnKeyDown(k =>
            {
                if (k.Key == Key.Enter)
                {
                    Comment();
                }
                else if (k.Key == Key.Escape)
                {
                    Back();
                }

                return k.Key is Key.Enter or Key.Escape;
            });
        field.Focus();
        return Div().FlexRow().FlexWrap().ItemsCenter().Set(static t => t.Unit, static (n, unit) => n.Gap(unit)).Children(
            field,
            Div().ButtonLook().Role(Role.Button).Focusable().OnFocus(has => _inTools.Value = has).Disabled(() => _words.Value.Trim().Length == 0).OnClick(_ => Comment()).Child(Text("Add")));
    }

    void Offer(bool shows)
    {
        if (shows && !_open.Peek())
        {
            _tools.Show(_grip);
        }
        else if (!shows && _open.Peek())
        {
            _tools.Hide();
        }

        if (!shows)
        {
            _writing.Value = false;
        }
    }

    /// <summary>Back to the text, with what was selected still selected.</summary>
    void Back()
    {
        Editor.Focus();
        _writing.Value = false;
    }

    /// <summary>Keep what was written as a comment on what is selected.</summary>
    void Comment()
    {
        var (from, to) = Selected();
        string words = _words.Peek().Trim();
        if (words.Length == 0 || from == to)
        {
            return;
        }

        Document.Add("You", words, Editor.Text[from..to], from);
        Back();
        Editor.Announce("Comment added");
    }

    (int From, int To) Selected() => Editor.Selection is var (anchor, caret) && anchor < caret ? (anchor, caret) : (Editor.Selection.Caret, Editor.Selection.Anchor);

    bool IsHeading() => Editor.Formatting.At(Selected().From).Size >= LogDocument.HeadingSize;

    /// <summary>Make whole lines of what is selected headings, or plain again.</summary>
    void ToggleHeading()
    {
        var (anchor, caret) = Editor.Selection;
        var (from, to) = Selected();
        string text = Editor.Text;
        int start = from == 0 ? 0 : text.LastIndexOf('\n', from - 1) + 1, end = text.IndexOf('\n', to - 1);
        float size = IsHeading() ? 0 : LogDocument.HeadingSize;
        Editor.Select(start, end < 0 ? text.Length : end);
        Editor.Formatting.SetSize(size);
        Editor.Select(anchor, caret);
    }

    /// <summary>Put a heading at the top of the view, and the caret at it.</summary>
    public void Go(Chapter chapter)
    {
        Editor.Select(chapter.Start, chapter.Start);
        chapter.Mark.ScrollIntoView(ScrollAlign.Start, animate: true);
    }

    /// <summary>Show the words a comment is about, selected.</summary>
    public void Go(Remark remark)
    {
        Editor.Select(remark.Start, remark.Start + remark.Length);
        Editor.Focus();
        remark.Mark.ScrollIntoView(ScrollAlign.Center, animate: true);
    }

    Remark? FindNear()
    {
        _ = Document.Edits;
        int caret = Editor.Selection.Caret;
        var all = Document.Remarks.Value;
        for (int i = 0; i < all.Count; i++)
        {
            var remark = all[i];
            if (remark.Length > 0 && caret >= remark.Start && caret <= remark.Start + remark.Length)
            {
                return remark;
            }
        }

        return null;
    }

    Chapter? FindHere()
    {
        _ = Document.Edits;
        float top = Page.ScrollState().Offset.Y - _paper.BoundsIn(Page).Y + (Treatments.Tokens.Unit * 8);
        var all = Document.Chapters.Value;
        int here = 0;
        while (here + 1 < all.Count && Editor.TextBounds(all[here + 1].Start, 0, _paper).Y <= top)
        {
            here++;
        }

        return here < all.Count ? all[here] : null;
    }

    /// <summary>What is left free under the text, so the last heading can be at the top of the view too.</summary>
    float RoomBelow()
    {
        _ = Document.Edits;
        var view = Page.ScrollState().View;
        return Document.Chapters.Value is [.., var last] ? Math.Max(0, view.Height - (Editor.BoundsIn(_paper).Height - Editor.TextBounds(last.Start, 0, _paper).Y)) : 0;
    }

    /// <summary>
    /// The part of what is selected that shows, for the tools to be beside, and whether any does. Where more of it is
    /// above, the part leaves them room at the top of the view.
    /// </summary>
    (Bounds Box, bool Shows) Grip()
    {
        var (from, to) = Selected();
        var box = Editor.TextBounds(from, to - from, _paper);
        var scroll = Page.ScrollState();
        float top = scroll.Offset.Y - _paper.BoundsIn(Page).Y, bottom = top + scroll.View.Height;
        if (box.Bottom <= top || box.Y >= bottom)
        {
            return (box, false);
        }

        float under = top + Treatments.Tokens.Control + (Treatments.Tokens.Unit * 2) + (ToolsAway * 2);
        float start = Math.Max(box.Y, box.Bottom > under && box.Y < top ? under : top);
        return (box with { Y = start, Height = Math.Min(box.Bottom, bottom) - start }, true);
    }
}
