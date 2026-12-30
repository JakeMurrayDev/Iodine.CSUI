using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>What UIKit asks of the view over the text: <c>UITextInput</c>, its traits, the edit menu's actions and a hardware keyboard's keys.</summary>
internal sealed unsafe partial class UIKitTextInput
{
    /// <summary><c>UITextLayoutDirection</c>, whose first two values are <c>UITextStorageDirection</c>'s.</summary>
    const nint Forward = 0, Backward = 1, Right = 2, Left = 3, Up = 4;

    /// <summary>How wide UIKit's caret is, and how far from a handle a finger still takes it, in points.</summary>
    const double CaretWidth = 2, HandleReach = 22;

    /// <summary>Text no longer than this, as anything typed is, is read into the stack.</summary>
    const int Short = 256;

    HeldEnter _enter;

    static UIKitTextInput? Of(IntPtr view)
    {
        foreach (var t in s_all)
        {
            if (t._view == view)
            {
                return t;
            }
        }

        return null;
    }

    static ITextInputClient? ClientOf(IntPtr view) => Of(view)?._client;

    static IntPtr Position(int index) => UIKit.Autorelease(AccessKit.TextPositionNew((nuint)index));

    static IntPtr Range(int start, int end) => UIKit.Autorelease(AccessKit.TextRangeNew((nuint)start, (nuint)end));

    /// <summary>The index of a position, in the text as it is now, or -1 for nil. UIKit keeps some across an edit.</summary>
    static int Index(ITextInputClient client, IntPtr position)
    {
        nuint index;
        return position != 0 && AccessKit.TextPositionIndex(position, &index) != 0 ? (int)Math.Min(index, (nuint)client.Length) : -1;
    }

    static bool Range(ITextInputClient client, IntPtr range, out int start, out int end)
    {
        nuint from, to;
        if (range == 0 || AccessKit.TextRangeOf(range, &from, &to) == 0)
        {
            (start, end) = (0, 0);
            return false;
        }

        var length = (nuint)client.Length;
        (start, end) = ((int)Math.Min(from, length), (int)Math.Min(to, length));
        return true;
    }

    /// <summary>A place UIKit names by its index alone: the one just given for a point, or else the caret's own, says which line it is on.</summary>
    TextSpot Spot(int index) => _pointed.Index == index ? _pointed : new TextSpot(index, _client!.Upstream && _client.Selection.Caret == index);

    UIKit.Rect Caret(TextSpot at)
    {
        var r = UIKit.Rect.Of(_client!.CaretAt(at), _points);
        return new(r.X, r.Y, CaretWidth, r.Height);
    }

    static IntPtr ViewClass() => ObjC.DefineClass("UIView", "IodineTextInputView", static cls =>
    {
        ObjC.AddProtocol(cls, ObjC.Protocol("UITextInput"));
        ObjC.AddMethod(cls, "canBecomeFirstResponder", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&CanBecomeFirstResponder, "B@:");
        ObjC.AddMethod(cls, "resignFirstResponder", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&ResignFirstResponder, "B@:");
        ObjC.AddMethod(cls, "inputView", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&InputView, "@@:");
        ObjC.AddMethod(cls, "inputAssistantItem", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&InputAssistantItem, "@@:");
        ObjC.AddMethod(cls, "undoManager", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&UndoManager, "@@:");
        ObjC.AddMethod(cls, "pointInside:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, IntPtr, byte>)&PointInside, "B@:{CGPoint=dd}@");
        ObjC.AddMethod(cls, "pressesBegan:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&PressesBegan, "v@:@@");
        ObjC.AddMethod(cls, "pressesEnded:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&PressesEnded, "v@:@@");
        ObjC.AddMethod(cls, "pressesCancelled:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&PressesEnded, "v@:@@");
        ObjC.AddMethod(cls, "accessibilityValue", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&AccessibilityValue, "@@:");
        ObjC.AddMethod(cls, "accessibilityElementDidBecomeFocused", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&AccessibilityFocused, "v@:");

        ObjC.AddMethod(cls, "hasText", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&HasText, "B@:");
        ObjC.AddMethod(cls, "insertText:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&InsertText, "v@:@");
        ObjC.AddMethod(cls, "deleteBackward", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&DeleteBackward, "v@:");
        ObjC.AddMethod(cls, "isEditable", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&IsEditable, "B@:");
        ObjC.AddMethod(cls, "textInRange:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr>)&TextInRange, "@@:@");
        ObjC.AddMethod(cls, "replaceRange:withText:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&ReplaceRange, "v@:@@");
        ObjC.AddMethod(cls, "selectedTextRange", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&SelectedTextRange, "@@:");
        ObjC.AddMethod(cls, "setSelectedTextRange:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&SetSelectedTextRange, "v@:@");
        ObjC.AddMethod(cls, "markedTextRange", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&MarkedTextRange, "@@:");
        ObjC.AddMethod(cls, "markedTextStyle", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&MarkedTextStyle, "@@:");
        ObjC.AddMethod(cls, "setMarkedTextStyle:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&SetMarkedTextStyle, "v@:@");
        ObjC.AddMethod(cls, "setMarkedText:selectedRange:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, nint, void>)&SetMarkedText, "v@:@{_NSRange=QQ}");
        ObjC.AddMethod(cls, "unmarkText", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&UnmarkText, "v@:");
        ObjC.AddMethod(cls, "beginningOfDocument", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&BeginningOfDocument, "@@:");
        ObjC.AddMethod(cls, "endOfDocument", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&EndOfDocument, "@@:");
        ObjC.AddMethod(cls, "textRangeFromPosition:toPosition:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&TextRange, "@@:@@");
        ObjC.AddMethod(cls, "positionFromPosition:offset:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, IntPtr>)&PositionByOffset, "@@:@q");
        ObjC.AddMethod(cls, "positionFromPosition:inDirection:offset:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, nint, IntPtr>)&PositionInDirection, "@@:@qq");
        ObjC.AddMethod(cls, "comparePosition:toPosition:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, nint>)&ComparePosition, "q@:@@");
        ObjC.AddMethod(cls, "offsetFromPosition:toPosition:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, nint>)&OffsetFromPosition, "q@:@@");
        ObjC.AddMethod(cls, "inputDelegate", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&InputDelegate, "@@:");
        ObjC.AddMethod(cls, "setInputDelegate:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&SetInputDelegate, "v@:@");
        ObjC.AddMethod(cls, "tokenizer", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&Tokenizer, "@@:");
        ObjC.AddMethod(cls, "positionWithinRange:farthestInDirection:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, IntPtr>)&FarthestPosition, "@@:@q");
        ObjC.AddMethod(cls, "characterRangeByExtendingPosition:inDirection:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, IntPtr>)&ExtendPosition, "@@:@q");
        ObjC.AddMethod(cls, "baseWritingDirectionForPosition:inDirection:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, nint>)&WritingDirection, "q@:@q");
        ObjC.AddMethod(cls, "setBaseWritingDirection:forRange:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint, IntPtr, void>)&SetWritingDirection, "v@:q@");
        ObjC.AddMethod(cls, "firstRectForRange:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, UIKit.Rect>)&FirstRect, "{CGRect={CGPoint=dd}{CGSize=dd}}@:@");
        ObjC.AddMethod(cls, "caretRectForPosition:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, UIKit.Rect>)&CaretRect, "{CGRect={CGPoint=dd}{CGSize=dd}}@:@");
        ObjC.AddMethod(cls, "selectionRectsForRange:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr>)&SelectionRects, "@@:@");
        ObjC.AddMethod(cls, "closestPositionToPoint:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, IntPtr>)&ClosestPosition, "@@:{CGPoint=dd}");
        ObjC.AddMethod(cls, "closestPositionToPoint:withinRange:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, IntPtr, IntPtr>)&ClosestPositionWithin, "@@:{CGPoint=dd}@");
        ObjC.AddMethod(cls, "characterRangeAtPoint:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, IntPtr>)&CharacterRange, "@@:{CGPoint=dd}");

        ObjC.AddMethod(cls, "autocapitalizationType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&Capitalization, "q@:");
        ObjC.AddMethod(cls, "autocorrectionType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&Correction, "q@:");
        ObjC.AddMethod(cls, "spellCheckingType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&Correction, "q@:");
        ObjC.AddMethod(cls, "smartQuotesType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&Correction, "q@:");
        ObjC.AddMethod(cls, "smartDashesType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&Correction, "q@:");
        ObjC.AddMethod(cls, "inlinePredictionType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&Prediction, "q@:");
        ObjC.AddMethod(cls, "keyboardType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&Keyboard, "q@:");
        ObjC.AddMethod(cls, "returnKeyType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&Return, "q@:");
        ObjC.AddMethod(cls, "isSecureTextEntry", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&Secure, "B@:");
        ObjC.AddMethod(cls, "textContentType", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&ContentType, "@@:");

        ObjC.AddMethod(cls, "canPerformAction:withSender:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, byte>)&CanPerform, "B@::@");
        foreach (var (name, _) in s_commands)
        {
            ObjC.AddMethod(cls, name, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Perform, "v@:@");
        }

        AddFloatingCaret(cls);
        ObjC.AddMethod(cls, "paste:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Paste, "v@:@");
    });

    static readonly (string Name, TextClientCommand Command)[] s_commands =
    [
        ("cut:", TextClientCommand.Cut), ("copy:", TextClientCommand.Copy), ("select:", TextClientCommand.SelectWord), ("selectAll:", TextClientCommand.SelectAll),
        ("delete:", TextClientCommand.Delete), ("toggleBoldface:", TextClientCommand.Bold), ("toggleItalics:", TextClientCommand.Italic),
        ("toggleUnderline:", TextClientCommand.Underline),
    ];

    static readonly IntPtr[] s_commandSelectors = [.. s_commands.Select(static c => ObjC.Selector(c.Name))];
    static readonly IntPtr s_paste = ObjC.Selector("paste:"), s_allObjects = ObjC.Selector("allObjects"), s_count = ObjC.Selector("count"),
        s_objectAtIndex = ObjC.Selector("objectAtIndex:"), s_key = ObjC.Selector("key"), s_keyCode = ObjC.Selector("keyCode"),
        s_modifierFlags = ObjC.Selector("modifierFlags"), s_nextResponder = ObjC.Selector("nextResponder"),
        s_isFocused = ObjC.Selector("accessibilityElementIsFocused"), s_hasStrings = ObjC.Selector("hasStrings"),
        s_generalPasteboard = ObjC.Selector("generalPasteboard");

    static readonly IntPtr s_uiView = ObjC.Class("UIView"), s_uiPasteboard = ObjC.Class("UIPasteboard");

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte CanBecomeFirstResponder(IntPtr self, IntPtr cmd)
    {
        try { return ClientOf(self) != null ? (byte)1 : (byte)0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte ResignFirstResponder(IntPtr self, IntPtr cmd)
    {
        try
        {
            bool had = ObjC.GetBool(self, s_isFirstResponder) != 0;
            bool gone = UIKit.Yes(UIKit.Above(self, s_uiView, cmd));
            if (had && gone)
            {
                Of(self)?.Resigned();
            }

            return gone ? (byte)1 : (byte)0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 1; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr InputView(IntPtr self, IntPtr cmd)
    {
        try { return Of(self) is { _client.Keyboard: false } t ? t._noKeyboard : 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    /// <summary>What an iPad puts beside a keyboard or, without one, in a corner of the screen: the microphone and buttons to undo and paste. Where no keyboard comes, a menu's say, none of it does.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr InputAssistantItem(IntPtr self, IntPtr cmd)
    {
        try { return Of(self) is { _client.Keyboard: false } t ? t._noShortcuts : UIKit.Above(self, s_uiView, cmd); }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr UndoManager(IntPtr self, IntPtr cmd)
    {
        try { return Of(self) is { _kind: TextClientKind.Editable } t ? t._undo : 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    /// <summary>
    /// Whether a touch is the text's: on the field, or by one of the handles, which reach out of it. UIKit's own handling of a
    /// touch that isn't for the text goes on to the view behind, and so to the framework.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte PointInside(IntPtr self, IntPtr cmd, ObjC.CGPoint at, IntPtr uiEvent)
    {
        try
        {
            if (Of(self) is not { _client: { } client } t)
            {
                return 0;
            }

            var field = t._place.Field;
            double k = t._points;
            if (at.X >= field.X * k && at.X < field.Right * k && at.Y >= field.Y * k && at.Y < field.Bottom * k)
            {
                return 1;
            }

            var (anchor, caret) = client.Selection;
            return anchor != caret && (t.Near(anchor, at) || t.Near(caret, at)) ? (byte)1 : (byte)0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    bool Near(int index, ObjC.CGPoint at)
    {
        var r = Caret(Spot(index));
        return Math.Abs(at.X - r.X) <= HandleReach && at.Y >= r.Y - HandleReach && at.Y <= r.Y + r.Height + HandleReach;
    }

    /// <summary>
    /// A hardware keyboard's keys. The framework hears each first, as it does on a desktop, unless the text would take it for
    /// itself: those are UIKit's, which repeats them, knows the person's own shortcuts, and pastes without asking. What nobody
    /// took goes on, and comes back as text.
    /// </summary>
    /// <remarks>They go on past SDL's view, which stops them there, as no text of its own is being typed.</remarks>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void PressesBegan(IntPtr self, IntPtr cmd, IntPtr presses, IntPtr uiEvent)
    {
        try
        {
            if (Of(self) is not { } t)
            {
                return;
            }

            bool taken = false;
            var all = ObjC.Send(presses, s_allObjects);
            for (nint i = 0, n = ObjC.GetInt(all, s_count); i < n; i++)
            {
                if (ObjC.Send(ObjC.SendInt(all, s_objectAtIndex, i), s_key) is var key and not 0)
                {
                    taken |= t.Pressed((int)ObjC.GetInt(key, s_keyCode), ModifiersOf(ObjC.GetInt(key, s_modifierFlags)));
                }
            }

            if (!taken)
            {
                ObjC.Send(ObjC.Send(t._root, s_nextResponder), cmd, presses, uiEvent);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>Keys came up, or the system took them for itself, as it does with a shortcut of its own: they are held no longer either way.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void PressesEnded(IntPtr self, IntPtr cmd, IntPtr presses, IntPtr uiEvent)
    {
        try
        {
            if (Of(self) is not { } t)
            {
                return;
            }

            var all = ObjC.Send(presses, s_allObjects);
            for (nint i = 0, n = ObjC.GetInt(all, s_count); i < n; i++)
            {
                if (ObjC.Send(ObjC.SendInt(all, s_objectAtIndex, i), s_key) is var pressed and not 0)
                {
                    t.Released(SdlInput.MapScancode((SDL.SDL_Scancode)ObjC.GetInt(pressed, s_keyCode)), ModifiersOf(ObjC.GetInt(pressed, s_modifierFlags)));
                }
            }

            ObjC.Send(ObjC.Send(t._root, s_nextResponder), cmd, presses, uiEvent);
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    void Released(Key key, Modifiers modifiers)
    {
        if (key == Key.Enter)
        {
            _enter.Up();
        }

        if (_client is { } client)
        {
            client.KeyUp(key, modifiers);
            Changed();
        }
    }

    /// <summary>Gives a key to the framework, if it is its to have. Returns whether UIKit is not to.</summary>
    /// <param name="usage">The key's HID usage, which SDL's scancodes are.</param>
    /// <param name="modifiers">What is held with it.</param>
    bool Pressed(int usage, Modifiers modifiers)
    {
        if (_client is not { } client)
        {
            return false;
        }

        if (_echo.Heard(usage))
        {
            return true;
        }

        var key = SdlInput.MapScancode((SDL.SDL_Scancode)usage);
        if (client.Marked != null)
        {
            return false;
        }

        const Modifiers Commands = Modifiers.Super | Modifiers.Control;
        switch (key)
        {
            case Key.Enter when (modifiers & Commands) == 0:
                _enter.Down(modifiers);
                return false;
            case Key.Left or Key.Right or Key.Up or Key.Down or Key.Backspace when client.Edits(key, modifiers):
            case Key.A or Key.C or Key.X or Key.V or Key.Z when (modifiers & Commands) != 0 && client.Edits(key, modifiers):
                return false;
        }

        bool taken = client.KeyDown(key, modifiers, repeat: false);
        _pointed = s_nowhere;
        Changed();
        return taken;
    }

    static Modifiers ModifiersOf(nint flags)
    {
        const nint Shift = 1 << 17, Control = 1 << 18, Alternate = 1 << 19, Command = 1 << 20;
        return ((flags & Shift) != 0 ? Modifiers.Shift : 0) | ((flags & Control) != 0 ? Modifiers.Control : 0)
            | ((flags & Alternate) != 0 ? Modifiers.Alt : 0) | ((flags & Command) != 0 ? Modifiers.Super : 0);
    }

    /// <summary>What assistive technology reads while the text is edited. A password's is a mark for each code unit, as AccessKit asks.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr AccessibilityValue(IntPtr self, IntPtr cmd)
    {
        try
        {
            if (ClientOf(self) is not { } client)
            {
                return 0;
            }

            int length = client.Length;
            if (!client.Secret)
            {
                return UIKit.String(client.Text(0, length));
            }

            Span<char> marks = length <= Short ? stackalloc char[length] : new char[length];
            marks.Fill('•');
            return UIKit.String(marks);
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void AccessibilityFocused(IntPtr self, IntPtr cmd)
    {
        try
        {
            if (ObjC.GetBool(self, s_isFocused) != 0)
            {
                Of(self)?._window.Accessibility?.RedirectFocus();
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte HasText(IntPtr self, IntPtr cmd)
    {
        try { return ClientOf(self) is { } client && (client.Kind == TextClientKind.Keys || client.Length > 0) ? (byte)1 : (byte)0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void InsertText(IntPtr self, IntPtr cmd, IntPtr text)
    {
        try
        {
            if (Of(self) is not { _telling: false, _client: { Kind: not TextClientKind.Selectable } client } t)
            {
                return;
            }

            int count = UIKit.Length(text);
            Span<char> typed = count <= Short ? stackalloc char[count] : new char[count];
            UIKit.Read(text, typed);
            var (anchor, caret) = client.Selection;
            var (start, end) = client.Marked ?? (Math.Min(anchor, caret), Math.Max(anchor, caret));
            int length = client.Length;
            if (typed is "\n" && client.Marked == null)
            {
                client.Return(t._enter.Typed(out bool repeat), repeat);
            }
            else
            {
                client.Insert(typed);
            }

            t.Made(t.Holds(length, start, end, typed));
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>Whether the text is what putting <paramref name="text"/> in place of what was between two indexes makes of it.</summary>
    bool Holds(int before, int start, int end, ReadOnlySpan<char> text) =>
        _client is { } client && client.Length == before - (end - start) + text.Length && client.Selection == (start + text.Length, start + text.Length)
        && client.Text(start, start + text.Length).SequenceEqual(text);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void DeleteBackward(IntPtr self, IntPtr cmd)
    {
        try
        {
            if (Of(self) is not { _telling: false, _client: { Kind: not TextClientKind.Selectable } client } t)
            {
                return;
            }

            if (client.Marked is var (start, end))
            {
                string left = client.Text(start, Math.Max(start, client.Step(end, -1))).ToString();
                client.Compose(left, left.Length, 0);
                t.Known();
                t.Changed();
                return;
            }

            var (anchor, caret) = client.Selection;
            int from = anchor != caret ? Math.Min(anchor, caret) : client.Step(caret, -1), length = client.Length;
            client.KeyDown(Key.Backspace, Modifiers.None, repeat: false);
            t.Made(t.Holds(length, from, Math.Max(anchor, caret), ""));
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte IsEditable(IntPtr self, IntPtr cmd)
    {
        try { return ClientOf(self) is { Kind: not TextClientKind.Selectable } ? (byte)1 : (byte)0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr TextInRange(IntPtr self, IntPtr cmd, IntPtr range)
    {
        try { return ClientOf(self) is { } client && Range(client, range, out int start, out int end) ? UIKit.String(client.Text(start, end)) : 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void ReplaceRange(IntPtr self, IntPtr cmd, IntPtr range, IntPtr text)
    {
        try
        {
            if (Of(self) is { _telling: false, _client: { Kind: TextClientKind.Editable } client } t && Range(client, range, out int start, out int end))
            {
                int count = UIKit.Length(text);
                Span<char> by = count <= Short ? stackalloc char[count] : new char[count];
                UIKit.Read(text, by);
                int length = client.Length;
                client.Replace(start, end, by);
                t.Made(t.Holds(length, start, end, by));
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr SelectedTextRange(IntPtr self, IntPtr cmd)
    {
        try
        {
            if (ClientOf(self) is not { } client)
            {
                return 0;
            }

            var (anchor, caret) = client.Selection;
            return Range(Math.Min(anchor, caret), Math.Max(anchor, caret));
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    /// <summary>
    /// UIKit says which characters are selected, and not which end moved. The end that isn't where it was is the one a handle
    /// drags, and the caret, which the text scrolls to.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void SetSelectedTextRange(IntPtr self, IntPtr cmd, IntPtr range)
    {
        try
        {
            if (Of(self) is { _telling: false, _client: { } client } t && Range(client, range, out int start, out int end))
            {
                var (anchor, caret) = client.Selection;
                bool first = start != end && end == Math.Max(anchor, caret) && start != Math.Min(anchor, caret);
                client.Select(first ? end : start, t.Spot(first ? start : end));
                t.Known();
                t.Changed();
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr MarkedTextRange(IntPtr self, IntPtr cmd)
    {
        try { return ClientOf(self)?.Marked is var (start, end) ? Range(start, end) : 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr MarkedTextStyle(IntPtr self, IntPtr cmd) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void SetMarkedTextStyle(IntPtr self, IntPtr cmd, IntPtr style)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void SetMarkedText(IntPtr self, IntPtr cmd, IntPtr text, nint location, nint length)
    {
        try
        {
            if (Of(self) is { _telling: false, _client: { Kind: TextClientKind.Editable } client } t)
            {
                string marked = UIKit.Text(text);
                int start = location == UIKit.NotFound || location < 0 ? marked.Length : (int)Math.Min(location, marked.Length);
                client.Compose(marked, start, (int)Math.Clamp(length, 0, marked.Length - start));
                t.Known();
                t.Changed();
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void UnmarkText(IntPtr self, IntPtr cmd)
    {
        try
        {
            if (Of(self) is { _telling: false, _client: { Marked: var (start, end) } client } t)
            {
                Span<char> kept = end - start <= Short ? stackalloc char[end - start] : new char[end - start];
                client.Text(start, end).CopyTo(kept);
                int length = client.Length;
                client.Keep();
                t.Made(t.Holds(length, start, end, kept));
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr BeginningOfDocument(IntPtr self, IntPtr cmd)
    {
        try { return Position(0); }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr EndOfDocument(IntPtr self, IntPtr cmd)
    {
        try { return Position(ClientOf(self)?.Length ?? 0); }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr TextRange(IntPtr self, IntPtr cmd, IntPtr from, IntPtr to)
    {
        try
        {
            return ClientOf(self) is { } client && Index(client, from) is var a and >= 0 && Index(client, to) is var b and >= 0
                ? Range(Math.Min(a, b), Math.Max(a, b)) : 0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr PositionByOffset(IntPtr self, IntPtr cmd, IntPtr position, nint offset)
    {
        try
        {
            return ClientOf(self) is { } client && Index(client, position) is var from and >= 0 && from + offset is var to && to >= 0 && to <= client.Length
                ? Position((int)to) : 0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr PositionInDirection(IntPtr self, IntPtr cmd, IntPtr position, nint direction, nint offset)
    {
        try
        {
            return Of(self) is { _client: { } client } t && Index(client, position) is var from and >= 0 && t.Toward(from, direction, offset) is var to and >= 0
                ? Position(to) : 0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    /// <summary>The index some characters or lines from another, in the text's order or across the screen, or -1 past either end.</summary>
    int Toward(int from, nint direction, nint offset)
    {
        var client = _client!;
        int by = (int)Math.Clamp(offset, -client.Length, client.Length);
        if (direction >= Up)
        {
            _pointed = client.Below(Spot(from), direction == Up ? -by : by);
            return _pointed.Index;
        }

        bool back = direction == Backward || (direction == Left && !client.RightToLeft(from)) || (direction == Right && client.RightToLeft(from));
        int to = client.Step(from, back ? -by : by);
        return to == from && by != 0 ? -1 : to;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint ComparePosition(IntPtr self, IntPtr cmd, IntPtr position, IntPtr other)
    {
        try { return ClientOf(self) is { } client ? Index(client, position).CompareTo(Index(client, other)) : 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint OffsetFromPosition(IntPtr self, IntPtr cmd, IntPtr from, IntPtr to)
    {
        try { return ClientOf(self) is { } client ? Math.Max(0, Index(client, to)) - Math.Max(0, Index(client, from)) : 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr InputDelegate(IntPtr self, IntPtr cmd)
    {
        try { return Of(self)?._listener ?? 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void SetInputDelegate(IntPtr self, IntPtr cmd, IntPtr listener)
    {
        try
        {
            if (Of(self) is { } t)
            {
                t._listener = listener;
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Tokenizer(IntPtr self, IntPtr cmd)
    {
        try { return Of(self)?._tokenizer ?? 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr FarthestPosition(IntPtr self, IntPtr cmd, IntPtr range, nint direction)
    {
        try
        {
            if (ClientOf(self) is not { } client || !Range(client, range, out int start, out int end))
            {
                return 0;
            }

            bool rightToLeft = client.RightToLeft(start);
            return Position(direction is Up || direction == (rightToLeft ? Right : Left) ? start : end);
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr ExtendPosition(IntPtr self, IntPtr cmd, IntPtr position, nint direction)
    {
        try
        {
            return Of(self) is { _client: { } client } t && Index(client, position) is var from and >= 0 && t.Toward(from, direction, 1) is var to and >= 0
                ? Range(Math.Min(from, to), Math.Max(from, to)) : 0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint WritingDirection(IntPtr self, IntPtr cmd, IntPtr position, nint direction)
    {
        try { return ClientOf(self) is { } client && client.RightToLeft(Math.Max(0, Index(client, position))) ? 1 : 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void SetWritingDirection(IntPtr self, IntPtr cmd, nint direction, IntPtr range)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static UIKit.Rect FirstRect(IntPtr self, IntPtr cmd, IntPtr range)
    {
        try
        {
            if (Of(self) is not { _client: { } client } t || !Range(client, range, out int start, out int end))
            {
                return default;
            }

            t._covered.Clear();
            client.Cover(start, end, t._covered);
            return t._covered.Count > 0 ? UIKit.Rect.Of(t._covered[0], t._points) : t.Caret(t.Spot(start));
        }
        catch (Exception ex) { Platform.Fail(ex); return default; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static UIKit.Rect CaretRect(IntPtr self, IntPtr cmd, IntPtr position)
    {
        try { return Of(self) is { _client: { } client } t ? t.Caret(t.Spot(Math.Max(0, Index(client, position)))) : default; }
        catch (Exception ex) { Platform.Fail(ex); return default; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr SelectionRects(IntPtr self, IntPtr cmd, IntPtr range)
    {
        try
        {
            if (Of(self) is not { _client: { } client } t || !Range(client, range, out int start, out int end))
            {
                return UIKit.Array([]);
            }

            var covered = t._covered;
            covered.Clear();
            client.Cover(start, end, covered);
            nint direction = client.RightToLeft(start) ? 1 : 0;
            int count = covered.Count;
            Span<IntPtr> rects = count <= Short ? stackalloc IntPtr[count] : new IntPtr[count];
            for (int i = 0; i < count; i++)
            {
                rects[i] = SelectionRect(UIKit.Rect.Of(covered[i], t._points), direction, i == 0, i == count - 1);
            }

            return UIKit.Array(rects);
        }
        catch (Exception ex) { Platform.Fail(ex); return UIKit.Array([]); }
    }

    TextSpot At(ObjC.CGPoint at) => _pointed = _client!.At(new Point((float)(at.X / _points), (float)(at.Y / _points)));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr ClosestPosition(IntPtr self, IntPtr cmd, ObjC.CGPoint at)
    {
        try { return Of(self) is { _client: not null } t ? Position(t.At(at).Index) : 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr ClosestPositionWithin(IntPtr self, IntPtr cmd, ObjC.CGPoint at, IntPtr range)
    {
        try
        {
            return Of(self) is not { _client: { } client } t ? 0
                : Range(client, range, out int start, out int end) ? Position(Math.Clamp(t.At(at).Index, start, end))
                : Position(t.At(at).Index);
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr CharacterRange(IntPtr self, IntPtr cmd, ObjC.CGPoint at)
    {
        try
        {
            if (Of(self) is not { _client: { Length: > 0 } client } t)
            {
                return 0;
            }

            int index = t.At(at).Index;
            bool before = index == client.Length || (index > 0 && t.Caret(t.Spot(index)).X > at.X != client.RightToLeft(index));
            return before ? Range(client.Step(index, -1), index) : Range(index, client.Step(index, 1));
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint Capitalization(IntPtr self, IntPtr cmd)
    {
        try
        {
            return Of(self)?._traits.Capitalization switch
            {
                TextCapitalization.Words => 1,
                TextCapitalization.Sentences => 2,
                TextCapitalization.All => 3,
                _ => 0,
            };
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    /// <summary>Corrections, spelling, quotes and dashes: each is left to the person's settings, or turned off or on together.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint Correction(IntPtr self, IntPtr cmd)
    {
        try
        {
            return Of(self)?._traits.Correction switch
            {
                TextCorrection.Off => 1,
                TextCorrection.On => 2,
                _ => 0,
            };
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    /// <summary>Predictions shown in grey after the caret are marked text to UIKit, which only a view of its own draws in grey: they are off.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint Prediction(IntPtr self, IntPtr cmd) => 1;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint Keyboard(IntPtr self, IntPtr cmd)
    {
        try
        {
            return Of(self)?._traits.Keyboard switch
            {
                TextKeyboard.Ascii => 1,
                TextKeyboard.Punctuation => 2,
                TextKeyboard.Url => 3,
                TextKeyboard.Digits => 4,
                TextKeyboard.Phone => 5,
                TextKeyboard.Email => 7,
                TextKeyboard.Decimal => 8,
                TextKeyboard.WebSearch => 10,
                _ => 0,
            };
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint Return(IntPtr self, IntPtr cmd)
    {
        try
        {
            return Of(self)?._traits.ReturnKey switch
            {
                ReturnKey.Go => 1,
                ReturnKey.Join => 3,
                ReturnKey.Next => 4,
                ReturnKey.Route => 5,
                ReturnKey.Search => 6,
                ReturnKey.Send => 7,
                ReturnKey.Done => 9,
                ReturnKey.Continue => 11,
                _ => 0,
            };
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte Secure(IntPtr self, IntPtr cmd)
    {
        try { return Of(self) is { _secret: true } ? (byte)1 : (byte)0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr ContentType(IntPtr self, IntPtr cmd)
    {
        try { return Of(self)?._content ?? 0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    static IntPtr ContentTypeOf(TextContent content) => ConstantOf(content) is { } name ? UIKit.Constant("UITextContentType" + name) : 0;

    static string? ConstantOf(TextContent content) => content switch
    {
        TextContent.Name => "Name",
        TextContent.NamePrefix => "NamePrefix",
        TextContent.GivenName => "GivenName",
        TextContent.MiddleName => "MiddleName",
        TextContent.FamilyName => "FamilyName",
        TextContent.NameSuffix => "NameSuffix",
        TextContent.Nickname => "Nickname",
        TextContent.JobTitle => "JobTitle",
        TextContent.Organization => "OrganizationName",
        TextContent.Email => "EmailAddress",
        TextContent.Phone => "TelephoneNumber",
        TextContent.Url => "URL",
        TextContent.StreetAddress => "FullStreetAddress",
        TextContent.AddressLine1 => "StreetAddressLine1",
        TextContent.AddressLine2 => "StreetAddressLine2",
        TextContent.City => "AddressCity",
        TextContent.State => "AddressState",
        TextContent.PostalCode => "PostalCode",
        TextContent.Country => "CountryName",
        TextContent.Username => "Username",
        TextContent.Password => "Password",
        TextContent.NewPassword => "NewPassword",
        TextContent.OneTimeCode => "OneTimeCode",
        TextContent.CardNumber => "CreditCardNumber",
        TextContent.CardName => "CreditCardName",
        TextContent.CardExpiration => "CreditCardExpiration",
        TextContent.CardSecurityCode => "CreditCardSecurityCode",
        TextContent.Birthdate => "Birthdate",
        _ => null,
    };

    /// <summary>What the edit menu offers. Whether there is text to paste is asked without reading it, which would ask the person.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte CanPerform(IntPtr self, IntPtr cmd, IntPtr action, IntPtr sender)
    {
        try
        {
            if (Of(self) is not { _client: { } client } t)
            {
                return 0;
            }

            if (action == s_paste)
            {
                return t._kind == TextClientKind.Editable && ObjC.GetBool(Pasteboard(), s_hasStrings) != 0 ? (byte)1 : (byte)0;
            }

            return Array.IndexOf(s_commandSelectors, action) is var i and >= 0
                ? client.Can(s_commands[i].Command) ? (byte)1 : (byte)0
                : UIKit.Yes(UIKit.Above(self, s_uiView, cmd, action, sender)) ? (byte)1 : (byte)0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    static IntPtr Pasteboard() => ObjC.Send(s_uiPasteboard, s_generalPasteboard);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Perform(IntPtr self, IntPtr cmd, IntPtr sender)
    {
        try
        {
            if (Of(self) is { _client: { } client } t && Array.IndexOf(s_commandSelectors, cmd) is var i and >= 0)
            {
                client.Do(s_commands[i].Command);
                t.Made(asAsked: false);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>Paste from the system's menu or its key: the person asked for it, so iOS hands the text over without asking again.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Paste(IntPtr self, IntPtr cmd, IntPtr sender)
    {
        try
        {
            if (Of(self) is { _client: { Kind: TextClientKind.Editable } client } t && ObjC.Send(Pasteboard(), "string") is var text and not 0)
            {
                client.Paste(UIKit.Text(text));
                t.Made(asAsked: false);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }
}
