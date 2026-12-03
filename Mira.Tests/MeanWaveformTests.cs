using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Core.IO;

namespace Mira.Tests;

[Trait("Category", "Core")]
public sealed class MeanWaveformTests
{
    private static readonly double[] SecondAcquisition = [1, 3];

    [Theory]
    [InlineData(Preprocessing.None)]
    [InlineData(Preprocessing.RemoveMean)]
    public void IndependentAcquisitionAverage(Preprocessing preprocessing)
    {
        double[][] samples = [[1, 4, 2, 8, 5], [9, 3, 6, 1, 2], [-2, 7, 3, -4, 6]];
        var data = Set(samples);
        var result = MeanWaveform.Create(data, preprocessing, false, TestContext.Current.CancellationToken);
        Assert.Same(data, result.Data);
        Assert.Equal(preprocessing, result.Preprocessing);
        Assert.False(result.ExcludePossiblyClipped);
        Assert.Equal(3, result.UsedCount);
        for (var k = 0; k < 5; k++) Near(result.Voltages[k], samples.Average(row => row[k] - (preprocessing == Preprocessing.None ? 0 : row.Average())));
        Assert.True(((IList<double>)result.Voltages).IsReadOnly);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)result.Voltages)[0] = 100);
    }

    [Fact]
    public void IndependentLeastSquaresBaseline()
    {
        double[] signal = [1, -2, 4, 3, -1, 5, 2];
        var data = Set([.. Enumerable.Range(0, 3).Select(n => signal.Select((s, k) => 10 * n + (n - 1) * 3 * k + s).ToArray())]);
        var result = MeanWaveform.Create(data, Preprocessing.LinearDetrend, false, TestContext.Current.CancellationToken);
        var xMean = Enumerable.Range(0, signal.Length).Average();
        var yMean = signal.Average();
        var slope = signal.Select((y, k) => (k - xMean) * (y - yMean)).Sum() /
            Enumerable.Range(0, signal.Length).Sum(k => (k - xMean) * (k - xMean));
        for (var k = 0; k < signal.Length; k++) Near(result.Voltages[k], signal[k] - yMean - slope * (k - xMean));
    }

    [Fact]
    public void ClippingControlsPopulation()
    {
        double[][] samples = [[1, 3, 2, 4, 5], [10, 20, 30, 40, 50], [3, 1, 4, 2, 5]];
        var data = new WaveformSet("flags", samples.Select((s, n) => new Waveform(s, null) { ClippingFlags = n == 1 ? ClippingFlags.Lower : ClippingFlags.None }), 0.1, -1);
        foreach (var exclude in new[] { false, true })
        {
            var result = MeanWaveform.Create(data, Preprocessing.None, exclude, TestContext.Current.CancellationToken);
            Assert.Equal(exclude ? 2 : 3, result.UsedCount);
            Assert.Equal(exclude, result.ExcludePossiblyClipped);
            for (var k = 0; k < 5; k++) Near(result.Voltages[k], exclude ? (samples[0][k] + samples[2][k]) / 2 : samples.Average(s => s[k]));
        }
        var flagged = new WaveformSet("all flagged", data.Waveforms.Select(w => w with { ClippingFlags = ClippingFlags.Lower }), 0.1, -1);
        var empty = MeanWaveform.Create(flagged, Preprocessing.RemoveMean, true, TestContext.Current.CancellationToken);
        Assert.Equal(0, empty.UsedCount);
        Assert.Empty(empty.Voltages);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void OnlyIncludedSamplesAreValidated(double invalid)
    {
        var data = new WaveformSet("invalid", [new(new double[] { 1, 3 }, null), new(new double[] { invalid, 4 }, null) { ClippingFlags = ClippingFlags.Lower }], 1, 0);
        foreach (var preprocessing in Enum.GetValues<Preprocessing>())
        {
            var error = Assert.Throws<InvalidDataException>(() => MeanWaveform.Create(data, preprocessing, false, TestContext.Current.CancellationToken));
            Assert.Contains("Acquisition 2", error.Message);
            Assert.Equal(1, MeanWaveform.Create(data, preprocessing, true, TestContext.Current.CancellationToken).UsedCount);
        }
    }

    [Fact]
    public void PreconditionsAndCancellation()
    {
        var data = Set([[1, 2]]);
        Assert.Throws<ArgumentNullException>(() => MeanWaveform.Create(null!, Preprocessing.None, false, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => MeanWaveform.Create(data, (Preprocessing)99, false, TestContext.Current.CancellationToken));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => MeanWaveform.Create(data, Preprocessing.None, false, canceled.Token));
    }

    [Fact]
    public void SampleAveragePreservesInput()
    {
        var data = WaveformLoader.Load(TestEnvironment.SamplePath, cancellationToken: TestContext.Current.CancellationToken);
        var samples = data.Waveforms.Select(w => w.Samples.ToArray()).ToArray();
        var means = samples.Select(s => s.Average()).ToArray();
        var result = MeanWaveform.Create(data, Preprocessing.RemoveMean, false, TestContext.Current.CancellationToken);
        Assert.Equal(data.SampleCount, result.Voltages.Count);
        for (var k = 0; k < data.SampleCount; k++) Near(result.Voltages[k], samples.Select((s, n) => s[k] - means[n]).Average());
        for (var n = 0; n < data.Count; n++) Assert.True(data.Waveforms[n].Samples.Span.SequenceEqual(samples[n]));
    }

    [Theory]
    [InlineData(Preprocessing.None)]
    [InlineData(Preprocessing.RemoveMean)]
    [InlineData(Preprocessing.LinearDetrend)]
    public void RangeAverageUsesOriginalIndicesAndIndependentBaselines(Preprocessing preprocessing)
    {
        double[][] samples = [[100, 200, 300], [2, 8, 5], [80, 90, 70], [-3, 6, 0], [900, 800, 700]];
        var data = new WaveformSet("range", samples.Select((s, n) => new Waveform(s, null)
            { ClippingFlags = n == 2 ? ClippingFlags.Lower : ClippingFlags.None }), 0.1, -1);
        var result = MeanWaveform.Create(data, preprocessing, true, 1, 3, TestContext.Current.CancellationToken);
        Assert.Equal(1, result.FirstAcquisition);
        Assert.Equal(3, result.AcquisitionCount);
        Assert.Equal(2, result.UsedCount);
        for (var k = 0; k < 3; k++)
        {
            var expected = new[] { samples[1], samples[3] }.Average(row => row[k] -
                (preprocessing == Preprocessing.None ? 0 : row.Average()) -
                (preprocessing == Preprocessing.LinearDetrend ? (row[2] - row[0]) / 2 * (k - 1) : 0));
            Near(result.Voltages[k], expected);
        }
        var empty = MeanWaveform.Create(data, preprocessing, true, 2, 1, TestContext.Current.CancellationToken);
        Assert.Equal(0, empty.UsedCount);
        Assert.Empty(empty.Voltages);
        var whole = MeanWaveform.Create(data, preprocessing, true, TestContext.Current.CancellationToken);
        Assert.Equal(0, whole.FirstAcquisition);
        Assert.Equal(data.Count, whole.AcquisitionCount);
        Assert.Equal(whole.Voltages, MeanWaveform.Create(data, preprocessing, true, 0, data.Count, TestContext.Current.CancellationToken).Voltages);
    }

    [Fact]
    public void RangeValidationAndCancellation()
    {
        var data = Set([[double.NaN, 2], [1, 3], [double.PositiveInfinity, 4]]);
        Assert.Equal(SecondAcquisition, MeanWaveform.Create(data, Preprocessing.None, false, 1, 1, TestContext.Current.CancellationToken).Voltages);
        Assert.Throws<InvalidDataException>(() => MeanWaveform.Create(data, Preprocessing.None, false, 0, 2, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => MeanWaveform.Create(data, Preprocessing.None, false, 1, 2, TestContext.Current.CancellationToken));
        foreach (var (first, count) in new[] { (-1, 1), (0, 0), (2, 2), (1, int.MaxValue), (int.MaxValue, 1) })
            Assert.Throws<ArgumentOutOfRangeException>(() => MeanWaveform.Create(data, Preprocessing.None, false, first, count, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentNullException>(() => MeanWaveform.Create(null!, Preprocessing.None, false, 0, 1, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => MeanWaveform.Create(data, (Preprocessing)99, false, 1, 1, TestContext.Current.CancellationToken));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => MeanWaveform.Create(data, Preprocessing.None, false, 1, 1, canceled.Token));
    }

    private static WaveformSet Set(double[][] samples) => new("synthetic", samples.Select(s => new Waveform(s, null)), 0.01, -0.02);
    private static void Near(double actual, double expected) => Assert.True(double.IsFinite(actual) && Math.Abs(actual - expected) <= Math.Max(1e-15, Math.Abs(expected) * 1e-12), $"Expected {expected:R}, got {actual:R}.");
}
