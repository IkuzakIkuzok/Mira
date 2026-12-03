using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Core.IO;
using System.Diagnostics;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Opt-in timings for raw-mean calculation, cached trend preparation and rendering, without timing assertions.</summary>
internal static class LongTermRenderingBenchmark
{
    internal static void Run(string sample)
    {
        foreach (var data in new[] { WaveformLoader.Load(sample), LongTermUiTests.Synthetic(100000, "large mean trend") })
        {
            Console.WriteLine($"Source: {data.Count:N0} acquisitions × {data.SampleCount:N0} samples; {data.FlaggedCount:N0} flagged.");
            WaveformSet fresh = null!;
            Measure("Initial raw means", () => GC.KeepAlive(fresh.GetMeanVoltages()),
                () => fresh = new(data.Source, data.Waveforms, data.SampleInterval, data.TimeOrigin));
            data.GetMeanVoltages();
            Measure("Cached raw means", () => GC.KeepAlive(data.GetMeanVoltages()));
            foreach (var exclude in new[] { false, true })
                Measure($"Population + both display arrays, exclusion {exclude}",
                    () => GC.KeepAlive(new LongTermPlotData(LongTermAnalysis.Create(data, exclude))));

            using var form = new LongTermAnalysisForm { ShowInTaskbar = false, Opacity = 0 };
            var prepared = new LongTermPlotData(LongTermAnalysis.Create(data, false));
            typeof(LongTermAnalysisForm).GetField("_plotData", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, prepared);
            var render = typeof(LongTermAnalysisForm).GetMethod("RenderPlot", BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Action>(form);
            var mode = Field<ComboBox>(form, "_mode");
            var plot = Field<PlotView>(form, "_plot");
            form.Show(); render(); Application.DoEvents();
            Measure("Apply prepared data to UI", render);
            Measure("Switch Absolute / Relative", () => mode.SelectedIndex = 1 - mode.SelectedIndex);
            using var bitmap = new Bitmap(plot.Width, plot.Height);
            Measure($"Paint {prepared.Absolute.Count:N0} displayed points", () => plot.DrawToBitmap(bitmap, plot.ClientRectangle));
        }
    }

    /// <summary>Excludes source construction, file loading, task scheduling and unrelated threads from each measurement.</summary>
    private static void Measure(string name, Action action, Action? setup = null)
    {
        const int iterations = 15;
        for (var i = 0; i < 3; i++) { setup?.Invoke(); action(); }
        var timings = new double[iterations];
        long allocated = 0;
        for (var i = 0; i < iterations; i++)
        {
            setup?.Invoke();
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            action();
            timings[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            allocated += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Array.Sort(timings);
        Console.WriteLine($"{name}: median {timings[iterations / 2]:F4} ms, {allocated / iterations:N0} B/call");
    }

    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
}
