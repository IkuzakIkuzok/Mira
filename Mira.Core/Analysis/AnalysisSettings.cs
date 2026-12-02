namespace Mira.Core.Analysis;

/// <summary>Window applied after preprocessing and before the FFT.</summary>
/// <remarks>To add a periodic symmetric window: add a value here, a readonly struct implementing
/// <see cref="IPeriodicWindow"/>, and a <c>WindowWeights.Fill</c> case calling <c>FillPeriodic</c> with it;
/// then add independent reference weights and normalization expectations to the window tests.
/// The UI lists these values directly, so no label list or index mapping needs updating.
/// An asymmetric window needs its own fill routine in the same dispatch.</remarks>
public enum WindowFunction
{
    /// <summary>Unit weights; preserves the entire record without tapering.</summary>
    Rectangular,
    /// <summary>Periodic Hann weights, <c>w[k] = (1 - cos(2*pi*k/N))/2</c>.</summary>
    Hann,
    /// <summary>Periodic Hamming weights, <c>w[k] = 0.54 - 0.46*cos(2*pi*k/N)</c>.</summary>
    Hamming
}

/// <summary>Baseline correction applied independently to each acquisition before windowing.</summary>
public enum Preprocessing
{
    /// <summary>Subtracts the acquisition's arithmetic mean.</summary>
    RemoveMean,
    /// <summary>Subtracts the least-squares straight line, including its mean.</summary>
    LinearDetrend,
    /// <summary>Uses the calibrated samples without baseline correction.</summary>
    None
}

/// <summary>Settings shared by every acquisition in an analysis.</summary>
/// <param name="Window">Window whose weight sum is used for coherent-gain normalization.</param>
/// <param name="Preprocessing">Baseline correction performed before applying the window.</param>
/// <param name="ExcludePossiblyClipped">Whether to omit flagged acquisitions from aggregation, retaining all source data and FFTs.</param>
public sealed record AnalysisSettings(WindowFunction Window = WindowFunction.Hann,
    Preprocessing Preprocessing = Preprocessing.RemoveMean, bool ExcludePossiblyClipped = false);

