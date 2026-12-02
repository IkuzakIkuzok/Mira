using Mira.Core.Data;
using System.Numerics;
using System.Runtime.ExceptionServices;

namespace Mira.Core.Analysis;

/// <summary>Computes calibrated one-sided spectra and acquisition-order statistics.</summary>
public static class SpectrumAnalyzer
{
    /// <summary>Estimated analysis budget in bytes for samples, retained coefficients, and FFT working storage.</summary>
    public const long MaximumEstimatedBytes = AnalysisMemory.MaximumEstimatedBytes;

    /// <summary>Checks the FFT-specific requirements that a valid <see cref="WaveformSet"/> does not guarantee.</summary>
    /// <param name="sampleCount">Samples per acquisition, as in <see cref="WaveformSet.SampleCount"/>.</param>
    /// <param name="acquisitionCount">Number of acquisitions to transform.</param>
    /// <param name="sampleInterval">Sample interval in seconds, as in <see cref="WaveformSet.SampleInterval"/>.</param>
    /// <remarks>Call before loading to reject unsuitable data early; <see cref="Analyze"/> repeats the check.</remarks>
    /// <exception cref="InvalidDataException">Fewer than two samples, a frequency axis that cannot be represented,
    /// or an estimated memory requirement above <see cref="MaximumEstimatedBytes"/>.</exception>
    public static void ValidateInput(int sampleCount, int acquisitionCount, double sampleInterval)
    {
        if (sampleCount < 2)
            throw new InvalidDataException("FFT analysis requires at least two samples per acquisition.");
        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0 ||
            !double.IsFinite(1 / (sampleCount * sampleInterval)) || !double.IsFinite(0.5 / sampleInterval))
            throw new InvalidDataException("The sample interval cannot represent the FFT frequency axis as finite values.");
        AnalysisMemory.ValidateAndGetRemainingBytes(sampleCount, acquisitionCount);
    }

    /// <summary>Transforms every acquisition and caches its complex coefficients for frequency selection.</summary>
    /// <param name="data">Waveforms in volts on a common time axis. Sample storage must not change during analysis.</param>
    /// <param name="settings">Window and preprocessing shared by all acquisitions.</param>
    /// <param name="progress">Optional percentage sink. Calls to <c>Report</c> are serialized and strictly increasing,
    /// but may originate from worker threads; the sink controls delivery to its consumers.</param>
    /// <param name="cancellationToken">Cancels preprocessing, FFT scheduling, or aggregation cooperatively.</param>
    /// <returns>All nonnegative-frequency bins, including DC and the Nyquist bin for even sample counts.</returns>
    /// <remarks>
    /// Each coefficient is
    /// <c>C[b] = s[b] / sum(w) * FFT(w * preprocessed)[b] * exp(-i * 2*pi * f[b] * TimeOrigin)</c>
    /// with <c>f[b] = b / (N * dt)</c> and <c>s[b] = 1</c> at DC and even-length Nyquist, otherwise 2.
    /// There is no zero padding. FFTs run in parallel with one reused <c>N</c>-element work buffer per worker,
    /// and each acquisition keeps its own coefficient array; mean and RMS accumulation then runs in acquisition
    /// order, so rounding is deterministic. Progress covers FFTs as 0-90, aggregation as 90-99, and reports 100
    /// after the result is built. The input samples are never modified. An FFT already in progress completes
    /// before observing cancellation.
    /// </remarks>
    /// <exception cref="ArgumentException">A window or preprocessing value is unsupported.</exception>
    /// <exception cref="InvalidDataException">The data does not meet <see cref="ValidateInput"/>, samples are non-finite,
    /// or a transformed coefficient exceeds the numeric range.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    /// <exception cref="OutOfMemoryException">Storage for the analysis cannot be allocated.</exception>
    public static SpectrumResult Analyze(WaveformSet data, AnalysisSettings settings,
        IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(settings.Window) || !Enum.IsDefined(settings.Preprocessing))
            throw new ArgumentException("Unsupported analysis settings.", nameof(settings));
        cancellationToken.ThrowIfCancellationRequested();
        ValidateInput(data.SampleCount, data.Count, data.SampleInterval);
        var length = data.SampleCount;
        var workerCount = AnalysisMemory.GetWorkerCount(length, data.Count, Environment.ProcessorCount);
        var bins = length / 2 + 1;

        var window = new double[length];
        var windowSum = WindowWeights.Fill(window, settings.Window, cancellationToken);

        var frequency = new double[bins];
        FastFourierTransform.PositiveFrequencyScale(frequency, data.SampleInterval, length);
        var correction = CreateCorrections(frequency, length, data.TimeOrigin, windowSum, cancellationToken);

        var lastProgress = -1;
        var progressLock = new Lock();
        void ReportProgress(int value)
        {
            if (progress is null) return;
            lock (progressLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (value <= lastProgress) return;
                lastProgress = value;
                progress.Report(value);
            }
        }

        var coefficients = TransformAcquisitions(data, settings, window, correction, workerCount,
            progress is null ? null : ReportProgress, cancellationToken);
        var result = Aggregate(data, settings, frequency, coefficients, cancellationToken,
            value => ReportProgress(90 + value * 9 / 100));
        ReportProgress(100);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Combines one-sided amplitude normalization and the correction from sample zero to physical time zero.</summary>
    private static Complex[] CreateCorrections(double[] frequency, int length, double timeOrigin, double windowSum,
        CancellationToken cancellationToken)
    {
        var correction = new Complex[frequency.Length];
        for (var b = 0; b < correction.Length; b++)
        {
            if ((b & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            var cycles = b == 0 ? 0 : Math.IEEERemainder(timeOrigin, 1 / frequency[b]) * frequency[b];
            var scale = (b == 0 || length % 2 == 0 && b == length / 2) ? 1 / windowSum : 2 / windowSum;
            correction[b] = Complex.FromPolarCoordinates(scale, -Math.Tau * cycles);
        }
        return correction;
    }

    /// <summary>Runs independent FFTs with worker-local buffers and preserves the public exception and progress contract.</summary>
    /// <remarks>Uses the serialized reporter supplied by Analyze for progress values 0 through 90.</remarks>
    private static Complex[][] TransformAcquisitions(WaveformSet data, AnalysisSettings settings, double[] window,
        Complex[] correction, int workerCount, Action<int>? reportProgress, CancellationToken cancellationToken)
    {
        var coefficients = new Complex[data.Count][];
        var completed = 0;
        reportProgress?.Invoke(0);
        var parallelOptions = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = workerCount };
        try
        {
            Parallel.For(0, data.Count, parallelOptions, () => new Complex[data.SampleCount], (n, _, work) =>
            {
                coefficients[n] = TransformAcquisition(data, settings, n, window, correction, work, cancellationToken);
                if (reportProgress is not null)
                    reportProgress((int)(Interlocked.Increment(ref completed) * 90L / data.Count));
                return work;
            }, _ => { });
        }
        catch (AggregateException error)
        {
            var failures = error.Flatten().InnerExceptions;
            // Preserve domain exceptions understood by callers, retaining all worker errors as the cause.
            if (failures.All(e => e is InvalidDataException || e is OperationCanceledException canceled && canceled.CancellationToken == cancellationToken) &&
                failures.OfType<InvalidDataException>().FirstOrDefault() is { } invalid)
                throw new InvalidDataException(invalid.Message, error);
            if (failures.Any(e => e is OutOfMemoryException))
                throw new OutOfMemoryException("Insufficient memory for parallel FFT analysis.", error);
            if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
            throw;
        }

        return coefficients;
    }

    /// <summary>Aggregates retained FFT coefficients in original order, with equal weight per included acquisition.</summary>
    /// <remarks>Empty populations use NaN internally to distinguish undefined spectra from measured zero signals.</remarks>
    internal static SpectrumResult Aggregate(WaveformSet data, AnalysisSettings settings, double[] frequency,
        Complex[][] coefficients, CancellationToken cancellationToken, Action<int>? progress = null)
    {
        var bins = frequency.Length;
        var means = new Complex[bins];
        var rms = new double[bins];
        var used = 0;
        for (var n = 0; n < data.Count; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!data.IsIncluded(n, settings.ExcludePossiblyClipped)) continue;
            var count = ++used;
            var previousWeight = (count - 1.0) / count;
            var rmsWeight = Math.Sqrt(previousWeight);
            var rmsDivisor = Math.Sqrt(count);
            var row = coefficients[n];
            for (var b = 0; b < bins; b++)
            {
                if ((b & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                var c = row[b];
                means[b] = means[b] * previousWeight + c / count;
                rms[b] = double.Hypot(rms[b] * rmsWeight, c.Magnitude / rmsDivisor);
            }
            progress?.Invoke((int)((n + 1L) * 100 / data.Count));
        }
        if (used == 0)
        {
            Array.Fill(rms, double.NaN);
            Array.Fill(means, new Complex(double.NaN, double.NaN));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new SpectrumResult(data, settings, frequency, coefficients, rms, means);
    }

    /// <summary>Preprocesses and transforms one acquisition into independently owned positive-frequency storage.</summary>
    /// <param name="data">Source waveforms and common time axis.</param>
    /// <param name="settings">Baseline correction to apply before windowing.</param>
    /// <param name="acquisition">Zero-based acquisition index.</param>
    /// <param name="window">Read-only weights, one per input sample.</param>
    /// <param name="correction">Read-only normalization and time-origin factors, one per retained bin.</param>
    /// <param name="work">Worker-exclusive FFT buffer, exactly one element per sample; overwritten and reusable on return.</param>
    /// <param name="cancellationToken">Token checked during sample processing and around the FFT.</param>
    /// <returns>A new coefficient array in volts, separate from the worker's scratch storage.</returns>
    private static Complex[] TransformAcquisition(WaveformSet data, AnalysisSettings settings, int acquisition,
        double[] window, Complex[] correction, Complex[] work, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var samples = data.Waveforms[acquisition].Samples.Span;
        PrepareWindowedSamples(samples, settings.Preprocessing, acquisition, window, work, cancellationToken);
        FastFourierTransform.Forward(work);
        cancellationToken.ThrowIfCancellationRequested();
        var row = new Complex[correction.Length];
        for (var b = 0; b < row.Length; b++)
        {
            if ((b & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            var c = row[b] = work[b] * correction[b];
            if (!double.IsFinite(c.Real) || !double.IsFinite(c.Imaginary) || !double.IsFinite(c.Magnitude))
                throw new InvalidDataException($"The FFT of acquisition {acquisition + 1} exceeded the numeric range.");
        }
        return row;
    }

    /// <summary>Validates samples, fits the requested baseline and fills the existing worker buffer with windowed values.</summary>
    private static void PrepareWindowedSamples(ReadOnlySpan<double> samples, Preprocessing preprocessing, int acquisition,
        double[] window, Complex[] work, CancellationToken cancellationToken)
    {
        var length = samples.Length;
        var mean = 0.0;
        for (var k = 0; k < length; k++)
        {
            if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (!double.IsFinite(samples[k])) throw new InvalidDataException($"Acquisition {acquisition + 1} contains a non-finite sample.");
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
            work[k] = new Complex(window[k] * value, 0);
        }
    }
}
