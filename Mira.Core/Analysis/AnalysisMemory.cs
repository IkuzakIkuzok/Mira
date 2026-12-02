using System.Globalization;

namespace Mira.Core.Analysis;

/// <summary>Memory estimates for <see cref="SpectrumAnalyzer"/>: source samples, retained coefficients, and FFT scratch space.</summary>
/// <remarks>The figures follow the analyzer's own storage layout, so they belong to the analysis rather than to loading.</remarks>
internal static class AnalysisMemory
{
    /// <summary>Estimated analysis budget in bytes (1 GiB), not a process-wide memory limit.</summary>
    public const long MaximumEstimatedBytes = 1L << 30;

    /// <summary>Reserves waveform, coefficient, and single-worker storage within the analysis budget.</summary>
    /// <param name="sampleCount">Validated number of samples per acquisition, at least two.</param>
    /// <param name="acquisitionCount">Nonnegative number of acquisitions.</param>
    /// <returns>Bytes available for additional FFT workers.</returns>
    /// <exception cref="InvalidDataException">The base estimate exceeds the analysis budget.</exception>
    public static long ValidateAndGetRemainingBytes(int sampleCount, int acquisitionCount)
    {
        var perRecord = 8L * sampleCount + 16L * (sampleCount / 2 + 1) + 128;
        var workingBytes = 64L * sampleCount;
        if (workingBytes > MaximumEstimatedBytes || acquisitionCount > (MaximumEstimatedBytes - workingBytes) / perRecord)
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"Estimated analysis memory exceeds the {MaximumEstimatedBytes >> 20:N0} MiB limit. Split the measurement into smaller files."));
        return MaximumEstimatedBytes - workingBytes - perRecord * acquisitionCount;
    }

    /// <summary>Bounds FFT concurrency by acquisition count, processors, and estimated scratch space.</summary>
    /// <param name="sampleCount">Validated number of samples per acquisition, at least two.</param>
    /// <param name="acquisitionCount">Positive number of acquisitions.</param>
    /// <param name="processorCount">Positive number of available logical processors.</param>
    /// <returns>At least one worker if the base estimate fits the budget.</returns>
    /// <exception cref="InvalidDataException">The base estimate exceeds the analysis budget.</exception>
    public static int GetWorkerCount(int sampleCount, int acquisitionCount, int processorCount)
    {
        var remaining = ValidateAndGetRemainingBytes(sampleCount, acquisitionCount);
        // The existing estimate includes one worker. Each extra worker needs a complex input
        // buffer plus FFT scratch space (including array-pool rounding for non-power-of-two FFTs).
        var additionalWorkerBytes = 48L * sampleCount;
        return (int)Math.Min(Math.Min(processorCount, acquisitionCount), 1 + remaining / additionalWorkerBytes);
    }
}
