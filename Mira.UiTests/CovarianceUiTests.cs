using Mira.Controls;
using Mira.Core.Analysis;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Numerics;
using System.Reflection;

namespace Mira.UiTests;

internal static class CovarianceUiTests
{
    public static async Task RunAsync(MainForm form, string artifacts)
    {
        var result = Field<SpectrumResult>(form, "_result");
        var block = Field<NumericUpDown>(form, "_block");
        var originalBlock = block.Value;
        var originalSize = form.Size;
        var toggle = Field<CheckBox>(form, "_covarianceEllipse");
        var plot = Field<PlotView>(form, "_iq");
        var panel = Field<IqStatisticsView>(form, "_iqStatistics");
        Assert(!toggle.Checked && !plot.ShowCovarianceEllipse, "The scatter view must take precedence by default.");
        try
        {
            toggle.Checked = true;
            foreach (var size in new[] { 1, 10, 100, 500, 1000 })
            {
                var previous = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
                if (block.Value != size)
                {
                    block.Value = size;
                    await Until(() => !ReferenceEquals(previous, Field<SelectionPlotData>(form, "_selectionPlotData").Selection) && Field<Button>(form, "_export").Enabled);
                }
                var selection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
                var cache = Field<SelectionPlotData>(form, "_selectionPlotData");
                var expected = IqCovariance.Analyze(selection.Points);
                Assert(cache.Covariance == expected && expected.Blocks == (result.Data.Count + size - 1) / size,
                    "Covariance must follow the complete current block set.");
                Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")) && plot.Vector == (selection.Mean.Real, selection.Mean.Imaginary),
                    "Covariance must retain FFT data and the full-acquisition mean vector.");
                Assert(ReferenceEquals(cache.CovarianceEllipse, plot.CovarianceEllipse) && ReferenceEquals(cache.Covariance, Field<IqCovariance>(panel, "_statistics")),
                    "The outline and readout must use the same published selection cache.");
                if (expected.Blocks is >= 2 and < IqCovariance.FewBlocksThreshold) Assert(panel.AccessibleDescription!.Contains("Few blocks"), "Small samples need a quiet Few blocks note.");
                if (expected.Blocks < 2) Assert(plot.CovarianceEllipse.Count == 0 && panel.AccessibleDescription!.Contains("Need 2 blocks"), "A single block must have no covariance ellipse.");
                CheckLayout(plot, panel);
                Save(form, Path.Combine(artifacts, $"covariance-block-{size}.png"));
            }

            var lastSelection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
            block.Value = 10;
            await Until(() => !ReferenceEquals(lastSelection, Field<SelectionPlotData>(form, "_selectionPlotData").Selection) && Field<Button>(form, "_export").Enabled);
            var cached = Field<SelectionPlotData>(form, "_selectionPlotData");
            Assert(cached.CovarianceEllipse.Count > 0, "Toggle and layout checks must exercise an available ellipse.");
            var series = Field<IReadOnlyList<PlotSeries>>(plot, "_series");
            var bounds = Bounds(plot);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < 200; i++) toggle.Checked = !toggle.Checked;
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds / 200;
            var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 200;
            Assert(bytes < 2048, "Ellipse toggles must not allocate point arrays or rebuild statistics.");
            Assert(ReferenceEquals(cached, Field<SelectionPlotData>(form, "_selectionPlotData")) && ReferenceEquals(series, Field<IReadOnlyList<PlotSeries>>(plot, "_series")) && Bounds(plot) == bounds,
                "Ellipse visibility must leave selection data, point arrays and zoom unchanged.");
            Console.WriteLine($"Covariance toggle: {elapsed:F4} ms and {bytes:N0} B/update (invalidation only).");

            form.Size = form.MinimumSize;
            CheckLayout(plot, panel);
            Save(form, Path.Combine(artifacts, "covariance-minimum-size.png"));
            form.Size = new Size(form.MinimumSize.Width, 1300);
            CheckLayout(plot, panel);
            Assert(panel.Top > Area(plot).Bottom, "A tall narrow panel must wrap statistics below the square.");
            Save(form, Path.Combine(artifacts, "covariance-wrapped.png"));
            form.Size = originalSize;
            CheckKnownEllipse(form, plot, panel, artifacts);
        }
        finally
        {
            form.Size = originalSize;
            toggle.Checked = false;
            if (block.Value != originalBlock)
            {
                var previous = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
                block.Value = originalBlock;
                await Until(() => !ReferenceEquals(previous, Field<SelectionPlotData>(form, "_selectionPlotData").Selection) && Field<Button>(form, "_export").Enabled);
            }
        }
        Console.WriteLine("PASS covariance UI: blocks 1/10/100/500/1000, cached toggles, mean-vector independence, ellipse geometry and screen rotation, small-block notes and side/wrapped layouts.");
    }

    private static void CheckKnownEllipse(MainForm form, PlotView plot, IqStatisticsView panel, string artifacts)
    {
        var original = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        var render = typeof(MainForm).GetMethod("RenderSelection", BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Action>(form);
        var center = new Complex(0.2, -0.1);
        var rotation = Complex.FromPolarCoordinates(1, 35 * Math.PI / 180);
        var points = Enumerable.Range(0, 64).Select(i =>
        {
            var coefficient = center + new Complex(0.7 * Math.Cos(Math.Tau * i / 64), 0.2 * Math.Sin(Math.Tau * i / 64)) * rotation;
            return new PhasePoint(i + 1, i + 1, coefficient, coefficient.Phase * 180 / Math.PI, true, null, null);
        }).ToArray();
        try
        {
            Set(form, "_selectionPlotData", new SelectionPlotData(original with { Points = points }));
            render();
            var cache = Field<SelectionPlotData>(form, "_selectionPlotData");
            var covariance = cache.Covariance;
            Assert(Math.Abs(covariance.PrincipalAxisDegrees!.Value - 35) < 1e-10, "Known ellipse must report its physical orientation.");
            Assert(plot.CovarianceEllipse.Count == 129 && plot.CovarianceEllipse[0] == plot.CovarianceEllipse[^1], "The cached outline must close without per-frame geometry generation.");
            var (sin, cos) = Math.SinCos(covariance.EllipseAngleRadians);
            foreach (var point in plot.CovarianceEllipse)
            {
                var dx = point.X - center.Real; var dy = point.Y - center.Imaginary;
                var u = (dx * cos + dy * sin) / covariance.MajorSd!.Value;
                var v = (-dx * sin + dy * cos) / covariance.MinorSd!.Value;
                Assert(Math.Abs(u * u + v * v - 1) < 1e-10, "Every outline point must lie on the one-SD ellipse about the block mean.");
            }
            var screenCenter = Screen(plot, new PlotPoint(center.Real, center.Imaginary));
            var screenMajor = Screen(plot, plot.CovarianceEllipse[0]);
            Assert(screenMajor.X > screenCenter.X && screenMajor.Y < screenCenter.Y, "Positive physical rotation must tilt upward to the right on screen.");
            Assert(plot.DescribePoint is null, "Covariance must not reintroduce I/Q tooltip text.");
            CheckLayout(plot, panel);
            Save(form, Path.Combine(artifacts, "covariance-known-ellipse.png"));
        }
        finally { Set(form, "_selectionPlotData", new SelectionPlotData(original)); render(); }
    }

    private static void CheckLayout(PlotView plot, Control panel)
    {
        var area = Area(plot);
        Assert(Math.Abs(area.Width - area.Height) < 0.01, "Covariance must retain a square plot.");
        Assert(!area.IntersectsWith(panel.Bounds) && plot.ClientRectangle.Contains(panel.Bounds), "Statistics must stay inside the I/Q panel and outside its plot.");
        Assert(panel.Width >= 160 && panel.Height >= 80, "Auxiliary information must have readable space.");
        EqualScaleTests.CheckPlot(plot);
    }

    private static RectangleF Area(PlotView plot) => (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
    private static PointF Screen(PlotView plot, PlotPoint point) => (PointF)typeof(PlotView).GetMethod("ToScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plot, [point, Area(plot)])!;
    private static (double, double, double, double) Bounds(PlotView plot) => (Field<double>(plot, "_xMin"), Field<double>(plot, "_xMax"), Field<double>(plot, "_yMin"), Field<double>(plot, "_yMax"));
    private static void Save(Control control, string path)
    {
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, control.ClientRectangle);
        bitmap.Save(path, ImageFormat.Png);
    }
    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition()) { if (DateTime.UtcNow > deadline) throw new TimeoutException("Covariance UI was not updated."); await Task.Delay(25); }
    }
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
