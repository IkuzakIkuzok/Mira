using Mira.Core.Buffers;
using Mira.Core.Data;
using System.Runtime.CompilerServices;

namespace Mira.Core.IO;

/// <summary>Checks a measurement's shape before its acquisitions are read, for requirements of the intended use.</summary>
/// <param name="sampleCount">Samples per acquisition.</param>
/// <param name="acquisitionCount">Number of acquisitions in the file.</param>
/// <param name="sampleInterval">Sample interval in seconds.</param>
/// <exception cref="InvalidDataException">The measurement is unsuitable; loading stops before reading any record.</exception>
public delegate void WaveformShapeCheck(int sampleCount, int acquisitionCount, double sampleInterval);

/// <summary>Loads binary acquisitions in file order and converts their samples to volts.</summary>
/// <remarks>Produces a valid <see cref="WaveformSet"/> without assuming any analysis. Callers with further
/// requirements, such as FFT analysis, pass a <see cref="WaveformShapeCheck"/> to reject data before reading it.</remarks>
public static class WaveformLoader
{
    /// <summary>Reads a measurement without changing the source file.</summary>
    /// <param name="path">Path to a binary measurement with a common preamble.</param>
    /// <param name="progress">Optional approximate percentage sink, called synchronously on the loading thread.</param>
    /// <param name="cancellationToken">Token checked before reading each acquisition.</param>
    /// <param name="checkShape">Optional caller requirement applied after the header is validated and before any
    /// record is read, for example <c>SpectrumAnalyzer.ValidateInput</c>.</param>
    /// <returns>Calibrated waveforms and an absolute source path.</returns>
    /// <exception cref="InvalidDataException">The measurement is empty, malformed, cannot form a valid
    /// <see cref="WaveformSet"/>, cannot be calibrated, or is rejected by <paramref name="checkShape"/>.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested while reading acquisitions.</exception>
    /// <exception cref="IOException">The source file cannot be opened or read.</exception>
    public static WaveformSet Load(string path, IProgress<int>? progress = null, CancellationToken cancellationToken = default,
        WaveformShapeCheck? checkShape = null)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new WaveformsReader(stream);
        ValidateHeader(reader);
        checkShape?.Invoke(reader.WaveformLength, reader.WaveformCount, reader.XIncrement);
        if (reader.WaveformCount == 0) throw new InvalidDataException("The file contains no waveform acquisitions.");

        var records = new Waveform[reader.WaveformCount];

        using var pooled = new PooledBuffer<byte>(reader.WaveformLength);
        var buffer = reader.WaveformLength <= 0x1000 ? stackalloc byte[reader.WaveformLength] : pooled.GetSpan();

        for (var n = 0; n < records.Length; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!reader.TryRead(buffer, out var time)) throw new InvalidDataException("The file ended before the expected acquisition count was reached.");

            var volts = new double[buffer.Length];
            reader.ConvertToVoltage(buffer, volts);
            var flags = CheckClipped(buffer);
            records[n] = new Waveform(volts, time) { ClippingFlags = flags };

            if (n % Math.Max(1, records.Length / 100) == 0) progress?.Report((n + 1) * 100 / records.Length);
        }
        return new WaveformSet(Path.GetFullPath(path), records, reader.XIncrement, reader.XZero);
    }

    /// <summary>Rejects a readable header that cannot form a valid <see cref="WaveformSet"/> or be calibrated,
    /// before any record is read.</summary>
    /// <remarks>The reader accepts any well-formed header; the time-axis rule is <see cref="WaveformSet"/>'s own,
    /// which it enforces again when constructed. No analysis-specific requirement is applied here.</remarks>
    /// <exception cref="InvalidDataException">The sample count, time axis, or voltage calibration is unusable.</exception>
    private static void ValidateHeader(WaveformsReader reader)
    {
        if (!WaveformSet.IsValidTimeAxis(reader.WaveformLength, reader.XIncrement, reader.XZero) ||
            !double.IsFinite(reader.YMultiplier) || reader.YMultiplier == 0 ||
            !double.IsFinite(reader.YZero) || !double.IsFinite(reader.YOffset))
            throw new InvalidDataException("Invalid sample count, time axis, or voltage calibration in the header.");
    }

    /// <summary>Tests the raw ADC bytes for either endpoint, independently of the voltage calibration.</summary>
    /// <remarks>Called before the reused read buffer is overwritten by the next record.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ClippingFlags CheckClipped(ReadOnlySpan<byte> samples)
    {
        var flags = ClippingFlags.None;
        if (samples.Contains((byte)0)) flags |= ClippingFlags.Lower;
        if (samples.Contains((byte)255)) flags |= ClippingFlags.Upper;
        return flags;
    }
}
