using CoreGraphics;

using Foundation;

using ObjCRuntime;

using UIKit;

using static Iodine.CSUI.Phone.PhoneCheck;

namespace Iodine.CSUI.Phone;

/// <summary>Edits the page "Text" as UIKit's keyboard, input methods, selection handles and edit menu do, through the view that stands for the text.</summary>
static class TextCheck
{
    static IUITextInput Input => Runtime.GetINativeObject<IUITextInput>(TextView!.Handle, false)!;
    static UIView View => TextView!;
    static string All => Input.TextInRange(Input.GetTextRange(Input.BeginningOfDocument, Input.EndOfDocument)) ?? "";
    static UITextRange Between(int start, int end) => Input.GetTextRange(At(start), At(end))!;
    static UITextPosition At(int index) => Input.GetPosition(Input.BeginningOfDocument, index)!;
    static (int Start, int End) Of(UITextRange? range) => range is null ? (-1, -1)
        : ((int)Input.GetOffsetFromPosition(Input.BeginningOfDocument, range.Start), (int)Input.GetOffsetFromPosition(Input.BeginningOfDocument, range.End));
    static (int Start, int End) Selected => Of(Input.SelectedTextRange);
    static nint Trait(string name) => (nint)((NSNumber)View.ValueForKey(new NSString(name))!).Int64Value;

    /// <summary>Leaves a field as a person would see it, for a screenshot: the argument "show" and what to show.</summary>
    public static async Task Show(string what)
    {
        switch (what)
        {
            case "caret":
                await Focus("Name");
                TypeInFramework("Ada Love");
                break;
            case "composing":
                await Focus("Name");
                TypeInFramework("Ada ");
                await Frames();
                Input.SetMarkedText("にほんご", new NSRange(2, 2));
                LookAgain();
                break;
            case "selection":
                await Focus("Notes");
                Focused.Select(4, 90);
                break;
            case "line":
                await Focus("One long line");
                Focused.Select(4, 60);
                break;
            case "middle":
                await Focus("One long line");
                Focused.Select(4, 60);
                await Frames();
                Focused.Select(20, 34);
                break;
            case "pasting":
                UIPasteboard.General.String = "Meet at the lock";
                return;
            case "floating":
                await Focus("Notes");
                await Floats();
                return;
            case "reading":
                await Choose();
                return;
            case "all":
                await Focus("Notes");
                Do(View, "selectAll:");
                break;
        }

        await Frames();
    }

    /// <summary>Has UIKit read the selection anew. Its keyboard does so after each edit of its own, and an edit made here is made without one.</summary>
    static void LookAgain()
    {
        var keyboard = Runtime.GetINativeObject<IUITextInputDelegate>(Input.WeakInputDelegate!.Handle, false)!;
        keyboard.SelectionWillChange(Input);
        keyboard.SelectionDidChange(Input);
    }

    /// <summary>Whether a view that UIKit put into ours to draw the caret or the highlight shows, by a part of its class's name.</summary>
    static bool Shows(string name) => View.Subviews.Any(v => v.Class.Name!.Contains(name, StringComparison.Ordinal) && !v.Hidden && v.Frame.Height > 0);

    public static async Task Run()
    {
        That("no text has the focus at first", TextView is null or { Hidden: true });
        await Costs();
        await PasteButtons();
        await Focus("Name");
        That("a double tap on a field gives it the keyboard", View.IsFirstResponder && !View.Hidden);
        That("the view is over the others", Root.Subviews[^1].Handle == View.Handle);
        Same("a name is offered from contacts", "name", Said(View, "textContentType"));
        Same("the return key says Next", (nint)(long)UIReturnKeyType.Next, Trait("returnKeyType"));

        foreach (char c in "Ada")
        {
            Input.InsertText(c.ToString());
        }

        Same("typing", "Ada", All);
        await Frames();
        Focused.Select(0, 3);
        await Frames();
        Same("what the app selects while a correction is due stays selected", (0, 3), Selected);
        Focused.Select(3, 3);
        await Frames();
        Same("the caret goes along", (3, 3), Selected);
        Input.DeleteBackward();
        Same("deleting", "Ad", All);
        Input.ReplaceText(Between(0, 2), "Grace");
        Same("a correction replaces the word", "Grace", All);
        Same("with the caret after it", (5, 5), Selected);

        Input.SetMarkedText("にほ", new NSRange(2, 0));
        Same("an input method's text shows", "Graceにほ", All);
        Same("and is marked", (5, 7), Of(Input.MarkedTextRange));
        await Frames();
        Input.SetMarkedText("日本", new NSRange(0, 2));
        Same("a candidate takes its place", "Grace日本", All);
        Same("with a clause of it chosen", (5, 7), Selected);
        LookAgain();
        await Frames();
        That("which UIKit highlights", Shows("Highlight"));
        That("in place of the caret", !Shows("CursorView"));
        Input.InsertText("日本");
        Same("and is kept", "Grace日本", All);
        That("with nothing marked", Input.MarkedTextRange == null);
        Input.SetMarkedText("ご", new NSRange(1, 0));
        Input.UnmarkText();
        Same("unmarking keeps what is there", "Grace日本ご", All);
        Input.SetMarkedText("x", new NSRange(1, 0));
        Input.SetMarkedText("", new NSRange(0, 0));
        Same("and giving up leaves nothing", "Grace日本ご", All);

        var undo = View.UndoManager!;
        That("there is something to undo", undo.CanUndo);
        undo.Undo();
        string undone = All;
        That("undo takes back an edit", undone != "Grace日本ご", undone);
        That("and there is something to redo", undo.CanRedo);
        undo.Redo();
        Same("redo brings it back", "Grace日本ご", All);

        Geometry();
        await Frames();
        Input.InsertText("\n");
        await Frames();
        Same("Next goes to the next field", "", All);
        Same("which holds an email address", "email", Said(View, "textContentType"));
        Same("with the keyboard for one", (nint)(long)UIKeyboardType.EmailAddress, Trait("keyboardType"));
        int beside = (View.InputAssistantItem?.LeadingBarButtonGroups?.Length ?? 0) + (View.InputAssistantItem?.TrailingBarButtonGroups?.Length ?? 0);
        That("and what an iPad puts beside a keyboard", beside > 0, beside);

        await Focus("Password");
        That("a password is said to be secret", Trait("isSecureTextEntry") != 0);
        Input.InsertText("tide");
        That("a password isn't copied", !Offers(View, "copy:"));
        await Focus("Amount");
        Same("an amount has digits and a decimal separator", (nint)(long)UIKeyboardType.DecimalPad, Trait("keyboardType"));

        await Moves();
        await Keys();
        await Lines();
        await Menu();
        await ReadOnly();
        await PutAway();
    }

    static async Task Focus(string label)
    {
        if (Elements().LastOrDefault(e => Said(e, "accessibilityLabel") == label) is not { } field)
        {
            That($"there is a field named {label}", false, string.Join(", ", Elements().Select(static e => Said(e, "accessibilityLabel"))));
            return;
        }

        That($"{label} takes a double tap", Is(field, "accessibilityActivate"));
        await Task.Delay(500);
    }

    static void Geometry()
    {
        bool onward = true, there = true;
        nfloat x = -1;
        for (int i = 0; i <= All.Length; i++)
        {
            var caret = Input.GetCaretRectForPosition(At(i));
            onward &= caret.X > x && caret.Height > 10;
            x = caret.X;
            there &= Of(Input.GetTextRange(Input.BeginningOfDocument, Input.GetClosestPositionToPoint(new CGPoint(caret.X + 0.5, caret.GetMidY()))!)).End == i;
        }

        That("the caret moves on with each character", onward);
        That("a point over a caret is its place", there);
        That("the caret is inside the view", View.Bounds.Contains(Input.GetCaretRectForPosition(At(1))), $"{Input.GetCaretRectForPosition(At(1))} in {View.Bounds}");
        That("a range has rectangles", Input.GetSelectionRects(Between(1, 4)) is { Length: 1 } r && r[0].Rect.Width > 5);
    }

    /// <summary>Where UIKit drew something of its own in the view, by a part of its class's name.</summary>
    static CGRect Drawn(string name) => View.Subviews.FirstOrDefault(v => v.Class.Name!.Contains(name, StringComparison.Ordinal) && !v.Hidden)?.Frame ?? default;

    static void CaretIsDrawn(string what, int index)
    {
        CGRect should = Input.GetCaretRectForPosition(At(index)), drawn = Drawn("CursorView");
        That(what, Math.Abs(should.X - drawn.X) < 1.5 && Math.Abs(should.GetMidY() - drawn.GetMidY()) < 1.5, $"{drawn}, and the text says {should}");
    }

    /// <summary>What UIKit draws goes along when the characters are drawn elsewhere though the text is the same.</summary>
    static async Task Moves()
    {
        await Focus("Password");
        await Frames();
        TypeInFramework("WWWW");
        await Frames();
        Same("a longer password", 8, All.Length);
        CaretIsDrawn("the caret is after a masked password", 8);
        var masked = Drawn("CursorView");
        Focused.Revealed(true);
        await Frames();
        CaretIsDrawn("and after it once it is shown", 8);
        That("which is elsewhere", Math.Abs(masked.X - Drawn("CursorView").X) > 2, $"{masked} and {Drawn("CursorView")}");
        Focused.Revealed(false);
        await Frames();
        CaretIsDrawn("and masked again", 8);

        await Focus("Formatted");
        string text = All;
        Focused.Select(20, 20);
        await Frames();
        CaretIsDrawn("the caret is in the formatted text", 20);
        Focused.Formatting.SetText(text, [new FormatRun(0, 12, new TextFormat(Size: 26))]);
        await Frames();
        CaretIsDrawn("and still is once the words before it are larger", 20);
        Focused.Select(4, 20);
        await Frames();
        var chosen = Drawn("Highlight");
        Focused.Formatting.SetText(text, []);
        await Frames();
        Same("the selection stays", (4, 20), Selected);
        if (!OperatingSystem.IsIOSVersionAtLeast(17))
        {
            return;
        }

        var rect = Input.GetSelectionRects(Input.SelectedTextRange!)[0].Rect;
        var lit = Runtime.GetINativeObject<IUITextSelectionHighlightView>(View.Subviews.First(static v => v.Class.Name!.Contains("Highlight", StringComparison.Ordinal)).Handle, false)!.SelectionRects;
        That("and the highlight goes to its new place", lit.Length > 0 && Math.Abs(lit[0].Rect.Width - rect.Width) < 1.5 && Math.Abs(lit[0].Rect.Y - rect.Y) < 1.5,
            $"{(lit.Length > 0 ? lit[0].Rect : chosen)}, and the text says {rect}");
    }

    /// <summary>A hardware keyboard's keys: Enter comes as a key first and then as text, again and again while it is held, and the framework moves the caret itself with some.</summary>
    static async Task Keys()
    {
        await Focus("Message");
        Input.InsertText("Hi");
        Press(View, UIKeyboardHidUsage.KeyboardReturnOrEnter, UIKeyModifierFlags.Shift);
        for (int i = 0; i < 3; i++)
        {
            Input.InsertText("\n");
        }

        Press(View, UIKeyboardHidUsage.KeyboardReturnOrEnter, UIKeyModifierFlags.Shift, "Ended");
        await Frames();
        Same("Shift+Enter held down goes on starting lines", "Hi\n\n\n", All);
        That("and sends nothing", Element("Sent") == null);
        Press(View, UIKeyboardHidUsage.KeyboardReturnOrEnter, UIKeyModifierFlags.Shift);
        Press(View, UIKeyboardHidUsage.KeyboardReturnOrEnter, UIKeyModifierFlags.Shift, "Ended");
        Input.InsertText("\n");
        await Frames();
        That("nor when the key is up before its text comes", All == "Hi\n\n\n\n" && Element("Sent") == null, All);
        Press(View, UIKeyboardHidUsage.KeyboardReturnOrEnter, UIKeyModifierFlags.Shift);
        Input.InsertText("\n");
        Press(View, UIKeyboardHidUsage.KeyboardReturnOrEnter, UIKeyModifierFlags.Shift, "Cancelled");
        Input.InsertText("\n");
        await Frames();
        That("Return on the screen after that has nothing held with it", All == "Hi\n\n\n\n\n" && Element("Sent") != null, All);

        await Focus("Notes");
        var tokenizer = Runtime.GetNSObject<UITextInputStringTokenizer>(((NSObject)Input.WeakTokenizer).Handle)!;
        int end = Of(tokenizer.GetRangeEnclosingPosition(At(5), UITextGranularity.Line, (UITextDirection)0)).End;
        CGRect first = Input.GetCaretRectForPosition(At(5)), second = Input.GetCaretRectForPosition(At(end + 3));
        That("the text's first line wraps", second.Y > first.Y);
        Input.GetClosestPositionToPoint(new CGPoint(1, second.GetMidY()));
        Focused.Select(5, 5);
        await Frames();
        Strike(UIKeyboardHidUsage.KeyboardEnd);
        await Frames();
        Same("End goes to where the line wraps", (end, end), Selected);
        CaretIsDrawn("where UIKit draws the caret", end);
        That("on the line that ends there", Math.Abs(Drawn("CursorView").GetMidY() - first.GetMidY()) < 2, $"{Drawn("CursorView")}, the line is at {first}");
        Input.GetClosestPositionToPoint(new CGPoint(View.Bounds.Right - 1, first.GetMidY()));
        Focused.Select(end + 3, end + 3);
        await Frames();
        Strike(UIKeyboardHidUsage.KeyboardHome);
        await Frames();
        Same("Home on the next line has the same index", (end, end), Selected);
        That("and shows there", Math.Abs(Drawn("CursorView").GetMidY() - second.GetMidY()) < 2, $"{Drawn("CursorView")}, the line is at {second}");
    }

    static void Strike(UIKeyboardHidUsage key)
    {
        Press(View, key);
        Press(View, key, how: "Ended");
    }

    /// <summary>
    /// What a person does many times a second leaves nothing for the garbage collector, on UIKit's side of the text either. This
    /// comes before anything asks for what assistive technology reads, which is kept up to date from then on.
    /// </summary>
    static async Task Costs()
    {
        TextPage.Formatted.Focus();
        await Task.Delay(500);
        var view = View.Handle;
        using var letter = new NSString("a");
        IntPtr insert = Selector.GetHandle("insertText:"), erase = Selector.GetHandle("deleteBackward"), rectsFor = Selector.GetHandle("selectionRectsForRange:"),
            textIn = Selector.GetHandle("textInRange:"), select = Selector.GetHandle("setSelectedTextRange:"), move = Selector.GetHandle("updateFloatingCursorAtPoint:"),
            type = Selector.GetHandle("textContentType"), can = Selector.GetHandle("canPerformAction:withSender:"), copy = Selector.GetHandle("copy:");
        Free("typing a letter and deleting it", i =>
        {
            Call(view, i % 2 == 0 ? insert : erase, letter.Handle);
            Window.Draw();
        });
        var page = Focused;
        while (page.Parent is { IsAlive: true } parent && page.ContentSize.Height <= page.Layout.Height + 1)
        {
            page = parent;
        }

        float at = page.ScrollOffset.Y;
        Free("scrolling a field that has the focus, and the paste buttons", i =>
        {
            page.ScrollOffset = new Point(0, i % 2 == 0 ? 3 : 0);
            Window.Draw();
        });
        page.ScrollOffset = new Point(0, at);
        await Frames();
        using UITextRange some = Between(2, 40), few = Between(3, 9);
        Free("selecting", i =>
        {
            Call(view, select, i % 2 == 0 ? some.Handle : few.Handle);
            Window.Draw();
        });
        Free("asking what covers a range", _ => Get(view, rectsFor, some.Handle));
        Free("reading a range", _ => Get(view, textIn, some.Handle));
        Free("asking what the text is and what the menu offers", _ =>
        {
            Get(view, type, 0);
            Get(view, can, copy);
        });
        var from = Input.GetCaretRectForPosition(At(20));
        Input.BeginFloatingCursor(new CGPoint(from.X, from.GetMidY()));
        Free("moving the space bar's caret", i =>
        {
            Call(view, move, new Spot(from.X + (i % 2 * 30), from.GetMidY()));
            Window.Draw();
        });
        Input.EndFloatingCursor();
        Window.ClearFocus();
        await Frames();
    }

    static async Task Lines()
    {
        await Focus("Notes");
        string text = All;
        That("a text area's text is there", text.StartsWith("The harbour master's letter", StringComparison.Ordinal));
        Same("Return starts a new line", (nint)0, Trait("returnKeyType"));
        var tokenizer = Input.WeakTokenizer as UITextInputStringTokenizer ?? Runtime.GetNSObject<UITextInputStringTokenizer>(((NSObject)Input.WeakTokenizer).Handle)!;
        var word = Of(tokenizer.GetRangeEnclosingPosition(At(5), UITextGranularity.Word, (UITextDirection)0));
        Same("a word", "harbour", text[word.Start..word.End]);
        var line = Of(tokenizer.GetRangeEnclosingPosition(At(5), UITextGranularity.Line, (UITextDirection)0));
        That("a line is as it wraps", line.Start == 0 && line.End is > 20 and < 60, line);
        var paragraph = Of(tokenizer.GetRangeEnclosingPosition(At(5), UITextGranularity.Paragraph, (UITextDirection)0));
        That("a paragraph is all its lines", paragraph.Start == 0 && paragraph.End >= text.IndexOf('\n'), paragraph);
        var down = Input.GetPosition(At(5), UITextLayoutDirection.Down, 1)!;
        var under = Input.GetCaretRectForPosition(down);
        var over = Input.GetCaretRectForPosition(At(5));
        That("down is a line down", under.Y > over.Y && Math.Abs(under.X - over.X) < 12, $"{over} to {under}");

        Input.SelectedTextRange = Between(5, 120);
        await Frames();
        Same("a selection over some lines", (5, 120), Selected);
        var rects = Input.GetSelectionRects(Input.SelectedTextRange!);
        That("has a rectangle for each", rects.Length >= 3 && rects.Count(static r => r.ContainsStart) == 1 && rects.Count(static r => r.ContainsEnd) == 1, rects.Length);
        Input.SelectedTextRange = Between(0, 0);
        await Task.Delay(400);
        var was = View.Bounds.Y;
        Input.SelectedTextRange = Between(text.Length, text.Length);
        await Task.Delay(400);
        That("moving to the end scrolls the text, and the view with it", View.Bounds.Y > was, $"{was} to {View.Bounds.Y}");
        That("the caret there is in the view", View.Bounds.Contains(Input.GetCaretRectForPosition(At(text.Length))), $"{Input.GetCaretRectForPosition(At(text.Length))} in {View.Bounds}");
        await Floats();
        Input.EndFloatingCursor();
        That("the space bar's caret goes with the finger", Selected.End < text.Length - 20, Selected);
        Input.SelectedTextRange = Between(text.Length, text.Length);
        await Frames();
        Input.InsertText("\n");
        Input.InsertText("End");
        Same("typing a new line", text + "\nEnd", All);
        for (int i = 0; i < 4; i++)
        {
            Input.DeleteBackward();
        }

        Same("and deleting it", text, All);
    }

    static async Task Menu()
    {
        Input.SelectedTextRange = Between(4, 11);
        await Frames();
        That("a selection can be cut, copied and deleted", Offers(View, "cut:") && Offers(View, "copy:") && Offers(View, "delete:"));
        Do(View, "copy:");
        await Frames();
        Same("copying", "harbour", UIPasteboard.General.String);
        That("and pasted over", Offers(View, "paste:"));
        That("a plain field has no bold", !Offers(View, "toggleBoldface:"));
        string text = All;
        Input.SelectedTextRange = Between(0, 0);
        await Frames();
        That("with nothing selected there is no Copy", !Offers(View, "copy:") && Offers(View, "selectAll:"));
        Do(View, "paste:");
        await Frames();
        Same("pasting", "harbour" + text, All);
        await Focus("Formatted");
        Input.SelectedTextRange = Between(0, 4);
        await Frames();
        That("formatted text has bold", Offers(View, "toggleBoldface:"));
        Do(View, "toggleBoldface:");
        await Frames();
    }

    static async Task ReadOnly()
    {
        That("text to read is found by its name", Element("Letter") != null);
        await Choose();
        That("a finger held on text to read chooses a word", Input.TextInRange(Input.SelectedTextRange!) is { Length: > 0 } word && !word.Contains(' '), Input.TextInRange(Input.SelectedTextRange!));
        That("which can be copied, not changed", Offers(View, "copy:") && Offers(View, "selectAll:") && !Offers(View, "cut:") && !Offers(View, "paste:"));
        That("with no keyboard", View.InputView is { } none && none.Frame.Height == 0);
        Do(View, "selectAll:");
        await Frames();
        Do(View, "copy:");
        await Frames();
        That("all of it is copied", UIPasteboard.General.String == All && All.EndsWith("has no rope.", StringComparison.Ordinal));
    }

    /// <summary>What a press on the system's paste buttons does, but for the press, which iOS takes from a finger alone.</summary>
    static async Task PasteButtons()
    {
        var buttons = Views("UIPasteControl").OrderBy(static b => b.Superview!.Frame.X).ToList();
        Same("the system's paste buttons are there", 2, buttons.Count);
        That("they lie over their nodes", buttons[0].Superview!.Frame is { Width: var w, Height: var h } && w == 120 && h == 44, buttons[0].Superview!.Frame);
        for (int i = 0; i < 20 && string.IsNullOrEmpty(Said(buttons[0], "accessibilityLabel")); i++)
        {
            await Frames();
        }

        Same("assistive technology finds each once", 2, Elements().Count(static e => Said(e, "accessibilityLabel")?.StartsWith("Paste", StringComparison.Ordinal) == true));
        var words = new NSItemProvider(new NSString("Meet at the lock 🚤"));
        That("only the one for text can paste text", Takes(buttons[0], words) && !Takes(buttons[1], words));
        Hand(buttons[0], words);
        await Task.Delay(500);
        That("text is handed over", Element("Pasted Meet at the lock 🚤") != null);
        using var picture = new UIGraphicsImageRenderer(new CGSize(8, 8)).CreateImage(static c => { UIColor.Red.SetFill(); c.FillRect(new CGRect(0, 0, 8, 8)); });
        using var png = picture.AsPNG()!;
        var provider = new NSItemProvider();
        provider.RegisterDataRepresentation("public.png", NSItemProviderRepresentationVisibility.All, done => { done(png, null!); return new NSProgress(); });
        Hand(buttons[1], provider);
        await Task.Delay(500);
        That("so is a picture", Element($"Pasted a picture of {png.Length} bytes") != null);
        Hand(buttons[1], words);
        await Task.Delay(300);
        That("what a button doesn't take isn't", Element($"Pasted a picture of {png.Length} bytes") != null);
    }

    static bool Takes(UIView button, NSItemProvider provider) =>
        Is(button.ValueForKey(new NSString("target"))!, "canPasteItemProviders:", NSArray.FromNSObjects(provider));

    static void Hand(UIView to, NSItemProvider provider) =>
        to.ValueForKey(new NSString("target"))!.PerformSelector(new Selector("pasteItemProviders:"), NSArray.FromNSObjects(provider), 0);

    /// <summary>A finger on the space bar moves the caret up and to the left.</summary>
    static async Task Floats()
    {
        var from = Input.GetCaretRectForPosition(At(All.Length));
        var at = new CGPoint(from.GetMidX(), from.GetMidY());
        Input.BeginFloatingCursor(at);
        for (int i = 0; i < 10; i++)
        {
            at = new CGPoint(at.X - 9, at.Y - 5.4);
            Input.UpdateFloatingCursor(at);
            await Task.Delay(16);
        }
    }

    static async Task Choose()
    {
        await Visit(Element("Letter")!);
        var at = Frame(Element("Letter"));
        await Hold(new CGPoint(at.X + 60, at.Y + 9), 800);
        await Task.Delay(500);
    }

    static async Task PutAway()
    {
        View.ResignFirstResponder();
        await Task.Delay(400);
        That("putting the keyboard away takes the focus", View is { Hidden: true, IsFirstResponder: false });
    }
}
