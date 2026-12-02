using Dirge;
using System.Text;

namespace Mira.Core.IO;

/// <summary>The supplied Aquila reader; all records share one preamble.</summary>
/// <remarks>The preamble contains a sample count and five calibration doubles. Each record contains a
/// <see cref="DateTime.ToBinary"/> timestamp followed by unsigned sample bytes. The reader advances sequentially
/// and is not thread-safe. Disposing it closes the stream unless the constructor's leaveOpen argument is true.
/// The reader validates only the binary layout. Whether the header forms a valid waveform set, can be calibrated,
/// or suits a particular analysis is decided by callers (for example <c>WaveformLoader</c>); a one-sample record is
/// valid here. The Aquila repository is the source of this layout, not a build or runtime dependency.</remarks>
[AutoDispose]
public sealed partial class WaveformsReader : IDisposable
{
    private readonly BinaryReader _reader;
    private int _recordsRead;
    /// <summary>Gets the number of unsigned sample bytes in each acquisition.</summary>
    public int WaveformLength { get; }
    /// <summary>Gets the sample interval in seconds.</summary>
    public double XIncrement { get; }
    /// <summary>Gets the first sample's time in seconds.</summary>
    public double XZero { get; }
    /// <summary>Gets the calibration slope in volts per ADC count.</summary>
    public double YMultiplier { get; }
    /// <summary>Gets the calibration offset in volts.</summary>
    public double YZero { get; }
    /// <summary>Gets the ADC-count offset subtracted before applying the calibration slope.</summary>
    public double YOffset { get; }
    /// <summary>Gets the complete record count inferred from the remaining stream length after the preamble.</summary>
    public int WaveformCount { get; }

    /// <summary>Reads the preamble at the stream's current position and checks that the remaining bytes form complete records.</summary>
    /// <param name="stream">Readable, seekable binary stream positioned at the preamble.</param>
    /// <param name="leaveOpen">Whether disposing the reader leaves the stream open.</param>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be read or sought.</exception>
    /// <exception cref="InvalidDataException">The preamble is truncated, the sample count is negative, the final record
    /// is incomplete, or the record count exceeds the supported range.</exception>
    public WaveformsReader(Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
            throw new ArgumentException("A readable, seekable stream is required.", nameof(stream));
        this._reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen);
        try
        {
            this.WaveformLength = this._reader.ReadInt32();
            this.XIncrement = this._reader.ReadDouble();
            this.XZero = this._reader.ReadDouble();
            this.YMultiplier = this._reader.ReadDouble();
            this.YZero = this._reader.ReadDouble();
            this.YOffset = this._reader.ReadDouble();
            // A negative count cannot describe a record; every other header value is data for the caller to judge.
            if (this.WaveformLength < 0)
                throw new InvalidDataException("The header's sample count is negative.");

            var bytes = stream.Length - stream.Position;
            var recordSize = sizeof(long) + (long)this.WaveformLength;
            if (bytes % recordSize != 0)
                throw new InvalidDataException($"The final acquisition is incomplete: each record requires {recordSize:N0} bytes, but only {bytes % recordSize:N0} bytes remain.");
            if (bytes / recordSize > int.MaxValue)
                throw new InvalidDataException("The acquisition count exceeds the supported range.");
            this.WaveformCount = (int)(bytes / recordSize);
        }
        catch (EndOfStreamException ex)
        {
            this._reader.Dispose();
            throw new InvalidDataException("The file header is truncated.", ex);
        }
        catch
        {
            this._reader.Dispose();
            throw;
        }
    }

    /// <summary>Reads the next timestamp and raw waveform, advancing by one complete acquisition.</summary>
    /// <param name="buffer">Destination containing exactly <see cref="WaveformLength"/> bytes.</param>
    /// <param name="measuredTime">Decoded recording timestamp on success; default when no records remain.</param>
    /// <returns>True when a record was read; false only after the inferred record count is exhausted.</returns>
    /// <exception cref="ArgumentException">The buffer has the wrong length.</exception>
    /// <exception cref="InvalidDataException">A record has an invalid timestamp or an incomplete payload.</exception>
    public bool TryRead(Span<byte> buffer, out DateTime measuredTime)
    {
        if (buffer.Length != this.WaveformLength)
            throw new ArgumentException($"The buffer must contain exactly {this.WaveformLength} bytes.", nameof(buffer));
        measuredTime = default;
        if (this._recordsRead == this.WaveformCount) return false;
        try
        {
            measuredTime = DateTime.FromBinary(this._reader.ReadInt64());
            this._reader.ReadExactly(buffer);
            this._recordsRead++;
            return true;
        }
        catch (Exception ex) when (ex is EndOfStreamException or ArgumentException)
        {
            throw new InvalidDataException($"Acquisition {this._recordsRead + 1:N0} has an invalid timestamp or an incomplete waveform.", ex);
        }
    }

    /// <summary>Unsigned byte conversion from Aquila/Core/CliCore.Conversion.cs.</summary>
    /// <param name="input">Unsigned ADC samples, which are not modified.</param>
    /// <param name="output">Destination of the same length, overwritten with calibrated volts.</param>
    /// <remarks>Uses <c>volts = input * YMultiplier + YZero - YOffset * YMultiplier</c> with fused multiply-add.</remarks>
    /// <exception cref="ArgumentException">The input and output lengths differ.</exception>
    /// <exception cref="InvalidDataException">Calibration produces a non-finite voltage.</exception>
    public void ConvertToVoltage(ReadOnlySpan<byte> input, Span<double> output)
    {
        if (input.Length != output.Length) throw new ArgumentException("Input and output lengths must match.");
        var offset = this.YZero - this.YOffset * this.YMultiplier;
        for (var i = 0; i < input.Length; i++)
        {
            output[i] = Math.FusedMultiplyAdd(input[i], this.YMultiplier, offset);
            if (!double.IsFinite(output[i])) throw new InvalidDataException("Voltage conversion produced a non-finite value.");
        }
    }
}

