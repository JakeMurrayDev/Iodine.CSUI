using System.Collections.Immutable;

using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Components;

sealed record Day(string Name, int Sold);

static class Primitives_
{
    static void Save() { }

    static Node UseToggle()
    {
        #region toggle
        var bold = new Toggle();
        var button = bold.Root(Div().P(6).Rounded(4).Label("Bold").Child(Text("B"))
            .When(NodeStates.Checked, s => s.Bg(t => t.Accent).TextColor(t => t.TextOnAccent)));
        // bold.Pressed reads as a signal: Text(() => bold.Pressed ? "Bold on" : "Bold off")
        #endregion
        return button;
    }

    static Node UseOwnSignal()
    {
        #region toggle-signal
        var isBold = Signal(false);                         // yours: read and set it anywhere
        var bold = new Toggle(isBold)
        {
            Disabled = () => !editing.Value,
            OnChange = (pressed, ref details) =>
            {
                if (pressed && details.Pointer == PointerKind.Touch)
                {
                    Haptics();
                }
            },
        };
        #endregion
        return bold.Root(Div());
    }

    static readonly Signal<bool> editing = Signal(true);
    static void Haptics() { }

    #region toggle-group
    enum Align { Left, Center, Right }

    static Node AlignButtons()
    {
        var align = new ToggleGroup<Align>(Align.Left)
        {
            // Keep one pressed.
            OnChange = (value, ref details) => { if (value.IsEmpty) { details.Cancel(); } },
        };
        Node Item(Align value, string label) => align.Toggle(value).Root(
            Div().P(6).Rounded(4).Label(label).Child(Text(label[..1]))
                .When(NodeStates.Checked, s => s.Bg(t => t.Accent).TextColor(t => t.TextOnAccent)));

        return align.Root(Div().FlexRow().Gap(2).Children(
            Item(Align.Left, "Left"), Item(Align.Center, "Center"), Item(Align.Right, "Right")));
    }
    #endregion

    static Node UseButton(Signal<bool> saving) =>
    #region button
        new Button { Disabled = () => saving.Value, FocusableWhenDisabled = true }
            .Root(Div().P(8).Rounded(6).Child(Text("Save")).OnClick(_ => Save())
                .Disabled(() => saving.Value, s => s.TextColor(t => t.TextDisabled)))
    #endregion
        ;

    static Node UseComposite(string[] tools)
    {
        #region composite
        var group = new Composite { Orientation = Orientation.Horizontal, HomeAndEnd = true };
        return group.Root(Div().FlexRow().Gap(4).Role(Role.Toolbar).Children(
            tools.Select(name => group.Item(
                Div().P(6).Label(name).Child(Text(name)).OnClick(_ => { }))).ToArray()));
        #endregion
    }

    static Node UseDirection(Func<Node> editor) =>
    #region direction
        Provide(ReadingDirection, TextDirection.RightToLeft, editor)
    #endregion
        ;

    static Node UsePresence(Signal<bool> open)
    {
        #region presence
        var presence = new Presence(() => open.Value);
        return Div().Show(() => presence.Mounted, () => presence.Part(
            Div().P(12).Rounded(8).Bg(t => t.SurfaceRaised).Child(Text("Saved"))
                .Opacity(() => presence.Status is TransitionStatus.None ? 1 : 0)
                .Transition(StyleProps.Opacity, 150)));
        #endregion
    }

    static Node UseSwitch()
    {
        #region switch
        var wifi = new Switch(true) { OnChange = (on, ref details) => Save() };
        return Div().FlexRow().Gap(8).ItemsCenter().Children(
            wifi.Root(Div().W(36).H(20).P(2).Rounded(10).Bg(t => t.Border)
                .When(NodeStates.Checked, s => s.Bg(t => t.Accent).JustifyEnd())
                .Child(wifi.Thumb(Div().W(16).H(16).Rounded(8).Bg(Rgba.White)))),
            wifi.Label(Text("Wi-Fi")));                      // pressing the label flips it
        #endregion
    }

    static Node UseCheckboxGroup()
    {
        #region checkbox-group
        var apples = new CheckboxGroup<string>("gala") { AllValues = ["fuji", "gala", "honeycrisp"] };
        static Node Box(Checkbox box, string label) => Div().FlexRow().Gap(6).Children(
            box.Indicator(box.Root(Div().W(16).H(16).Rounded(3).Border(1).BorderColor(t => t.Border)),
                () => Div().SizeFull().Rounded(3).Bg(t => t.Accent)
                    .When(NodeStates.Indeterminate, s => s.H(2))),  // a dash while mixed
            box.Label(Text(label)));

        return apples.Root(Div().Gap(4).Children(
            Box(apples.Parent(), "All apples"),
            Box(apples.Checkbox("fuji"), "Fuji"),
            Box(apples.Checkbox("gala"), "Gala"),
            Box(apples.Checkbox("honeycrisp"), "Honeycrisp")));
        // apples.Value.Value is ["gala"], then the values in the order they were checked
        #endregion
    }

    static Node UseRadioGroup()
    {
        #region radio-group
        var plan = new RadioGroup<string>("monthly");
        Node Choice(string value, string label)
        {
            var radio = plan.Radio(value);
            return Div().FlexRow().Gap(6).Children(
                radio.Indicator(radio.Root(Div().W(16).H(16).Rounded(8).Border(1).ItemsCenter()
                    .JustifyCenter().BorderColor(t => t.Border)),
                    () => Div().W(8).H(8).Rounded(4).Bg(t => t.Accent)),
                radio.Label(Text(label)));
        }
        return plan.Root(Div().Gap(4).Children(
            Choice("monthly", "Monthly"), Choice("yearly", "Yearly")));
        #endregion
    }

    static Node UseProgress(Signal<double?> sent)
    {
        #region progress
        var upload = new Progress(() => sent.Value);         // null: it can't say how far
        return upload.Root(Div().W(240).Gap(4).Children(
            Div().FlexRow().JustifyBetween().Children(upload.Label(Text("Uploading")), upload.Value()),
            upload.Track(Div().H(4).Rounded(2).Bg(t => t.Border).Child(
                upload.Indicator(Div().HFull().Rounded(2).Bg(t => t.Accent)
                    .When(NodeStates.Indeterminate, s => s.W(60)))))));
        #endregion
    }

    static Node UseAvatar(Signal<string?> photo)
    {
        #region avatar
        var avatar = new Avatar();
        return avatar.Root(Div().W(32).H(32).Rounded(16).Bg(t => t.Border).ItemsCenter().JustifyCenter()
            .Child(avatar.Image(Div().SizeFull(), () => photo.Value, alt: static () => "Ada Lovelace"))
            .Child(avatar.Fallback(Div(), () => Text("AL"), delay: TimeSpan.FromMilliseconds(600))));
        #endregion
    }

    static Node UseCollapsible()
    {
        #region collapsible
        var details = new Collapsible();
        return details.Root(Div().Gap(4).Children(
            details.Trigger(Div().FlexRow().Gap(6).Children(Text("Advanced"), Text("▸"))
                .When(NodeStates.Open, s => s.Bg(t => t.Border))),
            details.Panel(Div(), () => Div().OverflowHidden().Gap(4).Children(
                    Text("Proxy"), Text("Cache size"), Text("Logging"))
                .When(NodeStates.Starting, s => s.H(0))     // slides from 0…
                .When(NodeStates.Ending, s => s.H(0))       // …and back to it
                .Transition(StyleProps.Height, 200))));
        #endregion
    }

    static Node UseAccordion()
    {
        #region accordion
        var faq = new Accordion<string>("shipping");
        Node Section(string value, string question, string answer)
        {
            var item = faq.Item(value);
            return item.Root(Div().Children(
                item.Header(Div().Child(item.Trigger(Div().P(8).Child(Text(question))))),
                item.Panel(Div(), () => Div().OverflowHidden().P(8).Child(Text(answer))
                    .When(NodeStates.Starting, s => s.H(0)).When(NodeStates.Ending, s => s.H(0))
                    .Transition(StyleProps.Height, 200))));
        }
        return faq.Root(Div().Children(
            Section("shipping", "When will it ship?", "Within two days."),
            Section("returns", "Can I return it?", "Within 30 days.")));
        // faq.Value.Value is ["shipping"]; opening "returns" closes it
        #endregion
    }

    static Node UseTabs(Rgba accent)
    {
        #region tabs
        var tabs = new Tabs<string>("overview");
        Node Tab(string value, string label) => tabs.Tab(Div().P(8).Child(Text(label))
            .When(NodeStates.Selected, s => s.TextColor(accent)), value);
        var root = tabs.Root(Div().Children(
            tabs.List(Div().FlexRow().Children(
                Tab("overview", "Overview"),
                Tab("activity", "Activity"),
                tabs.Indicator(Div().Bottom(0).H(2).Bg(accent)       // under the selected tab
                    .Transition(StyleProps.Transform | StyleProps.Width, 150))))));
        tabs.Panel(root, "overview", () => Text("Totals for the month"));
        tabs.Panel(root, "activity", () => Text("Recent changes"));
        return root;
        #endregion
    }

    static Node UseToolbar(Signal<string> zoom)
    {
        #region toolbar
        var bar = new Toolbar();
        var format = new ToggleGroup<string> { Toolbar = bar, Multiple = true };  // its toggles join
        return bar.Root(Div().FlexRow().Gap(4).Children(
            format.Root(Div().FlexRow().Children(
                format.Toggle("bold").Root(Div().P(6).Label("Bold").Child(Text("B"))),
                format.Toggle("italic").Root(Div().P(6).Label("Italic").Child(Text("I"))))),
            bar.Separator(Div().W(1).Bg(t => t.Border)),
            bar.Button(Div().P(6).Child(Text("Share")).OnClick(_ => Save())),
            bar.Input(TextField(zoom).W(60).Label("Zoom"))));      // arrows leave it at either end
        #endregion
    }

    static Node UseInput(Signal<string> name)
    {
        #region input
        var input = new Input(name)                    // typing sets name; setting name rewrites the field
        {
            OnChange = (text, ref details) =>
            {
                if (text.Length > 40)
                {
                    details.Cancel();    // refused: the edit never happens
                }
            },
        };
        return input.Root(TextField().W(200).Label("Name"));
        #endregion
    }

    static Node UseNumberField(Signal<double?> quantity)
    {
        #region number-field
        var qty = new NumberField(quantity)
        {
            Min = 1,
            Max = 99,
            OnCommit = (value, in details) => Save(),   // left, stepped, or a hold let go
        };
        return qty.Root(Div().FlexRow().Children(
            qty.Decrement(Div().W(24).Child(Text("−"))),     // held, it repeats
            qty.Input(TextField().W(48).Label("Quantity")),
            qty.Increment(Div().W(24).Child(Text("+")))));
        #endregion
    }

    static Node UsePrice()
    {
        #region number-format
        var price = new NumberField(1250)
        {
            Format = new NumberFormat { Style = NumberStyle.Currency, Currency = "€" },
            Step = 50,
            AllowWheelScrub = true,
        };
        return price.Root(Div().FlexRow().Gap(8).Children(
            price.ScrubArea(Div().Child(Text("Price"))),     // drag across the label to step
            price.Input(TextField().W(100))));
        #endregion
    }

    static readonly NumberFormat s_dollars = new() { Style = NumberStyle.Currency, Currency = "$", MaximumFractionDigits = 2 };

    static Node UseDecimalField(Signal<decimal?> paid)
    {
        #region decimal-field
        // static readonly NumberFormat s_dollars = new() { Style = NumberStyle.Currency, Currency = "$", MaximumFractionDigits = 2 };
        var amount = new DecimalField(paid) { Min = 0, Step = 0.01m, LargeStep = 1, Format = s_dollars };
        var field = new FormField("amount")
        {
            Validate = () => amount.IsUnreadable ? "Enter a number, such as 42.50" : amount.Value is null ? "Enter an amount" : null,
        };
        return amount.Root(Div().FlexCol().Children(
            field.Label(Text("Amount")),
            field.Control(amount.Input(TextField().W(120)), () => amount.Value),
            field.ErrorText(Div())));
        #endregion
    }

    static Node UseSlider(Rgba accent)
    {
        #region slider
        var volume = new Slider(40) { Step = 5 };
        return volume.Root(Div().W(200).Child(
            volume.Control(Div().H(20).Child(                 // presses and drags land here
                volume.Track(Div().H(4).Bg(t => t.Border).Children(
                    volume.Indicator(Div().H(4).Bg(accent)),
                    volume.Thumb(Div().Top(-6).W(16).H(16).Rounded(8).Bg(accent).Label("Volume")
                        .When(NodeStates.Dragging, s => s.Bg(t => t.Accent)))))))));
        #endregion
    }

    static Node Folders() => Div();

    static Node Messages() => Div();

    static Node UseSplitter(Signal<float> width)
    {
        #region splitter
        var folders = new Splitter(width) { Min = 140, Max = 400, MinRest = 300 };
        return folders.Root(Div().SizeFull()).Children(
            folders.Pane(Folders()),
            folders.Handle(Div().W(1).Bg(t => t.Border).Label("Folders' width")
                .When(NodeStates.Dragging, s => s.Bg(t => t.Accent))),
            folders.Rest(Messages()));
        #endregion
    }

    static readonly string[] s_hours = [.. Enumerable.Range(0, 24).Select(static h => $"{h}:00")];

    static Node UseWheel()
    {
        #region wheel
        var hour = Signal(9);
        var wheel = new Wheel(hour, () => 24) { RowText = h => s_hours[h], RowHeight = 32, Loops = true };
        return wheel.Root(wheel.Rows(Div().Relative().H(160).W(120).OverflowHidden().Label("Hour"), 7, row =>
            Div().Absolute().Top(64).Left(0).Right(0).H(32).FlexRow().ItemsCenter().JustifyCenter()    // the middle
                .Transform(() => Transform.Translate(0, row.Place * 32))
                .Child(Text(() => row.Text))));
        #endregion
    }

    static Node UseCalendar(Signal<DateOnly?> day)
    {
        #region calendar
        var calendar = new Calendar(day) { Min = () => DateOnly.FromDateTime(DateTime.Today) };
        var names = calendar.Format;
        return calendar.Root(Div().FlexCol()).Children(
            Div().FlexRow().Children(
                calendar.Title(Text(calendar.WriteTitle)).FlexGrow(),
                calendar.Previous(Div().Child(Text("‹"))),
                calendar.Next(Div().Child(Text("›")))),
            calendar.WeekDays(Div().FlexRow(),
                name => Div().W(40).Child(Text(names.GetShortestDayName(name)))),
            calendar.Days(Div().FlexCol(), d => Div().Size(40)
                .State(NodeStates.Checked, () => d.IsChosen)
                .When(NodeStates.Checked, s => s.Bg(t => t.Accent))
                .When(NodeStates.Disabled, s => s.TextColor(t => t.TextDisabled))
                .Child(Text(d.WriteNumber))));
        #endregion
    }

    static Node UseDatePicker(Signal<DateOnly?> day, Func<Calendar, Node> month)
    {
        #region date-picker
        var picker = new DatePicker(new Calendar(day));
        return Div().FlexRow().Children(
            picker.Trigger(Div().H(32).Px(12)).Label("Arrival").Child(
                picker.ValueText(Div(), "Pick a day")),
            picker.Portal(() => picker.Popover.Positioner(Div()).Child(
                picker.Popup(Div().P(8).Bg(t => t.Surface)).Child(month(picker.Calendar)))));
        #endregion
    }

    static Node UseRange(Rgba accent)
    {
        #region range
        var price = new Slider(20, 80)
        {
            MinStepsBetweenValues = 5,
            Collision = ThumbCollision.Push,               // or Swap, or None
            OnCommit = (values, in details) => Save(),     // values: a ReadOnlySpan<double>
        };
        Node Thumb(string label) =>
            price.Thumb(Div().Top(-6).W(16).H(16).Rounded(8).Bg(accent).Label(label));
        return price.Root(Div().W(200).Child(
            price.Control(Div().H(20).Child(
                price.Track(Div().H(4).Bg(t => t.Border).Children(
                    price.Indicator(Div().H(4).Bg(accent)),           // between the thumbs
                    Thumb("Minimum price"), Thumb("Maximum price")))))));
        #endregion
    }

    static void Verify(string code) { }

    static Node UseOtp()
    {
        #region otp
        var code = new OtpField(6)
        {
            OnComplete = (value, in details) => Verify(value),   // the last slot filled, or a code pasted
        };
        Node Slot() => code.Input(TextField().W(36).H(44).TextCenter().Rounded(6).Border(1)
            .BorderColor(t => t.Border).When(NodeStates.Focused, s => s.BorderColor(t => t.Accent)));
        return code.Root(Div().FlexRow().ItemsCenter().Gap(8).Children(
            Slot(), Slot(), Slot(),
            Separator.Root(Div().W(8).H(2).Bg(t => t.Border)),
            Slot(), Slot(), Slot()));
        #endregion
    }

    static Node UseScrollArea(Node[] rows)
    {
        #region scroll-area
        var area = new ScrollArea();
        return area.Root(Div().W(320).H(220).Children(
            area.Viewport(Div().SizeFull().OverflowYScroll().Child(area.Content(Div().Children(rows)))),
            Div().Absolute().Top(0).Left(0).Right(0).H(8).Bg(t => t.Border)       // a shade at the top
                .Opacity(() => area.IsAwayFrom(ScrollEdge.YStart) ? 1 : 0),       // while rows go under it
            area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10).P(2)
                .Opacity(() => area.IsScrolling || area.IsHovering ? 1 : 0))      // shown while in use
                .Child(area.Thumb(Div().W(6).Rounded(3).Bg(t => t.Border)
                    .When(NodeStates.Dragging, s => s.Bg(t => t.Accent))))));
        #endregion
    }

    static void OpenProfile() { }

    #region tooltip-text
    static readonly TooltipStyle s_tip = new(tip => Div().Px(8).Py(4).Rounded(4).Bg(t => t.Text).TextColor(t => t.Background)
        .Transition(StyleProps.Opacity, 120).Opacity(() => tip.Status is TransitionStatus.None ? 1 : 0)
        .Child(Text(() => tip.Text)));

    static Node Chart(IReadOnlyList<Day> days) => Div().H(120).FlexRow().ItemsEnd().Gap(2).For(() => days, day =>
        Div().Flex1().H(day.Sold).Bg(t => t.Accent).Tooltip(s_tip, () => $"{day.Name}: {day.Sold} sold"));
    #endregion

    static Node UseTooltip(TooltipGroup toolbarTips)
    {
        #region tooltip
        var tip = new Tooltip { Group = toolbarTips };     // after one shows, the next opens at once
        return Div().Children(
            tip.Trigger(Div().P(6).Rounded(4).Label("Save").Child(Text("S"))),
            tip.Portal(() => tip.Positioner(Div(), new() { Side = Side.Top, SideOffset = 6 }).Child(
                tip.Popup(Div().Px(8).Py(4).Rounded(4).Bg(t => t.Text).TextColor(t => t.Background)
                    .Transition(StyleProps.Opacity, 120)
                    .Opacity(() => tip.Status is TransitionStatus.None ? 1 : 0)   // fades in and out
                    .Child(Text("Save (Cmd+S)"))))));
        #endregion
    }

    static Node UsePopover()
    {
        #region popover
        var share = new Popover();
        return Div().Children(
            share.Trigger(Div().P(6).Rounded(4).Child(Text("Share"))),
            share.Portal(() => share.Positioner(Div(), new() { SideOffset = 8 }).Child(
                share.Popup(Div().W(260).P(12).FlexCol().Gap(8).Rounded(8).Border(1)
                    .BorderColor(t => t.Border).Bg(t => t.Surface).Children(
                        share.Title(Text("Share this page")),
                        share.Description(Text("Anyone with the link can view it.")),
                        Div().P(6).Rounded(4).Label("Copy link").OnClick(_ => Save()),
                        share.Close(Div().P(6).Rounded(4).Child(Text("Done"))))))));
        #endregion
    }

    static Node EditOnDoubleClick(Popover edit, Node cell)
    {
        #region popover-show
        return cell.OnClick(e =>
        {
            if (e.ClickCount == 2)
            {
                edit.Show(cell);
            }
        });
        #endregion
    }

    static Node UsePreviewCard()
    {
        #region preview-card
        var card = new PreviewCard();
        return Div().Children(
            card.Trigger(Div().Role(Role.Link).Label("@ada").Child(Text("@ada"))
                .OnClick(_ => OpenProfile())),
            card.Portal(() => card.Positioner(Div(), new() { SideOffset = 8 }).Child(
                card.Popup(Div().W(280).P(12).Rounded(8).Border(1)
                    .BorderColor(t => t.Border).Bg(t => t.Surface)
                    .Child(Text("Ada Lovelace · wrote the first program"))))));
        #endregion
    }

    static void DeleteFile() { }

    static Node UseDialog(Signal<string> name)
    {
        #region dialog
        var edit = new Dialog();
        return Div().Children(
            edit.Trigger(Div().P(6).Rounded(4).Child(Text("Edit profile"))),
            edit.Portal(() => Div().Children(
                edit.Backdrop(Div().Bg(t => t.Overlay)),
                edit.Viewport(Div().ItemsCenter().JustifyCenter().Child(
                    edit.Popup(Div().W(360).P(16).FlexCol().Gap(8).Rounded(8).Bg(t => t.Surface)
                        .Children(
                            edit.Title(Text("Edit profile")),
                            edit.Description(Text("Changes are saved when you press Save.")),
                            TextField(name).Label("Name"),
                            edit.Close(Div().P(6).Rounded(4).Child(Text("Save"))))))))));
        #endregion
    }

    static Node UseAlertDialog()
    {
        #region alert-dialog
        var confirm = new AlertDialog();
        return Div().Children(
            confirm.Trigger(Div().P(6).Rounded(4).Child(Text("Delete"))),
            confirm.Portal(() => Div().Children(
                confirm.Backdrop(Div().Bg(t => t.Overlay)),
                confirm.Viewport(Div().ItemsCenter().JustifyCenter().Child(
                    confirm.Popup(Div().W(320).P(16).FlexCol().Gap(8).Rounded(8).Bg(t => t.Surface)
                        .Children(
                            confirm.Title(Text("Delete this file?")),
                            confirm.Description(Text("You can't undo this.")),
                            confirm.Close(Div().P(6).Child(Text("Cancel"))),
                            confirm.Close(Div().P(6).OnClick(_ => DeleteFile())
                                .Child(Text("Delete"))))))))));
        #endregion
    }

    static Node UseDrawer()
    {
        #region drawer
        var filters = new Drawer();                    // swiped down to close
        return Div().Children(
            filters.Trigger(Div().P(6).Rounded(4).Child(Text("Filters"))),
            filters.Portal(() => Div().Children(
                filters.Backdrop(Div().Bg(t => t.Overlay).Opacity(() => filters.Progress)),
                filters.Popup(Div().Fixed().Left(0).Right(0).Bottom(0).P(16).Bg(t => t.Surface)
                    .Transition(StyleProps.Transform, 300, Easing.EaseOut)
                    .Children(
                        filters.Title(Text("Filters")),
                        filters.Content(Div().FlexCol().Gap(8).Child(Text("Size, colour, price"))),
                        filters.Close(Div().P(6).Rounded(4).Child(Text("Done"))))))));
        #endregion
    }

    static Drawer SnapDrawer()
    {
        #region drawer-snap
        var details = new Drawer
        {
            SnapPoints = [0.4f, 1f],                   // 40% of the window's height, then all of it
            OnSnapPointChange = (point, ref change) => Log($"now at {point}"),
        };
        #endregion
        return details;
    }

    static void Log(string text) { }

    static Node UseDrawerProvider(Func<Node> app)
    {
        #region drawer-provider
        var drawers = new DrawerProvider();
        return drawers.Root(() => Div().SizeFull().Children(
            drawers.IndentBackground(Div().Fixed().Left(0).Top(0).Right(0).Bottom(0)
                .Bg(Rgba.Hex(0x000000))),
            drawers.Indent(Div().SizeFull().Bg(t => t.Background)
                .Transform(() => Transform.Scale(1 - 0.05f * drawers.Progress))
                .Child(app()))));
        #endregion
    }

    static Popover ModalPopover()
    {
        #region modal-popover
        var menu = new Popover { Modal = PopupModal.Modal };   // the rest of the window can't be pressed
        #endregion
        return menu;
    }

    static PositionerOptions Placing(Node pane)
    {
        #region placement
        return new PositionerOptions
        {
            Side = Side.InlineEnd,                     // right, or left in a right-to-left layout
            Align = Alignment.Start,
            SideOffset = 8,
            CollisionPadding = Edges.All(12),          // kept this far inside the window
            CollisionBoundary = pane,                  // or inside this node
            CollisionAvoidance = new(Align: AlignCollision.Shift),   // flip sides; slide along
        };
        #endregion
    }

    static void Cut() { }
    static void Copy() { }
    static void Paste() { }
    static void NewCard() { }
    static void OpenFile(string name) { }
    static void Edit(string action) { }

    // A menu's item: highlighted under the pointer or the arrow keys.
    static Node Row(string text) => Div().Px(8).Py(4).Rounded(4).Child(Text(text))
        .When(NodeStates.Highlighted, s => s.Bg(t => t.Accent).TextColor(t => t.TextOnAccent));

    static Node Surface(Node popup) => popup.W(200).P(4).FlexCol().Rounded(8).Border(1)
        .BorderColor(t => t.Border).Bg(t => t.Surface);

    // Items from data: keys, the text typing matches, which are disabled.
    static ListCollection<string, string> Names(params string[] names) => new(() => names, n => n, n => n);

    static Node UseMenu(Signal<bool> clipboardEmpty)
    {
        #region menu
        string[] names = ["Cut", "Copy", "Paste", "Word wrap"];
        var actions = new ListCollection<string, string>(() => names, a => a, a => a,
            disabled: a => a == "Paste" && clipboardEmpty.Value);   // the collection says what's disabled
        var wrap = Signal(false);
        var menu = new Menu<string>(actions)
        {
            OnAction = (key, _) => Edit(key),                     // the key chosen
        };
        return Div().Children(
            menu.Trigger(Div().P(6).Rounded(4).Child(Text("Edit"))),
            menu.Popover(() => Surface(Div()).Children(               // one positioned surface
                menu.Item(Row("Cut"), "Cut"),
                menu.Item(Row("Copy"), "Copy"),
                menu.Item(Row("Paste"), "Paste"),
                menu.Separator(Div().H(1).Bg(t => t.Border)),
                menu.CheckboxItem(Row("Word wrap"), "Word wrap", wrap)),   // stays open as it turns over
                new() { SideOffset = 4 }));
        #endregion
    }

    static Node UseSubmenu()
    {
        #region submenu
        var file = new Menu<string>(Names("New", "Open Recent")) { OnAction = (_, _) => NewCard() };
        var recent = new Menu<string>(Names("Notes.txt", "Plan.md"))
        {
            Parent = file,                                      // its trigger is an item of File
            OnAction = (name, _) => OpenFile(name),
        };
        return Div().Children(
            file.Trigger(Div().P(6).Rounded(4).Child(Text("File"))),
            file.Popover(() => Surface(Div()).Children(
                file.Item(Row("New"), "New"),
                recent.Trigger(file.Item(Row("Open Recent"), "Open Recent")),   // hover, Right, Enter
                recent.Popover(() => Surface(Div()).Children(
                    recent.Item(Row("Notes.txt"), "Notes.txt"),
                    recent.Item(Row("Plan.md"), "Plan.md"))))));
        #endregion
    }

    static Node UseRadioItems(MenuBase<string> menu, Signal<int> zoom)
    {
        #region radio-items
        var sizes = menu.RadioGroup(zoom);                          // one chosen, as zoom says
        Node Size(int percent) => sizes.Item(Div().FlexRow().Gap(6).Children(
            menu.Indicator(Div().W(12), () => sizes.IsChosen(percent), () => Text("•")),
            Text($"{percent}%")), $"{percent}%", percent);          // the item's key, and its value
        return menu.Group(sizes.Root(Div().FlexCol().Children(Size(100), Size(150), Size(200))));
        #endregion
    }

    static Node UseContextMenu()
    {
        #region context-menu
        var actions = new ContextMenu<string>(Names("New card", "Paste"))
        {
            OnAction = (key, _) => Edit(key),
        };
        return Div().Children(
            actions.Trigger(Div().W(400).H(300).Label("Board")),   // right-click, long press, Shift+F10
            actions.Popover(() => Surface(Div()).Children(
                actions.Item(Row("New card"), "New card"),
                actions.Item(Row("Paste"), "Paste"))));
        #endregion
    }

    static Node UseMenubar()
    {
        #region menubar
        var bar = new Menubar();
        var file = new Menu<string>(Names("New", "Open…")) { Bar = bar };
        var edit = new Menu<string>(Names("Undo", "Redo")) { Bar = bar };
        Node Entries(Menu<string> m, params string[] names) =>
            Surface(Div()).Children([.. names.Select(n => m.Item(Row(n), n))]);
        return bar.Root(Div().FlexRow().Gap(2).Children(
            file.Trigger(Div().Px(8).Py(4).Child(Text("File"))),
            file.Popover(() => Entries(file, "New", "Open…")),
            edit.Trigger(Div().Px(8).Py(4).Child(Text("Edit"))),
            edit.Popover(() => Entries(edit, "Undo", "Redo"))));
        #endregion
    }

    static void Go(string path) { }

    static Node UseNavigationMenu()
    {
        #region navigation-menu
        var nav = new NavigationMenu();
        Node Link(string text, string path, bool close = true) =>
            nav.Link(Div().Px(8).Py(4).Child(Text(text)), _ => Go(path), closeOnClick: close);
        var products = nav.Item(() => Div().P(8).FlexCol().Children(
            Link("Phones", "/phones"), Link("Laptops", "/laptops")));
        var docs = nav.Item(() => Div().P(8).W(320).FlexCol().Children(
            Link("Guides", "/guides"), Link("API", "/api"), Link("Changelog", "/changelog")));
        Node Trigger(NavigationMenuItem item, string text) =>
            item.Root(Div().Child(item.Trigger(Div().Px(8).Py(4).Child(Text(text)))));
        return nav.Root(Div().Children(
            nav.List(Div().FlexRow().Gap(2).Children(
                Trigger(products, "Products"),
                Trigger(docs, "Docs"),
                nav.Item().Root(Div().Child(Link("Blog", "/blog", close: false))))),
            nav.Portal(() => nav.Positioner(Div(), new() { SideOffset = 6 }).Child(
                nav.Popup(Div().Rounded(8).Border(1).BorderColor(t => t.Border).Bg(t => t.Surface)
                    .Transition(StyleProps.Width | StyleProps.Height, 200)   // between panels
                    .Child(nav.Viewport(Div())))))));
        #endregion
    }

    static Node UseNestedNavigationMenu(NavigationMenu nav)
    {
        #region nested-navigation-menu
        var sub = new NavigationMenu { Parent = nav, Orientation = Orientation.Vertical };
        Node Link(string text, string path) => sub.Link(Div().Px(8).Py(4).Child(Text(text)), _ => Go(path),
            closeOnClick: true);                                          // closes both menus
        var phones = sub.Item(() => Div().W(240).FlexCol().Children(
            Link("iPhone", "/iphone"), Link("Pixel", "/pixel")));
        var laptops = sub.Item(() => Div().W(240).FlexCol().Children(
            Link("MacBook", "/macbook"), Link("ThinkPad", "/thinkpad")));
        Node Trigger(NavigationMenuItem item, string text) =>
            item.Root(Div().Child(item.Trigger(Div().Px(8).Py(4).Child(Text(text)))));
        var products = nav.Item(() => sub.Root(Div().FlexRow().Gap(8).Children(
            sub.List(Div().FlexCol().Children(Trigger(phones, "Phones"), Trigger(laptops, "Laptops"))),
            sub.Viewport(Div()))));                                       // no portal: the panels show here
        #endregion
        return products.Root(Div());
    }

    static Node UseSelect()
    {
        #region select
        string[] names = ["Apple", "Banana", "Cherry"];
        var fruits = new ListCollection<string, string>(() => names, f => f, f => f);
        var fruit = new Select<string>(fruits);                  // one key at most, nothing chosen yet
        Node Option(string key) => fruit.Item(Div().Px(8).Py(4).Child(fruit.ItemText(Text(key))), key);
        return Div().FlexCol().Gap(4).Children(
            fruit.Label(Div().Child(Text("Fruit"))),
            fruit.Trigger(Div().W(180).Px(10).Py(6).Border(1).BorderColor(t => t.Border).FlexRow()
                .Children(fruit.ValueText(Div().Flex1(), placeholder: "Pick a fruit"),
                    fruit.Icon(Div().Child(Text("▾"))))),
            fruit.Popover(() => Div().W(200).P(4).Rounded(6).Bg(t => t.Surface).Child(
                fruit.List(Div().MaxH(320).FlexCol().Children(
                    Option("Apple"), Option("Banana"), Option("Cherry"))))));
        // fruit.Selection holds the chosen key
        #endregion
    }

    static Node UseSelectMultiple()
    {
        #region select-multiple
        var toppings = new SelectionModel<string>(SelectionMode.Multiple);
        var select = new Select<string>(Names("Cheese", "Olives", "Peppers"), toppings)
        {
            AlignItemWithTrigger = false,
        };
        Node Option(string key) => select.Item(Div().Px(8).Py(4).FlexRow().Gap(6).Children(
            select.ItemIndicator(Div().W(12), key, () => Text("✓")),          // shown while chosen
            select.ItemText(Text(key))), key);
        return Div().Children(
            select.Trigger(Div().W(220).Px(10).Py(6).Label("Toppings")
                .Child(select.ValueText(Div(), placeholder: "None"))),     // "Cheese, Olives"
            select.Popover(() => Div().W(220).P(4).FlexCol().Children(
                Option("Cheese"), Option("Olives"), Option("Peppers")), new() { SideOffset = 4 }));
        #endregion
    }

    static Node UseSelectVirtual()
    {
        #region select-virtual
        var numbers = Enumerable.Range(1, 10_000).Select(i => $"Option {i}").ToArray();
        var select = new Select<string>(new ListCollection<string, string>(() => numbers, n => n, n => n));
        return Div().Children(
            select.Trigger(Div().W(200).Px(10).Py(6)
                .Child(select.ValueText(Div(), placeholder: "Pick one"))),
            select.Popover(() =>
            {
                var view = VirtualList<string>(() => numbers, 28,     // rows only for what shows
                    row => select.Item(Div().Px(8).Child(Text(() => row.Item)), row, n => n));
                select.Layout = view;                                   // End and typing reach any key
                return select.List(view.Node).W(200).H(300);
            }));
        #endregion
    }

    static Node UseCombobox()
    {
        #region combobox
        var fruit = new Combobox<string>(Names("Apple", "Banana", "Cherry"));   // nothing chosen yet
        Node Option(string key) => fruit.Item(Div().Px(8).Py(4).Child(Text(key))
            .When(NodeStates.Highlighted, s => s.Bg(t => t.Selection)), key);
        return Div().FlexCol().Gap(4).Children(
            fruit.Label(Div().Child(Text("Fruit"))),
            fruit.InputGroup(Div().W(220).FlexRow().Border(1).BorderColor(t => t.Border).Children(
                fruit.Input(TextField(placeholder: "Pick or type")).Flex1(),
                fruit.Clear(Div().Px(6).Child(Text("×"))),                // shown while there is text
                fruit.Trigger(Div().Px(6).Child(Text("▾"))))),
            fruit.Popover(() => Div().W(220).P(4).Rounded(6).Bg(t => t.Surface).FlexCol().Children(
                fruit.Empty(Div().P(8).Child(Text("No fruit found"))),
                fruit.List(Div().MaxH(320).FlexCol().Children(
                    Option("Apple"), Option("Banana"), Option("Cherry")))), new() { SideOffset = 4 }));
        #endregion
    }

    static Node UseComboboxChips()
    {
        #region combobox-chips
        var people = new SelectionModel<string>(SelectionMode.Multiple);
        var assign = new Combobox<string>(Names("Ada", "Grace"), people);
        Node Remove(string name) =>
            assign.ChipRemove(Div().Px(4).Label("Remove " + name).Child(Text("×")), name);
        Node Chip(string name) => assign.Chip(Div().Px(6).Rounded(4).Bg(t => t.SurfaceRaised).FlexRow()
            .Children(Text(name), Remove(name)), name);
        return Div().Children(
            assign.InputGroup(Div().W(320).FlexRow().FlexWrap().Gap(4).Children(
                assign.Chips(Div().FlexRow().Gap(4).For<string>(() => people.ToImmutableArray(), Chip)),
                assign.Input(TextField(placeholder: "Assign")).Flex1())),
            assign.Popover(() => Div().W(320).P(4).Child(assign.List(Div().FlexCol().Children(
                assign.Item(Div().Px(8).Py(4).Child(Text("Ada")), "Ada"),
                assign.Item(Div().Px(8).Py(4).Child(Text("Grace")), "Grace"))))));
        #endregion
    }

    static Node UseAutocomplete()
    {
        #region autocomplete
        // Both: narrows the list, and the field completes with the option the keys highlight
        var search = new Autocomplete<string>(Names("Apples", "Apricots", "Avocados"))
        {
            Mode = AutocompleteMode.Both,
        };
        Node Suggestion(string key) => search.Item(Div().Px(8).Py(4).Child(Text(key)), key);
        return Div().Children(
            search.Input(TextField(placeholder: "Search")).W(240),
            search.Popover(() => Div().W(240).P(4).Child(search.List(Div().FlexCol().Children(
                Suggestion("Apples"), Suggestion("Apricots"), Suggestion("Avocados"))))));
        // search.Value is the text, whatever was typed or filled in
        #endregion
    }

    static Node UseMenuFilter()
    {
        #region menu-filter
        var commands = new Menu<string>(Names("Copy", "Paste and match style"))
        {
            Filter = new MenuFilter { AutoHighlight = true },        // matches the collection's text
            OnAction = (_, _) => Save(),
        };
        Node Command(string key) => commands.Item(Div().Px(8).Py(4).Child(Text(key)), key);
        return Div().Children(
            commands.Trigger(Div().Px(10).Py(6).Child(Text("Commands"))),
            commands.Popover(() => Div().W(240).P(4).FlexCol().Children(
                commands.Input(TextField(placeholder: "Search commands")),   // has focus as it opens
                commands.Empty(Div().P(8).Child(Text("No commands"))),
                commands.List(Div().FlexCol().Children(
                    Command("Copy"), Command("Paste and match style"))))));
        #endregion
    }

    static void Restore() { }
    static Task<string> ExportAsync() => Task.FromResult("Board.txt");

    static Node UseToasts()
    {
        #region toast
        var toasts = new Toasts();                         // make one; give it to whatever shows toasts
        Node Shown(Toast t) => toasts.Root(t, Div().W(320).P(12).Rounded(8).Bg(th => th.SurfaceRaised)
            .Transform(() => Transform.Translate(t.SwipeMovement.X, t.SwipeMovement.Y))   // follows a swipe
            .Children(
                toasts.Title(t).SemiBold(),
                toasts.Description(t),
                toasts.Action(t),                          // shown while it has one
                toasts.Close(t, Div().Label("Close").Child(Text("×")))));
        var page = Div().SizeFull().Child(
            toasts.Viewport(Div().Fixed().Right(16).Bottom(16).FlexCol().Gap(8), Shown));

        toasts.Add(new ToastOptions { Title = "Card deleted", Action = new ToastAction("Undo", Restore) });
        #endregion
        return page;
    }

    static async Task UsePromise(Toasts toasts)
    {
        #region toast-promise
        // Loading while the export runs, then its result or its error; gives back the task's result
        string file = await toasts.Promise(ExportAsync(), new ToastPromiseOptions<string>
        {
            Loading = "Exporting the board…",
            Success = path => new ToastOptions { Title = "Exported", Description = path },
            Error = e => new ToastOptions { Title = "Export failed", Description = e.Message },
        });
        #endregion
    }

    static void UseTypeahead(string[] fruit, Signal<int> highlighted)
    {
        #region typeahead
        var typeahead = new Typeahead(() => fruit.Length, i => fruit[i])
        {
            Current = () => highlighted.Peek(),
            Matched = i => highlighted.Value = i,
        };
        var list = Div().Focusable()
            .OnKeyDown(k => typeahead.Key(k))                // Space while typing continues the prefix
            .OnTextInput(t => typeahead.Text(t))
            .OnFocus(focused => { if (!focused) { typeahead.Clear(); } });
        #endregion
    }

    static void Details()
    {
        #region details
        ChangeHandler<bool> onOpenChange = (open, ref details) =>
        {
            // Only Escape or Close shut it.
            if (!open && details.Reason == ChangeReason.OutsidePress)
            {
                details.Cancel();
            }
        };
        #endregion
    }
}
