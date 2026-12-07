using Mira.Controls;
using Mira.Core.Analysis;

namespace Mira;

/// <summary>Bounded plot points and display statistics for one immutable frequency selection.</summary>
/// <remarks>Prepare on the selection worker, then hand ownership to the UI thread. Phase axes are cached
/// on first use; arrays are never mutated after publication. Full block data remains in <see cref="Selection"/>.</remarks>
internal sealed class SelectionPlotData
{
    /// <summary>Upper bound of each displayed point array; statistics, hover neighbors and CSV use all blocks.</summary>
    private const int MaximumPoints = 4000;
    private PlotPoint[]? _acquisitionPhase;
    private PlotPoint[]? _elapsedPhase;

    /// <summary>Gets the complete selection whose display data is retained.</summary>
    internal FrequencySelection Selection { get; }
    /// <summary>Gets the bounded I/Q background points; callers must not mutate their storage.</summary>
    internal IReadOnlyList<PlotPoint> IqPoints { get; }
    /// <summary>Gets the number of unreliable blocks before display decimation.</summary>
    internal int WeakCount { get; }
    /// <summary>Gets the number of blocks with comparable elapsed times before display decimation.</summary>
    internal int TimedCount { get; }
    /// <summary>Gets whether any timed block has a defined phase, including undisplayed blocks.</summary>
    internal bool HasReliableTimedPoint { get; }
    /// <summary>Gets statistics of all finite block coefficients, before display decimation.</summary>
    internal IqCovariance Covariance { get; }
    /// <summary>Gets the cached one-SD outline in physical I/Q coordinates, or an empty array if no ellipse is defined.</summary>
    internal IReadOnlyList<PlotPoint> CovarianceEllipse { get; }

    /// <summary>Computes complete block statistics and prepares bounded I/Q points and ellipse geometry.</summary>
    internal SelectionPlotData(FrequencySelection selection, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.Selection = selection;
        var points = selection.Points;
        this.Covariance = IqCovariance.Analyze(points, cancellationToken);
        this.CovarianceEllipse = CreateEllipse(this.Covariance);
        for (var i = 0; i < points.Count; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            var point = points[i];
            if (!point.IsReliable) this.WeakCount++;
            if (!point.ElapsedSeconds.HasValue) continue;
            this.TimedCount++;
            this.HasReliableTimedPoint |= point.IsReliable;
        }
        var iq = new PlotPoint[Math.Min(MaximumPoints, points.Count)];
        for (var i = 0; i < iq.Length; i++) iq[i] = IqPoint(points, DisplayIndex(i, points.Count));
        this.IqPoints = iq;
    }

    private static PlotPoint[] CreateEllipse(IqCovariance covariance)
    {
        if (!covariance.IsDefined || covariance.Mean is not { } mean || covariance.MajorSd is not > 0 || covariance.MinorSd is not { } minor) return [];
        const int segments = 128;
        var points = new PlotPoint[segments + 1];
        var (sin, cos) = Math.SinCos(covariance.EllipseAngleRadians);
        for (var i = 0; i < segments; i++)
        {
            var (v, u) = Math.SinCos(Math.Tau * i / segments);
            var x = covariance.MajorSd.Value * u;
            var y = minor * v;
            var real = mean.Real + x * cos - y * sin;
            var imaginary = mean.Imaginary + x * sin + y * cos;
            if (!double.IsFinite(real) || !double.IsFinite(imaginary)) return [];
            points[i] = new(real, imaginary);
        }
        points[^1] = points[0];
        return points;
    }

    /// <summary>Gets a cached phase axis, preserving uniform sampling among eligible blocks and original-order colors.</summary>
    /// <remarks>Missing elapsed times are skipped before decimation. No full-length filtered array is allocated.</remarks>
    internal IReadOnlyList<PlotPoint> PhasePoints(bool elapsed, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cached = elapsed ? this._elapsedPhase : this._acquisitionPhase;
        if (cached is not null) return cached;
        var source = this.Selection.Points;
        var eligibleCount = elapsed ? this.TimedCount : source.Count;
        var points = new PlotPoint[Math.Min(MaximumPoints, eligibleCount)];
        if (eligibleCount == source.Count) SampleAllBlocks(source, points, elapsed);
        else if (points.Length > 0) SampleTimedBlocks(source, points, eligibleCount, cancellationToken);
        if (elapsed) this._elapsedPhase = points;
        else this._acquisitionPhase = points;
        return points;
    }

    /// <summary>Fills <paramref name="points"/> with evenly spaced blocks when every block is eligible.</summary>
    private static void SampleAllBlocks(IReadOnlyList<PhasePoint> source, Span<PlotPoint> points, bool elapsed)
    {
        for (var i = 0; i < points.Length; i++) points[i] = PhasePlotPoint(source, DisplayIndex(i, source.Count), elapsed);
    }

    /// <summary>Fills <paramref name="points"/> with evenly spaced blocks among those with an elapsed time, in one pass
    /// that skips untimed blocks without building a filtered copy.</summary>
    /// <param name="eligibleCount">Number of blocks with an elapsed time; <paramref name="points"/> is non-empty.</param>
    private static void SampleTimedBlocks(IReadOnlyList<PhasePoint> source, Span<PlotPoint> points, int eligibleCount,
        CancellationToken cancellationToken)
    {
        var eligibleIndex = 0;
        var outputIndex = 0;
        var nextIndex = 0;
        for (var i = 0; i < source.Count; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (!source[i].ElapsedSeconds.HasValue) continue;
            if (eligibleIndex == nextIndex)
            {
                points[outputIndex++] = PhasePlotPoint(source, i, elapsed: true);
                if (outputIndex == points.Length) return;
                nextIndex = DisplayIndex(outputIndex, eligibleCount);
            }
            eligibleIndex++;
        }
    }

    private static int DisplayIndex(int index, int count) => count <= MaximumPoints
        ? index : (int)((long)index * (count - 1) / (MaximumPoints - 1));

    /// <summary>Maps an original block to I/Q, retaining its tag, reliability, and acquisition-order color.</summary>
    internal static PlotPoint IqPoint(IReadOnlyList<PhasePoint> points, int index)
    {
        var point = points[index];
        return new PlotPoint(point.Coefficient.Real, point.Coefficient.Imaginary, point, !point.IsReliable,
            Order(points, index));
    }

    /// <summary>Maps an original block to phase; elapsed mode requires an available elapsed time.</summary>
    /// <exception cref="InvalidOperationException">Elapsed mode is requested for a block without an elapsed time.</exception>
    internal static PlotPoint PhasePlotPoint(IReadOnlyList<PhasePoint> points, int index, bool elapsed)
    {
        var point = points[index];
        return new PlotPoint(elapsed ? point.ElapsedSeconds
            ?? throw new InvalidOperationException($"Block {point.BlockIndex + 1} has no elapsed time; elapsed mode requires one.")
            : point.AcquisitionCenter,
            point.PhaseDegrees ?? 0, point, !point.IsReliable, Order(points, index));
    }

    private static double Order(IReadOnlyList<PhasePoint> points, int index) => points[index].BlockIndex >= 0
        ? points[index].BlockIndex / (double)Math.Max(1, points[index].TotalBlocks - 1)
        : index / (double)Math.Max(1, points.Count - 1);

    /// <summary>Finds a retained original block without assuming empty blocks are present in the point array.</summary>
    internal static int FindPointIndex(IReadOnlyList<PhasePoint> points, PhasePoint point)
    {
        var low = 0;
        var high = points.Count - 1;
        while (low <= high)
        {
            var mid = low + (high - low) / 2;
            var first = points[mid].FirstAcquisition;
            if (first == point.FirstAcquisition) return ReferenceEquals(points[mid], point) ? mid : -1;
            if (first < point.FirstAcquisition) low = mid + 1;
            else high = mid - 1;
        }
        return -1;
    }

    /// <summary>Returns an original block index, falling back to array order for caller-created legacy points.</summary>
    internal static int BlockIndex(IReadOnlyList<PhasePoint> points, int index) => points[index].BlockIndex >= 0 ? points[index].BlockIndex : index;

    /// <summary>Prevents both background and focused trajectories from bridging an empty original interval.</summary>
    internal static bool CanConnect(object? first, object? last) => first is PhasePoint a && last is PhasePoint b && a.Segment == b.Segment;
}
