using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Core.IO;

namespace Mira.Tests;

[Trait("Category", "Core")]
public sealed class ClippedExclusionTests
{
    [Fact(DisplayName = "Clipped exclusion: raw flags, OFF compatibility, cached aggregation and equal shot/block weights")]
    public void LoadingAndAggregation()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mira-clipped-{Guid.NewGuid():N}.bin");
        try
        {
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(4); writer.Write(0.001); writer.Write(0.0); writer.Write(0.01); writer.Write(0.0); writer.Write(128.0);
                byte[][] samples = [[0, 128, 128, 128], [1, 254, 128, 128], [128, 128, 128, 255], [255, 0, 255, 0]];
                for (var n = 0; n < samples.Length; n++) { writer.Write(new DateTime(2026, 1, 1).AddSeconds(n).ToBinary()); writer.Write(samples[n]); }
            }
            var original = File.ReadAllBytes(path);
            var data = WaveformLoader.Load(path, cancellationToken: TestContext.Current.CancellationToken);
            Assert(data.Count == 4 && data.FlaggedCount == 3 && data.Waveforms.Select(w => w.ClippingFlags).SequenceEqual(
                [ClippingFlags.Lower, ClippingFlags.None, ClippingFlags.Upper, ClippingFlags.Lower | ClippingFlags.Upper]),
                "Retain lower, upper and combined endpoint flags independently for each acquisition.");
            Assert(data.LowerOnlyFlaggedCount == 1 && data.UpperOnlyFlaggedCount == 1 && data.BothFlaggedCount == 1,
                "The breakdown must count acquisitions once; repeated endpoints and Both must not inflate the totals.");
            Assert(!data.HasNonmonotonicTimes, "Increasing recording times must not be reported as nonmonotonic.");
            var all = SpectrumAnalyzer.Analyze(data, new(WindowFunction.Rectangular, Preprocessing.None), cancellationToken: TestContext.Current.CancellationToken);
            var unflaggedCopy = new WaveformSet("unflagged copy", data.Waveforms.Select(w => w with { ClippingFlags = ClippingFlags.None }), data.SampleInterval, data.TimeOrigin);
            Assert(unflaggedCopy.FlaggedCount == 0 && unflaggedCopy.LowerOnlyFlaggedCount == 0 && unflaggedCopy.UpperOnlyFlaggedCount == 0 && unflaggedCopy.BothFlaggedCount == 0,
                "A source without endpoint flags must have an empty breakdown.");
            var legacy = SpectrumAnalyzer.Analyze(unflaggedCopy, all.Settings, cancellationToken: TestContext.Current.CancellationToken);
            Assert(all.UsedCount == 4 && all.RmsAmplitudes.SequenceEqual(legacy.RmsAmplitudes) && all.Means.SequenceEqual(legacy.Means), "OFF must exactly match the previous unfiltered arithmetic.");
            var filtered = all.WithClippedExclusion(true, cancellationToken: TestContext.Current.CancellationToken);
            var initiallyFiltered = SpectrumAnalyzer.Analyze(data, all.Settings with { ExcludePossiblyClipped = true }, cancellationToken: TestContext.Current.CancellationToken);
            Assert(filtered.RmsAmplitudes.SequenceEqual(initiallyFiltered.RmsAmplitudes) && filtered.Means.SequenceEqual(initiallyFiltered.Means), "Initial analysis and later exclusion must use the same aggregation.");
            Assert(filtered.UsedCount == 1 && ReferenceEquals(filtered.Data, all.Data), "Exclusion must retain all source metadata.");
            Assert(ReferenceEquals(Coefficients(all), Coefficients(filtered)), "Toggling must share retained FFT storage.");
            for (var b = 0; b < all.Frequencies.Count; b++)
            {
                Near(filtered.Means[b], all.Coefficient(1, b));
                Near(filtered.RmsAmplitudes[b], all.Coefficient(1, b).Magnitude);
            }
            var restored = filtered.WithClippedExclusion(false, cancellationToken: TestContext.Current.CancellationToken);
            Assert(restored.Means.SequenceEqual(all.Means) && restored.RmsAmplitudes.SequenceEqual(all.RmsAmplitudes), "Returning to OFF must restore the same values exactly.");
            Assert(ReferenceEquals(filtered, filtered.WithClippedExclusion(true, cancellationToken: TestContext.Current.CancellationToken)), "An unchanged setting needs no aggregation or allocation.");
            Assert(IqCovariance.Analyze(filtered.Select(1, cancellationToken: TestContext.Current.CancellationToken).Points, cancellationToken: TestContext.Current.CancellationToken).Blocks == 1, "Single retained blocks preserve undefined covariance.");
            Assert(File.ReadAllBytes(path).SequenceEqual(original), "Loading and filtering must not change the measurement.");
        }
        finally { File.Delete(path); }

        Complex[] coefficients = [new(2, 1), new(100, 40), new(-1, 3), new(8, -2), new(70, -30)];
        var result = Analyze(coefficients, [false, true, false, false, true]);
        var included = new[] { coefficients[0], coefficients[2], coefficients[3] };
        var selected = result.WithClippedExclusion(true, cancellationToken: TestContext.Current.CancellationToken).Select(1, 2, cancellationToken: TestContext.Current.CancellationToken);
        Near(selected.Mean, included.Aggregate(Complex.Zero, (a, b) => a + b) / 3);
        Near(selected.RmsAmplitude, Math.Sqrt(included.Sum(c => c.Magnitude * c.Magnitude) / 3));
        Assert(selected.Points.Select(p => p.UsedAcquisitions).SequenceEqual([1, 2]), "Retain each nonempty block's actual used count.");
        Near(selected.Points[0].Coefficient, coefficients[0]);
        Near(selected.Points[1].Coefficient, (coefficients[2] + coefficients[3]) / 2);
        Near(selected.Points.Select(p => p.Coefficient * p.UsedAcquisitions).Aggregate(Complex.Zero, (a, b) => a + b) / 3, selected.Mean);
        var covariance = IqCovariance.Analyze(selected.Points, cancellationToken: TestContext.Current.CancellationToken);
        Near(covariance.Mean!.Value, (selected.Points[0].Coefficient + selected.Points[1].Coefficient) / 2);
        Assert((covariance.Mean.Value - selected.Mean).Magnitude > 0.1, "Covariance uses equal block weights, independently of the acquisition-weighted mean.");
    }

    [Fact(DisplayName = "Clipped exclusion: fixed intervals, empty blocks, unwrap, all-empty spectra, CSV and cancellation")]
    public void BlocksAndEmptyPopulations()
    {
        var flags = new bool[215];
        foreach (var n in new[] { 0, 1, 50, 98, 99, 100, 199, 214 }) flags[n] = true;
        var result = Analyze([.. Enumerable.Range(0, 215).Select(n => new Complex(n + 1, n % 7))], flags);
        var before = result.Select(1, 100, cancellationToken: TestContext.Current.CancellationToken);
        var filtered = result.WithClippedExclusion(true, cancellationToken: TestContext.Current.CancellationToken);
        var after = filtered.Select(1, 100, cancellationToken: TestContext.Current.CancellationToken);
        Assert(after.Points.Select(p => (p.FirstAcquisition, p.LastAcquisition, p.UsedAcquisitions)).SequenceEqual([(1, 100, 95), (101, 200, 98), (201, 215, 14)]), "Exclusion must not compact, refill or shift original block boundaries.");
        for (var i = 0; i < before.Points.Count; i++)
        {
            var a = before.Points[i]; var b = after.Points[i];
            Assert(a.AcquisitionCenter == b.AcquisitionCenter && a.ElapsedSeconds == b.ElapsedSeconds && a.FirstRecordedAt == b.FirstRecordedAt && a.LastRecordedAt == b.LastRecordedAt, "Block position and timestamps must be based on the original interval, even when its endpoints are excluded.");
        }

        var angles = new[] { 170.0, 170, 20, 20, -170, -170 };
        var gaps = Analyze([.. angles.Select(a => Complex.FromPolarCoordinates(1, a * Math.PI / 180))], [false, false, true, true, false, false]).WithClippedExclusion(true, cancellationToken: TestContext.Current.CancellationToken);
        var gapPoints = gaps.Select(1, 2, unwrap: true, cancellationToken: TestContext.Current.CancellationToken);
        Assert(gapPoints.TotalBlocks == 3 && gapPoints.Points.Count == 2 && gapPoints.Points[1].BlockIndex == 2 && gapPoints.Points[1].FirstAcquisition == 5, "An empty block has no fabricated point; later block identities remain original.");
        Near(gapPoints.Points[1].PhaseDegrees!.Value, -170);
        Assert(gapPoints.Points[0].Segment != gapPoints.Points[1].Segment, "Empty blocks must separate trajectory segments even after display decimation.");

        var empty = Analyze([Complex.One, Complex.One, Complex.One], [true, true, true]).WithClippedExclusion(true, cancellationToken: TestContext.Current.CancellationToken);
        var selection = empty.Select(1, 2, unwrap: true, cancellationToken: TestContext.Current.CancellationToken);
        Assert(empty.UsedCount == 0 && empty.RmsAmplitudes.All(double.IsNaN) && empty.Means.All(c => double.IsNaN(c.Real)), "No data is undefined, not a zero-amplitude measurement.");
        Assert(!selection.IsDefined && selection.Points.Count == 0 && selection.TotalBlocks == 2 && selection.Residual is null, "All-empty selections retain interval counts without fake means or phases.");
        Assert(!IqCovariance.Analyze(selection.Points, cancellationToken: TestContext.Current.CancellationToken).IsDefined, "No included blocks means no covariance.");
        using var csv = new StringWriter();
        CsvExporter.WriteSpectrum(csv, empty);
        Assert(csv.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).All(row => row.TrimEnd('\r').EndsWith(",,")), "Undefined spectral amplitudes must export as empty fields.");
        using var detailCsv = new StringWriter();
        CsvExporter.WriteSelectedFrequency(detailCsv, gapPoints);
        var rows = detailCsv.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert(rows.Length == 3 && rows[2].Split(',')[1] == "5", "CSV must use the active population and original acquisition ranges.");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        foreach (var exclude in new[] { false, true })
        {
            try { filtered.WithClippedExclusion(exclude, canceled.Token); throw new Exception("Cancellation was ignored."); }
            catch (OperationCanceledException ex) when (ex.CancellationToken == canceled.Token) { }
        }
    }

    internal static void Benchmark(string path)
    {
        var data = WaveformLoader.Load(path);
        var all = SpectrumAnalyzer.Analyze(data, new());
        var on = all.WithClippedExclusion(true);
        Console.WriteLine($"Clipping benchmark: Total {data.Count}, Flagged {data.FlaggedCount}, Used {on.UsedCount}, samples {data.SampleCount}.");
        Measure("Full FFT + aggregation", () => SpectrumAnalyzer.Analyze(data, new()), 8);
        Measure("Exclude ON aggregation only", () => all.WithClippedExclusion(true), 20);
        Measure("Exclude OFF aggregation only", () => on.WithClippedExclusion(false), 20);
        Measure("Selection OFF, block 1", () => all.Select(6), 100);
        Measure("Selection ON, block 1", () => on.Select(6), 100);
        Measure("Selection ON, block 100", () => on.Select(6, 100), 100);
    }

    private static void Measure<T>(string label, Func<T> action, int count)
    {
        for (var i = 0; i < 3; i++) action();
        var times = new double[count];
        var before = GC.GetTotalAllocatedBytes(precise: true);
        for (var i = 0; i < count; i++)
        {
            var start = Stopwatch.GetTimestamp();
            GC.KeepAlive(action());
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        var bytes = (GC.GetTotalAllocatedBytes(precise: true) - before) / count;
        Array.Sort(times);
        Console.WriteLine($"{label}: median {times[count / 2]:F3} ms, {bytes:N0} B/call across all managed threads.");
    }

    private static SpectrumResult Analyze(Complex[] coefficients, bool[] flags)
    {
        var data = new WaveformSet("known coefficients", coefficients.Select((c, n) => new Waveform(Enumerable.Range(0, 16)
            .Select(k => c.Real * Math.Cos(Math.Tau * k / 16) - c.Imaginary * Math.Sin(Math.Tau * k / 16)).ToArray(), new DateTime(2026, 1, 1).AddSeconds(n * n))
            { ClippingFlags = flags[n] ? (ClippingFlags)(1 + n % 3) : ClippingFlags.None }), 0.001, 0);
        return SpectrumAnalyzer.Analyze(data, new(WindowFunction.Rectangular, Preprocessing.None));
    }

    private static object Coefficients(SpectrumResult result) => typeof(SpectrumResult).GetField("_coefficients", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(result)!;
    private static void Near(Complex actual, Complex expected) => Assert((actual - expected).Magnitude < 1e-10, $"Expected {expected}, got {actual}.");
    private static void Near(double actual, double expected) => Assert(double.IsFinite(actual) && Math.Abs(actual - expected) < 1e-10, $"Expected {expected}, got {actual}.");
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
