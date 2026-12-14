using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Examples;

public sealed class SignalsGridApp : IDisposable
{
    readonly Signal<float>[] _hues;
    readonly int _cols, _rows;
    readonly SignalWindow _window;

    public SignalsGridApp(IRenderHost host, int cols, int rows)
    {
        _cols = cols; _rows = rows;
        _hues = new Signal<float>[cols * rows];
        for (int i = 0; i < _hues.Length; i++)
        {
            _hues[i] = new Signal<float>((i % cols) / (float)cols * 0.6f + (i / cols) / (float)rows * 0.4f);
        }

        _window = SignalWindow.Mount(host, App);
    }

    Node App()
    {
        var grid = Div().SizeFull().FlexCol().Gap(1).P(1).Bg(AppTheme.Background);
        for (int r = 0; r < _rows; r++)
        {
            var row = Div().Flex().Flex1().Gap(1);
            for (int c = 0; c < _cols; c++)
            {
                var hue = _hues[r * _cols + c];
                row.Child(Div().Flex1().Bg(() => AppTheme.CellColor(hue.Value)));
            }
            grid.Child(row);
        }
        return grid;
    }

    public SignalWindow Window => _window;

    public void Recolor(ReadOnlySpan<int> cells, float hueShift)
    {
        using var _ = Reactive.BatchScope();
        foreach (var i in cells)
        {
            _hues[i].Value += hueShift;
        }
    }

    public bool Draw() => _window.Draw();
    public FrameStats LastStats => _window.LastStats;
    internal Scene Scene => _window.Scene;
    public void Dispose() => _window.Dispose();
}
