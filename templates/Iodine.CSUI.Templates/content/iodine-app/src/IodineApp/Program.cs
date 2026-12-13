using Iodine.CSUI;

var text = TextSystem.CreateDefault();
using var window = new PlatformWindow("IodineApp", 480, 320, text);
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
