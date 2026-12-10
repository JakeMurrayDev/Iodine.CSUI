using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

// What every pressable part does, from the framework's button: Enter clicks on key down, Space on key up, a
// disabled part takes no clicks or keys. This adds what the framework leaves to the app: staying focusable while
// disabled, and in a group the arrow keys move through, Space clicking on key down (and its key up doing nothing),
// as a native toolbar button does.
static class ButtonBehavior
{
    public static Node Apply(Node node, Func<bool>? disabled, bool focusableWhenDisabled, bool inComposite)
    {
        if (disabled is not null) node.Disabled(disabled);
        if (focusableWhenDisabled) node.FocusableWhenDisabled();
        if (inComposite)
        {
            node.OnKeyDown(k =>
            {
                if (k.Key != Key.Space || k.Modifiers != Modifiers.None) return false;
                if (!k.IsRepeat) node.Click();
                return true;
            });
            node.OnKeyUp(static k => k.Key == Key.Space && k.Modifiers == Modifiers.None);
        }
        return node;
    }
}
