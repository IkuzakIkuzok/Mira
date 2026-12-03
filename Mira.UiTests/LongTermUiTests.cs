using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Mira.UiTests;

internal static partial class LongTermUiTests
{
    internal static readonly string[] chartSizesSourceArray = ["_spectrum", "_phase", "_iq"];
    private static readonly double[] FirstMissingTimeSamples = [0.5, 0.5];
    private static readonly double[] SecondMissingTimeSamples = [0.6, 0.6];
    private static readonly int[] NonmonotonicTimeOffsets = [0, 3, 1, 2];

    public static async Task RunAsync(MainForm main, string artifacts, string sample)
    {
        using (var empty = new MainForm()) Assert(!Field<Button>(empty, "_longTerm").Enabled, "Long-term analysis must be unavailable before loading data.");
        var launch = Field<Button>(main, "_longTerm");
        var chartSizes = chartSizesSourceArray.Select(name => Field<PlotView>(main, name).Bounds).ToArray();
        launch.PerformClick();
        var window = Field<LongTermAnalysisForm>(main, "_longTermWindow");
        window.ShowInTaskbar = false;
        await Ready(window);
        Assert(main.Enabled && !window.Modal && window.Owner == main, "The companion must be modeless and owned by its main form.");
        Assert(chartSizes.SequenceEqual(chartSizesSourceArray.Select(name => Field<PlotView>(main, name).Bounds)), "Opening long-term analysis must not change main-chart geometry.");
        launch.PerformClick();
        Assert(ReferenceEquals(window, Field<LongTermAnalysisForm>(main, "_longTermWindow")), "Repeated launch must reuse the existing window.");
        window.WindowState = FormWindowState.Minimized;
        launch.PerformClick();
        Assert(window.WindowState == FormWindowState.Normal, "Relaunch must restore a minimized companion.");
        var original = Cache(window);
        var means = original.Analysis.Data.GetMeanVoltages();
        var mode = Field<ComboBox>(window, "_mode");
        Assert(mode.SelectedIndex == 0, "Absolute voltage must be the default display.");
        Save(window, Path.Combine(artifacts, "long-term-sample-absolute.png"));
        mode.SelectedIndex = 1;
        CheckMode(window, relative: true);
        Save(window, Path.Combine(artifacts, "long-term-sample-relative.png"));
        mode.SelectedIndex = 0;
        CheckMode(window, relative: false);
        CheckNavigation(window);

        Field<NumericUpDown>(main, "_block").Value = 1;
        await MainReady(main);
        Field<NumericUpDown>(main, "_frequency").Value = 120;
        await MainReady(main);
        foreach (var preprocessing in new[] { Preprocessing.None, Preprocessing.LinearDetrend, Preprocessing.RemoveMean })
        {
            Field<ComboBox>(main, "_preprocess").SelectedItem = preprocessing;
            await MainReady(main);
        }
        foreach (var function in new[] { WindowFunction.Hamming, WindowFunction.Rectangular, WindowFunction.Hann })
        {
            Field<ComboBox>(main, "_window").SelectedItem = function;
            await MainReady(main);
        }
        Assert(ReferenceEquals(original, Cache(window)) && ReferenceEquals(means, original.Analysis.Data.GetMeanVoltages()), "FFT, frequency and block controls must leave raw means and companion geometry cached.");

        var fileA = Path.Combine(artifacts, "long-term-a.bin");
        var fileB = Path.Combine(artifacts, "long-term-b.bin");
        var allFile = Path.Combine(artifacts, "long-term-all-flagged.bin");
        var oneFile = Path.Combine(artifacts, "long-term-one-used.bin");
        WriteFixture(fileA, [true, false, false, true, true, false, false, false], 0.5);
        WriteFixture(fileB, [false, false, false, false], 0.8);
        WriteFixture(allFile, [true, true, true], 0.5);
        WriteFixture(oneFile, [true, false, true], 0.5);
        try
        {
            await main.LoadFileAsync(fileA); await MainReady(main); await Ready(window);
            Assert(Cache(window).Analysis.Data.Source == fileA && !ReferenceEquals(original, Cache(window)), "Committed files must replace companion data by source identity.");
            const string breakdown = "Flagged 3 (Lower only: 1 / Upper only: 1 / Both: 1)";
            Assert(Field<Label>(window, "_counts").Text.Contains(breakdown), "The companion must show mutually exclusive endpoint counts.");
            var plot = Field<PlotView>(window, "_plot");
            Assert(Field<double>(plot, "_yMin") > 0.49 && Field<double>(plot, "_yMax") < 0.51, "Absolute voltage must autorange around small changes near a nonzero baseline.");
            var first = Cache(window).Absolute[0];
            Hover(plot, first);
            Assert(Field<Label>(window, "_details").Text.Contains("Acquisition 1") && Field<Label>(window, "_details").Text.Contains("Possibly clipped: Yes"), "Hover must expose original acquisition and clipping metadata.");
            Assert(plot.DescribePoint is null, "Companion details must not create a point-covering tooltip.");
            Save(window, Path.Combine(artifacts, "long-term-flagged-absolute.png"));
            mode.SelectedIndex = 1;
            Save(window, Path.Combine(artifacts, "long-term-flagged-relative.png"));
            var originalWindowSize = window.Size;
            window.Size = window.MinimumSize;
            Save(window, Path.Combine(artifacts, "long-term-flagged-minimum.png"));
            window.Size = originalWindowSize;
            mode.SelectedIndex = 0;
            var raw = Cache(window).Analysis.Data.GetMeanVoltages();
            Field<CheckBox>(main, "_excludeClipped").Checked = true;
            await MainReady(main); await Ready(window);
            var filtered = Cache(window);
            Assert(Field<Label>(window, "_counts").Text.Contains(breakdown), "Exclusion must retain the original clipping breakdown.");
            Assert(filtered.Analysis.UsedCount == 5 && filtered.Analysis.Points[0].AcquisitionIndex == 1 && filtered.Analysis.Points[0].ElapsedSeconds == 1.5,
                "Exclusion must retain the original first-record time origin and acquisition numbers.");
            Assert(ReferenceEquals(raw, filtered.Analysis.Data.GetMeanVoltages()), "Clipping changes must reuse cached waveform means.");
            Assert(!Series(plot).CanConnect!(filtered.Absolute[1].Tag, filtered.Absolute[2].Tag), "The line must break across consecutive excluded acquisitions.");
            Near(filtered.Analysis.OverallMean!.Value, filtered.Analysis.Points.Average(p => p.MeanVoltage));
            mode.SelectedIndex = 1; CheckMode(window, relative: true);
            Save(window, Path.Combine(artifacts, "long-term-excluded.png"));
            window.Size = window.MinimumSize;
            Assert(mode.Parent!.ClientRectangle.Contains(mode.Bounds) && plot.Width > 500 && plot.Height > 100, "The display controls and chart must fit a narrow companion window.");
            Save(window, Path.Combine(artifacts, "long-term-minimum.png"));
            window.WindowState = FormWindowState.Maximized;
            Assert(window.WindowState == FormWindowState.Maximized, "The companion must support normal maximization.");
            window.WindowState = FormWindowState.Normal;

            var beforeCancel = Cache(window);
            var loading = main.LoadFileAsync(sample);
            var operation = Field<CancellationTokenSource?>(main, "_operation");
            Assert(operation is not null, "The load-cancellation test requires a pending operation.");
            operation!.Cancel();
            await loading; await MainReady(main);
            Assert(ReferenceEquals(beforeCancel, Cache(window)), "A canceled main-window load must retain the companion's accepted dataset.");
            using (var dismissError = new System.Windows.Forms.Timer { Interval = 20 })
            {
                var dismissed = false;
                dismissError.Tick += (_, _) =>
                {
                    nint dialog = 0;
                    while ((dialog = FindWindowEx(0, dialog, "#32770", "Mira — Analysis error")) != 0)
                    {
                        if (GetWindowThreadProcessId(dialog, out var process) == 0 || process != Environment.ProcessId) continue;
                        dismissed = PostMessage(dialog, 0x0010, 0, 0); // WM_CLOSE, only for this test process's error dialog.
                        return;
                    }
                };
                dismissError.Start();
                await main.LoadFileAsync(Path.Combine(artifacts, "missing-long-term-input.bin"));
                dismissError.Stop();
                Assert(dismissed && ReferenceEquals(beforeCancel, Cache(window)), "A failed load must report the existing error and preserve accepted companion data.");
            }

            await main.LoadFileAsync(fileB); await MainReady(main); await Ready(window);
            Assert(Cache(window).Analysis.Data.Source == fileB && Cache(window).Analysis.Data.FlaggedCount == 0, "A new file with zero flags must bind normally.");
            await main.LoadFileAsync(fileA); await MainReady(main); await Ready(window);
            Assert(Cache(window).Analysis.Data.Source == fileA && !ReferenceEquals(beforeCancel.Analysis.Data, Cache(window).Analysis.Data), "Reopening A after B must use the newly loaded dataset, not a path-keyed cache.");
            await main.LoadFileAsync(allFile); await MainReady(main); await Ready(window);
            Assert(Cache(window).Analysis.UsedCount == 0 && Cache(window).Absolute.Count == 0 && Cache(window).Analysis.OverallMean is null, "All-excluded data must have no fabricated trend or reference.");
            Save(window, Path.Combine(artifacts, "long-term-all-excluded.png"));
            await main.LoadFileAsync(oneFile); await MainReady(main); await Ready(window);
            Assert(Cache(window).Absolute.Count == 1 && Cache(window).Relative[0].Y == 0, "A single included acquisition must remain visible in either mode.");
            Save(window, Path.Combine(artifacts, "long-term-single-point.png"));

            var source = Cache(window).Analysis.Data;
            var cacheMeans = source.GetMeanVoltages();
            window.Close();
            Assert(window.IsDisposed && Field<LongTermAnalysisForm?>(main, "_longTermWindow") is null, "Closing the companion must release the main reference.");
            launch.PerformClick();
            window = Field<LongTermAnalysisForm>(main, "_longTermWindow");
            window.ShowInTaskbar = false;
            await Ready(window);
            Assert(ReferenceEquals(cacheMeans, source.GetMeanVoltages()) && Field<ComboBox>(window, "_mode").SelectedIndex == 0, "Reopening reuses source means and restores the default display mode.");
            await CheckOrderingAndMissingTimes(window, artifacts);
            CheckReduction();

            using var owner = new MainForm { ShowInTaskbar = false };
            owner.Show();
            await owner.LoadFileAsync(fileB); await MainReady(owner);
            Field<Button>(owner, "_longTerm").PerformClick();
            var owned = Field<LongTermAnalysisForm>(owner, "_longTermWindow");
            owner.Close();
            Assert(owned.IsDisposed && Field<WaveformSet?>(owned, "_source") is null && Field<LongTermPlotData?>(owned, "_plotData") is null, "Main-window shutdown must dispose the companion and release dataset references.");
        }
        finally
        {
            window.Close();
            Field<CheckBox>(main, "_excludeClipped").Checked = false;
            await MainReady(main);
            await main.LoadFileAsync(sample); await MainReady(main);
        }
        Console.WriteLine("PASS long-term UI: modeless single-instance lifecycle, immutable mean cache, absolute/relative modes, real-time coordinates, exclusion/gaps, detail hover, navigation, resize/maximize, file replacement/failure/cancellation, A-B-A publication and owner disposal.");
    }

    private static async Task CheckOrderingAndMissingTimes(LongTermAnalysisForm window, string artifacts)
    {
        var a = Synthetic(20000, "mean source A");
        var b = Synthetic(20000, "mean source B");
        var first = SelectionOrderingTests.StartHeld(() => window.BindAsync(a, false)); await first.Ready;
        var middle = SelectionOrderingTests.StartHeld(() => window.BindAsync(b, true)); await middle.Ready;
        var last = SelectionOrderingTests.StartHeld(() => window.BindAsync(a, false)); await last.Ready;
        var operation = Field<CancellationTokenSource?>(window, "_operation");
        await middle.FinishAsync();
        Assert(ReferenceEquals(operation, Field<CancellationTokenSource?>(window, "_operation")), "An older completion must not clear a newer companion operation.");
        await last.FinishAsync();
        var current = Cache(window);
        await first.FinishAsync();
        Assert(ReferenceEquals(current, Cache(window)) && ReferenceEquals(current.Analysis.Data, a), "A late first A must not replace the final A's geometry.");
        var start = new DateTime(2026, 1, 1);
        var noTimes = new WaveformSet("missing origin", [new(FirstMissingTimeSamples, null), new(SecondMissingTimeSamples, start)], 0.001, 0);
        await window.BindAsync(noTimes, false);
        Assert(Cache(window).Absolute.Count == 0 && Field<Label>(window, "_counts").Text.Contains("2 without comparable time"), "Missing recording times need an explicit empty state, not uniform spacing.");
        Save(window, Path.Combine(artifacts, "long-term-no-times.png"));
        var nonmonotonic = new WaveformSet("unordered times", NonmonotonicTimeOffsets.Select((seconds, i) => new Waveform(new[] { 0.5 + i * 0.001, 0.5 + i * 0.001 }, start.AddSeconds(seconds))), 0.001, 0);
        await window.BindAsync(nonmonotonic, false);
        Assert(Series(Field<PlotView>(window, "_plot")).Points.Select(p => p.X).SequenceEqual([0.0, 3, 1, 2]), "Plotting must retain actual nonmonotonic times in acquisition order.");
        Assert(Field<Label>(window, "_counts").Text.Contains("Times decrease"), "Nonmonotonic time order must be visible to the user.");
        Save(window, Path.Combine(artifacts, "long-term-nonmonotonic.png"));
        var pending = SelectionOrderingTests.StartHeld(() => window.BindAsync(b, false)); await pending.Ready;
        window.Close();
        await pending.FinishAsync();
        Assert(window.IsDisposed && Field<LongTermPlotData?>(window, "_plotData") is null, "Closing during preparation must reject its late result.");
    }

    private static void CheckReduction()
    {
        var source = Synthetic(100000, "large mean trend");
        var analysis = LongTermAnalysis.Create(source, true);
        var plotted = new LongTermPlotData(analysis);
        Assert(plotted.Absolute.Count <= 4000 && plotted.Absolute.Count == plotted.Relative.Count, "Both display modes must use bounded geometry.");
        Assert(plotted.Absolute.Max(p => p.Y) == analysis.Points.Max(p => p.MeanVoltage) && plotted.Absolute.Min(p => p.Y) == analysis.Points.Min(p => p.MeanVoltage), "Acquisition-order reduction must retain voltage extrema.");
        var previous = -1;
        for (var i = 0; i < plotted.Absolute.Count; i++)
        {
            var point = (MeanVoltagePoint)plotted.Absolute[i].Tag!;
            Assert(point.AcquisitionIndex > previous && plotted.Absolute[i].X == source.ElapsedSeconds[point.AcquisitionIndex], "Reduced points must keep original acquisition order and elapsed coordinates.");
            Assert(ReferenceEquals(plotted.Absolute[i].Tag, plotted.Relative[i].Tag), "Mode changes must reuse acquisition metadata.");
            if (i > 0)
            {
                var last = (MeanVoltagePoint)plotted.Absolute[i - 1].Tag!;
                if (last.Segment != point.Segment) Assert(!LongTermPlotData.CanConnect(last, point), "Reduction must not bridge excluded intervals.");
            }
            previous = point.AcquisitionIndex;
        }
    }

    internal static WaveformSet Synthetic(int count, string name) => new(name, Enumerable.Range(0, count).Select(i =>
        new Waveform(new[] { 0.5 + (i == 1234 ? 0.01 : Math.Sin(i * 0.037) * 0.0001), 0.5 + Math.Cos(i * 0.011) * 0.0001 }, new DateTime(2026, 1, 1).AddMilliseconds(i * 25L + i % 7))
        { ClippingFlags = i % 100 is >= 40 and < 45 ? (ClippingFlags)(1 + i % 3) : ClippingFlags.None }), 0.001, 0);

    private static void CheckMode(LongTermAnalysisForm window, bool relative)
    {
        var cache = Cache(window);
        var series = Series(Field<PlotView>(window, "_plot"));
        Assert(ReferenceEquals(series.Points, relative ? cache.Relative : cache.Absolute), "Display modes must reuse their prepared arrays.");
        foreach (var point in series.Points)
        {
            var original = (MeanVoltagePoint)point.Tag!;
            Near(point.Y, original.MeanVoltage - (relative ? cache.Analysis.OverallMean!.Value : 0));
        }
    }

    private static void CheckNavigation(LongTermAnalysisForm window)
    {
        var plot = Field<PlotView>(window, "_plot");
        var area = Area(plot);
        var initial = Field<double>(plot, "_xMax") - Field<double>(plot, "_xMin");
        var wheel = new MouseEventArgs(MouseButtons.None, 0, (int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2), 120);
        MouseWheelInput.Send(plot, wheel, Keys.None);
        Assert(Field<double>(plot, "_xMax") - Field<double>(plot, "_xMin") == initial, "Ordinary wheel input must not unexpectedly zoom the companion.");
        MouseWheelInput.Send(plot, wheel, Keys.Control);
        Assert(Field<double>(plot, "_xMax") - Field<double>(plot, "_xMin") < initial, "Ctrl+wheel must zoom.");
        var min = Field<double>(plot, "_xMin");
        Call(plot, "OnMouseDown", new MouseEventArgs(MouseButtons.Right, 1, wheel.X, wheel.Y, 0));
        Call(plot, "OnMouseMove", new MouseEventArgs(MouseButtons.Right, 0, wheel.X + 20, wheel.Y + 10, 0));
        Call(plot, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, wheel.X + 20, wheel.Y + 10, 0));
        Assert(Field<double>(plot, "_xMin") != min, "Right-drag must pan.");
        FindReset(window).PerformClick();
        Near(Field<double>(plot, "_xMax") - Field<double>(plot, "_xMin"), initial);
    }

    private static Button FindReset(Control control)
    {
        foreach (Control child in control.Controls)
        {
            if (child is Button button && button.Text == "Reset axes") return button;
            if (child.Controls.Count > 0) { try { return FindReset(child); } catch (InvalidOperationException) { } }
        }
        throw new InvalidOperationException("Reset button missing.");
    }
    private static void Hover(PlotView plot, PlotPoint point)
    {
        var screen = (PointF)typeof(PlotView).GetMethod("ToScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plot, [point, Area(plot)])!;
        Call(plot, "OnMouseMove", new MouseEventArgs(MouseButtons.None, 0, (int)Math.Round(screen.X), (int)Math.Round(screen.Y), 0));
    }
    private static void WriteFixture(string path, bool[] flags, double baseline)
    {
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(16); writer.Write(0.001); writer.Write(0.0); writer.Write(0.0001); writer.Write(baseline); writer.Write(128.0);
        for (var i = 0; i < flags.Length; i++)
        {
            writer.Write(new DateTime(2026, 1, 1).AddSeconds(i * i + i * 0.5).ToBinary());
            var bytes = Enumerable.Range(0, 16).Select(k => (byte)(128 + i + (k % 2 == 0 ? 2 : -2))).ToArray();
            if (flags[i]) bytes[0] = i % 2 == 0 ? (byte)0 : (byte)255;
            if (flags[i] && i % 3 == 1) bytes[^1] = i % 2 == 0 ? (byte)255 : (byte)0;
            writer.Write(bytes);
        }
    }
    private static Task Ready(LongTermAnalysisForm form) => Until(() => Field<CancellationTokenSource?>(form, "_operation") is null && Field<LongTermPlotData?>(form, "_plotData") is not null);
    private static Task MainReady(MainForm form) => Until(() => !Field<bool>(form, "_busy") && Field<CancellationTokenSource?>(form, "_populationOperation") is null && Field<Button>(form, "_export").Enabled);
    private static async Task Until(Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition()) { if (timeout.Elapsed > TimeSpan.FromSeconds(20)) throw new TimeoutException("Long-term UI state did not complete."); await Task.Delay(5); }
    }
    private static void Save(Form form, string path) { using var bitmap = new Bitmap(form.Width, form.Height); form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size)); bitmap.Save(path, ImageFormat.Png); }
    private static RectangleF Area(PlotView plot) => (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
    private static LongTermPlotData Cache(LongTermAnalysisForm form) => Field<LongTermPlotData>(form, "_plotData");
    private static PlotSeries Series(PlotView plot) => Field<IReadOnlyList<PlotSeries>>(plot, "_series")[0];
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);
    private static void Near(double actual, double expected) => Assert(double.IsFinite(actual) && Math.Abs(actual - expected) < 1e-9, $"Expected {expected:R}, got {actual:R}.");
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string className, string windowName);
    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);
}
