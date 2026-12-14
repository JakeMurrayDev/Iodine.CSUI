#region usings
using Iodine.CSUI;

using static Iodine.CSUI.UI;
#endregion

namespace Docs.GettingStarted;

#region app
static class Program
{
    #region main
    [STAThread]
    static void Main()
    {
        var text = TextSystem.CreateDefault();
        using var window = new PlatformWindow("Counter", 480, 320, text);
        using var ui = SignalWindow.Mount(window, Counter);

        window.Input += e =>
        {
            // Esc quits, unless something in the UI took it.
            if (!ui.Dispatch(e) && e is KeyDownEvent { Key: Key.Escape })
            {
                window.Close();
            }
        };
        window.Frame += () => ui.Draw();
        window.Run();
    }
    #endregion

    #region counter
    static Node Counter()
    {
        var count = Signal(0);

        return Div().SizeFull().Flex().ItemsCenter().JustifyCenter().Gap(12)
            .Bg(t => t.Background).TextColor(t => t.Text).TextLg()
            .Child(Text(t => t.Append($"Clicked {count.Value} times")))
            .Child(Div().Px(14).Py(6).Rounded(6).Cursor(CursorStyle.Pointer)
                .Bg(t => t.Accent).TextColor(t => t.TextOnAccent)
                .Hover(s => s.Bg(t => t.AccentHover))
                .OnClick(_ => count.Value++)
                .Child(Text("Add one")));
    }
    #endregion
}
#endregion

static class OlderCompilers
{
    static void Escape(PlatformWindow window, SignalWindow ui)
    {
        #region program-trygetvalue
        window.Input += e =>
        {
            if (!ui.Dispatch(e) && e.TryGetValue(out KeyDownEvent key) && key.Key == Key.Escape)
            {
                window.Close();
            }
        };
        #endregion
    }
}
