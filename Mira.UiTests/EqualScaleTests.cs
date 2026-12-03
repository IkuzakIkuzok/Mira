using Mira.Controls;
using System.Reflection;

namespace Mira.UiTests;

internal static class EqualScaleTests
{
    public static void Run()
    {
        using var plot = new PlotView { EqualScale = true, XUnit = "V", YUnit = "V" };
        foreach (var size in new[] { 80, 128, 200, 400 })
            foreach (var bounds in new[]
            {
            (-0.023, 0.023, -0.023, 0.023),
            (0.0, 2.9, 0.1, 3.0), // Only one axis needs a smaller step to retain two ticks.
            (0.0, 8.0, 1.1, 9.1), // Minor spacing reaches the density threshold at 128 pixels.
            (0.0003, 0.0008, 0.0009, 0.0014),
            (-3.3e-12, 3.1e-12, 1.1e-12, 7.5e-12),
            (1000.0, 1000.001, -0.0003, 0.0007)
        })
            {
                SetBounds(plot, bounds);
                Check(plot, new RectangleF(0, 0, size, size));
            }

        plot.EqualScale = false;
        SetBounds(plot, (-0.023, 0.023, -0.023, 0.023));
        var (x, y) = plot.CreateAxisDisplays(new RectangleF(0, 0, 200, 200));
        Assert(Math.Abs((x.Ticks[1].Value - x.Ticks[0].Value) - (y.Ticks[1].Value - y.Ticks[0].Value)) > 1e-6,
            "Ordinary plots must retain independent axis tick density.");
        Console.WriteLine("PASS equal-scale grids: shared major/minor steps, square cells, panned offsets, joint refinement, density thresholds, small values and independent ordinary plots.");
    }

    public static void CheckPlot(PlotView plot)
    {
        var area = (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(plot)!;
        Check(plot, area);
    }

    private static void Check(PlotView plot, RectangleF area)
    {
        var before = Bounds(plot);
        var (x, y) = plot.CreateAxisDisplays(area);
        Assert(before == Bounds(plot), "Choosing shared ticks must not change the view bounds.");
        Assert(x.Ticks.Count >= 2 && y.Ticks.Count >= 2, "Both axes need at least two major ticks.");
        var step = x.Ticks[1].Value - x.Ticks[0].Value;
        CheckSpacing(x.Ticks, step);
        CheckSpacing(y.Ticks, step);
        var xPixels = step / (before.XMax - before.XMin) * area.Width;
        var yPixels = step / (before.YMax - before.YMin) * area.Height;
        Assert(Math.Abs(xPixels - yPixels) <= xPixels * 1e-8, "Equal-scale major grid cells must be square in pixels.");
        Assert((x.MinorTicks.Count > 0) == (y.MinorTicks.Count > 0), "Both axes must use the same minor-grid density decision.");
        if (x.MinorTicks.Count == 0) return;
        var xGrid = x.Ticks.Concat(x.MinorTicks).OrderBy(t => t.Position).ToArray();
        var yGrid = y.Ticks.Concat(y.MinorTicks).OrderBy(t => t.Position).ToArray();
        var minorStep = xGrid[1].Value - xGrid[0].Value;
        CheckSpacing(xGrid, minorStep);
        CheckSpacing(yGrid, minorStep);
        Assert(minorStep < step, "Minor grid lines must subdivide the common major interval.");
    }

    private static void CheckSpacing(IReadOnlyList<AxisTick> ticks, double expected)
    {
        for (var i = 1; i < ticks.Count; i++)
        {
            var actual = ticks[i].Value - ticks[i - 1].Value;
            Assert(actual > 0 && Math.Abs(actual - expected) <= Math.Abs(expected) * 1e-8,
                $"Expected common grid spacing {expected:R}, got {actual:R}.");
        }
    }

    private static (double XMin, double XMax, double YMin, double YMax) Bounds(PlotView plot) =>
        (Bound(plot, "_xMin"), Bound(plot, "_xMax"), Bound(plot, "_yMin"), Bound(plot, "_yMax"));
    private static double Bound(PlotView plot, string name) => (double)typeof(PlotView).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(plot)!;
    private static void SetBounds(PlotView plot, (double XMin, double XMax, double YMin, double YMax) bounds)
    {
        foreach (var (name, value) in new[] { ("_xMin", bounds.XMin), ("_xMax", bounds.XMax), ("_yMin", bounds.YMin), ("_yMax", bounds.YMax) })
            typeof(PlotView).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(plot, value);
    }
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
