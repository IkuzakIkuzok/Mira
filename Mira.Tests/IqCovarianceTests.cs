using System.Numerics;
using Mira.Core.Analysis;
using Mira.Core.Data;

namespace Mira.Tests;

[Trait("Category", "Core")]
public sealed class IqCovarianceTests
{
    [Fact(DisplayName = "I/Q covariance: circles, known ellipses, rotations and translations")]
    public void ShapesAndTransforms()
    {
        var circle = IqCovariance.Analyze(Ellipse(2, 2, 0, Complex.Zero), cancellationToken: TestContext.Current.CancellationToken);
        Near(circle.SdRatio!.Value, 1);
        Near(circle.Correlation!.Value, 0);
        Assert(circle.PrincipalAxisDegrees is null, "A circle has no stable principal direction.");
        Assert(IqCovariance.Analyze(Ellipse(1.01, 1, 0.4, Complex.Zero), cancellationToken: TestContext.Current.CancellationToken).PrincipalAxisDegrees is null,
            "Near-circular clouds must not imply a stable axis.");

        const double angle = -42 * Math.PI / 180;
        var points = Ellipse(3, 1, angle, Complex.Zero);
        var covariance = IqCovariance.Analyze(points, cancellationToken: TestContext.Current.CancellationToken);
        var major = 9 * 32.0 / 63;
        var minor = 32.0 / 63;
        var (sin, cos) = Math.SinCos(angle);
        Near(covariance.MajorVariance!.Value, major);
        Near(covariance.MinorVariance!.Value, minor);
        Near(covariance.VarianceI!.Value, major * cos * cos + minor * sin * sin);
        Near(covariance.VarianceQ!.Value, major * sin * sin + minor * cos * cos);
        Near(covariance.CovarianceIQ!.Value, (major - minor) * sin * cos);
        Near(covariance.SdRatio!.Value, 3);
        Near(covariance.PrincipalAxisDegrees!.Value, -42);
        Near(covariance.Correlation!.Value, covariance.CovarianceIQ.Value / Math.Sqrt(covariance.VarianceI.Value * covariance.VarianceQ.Value));

        var rotation = Complex.FromPolarCoordinates(1, 0.7);
        var rotated = IqCovariance.Analyze(Points(points.Select(p => p.Coefficient * rotation)), cancellationToken: TestContext.Current.CancellationToken);
        Near(rotated.MajorVariance!.Value, major);
        Near(rotated.MinorVariance!.Value, minor);
        Near(rotated.SdRatio!.Value, 3);
        Near(rotated.PrincipalAxisDegrees!.Value, -42 + 0.7 * 180 / Math.PI);
        Assert(Math.Abs(rotated.Correlation!.Value - covariance.Correlation.Value) > 0.2, "Coordinate correlation must change under rotation even when the SD ratio does not.");

        var shift = new Complex(12000, -8000);
        var translated = IqCovariance.Analyze(Points(points.Select(p => p.Coefficient + shift)), cancellationToken: TestContext.Current.CancellationToken);
        Near(translated.MajorVariance!.Value, major, 1e-10);
        Near(translated.MinorVariance!.Value, minor, 1e-10);
        Near(translated.Correlation!.Value, covariance.Correlation.Value, 1e-10);
        Near(translated.SdRatio!.Value, 3, 1e-10);
        Near(translated.Mean!.Value.Real, shift.Real);
        Near(translated.Mean.Value.Imaginary, shift.Imaginary);

        var offset = new Complex(1e12, -1e12);
        Complex[] exact = [new(3, 0), new(-3, 0), new(0, 1), new(0, -1)];
        var largeOffset = IqCovariance.Analyze(Points(exact.Select(p => p + offset)), cancellationToken: TestContext.Current.CancellationToken);
        Near(largeOffset.VarianceI!.Value, 6);
        Near(largeOffset.VarianceQ!.Value, 2.0 / 3);
        Near(largeOffset.SdRatio!.Value, 3);
    }

    [Fact(DisplayName = "I/Q covariance: degenerate, non-finite, extreme-scale points and cancellation")]
    public void DegenerateAndExtreme()
    {
        foreach (var count in new[] { 0, 1, 8 })
        {
            var result = IqCovariance.Analyze(Points(Enumerable.Repeat(new Complex(3, 4), count)), cancellationToken: TestContext.Current.CancellationToken);
            Assert(result.Blocks == count && result.IsDefined == (count >= 2), "At least two finite blocks are required.");
            Assert(result.SdRatio is null && result.Correlation is null && result.PrincipalAxisDegrees is null, "Identical or insufficient points have no defined shape indicators.");
            if (count >= 2) Near(result.MajorVariance!.Value, 0);
        }
        var direction = Complex.FromPolarCoordinates(1, Math.PI / 6);
        var line = IqCovariance.Analyze(Points(new[] { -3.0, -1, 1, 3 }.Select(v => v * direction)), cancellationToken: TestContext.Current.CancellationToken);
        Assert(double.IsPositiveInfinity(line.SdRatio!.Value), "Degenerate minor spread must not be replaced with an arbitrary finite ratio.");
        Near(line.MajorVariance!.Value, 20.0 / 3);
        Near(line.MinorVariance!.Value, 0);
        Near(line.PrincipalAxisDegrees!.Value, 30);
        Near(line.Correlation!.Value, 1);
        var vertical = IqCovariance.Analyze(Points([new(7, -1), new(7, 1)]), cancellationToken: TestContext.Current.CancellationToken);
        Near(vertical.PrincipalAxisDegrees!.Value, -90);
        Assert(vertical.Correlation is null, "A constant coordinate has undefined correlation.");
        var unresolved = IqCovariance.Analyze(Ellipse(1, 1e-7, 0, Complex.Zero), cancellationToken: TestContext.Current.CancellationToken);
        Assert(double.IsPositiveInfinity(unresolved.SdRatio!.Value) && unresolved.Correlation is null,
            "Near-zero tests must be relative to the spread scale.");

        var invalid = IqCovariance.Analyze(Points([new(1, 0), new(3, 0), new(double.NaN, 1), new(0, double.PositiveInfinity)]), cancellationToken: TestContext.Current.CancellationToken);
        Assert(invalid.Blocks == 2 && invalid.ExcludedBlocks == 2, "Only non-finite coordinates are excluded.");
        Near(invalid.Mean!.Value.Real, 2);
        Near(invalid.VarianceI!.Value, 2);
        Assert(IqCovariance.Analyze(Points([new(double.NaN, 0)]), cancellationToken: TestContext.Current.CancellationToken).Blocks == 0, "An entirely invalid cloud is empty.");

        foreach (var scale in new[] { 1e-200, 1e-150, 1e150, 1e200 })
        {
            var result = IqCovariance.Analyze(Ellipse(3 * scale, scale, 0.4, Complex.Zero), cancellationToken: TestContext.Current.CancellationToken);
            Assert(result.IsDefined, "Finite extreme-scale points must retain valid scaled covariance.");
            Near(result.SdRatio!.Value, 3);
            Near(result.MajorSd!.Value / scale, 3 * Math.Sqrt(32.0 / 63));
            Near(result.MinorSd!.Value / scale, Math.Sqrt(32.0 / 63));
            if (scale is 1e-200 or 1e200) Assert(result.MajorVariance is null, "Unrepresentable physical variances must not become Infinity or a misleading zero.");
        }
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try { IqCovariance.Analyze([], canceled.Token); throw new Exception("Cancellation was ignored."); }
        catch (OperationCanceledException ex) when (ex.CancellationToken == canceled.Token) { }
    }

    [Fact(DisplayName = "I/Q covariance: block means, weak points and equal weighting of partial blocks")]
    public void Blocks()
    {
        double[] levels = [0, 0, 2, 2, 10];
        var data = new WaveformSet("block covariance", levels.Select(level => new Waveform(Enumerable.Repeat(level, 8).ToArray(), null)), 0.001, 0);
        var spectrum = SpectrumAnalyzer.Analyze(data, new(WindowFunction.Rectangular, Preprocessing.None), cancellationToken: TestContext.Current.CancellationToken);
        var individual = spectrum.Select(0, cancellationToken: TestContext.Current.CancellationToken);
        var blocked = spectrum.Select(0, 2, cancellationToken: TestContext.Current.CancellationToken);
        var singles = IqCovariance.Analyze(individual.Points, cancellationToken: TestContext.Current.CancellationToken);
        var blocks = IqCovariance.Analyze(blocked.Points, cancellationToken: TestContext.Current.CancellationToken);
        Assert(singles.Blocks == 5 && blocks.Blocks == 3 && blocked.Points[^1].FirstAcquisition == 5,
            "Statistics must include the partial block and zero-amplitude/weak-phase points.");
        Near(singles.VarianceI!.Value, 17.2);
        Near(blocks.VarianceI!.Value, 28);
        Near(blocks.Mean!.Value.Real, 4);
        Near(blocked.Mean.Real, 2.8);
        Assert(blocked.Mean == individual.Mean, "The coherent mean must retain full-acquisition weighting.");
    }

    private static PhasePoint[] Ellipse(double major, double minor, double angle, Complex center) =>
        Points(Enumerable.Range(0, 64).Select(i => center + new Complex(major * Math.Cos(Math.Tau * i / 64), minor * Math.Sin(Math.Tau * i / 64)) * Complex.FromPolarCoordinates(1, angle)));
    private static PhasePoint[] Points(IEnumerable<Complex> points) => [.. points.Select((p, i) => new PhasePoint(i + 1, i + 1, p, null, false, null, null))];
    private static void Near(double actual, double expected, double tolerance = 1e-11)
    {
        if (!double.IsFinite(actual) || Math.Abs(actual - expected) > tolerance) throw new Exception($"Expected {expected:R}, got {actual:R}.");
    }
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
