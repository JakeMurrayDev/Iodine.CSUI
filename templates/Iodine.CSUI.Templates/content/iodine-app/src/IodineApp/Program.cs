using Iodine.CSUI;

public partial class Program
{
    // [STAThread]: on Windows, drag and drop between apps and input methods need the UI thread in a single-threaded apartment.
    [STAThread]
    static void Main()
    {
        SignalWindow.Open(new WindowOptions { Title = "IodineApp", Size = new Size(480, 320) }, window => Counter()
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
}
