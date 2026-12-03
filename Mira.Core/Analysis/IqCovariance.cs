using System.Numerics;

namespace Mira.Core.Analysis;

/// <summary>Sample covariance of equally weighted finite block coefficients, before display decimation.</summary>
/// <remarks>Describes spread about the block mean, not significance of the overall coherent mean or synchronization.</remarks>
public sealed record IqCovariance
{
    /// <summary>Block count below which the UI notes the small sample size without suppressing the estimate.</summary>
    public const int FewBlocksThreshold = 10;
    /// <summary>Relative variance threshold for unresolved minor spread and undefined coordinate correlation.</summary>
    public const double NearZeroTolerance = 1e-12;
    /// <summary>Relative eigenvalue gap below which the displayed principal direction is considered unstable.</summary>
    public const double CircularityTolerance = 0.05;
    /// <summary>Machine epsilon for binary64 (2^-52). Not <see cref="double.Epsilon"/>.</summary>
    private const double MachineEpsilon = 2.2204460492503131e-16;
    /// <summary>Relative roundoff margin for covariance validity and correlation bounds.</summary>
    /// <remarks>The factor 128 is a numerical safety margin for multiple arithmetic operations, not a statistical threshold.</remarks>
    private const double RoundoffTolerance = 128 * MachineEpsilon;

    /// <summary>Gets the finite block count used, including weak-phase and partial blocks.</summary>
    public int Blocks { get; private init; }
    /// <summary>Gets the number of blocks omitted because either coordinate is non-finite.</summary>
    public int ExcludedBlocks { get; private init; }
    /// <summary>Gets the equally weighted block mean, or null for an empty finite set.</summary>
    public Complex? Mean { get; private init; }
    /// <summary>Gets whether a finite scaled covariance could be calculated from at least two blocks.</summary>
    public bool IsDefined { get; private init; }
    /// <summary>Gets sample I variance in squared volts, or null when undefined or unrepresentable in physical units.</summary>
    public double? VarianceI { get; private init; }
    /// <summary>Gets sample Q variance in squared volts, or null when undefined or unrepresentable in physical units.</summary>
    public double? VarianceQ { get; private init; }
    /// <summary>Gets sample cross covariance in squared volts, or null when undefined or unrepresentable.</summary>
    public double? CovarianceIQ { get; private init; }
    /// <summary>Gets the larger covariance eigenvalue in squared volts, or null when undefined or unrepresentable.</summary>
    public double? MajorVariance { get; private init; }
    /// <summary>Gets the smaller covariance eigenvalue in squared volts, or null when undefined or unrepresentable.</summary>
    public double? MinorVariance { get; private init; }
    /// <summary>Gets the major-axis standard deviation in volts; scaling avoids squaring extreme input magnitudes.</summary>
    public double? MajorSd { get; private init; }
    /// <summary>Gets the minor-axis standard deviation in volts.</summary>
    public double? MinorSd { get; private init; }
    /// <summary>Gets the SD ratio, infinity for unresolved minor spread, or null for undefined/zero spread.</summary>
    public double? SdRatio { get; private init; }
    /// <summary>Gets an axis direction in [-90, 90) degrees, or null when undefined or nearly circular.</summary>
    public double? PrincipalAxisDegrees { get; private init; }
    /// <summary>Gets coordinate-dependent I/Q correlation, or null when a coordinate has negligible variance.</summary>
    public double? Correlation { get; private init; }
    /// <summary>Gets the ellipse rotation in radians, even when its direction is too unstable to report numerically.</summary>
    public double EllipseAngleRadians { get; private init; }

    /// <summary>Computes unbiased sample covariance of finite block coefficients without copying them.</summary>
    /// <remarks>Centers at coordinate-range midpoints and scales deviations before Welford accumulation.
    /// Ratios and SDs remain usable when physical variances would overflow or underflow double precision.
    /// No amplitude threshold, outlier removal, timestamp filter, or acquisition-count weighting is applied.
    /// The supplied point collection must remain unchanged during analysis.</remarks>
    /// <param name="points">Complete current block points, including a partial final block.</param>
    /// <param name="cancellationToken">Checked periodically during both linear scans.</param>
    /// <returns>Covariance and display validity information for this block set.</returns>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    public static IqCovariance Analyze(IReadOnlyList<PhasePoint> points, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bounds = FindFiniteBounds(points, cancellationToken);
        var result = new IqCovariance { Blocks = bounds.Count, ExcludedBlocks = points.Count - bounds.Count };
        if (bounds.Count == 0) return result;

        var origin = new Complex(bounds.MinI / 2 + bounds.MaxI / 2, bounds.MinQ / 2 + bounds.MaxQ / 2);
        var scale = Math.Max(Math.Max(Math.Abs(bounds.MinI - origin.Real), Math.Abs(bounds.MaxI - origin.Real)),
            Math.Max(Math.Abs(bounds.MinQ - origin.Imaginary), Math.Abs(bounds.MaxQ - origin.Imaginary)));
        if (bounds.Count == 1 || scale == 0)
            return DescribeConstantCloud(result, new Complex(bounds.MinI, bounds.MinQ));

        var covariance = AccumulateCovariance(points, bounds.Count, origin, scale, cancellationToken);
        return DescribeCovariance(result, covariance, scale);
    }

    /// <summary>Finite counts and coordinate ranges from the first pass; carried by value without copying points.</summary>
    private readonly record struct FiniteBounds(int Count, double MinI, double MaxI, double MinQ, double MaxQ);

    /// <summary>Physical mean and sample covariance in scaled coordinates from the second pass.</summary>
    private readonly record struct ScaledCovariance(Complex Mean, double VarianceI, double CovarianceIQ, double VarianceQ);

    /// <summary>Counts finite coefficients and finds ranges for overflow-resistant centering and scaling.</summary>
    private static FiniteBounds FindFiniteBounds(IReadOnlyList<PhasePoint> points, CancellationToken cancellationToken)
    {
        var length = points.Count;
        var count = 0;
        var minI = double.PositiveInfinity; var maxI = double.NegativeInfinity;
        var minQ = double.PositiveInfinity; var maxQ = double.NegativeInfinity;
        for (var i = 0; i < length; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            var c = points[i].Coefficient;
            if (!IsFinite(c)) continue;
            count++;
            minI = Math.Min(minI, c.Real); maxI = Math.Max(maxI, c.Real);
            minQ = Math.Min(minQ, c.Imaginary); maxQ = Math.Max(maxQ, c.Imaginary);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new(count, minI, maxI, minQ, maxQ);
    }

    /// <summary>Distinguishes a single observation from a constant cloud with a defined zero covariance.</summary>
    private static IqCovariance DescribeConstantCloud(IqCovariance result, Complex mean)
    {
        var defined = result.Blocks >= 2;
        return result with
        {
            Mean = mean,
            IsDefined = defined,
            VarianceI = defined ? 0 : null,
            VarianceQ = defined ? 0 : null,
            CovarianceIQ = defined ? 0 : null,
            MajorVariance = defined ? 0 : null,
            MinorVariance = defined ? 0 : null,
            MajorSd = defined ? 0 : null,
            MinorSd = defined ? 0 : null
        };
    }

    /// <summary>Accumulates Welford moments in input order, then applies the sample normalization.</summary>
    private static ScaledCovariance AccumulateCovariance(IReadOnlyList<PhasePoint> points, int count,
        Complex origin, double scale, CancellationToken cancellationToken)
    {
        var length = points.Count;
        var originI = origin.Real;
        var originQ = origin.Imaginary;
        var n = 0;
        double meanI = 0, meanQ = 0, sumI = 0, sumQ = 0, sumIQ = 0;
        for (var i = 0; i < length; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            var c = points[i].Coefficient;
            if (!IsFinite(c)) continue;
            var x = (c.Real - originI) / scale;
            var y = (c.Imaginary - originQ) / scale;
            var dx = x - meanI; var dy = y - meanQ;
            n++;
            meanI += dx / n; meanQ += dy / n;
            sumI += dx * (x - meanI);
            sumQ += dy * (y - meanQ);
            sumIQ += dx * (y - meanQ);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var mean = new Complex(originI + meanI * scale, originQ + meanQ * scale);
        return new(mean, sumI / (count - 1), sumIQ / (count - 1), sumQ / (count - 1));
    }

    /// <summary>Validates the covariance eigenvalues and correlation, then restores physical units and shape readouts.</summary>
    private static IqCovariance DescribeCovariance(IqCovariance result, ScaledCovariance covariance, double scale)
    {
        var mean = covariance.Mean;
        result = result with { Mean = IsFinite(mean) ? mean : null };
        var a = covariance.VarianceI; var b = covariance.CovarianceIQ; var d = covariance.VarianceQ;
        var midpoint = (a + d) / 2;
        var radius = double.Hypot((a - d) / 2, b);
        var major = midpoint + radius;
        var minor = midpoint - radius;
        // Only small negative roundoff is clamped; a materially indefinite matrix stays undefined.
        var tolerance = RoundoffTolerance * major;
        if (!IsFinite(mean) || !double.IsFinite(major) || major < 0 || minor < -tolerance || a < -tolerance || d < -tolerance) return result;
        a = Math.Max(0, a); d = Math.Max(0, d); minor = Math.Max(0, minor);
        var angle = 0.5 * Math.Atan2(2 * b, a - d);
        if (angle >= Math.PI / 2) angle -= Math.PI;
        double? correlation = a > NearZeroTolerance * major && d > NearZeroTolerance * major ? b / Math.Sqrt(a) / Math.Sqrt(d) : null;
        if (correlation is { } rho && Math.Abs(rho) > 1 + RoundoffTolerance) return result;
        return result with
        {
            IsDefined = true,
            VarianceI = RescaleVariance(a, scale),
            VarianceQ = RescaleVariance(d, scale),
            CovarianceIQ = RescaleVariance(b, scale),
            MajorVariance = RescaleVariance(major, scale),
            MinorVariance = RescaleVariance(minor, scale),
            MajorSd = FiniteOrNull(Math.Sqrt(major) * scale),
            MinorSd = FiniteOrNull(Math.Sqrt(minor) * scale),
            SdRatio = major == 0 ? null : minor <= NearZeroTolerance * major ? double.PositiveInfinity : Math.Sqrt(major / minor),
            PrincipalAxisDegrees = major > 0 && major - minor > CircularityTolerance * major ? angle * 180 / Math.PI : null,
            EllipseAngleRadians = angle,
            Correlation = correlation.HasValue ? Math.Clamp(correlation.Value, -1, 1) : null
        };
    }

    private static bool IsFinite(Complex c) => double.IsFinite(c.Real) && double.IsFinite(c.Imaginary);
    private static double? FiniteOrNull(double value) => double.IsFinite(value) ? value : null;
    private static double? RescaleVariance(double value, double scale)
    {
        var physical = value * scale * scale;
        return physical == 0 && value != 0 ? null : FiniteOrNull(physical);
    }
}
