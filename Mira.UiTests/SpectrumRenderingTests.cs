using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Mira.UiTests;

internal static class SpectrumRenderingTests
{
    public static void Run()
    {
        CheckBounds();
        CheckIsolatedPeaks();
        using var form = new MainForm { ShowInTaskbar = false };
        var render = typeof(MainForm).GetMethod("RenderSpectrum", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Action<bool>>(form);
        Console.WriteLine($"Spectrum allocation probe: PlotPoint size = {Unsafe.SizeOf<PlotPoint>()} bytes.");
        foreach (var count in new[] { 128, 2500, 10000 })
        {
            var samples = new double[2 * (count - 1)];
            var random = new Random(42);
            for (var i = 0; i < samples.Length; i++) samples[i] = random.NextDouble();
            var data = new WaveformSet("allocation-probe.bin", [new Waveform(samples, null)], 0.001, 0);
            var result = SpectrumAnalyzer.Analyze(data, new AnalysisSettings());
            typeof(MainForm).GetField("_result", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, result);
            var bytes = Measure(() => render(false));
            Console.WriteLine($"RenderSpectrum: {count:N0} bins, {bytes:N0} allocated bytes/update (both curves, log/log).");
            Assert(bytes < 4096, "Warm spectrum updates must not allocate point-sized temporary arrays.");
            CheckDisplayChanges(form, result);

            if (count == 2500)
            {
                var oldSeries = Series(Field<PlotView>(form, "_spectrum")).ToArray();
                // A new analysis can share its path and point count while containing different amplitudes.
                var replacement = SpectrumAnalyzer.Analyze(data, new AnalysisSettings(WindowFunction.Rectangular, Preprocessing.None));
                typeof(MainForm).GetField("_result", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, replacement);
                render(true);
                var newSeries = Series(Field<PlotView>(form, "_spectrum"));
                Assert(!ReferenceEquals(oldSeries[0].Points, newSeries[0].Points) &&
                    !ReferenceEquals(oldSeries[1].Points, newSeries[1].Points), "A new result must replace both cached curves even at the same path.");
                CheckDisplayChanges(form, replacement);
            }
        }
        Console.WriteLine("PASS spectrum rendering: bounded update allocations, cached curves across visibility/axis changes, DC retention, result replacement and finite/logarithmic bounds.");
    }

    private static void CheckIsolatedPeaks()
    {
        using var plot = new PlotView { Size = new Size(500, 300) };
        PlotPoint[] points = [new(1, 0), new(2, 1), new(3, 0), new(4, 2), new(5, 0)];
        plot.SetData([new("Isolated bins", Color.Blue, points)], logarithmic: true);
        using var bitmap = new Bitmap(plot.Width, plot.Height);
        plot.DrawToBitmap(bitmap, plot.ClientRectangle);
        var area = (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
        var map = typeof(PlotView).GetMethod("ToScreen", BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var point in new[] { points[1], points[3] })
        {
            var screen = (PointF)map.Invoke(plot, [point, area])!;
            Assert(bitmap.GetPixel((int)Math.Round(screen.X), (int)Math.Round(screen.Y)).ToArgb() == Color.Blue.ToArgb(),
                "Every isolated spectral peak must remain visible when intervening bins are below the log floor.");
        }
    }

    private static void CheckDisplayChanges(MainForm form, SpectrumResult result)
    {
        var plot = Field<PlotView>(form, "_spectrum");
        var original = Series(plot).ToArray();
        for (var bin = 0; bin < result.Frequencies.Count; bin++)
        {
            Assert(original[0].Points[bin] == new PlotPoint(result.Frequencies[bin], result.RmsAmplitudes[bin]), "RMS points must match every bin, including DC.");
            Assert(original[1].Points[bin] == new PlotPoint(result.Frequencies[bin], result.CoherentAmplitudes[bin]), "Coherent points must match every bin, including DC.");
        }
        for (var axes = 0; axes < 4; axes++)
            for (var visibility = 0; visibility < 4; visibility++)
            {
                Field<CheckBox>(form, "_logFrequency").Checked = (axes & 1) != 0;
                Field<CheckBox>(form, "_logAmplitude").Checked = (axes & 2) != 0;
                Field<CheckBox>(form, "_rmsVisible").Checked = (visibility & 1) != 0;
                Field<CheckBox>(form, "_meanVisible").Checked = (visibility & 2) != 0;
                var displayed = Series(plot);
                var index = 0;
                for (var curve = 0; curve < 2; curve++)
                    if ((visibility & (1 << curve)) != 0)
                        Assert(ReferenceEquals(displayed[index++], original[curve]), "Display changes must retain the cached series and points.");
                Assert(displayed.Count == index, "Only enabled curves may be displayed.");
            }
    }

    private static void CheckBounds()
    {
        using var plot = new PlotView();
        plot.SetData([new("Linear", Color.Blue, [new(-2, -3), new(2, 5), new(-100, double.NaN), new(double.PositiveInfinity, -100)])]);
        AssertBounds(plot, (-2.08, 2.08, -3.8, 5.8), drawable: true);

        // DC and invalid coordinates cannot determine the log floor. Sub-floor values still determine X bounds.
        var floor = 100 * 1e-9;
        plot.SetData([
            new("Small", Color.Blue, [new(-1, 1e30), new(0, 1e30), new(1, 1e-12), new(10, floor), new(1e4, double.PositiveInfinity)]),
            new("Large", Color.Red, [new(100, 100), new(1e3, 1e-12), new(double.NaN, 1e30)])
        ], logarithmic: true, logarithmicX: true);
        AssertBounds(plot, (-0.06, 3.06, -7.9, 2.9), drawable: true);
        Assert(Field<double>(plot, "_logFloor") == floor, "All visible curves must share one amplitude floor.");

        plot.SetData([new("Zero", Color.Blue, [new(1, 0), new(100, 0)])], logarithmic: true, logarithmicX: true);
        AssertBounds(plot, (-0.04, 2.04, -12.9, -2.1), drawable: false);
        plot.SetData([new("Negative", Color.Blue, [new(1, -1), new(100, -2)])], logarithmic: true, logarithmicX: true);
        AssertBounds(plot, (-0.04, 2.04, -12.9, -2.1), drawable: false);
        plot.SetData([new("Invalid", Color.Blue, [new(0, 100), new(double.NaN, 1), new(1, double.NaN)])], logarithmic: true, logarithmicX: true);
        AssertBounds(plot, (-0.02, 1.02, -12.9, -2.1), drawable: false);
        plot.SetData([]);
        AssertBounds(plot, (0, 1.02, -1.2, 1.2), drawable: false);
    }

    private static void AssertBounds(PlotView plot, (double XMin, double XMax, double YMin, double YMax) expected, bool drawable)
    {
        foreach (var (name, value) in new[] { ("_xMin", expected.XMin), ("_xMax", expected.XMax), ("_yMin", expected.YMin), ("_yMax", expected.YMax) })
            Assert(Math.Abs(Field<double>(plot, name) - value) < 1e-10, $"Unexpected {name}: {Field<double>(plot, name):R}; expected {value:R}.");
        Assert(Field<bool>(plot, "_hasDrawablePoints") == drawable, "Drawable-point detection must respect both axis filters.");
    }

    private static long Measure(Action update)
    {
        for (var i = 0; i < 4; i++) update();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 20; i++) update();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / 20;
    }

    private static IReadOnlyList<PlotSeries> Series(PlotView plot) => Field<IReadOnlyList<PlotSeries>>(plot, "_series");
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
