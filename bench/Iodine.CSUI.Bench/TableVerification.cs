using Iodine.CSUI.Apps;
using Iodine.CSUI.Apps.Signals;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Bench;

/// <summary>Compare an uninterrupted run of incremental frames against a second window repainted at every step.</summary>
internal static class TableVerification
{
    internal static void Run(GpuContext gpu, TextSystem text, Size size, float scale, string? output = null)
    {
        using var host = new HeadlessHost(gpu, text, size, scale);
        using var reference = new HeadlessHost(gpu, text, size, scale);
        using var table = new SignalsTableApp(host);
        using var repaint = new SignalsTableApp(reference);
        table.Window.Scrollbars = repaint.Window.Scrollbars = false;
        byte[]? previous = null;

        void Check(string name, int rows, Action<SignalsTableApp> act, Func<SignalsTableApp, bool>? expected = null)
        {
            act(table);
            table.Draw();
            var actual = host.ReadPixels();

            act(repaint);
            repaint.Window.InvalidatePaint();
            repaint.Draw();
            var fresh = reference.ReadPixels();

            bool changed = previous == null || !actual.AsSpan().SequenceEqual(previous);
            bool matches = actual.AsSpan().SequenceEqual(fresh);
            bool state = table.RowCount == rows && (expected == null || expected(table));
            if (!changed || !matches || !state)
            {
                if (output != null)
                {
                    host.SavePng(Path.Combine(output, "verify-retained.png"));
                    reference.SavePng(Path.Combine(output, "verify-repaint.png"));
                }

                throw new InvalidOperationException($"Iodine: {name} failed. Rows {table.RowCount} (expected {rows}), selected id {table.SelectedId}, expected state {state}, pixels changed {changed}, matches repaint {matches}.");
            }

            previous = actual;
            if (output != null)
            {
                Console.WriteLine($"{name,-20} rows={rows,-5} identical to a full repaint");
            }
        }

        static void Click(SignalsTableApp app, Point p)
        {
            app.Dispatch(new MouseDownEvent(p, MouseButton.Left));
            app.Dispatch(new MouseUpEvent(p, MouseButton.Left));
        }

        Check("initial", 0, _ => { });
        Check("create 1k", 1000, a => a.Create(1000));
        Check("update every 10th", 1000, a => a.UpdateEvery10th(), a => a.LabelAt(10).Peek().EndsWith(" !!!", StringComparison.Ordinal));
        Check("select 5", 1000, a => a.Select(5), a => a.SelectedId == 6);
        Check("swap", 1000, a => a.SwapRows(), a => a.RowIdAt(1) == 999 && a.RowIdAt(998) == 2);
        Check("remove 2", 999, a => a.Remove(2), a => a.RowIdAt(2) == 4);
        Check("hover row 4", 999, a => a.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(4)))));
        Check("click row 7", 999, a => Click(a, new Point(500, AppTheme.RowCenterY(7))), a => a.SelectedId == 9);
        const float scroll = 100;
        Check("scroll", 999, a => a.Dispatch(new ScrollWheelEvent(new Point(500, 400), new Point(0, -scroll), Precise: true)));
        Check("click remove row 9", 998, a => Click(a, new Point(size.Width - 16 - 11, AppTheme.RowCenterY(9) - scroll)),
            a => a.RowIdAt(8) == 10 && a.RowIdAt(9) == 12);
        Check("append 1k", 1998, a => a.Append(1000));
        Check("counter", 1998, a => a.IncrementCounter());
        Check("clear", 0, a => a.Clear());
    }
}
