namespace Mira.Core.Analysis;

/// <summary>Per-acquisition baseline for the selected preprocessing, shared by spectra and mean waveforms so that both
/// apply identical arithmetic.</summary>
internal readonly struct Baseline
{
    private readonly Preprocessing _preprocessing;
    private readonly double _mean;
    private readonly double _slope;
    private readonly double _center;

    private Baseline(Preprocessing preprocessing, double mean, double slope, double center)
    {
        this._preprocessing = preprocessing;
        this._mean = mean;
        this._slope = slope;
        this._center = center;
    }

    /// <summary>Validates that every sample is finite, then fits the mean and, for linear detrending, the
    /// least-squares slope about the record center.</summary>
    /// <param name="samples">One acquisition's samples.</param>
    /// <param name="preprocessing">Baseline correction to fit.</param>
    /// <param name="acquisition">Zero-based acquisition index, used in the error message.</param>
    /// <param name="cancellationToken">Token checked every 4,096 samples in each pass.</param>
    /// <exception cref="InvalidDataException">A sample is not finite.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    internal static Baseline Fit(ReadOnlySpan<double> samples, Preprocessing preprocessing, int acquisition,
        CancellationToken cancellationToken)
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
        return new Baseline(preprocessing, mean, slope, center);
    }

    /// <summary>Returns sample <paramref name="k"/> after correction: unchanged for <see cref="Preprocessing.None"/>.</summary>
    internal double Correct(double sample, int k) =>
        this._preprocessing == Preprocessing.None ? sample : sample - this._mean - this._slope * (k - this._center);
}
