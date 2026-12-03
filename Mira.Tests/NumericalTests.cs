using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Core.IO;
using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;

namespace Mira.Tests;

/// <summary>Numerical and binary-reader regressions originally hosted by the console runner.</summary>
[Trait("Category", "Core")]
public sealed class NumericalTests
{
    [Fact(DisplayName = "Existing FFT: direct DFT agreement and inverse, including optimized 2499")]
    public void FftAgreesWithDirectDftAndInverse()
    {
        foreach (var length in new[] { 2, 3, 4, 7, 16, 63, 128, 2499 })
        {
            var input = Enumerable.Range(0, length).Select(k => new Complex(Math.Sin(k * 0.37), Math.Cos(k * 0.19))).ToArray();
            var transformed = input.ToArray();
            FastFourierTransform.Forward(transformed);
            foreach (var bin in new[] { 0, 1, length / 3, length / 2, length - 1 }.Distinct())
            {
                var expected = Complex.Zero;
                for (var k = 0; k < length; k++) expected += input[k] * Complex.FromPolarCoordinates(1, -Math.Tau * bin * k / length);
                ComplexNear(transformed[bin], expected, 1e-8);
            }
            FastFourierTransform.Inverse(transformed);
            for (var k = 0; k < length; k++) ComplexNear(transformed[k], input[k], 1e-10);
        }
    }

    [Fact(DisplayName = "FFT windows: rectangular, periodic Hann and Hamming at endpoints and odd/even centers")]
    public void WindowNormalizationAtEndpointsAndCenters()
    {
        foreach (var length in new[] { 2, 3, 4, 7, 8, 63, 128, 2499 })
            foreach (var window in Enum.GetValues<WindowFunction>())
            {
                var positions = new[] { 0, 1, (length - 1) / 2, length / 2, length - 1 }.Distinct().ToArray();
                var data = new WaveformSet("window impulses", positions.Select(position =>
                {
                    var samples = new double[length];
                    samples[position] = 1;
                    return new Waveform(samples, null);
                }), 0.001, 0);
                var result = Analyze(data, window, Preprocessing.None);
                var gain = Mira.Tests.WindowWeightsTests.ExpectedSum(window, length);
                for (var n = 0; n < positions.Length; n++)
                {
                    var k = positions[n];
                    var weight = Mira.Tests.WindowWeightsTests.ReferenceWeight(window, k, length);
                    for (var bin = 0; bin < result.Frequencies.Count; bin++)
                    {
                        var scale = bin == 0 || length % 2 == 0 && bin == length / 2 ? 1 : 2;
                        var expected = Complex.FromPolarCoordinates(scale * weight / gain, -Math.Tau * bin * k / length);
                        ComplexNear(result.Coefficient(n, bin), expected, 1e-12);
                    }
                }
            }
    }

    [Fact(DisplayName = "Fixed sine: calibrated amplitude, cosine-reference phase and nonzero time origin")]
    public void SineAmplitudePhaseAndTimeOrigin()
    {
        foreach (var length in new[] { 128, 2499 })
            foreach (var window in Enum.GetValues<WindowFunction>())
            {
                var f = 7 / (length * 0.001);
                var data = Signal(length, 8, (_, t) => 0.023 * Math.Sin(Math.Tau * f * t + 0.43) + 0.7, origin: -0.0273);
                var result = Analyze(data, window);
                Near(result.Frequencies[7], f);
                Near(result.RmsAmplitudes[7], 0.023);
                ComplexNear(result.Means[7], Complex.FromPolarCoordinates(0.023, 0.43 - Math.PI / 2));
                Near(result.Select(7, cancellationToken: TestContext.Current.CancellationToken).Residual!.Value, 1);
            }
    }

    [Fact(DisplayName = "Uniform rotation, unwrap and two independent frequencies")]
    public void RotatingPhaseAndIndependentFrequencies()
    {
        var data = Signal(256, 24, (n, t) => 2 * Math.Cos(Math.Tau * 31.25 * t + n * Math.PI / 6)
            + 0.6 * Math.Cos(Math.Tau * 78.125 * t - 0.42));
        var result = Analyze(data);
        Near(result.RmsAmplitudes[8], 2);
        Near(result.CoherentAmplitudes[8], 0);
        Near(result.CoherentAmplitudes[20], 0.6);
        var selected = result.Select(8, unwrap: true, cancellationToken: TestContext.Current.CancellationToken);
        for (var i = 0; i < data.Count; i++)
        {
            Near(selected.Points[i].PhaseDegrees!.Value, i * 30, 1e-8);
            ComplexNear(selected.Points[i].Coefficient, Complex.FromPolarCoordinates(2, i * Math.PI / 6));
            Near(result.Select(20, cancellationToken: TestContext.Current.CancellationToken).Points[i].PhaseDegrees!.Value, -0.42 * 180 / Math.PI, 1e-8);
        }
    }

    [Fact(DisplayName = "Seeded random phase preserves RMS and reduces coherent amplitude with count")]
    public void RandomPhasePreservesRms()
    {
        var random = new Random(8241);
        var phases = Enumerable.Range(0, 2048).Select(_ => random.NextDouble() * Math.Tau).ToArray();
        var data = Signal(128, phases.Length, (n, t) => 0.5 * Math.Cos(Math.Tau * 62.5 * t + phases[n]));
        var result = Analyze(data);
        Near(result.RmsAmplitudes[8], 0.5);
        True(result.CoherentAmplitudes[8] < 0.025);
        var shortResult = Analyze(new WaveformSet("short", data.Waveforms.Take(8), data.SampleInterval, data.TimeOrigin));
        True(result.CoherentAmplitudes[8] < shortResult.CoherentAmplitudes[8]);
    }

    [Fact(DisplayName = "Block phase is arg(complex mean), incomplete final block and full mean weighting")]
    public void ComplexBlockMeansAndPartialBlocks()
    {
        double[] angles = [179, -179, 20, 40, 70];
        var result = Analyze(Signal(128, 5, (n, t) => (n + 1) * Math.Cos(Math.Tau * 62.5 * t + angles[n] * Math.PI / 180)));
        var selection = result.Select(8, 2, cancellationToken: TestContext.Current.CancellationToken);
        var expected = (Complex.FromPolarCoordinates(1, angles[0] * Math.PI / 180) + Complex.FromPolarCoordinates(2, angles[1] * Math.PI / 180)) / 2;
        ComplexNear(selection.Points[0].Coefficient, expected);
        Near(selection.Points[0].PhaseDegrees!.Value, expected.Phase * 180 / Math.PI);
        True(Math.Abs(selection.Points[0].PhaseDegrees!.Value) > 170);
        True(selection.Points.Count == 3 && selection.Points[^1].FirstAcquisition == 5 && selection.Points[^1].LastAcquisition == 5);
        Near(selection.Points[^1].Amplitude, 5);
        ComplexNear(result.Select(8, int.MaxValue, cancellationToken: TestContext.Current.CancellationToken).Points.Single().Coefficient, result.Means[8]);
        Throws<ArgumentOutOfRangeException>(() => result.Select(8, 0));
    }

    [Fact(DisplayName = "Elapsed time uses the first acquisition and averages actual recording times within blocks")]
    public void ElapsedTimeUsesAcquisitionOrigin()
    {
        var origin = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        double[] offsets = [0, 1.25, 9.5, -2, 20.125];
        var signal = Signal(128, offsets.Length, (_, t) => Math.Cos(Math.Tau * 62.5 * t));
        var data = new WaveformSet("irregular times", signal.Waveforms.Select((w, i) => w with { RecordedAt = origin.AddSeconds(offsets[i]) }),
            signal.SampleInterval, signal.TimeOrigin);
        True(data.FirstRecordedAt == origin.AddSeconds(-2), "The metadata range may start earlier than the first acquisition.");
        var result = Analyze(data);
        var individual = result.Select(8, cancellationToken: TestContext.Current.CancellationToken);
        for (var i = 0; i < offsets.Length; i++)
        {
            Near(data.ElapsedSeconds[i]!.Value, offsets[i]);
            Near(individual.Points[i].ElapsedSeconds!.Value, offsets[i]);
            ComplexNear(individual.Points[i].Coefficient, Complex.One);
        }
        var blocks = result.Select(8, 3, cancellationToken: TestContext.Current.CancellationToken);
        Near(blocks.Points[0].ElapsedSeconds!.Value, (0 + 1.25 + 9.5) / 3);
        Near(blocks.Points[1].ElapsedSeconds!.Value, (-2 + 20.125) / 2);
        Near(result.Select(8, int.MaxValue, cancellationToken: TestContext.Current.CancellationToken).Points.Single().ElapsedSeconds!.Value, offsets.Average());
    }

    [Fact(DisplayName = "Elapsed time handles missing timestamps and known or unspecified time zones")]
    public void MissingAndMixedZoneTimestamps()
    {
        var origin = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var signal = Signal(128, 3, (_, t) => Math.Cos(Math.Tau * 62.5 * t));
        WaveformSet WithTimes(params DateTime?[] times) => new("timestamp cases",
            signal.Waveforms.Select((w, i) => w with { RecordedAt = times[i] }), signal.SampleInterval, signal.TimeOrigin);
        var specified = WithTimes(origin, origin.AddSeconds(0.25).ToLocalTime(), origin.AddSeconds(0.75));
        Near(specified.ElapsedSeconds[1]!.Value, 0.25);
        Near(specified.ElapsedSeconds[2]!.Value, 0.75);
        var missingFirst = WithTimes(null, origin, origin.AddSeconds(1));
        True(missingFirst.ElapsedSeconds.All(t => t is null));
        True(Analyze(missingFirst).Select(8, cancellationToken: TestContext.Current.CancellationToken).Points.All(p => p.ElapsedSeconds is null));
        var missingMiddle = WithTimes(origin, null, origin.AddSeconds(2));
        var partial = Analyze(missingMiddle).Select(8, 2, cancellationToken: TestContext.Current.CancellationToken);
        True(partial.Points[0].ElapsedSeconds is null, "A missing timestamp must not silently reduce a block's time average.");
        Near(partial.Points[1].ElapsedSeconds!.Value, 2);
        var unspecified = DateTime.SpecifyKind(origin, DateTimeKind.Unspecified);
        var mixed = WithTimes(unspecified, unspecified.AddTicks(1), origin);
        Near(mixed.ElapsedSeconds[1]!.Value, 1e-7, 1e-12);
        True(mixed.ElapsedSeconds[2] is null, "Unknown time zones must not be guessed.");
    }

    [Fact(DisplayName = "DC, even Nyquist and odd highest positive bin use correct one-sided scaling")]
    public void OneSidedDcAndNyquistScaling()
    {
        var scale = new double[7];
        FastFourierTransform.FrequencyScale(scale, 7, false);
        True(scale.SequenceEqual([0, 1, 2, 3, -3, -2, -1]));
        var singleton = new double[1];
        FastFourierTransform.FrequencyScale(singleton, 7, true);
        Near(singleton[0], 0);
        var dc = Analyze(Signal(128, 1, (_, _) => 3.0), preprocessing: Preprocessing.None);
        Near(dc.RmsAmplitudes[0], 3);
        var nyquist = Analyze(Signal(128, 1, (_, t) => 2 * Math.Cos(Math.PI * t / 0.001)));
        Near(nyquist.RmsAmplitudes[^1], 2);
        var f = 1249 / 2.499;
        var odd = Analyze(Signal(2499, 1, (_, t) => 0.8 * Math.Cos(Math.Tau * f * t)));
        Near(odd.Frequencies[^1], f);
        Near(odd.RmsAmplitudes[^1], 0.8, 1e-9);
        True(odd.Frequencies[^1] < 500);
    }

    [Fact(DisplayName = "Zero/tiny amplitude, undefined residual, cancellation blocks and unwrap gaps")]
    public void WeakSignalsAndUnwrapGaps()
    {
        foreach (var amplitude in new[] { 0.0, 1e-16 })
        {
            var result = Analyze(Signal(128, 3, (_, t) => amplitude * Math.Cos(Math.Tau * 62.5 * t)));
            var selection = result.Select(8, cancellationToken: TestContext.Current.CancellationToken);
            True(selection.Residual is null);
            True(selection.Points.All(p => !p.IsReliable && p.PhaseDegrees is null));
            True(result.RmsAmplitudes.All(double.IsFinite));
        }
        var cancel = Analyze(Signal(128, 2, (n, t) => Math.Cos(Math.Tau * 62.5 * t + n * Math.PI)));
        True(cancel.Select(8, 2, cancellationToken: TestContext.Current.CancellationToken).Points[0].PhaseDegrees is null);
        double[] phases = [170, 190, 0, -170];
        var gaps = Analyze(Signal(128, 4, (n, t) => n == 2 ? 0 : Math.Cos(Math.Tau * 62.5 * t + phases[n] * Math.PI / 180)));
        var p = gaps.Select(8, unwrap: true, cancellationToken: TestContext.Current.CancellationToken).Points;
        Near(p[1].PhaseDegrees!.Value, 190);
        True(p[2].PhaseDegrees is null);
        Near(p[3].PhaseDegrees!.Value, -170);
    }

    [Fact(DisplayName = "Short records, linear detrend and invalid physical data")]
    public void ShortRecordsDetrendingAndInvalidData()
    {
        foreach (var window in Enum.GetValues<WindowFunction>())
            True(Analyze(Signal(2, 1, (_, t) => t), window).RmsAmplitudes.All(double.IsFinite));
        var detrended = Analyze(Signal(128, 2, (_, t) => 2.4 + 7.6 * t), preprocessing: Preprocessing.LinearDetrend);
        True(detrended.RmsAmplitudes.Max() < 1e-12);
        var single = Signal(1, 3, (n, _) => n);
        True(single.SampleCount == 1 && single.GetMeanVoltages(TestContext.Current.CancellationToken)[2] == 2 && single.Duration == 0.001);
        Throws<InvalidDataException>(() => Analyze(single));
        Throws<InvalidDataException>(() => _ = new WaveformSet("empty", [new(Array.Empty<double>(), null)], 0.1, 0));
        Throws<InvalidDataException>(() => Signal(8, 1, (_, _) => 1, dt: 0));
        Throws<InvalidDataException>(() => Analyze(Signal(8, 1, (_, _) => double.NaN)));
        Throws<InvalidDataException>(() => _ = new WaveformSet("bad", [new(new double[8], null), new(new double[9], null)], 0.1, 0));
    }

    [Fact(DisplayName = "Existing binary layout, unsigned voltage calibration, time and leaveOpen")]
    public void BinaryCalibrationAndStreamOwnership()
    {
        using var stream = new MemoryStream(Binary());
        using (var reader = new WaveformsReader(stream, true))
        {
            True(reader.WaveformCount == 2 && reader.WaveformLength == 4);
            var bytes = new byte[4]; var volts = new double[4];
            True(reader.TryRead(bytes, out var time));
            True(time == new DateTime(2026, 1, 1));
            reader.ConvertToVoltage(bytes, volts);
            Near(volts[0], 1.25); Near(volts[1], 1.5); Near(volts[3], 2);
            True(reader.TryRead(bytes, out _)); True(!reader.TryRead(bytes, out _));
        }
        True(stream.CanRead);
        var closed = new MemoryStream(Binary());
        new WaveformsReader(closed).Dispose();
        True(!closed.CanRead);
    }

    [Fact(DisplayName = "Truncated headers/payload/timestamp, invalid timestamps and metadata are rejected")]
    public void InvalidBinaryFilesAreRejected()
    {
        var bytes = Binary();
        foreach (var cut in new[] { 0, 1, 43, 45, 49, bytes.Length - 1 })
            Throws<InvalidDataException>(() => { using var reader = new WaveformsReader(new MemoryStream(bytes[..cut])); });
        Throws<InvalidDataException>(() => { using var reader = new WaveformsReader(new MemoryStream(Binary(points: -1))); });

        // Well-formed binaries are read by the reader regardless of whether they form a waveform set or can be analyzed.
        var unanalyzable = new[] { Binary(points: 1), Binary(dt: 1e-320), Binary(points: 0), Binary(dt: 0), Binary(dt: double.NaN), Binary(dt: double.PositiveInfinity) };
        foreach (var valid in unanalyzable)
        {
            using var reader = new WaveformsReader(new MemoryStream(valid));
            var buffer = new byte[reader.WaveformLength];
            True(reader.WaveformCount == 2 && reader.TryRead(buffer, out _) && reader.TryRead(buffer, out _) && !reader.TryRead(buffer, out _));
        }
        var path = Path.Combine(Path.GetTempPath(), $"mira-unanalyzable-{Guid.NewGuid():N}.bin");
        try
        {
            // One sample, or an interval whose Nyquist frequency overflows, is valid waveform data but not FFT input.
            foreach (var waveformOnly in unanalyzable[..2])
            {
                File.WriteAllBytes(path, waveformOnly);
                var data = WaveformLoader.Load(path, cancellationToken: TestContext.Current.CancellationToken);
                True(data.Count == 2 && double.IsFinite(data.Duration));
                Throws<InvalidDataException>(() => WaveformLoader.Load(path, checkShape: SpectrumAnalyzer.ValidateInput));
                Throws<InvalidDataException>(() => SpectrumAnalyzer.Analyze(data, new(WindowFunction.Rectangular, Preprocessing.None)));
            }
            // An empty record or an unusable sample interval violates the waveform set's own invariants.
            foreach (var invalid in unanalyzable[2..])
            {
                File.WriteAllBytes(path, invalid);
                Throws<InvalidDataException>(() => WaveformLoader.Load(path));
            }
        }
        finally { File.Delete(path); }
        Throws<InvalidDataException>(() =>
        {
            using var reader = new WaveformsReader(new MemoryStream(Binary(timestamp: long.MaxValue)));
            reader.TryRead(new byte[4], out _);
        });
    }

    [Fact(DisplayName = "Cancellation is honored by analyzer and selection")]
    public void CancellationIsHonored()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var data = Signal(128, 3, (_, t) => Math.Cos(t));
        Throws<OperationCanceledException>(() => SpectrumAnalyzer.Analyze(data, new(), cancellationToken: cancellation.Token));
        var result = Analyze(data);
        Throws<OperationCanceledException>(() => result.Select(2, cancellationToken: cancellation.Token));
    }

    [Fact(DisplayName = "Provided sample_data.bin: reader, full FFT, selection latency and input unchanged")]
    public void ProvidedSampleRemainsUnchanged()
    {
        var sample = TestEnvironment.SamplePath;
        var before = SHA256.HashData(File.ReadAllBytes(sample));
        var watch = Stopwatch.StartNew();
        var data = WaveformLoader.Load(sample, cancellationToken: TestContext.Current.CancellationToken);
        True(data.Count == 1000 && data.SampleCount == 2499, "Unexpected sample dimensions");
        var result = Analyze(data, WindowFunction.Hann);
        var peak = Enumerable.Range(1, result.Frequencies.Count - 1).MaxBy(b => result.RmsAmplitudes[b]);
        Near(result.RmsAmplitudes[peak], 0.00945055855, 1e-11);
        Near(result.CoherentAmplitudes[peak], 0.000350049969, 1e-12);
        var elapsed = watch.Elapsed;
        watch.Restart();
        for (var i = 0; i < 100; i++) result.Select(i % result.Frequencies.Count, i % 2 == 0 ? 1 : 100, cancellationToken: TestContext.Current.CancellationToken);
        True(result.Select(peak, cancellationToken: TestContext.Current.CancellationToken).Points.Count == 1000);
        True(result.Select(peak, 100, cancellationToken: TestContext.Current.CancellationToken).Points.Count == 10);
        True(result.RmsAmplitudes.All(double.IsFinite));
        True(result.Means.All(c => double.IsFinite(c.Real) && double.IsFinite(c.Imaginary)));
        True(result.CoherentAmplitudes.Zip(result.RmsAmplitudes).All(p => p.First <= p.Second + 1e-12));
        True(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(sample))));
        Console.WriteLine($"  Sample: {data.Count} x {data.SampleCount}, dt={data.SampleInterval:G8} s, t0={data.TimeOrigin:G8} s");
        Console.WriteLine($"  Records: {data.FirstRecordedAt:O} .. {data.LastRecordedAt:O}");
        Console.WriteLine($"  Peak: {result.Frequencies[peak]:G9} Hz, RMS={result.RmsAmplitudes[peak]:G9} V, coherent={result.CoherentAmplitudes[peak]:G9} V");
        Console.WriteLine($"  Load + FFT: {elapsed.TotalMilliseconds:F1} ms; 100 cached selections: {watch.Elapsed.TotalMilliseconds:F1} ms");
    }

    private static void True(bool value, string message = "Assertion failed") { if (!value) throw new Exception(message); }
    private static void Near(double actual, double expected, double tolerance = 1e-9)
    {
        if (!double.IsFinite(actual) || Math.Abs(actual - expected) > tolerance)
            throw new Exception($"Expected {expected:G17}, got {actual:G17} (tolerance {tolerance})");
    }
    private static void ComplexNear(Complex actual, Complex expected, double tolerance = 1e-9)
    { Near(actual.Real, expected.Real, tolerance); Near(actual.Imaginary, expected.Imaginary, tolerance); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }
    private static WaveformSet Signal(int length, int count, Func<int, double, double> signal, double dt = 0.001, double origin = 0)
        => new("synthetic", Enumerable.Range(0, count).Select(n => new Waveform(Enumerable.Range(0, length)
            .Select(k => signal(n, origin + k * dt)).ToArray(), new DateTime(2026, 1, 1).AddSeconds(n))), dt, origin);
    private static SpectrumResult Analyze(WaveformSet data, WindowFunction window = WindowFunction.Rectangular, Preprocessing preprocessing = Preprocessing.RemoveMean)
        => SpectrumAnalyzer.Analyze(data, new(window, preprocessing));

    private static byte[] Binary(int points = 4, double dt = 0.01, long? timestamp = null, int count = 2)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
        writer.Write(points); writer.Write(dt); writer.Write(-0.5); writer.Write(0.25); writer.Write(1.5); writer.Write(128.0);
        for (var n = 0; n < count; n++)
        {
            writer.Write(timestamp ?? new DateTime(2026, 1, 1).AddSeconds(n).ToBinary());
            writer.Write(Enumerable.Range(0, Math.Max(0, points)).Select(i => (byte)(127 + i)).ToArray());
        }
        return stream.ToArray();
    }
}
