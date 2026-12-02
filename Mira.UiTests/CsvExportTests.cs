using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using Mira.Controls;
using Mira.Core.Analysis;

namespace Mira.UiTests;

internal static class CsvExportTests
{
    public static async Task RunAsync(MainForm form, string artifacts)
    {
        var result = Field<SpectrumResult>(form, "_result");
        var selection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        var sourceHash = SHA256.HashData(await File.ReadAllBytesAsync(result.Data.Source));
        var rms = Field<CheckBox>(form, "_rmsVisible");
        var coherent = Field<CheckBox>(form, "_meanVisible");
        var logX = Field<CheckBox>(form, "_logFrequency");
        var logY = Field<CheckBox>(form, "_logAmplitude");
        var original = (rms.Checked, coherent.Checked, logX.Checked, logY.Checked);
        var culture = CultureInfo.CurrentCulture;
        var export = Field<Button>(form, "_export");
        var menu = Field<ContextMenuStrip>(form, "_exportMenu");
        export.PerformClick();
        try
        {
            Assert(menu.Visible && menu.Items.Cast<ToolStripItem>().Select(item => item.Text).SequenceEqual(["Selected frequency details…", "Frequency spectra (RMS + coherent)…"]), "The export button must offer both data types before opening a save dialog.");
            using var bitmap = new Bitmap(menu.Width, menu.Height);
            menu.DrawToBitmap(bitmap, menu.ClientRectangle);
            bitmap.Save(Path.Combine(artifacts, "export-menu.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        finally { menu.Close(); }
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            using var detailsDialog = MainForm.CreateCsvSaveDialog("measurement.bin", exportSpectra: false, frequency: 12.5);
            using var spectrumDialog = MainForm.CreateCsvSaveDialog("measurement.bin", exportSpectra: true, frequency: 12.5);
            foreach (var dialog in new[] { detailsDialog, spectrumDialog })
            {
                Assert(dialog.Filter == "CSV files (*.csv)|*.csv", "The save dialog must only select a destination; data type is already chosen.");
                Assert(dialog.FilterIndex == 1 && dialog.DefaultExt == "csv" && dialog.AddExtension && dialog.OverwritePrompt, "Preserve CSV extension and overwrite confirmation defaults.");
            }
            Assert(detailsDialog.Title.Contains("selected frequency details") && detailsDialog.FileName == "measurement_12.5Hz.csv", "Detail filenames must identify the frequency using invariant decimals.");
            Assert(spectrumDialog.Title.Contains("frequency spectra") && spectrumDialog.FileName == "measurement_spectra.csv", "Spectra filenames must identify both complete spectra.");
            logX.Checked = logY.Checked = true;
            var plot = Field<PlotView>(form, "_spectrum");
            var area = (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
            MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, (int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2), 120), Keys.Control);
            Assert(Field<double>(plot, "_xMin") > 0, "Verify export with DC outside the visible log-frequency range.");

            string? baseline = null;
            foreach (var visible in new[] { (true, true), (false, true), (true, false), (false, false) })
            {
                rms.Checked = visible.Item1;
                coherent.Checked = visible.Item2;
                var path = Path.Combine(artifacts, $"spectrum-{visible.Item1}-{visible.Item2}.csv");
                await form.SaveCsvAsync(path, exportSpectrum: true);
                var bytes = await File.ReadAllBytesAsync(path);
                Assert(bytes.AsSpan(0, 3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "Retain UTF-8 BOM for CSV files.");
                var text = await File.ReadAllTextAsync(path);
                if (baseline is null) baseline = text;
                else Assert(text == baseline, "Both complete spectra must be identical for every visibility setting.");
                var lines = await File.ReadAllLinesAsync(path);
                Assert(lines[0] == "frequency_hz,single_shot_rms_v,coherent_amplitude_v", "Spectrum export must not include selected-frequency detail columns.");
                Assert(lines.Length == result.Frequencies.Count + 1, "Export all FFT bins, including DC and offscreen bins.");
                for (var bin = 0; bin < result.Frequencies.Count; bin++)
                {
                    var fields = lines[bin + 1].Split(',');
                    Assert(fields.Length == 3 && Parse(fields[0]) == result.Frequencies[bin] && Parse(fields[1]) == result.RmsAmplitudes[bin] && Parse(fields[2]) == result.CoherentAmplitudes[bin], "Export exact cached spectra in Hz and V.");
                }
                Assert(lines[1].StartsWith("0,", StringComparison.Ordinal), "The first spectral row must be DC.");
            }

            var detailsPath = Path.Combine(artifacts, "selected-frequency.csv");
            await form.SaveCsvAsync(detailsPath, exportSpectrum: false);
            var details = await File.ReadAllLinesAsync(detailsPath);
            Assert(details[0].Contains("first_acquisition") && !details[0].Contains("single_shot_rms_v"), "Selected-frequency mode must preserve its own schema.");
            Assert(details.Length == selection.Points.Count + 1 && details.Skip(1).All(line => Parse(line.Split(',')[0]) == selection.Frequency), "Export the current selection only in detail mode.");

            foreach (var spectrum in new[] { false, true })
            {
                var rejected = false;
                try { await form.SaveCsvAsync(result.Data.Source, spectrum); }
                catch (IOException) { rejected = true; }
                Assert(rejected, "Both export modes must protect the source measurement.");
            }
            var exportedSourceHash = SHA256.HashData(await File.ReadAllBytesAsync(result.Data.Source));
            Assert(sourceHash.SequenceEqual(exportedSourceHash), "Export must not modify the source data.");
            Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")) && ReferenceEquals(selection, Field<SelectionPlotData>(form, "_selectionPlotData").Selection), "CSV export must reuse analysis results without changing the selection.");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            (rms.Checked, coherent.Checked, logX.Checked, logY.Checked) = original;
            Field<PlotView>(form, "_spectrum").ResetView();
        }
        Console.WriteLine("PASS CSV UI: export menu, destination dialogs, filenames, actual files, both spectra under every visibility setting, logarithmic zoom, DC/all bins, base units, BOM and source protection.");
    }

    private static double Parse(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
