using Mira;
using Mira.Core.Analysis;
using System.Drawing.Imaging;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Independent integration scenarios on real forms with a pumped STA thread.</summary>
[Trait("Category", "UI")]
public sealed class MainFormTests
{
    [Fact]
    public Task InitialSelectionAndReadouts() => WithSampleAsync(form =>
    {
        var first = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        Assert(first.Points.Count == 1000, "Initial selection must contain every acquisition.");
        Assert(Math.Abs(first.Frequency - 60.0240096038415) < 1e-9, "Initial peak selection failed.");
        AssertFrequencyReadout(form, "f = 60.0240096 Hz (T = 16.66 ms)");
        SiUnitsTests.CheckForm(form);
        SelectionPlotDataTests.CheckForm(form);
        Field<NumericUpDown>(form, "_frequency").Value = 61;
        Assert(Math.Abs((double)Field<NumericUpDown>(form, "_frequency").Value - first.Frequency) < 1e-9,
            "Input within the same bin must snap back to the exact selected frequency.");
        Render(form, Path.Combine(TestEnvironment.CreateArtifacts(), "sample.png"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task PlotAreaZoom() => WithSampleAsync(form =>
    {
        PlotAreaZoomTests.Run(form);
        return Task.CompletedTask;
    });

    [Fact]
    public Task PlotWheelModifiers() => WithSampleAsync(form =>
    {
        PlotWheelTests.Run(form);
        return Task.CompletedTask;
    });

    [Fact]
    public Task FixedIqRange() => WithSampleAsync(FixedIqRangeTests.RunAsync);

    [Fact]
    public Task StaleSelectionCompletionsAreRejected() => WithSampleAsync(SelectionOrderingTests.RunAsync);

    [Fact]
    public Task CovarianceStatisticsAndEllipse() => WithSampleAsync(form =>
        CovarianceUiTests.RunAsync(form, TestEnvironment.CreateArtifacts()));

    [Fact]
    public Task LogarithmicBlockSelection() => WithSampleAsync(LogarithmicNumericUpDownTests.CheckFormAsync);

    [Fact]
    public Task LinkedTrajectoryHoverAndShortcut() => WithSampleAsync(form =>
    {
        Field<CheckBox>(form, "_covarianceEllipse").Checked = true;
        TrajectoryHoverTests.Run(form, TestEnvironment.CreateArtifacts());
        return Task.CompletedTask;
    });

    [Fact]
    public Task CsvExportsAndShortcuts() => WithSampleAsync(form =>
        CsvExportTests.RunAsync(form, TestEnvironment.CreateArtifacts()));

    [Fact]
    public Task FrequencyWheelSteps() => WithSampleAsync(CheckFrequencyWheelAsync);

    [Fact]
    public Task LogFrequencyNavigationAndDcReadout() => WithSampleAsync(form =>
        CheckLogFrequencyAsync(form, TestEnvironment.CreateArtifacts()));

    [Fact]
    public Task ElapsedTimeAxisAndMissingTimestamps() => WithSampleAsync(form =>
        CheckElapsedTimeAsync(form, TestEnvironment.CreateArtifacts()));

    [Fact]
    public Task ClippedExclusionAndOrdering() => WithSampleAsync(form =>
        ClippedExclusionUiTests.RunAsync(form, TestEnvironment.CreateArtifacts(), TestEnvironment.SamplePath));

    [Fact]
    public Task TimeDomainAnalysisAndLifecycle() => WithSampleAsync(form =>
        TimeDomainUiTests.RunAsync(form, TestEnvironment.CreateArtifacts()));

    [Fact]
    public Task LongTermAnalysisAndLifecycle() => WithSampleAsync(form =>
        LongTermUiTests.RunAsync(form, TestEnvironment.CreateArtifacts(), TestEnvironment.SamplePath));

    [Fact]
    public Task ReanalysisCachingAndPlotNavigation() => WithSampleAsync(async form =>
    {
        var artifacts = TestEnvironment.CreateArtifacts();
        Field<CheckBox>(form, "_logFrequency").Checked = false;
        Field<NumericUpDown>(form, "_block").Value = 100;
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Points.Count == 10);
        Field<CheckBox>(form, "_unwrap").Checked = true;
        Field<CheckBox>(form, "_trajectory").Checked = true;
        Field<CheckBox>(form, "_logAmplitude").Checked = true;
        var previous = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        Field<NumericUpDown>(form, "_frequency").Value = 120;
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection != previous && Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == 12);
        Assert(Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Points.Count == 10, "Frequency change lost block size.");
        SelectionPlotDataTests.CheckForm(form);
        Render(form, Path.Combine(artifacts, "blocked-log.png"));
        var oldResult = Field<SpectrumResult>(form, "_result");
        foreach (var window in new[] { WindowFunction.Hamming, WindowFunction.Rectangular })
        {
            var beforeWindowChange = Field<SpectrumResult>(form, "_result");
            var selector = Field<ComboBox>(form, "_window");
            Assert(selector.Items.Contains(window), $"The window selector must include {window}.");
            selector.SelectedItem = window;
            await Until(() => !Field<bool>(form, "_busy") && Field<SpectrumResult>(form, "_result") != beforeWindowChange && Field<Button>(form, "_export").Enabled);
            Assert(Field<SpectrumResult>(form, "_result").Settings.Window == window, "Window did not update.");
            Assert(Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == 12, "Reanalysis must retain selected frequency.");
            SelectionPlotDataTests.CheckForm(form);
            if (window == WindowFunction.Hamming) Render(form, Path.Combine(artifacts, "hamming-window.png"));
        }
        Console.WriteLine("PASS window selection: Hamming and rectangular trigger reanalysis and retain the selected frequency.");
        var control = Field<Control>(form, "_spectrum");
        var mouse = control.GetType().GetMethod("OnMouseDown", BindingFlags.NonPublic | BindingFlags.Instance)!;
        mouse.Invoke(control, [new MouseEventArgs(MouseButtons.Left, 1, control.Width / 2, control.Height / 2, 0)]);
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin != 12);
        Assert(Field<SpectrumResult>(form, "_result") != oldResult, "Reanalysis result missing.");
        var cached = Field<SpectrumResult>(form, "_result");
        Field<NumericUpDown>(form, "_block").Value = 17;
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Points.Count == 59);
        Assert(ReferenceEquals(cached, Field<SpectrumResult>(form, "_result")), "Block update must reuse FFT cache.");
        Field<CheckBox>(form, "_rmsVisible").Checked = false;
        Field<CheckBox>(form, "_meanVisible").Checked = false;
        Render(form, Path.Combine(artifacts, "hidden-curves.png"));
        Field<CheckBox>(form, "_rmsVisible").Checked = true;
        Field<CheckBox>(form, "_meanVisible").Checked = true;
        form.Size = form.MinimumSize;
        Render(form, Path.Combine(artifacts, "minimum-size.png"));
        var iq = Field<Mira.Controls.PlotView>(form, "_iq");
        EqualScaleTests.CheckPlot(iq);
        var area = (RectangleF)iq.GetType().GetProperty("PlotArea", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(iq)!;
        Assert(Math.Abs(area.Width - area.Height) < 0.01, "I/Q plotting area must be square.");
        var oldWidth = Field<double>(iq, "_xMax") - Field<double>(iq, "_xMin");
        MouseWheelInput.Send(iq, new MouseEventArgs(MouseButtons.None, 0, (int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2), 120), Keys.Control);
        var newWidth = Field<double>(iq, "_xMax") - Field<double>(iq, "_xMin");
        Assert(newWidth < oldWidth, "Ctrl+mouse wheel must zoom.");
        Assert(Math.Abs(newWidth - (Field<double>(iq, "_yMax") - Field<double>(iq, "_yMin"))) < 1e-12, "Zoom must preserve equal I/Q scaling.");
        EqualScaleTests.CheckPlot(iq);
        var oldOrigin = Field<double>(iq, "_xMin");
        iq.GetType().GetMethod("OnMouseDown", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(iq,
            [new MouseEventArgs(MouseButtons.Right, 1, (int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2), 0)]);
        iq.GetType().GetMethod("OnMouseMove", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(iq,
            [new MouseEventArgs(MouseButtons.Right, 0, (int)(area.Left + area.Width / 2 + 10), (int)(area.Top + area.Height / 2 + 10), 0)]);
        iq.GetType().GetMethod("OnMouseUp", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(iq, [new MouseEventArgs(MouseButtons.Right, 1, 0, 0, 0)]);
        Assert(Field<double>(iq, "_xMin") != oldOrigin, "Right drag must pan.");
        EqualScaleTests.CheckPlot(iq);
        Render(form, Path.Combine(artifacts, "equal-scale-panned.png"));
    });

    [Fact]
    public Task ZeroSignalAndSubHertzRanges() => UiThread.RunAsync(async () =>
    {
        using var form = new MainForm { ShowInTaskbar = false };
        form.Show();
        try
        {
            var artifacts = TestEnvironment.CreateArtifacts();
            var control = Field<Control>(form, "_spectrum");
            Field<NumericUpDown>(form, "_block").Value = 17;
            Field<CheckBox>(form, "_logAmplitude").Checked = true;
            Field<CheckBox>(form, "_logFrequency").Checked = false;
            var zeroFile = Path.Combine(artifacts, "zero.bin");
            using (var writer = new BinaryWriter(File.Create(zeroFile)))
            {
                writer.Write(4); writer.Write(0.001); writer.Write(0.0); writer.Write(0.01); writer.Write(0.0); writer.Write(128.0);
                for (var i = 0; i < 3; i++) { writer.Write(new DateTime(2026, 1, 1).ToBinary()); writer.Write([128, 128, 128, 128]); }
            }
            await form.LoadFileAsync(zeroFile);
            await Until(() => Field<SelectionPlotData?>(form, "_selectionPlotData")?.Selection is { Points.Count: 1 });
            Assert(Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Residual is null, "Zero signal residual must be undefined.");
            Assert(Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Points.All(p => p.PhaseDegrees is null), "Zero signal phase must be undefined.");
            AssertFrequencyReadout(form, "f = 250 Hz (T = 4 ms)");
            Assert(Field<double>(control, "_xMax") >= 500, "Zero log spectrum must retain the frequency axis.");
            Render(form, Path.Combine(artifacts, "zero-log.png"));
            Field<CheckBox>(form, "_logFrequency").Checked = true;
            Assert(Math.Pow(10, Field<double>(control, "_xMin")) <= 250 && Math.Pow(10, Field<double>(control, "_xMax")) >= 500,
                "Zero-amplitude log/log plots must retain positive frequency bounds.");
            Render(form, Path.Combine(artifacts, "zero-log-both.png"));
            var slowFile = Path.Combine(artifacts, "sub-hertz.bin");
            using (var writer = new BinaryWriter(File.Create(slowFile)))
            {
                writer.Write(2); writer.Write(10.0); writer.Write(0.0); writer.Write(0.01); writer.Write(0.0); writer.Write(128.0);
                writer.Write(new DateTime(2026, 1, 1).ToBinary()); writer.Write([127, 129]);
            }
            await form.LoadFileAsync(slowFile);
            await Until(() => Field<SelectionPlotData?>(form, "_selectionPlotData")?.Selection is { Frequency: 0.05 });
            AssertFrequencyReadout(form, "f = 50 mHz (T = 20 s)");
            Assert(Field<double>(control, "_xMax") < 0, "Sub-hertz log bounds must not be clamped to zero in exponent space.");
            Assert(Math.Pow(10, Field<double>(control, "_xMin")) < 0.05 && Math.Pow(10, Field<double>(control, "_xMax")) > 0.05,
                "A single positive bin must have a valid logarithmic range.");
            Render(form, Path.Combine(artifacts, "sub-hertz-log.png"));
        }
        finally { form.Close(); }
    });

    /// <summary>Creates a fresh form and source for each independently runnable integration test.</summary>
    private static Task WithSampleAsync(Func<MainForm, Task> test) => UiThread.RunAsync(async () =>
    {
        using var form = new MainForm { ShowInTaskbar = false };
        form.Show();
        try
        {
            await form.LoadFileAsync(TestEnvironment.SamplePath);
            await Until(() => Field<SelectionPlotData?>(form, "_selectionPlotData")?.Selection is not null && Field<Button>(form, "_export").Enabled);
            await test(form);
        }
        finally { form.Close(); }
    });

    private static T Field<T>(object target, string name) => (T)(target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!);
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("UI result was not updated.");
            await Task.Delay(25);
        }
    }

    private static async Task CheckLogFrequencyAsync(MainForm form, string artifacts)
    {
        var spectrum = Field<Control>(form, "_spectrum");
        var result = Field<SpectrumResult>(form, "_result");
        var selection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        var logFrequency = Field<CheckBox>(form, "_logFrequency");
        var logAmplitude = Field<CheckBox>(form, "_logAmplitude");
        var frequency = Field<NumericUpDown>(form, "_frequency");
        logAmplitude.Checked = false;
        logFrequency.Checked = true;
        Assert(Field<bool>(spectrum, "_logX") && !Field<bool>(spectrum, "_logY"), "Log frequency must be independent of log amplitude.");
        Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")) && ReferenceEquals(selection, Field<SelectionPlotData>(form, "_selectionPlotData").Selection),
            "Changing axis scales must preserve cached FFTs and the selected coefficients.");
        var area = (RectangleF)spectrum.GetType().GetProperty("PlotArea", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(spectrum)!;
        var homeMin = Field<double>(spectrum, "_xMin");
        var homeMax = Field<double>(spectrum, "_xMax");
        Assert(Math.Pow(10, homeMin) > 0 && Math.Pow(10, homeMin) <= result.Frequencies[1], "Log frequency must start near the first positive FFT bin.");
        var x = (int)Math.Round(area.Left + (Math.Log10(1000) - homeMin) / (homeMax - homeMin) * area.Width);
        var y = (int)(area.Top + area.Height / 2);
        var clickedFrequency = Math.Pow(10, homeMin + (x - area.Left) / area.Width * (homeMax - homeMin));
        var expectedBin = result.NearestBin(clickedFrequency);
        spectrum.GetType().GetMethod("OnMouseDown", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(spectrum,
            [new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)]);
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == expectedBin);
        Assert(Math.Abs(Field<double?>(spectrum, "<CursorX>k__BackingField")!.Value - result.Frequencies[expectedBin]) < 1e-9,
            "The cursor must retain the snapped physical frequency.");
        Render(form, Path.Combine(artifacts, "log-frequency.png"));
        MouseWheelInput.Send(spectrum, new MouseEventArgs(MouseButtons.None, 0, x, y, 120), Keys.Control);
        var zoomMin = Field<double>(spectrum, "_xMin");
        var zoomMax = Field<double>(spectrum, "_xMax");
        Assert(Math.Abs((zoomMax - zoomMin) / (homeMax - homeMin) - 0.8) < 1e-7, "Log zoom must scale the exponent range.");
        var afterZoom = Math.Pow(10, zoomMin + (x - area.Left) / area.Width * (zoomMax - zoomMin));
        Assert(Math.Abs(afterZoom / clickedFrequency - 1) < 1e-7, "Log zoom must anchor the frequency under the pointer.");
        spectrum.GetType().GetMethod("OnMouseDown", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(spectrum,
            [new MouseEventArgs(MouseButtons.Right, 1, x, y, 0)]);
        spectrum.GetType().GetMethod("OnMouseMove", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(spectrum,
            [new MouseEventArgs(MouseButtons.Right, 0, x + 30, y, 0)]);
        spectrum.GetType().GetMethod("OnMouseUp", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(spectrum,
            [new MouseEventArgs(MouseButtons.Right, 1, x + 30, y, 0)]);
        var panMin = Field<double>(spectrum, "_xMin");
        var panMax = Field<double>(spectrum, "_xMax");
        Assert(panMin < zoomMin && Math.Abs((panMax - panMin) - (zoomMax - zoomMin)) < 1e-10,
            "Log panning must preserve the frequency ratio across the viewport.");
        var pannedBin = result.NearestBin(Math.Pow(10, panMin + (x - area.Left) / area.Width * (panMax - panMin)));
        spectrum.GetType().GetMethod("OnMouseDown", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(spectrum,
            [new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)]);
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == pannedBin);
        spectrum.GetType().GetMethod("ResetView")!.Invoke(spectrum, null);
        Assert(Field<double>(spectrum, "_xMin") == homeMin && Field<double>(spectrum, "_xMax") == homeMax, "Reset must restore the log frequency range.");
        frequency.Value = 0;
        AssertFrequencyReadout(form, "f = 0 Hz (DC; T = N/A)");
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == 0);
        AssertFrequencyReadout(form, "f = 0 Hz (DC; T = N/A)");
        Render(form, Path.Combine(artifacts, "log-frequency-dc.png"));
        logAmplitude.Checked = true;
        Assert(Field<bool>(spectrum, "_logX") && Field<bool>(spectrum, "_logY"), "Both logarithmic axes must work together.");
        frequency.Value = 60;
        AssertFrequencyReadout(form, "f = 60.0240096 Hz (T = 16.66 ms)");
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == selection.Bin);
        AssertFrequencyReadout(form, "f = 60.0240096 Hz (T = 16.66 ms)");
        Render(form, Path.Combine(artifacts, "log-both.png"));
        var normalSize = form.Size;
        form.Size = form.MinimumSize;
        Render(form, Path.Combine(artifacts, "log-both-minimum-size.png"));
        form.Size = normalSize;
        logFrequency.Checked = false;
        Assert(!Field<bool>(spectrum, "_logX") && Field<bool>(spectrum, "_logY"), "Disabling log frequency must preserve log amplitude.");
        Assert(Field<double>(spectrum, "_xMin") == 0, "Linear frequency must restore the DC bin.");
        logAmplitude.Checked = false;
        frequency.Value = 0;
        AssertFrequencyReadout(form, "f = 0 Hz (DC; T = N/A)");
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == 0);
        AssertFrequencyReadout(form, "f = 0 Hz (DC; T = N/A)");
        Render(form, Path.Combine(artifacts, "linear-frequency-dc.png"));
        frequency.Value = 60;
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == selection.Bin);
        AssertFrequencyReadout(form, "f = 60.0240096 Hz (T = 16.66 ms)");
        Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")), "Log-axis navigation must reuse the FFT cache.");
        Console.WriteLine("PASS periods: pending and completed DC selection on linear/log axes, return to positive frequencies, zero-amplitude signals and sub-hertz periods.");
    }

    private static async Task CheckFrequencyWheelAsync(MainForm form)
    {
        var frequency = Field<NumericUpDown>(form, "_frequency");
        var result = Field<SpectrumResult>(form, "_result");
        var originalBin = Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin;
        var originalValue = frequency.Value;
        var spectrum = Field<Mira.Controls.PlotView>(form, "_spectrum");
        var area = (RectangleF)spectrum.GetType().GetProperty("PlotArea", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(spectrum)!;
        Control target = frequency;

        void Scroll(int delta, int expectedBin)
        {
            var location = target == frequency ? new Point(frequency.Width / 2, frequency.Height / 2)
                : new Point((int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2));
            var e = new HandledMouseEventArgs(MouseButtons.None, 0, location.X, location.Y, delta);
            MouseWheelInput.Send(target, e, Keys.None);
            Assert(e.Handled, "Frequency wheel input must be consumed without a second default increment.");
            Assert(Field<int>(form, "_bin") == expectedBin, $"Wheel delta {delta} must select bin {expectedBin}, got {Field<int>(form, "_bin")}.");
        }

        foreach (var control in new Control[] { frequency, spectrum })
        {
            target = control;
            frequency.UpButton();
            var buttonValue = frequency.Value;
            Assert(Field<int>(form, "_bin") == originalBin + 1, "The increment button must select the next frequency bin.");
            frequency.DownButton();
            Scroll(120, originalBin + 1);
            Assert(frequency.Value == buttonValue, "One wheel notch must match one increment button press.");
            Scroll(-120, originalBin);
            Assert(frequency.Value == originalValue, "One reverse notch must match one decrement button press.");
            Scroll(240, originalBin + 2);
            Scroll(-240, originalBin);
            Scroll(60, originalBin);
            Scroll(60, originalBin + 1);
            Scroll(-60, originalBin + 1);
            Scroll(-60, originalBin);
            Scroll(60, originalBin);
            Scroll(-60, originalBin);

            frequency.Value = frequency.Minimum;
            Scroll(-120, 0);
            Scroll(120, 1);
            frequency.Value = frequency.Maximum;
            Scroll(120, result.Frequencies.Count - 1);
            Scroll(-120, result.Frequencies.Count - 2);
            frequency.Value = originalValue;
        }

        // Partial input shares the same accumulator when moving between the editor and spectrum.
        target = frequency;
        Scroll(60, originalBin);
        target = spectrum;
        Scroll(60, originalBin + 1);
        Scroll(-120, originalBin);
        frequency.Enabled = false;
        try { Scroll(120, originalBin); }
        finally { frequency.Enabled = true; }

        var logX = Field<CheckBox>(form, "_logFrequency");
        var originalLogX = logX.Checked;
        logX.Checked = !originalLogX;
        Scroll(120, originalBin + 1);
        Scroll(-120, originalBin);
        logX.Checked = originalLogX;
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == originalBin && Field<Button>(form, "_export").Enabled);
        Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")), "Frequency wheel navigation must reuse the FFT cache.");
        Console.WriteLine("PASS frequency input: editor/spectrum/button agreement, both directions, multiple and shared partial notches, disabled input, linear/log axes, DC/upper bounds and linked selection.");
    }

    private static void AssertFrequencyReadout(MainForm form, string expected)
    {
        var summary = Field<Label>(form, "_summary").Text;
        Assert(summary.StartsWith(expected, StringComparison.Ordinal), $"Expected '{expected}' at the start of the summary, got '{summary}'.");
    }

    private static T Property<T>(object target, string name) => (T)target.GetType()
        .GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;

    private static (double X, PhasePoint Point)[] PhasePoints(MainForm form)
    {
        var phase = Field<Control>(form, "_phase");
        var series = Field<System.Collections.IEnumerable>(phase, "_series").Cast<object>().Single();
        return [.. Property<System.Collections.IEnumerable>(series, "Points").Cast<object>().Select(p => (Property<double>(p, "X"), Property<PhasePoint>(p, "Tag")))];
    }

    private static async Task CheckElapsedTimeAsync(MainForm form, string artifacts)
    {
        var axis = Field<ComboBox>(form, "_phaseAxis");
        var phase = Field<Control>(form, "_phase");
        var iq = Field<Control>(form, "_iq");
        var iqSeries = Field<object>(iq, "_series");
        var result = Field<SpectrumResult>(form, "_result");
        var selection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        Assert(axis.SelectedItem?.ToString() == "Acquisition index", "The existing acquisition-index axis must remain the default.");
        Assert(PhasePoints(form)[0].X == 1 && PhasePoints(form)[^1].X == 1000, "Acquisition indices must be preserved.");
        axis.SelectedItem = "Elapsed time";
        Assert(Property<string>(phase, "XLabel") == "Elapsed time" && Property<string>(phase, "XUnit") == "s", "Elapsed time must retain seconds as its base axis unit.");
        var points = PhasePoints(form);
        var origin = result.Data.Waveforms[0].RecordedAt!.Value;
        Assert(points[0].X == 0, "The first acquisition must be at zero elapsed seconds.");
        foreach (var (x, point) in points)
            Assert(Math.Abs(x - (point.FirstRecordedAt!.Value - origin).TotalSeconds) < 1e-9, "Elapsed coordinates must follow recording times.");
        Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")) && ReferenceEquals(selection, Field<SelectionPlotData>(form, "_selectionPlotData").Selection),
            "Changing the phase axis must reuse FFTs and the frequency selection.");
        Assert(ReferenceEquals(iqSeries, Field<object>(iq, "_series")), "Changing the phase axis must leave I/Q plotting intact.");
        Assert(Property<Func<object, string>>(phase, "DescribePoint")(selection.Points[0]).Contains("Elapsed = 0 s"), "Point details must include elapsed time.");
        Render(form, Path.Combine(artifacts, "phase-elapsed.png"));
        Field<NumericUpDown>(form, "_block").Value = 100;
        await Until(() => Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Points.Count == 10);
        points = PhasePoints(form);
        foreach (var (x, point) in points)
        {
            var expected = result.Data.Waveforms.Skip(point.FirstAcquisition - 1).Take(point.LastAcquisition - point.FirstAcquisition + 1)
                .Average(w => (w.RecordedAt!.Value - origin).TotalSeconds);
            Assert(Math.Abs(x - expected) < 1e-9, "Each block must use the mean elapsed time of all its acquisitions.");
        }
        Render(form, Path.Combine(artifacts, "phase-elapsed-blocks.png"));
        var size = form.Size;
        form.Size = form.MinimumSize;
        Assert(axis.Right <= axis.Parent!.ClientSize.Width, "The phase-axis selector must fit at the minimum window size.");
        Render(form, Path.Combine(artifacts, "phase-elapsed-minimum-size.png"));
        form.Size = size;
        axis.SelectedIndex = 0;
        Assert(PhasePoints(form)[0].X == 50.5 && Property<string>(phase, "XLabel") == "Acquisition index", "Switching back must restore acquisition-center coordinates.");
        var blocked = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        var plotDataField = typeof(MainForm).GetField("_selectionPlotData", BindingFlags.NonPublic | BindingFlags.Instance)!;
        void SetSelection(FrequencySelection selection) => plotDataField.SetValue(form, new SelectionPlotData(selection));
        var irregular = blocked with { Points = [.. blocked.Points.Select((p, i) => p with { ElapsedSeconds = i == 0 ? null : i == 1 ? -5 : p.ElapsedSeconds })] };
        SetSelection(irregular);
        axis.SelectedIndex = 1;
        Assert(PhasePoints(form).Length == blocked.Points.Count - 1, "Unavailable timestamps must be omitted only from the elapsed-time plot.");
        Assert(Field<double>(phase, "_xMin") <= -5, "Nonmonotonic times must retain negative elapsed values.");
        SetSelection(blocked with { Points = [.. blocked.Points.Select(p => p with { ElapsedSeconds = null })] });
        typeof(MainForm).GetMethod("RenderPhase", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(form, null);
        Assert(PhasePoints(form).Length == 0 && Property<string>(phase, "EmptyText").Contains("No comparable recording times"), "Missing timing must have an explicit empty state.");
        Render(form, Path.Combine(artifacts, "phase-elapsed-unavailable.png"));
        axis.SelectedIndex = 0;
        Assert(PhasePoints(form).Length == blocked.Points.Count, "Acquisition-index plotting must remain usable without timestamps.");
        SetSelection(blocked);
        axis.SelectedIndex = 1;
        Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")), "Block and axis changes must reuse the FFT cache.");
        Console.WriteLine("PASS phase axes: acquisition index, elapsed recording time, block time averages, cache reuse, tooltip, minimum size, negative and unavailable times.");
    }

    private static void Render(Form form, string path)
    {
        form.PerformLayout();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
        bitmap.Save(path, ImageFormat.Png);
    }
}

