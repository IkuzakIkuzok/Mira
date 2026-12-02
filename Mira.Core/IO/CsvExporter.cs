using System.Globalization;
using Mira.Core.Analysis;

namespace Mira.Core.IO;

/// <summary>Writes analysis results in base units, independently of plot settings.</summary>
public static class CsvExporter
{
    /// <summary>Writes both RMS and coherent spectra, including DC and every cached frequency bin.</summary>
    /// <param name="writer">Destination, left open; the caller controls encoding and any byte-order mark.</param>
    /// <param name="result">Complete cached spectra to export, regardless of plot visibility or logarithmic axes.</param>
    /// <remarks>Writes a header followed by hertz and volts using invariant, round-trip numeric formatting.
    /// Uses the result's current exclusion setting; undefined amplitudes are empty fields.</remarks>
    /// <exception cref="ArgumentNullException">The writer or result is null.</exception>
    public static void WriteSpectrum(TextWriter writer, SpectrumResult result)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(result);
        writer.WriteLine("frequency_hz,single_shot_rms_v,coherent_amplitude_v");
        // Use all cached FFT bins, including DC, hidden curves and values below the log floor.
        for (var bin = 0; bin < result.Frequencies.Count; bin++)
            writer.WriteLine(string.Join(",", Number(result.Frequencies[bin]),
                Number(result.RmsAmplitudes[bin]), Number(result.CoherentAmplitudes[bin])));
    }

    /// <summary>Writes the selected frequency's complete block data with complex amplitudes, phases, and recording times.</summary>
    /// <param name="writer">Destination, left open; the caller controls encoding and any byte-order mark.</param>
    /// <param name="selection">Selection whose block size and phase-unwrapping choices are preserved.</param>
    /// <remarks>Uses hertz, volts, degrees, and seconds with invariant numeric formatting and ISO 8601 timestamps.
    /// Missing timestamps, elapsed times, and undefined phases are empty fields; no display decimation is applied.
    /// Empty original blocks are omitted, and retained rows keep their original acquisition ranges.</remarks>
    /// <exception cref="ArgumentNullException">The writer or selection is null.</exception>
    public static void WriteSelectedFrequency(TextWriter writer, FrequencySelection selection)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(selection);
        writer.WriteLine("frequency_hz,first_acquisition,last_acquisition,first_recorded_at,last_recorded_at,real_v,imaginary_v,amplitude_v,phase_deg,reliable,elapsed_seconds");
        foreach (var point in selection.Points)
            writer.WriteLine(string.Join(",", Number(selection.Frequency),
                point.FirstAcquisition.ToString(CultureInfo.InvariantCulture),
                point.LastAcquisition.ToString(CultureInfo.InvariantCulture),
                point.FirstRecordedAt?.ToString("O", CultureInfo.InvariantCulture),
                point.LastRecordedAt?.ToString("O", CultureInfo.InvariantCulture),
                Number(point.Coefficient.Real), Number(point.Coefficient.Imaginary), Number(point.Amplitude),
                point.PhaseDegrees is { } phase ? Number(phase) : "", point.IsReliable ? "true" : "false",
                point.ElapsedSeconds is { } elapsed ? Number(elapsed) : ""));
    }

    private static string Number(double value) => double.IsFinite(value) ? value.ToString("R", CultureInfo.InvariantCulture) : "";
}
