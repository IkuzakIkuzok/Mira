using Mira.Core.Data;

namespace Mira.Core.Analysis;

/// <summary>One included acquisition with a finite raw mean and a comparable recording time.</summary>
/// <param name="AcquisitionIndex">Original zero-based file index; it is never compacted by exclusion.</param>
/// <param name="ElapsedSeconds">Actual recording time relative to the original first acquisition.</param>
/// <param name="MeanVoltage">Mean of the original calibrated voltage samples, before preprocessing or windowing.</param>
/// <param name="Segment">Continuous included run; omitted acquisitions separate runs even after display reduction.</param>
public readonly record struct MeanVoltagePoint(int AcquisitionIndex, double ElapsedSeconds, double MeanVoltage, int Segment);

/// <summary>Mean waveform voltages and population metadata for long-term inspection, independent of FFT settings.</summary>
public sealed class LongTermAnalysis
{
    /// <summary>Original source, including all samples, timestamps and clipping flags; storage is shared.</summary>
    public WaveformSet Data { get; }
    /// <summary>Published population setting supplied by the main analysis.</summary>
    public bool ExcludePossiblyClipped { get; }
    /// <summary>Number of acquisitions included by the clipping filter, whether or not they can be plotted.</summary>
    public int UsedCount { get; }
    /// <summary>Included acquisitions with an undefined mean voltage, omitted from the reference and plot.</summary>
    public int InvalidMeanCount { get; }
    /// <summary>Included finite-mean acquisitions without a comparable timestamp; retained in the overall mean.</summary>
    public int MissingTimeCount { get; }
    /// <summary>Whether drawable times decrease in acquisition order; points are never sorted or resampled.</summary>
    public bool HasNonmonotonicTimes { get; }
    /// <summary>Equal-shot mean over all finite included waveform means, including those without timestamps; null if none exist.</summary>
    public double? OverallMean { get; }
    /// <summary>All drawable acquisition points, in original file order and before display reduction.</summary>
    public IReadOnlyList<MeanVoltagePoint> Points { get; }

    private LongTermAnalysis(WaveformSet data, bool exclude, int used, int invalid, int missing,
        bool nonmonotonic, double? overallMean, IReadOnlyList<MeanVoltagePoint> points)
    {
        this.Data = data;
        this.ExcludePossiblyClipped = exclude;
        this.UsedCount = used;
        this.InvalidMeanCount = invalid;
        this.MissingTimeCount = missing;
        this.HasNonmonotonicTimes = nonmonotonic;
        this.OverallMean = overallMean;
        this.Points = points;
    }

    /// <summary>Builds an acquisition-time series using the source's cached pre-preprocessing means.</summary>
    /// <param name="data">Existing loaded dataset; no file is opened and no waveform or FFT is modified.</param>
    /// <param name="excludePossiblyClipped">The main analysis's committed exclusion setting.</param>
    /// <param name="cancellationToken">Cancels initial mean calculation or the linear population pass.</param>
    /// <returns>Immutable metadata and drawable points for one source/population pair.</returns>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    public static LongTermAnalysis Create(WaveformSet data, bool excludePossiblyClipped, CancellationToken cancellationToken = default)
    {
        var means = data.GetMeanVoltages(cancellationToken);
        var used = data.IncludedCount(excludePossiblyClipped);
        var points = new List<MeanVoltagePoint>(used);
        var invalid = 0; var missing = 0; var segment = 0; var finite = 0;
        var overall = 0.0;
        double? previousTime = null;
        var nonmonotonic = false;
        for (var i = 0; i < data.Count; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (!data.IsIncluded(i, excludePossiblyClipped)) { segment++; continue; }
            var mean = means[i];
            if (!double.IsFinite(mean)) { invalid++; segment++; continue; }
            finite++;
            var delta = mean - overall;
            overall = double.IsFinite(delta) ? overall + delta / finite
                : overall * ((finite - 1.0) / finite) + mean / finite;
            if (data.ElapsedSeconds[i] is not { } elapsed || !double.IsFinite(elapsed)) { missing++; segment++; continue; }
            nonmonotonic |= previousTime is { } previous && elapsed < previous;
            previousTime = elapsed;
            points.Add(new(i, elapsed, mean, segment));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new(data, excludePossiblyClipped, used, invalid, missing, nonmonotonic,
            finite > 0 && double.IsFinite(overall) ? overall : null, points.AsReadOnly());
    }
}
