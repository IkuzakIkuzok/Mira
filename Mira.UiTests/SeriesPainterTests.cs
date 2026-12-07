using Mira.Controls;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Rendering regressions for per-series drawing resource ownership.</summary>
[Trait("Category", "UI")]
public sealed class SeriesPainterTests
{
    [Fact]
    public Task MultipleSeriesCanRenderTwiceWithoutDisposingBorrowedResources() => UiThread.RunAsync(() =>
    {
        using var plot = new PlotView { Size = new(500, 300) };
        plot.SetData([
            new("First", Color.Red, [new(1, 1), new(2, 2), new(3, 1, Weak: true), new(4, 2)],
                Lines: true, Markers: true) { InLegend = false },
            new("Second", Color.Blue, [new(1, 4), new(2, 3), new(3, 4), new(4, 3)],
                Lines: true, Markers: true) { InLegend = false }
        ]);

        for (var render = 0; render < 2; render++)
        {
            using var bitmap = new Bitmap(plot.Width, plot.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                // OnPaint is called directly so that a failure while drawing reaches the test as an exception;
                // through DrawToBitmap it would be raised inside the window procedure instead.
                Paint(plot, graphics);
                // The Graphics belongs to the caller and must still be usable after every painter is disposed.
                graphics.FillRectangle(Brushes.Green, 0, 0, 1, 1);
            }

            Assert.False(plot.IsDisposed);
            Assert.True(ContainsColor(bitmap, Color.Red), $"Render {render + 1} must draw the first series.");
            Assert.True(ContainsColor(bitmap, Color.Blue), $"Render {render + 1} must draw the second series.");
        }
    });

    private static void Paint(PlotView plot, Graphics graphics)
    {
        using var args = new PaintEventArgs(graphics, plot.ClientRectangle);
        typeof(PlotView).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(plot, BindingFlags.DoNotWrapExceptions, null, [args], null);
    }

    private static bool ContainsColor(Bitmap bitmap, Color color)
    {
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).ToArgb() == color.ToArgb()) return true;
        return false;
    }
}
