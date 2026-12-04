using Mira.Core.Data;

namespace Mira.Core.Analysis;

/// <summary>Immutable equal-weight average of independently preprocessed acquisitions on their common time axis.</summary>
public sealed class MeanWaveform
{
    /// <summary>Gets the shared source data.</summary>
    public WaveformSet Data { get; }
    /// <summary>Gets the baseline correction applied to each acquisition.</summary>
    public Preprocessing Preprocessing { get; }
    /// <summary>Gets whether flagged acquisitions were excluded.</summary>
    public bool ExcludePossiblyClipped { get; }
    /// <summary>Gets the number of acquisitions averaged.</summary>
    public int UsedCount { get; }
    /// <summary>Gets the zero-based first acquisition in the averaged range.</summary>
    public int FirstAcquisition { get; }
    /// <summary>Gets the number of acquisitions in the range, including excluded acquisitions.</summary>
    public int AcquisitionCount { get; }
    /// <summary>Gets the read-only mean samples in volts, or an empty list when no acquisitions are used.</summary>
    public IReadOnlyList<double> Voltages { get; }

    private MeanWaveform(WaveformSet data, Preprocessing preprocessing, bool exclude, double[] voltages,
        int firstAcquisition, int acquisitionCount, int usedCount)
    {
        this.Data = data;
        this.Preprocessing = preprocessing;
        this.ExcludePossiblyClipped = exclude;
        this.FirstAcquisition = firstAcquisition;
        this.AcquisitionCount = acquisitionCount;
        this.UsedCount = usedCount;
        this.Voltages = Array.AsReadOnly(voltages);
    }

    /// <summary>Averages included acquisitions after baseline correction, without windowing or modifying source samples.</summary>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The preprocessing value is undefined.</exception>
    /// <exception cref="InvalidDataException">An included acquisition contains a non-finite sample.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested; no partial result is returned.</exception>
    public static MeanWaveform Create(WaveformSet data, Preprocessing preprocessing,
        bool excludePossiblyClipped, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Create(data, preprocessing, excludePossiblyClipped, 0, data.Count, cancellationToken);
    }

    /// <summary>Averages only included acquisitions in the specified original-file range.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The range is empty or outside the source.</exception>
    public static MeanWaveform Create(WaveformSet data, Preprocessing preprocessing,
        bool excludePossiblyClipped, int firstAcquisition, int acquisitionCount, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (firstAcquisition < 0 || firstAcquisition >= data.Count) throw new ArgumentOutOfRangeException(nameof(firstAcquisition));
        if (acquisitionCount < 1 || acquisitionCount > data.Count - firstAcquisition) throw new ArgumentOutOfRangeException(nameof(acquisitionCount));
        if (!Enum.IsDefined(preprocessing)) throw new ArgumentException("Unsupported preprocessing.", nameof(preprocessing));
        cancellationToken.ThrowIfCancellationRequested();
        var end = firstAcquisition + acquisitionCount;
        var used = CountUsed(data, excludePossiblyClipped, firstAcquisition, end, cancellationToken);
        var voltages = new double[used == 0 ? 0 : data.SampleCount];
        for (var n = firstAcquisition; n < end; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (data.IsIncluded(n, excludePossiblyClipped)) AddCorrected(voltages, data.Waveforms[n].Samples.Span, preprocessing, n, cancellationToken);
        }
        DivideInPlace(voltages, used, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new MeanWaveform(data, preprocessing, excludePossiblyClipped, voltages, firstAcquisition, acquisitionCount, used);
    }

    private static int CountUsed(WaveformSet data, bool excludePossiblyClipped, int first, int end, CancellationToken cancellationToken)
    {
        var used = 0;
        for (var n = first; n < end; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (data.IsIncluded(n, excludePossiblyClipped)) used++;
        }
        return used;
    }

    /// <summary>Adds one acquisition's baseline-corrected samples to the running sums.</summary>
    private static void AddCorrected(Span<double> sums, ReadOnlySpan<double> samples, Preprocessing preprocessing, int acquisition,
        CancellationToken cancellationToken)
    {
        var baseline = Baseline.Fit(samples, preprocessing, acquisition, cancellationToken);
        for (var k = 0; k < samples.Length; k++)
        {
            if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            sums[k] += baseline.Correct(samples[k], k);
        }
    }

    private static void DivideInPlace(Span<double> values, int divisor, CancellationToken cancellationToken)
    {
        for (var k = 0; k < values.Length; k++)
        {
            if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            values[k] /= divisor;
        }
    }
}
