using Mira.Core.Data;
using System.Numerics;

namespace Mira.Core.Analysis;

/// <summary>Complex mean and phase of a consecutive acquisition block at one frequency.</summary>
/// <param name="FirstAcquisition">One-based index of the first acquisition, inclusive.</param>
/// <param name="LastAcquisition">One-based index of the last acquisition, inclusive.</param>
/// <param name="Coefficient">Mean calibrated complex coefficient in volts.</param>
/// <param name="PhaseDegrees">Cosine-reference phase in degrees, possibly unwrapped; null at or below the reliability threshold.</param>
/// <param name="IsReliable">Whether the coefficient magnitude strictly exceeds the selected phase threshold.</param>
/// <param name="FirstRecordedAt">Timestamp of the first acquisition in the block, not necessarily the earliest timestamp.</param>
/// <param name="LastRecordedAt">Timestamp of the last acquisition in the block, not necessarily the latest timestamp.</param>
public sealed record PhasePoint(int FirstAcquisition, int LastAcquisition, Complex Coefficient,
    double? PhaseDegrees, bool IsReliable, DateTime? FirstRecordedAt, DateTime? LastRecordedAt)
{
    /// <summary>Number of acquisitions in this fixed original block interval, including excluded ones.</summary>
    public int AcquisitionCount => this.LastAcquisition - this.FirstAcquisition + 1;
    /// <summary>Number of included acquisitions in this fixed original block; always positive for a plotted point.</summary>
    /// <remarks>Defaults to the interval length (<see cref="AcquisitionCount"/>) when no exclusion count is supplied.</remarks>
    public int UsedAcquisitions { get; init; } = LastAcquisition - FirstAcquisition + 1;
    /// <summary>Zero-based original block index, or -1 for caller-created points without explicit block metadata.</summary>
    public int BlockIndex { get; init; } = -1;
    /// <summary>Number of original blocks, including empty intervals, for stable acquisition-order colors.</summary>
    public int TotalBlocks { get; init; }
    /// <summary>Continuous block-run identifier; changes after empty blocks to prevent trajectory connections across gaps.</summary>
    public int Segment { get; init; }
    /// <summary>Gets the block midpoint on the one-based acquisition-index axis.</summary>
    public double AcquisitionCenter => (this.FirstAcquisition + (double)this.LastAcquisition) / 2;
    /// <summary>Gets the magnitude of the block's complex mean in volts, not the mean of individual magnitudes.</summary>
    public double Amplitude => this.Coefficient.Magnitude;
    /// <summary>Mean elapsed recording time of all acquisitions in this block, or null if any time is unavailable.</summary>
    public double? ElapsedSeconds { get; init; }
}

/// <summary>Included-acquisition statistics and nonempty fixed block points for one cached FFT bin.</summary>
/// <param name="Bin">Zero-based nonnegative-frequency bin index.</param>
/// <param name="Frequency">Bin frequency in hertz.</param>
/// <param name="RmsAmplitude">Root mean square of individual coefficient magnitudes in volts.</param>
/// <param name="Mean">Complex mean over included acquisitions in volts, independent of block size; NaN when none are used.</param>
/// <param name="Residual">Coherent-to-RMS amplitude ratio in [0, 1], or null when RMS is at or below <see cref="SpectrumResult.ResidualRmsThreshold"/>.</param>
/// <param name="ReliabilityThreshold">Amplitude threshold in volts used to decide whether block phases are defined.</param>
/// <param name="Points">Nonempty fixed blocks in acquisition order, including any nonempty final partial block.</param>
public sealed record FrequencySelection(int Bin, double Frequency, double RmsAmplitude, Complex Mean,
    double? Residual, double ReliabilityThreshold, IReadOnlyList<PhasePoint> Points)
{
    /// <summary>Number of original block intervals, including intervals with no included acquisitions.</summary>
    public int TotalBlocks { get; init; } = Points.Count;
    /// <summary>Maximum number of acquisitions per block used to form <see cref="Points"/>.</summary>
    public int BlockSize { get; init; } = 1;
    /// <summary>Whether <see cref="Points"/> phases were unwrapped across adjacent reliable blocks.</summary>
    public bool Unwrap { get; init; }
    /// <summary>Whether at least one acquisition contributed to the spectrum; measured zero is still defined.</summary>
    public bool IsDefined => double.IsFinite(this.RmsAmplitude);
}

/// <summary>Cached one-sided coefficients and spectra, indexed by nonnegative-frequency bin.</summary>
/// <remarks>Amplitudes are in volts and phases use a cosine reference at time zero: <c>A*cos(2*pi*f*t + phi)</c>
/// has phase <c>phi</c>, and <c>A*sin(2*pi*f*t + phi)</c> has phase <c>phi - 90</c> degrees.
/// Frequency selections and population changes reuse coefficients without recomputing FFTs.</remarks>
public sealed class SpectrumResult
{
    /// <summary>RMS amplitude in volts at or below which the coherent-to-RMS residual is undefined.</summary>
    /// <remarks>Independent of the phase reliability thresholds passed to <see cref="Select"/>.</remarks>
    public const double ResidualRmsThreshold = 1e-12;
    private readonly Complex[][] _coefficients;
    private readonly double[] _frequencies;
    /// <summary>Gets the source acquisitions and their common time axis.</summary>
    public WaveformSet Data { get; }
    /// <summary>Gets the FFT settings and population filter represented by these spectra.</summary>
    public AnalysisSettings Settings { get; }
    /// <summary>Number of acquisitions included in spectra and selection statistics.</summary>
    public int UsedCount => this.Data.IncludedCount(this.Settings.ExcludePossiblyClipped);
    /// <summary>Gets ascending frequencies in hertz, including DC and even-length Nyquist.</summary>
    public IReadOnlyList<double> Frequencies { get; }
    /// <summary>Gets <c>sqrt(mean(abs(C)^2))</c> at each bin in volts.</summary>
    /// <remarks>This averages included one-sided amplitudes, not waveform time-domain RMS. NaN means no acquisitions are used.</remarks>
    public IReadOnlyList<double> RmsAmplitudes { get; }
    /// <summary>Gets the complex mean at each bin, weighted equally across included acquisitions; NaN when none are used.</summary>
    public IReadOnlyList<Complex> Means { get; }
    /// <summary>Gets <c>abs(mean(C))</c> at each bin in volts.</summary>
    public IReadOnlyList<double> CoherentAmplitudes { get; }

    /// <summary>Takes ownership of completed analysis arrays and exposes read-only spectrum views.</summary>
    /// <remarks>The caller must not mutate the supplied arrays after construction.</remarks>
    internal SpectrumResult(WaveformSet data, AnalysisSettings settings, double[] frequencies,
        Complex[][] coefficients, double[] rms, Complex[] means)
    {
        this.Data = data;
        this.Settings = settings;
        this._frequencies = frequencies;
        this.Frequencies = Array.AsReadOnly(frequencies);
        this._coefficients = coefficients;
        this.RmsAmplitudes = Array.AsReadOnly(rms);
        this.Means = Array.AsReadOnly(means);
        this.CoherentAmplitudes = Array.AsReadOnly(means.Select(c => c.Magnitude).ToArray());
    }

    /// <summary>Returns spectra for the requested population, reusing all original FFT coefficients and frequencies.</summary>
    /// <param name="excludePossiblyClipped">Whether to omit acquisitions flagged by the loader.</param>
    /// <param name="cancellationToken">Checked during ordered aggregation and before returning an unchanged result.</param>
    /// <returns>This result when the setting is unchanged; otherwise an independent immutable aggregation.</returns>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    public SpectrumResult WithClippedExclusion(bool excludePossiblyClipped, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (excludePossiblyClipped == this.Settings.ExcludePossiblyClipped) return this;
        return SpectrumAnalyzer.Aggregate(this.Data, this.Settings with { ExcludePossiblyClipped = excludePossiblyClipped },
            this._frequencies, this._coefficients, cancellationToken);
    }

    /// <summary>Snaps a frequency to the closest cached bin, clamping to the available range.</summary>
    /// <param name="frequency">Finite frequency in hertz; values outside the spectrum map to an endpoint.</param>
    /// <returns>A zero-based bin index. Exact half-bin ties round to the even index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frequency is not finite.</exception>
    public int NearestBin(double frequency)
    {
        if (!double.IsFinite(frequency)) throw new ArgumentOutOfRangeException(nameof(frequency));
        return (int)Math.Clamp(Math.Round(frequency * this.Data.Duration), 0, this.Frequencies.Count - 1);
    }

    /// <summary>Gets a calibrated, time-origin-corrected coefficient in volts.</summary>
    /// <param name="acquisitionIndex">Zero-based acquisition index, unlike the one-based indices in <see cref="PhasePoint"/>.</param>
    /// <param name="bin">Zero-based nonnegative-frequency bin index.</param>
    /// <returns>The cached one-sided complex amplitude.</returns>
    /// <exception cref="IndexOutOfRangeException">Either index is outside its array.</exception>
    public Complex Coefficient(int acquisitionIndex, int bin) => this._coefficients[acquisitionIndex][bin];

    /// <summary>Forms consecutive complex block means and their phases for a cached bin.</summary>
    /// <param name="bin">Zero-based nonnegative-frequency bin index.</param>
    /// <param name="blockSize">Positive maximum number of acquisitions per block; the final block may be shorter.</param>
    /// <param name="unwrap">Whether to unwrap phase across adjacent reliable blocks, restarting after each unreliable block.</param>
    /// <param name="relativePhaseThreshold">Finite, nonnegative fraction of the selected bin's RMS amplitude.</param>
    /// <param name="absolutePhaseThreshold">Finite, nonnegative minimum amplitude threshold in volts.</param>
    /// <param name="cancellationToken">Token checked while forming the blocks.</param>
    /// <returns>Nonempty block points and included-acquisition statistics, without display decimation.</returns>
    /// <remarks>A block's phase is defined only when its complex mean magnitude exceeds the larger threshold.
    /// Elapsed time is the mean of its acquisition times relative to the first input acquisition, or null if any
    /// constituent time is unavailable. These original intervals and times remain fixed under exclusion.
    /// Empty blocks have no point and restart unwrapping. Block size does not change the included-acquisition mean, RMS, or residual.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The bin, block size, or either threshold is invalid.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    public FrequencySelection Select(int bin, int blockSize = 1, bool unwrap = false,
        double relativePhaseThreshold = 0.01, double absolutePhaseThreshold = 1e-12,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(blockSize);
        if ((uint)bin >= this.Frequencies.Count) throw new ArgumentOutOfRangeException(nameof(bin));
        if (!double.IsFinite(relativePhaseThreshold) || relativePhaseThreshold < 0 ||
            !double.IsFinite(absolutePhaseThreshold) || absolutePhaseThreshold < 0)
            throw new ArgumentOutOfRangeException(nameof(relativePhaseThreshold));
        var rms = this.RmsAmplitudes[bin];
        var threshold = this.UsedCount > 0 ? Math.Max(absolutePhaseThreshold, rms * relativePhaseThreshold) : absolutePhaseThreshold;
        cancellationToken.ThrowIfCancellationRequested();
        var totalBlocks = 1 + (this.Data.Count - 1) / blockSize;
        var points = new List<PhasePoint>(Math.Min(totalBlocks, this.UsedCount));
        var segment = 0;
        double? previousPhase = null;
        for (var first = 0; first < this.Data.Count;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = (int)Math.Min((long)first + blockSize, this.Data.Count);
            var (mean, used, elapsedSeconds) = AggregateBlock(bin, first, end, cancellationToken);
            if (used == 0)
            {
                previousPhase = null;
                segment++;
                first = end;
                continue;
            }
            var reliable = mean.Magnitude > threshold;
            double? phase = reliable ? mean.Phase * 180 / Math.PI : null;
            if (unwrap && phase.HasValue && previousPhase.HasValue)
                phase = previousPhase + Math.IEEERemainder(phase.Value - previousPhase.Value, 360);
            previousPhase = phase;
            points.Add(new PhasePoint(first + 1, end, mean, phase, reliable,
                this.Data.Waveforms[first].RecordedAt, this.Data.Waveforms[end - 1].RecordedAt)
            {
                ElapsedSeconds = elapsedSeconds, UsedAcquisitions = used,
                BlockIndex = first / blockSize, TotalBlocks = totalBlocks, Segment = segment
            });
            first = end;
        }
        double? residual = rms > ResidualRmsThreshold ? Math.Clamp(this.Means[bin].Magnitude / rms, 0, 1) : null;
        return new FrequencySelection(bin, this.Frequencies[bin], rms, this.Means[bin], residual,
            threshold, points.AsReadOnly())
        { TotalBlocks = totalBlocks, BlockSize = blockSize, Unwrap = unwrap };
    }

    /// <summary>Averages included coefficients and all original recording times for one fixed acquisition interval.</summary>
    private (Complex Mean, int Used, double? ElapsedSeconds) AggregateBlock(int bin, int first, int end,
        CancellationToken cancellationToken)
    {
        var mean = Complex.Zero;
        var used = 0;
        double? elapsedSeconds = 0;
        for (var n = first; n < end; n++)
        {
            if ((n & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            // Time describes the original interval, even when some coefficients are excluded.
            var count = n - first + 1.0;
            elapsedSeconds = elapsedSeconds is { } previousTime && this.Data.ElapsedSeconds[n] is { } time
                ? previousTime + (time - previousTime) / count : null;
            if (!this.Data.IsIncluded(n, this.Settings.ExcludePossiblyClipped)) continue;
            used++;
            mean = mean * ((used - 1.0) / used) + this._coefficients[n][bin] / used;
        }
        return (mean, used, elapsedSeconds);
    }
}
