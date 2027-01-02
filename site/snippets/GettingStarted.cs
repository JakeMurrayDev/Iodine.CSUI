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
        SignalWindow.Open(new WindowOptions { Title = "Counter", Size = new Size(480, 320) }, window => Counter()
            // Esc closes the window, unless something in the UI took it.
            .OnWindowKeyDown(e =>
            {
                if (e.Key != Key.Escape)
                {
                    return false;
                }

                window.Close();
                return true;
            }));
        Platform.Run();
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
