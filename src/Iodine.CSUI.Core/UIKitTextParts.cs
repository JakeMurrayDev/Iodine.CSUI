using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>The small objects UIKit wants beside the view: what a line is, which rectangles are selected, and what there is to undo.</summary>
internal sealed unsafe partial class UIKitTextInput
{
    /// <summary><c>UITextGranularityLine</c>. UIKit's own tokenizer finds words, sentences and paragraphs in the text, and leaves lines to the layout.</summary>
    const nint Line = 4;

    struct Selected
    {
        public UIKit.Rect Rect;
        public nint Direction;
        public byte First, Last;
    }

    /// <summary>
    /// Finds lines, which only the layout knows. <c>UITextInputStringTokenizer</c> does the rest, and AccessKit's own
    /// tokenizer knows lines only while something reads its tree.
    /// </summary>
    static IntPtr TokenizerClass() => ObjC.DefineClass("UITextInputStringTokenizer", "IodineTextTokenizer", static cls =>
    {
        ObjC.AddMethod(cls, "rangeEnclosingPosition:withGranularity:inDirection:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, nint, IntPtr>)&RangeEnclosing, "@@:@qq");
        ObjC.AddMethod(cls, "isPosition:atBoundary:inDirection:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, nint, byte>)&AtBoundary, "B@:@qq");
        ObjC.AddMethod(cls, "positionFromPosition:toBoundary:inDirection:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, nint, IntPtr>)&ToBoundary, "@@:@qq");
        ObjC.AddMethod(cls, "isPosition:withinTextUnit:inDirection:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nint, nint, byte>)&WithinUnit, "B@:@qq");
    });

    static UIKitTextInput? OfTokenizer(IntPtr tokenizer)
    {
        foreach (var t in s_all)
        {
            if (t._tokenizer == tokenizer)
            {
                return t;
            }
        }

        return null;
    }

    static IntPtr Super(IntPtr self, IntPtr cmd, IntPtr position, nint unit, nint direction) =>
        UIKit.Above(self, s_stringTokenizer, cmd, position, unit, direction);

    static readonly IntPtr s_stringTokenizer = ObjC.Class("UITextInputStringTokenizer"), s_tokenizerClass = TokenizerClass(), s_rectClass = SelectionRectClass(),
        s_init = ObjC.Selector("init");

    static bool Onward(nint direction) => direction is Forward or Right;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr RangeEnclosing(IntPtr self, IntPtr cmd, IntPtr position, nint unit, nint direction)
    {
        try
        {
            if (unit != Line)
            {
                return Super(self, cmd, position, unit, direction);
            }

            if (OfTokenizer(self) is not { _client: { } client } t || Index(client, position) is not (var at and >= 0))
            {
                return 0;
            }

            var (start, end) = client.LineAt(t.Spot(at));
            return Range(start, end);
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte AtBoundary(IntPtr self, IntPtr cmd, IntPtr position, nint unit, nint direction)
    {
        try
        {
            if (unit != Line)
            {
                return UIKit.Yes(Super(self, cmd, position, unit, direction)) ? (byte)1 : (byte)0;
            }

            if (OfTokenizer(self) is not { _client: { } client } t || Index(client, position) is not (var at and >= 0))
            {
                return 0;
            }

            var (start, end) = client.LineAt(t.Spot(at));
            return at == (Onward(direction) ? end : start) ? (byte)1 : (byte)0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr ToBoundary(IntPtr self, IntPtr cmd, IntPtr position, nint unit, nint direction)
    {
        try
        {
            if (unit != Line)
            {
                return Super(self, cmd, position, unit, direction);
            }

            if (OfTokenizer(self) is not { _client: { } client } t || Index(client, position) is not (var at and >= 0))
            {
                return 0;
            }

            var spot = t.Spot(at);
            var (start, end) = client.LineAt(spot);
            bool onward = Onward(direction);
            if (at == (onward ? end : start))
            {
                var next = client.Below(spot, onward ? 1 : -1);
                (start, end) = client.LineAt(next);
            }

            t._pointed = new TextSpot(onward ? end : start, Upstream: onward);
            return Position(t._pointed.Index);
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte WithinUnit(IntPtr self, IntPtr cmd, IntPtr position, nint unit, nint direction)
    {
        try
        {
            if (unit != Line)
            {
                return UIKit.Yes(Super(self, cmd, position, unit, direction)) ? (byte)1 : (byte)0;
            }

            if (OfTokenizer(self) is not { _client: { } client } t || Index(client, position) is not (var at and >= 0))
            {
                return 0;
            }

            var (start, end) = client.LineAt(t.Spot(at));
            return (Onward(direction) ? at >= start && at < end : at > start && at <= end) ? (byte)1 : (byte)0;
        }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    static IntPtr SelectionRectClass() => ObjC.DefineClass("UITextSelectionRect", "IodineTextSelectionRect", static cls =>
    {
        ObjC.AddMethod(cls, "rect", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, UIKit.Rect>)&RectOf, "{CGRect={CGPoint=dd}{CGSize=dd}}@:");
        ObjC.AddMethod(cls, "writingDirection", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, nint>)&DirectionOf, "q@:");
        ObjC.AddMethod(cls, "containsStart", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&ContainsStart, "B@:");
        ObjC.AddMethod(cls, "containsEnd", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&ContainsEnd, "B@:");
        ObjC.AddMethod(cls, "isVertical", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&IsVertical, "B@:");
    });

    /// <summary>An autoreleased rectangle of a selection. What it says is kept in the object itself, so nothing here holds on to it.</summary>
    static IntPtr SelectionRect(UIKit.Rect rect, nint direction, bool first, bool last)
    {
        var made = ObjC.Send(UIKit.CreateInstance(s_rectClass, (nuint)sizeof(Selected)), s_init);
        *(Selected*)UIKit.ExtraBytes(made) = new Selected { Rect = rect, Direction = direction, First = first ? (byte)1 : (byte)0, Last = last ? (byte)1 : (byte)0 };
        return UIKit.Autorelease(made);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static UIKit.Rect RectOf(IntPtr self, IntPtr cmd)
    {
        try { return ((Selected*)UIKit.ExtraBytes(self))->Rect; }
        catch (Exception ex) { Platform.Fail(ex); return default; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint DirectionOf(IntPtr self, IntPtr cmd)
    {
        try { return ((Selected*)UIKit.ExtraBytes(self))->Direction; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte ContainsStart(IntPtr self, IntPtr cmd)
    {
        try { return ((Selected*)UIKit.ExtraBytes(self))->First; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte ContainsEnd(IntPtr self, IntPtr cmd)
    {
        try { return ((Selected*)UIKit.ExtraBytes(self))->Last; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte IsVertical(IntPtr self, IntPtr cmd) => 0;

    /// <summary>
    /// An undo manager with nothing in it that answers for the field's own history: the keys over an iPad's keyboard, a swipe
    /// with three fingers, a shake, and ⌘Z all ask the responder's manager.
    /// </summary>
    static IntPtr UndoClass() => ObjC.DefineClass("NSUndoManager", "IodineUndoManager", static cls =>
    {
        ObjC.AddMethod(cls, "canUndo", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&CanUndo, "B@:");
        ObjC.AddMethod(cls, "canRedo", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&CanRedo, "B@:");
        ObjC.AddMethod(cls, "undo", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Undo, "v@:");
        ObjC.AddMethod(cls, "redo", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Redo, "v@:");
    });

    static UIKitTextInput? OfUndo(IntPtr manager)
    {
        foreach (var t in s_all)
        {
            if (t._undo == manager)
            {
                return t;
            }
        }

        return null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte CanUndo(IntPtr self, IntPtr cmd)
    {
        try { return OfUndo(self)?._client?.Can(TextClientCommand.Undo) == true ? (byte)1 : (byte)0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte CanRedo(IntPtr self, IntPtr cmd)
    {
        try { return OfUndo(self)?._client?.Can(TextClientCommand.Redo) == true ? (byte)1 : (byte)0; }
        catch (Exception ex) { Platform.Fail(ex); return 0; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Undo(IntPtr self, IntPtr cmd)
    {
        try { OfUndo(self)?.Undone(TextClientCommand.Undo); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Redo(IntPtr self, IntPtr cmd)
    {
        try { OfUndo(self)?.Undone(TextClientCommand.Redo); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    void Undone(TextClientCommand command)
    {
        _client?.Do(command);
        Made(asAsked: false);
    }
}
