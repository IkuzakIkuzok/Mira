using Mira.Core.Analysis;
using Mira.Core.Data;
using System.Collections.Concurrent;
using System.Numerics;

namespace Mira.Tests;

[Trait("Category", "Core")]
public sealed class ParallelAnalysisTests
{
    [Fact(DisplayName = "Parallel FFTs: single-acquisition reference, all settings and repeatable reductions")]
    public void NumericalResults()
    {
        foreach (var length in new[] { 2, 3, 63, 128, 2499 })
            foreach (var window in Enum.GetValues<WindowFunction>())
                foreach (var preprocessing in Enum.GetValues<Preprocessing>())
                {
                    // Cover short records and a non-power-of-two acquisition count.
                    var data = Signal(length, 65);
                    var settings = new AnalysisSettings(window, preprocessing);
                    var singles = data.Waveforms.Select(w => SpectrumAnalyzer.Analyze(
                        new WaveformSet("single acquisition", [w], data.SampleInterval, data.TimeOrigin), settings)).ToArray();
                    SpectrumResult? previous = null;
                    for (var repeat = 0; repeat < 3; repeat++)
                    {
                        var result = SpectrumAnalyzer.Analyze(data, settings, cancellationToken: TestContext.Current.CancellationToken);
                        Throws<IndexOutOfRangeException>(() => result.Coefficient(0, result.Frequencies.Count));
                        Throws<IndexOutOfRangeException>(() => result.Coefficient(data.Count - 1, result.Frequencies.Count));
                        for (var b = 0; b < result.Frequencies.Count; b++)
                        {
                            var sum = Complex.Zero;
                            var sumSquares = 0.0;
                            for (var n = 0; n < data.Count; n++)
                            {
                                var expected = singles[n].Coefficient(0, b);
                                Assert(result.Coefficient(n, b) == expected, "Parallel FFTs must preserve each acquisition's coefficients and index.");
                                sum += expected;
                                sumSquares += expected.Magnitude * expected.Magnitude;
                            }
                            var mean = sum / data.Count;
                            Assert((result.Means[b] - mean).Magnitude < 1e-10, "Coherent means must include every acquisition with equal weight.");
                            Assert(Math.Abs(result.RmsAmplitudes[b] - Math.Sqrt(sumSquares / data.Count)) < 1e-10, "RMS must include every acquisition with equal weight.");
                        }
                        if (previous is not null)
                            Assert(result.Means.SequenceEqual(previous.Means) && result.RmsAmplitudes.SequenceEqual(previous.RmsAmplitudes),
                                "Scheduling changes must not change the aggregated spectra, including rounding.");
                        previous = result;
                    }
                }
    }

    [Fact(DisplayName = "Parallel progress callbacks are serialized, monotonic and bounded")]
    public void Progress()
    {
        var values = new ConcurrentQueue<int>();
        var active = 0;
        var overlapping = 0;
        var progress = new CallbackProgress(value =>
        {
            if (Interlocked.Increment(ref active) != 1) Interlocked.Exchange(ref overlapping, 1);
            try
            {
                Thread.SpinWait(10_000);
                values.Enqueue(value);
            }
            finally { Interlocked.Decrement(ref active); }
        });
        SpectrumAnalyzer.Analyze(Signal(128, 512), new(), progress, cancellationToken: TestContext.Current.CancellationToken);
        var reports = values.ToArray();
        Assert(overlapping == 0, "IProgress callbacks must not overlap across FFT workers.");
        Assert(reports[0] == 0 && reports[^1] == 100 && reports.Length <= 101, "Progress must cover the complete analysis with bounded reports.");
        Assert(reports.Zip(reports.Skip(1)).All(p => p.First < p.Second), "Progress must advance without duplicates or reversals.");
    }

    [Fact(DisplayName = "Cancellation during parallel FFTs and ordered aggregation preserves the token")]
    public void Cancellation()
    {
        foreach (var threshold in new[] { 1, 90, 95 })
        {
            using var cancellation = new CancellationTokenSource();
            var reports = new ConcurrentQueue<int>();
            var progress = new CallbackProgress(value =>
            {
                reports.Enqueue(value);
                if (value >= threshold) cancellation.Cancel();
            });
            var error = Throws<OperationCanceledException>(() => SpectrumAnalyzer.Analyze(
                Signal(128, 512), new(), progress, cancellation.Token));
            Assert(error.CancellationToken == cancellation.Token, "Cancellation must preserve the caller's token.");
            Assert(reports.Last() < 100, "Canceled FFTs or aggregation must not report successful completion.");
        }
    }

    [Fact(DisplayName = "Parallel worker failures preserve invalid-data and allocation exception types")]
    public void WorkerErrors()
    {
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.MaxValue })
        {
            var data = new WaveformSet("invalid samples", Enumerable.Range(0, 64)
                .Select(_ => new Waveform(Enumerable.Repeat(value, 128).ToArray(), null)), 0.001, 0);
            var error = Throws<InvalidDataException>(() => SpectrumAnalyzer.Analyze(data, new(WindowFunction.Rectangular, Preprocessing.None)));
            Assert(error.Message.Contains("acquisition", StringComparison.OrdinalIgnoreCase), "Worker errors must retain the acquisition context.");
        }
        // Inject an allocation failure from a worker callback without exhausting the machine.
        var progress = new CallbackProgress(value => { if (value > 0) throw new OutOfMemoryException("Injected allocation failure."); });
        Throws<OutOfMemoryException>(() => SpectrumAnalyzer.Analyze(Signal(128, 64), new(), progress));
    }

    [Fact(DisplayName = "FFT concurrency respects processor count, acquisition count and estimated memory")]
    public void MemoryBudget()
    {
        Assert(AnalysisMemory.GetWorkerCount(2499, 1000, 8) == 8, "Ordinary measurements should use available processors.");
        Assert(AnalysisMemory.GetWorkerCount(2499, 1000, 1) == 1, "Single-core execution must remain supported.");
        Assert(AnalysisMemory.GetWorkerCount(2499, 2, 8) == 2, "There is no need for more workers than acquisitions.");
        Assert(AnalysisMemory.GetWorkerCount(2_000_000, 28, 64) == 1, "Near-budget measurements must avoid multiplying FFT scratch buffers.");
        Throws<InvalidDataException>(() => AnalysisMemory.GetWorkerCount(int.MaxValue, int.MaxValue, 64));
    }

    private static WaveformSet Signal(int length, int count) => new("parallel regression",
        Enumerable.Range(0, count).Select(n => new Waveform(Enumerable.Range(0, length).Select(k =>
            (0.2 + n * 0.03) * Math.Cos(Math.Tau * 7 * k / length + n * 0.73) +
            0.6 * Math.Sin(Math.Tau * 11 * k / length - n * 0.17) + n * 0.01 + k * (n % 5) * 0.0001).ToArray(), null)),
        0.001, -0.0273);

    private sealed class CallbackProgress(Action<int> callback) : IProgress<int>
    {
        public void Report(int value) => callback(value);
    }

    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
