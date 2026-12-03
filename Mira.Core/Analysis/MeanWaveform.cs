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
        var used = 0;
        for (var n = firstAcquisition; n < end; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (data.IsIncluded(n, excludePossiblyClipped)) used++;
        }
        var voltages = new double[used == 0 ? 0 : data.SampleCount];
        for (var n = firstAcquisition; n < end; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!data.IsIncluded(n, excludePossiblyClipped)) continue;
            var samples = data.Waveforms[n].Samples.Span;
            var length = samples.Length;
            // Keep the baseline arithmetic identical to SpectrumAnalyzer.PrepareWindowedSamples.
            var mean = 0.0;
            for (var k = 0; k < length; k++)
            {
                if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (!double.IsFinite(samples[k])) throw new InvalidDataException($"Acquisition {n + 1} contains a non-finite sample.");
                mean += (samples[k] - mean) / (k + 1);
            }
            var slope = 0.0;
            var center = (length - 1) / 2.0;
            if (preprocessing == Preprocessing.LinearDetrend)
            {
                var denominator = length * ((double)length * length - 1) / 12;
                for (var k = 0; k < length; k++)
                {
                    if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                    slope += (k - center) * (samples[k] - mean) / denominator;
                }
            }
            for (var k = 0; k < length; k++)
            {
                if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                var value = preprocessing == Preprocessing.None ? samples[k] : samples[k] - mean - slope * (k - center);
                voltages[k] += value;
            }
        }
        for (var k = 0; k < voltages.Length; k++)
        {
            if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            voltages[k] /= used;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new MeanWaveform(data, preprocessing, excludePossiblyClipped, voltages, firstAcquisition, acquisitionCount, used);
    }
}
