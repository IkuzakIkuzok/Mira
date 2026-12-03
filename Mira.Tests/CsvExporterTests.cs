using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Core.IO;
using System.Globalization;
using System.Numerics;

namespace Mira.Tests;

[Trait("Category", "Core")]
public sealed class CsvExporterTests
{
    [Fact(DisplayName = "CSV exports: both spectra, DC/Nyquist, no decimation, invariant units and existing selection schema")]
    public void Run()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            foreach (var length in new[] { 8, 9 })
            {
                var data = new WaveformSet("synthetic", Enumerable.Range(0, 2).Select(n => new Waveform(
                    Enumerable.Range(0, length).Select(k => 3 + (n == 0 ? 2 : -2) * Math.Cos(Math.Tau * k / length)
                        + 0.5 * Math.Cos(2 * Math.Tau * k / length) + 1.25 * Math.Cos(4 * Math.Tau * k / length)).ToArray(), null)), 0.125, 0);
                var result = SpectrumAnalyzer.Analyze(data, new(WindowFunction.Rectangular, Preprocessing.None), cancellationToken: TestContext.Current.CancellationToken);
                using var writer = new StringWriter();
                CsvExporter.WriteSpectrum(writer, result);
                var rows = Rows(writer.ToString());
                Assert(rows[0].SequenceEqual(["frequency_hz", "single_shot_rms_v", "coherent_amplitude_v"]), "Spectrum headers must identify both amplitude columns and their units.");
                Assert(rows.Length == result.Frequencies.Count + 1, "Every FFT bin must be exported for even and odd record lengths.");
                double[] rms = [3, 2, 0.5, 0, 1.25];
                double[] coherent = [3, 0, 0.5, 0, 1.25];
                for (var bin = 0; bin < rms.Length; bin++)
                {
                    var row = rows[bin + 1];
                    Assert(row.Length == 3, "Spectrum export must contain only spectral data.");
                    Near(Parse(row[0]), bin / data.Duration);
                    Near(Parse(row[1]), rms[bin]);
                    Near(Parse(row[2]), coherent[bin]);
                    Assert(Parse(row[1]) == result.RmsAmplitudes[bin] && Parse(row[2]) == result.CoherentAmplitudes[bin], "CSV amplitudes must round-trip without display rounding.");
                }
            }

            var zeros = SpectrumAnalyzer.Analyze(new WaveformSet("zero", [new Waveform(new double[8192], null)], 0.001, 0), new(), cancellationToken: TestContext.Current.CancellationToken);
            using var zeroWriter = new StringWriter();
            CsvExporter.WriteSpectrum(zeroWriter, zeros);
            var zeroRows = Rows(zeroWriter.ToString());
            Assert(zeroRows.Length == 4098 && zeroRows.Skip(1).All(row => row[1] == "0" && row[2] == "0"), "Zero and below-log-floor bins must not be removed or decimated.");
            Assert(zeroRows[1][0] == "0" && zeroRows[^1][0] == "500", "DC and the final Nyquist bin must be included.");

            var time = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var points = new[]
            {
                new PhasePoint(1, 4, new Complex(0.0001, -0.0002), 420.5, true, time, time.AddSeconds(1)) { ElapsedSeconds = 0.125 },
                new PhasePoint(5, 5, Complex.Zero, null, false, null, null)
            };
            var selection = new FrequencySelection(1, 125, 0.001, Complex.Zero, 0, 1e-12, points);
            using var detailWriter = new StringWriter();
            CsvExporter.WriteSelectedFrequency(detailWriter, selection);
            var details = Rows(detailWriter.ToString());
            Assert(string.Join(",", details[0]) == "frequency_hz,first_acquisition,last_acquisition,first_recorded_at,last_recorded_at,real_v,imaginary_v,amplitude_v,phase_deg,reliable,elapsed_seconds", "Keep the existing selected-frequency CSV schema.");
            Assert(details.Length == 3 && details.All(row => row.Length == 11), "Selected-frequency exports must contain one row per block.");
            Assert(details[1][0] == "125" && details[1][1] == "1" && details[1][2] == "4", "Frequency and block boundaries must be preserved.");
            Assert(details[1][3] == "2026-01-01T00:00:00.0000000Z" && details[1][4] == "2026-01-01T00:00:01.0000000Z", "Timestamps must remain ISO 8601 regardless of locale.");
            Assert(details[1][5] == "0.0001" && details[1][6] == "-0.0002" && details[1][8] == "420.5" && details[1][9] == "true" && details[1][10] == "0.125", "Physical values, unwrapped phase and elapsed seconds must retain base units.");
            Assert(Parse(details[1][7]) == points[0].Amplitude, "Amplitude precision must be preserved.");
            Assert(details[2][1] == "5" && details[2][2] == "5" && details[2][3] == "" && details[2][4] == "" && details[2][8] == "" && details[2][9] == "false" && details[2][10] == "", "Missing metadata and undefined phases must stay empty, including partial blocks.");
        }
        finally { CultureInfo.CurrentCulture = originalCulture; }
    }

    private static string[][] Rows(string csv) => [.. csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r').Split(','))];
    private static double Parse(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    private static void Near(double actual, double expected) => Assert(double.IsFinite(actual) && Math.Abs(actual - expected) < 1e-12, $"Expected {expected}, got {actual}.");
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
