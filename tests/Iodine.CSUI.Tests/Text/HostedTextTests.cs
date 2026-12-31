using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Text edited by the host, as UIKit does on an iPhone: it reads the field that has the focus, asks where its characters are,
/// and says what to replace. The host here stands in for UIKit's side of it.
/// </summary>
public class HostedTextTests
{
    sealed class EditingHost(TextSystem text) : IRenderHost, IWindowHost, IClipboard
    {
        public Size LogicalSize => new(400, 800);
        public float ScaleFactor => 2f;
        public TextSystem Text => text;
        GpuFrameStats IRenderHost.Present(Scene scene) => default;

        public bool EditsText => true;
        public ITextInputClient? Client;
        public int Followed, Menus, StartedOnItsOwn;
        public string? Copied;
        public bool HasPasteControl;
        public readonly List<PasteControl> Pastes = [];
        public bool Theirs;
        public readonly List<bool> Taken = [];

        public bool TakeKeyboard(bool toEdit)
        {
            if (Theirs)
            {
                Taken.Add(toEdit);
            }

            return Theirs;
        }

        public void EditText(ITextInputClient? client) => (Client, Followed) = (client, Followed + 1);
        public void ShowEditMenu() => Menus++;
        public void SetCursor(CursorStyle cursor) { }
        public void StartTextInput(Bounds area, float cursor = 0) => StartedOnItsOwn++;
        public void StopTextInput() { }
        public void RequestFrame() { }
        public string? GetText() => Copied;
        public void SetText(string text) => Copied = text;

        public IPasteControl? NewPasteControl(IReadOnlyList<string> mimeTypes, PasteButtonLabel label, Action<ClipboardItem> pasted)
        {
            if (!HasPasteControl)
            {
                return null;
            }

            Pastes.Add(new PasteControl(pasted));
            return Pastes[^1];
        }
    }

    sealed class PasteControl(Action<ClipboardItem> pasted) : IPasteControl
    {
        public PastePlace At;
        public bool Gone;

        public void Press(string text) => pasted(ClipboardItem.Text(text));
        public void Place(in PastePlace place) => At = place;
        public void Dispose() => Gone = true;
    }

    static SignalWindow Mount(Func<Node> view, out EditingHost host, bool pasteControl = false)
    {
        host = new EditingHost(TextSystem.CreateDefault()) { HasPasteControl = pasteControl };
        var window = SignalWindow.Mount(host, () => Div().SizeFull().FlexCol().Gap(10).P(20).Child(view()));
        window.Draw();
        return window;
    }

    static SignalWindow Focused(Func<Node> field, out EditingHost host, out Node node)
    {
        Node made = default;
        var window = Mount(() => made = field(), out host);
        made.Focus();
        window.Draw();
        node = made;
        return window;
    }

    /// <summary>The keyboard on the screen went down and came up again as a tap moved it from a map's search field to one of ours.</summary>
    [Fact]
    public void The_keyboard_of_a_view_of_the_systems_is_kept_for_a_field_that_gets_the_focus() => TestWindow.Run(() =>
    {
        Node field = default, button = default, off = default;
        using var w = Mount(() => Div().Children(field = TextField().H(30), button = Div().Size(20).Focusable(),
            off = TextField().H(30).Disabled()), out var host);
        host.Theirs = true;
        field.Focus();
        host.Taken.Should().Equal(true);
        w.Draw();
        host.Client.Should().NotBeNull("the host hands it over with the field's text");

        host.Taken.Clear();
        button.Focus();
        host.Taken.Should().Equal(false);

        host.Taken.Clear();
        off.Focus();
        host.Taken.Should().NotContain(true, "a disabled field edits nothing");
    });

    [Fact]
    public void A_host_that_edits_text_follows_the_field_that_has_the_focus_and_isnt_sent_typing()
    {
        Node name = default, notes = default;
        var window = Mount(() => Div().FlexCol().Children(name = TextField("Ada"), notes = TextArea("Two\nlines")), out var host);
        host.Client.Should().BeNull();
        name.Focus();
        window.Draw();
        var first = host.Client!.Id;
        host.Client.Kind.Should().Be(TextClientKind.Editable);
        host.Client.Multiline.Should().BeFalse();
        host.Client.Text(0, host.Client.Length).ToString().Should().Be("Ada");
        notes.Focus();
        window.Draw();
        host.Client.Id.Should().NotBe(first);
        host.Client.Multiline.Should().BeTrue();
        window.ClearFocus();
        window.Draw();
        host.Client.Should().BeNull();
        host.StartedOnItsOwn.Should().Be(0);
        window.Dispose();
    }

    [Fact]
    public void As_the_focus_moves_on_a_host_can_still_finish_a_word_in_the_field_it_left()
    {
        Node name = default, town = default;
        var window = Mount(() => Div().FlexCol().Children(name = TextField("teh"), town = TextField("Oslo")), out var host);
        name.Focus();
        window.Draw();
        var before = host.Client!;
        town.Focus();
        before.Replace(0, 3, "the");
        window.Draw();
        name.Text.Should().Be("the");
        town.Text.Should().Be("Oslo");
        host.Client!.Text(0, 4).ToString().Should().Be("Oslo");
        window.Dispose();
    }

    [Fact]
    public void A_word_is_finished_in_the_field_the_host_knows_however_often_the_focus_moved_since()
    {
        Node name = default, town = default, notes = default;
        var window = Mount(() => Div().FlexCol().Children(name = TextField("teh"), town = TextField("Oslo"), notes = TextArea("Two")), out var host);
        name.Focus();
        window.Draw();
        var before = host.Client!;
        notes.Focus();
        town.Focus();
        before.Replace(0, 3, "the");
        name.Text.Should().Be("the");
        town.Text.Should().Be("Oslo");
        window.Draw();
        host.Client.Should().NotBeSameAs(before);
        host.Client!.Text(0, 4).ToString().Should().Be("Oslo");
        before.Text(0, 3).ToString().Should().Be("the");

        before = host.Client;
        window.ClearFocus();
        notes.Focus();
        before.Replace(0, 4, "Bergen");
        (town.Text, notes.Text).Should().Be(("Bergen", "Two"));
        window.Draw();
        host.Client!.Text(0, 3).ToString().Should().Be("Two");
        window.Dispose();
    }

    [Fact]
    public void A_disabled_field_that_keeps_the_focus_takes_nothing_from_the_host()
    {
        var off = Signal(false);
        Node field = default;
        var heard = new List<string>();
        var window = Mount(() => field = TextField("teh").Disabled(() => off.Value).FocusableWhenDisabled(), out var host);
        field.Focus();
        window.Draw();
        var client = host.Client!;
        client.Insert("x");
        client.Compose("か", 1, 0);
        client.Marked.Should().NotBeNull();

        off.Value = true;
        field.IsFocused.Should().BeTrue();
        field.Text.Should().Be("tehxか", "what was in progress is kept, as when the field is made read-only");
        client.Marked.Should().BeNull();
        client.Kind.Should().NotBe(TextClientKind.Editable);
        client.Insert("y");
        client.Replace(0, 3, "the");
        client.Paste("z");
        client.Compose("な", 1, 0);
        client.Keep();
        client.Select(0, new TextSpot(3));
        client.Return(Modifiers.None);
        foreach (var command in Enum.GetValues<TextClientCommand>())
        {
            client.Can(command).Should().BeFalse($"{command} does nothing in a disabled field on a desktop");
            client.Do(command);
        }

        field.Text.Should().Be("tehxか");
        field.Selection.Should().Be((5, 5));
        field.IsFocused.Should().BeTrue();
        window.Draw();
        host.Client.Should().BeNull("the keyboard is of no use to it");

        off.Value = false;
        window.Draw();
        host.Client!.Kind.Should().Be(TextClientKind.Editable);
        host.Client.Insert("!");
        field.Text.Should().Be("tehxか!");
        window.Dispose();
    }

    [Fact]
    public void Holding_a_finger_on_a_disabled_field_does_nothing() => TestWindow.Run(() =>
    {
        Node field = default;
        var window = Mount(() => field = TextField("harbour").Disabled(true).FocusableWhenDisabled(), out var host);
        var at = new Point(field.WindowPosition.X + 20, field.WindowPosition.Y + 15);
        window.Dispatch(new MouseDownEvent(at, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });
        Dispatcher.Current.AdvanceTime(TimeSpan.FromSeconds(1));
        window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
        window.Draw();
        host.Menus.Should().Be(0);
        window.Dispose();
    });

    [Fact]
    public void The_host_draws_the_caret_alone_from_the_first_frame_a_field_has_the_focus()
    {
        var caret = Rgba.Hex(0x12AB34);
        var colors = TextFieldColors.FromTheme(Theme.Light) with { Caret = caret, Selection = Rgba.Hex(0x56CD78) };
        var wide = Signal(100f);
        Node name = default, town = default;
        var window = Mount(() => Div().FlexCol().Children(
            Div().H(10).W(() => wide.Value), name = TextField("Ada", colors: colors), town = TextField("Oslo", colors: colors)), out var host);
        int Drawn(Rgba color)
        {
            int count = 0;
            for (int i = 0; i < window.Scene.QuadCount; i++)
            {
                count += window.Scene.Quad(i).Background == color ? 1 : 0;
            }

            return count;
        }

        wide.Value++;
        name.Focus();
        window.Draw();
        host.Client!.Text(0, 3).ToString().Should().Be("Ada");
        Drawn(caret).Should().Be(0, "UIKit's shows, and blinks at its own times");

        name.Select(0, 3);
        wide.Value++;
        town.Focus();
        town.Select(0, 4);
        window.Draw();
        host.Client.Text(0, 4).ToString().Should().Be("Oslo");
        (Drawn(caret), Drawn(colors.Selection)).Should().Be((0, 0));
        window.Dispose();
    }

    [Fact]
    public void A_correction_replaces_the_word_and_undoes_as_one_step()
    {
        var window = Focused(() => TextField(), out var host, out var field);
        host.Client!.Insert("teh");
        int before = host.Client.Version;
        host.Client.Replace(0, 3, "the");
        host.Client.Version.Should().NotBe(before);
        field.Text.Should().Be("the");
        host.Client.Selection.Should().Be((3, 3));
        host.Client.Can(TextClientCommand.Undo).Should().BeTrue();
        host.Client.Do(TextClientCommand.Undo);
        field.Text.Should().Be("teh");
        window.Dispose();
    }

    [Fact]
    public void What_an_input_method_has_in_progress_is_marked_until_it_is_kept()
    {
        var window = Focused(() => TextField("A "), out var host, out var field);
        var client = host.Client!;
        client.Select(2, new TextSpot(2));
        client.Compose("にほん", 1, 2);
        client.Marked.Should().Be((2, 5));
        client.Selection.Should().Be((3, 5));
        client.Text(2, 5).ToString().Should().Be("にほん");
        client.Compose("日本", 2, 0);
        client.Marked.Should().Be((2, 4));
        client.Keep();
        client.Marked.Should().BeNull();
        field.Text.Should().Be("A 日本");
        window.Dispose();
    }

    [Fact]
    public void A_password_is_read_by_its_length_and_never_copied()
    {
        var window = Focused(() => SecureField("hunter2"), out var host, out _);
        var client = host.Client!;
        client.Secret.Should().BeTrue();
        client.Length.Should().Be(7);
        client.Do(TextClientCommand.SelectAll);
        client.Can(TextClientCommand.Copy).Should().BeFalse();
        client.Can(TextClientCommand.Cut).Should().BeFalse();
        client.Do(TextClientCommand.Copy);
        host.Copied.Should().BeNull();
        window.Dispose();
    }

    [Fact]
    public void Text_to_read_is_selected_and_copied_but_not_changed()
    {
        var window = Focused(() => Text("The bell has no rope").Selectable(), out var host, out var text);
        var client = host.Client!;
        client.Kind.Should().Be(TextClientKind.Selectable);
        client.Keyboard.Should().BeFalse();
        client.Select(4, new TextSpot(8));
        client.Do(TextClientCommand.Copy);
        host.Copied.Should().Be("bell");
        client.Insert("x");
        client.Replace(0, 3, "A");
        client.Paste("y");
        text.Text.Should().Be("The bell has no rope");
        client.Can(TextClientCommand.Cut).Should().BeFalse();
        window.Dispose();
    }

    [Fact]
    public void Only_a_node_for_typing_brings_up_the_keyboard()
    {
        Node editor = default, list = default;
        var heard = new List<string>();
        var window = Mount(() => Div().FlexCol().Children(
            editor = Div().Size(50).Focusable().OnTextInput(t => { heard.Add("editor " + t.Text); return true; }),
            list = Div().Size(50).Focusable().OnTextInput(t => { heard.Add("list " + t.Text); return true; }, keyboard: false)), out var host);
        editor.Focus();
        window.Draw();
        host.Client!.Kind.Should().Be(TextClientKind.Keys);
        host.Client.Keyboard.Should().BeTrue();
        host.Client.Insert("a");
        list.Focus();
        window.Draw();
        host.Client!.Keyboard.Should().BeFalse();
        host.Client.Insert("b");
        heard.Should().Equal("editor a", "list b");
        window.Dispose();
    }

    [Fact]
    public void Return_goes_to_who_wants_it_then_to_the_next_field_or_ends_typing()
    {
        Node search = default, name = default, town = default;
        int searched = 0;
        var window = Mount(() => Div().FlexCol().Children(
            search = TextField("a").OnKeyDown(e => { searched += e.Key == Key.Enter ? 1 : 0; return e.Key == Key.Enter; }),
            name = TextField("b").Traits(returnKey: ReturnKey.Next),
            town = TextField("c")), out var host);
        search.Focus();
        window.Draw();
        host.Client!.Return(Modifiers.None);
        searched.Should().Be(1);
        window.Focused.Should().Be(search);
        name.Focus();
        window.Draw();
        host.Client!.Return(Modifiers.None);
        window.Focused.Should().Be(town);
        window.Draw();
        host.Client!.Return(Modifiers.None);
        window.Focused.IsAlive.Should().BeFalse("the last field is done with");
        window.Dispose();
    }

    [Fact]
    public void Return_held_down_starts_lines_but_goes_no_further_than_one_field()
    {
        Node name = default, town = default, notes = default;
        var repeats = new List<bool>();
        var window = Mount(() => Div().FlexCol().Children(
            name = TextField("a").Traits(returnKey: ReturnKey.Next),
            town = TextField("b").Traits(returnKey: ReturnKey.Next).OnKeyDown(e => { repeats.Add(e.IsRepeat); return false; }),
            notes = TextArea("c", rows: 3)), out var host);
        name.Focus();
        window.Draw();
        host.Client!.Return(Modifiers.None);
        window.Draw();
        host.Client!.Return(Modifiers.None, repeat: true);
        window.Focused.Should().Be(town, "each field would be done with in turn");
        repeats.Should().Equal(true);
        notes.Focus();
        window.Draw();
        host.Client!.Select(1, new TextSpot(1));
        host.Client!.Return(Modifiers.None);
        host.Client!.Return(Modifiers.None, repeat: true);
        notes.Text.Should().Be("c\n\n");
        window.Dispose();
    }

    [Fact]
    public void What_is_held_with_Enter_lasts_as_long_as_the_key_and_its_text()
    {
        var enter = new HeldEnter();
        Typed().Should().Be((Modifiers.None, false), "return on the screen has nothing held with it");
        enter.Down(Modifiers.Shift);
        Typed().Should().Be((Modifiers.Shift, false));
        Typed().Should().Be((Modifiers.Shift, true), "the key is still down");
        Typed().Should().Be((Modifiers.Shift, true));
        enter.Up();
        Typed().Should().Be((Modifiers.None, false));
        enter.Down(Modifiers.Shift);
        enter.Up();
        Typed().Should().Be((Modifiers.Shift, false), "the text of a quick press comes when the key is up");
        Typed().Should().Be((Modifiers.None, false));
        enter.Down(Modifiers.Shift);
        Typed();
        enter.Up();
        enter.Down(Modifiers.None);
        Typed().Should().Be((Modifiers.None, false));

        (Modifiers, bool) Typed()
        {
            var with = enter.Typed(out bool repeat);
            return (with, repeat);
        }
    }

    [Fact]
    public void The_host_hears_that_the_caret_is_elsewhere_though_the_text_is_the_same()
    {
        Node secret = default, rich = default, aligned = default;
        var window = Mount(() => Div().FlexCol().Children(
            secret = SecureField("Wiiiiii"),
            rich = RichTextArea("one two three", rows: 3),
            aligned = Text("Ada").Selectable().W(200)), out var host);

        Look(secret, () => secret.Revealed(true)).Should().BeTrue("its characters are as wide as they are, not as a dot");
        Look(secret, () => secret.Revealed(false)).Should().BeTrue();
        Look(rich, () =>
        {
            rich.Select(0, 3);
            rich.Formatting.SetSize(30);
            rich.Select(13, 13);
        }).Should().BeTrue("the words before the caret are larger");
        Look(aligned, () => aligned.TextCenter()).Should().BeTrue();
        Look(aligned, () => aligned.BorderColor(Rgba.Black)).Should().BeFalse();
        Look(aligned, () => aligned.Focus()).Should().BeFalse();
        window.Dispose();

        bool Look(Node field, Action change)
        {
            field.Focus();
            field.Select(field.Text.Length, field.Text.Length);
            window.Draw();
            var client = host.Client!;
            var (version, layout, caret) = (client.Version, client.Layout, client.CaretAt(new TextSpot(client.Length)));
            change();
            window.Draw();
            client.Version.Should().Be(version, "the text is the same");
            (client.Layout != layout).Should().Be(client.CaretAt(new TextSpot(client.Length)) != caret);
            return client.Layout != layout;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void After_the_hosts_own_edit_a_frame_moves_nothing_more(int which)
    {
        Node field = default;
        var window = Mount(() => Div().FlexRow().ItemsStart().Child(field = which switch
        {
            0 => TextField("Ada").W(120),
            1 => TextField("Ada"),
            2 => TextArea("Ada", rows: 2).W(160),
            3 => TextArea("Ada", rows: 2).W(160).H(Length.Auto),
            _ => RichTextArea("Ada", rows: 2).W(160),
        }), out var host);
        field.Focus();
        window.Draw();
        var client = host.Client!;
        client.Select(3, new TextSpot(3));
        foreach (string typed in new[] { " Lovelace", " and", " the", " Analytical", " Engine", "\n", "of", " Charles", " Babbage" })
        {
            client.Insert(typed);
            int layout = client.Layout;
            window.Draw();
            client.Layout.Should().Be(layout, "the host would be told of a change it made, and forget the syllable it is on: {0}", typed);
        }

        window.Dispose();
    }

    [Fact]
    public void The_host_knows_which_end_of_a_wrapped_line_the_caret_is_at()
    {
        var window = Focused(() => TextArea("The harbour master's letter came on the last boat", rows: 4).W(200), out var host, out var area);
        var client = host.Client!;
        client.Select(0, new TextSpot(0));
        client.Upstream.Should().BeFalse();
        int layout = client.Layout;
        client.KeyDown(OperatingSystem.IsMacOS() ? Key.Right : Key.End, OperatingSystem.IsMacOS() ? Modifiers.Super : Modifiers.None, repeat: false).Should().BeTrue();
        window.Draw();
        int end = client.LineAt(new TextSpot(0)).End;
        client.Selection.Should().Be((end, end));
        client.Upstream.Should().BeTrue("the caret is where the line wraps, and shows at its end");
        client.Layout.Should().NotBe(layout);
        layout = client.Layout;
        client.Select(end, new TextSpot(end));
        client.Upstream.Should().BeFalse();
        client.Layout.Should().NotBe(layout, "the same place in the text, on the next line");
        area.Text.Length.Should().Be(client.Length);
        window.Dispose();
    }

    [Fact]
    public void Places_are_told_back_as_the_characters_they_were_of()
    {
        var window = Focused(() => TextArea("The harbour master's letter came on the last boat", rows: 4).W(200), out var host, out _);
        var client = host.Client!;
        for (int i = 0; i <= client.Length; i++)
        {
            var caret = client.CaretAt(new TextSpot(i));
            client.At(new Point(caret.X, caret.Y + (caret.Height / 2))).Index.Should().Be(i);
        }

        var lines = new List<Bounds>();
        client.Cover(0, client.Length, lines);
        lines.Count.Should().BeGreaterThan(1);
        var (start, end) = client.LineAt(new TextSpot(0));
        start.Should().Be(0);
        client.CaretAt(new TextSpot(end, Upstream: true)).Y.Should().Be(client.CaretAt(new TextSpot(0)).Y);
        client.CaretAt(new TextSpot(end)).Y.Should().BeGreaterThan(client.CaretAt(new TextSpot(0)).Y);
        client.CaretAt(client.Below(new TextSpot(0), 1)).Y.Should().Be(client.CaretAt(new TextSpot(end)).Y);
        window.Dispose();
    }

    [Fact]
    public void Handles_reach_out_of_a_field_only_where_no_more_words_are_hidden()
    {
        var window = Focused(() => TextField("One long line that goes on past the end of its field and slides under its edge").W(160), out var host, out _);
        var client = host.Client!;
        client.Select(0, new TextSpot(0));
        window.Draw();
        var place = client.Place;
        place.Around.X.Should().BeLessThan(place.Field.X, "nothing is hidden before the first word");
        place.Around.Right.Should().Be(place.Field.Right, "words are, after what shows");
        client.Select(client.Length, new TextSpot(client.Length));
        window.Draw();
        place = client.Place;
        place.Around.X.Should().Be(place.Field.X);
        place.Around.Right.Should().BeGreaterThan(place.Field.Right);
        place.Around.Bottom.Should().BeGreaterThan(place.Field.Bottom);
        window.Dispose();
    }

    [Fact]
    public void The_text_has_no_place_while_it_is_scrolled_out_of_sight()
    {
        Node view = default, field = default;
        var window = Mount(() => view = Div().H(200).OverflowYScroll().Child(
            Div().FlexCol().FlexNone().Children(field = TextField("Ada"), Div().H(900).FlexNone())), out var host);
        field.Focus();
        window.Draw();
        var before = host.Client!.Place;
        before.Field.Width.Should().BeGreaterThan(0);
        view.ScrollOffset = new Point(0, 10);
        window.Draw();
        host.Client.Place.ToWindow.M32.Should().BeApproximately(before.ToWindow.M32 - 10, 0.01f);
        view.ScrollOffset = new Point(0, 500);
        window.Draw();
        host.Client.Place.Field.Should().Be(default(Bounds));
        window.Dispose();
    }

    [Fact]
    public void Holding_a_finger_on_text_to_read_chooses_a_word_and_shows_the_menu() => TestWindow.Run(() =>
    {
        Node text = default;
        var window = Mount(() => text = Text("harbour").Selectable(), out var host);
        var at = new Point(text.WindowPosition.X + 10, text.WindowPosition.Y + 5);
        window.Dispatch(new MouseDownEvent(at, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });
        Dispatcher.Current.AdvanceTime(TimeSpan.FromSeconds(1));
        window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
        window.Draw();
        host.Client!.Selection.Should().Be((0, 7));
        host.Menus.Should().Be(1);
        window.Dispose();
    });

    [Fact]
    public void A_field_that_didnt_change_costs_nothing_to_follow()
    {
        var other = Signal(0);
        var window = Focused(() => Div().FlexCol().Children(TextField("Ada"), Text(t => t.Append(other.Value))), out var host, out var both);
        both.FirstChild.Focus();
        window.Draw();
        int followed = host.Followed, frames = 0;
        Allocation.Steady(_ =>
        {
            frames++;
            other.Value++;
            window.Draw();
            Look(host.Client!);
        }, warmUp: 200, steps: 200).Should().Be(0);
        (host.Followed - followed).Should().Be(frames);
        window.Dispose();
    }

    [Fact]
    public void While_a_stack_of_screens_moves_the_host_shows_nothing_over_it_and_keeps_the_keyboard() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        var path = new ScreenPath<string>("A");
        ScreenStack<string> stack = null!;
        Node field = default;
        var window = Mount(() => (stack = new ScreenStack<string>(path, s => s.Value == "A"
            ? Div().SizeFull().Child(field = TextField("Ada", colors: TextFieldColors.FromTheme(Theme.Light) with { Caret = Rgba.Hex(0xFF0000) }))
            : Div().SizeFull().Bg(Rgba.White))).Host(Div().SizeFull()), out var host);
        field.Focus();
        window.Draw();
        host.Client!.Place.Around.IsEmpty.Should().BeFalse();
        Carets().Should().Be(0, "the host draws it");
        path.Push("B");
        Step(1000);
        host.Client.Should().BeNull();

        window.Dispatch(new MouseDownEvent(new(25, 400), MouseButton.Left, Pointer: PointerKind.Touch));
        for (int i = 1; i <= 10; i++)
        {
            Step(10);
            window.Dispatch(new MouseMoveEvent(new(25 + (i * 20), 400), Pointer: PointerKind.Touch));
        }

        Step(10);
        stack.IsSwiping.Should().BeTrue();
        host.Client!.Keyboard.Should().BeTrue("the keyboard comes back with the screen it is for");
        host.Client.Kind.Should().Be(TextClientKind.Editable);
        host.Client.Place.Should().Be(default(TextClientPlace), "its view lies over all the window draws, the screen in front too");
        Carets().Should().Be(1, "the framework draws it under that screen meanwhile");

        window.Dispatch(new MouseUpEvent(new(225, 400), MouseButton.Left, Pointer: PointerKind.Touch));
        Step(1000);
        stack.IsMoving.Should().BeFalse();
        path.Current.Should().Be("A");
        host.Client.Place.Around.IsEmpty.Should().BeFalse();
        Carets().Should().Be(0);
        window.Dispose();

        void Step(double ms)
        {
            Dispatcher.Current.AdvanceTime(TimeSpan.FromMilliseconds(ms));
            window.Draw();
            window.Draw();
        }

        int Carets()
        {
            int n = 0;
            for (int i = 0; i < window.Scene.QuadCount; i++)
            {
                n += window.Scene.Quad(i).Background == Rgba.Hex(0xFF0000) ? 1 : 0;
            }

            return n;
        }
    });

    /// <summary>What the view on an iPhone reads after each frame.</summary>
    static void Look(ITextInputClient client) =>
        _ = (client.Id, client.Kind, client.Secret, client.Multiline, client.Traits, client.Version, client.Layout, client.Upstream, client.Selection, client.Marked, client.Place, client.Tint, client.Caret);

    [Fact]
    public void A_field_says_what_it_holds_and_the_rest_follows()
    {
        var window = Focused(() => TextField().Traits(TextContent.Email), out var host, out var field);
        host.Client!.Traits.Should().Be(new TextTraits(TextContent.Email, TextKeyboard.Email, ReturnKey.Default, TextCapitalization.None, TextCorrection.Off));
        field.Traits(keyboard: TextKeyboard.Decimal, returnKey: ReturnKey.Done, correction: TextCorrection.On);
        window.Draw();
        host.Client.Traits.Should().Be(new TextTraits(TextContent.Unspecified, TextKeyboard.Decimal, ReturnKey.Done, TextCapitalization.Sentences, TextCorrection.On));
        new TextTraits().Resolved(secret: true).Should().Be(new TextTraits(Capitalization: TextCapitalization.None, Correction: TextCorrection.Off));
        new TextTraits(TextContent.PostalCode).Resolved(secret: false).Capitalization.Should().Be(TextCapitalization.All);
        new TextTraits(TextContent.City).Resolved(secret: false).Capitalization.Should().Be(TextCapitalization.Words);
        window.Dispose();
    }

    [Fact]
    public void Number_and_code_fields_ask_for_the_keys_they_take()
    {
        Traits(() => new NumberField().Input(TextField())).Keyboard.Should().Be(TextKeyboard.Punctuation, "a number pad has no minus");
        Traits(() => new NumberField { Min = 0 }.Input(TextField())).Keyboard.Should().Be(TextKeyboard.Decimal);
        Traits(() => new NumberField { Min = 0, Format = new NumberFormat { MaximumFractionDigits = 0 } }.Input(TextField())).Keyboard.Should().Be(TextKeyboard.Digits);
        var code = Traits(() => new OtpField(length: 6).Input(TextField()));
        code.Content.Should().Be(TextContent.OneTimeCode);
        code.Keyboard.Should().Be(TextKeyboard.Digits);

        static TextTraits Traits(Func<Node> field)
        {
            var window = Focused(field, out var host, out _);
            var traits = host.Client!.Traits;
            window.Dispose();
            return traits;
        }
    }

    [Fact]
    public void A_key_that_SDL_and_the_view_both_hear_counts_once()
    {
        const int A = 4, B = 5;
        var echo = new KeyEcho();
        echo.Repeats(A, down: true, active: false).Should().BeFalse("no text has the focus, so the key is the framework's");
        echo.Repeats(A, down: false, active: false).Should().BeFalse();
        echo.Heard(B).Should().BeFalse();
        echo.Repeats(B, down: true, active: true).Should().BeTrue("the view had it");
        echo.Repeats(B, down: false, active: true).Should().BeTrue();
        echo.Repeats(A, down: true, active: false).Should().BeFalse("this one gives a field the focus");
        echo.Heard(A).Should().BeTrue("and must not type into it");
        echo.Repeats(1000, down: true, active: true).Should().BeTrue("a key past the table is the view's while it has the keyboard");
        echo.Heard(1000).Should().BeFalse();
    }

    [Fact]
    public void A_paste_button_reads_the_clipboard_where_the_system_has_none_of_its_own()
    {
        var pasted = new List<string>();
        Node button = default;
        var window = Mount(() => button = Div().W(80).H(40).PasteButton(i => pasted.Add(i.MimeType + " " + i.GetString())), out var host);
        Click(window, button);
        pasted.Should().BeEmpty("there is nothing to paste");
        host.Copied = "a lock";
        Click(window, button);
        pasted.Should().Equal(ClipboardItem.TextType + " a lock");
        window.Dispose();
    }

    [Fact]
    public void The_systems_paste_button_lies_over_its_node_while_nothing_else_does()
    {
        var pasted = Signal("");
        var covered = Signal(false);
        var there = Signal(true);
        Node view = default;
        var red = Rgba.Hex(0xAA2200);
        var window = Mount(() => view = Div().H(200).W(200).OverflowYScroll()
            .Show(() => there.Value, () => Div().W(80).H(40).FlexNone().Rounded(8).Bg(red).TextColor(Rgba.White).PasteButton(i => pasted.Value = i.GetString()).Child(Text("Paste")))
            .Show(() => covered.Value, () => Div().Absolute().Top(0).Left(0).W(200).H(100).Bg(Rgba.Black).OnClick(_ => { }))
            .Child(Div().H(900).FlexNone()), out var host, pasteControl: true);
        var control = host.Pastes.Single();
        control.At.Shown.Should().BeTrue();
        control.At.Box.Should().Be(new Bounds(20, 20, 80, 40));
        (control.At.Radius, control.At.Background, control.At.Foreground).Should().Be((8f, red, (Rgba?)Rgba.White));
        control.Press("a lock");
        pasted.Value.Should().Be("a lock");

        view.ScrollOffset = new Point(0, 30);
        window.Draw();
        control.At.Box.Y.Should().Be(-10);
        control.At.Box.Intersect(control.At.Clip).Should().Be(new Bounds(20, 20, 80, 10));
        control.At.Shown.Should().BeTrue();
        view.ScrollOffset = new Point(0, 0);

        covered.Value = true;
        window.Draw();
        control.At.Shown.Should().BeFalse("it would show through what lies over its node");
        covered.Value = false;
        window.Draw();
        control.At.Shown.Should().BeTrue();

        there.Value = false;
        window.Draw();
        control.Gone.Should().BeTrue();
        window.Dispose();
    }

    [Fact]
    public void The_systems_paste_button_has_the_corners_its_node_shows()
    {
        var width = Signal(80f);
        var window = Mount(() => Div().W(() => width.Value).H(40).FlexNone().Rounded(999).PasteButton(_ => { }).Child(Text("Paste")), out var host, pasteControl: true);
        var control = host.Pastes.Single();
        control.At.Radius.Should().Be(20, "corners stop at half its height");
        width.Value = 24;
        window.Draw();
        control.At.Radius.Should().Be(12, "and at half its width");
        width.Value = 200;
        window.Draw();
        control.At.Radius.Should().Be(20);
        window.Dispose();
    }

    [Fact]
    public void A_node_is_one_paste_button()
    {
        var window = Mount(() =>
        {
            var button = Div().W(80).H(40).PasteButton(_ => { });
            var again = () => button.PasteButton(_ => { });
            again.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *");
            return button;
        }, out _);
        window.Dispose();
    }

    [Fact]
    public void Assistive_technology_scrolls_a_view_by_a_page_from_anything_in_it()
    {
        Node view = default, row = default;
        var window = Mount(() => view = Div().H(200).OverflowYScroll().Child(
            Div().FlexCol().FlexNone().Children(row = Div().H(50).FlexNone().Child(Text("Boat 1")), Div().H(900).FlexNone())), out _);
        window.DoAccessAction(row, AccessAction.ScrollUp).Should().BeFalse("it is at the top");
        window.DoAccessAction(row, AccessAction.ScrollDown).Should().BeTrue();
        window.Draw();
        view.ScrollOffset.Y.Should().BeInRange(100, 200, "a little of the last page stays in view");
        window.DoAccessAction(row, AccessAction.ScrollLeft).Should().BeFalse("it doesn't scroll that way");
        window.DoAccessAction(row, AccessAction.ScrollUp).Should().BeTrue();
        window.Draw();
        view.ScrollOffset.Y.Should().Be(0);
        window.Dispose();
    }

    static void Click(SignalWindow window, Node node)
    {
        var at = new Point(node.WindowPosition.X + 5, node.WindowPosition.Y + 5);
        window.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        window.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        window.Draw();
    }
}
