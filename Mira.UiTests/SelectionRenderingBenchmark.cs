using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.IO;

namespace Mira.UiTests;

/// <summary>Opt-in timings for selection preparation and painting; not a timing-sensitive regression test.</summary>
internal static class SelectionRenderingBenchmark
{
    public static void Run(string sample)
    {
        var data = WaveformLoader.Load(sample);
        var result = SpectrumAnalyzer.Analyze(data, new AnalysisSettings());
        var original = result.Select(6);
        using var form = new MainForm { ShowInTaskbar = false, Opacity = 0 };
        Set(form, "_result", result);
        var render = typeof(MainForm).GetMethod("RenderSelection", BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Action>(form);
        form.Show();
        Application.DoEvents();
        foreach (var count in new[] { 1000, 10000, 100000 })
        {
            var points = Enumerable.Range(0, count).Select(i =>
            {
                var coefficient = Complex.FromPolarCoordinates(1 + 0.1 * Math.Sin(i), i * 0.05);
                var reliable = i % 17 != 0;
                return new PhasePoint(i + 1, i + 1, coefficient, reliable ? coefficient.Phase * 180 / Math.PI : null, reliable, null, null)
                    { ElapsedSeconds = i % 7 == 0 ? null : i * 0.1 };
            }).ToArray();
            var selection = original with { Points = points };
            Set(form, "_selectionPlotData", new SelectionPlotData(selection));
            foreach (var axis in new[] { 0, 1 })
            {
                Field<ComboBox>(form, "_phaseAxis").SelectedIndex = axis;
                Measure($"{count:N0} blocks, axis {axis}, new selection + UI", () =>
                {
                    Set(form, "_selectionPlotData", new SelectionPlotData(selection with { }));
                    render();
                }, 30);
                Measure($"{count:N0} blocks, axis {axis}, same selection + UI", render, 30);
                foreach (var trajectory in new[] { false, true })
                {
                    Field<CheckBox>(form, "_trajectory").Checked = trajectory;
                    var phase = Field<PlotView>(form, "_phase");
                    var iq = Field<PlotView>(form, "_iq");
                    using var phaseBitmap = new Bitmap(phase.Width, phase.Height);
                    using var iqBitmap = new Bitmap(iq.Width, iq.Height);
                    Measure($"{count:N0} blocks, axis {axis}, paint, lines {trajectory}", () =>
                    {
                        phase.DrawToBitmap(phaseBitmap, phase.ClientRectangle);
                        iq.DrawToBitmap(iqBitmap, iq.ClientRectangle);
                    }, 8);
                }
            }
        }
    }

    private static void Measure(string name, Action action, int iterations)
    {
        for (var i = 0; i < 5; i++) action();
        var timings = new double[iterations];
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            var start = Stopwatch.GetTimestamp();
            action();
            timings[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        var allocated = (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
        Array.Sort(timings);
        Console.WriteLine($"{name}: median {timings[iterations / 2]:F3} ms, p95 {timings[(int)((iterations - 1) * 0.95)]:F3} ms, {allocated:N0} B/call");
    }

    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
}
