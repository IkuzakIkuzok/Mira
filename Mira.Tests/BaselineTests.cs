using Mira.Core.Analysis;

namespace Mira.Tests;

/// <summary>Shared baseline fitting and correction used by spectra and mean waveforms.</summary>
[Trait("Category", "Core")]
public sealed class BaselineTests
{
    private static readonly double[] Samples = [1, 2, 4];

    [Fact]
    public void NoneKeepsRawSamples()
    {
        var baseline = Baseline.Fit(Samples, Preprocessing.None, 0, TestContext.Current.CancellationToken);
        for (var k = 0; k < Samples.Length; k++) Assert.Equal(Samples[k], baseline.Correct(Samples[k], k));
    }

    [Fact]
    public void RemoveMeanSubtractsTheMean()
    {
        var baseline = Baseline.Fit(Samples, Preprocessing.RemoveMean, 0, TestContext.Current.CancellationToken);
        for (var k = 0; k < Samples.Length; k++) Assert.Equal(Samples[k] - 7.0 / 3, baseline.Correct(Samples[k], k), 12);
    }

    [Fact]
    public void LinearDetrendRemovesTheLeastSquaresLine()
    {
        var baseline = Baseline.Fit(Samples, Preprocessing.LinearDetrend, 0, TestContext.Current.CancellationToken);
        var residuals = Samples.Select((s, k) => baseline.Correct(s, k)).ToArray();
        // Mean 7/3 and slope 1.5 about the center give residuals 1/6, -1/3, 1/6.
        Assert.Equal(1.0 / 6, residuals[0], 12);
        Assert.Equal(-1.0 / 3, residuals[1], 12);
        Assert.Equal(1.0 / 6, residuals[2], 12);
        Assert.Equal(0, residuals.Sum(), 12);
        Assert.Equal(0, residuals.Select((r, k) => (k - 1) * r).Sum(), 12);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void NonFiniteSamplesAreRejected(double invalid)
    {
        double[] samples = [1, invalid, 3];
        var error = Assert.Throws<InvalidDataException>(() => Baseline.Fit(samples, Preprocessing.None, 4, TestContext.Current.CancellationToken));
        Assert.Equal("Acquisition 5 contains a non-finite sample.", error.Message);
    }
}
