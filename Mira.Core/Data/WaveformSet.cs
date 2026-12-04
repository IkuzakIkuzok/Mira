namespace Mira.Core.Data;

/// <summary>One acquisition with calibrated samples and optional recording metadata.</summary>
/// <param name="Samples">Samples in volts. The backing storage is retained, not copied; callers must keep it unchanged.</param>
/// <param name="RecordedAt">Recording timestamp, or <see langword="null"/> when unavailable; not the FFT phase origin.</param>
public sealed record Waveform(ReadOnlyMemory<double> Samples, DateTime? RecordedAt)
{
    /// <summary>ADC endpoints present before voltage conversion; Lower and Upper may both be set.</summary>
    public ClippingFlags ClippingFlags { get; init; }
}

/// <summary>Physical volts on a common time axis t[k] = TimeOrigin + k * SampleInterval.</summary>
/// <remarks>A general waveform collection, not an FFT input type. Its invariants: at least one acquisition, a common
/// length of at least one sample, a finite positive sample interval, and a finite origin, duration, and last sample time.
/// Requirements of particular analyses, such as the FFT's, are checked by those analyses
/// (see <c>SpectrumAnalyzer.ValidateInput</c>).</remarks>
public sealed class WaveformSet
{
    private readonly Lock _meanVoltageLock = new();
    private IReadOnlyList<double>? _meanVoltages;
    /// <summary>Gets the source path or descriptive name supplied by the caller.</summary>
    public string Source { get; }
    /// <summary>Gets acquisitions in input order. Sample storage is shared with the supplied waveforms.</summary>
    public IReadOnlyList<Waveform> Waveforms { get; }
    /// <summary>Gets the common number of samples per acquisition, at least one.</summary>
    public int SampleCount { get; }
    /// <summary>Gets the number of acquisitions.</summary>
    public int Count => this.Waveforms.Count;
    /// <summary>Number of acquisitions flagged at loading, independent of the analysis exclusion setting.</summary>
    public int FlaggedCount { get; }
    /// <summary>Acquisitions containing ADC value 0 but not 255, independent of exclusion.</summary>
    public int LowerOnlyFlaggedCount { get; }
    /// <summary>Acquisitions containing ADC value 255 but not 0, independent of exclusion.</summary>
    public int UpperOnlyFlaggedCount { get; }
    /// <summary>Acquisitions containing both ADC endpoints, counted once in the total flagged count.</summary>
    public int BothFlaggedCount { get; }
    /// <summary>Gets the positive interval between samples in seconds.</summary>
    public double SampleInterval { get; }
    /// <summary>Gets the finite time of sample zero in seconds.</summary>
    public double TimeOrigin { get; }
    /// <summary>Gets the finite record length <c>N * dt</c> in seconds, one sample interval per sample.</summary>
    /// <remarks>The elapsed time between the first and last samples is <c>(N - 1) * dt</c>.
    /// Spectral analysis uses the reciprocal as its bin spacing.</remarks>
    public double Duration => this.SampleCount * this.SampleInterval;
    /// <summary>Gets the last sample's time on the common time axis, in seconds.</summary>
    public double LastSampleTime => this.TimeOrigin + (this.SampleCount - 1) * this.SampleInterval;
    /// <summary>Gets the minimum available recording timestamp by <see cref="DateTime"/> comparison, or null if none exist.</summary>
    /// <remarks>This may differ from the first acquisition's timestamp, which defines the elapsed-time origin.</remarks>
    public DateTime? FirstRecordedAt { get; }
    /// <summary>Gets the maximum available recording timestamp by <see cref="DateTime"/> comparison, or null if none exist.</summary>
    public DateTime? LastRecordedAt { get; }
    /// <summary>Seconds from the first acquisition's recording time, in file order.</summary>
    /// <remarks>Values may be negative. An entry is null if either timestamp is missing or only one has
    /// <see cref="DateTimeKind.Unspecified"/> kind. Local and UTC times are compared in UTC;
    /// two unspecified times are compared directly.</remarks>
    public IReadOnlyList<double?> ElapsedSeconds { get; }
    /// <summary>Whether comparable elapsed times decrease anywhere in file order, ignoring unavailable times.</summary>
    /// <remarks>Describes the whole source. Long-term analysis reports the same condition for its plotted population only.</remarks>
    public bool HasNonmonotonicTimes { get; }

    /// <summary>Determines whether an acquisition belongs to the analysis population for an exclusion setting.</summary>
    /// <param name="index">Zero-based acquisition index.</param>
    /// <param name="excludePossiblyClipped">Whether acquisitions with any clipping flag are omitted.</param>
    /// <returns>False only when exclusion is enabled and the acquisition is flagged, consistent with <see cref="IncludedCount"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the acquisition range.</exception>
    public bool IsIncluded(int index, bool excludePossiblyClipped) =>
        !excludePossiblyClipped || this.Waveforms[index].ClippingFlags == ClippingFlags.None;

    /// <summary>Gets the number of acquisitions for which <see cref="IsIncluded"/> returns true.</summary>
    /// <param name="excludePossiblyClipped">Whether acquisitions with any clipping flag are omitted.</param>
    public int IncludedCount(bool excludePossiblyClipped) => this.Count - (excludePossiblyClipped ? this.FlaggedCount : 0);

    /// <summary>Gets cached arithmetic means of original calibrated samples, in acquisition order and before any preprocessing.</summary>
    /// <param name="cancellationToken">Checked before cache access and periodically while computing uncached means.</param>
    /// <returns>A shared read-only mean-voltage array. A non-finite source sample gives that acquisition an undefined (NaN) mean.</returns>
    /// <remarks>Call on a worker for the first request. Successful results belong to this source dataset and are independent
    /// of FFT or exclusion settings. Canceled attempts never publish a partial cache; sample buffers must remain unchanged.</remarks>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    public IReadOnlyList<double> GetMeanVoltages(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (this._meanVoltageLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (this._meanVoltages is { } cached) return cached;
            var means = new double[this.Count];
            for (var n = 0; n < means.Length; n++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                means[n] = MeanVoltage(this.Waveforms[n].Samples.Span, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            return this._meanVoltages = Array.AsReadOnly(means);
        }
    }

    private static double MeanVoltage(ReadOnlySpan<double> samples, CancellationToken cancellationToken)
    {
        var mean = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            var value = samples[i];
            if (!double.IsFinite(value)) return double.NaN;
            var delta = value - mean;
            // The weighted form handles opposite-sign extremes whose difference would overflow.
            mean = double.IsFinite(delta) ? mean + delta / (i + 1.0)
                : mean * (i / (i + 1.0)) + value / (i + 1.0);
        }
        return mean;
    }

    /// <summary>Validates a common time axis and captures acquisitions in their supplied order.</summary>
    /// <param name="source">Source path or descriptive name.</param>
    /// <param name="waveforms">Nonempty sequence of equal-length acquisitions; sample buffers are not copied.</param>
    /// <param name="sampleInterval">Finite, positive sample interval in seconds.</param>
    /// <param name="timeOrigin">Finite time of the first sample, in seconds.</param>
    /// <exception cref="InvalidDataException">There are no acquisitions, waveforms are empty or differ in length,
    /// or the time axis cannot be represented as finite values.</exception>
    public WaveformSet(string source, IEnumerable<Waveform> waveforms, double sampleInterval,
        double timeOrigin)
    {
        this.Source = source;
        this.Waveforms = Array.AsReadOnly(waveforms.ToArray());
        if (this.Count == 0) throw new InvalidDataException("No complete waveform acquisitions are available.");
        this.SampleCount = this.Waveforms[0].Samples.Length;
        if (!IsValidTimeAxis(this.SampleCount, sampleInterval, timeOrigin))
            throw new InvalidDataException("Invalid time axis or waveform length (at least one sample is required).");
        foreach (var waveform in this.Waveforms)
        {
            if (waveform.Samples.Length != this.SampleCount)
                throw new InvalidDataException("Waveform lengths differ between acquisitions.");
        }
        (this.FlaggedCount, this.LowerOnlyFlaggedCount, this.UpperOnlyFlaggedCount, this.BothFlaggedCount) =
            CountClippingFlags(this.Waveforms);
        this.SampleInterval = sampleInterval;
        this.TimeOrigin = timeOrigin;
        var times = this.Waveforms.Where(w => w.RecordedAt.HasValue).Select(w => w.RecordedAt!.Value).ToArray();
        this.FirstRecordedAt = times.Length == 0 ? null : times.Min();
        this.LastRecordedAt = times.Length == 0 ? null : times.Max();
        var origin = this.Waveforms[0].RecordedAt;
        this.ElapsedSeconds = Array.AsReadOnly(this.Waveforms.Select(w => RelativeSeconds(w.RecordedAt, origin)).ToArray());
        this.HasNonmonotonicTimes = HasDecrease(this.ElapsedSeconds);
    }

    /// <summary>Counts flagged acquisitions; categories match exact flag values, so an undefined non-zero value
    /// counts only toward the total.</summary>
    private static (int Flagged, int LowerOnly, int UpperOnly, int Both) CountClippingFlags(IReadOnlyList<Waveform> waveforms)
    {
        int flagged = 0, lowerOnly = 0, upperOnly = 0, both = 0;
        foreach (var waveform in waveforms)
        {
            if (waveform.ClippingFlags == ClippingFlags.None) continue;
            flagged++;
            switch (waveform.ClippingFlags)
            {
                case ClippingFlags.Lower: lowerOnly++; break;
                case ClippingFlags.Upper: upperOnly++; break;
                case ClippingFlags.Lower | ClippingFlags.Upper: both++; break;
            }
        }
        return (flagged, lowerOnly, upperOnly, both);
    }

    /// <summary>Returns whether an available time is earlier than the previous available one; missing times are
    /// skipped and equal times are not a decrease.</summary>
    private static bool HasDecrease(IReadOnlyList<double?> times)
    {
        double? previous = null;
        foreach (var elapsed in times)
        {
            if (elapsed is not { } time) continue;
            if (previous is { } last && time < last) return true;
            previous = time;
        }
        return false;
    }

    /// <summary>Checks this type's time-axis invariants, independently of any analysis.</summary>
    /// <param name="sampleCount">Samples per acquisition; at least one is required.</param>
    /// <param name="sampleInterval">Sample interval in seconds; must be finite and positive.</param>
    /// <param name="timeOrigin">Time of the first sample in seconds; must be finite.</param>
    /// <returns>True when the axis is valid and <see cref="Duration"/> and <see cref="LastSampleTime"/> are finite.</returns>
    /// <remarks>Frequency-domain limits (bin spacing, Nyquist frequency) are not waveform invariants.</remarks>
    internal static bool IsValidTimeAxis(int sampleCount, double sampleInterval, double timeOrigin) =>
        sampleCount >= 1 && double.IsFinite(sampleInterval) && sampleInterval > 0 && double.IsFinite(timeOrigin) &&
        double.IsFinite(sampleCount * sampleInterval) && double.IsFinite(timeOrigin + (sampleCount - 1.0) * sampleInterval);

    private static double? RelativeSeconds(DateTime? recordedAt, DateTime? origin)
    {
        if (recordedAt is not { } time || origin is not { } start) return null;
        // Unspecified times are comparable only to other unspecified wall-clock times.
        if ((time.Kind == DateTimeKind.Unspecified) != (start.Kind == DateTimeKind.Unspecified)) return null;
        if (time.Kind != DateTimeKind.Unspecified)
            return (time.ToUniversalTime() - start.ToUniversalTime()).TotalSeconds;
        return (time - start).TotalSeconds;
    }
}

