using System.Diagnostics;
using System.Drawing.Imaging;
using System.Numerics;
using System.Reflection;
using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;

namespace Mira.UiTests;

internal static class ClippedExclusionUiTests
{
    public static async Task RunAsync(MainForm form, string artifacts, string sample)
    {
        var toggle = Field<CheckBox>(form, "_excludeClipped");
        Assert(!toggle.Checked, "Clipping exclusion must default to OFF.");
        var originalSize = form.Size;
        var file = Path.Combine(artifacts, "possibly-clipped.bin");
        var allFile = Path.Combine(artifacts, "all-possibly-clipped.bin");
        WriteFixture(file, [true, true, false, false, true, true, false, true, false, false, true, true]);
        WriteFixture(allFile, [true, true, true, true]);
        try
        {
            Suppress(form, () =>
            {
                Field<ComboBox>(form, "_window").SelectedItem = WindowFunction.Rectangular;
                Field<ComboBox>(form, "_preprocess").SelectedItem = Preprocessing.None;
                Field<CheckBox>(form, "_unwrap").Checked = true;
                Field<CheckBox>(form, "_trajectory").Checked = true;
            });
            await form.LoadFileAsync(file);
            await Ready(form);
            Field<NumericUpDown>(form, "_block").Value = 2;
            await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Points.Count == 6 && Field<Button>(form, "_export").Enabled);
            var all = Field<SpectrumResult>(form, "_result");
            var data = all.Data;
            const string breakdown = "Flagged 7 (Lower only: 2 / Upper only: 4 / Both: 1)";
            Assert(Field<Label>(form, "_metadata").Text.Contains(breakdown), "Loaded source counts must distinguish all endpoint combinations.");
            var before = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
            var watch = Stopwatch.StartNew();
            toggle.Checked = true;
            await Ready(form);
            Console.WriteLine($"Exclusion UI toggle to completed selection: {watch.Elapsed.TotalMilliseconds:F2} ms (includes the selection timer and UI polling).");
            var filtered = Field<SpectrumResult>(form, "_result");
            var selected = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
            Assert(filtered.UsedCount == 5 && data.FlaggedCount == 7 && ReferenceEquals(data, filtered.Data), "Used counts must change without reloading or removing acquisitions.");
            Assert(ReferenceEquals(Coefficients(all), Coefficients(filtered)), "Exclusion must reuse FFT coefficients.");
            Assert(selected.Points.Select(p => (p.FirstAcquisition, p.LastAcquisition, p.UsedAcquisitions)).SequenceEqual([(3, 4, 2), (7, 8, 1), (9, 10, 2)]), "UI block points must retain fixed ranges and included counts.");
            Assert(selected.Points.All(p => p.ElapsedSeconds == before.Points[p.BlockIndex].ElapsedSeconds), "Elapsed positions must stay fixed across exclusion.");
            var metadata = Field<Label>(form, "_metadata").Text;
            Assert(metadata.Contains($"Total 12 / {breakdown} / Used 5") && metadata.Contains($"{1 / Math.Sqrt(5):P2}"), "Counts and 1/sqrt(N) must describe the included population without changing the source breakdown.");
            Assert(Field<ToolStripStatusLabel>(form, "_status").Text?.Contains(breakdown) == true, "The status bar must include the clipping breakdown.");
            Assert(Field<ToolStripStatusLabel>(form, "_status").Text?.Contains("possible clipping") == true, "Exclusion must not clear the original warning.");
            Assert(Field<SelectionPlotData>(form, "_selectionPlotData").Covariance.Blocks == 3, "Covariance must use every nonempty block, including weak points.");
            CheckGapsAndHover(form, selected);
            var resultBeforeDisplayChange = Field<SpectrumResult>(form, "_result");
            var cache = Field<SelectionPlotData>(form, "_selectionPlotData");
            Field<CheckBox>(form, "_covarianceEllipse").Checked = true;
            Field<CheckBox>(form, "_rmsVisible").Checked = false;
            Field<CheckBox>(form, "_rmsVisible").Checked = true;
            Assert(ReferenceEquals(resultBeforeDisplayChange, Field<SpectrumResult>(form, "_result")) && ReferenceEquals(cache, Field<SelectionPlotData>(form, "_selectionPlotData")), "Display-only controls must not reaggregate or prepare new selection data.");
            Save(form, Path.Combine(artifacts, "exclude-clipped.png"));
            form.Size = form.MinimumSize;
            foreach (var control in new Control[] { toggle, Field<ComboBox>(form, "_phaseAxis"), Field<NumericUpDown>(form, "_frequency"), Field<CheckBox>(form, "_trajectory") })
                Assert(control.Parent!.ClientRectangle.Contains(control.Bounds), "Analysis controls must fit at the minimum window size.");
            Save(form, Path.Combine(artifacts, "exclude-clipped-minimum.png"));
            form.Size = originalSize;
            toggle.Checked = false;
            await Ready(form);
            Assert(all.Means.SequenceEqual(Field<SpectrumResult>(form, "_result").Means), "Turning exclusion off must restore the complete population.");
            await CheckOrderingAsync(form);

            toggle.Checked = true;
            await Ready(form);
            await form.LoadFileAsync(allFile);
            await Ready(form);
            var empty = Field<SpectrumResult>(form, "_result");
            Assert(empty.UsedCount == 0 && !Field<SelectionPlotData>(form, "_selectionPlotData").Selection.IsDefined, "All excluded acquisitions must leave an undefined analysis.");
            Assert(Field<Label>(form, "_metadata").Text.Contains("Used 0 (1/√N: —)"), "An empty population has no random-phase reference.");
            Assert(!Field<Label>(form, "_summary").Text.Contains("NaN") && Field<Label>(form, "_summary").Text.Contains("RMS = —"), "Undefined readouts must not display NaN or a fabricated zero.");
            Assert(Field<PlotView>(form, "_iq").Vector is null && Field<PlotView>(form, "_iq").CovarianceEllipse.Count == 0 && Series(Field<PlotView>(form, "_iq")).Points.Count == 0, "No points, vector or ellipse may be fabricated for an empty population.");
            Assert(Field<PlotView>(form, "_iq").DescribePoint is null, "I/Q tooltips must remain disabled.");
            await form.SaveCsvAsync(Path.Combine(artifacts, "all-excluded-spectra.csv"), true);
            await form.SaveCsvAsync(Path.Combine(artifacts, "all-excluded-details.csv"), false);
            Assert(File.ReadAllLines(Path.Combine(artifacts, "all-excluded-spectra.csv")).Skip(1).All(line => line.EndsWith(",,")), "CSV must preserve undefined spectra as empty fields.");
            Assert(File.ReadAllLines(Path.Combine(artifacts, "all-excluded-details.csv")).Length == 1, "No fake blocks may be exported.");
            Save(form, Path.Combine(artifacts, "all-excluded.png"));
            CheckDecimatedGaps();
        }
        finally
        {
            form.Size = originalSize;
            Suppress(form, () =>
            {
                toggle.Checked = false;
                Field<ComboBox>(form, "_window").SelectedItem = WindowFunction.Hann;
                Field<ComboBox>(form, "_preprocess").SelectedItem = Preprocessing.RemoveMean;
                Field<CheckBox>(form, "_covarianceEllipse").Checked = false;
            });
            await form.LoadFileAsync(sample);
            await Ready(form);
        }
        Console.WriteLine("PASS clipped exclusion UI: default OFF, cached FFTs, counts, fixed block times, gap-aware hover/trajectories, decimation, all-excluded readouts/CSV, layout and reversed asynchronous completion.");
    }

    private static void CheckGapsAndHover(MainForm form, FrequencySelection selection)
    {
        var iq = Field<PlotView>(form, "_iq");
        var phase = Field<PlotView>(form, "_phase");
        Assert(Series(iq).CanConnect!(selection.Points[0], selection.Points[1]) == false && Series(iq).CanConnect!(selection.Points[1], selection.Points[2]), "Trajectories must break only at empty intervals.");
        var inspect = typeof(MainForm).GetMethod("HighlightLinkedPoint", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var neighborhood = typeof(MainForm).GetMethod("PlotNeighborhood", BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var point in selection.Points)
        {
            inspect.Invoke(form, [point, false]);
            Assert(ReferenceEquals(Field<PlotPoint?>(iq, "_highlight")!.Value.Tag, point), "Linked I/Q hover must use the original block, even with an empty first block.");
            inspect.Invoke(form, [point, true]);
            Assert(ReferenceEquals(Field<PlotPoint?>(phase, "_highlight")!.Value.Tag, point), "Linked phase hover must use the original block.");
            Assert(Field<PlotSeries>(phase, "_highlightSeries").CanConnect!(selection.Points[0], selection.Points[1]) == false, "Focused phase trajectories must also respect gaps.");
            var neighbors = (IReadOnlyList<PlotPoint>)neighborhood.Invoke(form, [point, false])!;
            Assert(neighbors.All(p => Math.Abs(((PhasePoint)p.Tag!).BlockIndex - point.BlockIndex) <= 5), "Hover ranges must count original block intervals, not retained points.");
        }
        iq.HighlightPoint(null); phase.HighlightPoint(null);
    }

    private static async Task CheckOrderingAsync(MainForm form)
    {
        var toggle = Field<CheckBox>(form, "_excludeClipped");
        var update = typeof(MainForm).GetMethod("UpdatePopulationAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Func<Task>>(form);
        var updateSelection = typeof(MainForm).GetMethod("UpdateSelectionAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.CreateDelegate<Func<Task>>(form);
        var oldSelection = SelectionOrderingTests.StartHeld(updateSelection);
        await oldSelection.Ready;
        SelectionOrderingTests.HeldUpdate Request(bool exclude)
        {
            Suppress(form, () => toggle.Checked = exclude);
            return SelectionOrderingTests.StartHeld(update);
        }
        var firstA = Request(true); await firstA.Ready;
        var middleB = Request(false); await middleB.Ready;
        var lastA = Request(true); await lastA.Ready;
        Field<NumericUpDown>(form, "_frequency").Value = (decimal)(3 / Field<SpectrumResult>(form, "_result").Data.Duration);
        Field<NumericUpDown>(form, "_block").Value = 3;
        var newest = Field<CancellationTokenSource?>(form, "_populationOperation");
        await middleB.FinishAsync();
        Assert(ReferenceEquals(newest, Field<CancellationTokenSource?>(form, "_populationOperation")), "An old finally must not clear the latest population operation.");
        await lastA.FinishAsync(); await Ready(form);
        var result = Field<SpectrumResult>(form, "_result");
        var selection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        var cache = Field<SelectionPlotData>(form, "_selectionPlotData");
        Assert(result.Settings.ExcludePossiblyClipped && selection.Bin == 3 && selection.TotalBlocks == 4, "The latest population must use the latest frequency and block size.");
        await firstA.FinishAsync();
        await oldSelection.FinishAsync();
        Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")) && ReferenceEquals(selection, Field<SelectionPlotData>(form, "_selectionPlotData").Selection) && ReferenceEquals(cache, Field<SelectionPlotData>(form, "_selectionPlotData")), "A late first A must not replace any published analysis or cache.");

        var pendingOff = Request(false); await pendingOff.Ready;
        Field<ComboBox>(form, "_window").SelectedItem = WindowFunction.Hamming;
        await Ready(form);
        var reanalyzed = Field<SpectrumResult>(form, "_result");
        await pendingOff.FinishAsync();
        Assert(ReferenceEquals(reanalyzed, Field<SpectrumResult>(form, "_result")) && reanalyzed.Settings.Window == WindowFunction.Hamming && !reanalyzed.Settings.ExcludePossiblyClipped, "A delayed aggregation must not overwrite a new FFT analysis.");
    }

    private static void CheckDecimatedGaps()
    {
        const int total = 10001;
        var points = Enumerable.Range(0, total).Where(i => i is not (>= 4000 and < 4020)).Select(i => new PhasePoint(i + 1, i + 1, new Complex(i % 17, i % 13), i % 180, true, null, null)
        { BlockIndex = i, TotalBlocks = total, Segment = i < 4000 ? 0 : 1 }).ToArray();
        var selected = new FrequencySelection(1, 1, 1, Complex.One, 1, 1e-12, points) { TotalBlocks = total };
        var cache = new SelectionPlotData(selected);
        Assert(cache.Covariance.Blocks == points.Length && cache.IqPoints.Count == 4000, "Covariance must use all nonempty blocks before decimation.");
        for (var i = 1; i < cache.IqPoints.Count; i++)
        {
            var a = (PhasePoint)cache.IqPoints[i - 1].Tag!; var b = (PhasePoint)cache.IqPoints[i].Tag!;
            if (a.Segment != b.Segment) Assert(!SelectionPlotData.CanConnect(a, b), "Decimation must not restore a connection across empty blocks.");
            Assert(cache.IqPoints[i].Order == b.BlockIndex / (double)(total - 1), "Colors must retain original block order, including missing intervals.");
        }
    }

    private static void WriteFixture(string path, bool[] flags)
    {
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(16); writer.Write(0.001); writer.Write(0.0); writer.Write(0.01); writer.Write(0.0); writer.Write(128.0);
        for (var n = 0; n < flags.Length; n++)
        {
            writer.Write(new DateTime(2026, 1, 1).AddSeconds(n * n).ToBinary());
            var values = Enumerable.Range(0, 16).Select(k => (byte)Math.Round(128 + 20 * Math.Cos(Math.Tau * 2 * k / 16 + n * 0.3))).ToArray();
            if (flags[n]) values[0] = n % 2 == 0 ? (byte)0 : (byte)255;
            if (flags[n] && n % 3 == 0) values[^1] = n % 2 == 0 ? (byte)255 : (byte)0;
            writer.Write(values);
        }
    }

    private static void Suppress(MainForm form, Action action)
    {
        var field = typeof(MainForm).GetField("_suppressEvents", BindingFlags.Instance | BindingFlags.NonPublic)!;
        field.SetValue(form, true);
        try { action(); } finally { field.SetValue(form, false); }
    }
    private static Task Ready(MainForm form) => Until(() => !Field<bool>(form, "_busy") && Field<CancellationTokenSource?>(form, "_populationOperation") is null && Field<Button>(form, "_export").Enabled);
    private static async Task Until(Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition()) { if (timeout.Elapsed > TimeSpan.FromSeconds(15)) throw new Exception("Timed out waiting for the active population and selection."); await Task.Delay(5); }
    }
    private static void Save(Form form, string path) { using var image = new Bitmap(form.Width, form.Height); form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size)); image.Save(path, ImageFormat.Png); }
    private static PlotSeries Series(PlotView plot) => Field<IReadOnlyList<PlotSeries>>(plot, "_series")[0];
    private static object Coefficients(SpectrumResult result) => Field<object>(result, "_coefficients");
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
