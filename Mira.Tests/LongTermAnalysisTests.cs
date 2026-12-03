using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Core.IO;

namespace Mira.Tests;

[Trait("Category", "Core")]
public sealed class LongTermAnalysisTests
{
    private static readonly double[] PopulationSamples = [1.0, 3.0];

    [Fact(DisplayName = "Long-term means: voltage calibration, cached raw means and independence from FFT/selection settings")]
    public void CalibratedMeansAndSettings()
    {
        var file = Path.Combine(Path.GetTempPath(), $"mira-means-{Guid.NewGuid():N}.bin");
        try
        {
            using (var writer = new BinaryWriter(File.Create(file)))
            {
                writer.Write(4); writer.Write(0.001); writer.Write(-0.002); writer.Write(0.002); writer.Write(0.1); writer.Write(100.0);
                byte[][] values = [[120, 124, 128, 132], [100, 101, 103, 104], [0, 100, 200, 255]];
                double[] seconds = [0, 1.75, 7.5];
                for (var i = 0; i < values.Length; i++) { writer.Write(new DateTime(2026, 1, 1).AddSeconds(seconds[i]).ToBinary()); writer.Write(values[i]); }
            }
            var data = WaveformLoader.Load(file, cancellationToken: TestContext.Current.CancellationToken);
            File.Delete(file); // The cached source is sufficient; long-term analysis must not reopen the file.
            var means = data.GetMeanVoltages(cancellationToken: TestContext.Current.CancellationToken);
            Near(means[0], 0.152); Near(means[1], 0.104); Near(means[2], 0.1775);
            var originalSamples = data.Waveforms.Select(w => w.Samples.ToArray()).ToArray();
            foreach (var window in Enum.GetValues<WindowFunction>())
                foreach (var preprocess in Enum.GetValues<Preprocessing>())
                {
                    var spectrum = SpectrumAnalyzer.Analyze(data, new(window, preprocess), cancellationToken: TestContext.Current.CancellationToken);
                    spectrum.Select(0, cancellationToken: TestContext.Current.CancellationToken); spectrum.Select(1, 2, cancellationToken: TestContext.Current.CancellationToken); spectrum.Select(2, 3, cancellationToken: TestContext.Current.CancellationToken);
                    var trend = LongTermAnalysis.Create(data, false, cancellationToken: TestContext.Current.CancellationToken);
                    Assert(ReferenceEquals(means, data.GetMeanVoltages(cancellationToken: TestContext.Current.CancellationToken)), "FFT settings and frequency/block selections must reuse raw mean storage.");
                    Assert(trend.Points.Select(p => p.MeanVoltage).SequenceEqual(means), "Long-term means must precede preprocessing and windowing.");
                    Assert(trend.Points.Select(p => p.ElapsedSeconds).SequenceEqual([0.0, 1.75, 7.5]), "Elapsed coordinates must retain actual irregular recording intervals.");
                }
            for (var i = 0; i < data.Count; i++) Assert(data.Waveforms[i].Samples.Span.SequenceEqual(originalSamples[i]), "Mean inspection must not modify sample storage.");
            var included = LongTermAnalysis.Create(data, true, cancellationToken: TestContext.Current.CancellationToken);
            Assert(included.UsedCount == 2 && included.Points.Count == 2, "The existing raw clipping flag must govern inclusion.");
            Near(included.OverallMean!.Value, 0.128);
        }
        finally { if (File.Exists(file)) File.Delete(file); }

        var baseline = new WaveformSet("baseline", Enumerable.Range(0, 5).Select(i => new Waveform(
            Enumerable.Range(0, 128).Select(k => 0.5 + i * 0.0001 + 0.01 * Math.Sin(Math.Tau * 8 * k / 128)).ToArray(), new DateTime(2026, 1, 1).AddSeconds(i))), 0.001, 0);
        var removed = SpectrumAnalyzer.Analyze(baseline, new(WindowFunction.Rectangular, Preprocessing.RemoveMean), cancellationToken: TestContext.Current.CancellationToken);
        Near(removed.RmsAmplitudes[0], 0);
        var raw = LongTermAnalysis.Create(baseline, false, cancellationToken: TestContext.Current.CancellationToken);
        for (var i = 0; i < raw.Points.Count; i++) Near(raw.Points[i].MeanVoltage, 0.5 + i * 0.0001);
        Near(raw.OverallMean!.Value, 0.5002);
    }

    [Fact(DisplayName = "Long-term means: irregular/missing times, clipping populations, gaps, invalid values and cancellation")]
    public void PopulationsTimesAndInvalidData()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime?[] times = [start, start.AddSeconds(2), null, start.AddSeconds(9), start.AddSeconds(8), start.AddSeconds(20)];
        var data = new WaveformSet("gaps", Enumerable.Range(0, 6).Select(i => new Waveform(new[] { 0.5 + i * 0.001, 0.5 + i * 0.001 }, times[i])
        { ClippingFlags = i switch { 0 => ClippingFlags.Lower, 3 => ClippingFlags.Upper, 4 => ClippingFlags.Lower | ClippingFlags.Upper, _ => ClippingFlags.None } }), 0.001, 0);
        var all = LongTermAnalysis.Create(data, false, cancellationToken: TestContext.Current.CancellationToken);
        Assert(all.UsedCount == 6 && all.MissingTimeCount == 1 && all.Points.Select(p => p.AcquisitionIndex).SequenceEqual([0, 1, 3, 4, 5]), "Missing timestamps must not compact acquisition identities.");
        Assert(data.HasNonmonotonicTimes, "The source must report a decrease between comparable times, skipping missing ones.");
        Assert(all.HasNonmonotonicTimes && all.Points[2].ElapsedSeconds == 9 && all.Points[3].ElapsedSeconds == 8, "Nonmonotonic timestamps must remain in file order.");
        Assert(all.Points[1].Segment != all.Points[2].Segment, "Missing times must break the polyline.");
        var filtered = LongTermAnalysis.Create(data, true, cancellationToken: TestContext.Current.CancellationToken);
        Assert(filtered.UsedCount == 3 && filtered.Points.Select(p => p.AcquisitionIndex).SequenceEqual([1, 5]), "Exclusion must use the main population and retain original indices.");
        Near(filtered.Points[0].ElapsedSeconds, 2);
        Near(filtered.OverallMean!.Value, (0.501 + 0.502 + 0.505) / 3); // Includes the used shot without a timestamp.
        Assert(filtered.Points[0].Segment != filtered.Points[1].Segment, "Consecutive exclusions must break lines.");
        Assert(ReferenceEquals(data.GetMeanVoltages(cancellationToken: TestContext.Current.CancellationToken), data.GetMeanVoltages(cancellationToken: TestContext.Current.CancellationToken)), "Exclusion must not recompute raw means.");

        var none = new WaveformSet("no time origin", [new(new double[] { 1, 1 }, null), new(new double[] { 3, 3 }, start)], 1, 0);
        var noTimes = LongTermAnalysis.Create(none, false, cancellationToken: TestContext.Current.CancellationToken);
        Assert(noTimes.Points.Count == 0 && noTimes.MissingTimeCount == 2, "A missing first timestamp must not invent an origin or uniform spacing.");
        Near(noTimes.OverallMean!.Value, 2);
        var incompatible = new WaveformSet("incompatible", [new(new double[] { 1, 1 }, start), new(new double[] { 2, 2 }, DateTime.SpecifyKind(start, DateTimeKind.Unspecified))], 1, 0);
        Assert(LongTermAnalysis.Create(incompatible, false, cancellationToken: TestContext.Current.CancellationToken).MissingTimeCount == 1, "Reuse the existing timestamp-kind compatibility rules.");

        var invalid = new WaveformSet("invalid means", [new(new[] { double.NaN, 2 }, start), new(new[] { double.PositiveInfinity, 1 }, start), new(new[] { 1.0, 3 }, start)], 1, 0);
        var invalidResult = LongTermAnalysis.Create(invalid, false, cancellationToken: TestContext.Current.CancellationToken);
        Assert(invalidResult.InvalidMeanCount == 2 && invalidResult.Points.Count == 1, "Invalid source values must not produce plotted NaNs or poison the valid reference.");
        Near(invalidResult.OverallMean!.Value, 2);
        var extremes = new WaveformSet("extremes", [new(new[] { double.MaxValue, -double.MaxValue }, start)], 1, 0);
        Near(extremes.GetMeanVoltages(cancellationToken: TestContext.Current.CancellationToken)[0], 0);

        foreach (var used in new[] { 0, 1, 3 })
        {
            var set = new WaveformSet("population", Enumerable.Range(0, 3).Select(i => new Waveform(PopulationSamples, start.AddSeconds(i))
            { ClippingFlags = i >= used ? (ClippingFlags)(1 + i % 3) : ClippingFlags.None }), 1, 0);
            var trend = LongTermAnalysis.Create(set, true, cancellationToken: TestContext.Current.CancellationToken);
            Assert(trend.UsedCount == used && trend.Points.Count == used && trend.OverallMean.HasValue == (used > 0), "Zero/one/all included populations must retain their correct validity.");
            if (used == 3) Assert(trend.Points.SequenceEqual(LongTermAnalysis.Create(set, false, cancellationToken: TestContext.Current.CancellationToken).Points), "With no flags, ON and OFF must be identical.");
        }
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var uncached = new WaveformSet("canceled", [new(new double[] { 2, 4 }, start)], 1, 0);
        foreach (var source in new[] { data, uncached })
        {
            try { LongTermAnalysis.Create(source, false, canceled.Token); throw new Exception("Cancellation was ignored."); }
            catch (OperationCanceledException ex) when (ex.CancellationToken == canceled.Token) { }
        }
        Near(uncached.GetMeanVoltages(cancellationToken: TestContext.Current.CancellationToken)[0], 3);
    }

    private static void Near(double actual, double expected) => Assert(double.IsFinite(actual) && Math.Abs(actual - expected) < 1e-11, $"Expected {expected:R}, got {actual:R}.");
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
