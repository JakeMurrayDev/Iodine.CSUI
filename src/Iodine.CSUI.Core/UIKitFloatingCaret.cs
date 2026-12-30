using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The caret that floats over the text while a finger held on the space bar moves it. UIKit says where the finger is; a view shows
/// the caret there, and the text's own caret, fainter, goes to the nearest place between two characters.
/// </summary>
internal sealed unsafe partial class UIKitTextInput
{
    /// <summary>How faint the text's own caret is meanwhile.</summary>
    const float Behind = 0.4f;

    /// <summary>The caret under the finger, in the text's view, or 0 until one was needed.</summary>
    IntPtr _floating;

    static void AddFloatingCaret(IntPtr cls)
    {
        ObjC.AddMethod(cls, "beginFloatingCursorAtPoint:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, void>)&FloatingBegan, "v@:{CGPoint=dd}");
        ObjC.AddMethod(cls, "updateFloatingCursorAtPoint:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, void>)&FloatingMoved, "v@:{CGPoint=dd}");
        ObjC.AddMethod(cls, "endFloatingCursor", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&FloatingEnded, "v@:");
    }

    static readonly IntPtr s_setFrame = ObjC.Selector("setFrame:"), s_bringToFront = ObjC.Selector("bringSubviewToFront:"), s_cursorView = ObjC.Selector("cursorView");

    void Float(ObjC.CGPoint at)
    {
        if (_client is not { Kind: TextClientKind.Editable } client)
        {
            return;
        }

        var shown = _place.Shown;
        double k = _points, height = Caret(Spot(client.Selection.Caret)).Height;
        double x = Math.Clamp(at.X, shown.X * k, Math.Max(shown.X, shown.Right) * k), y = Math.Clamp(at.Y, shown.Y * k, Math.Max(shown.Y, shown.Bottom) * k);
        UIKit.SetRect(_floating, s_setFrame, new UIKit.Rect(x - (CaretWidth / 2), y - (height / 2), CaretWidth, height));
        ObjC.Send(_view, s_bringToFront, _floating);
        var spot = At(at);
        if (client.Selection != (spot.Index, spot.Index))
        {
            client.Select(spot.Index, spot);
            Changed();
        }
    }

    void Faint(bool faint)
    {
        if (_display != 0)
        {
            UIKit.SetDouble(ObjC.Send(_display, s_cursorView), s_setAlpha, faint ? Behind : 1);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void FloatingBegan(IntPtr self, IntPtr cmd, ObjC.CGPoint at)
    {
        try
        {
            if (Of(self) is not { _client: not null } t)
            {
                return;
            }

            if (t._floating == 0)
            {
                t._floating = UIKit.New(ObjC.Class("UIView"));
                ObjC.SendBool(t._floating, ObjC.Selector("setUserInteractionEnabled:"), 0);
                UIKit.SetDouble(ObjC.Send(t._floating, "layer"), ObjC.Selector("setCornerRadius:"), CaretWidth / 2);
                ObjC.Send(t._view, ObjC.Selector("addSubview:"), t._floating);
            }

            ObjC.Send(t._floating, ObjC.Selector("setBackgroundColor:"), UIKit.Color(t._client.Caret));
            ObjC.SendBool(t._floating, s_setHidden, 0);
            t.Faint(true);
            t.Float(at);
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void FloatingMoved(IntPtr self, IntPtr cmd, ObjC.CGPoint at)
    {
        try
        {
            if (Of(self) is { } t && t._floating != 0)
            {
                t.Float(at);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void FloatingEnded(IntPtr self, IntPtr cmd)
    {
        try
        {
            if (Of(self) is { } t && t._floating != 0)
            {
                ObjC.SendBool(t._floating, s_setHidden, 1);
                t.Faint(false);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }
}
