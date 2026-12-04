using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using System.Buffers;
using System.Reflection;

namespace Mira.UiTests;

[Trait("Category", "UI")]
public sealed class TimeDomainBlockTests
{
    private static readonly string[] BoundFields = ["_xMin", "_xMax", "_yMin", "_yMax"];
    private static readonly double[] ReplacementTimes = [5.0, 5.2, 5.4, 5.6];

    [Fact]
    public Task ClearRemovesOverlaysAndDiscardsText() => UiThread.RunAsync(async () =>
    {
        using var window = new TimeDomainAnalysisForm();
        window.Show();
        var text = Field<TextBox>(window, "_blocks");
        var error = Field<Label>(window, "_blocksError");
        var clear = Descendants(window).OfType<Button>().Single(b => b.AccessibleName == "Clear blocks");
        Assert.True(clear.Enabled);
        Commit(window, "3-x");
        Assert.NotEmpty(error.Text);
        text.Focus();
        clear.Focus();
        clear.PerformClick();
        Assert.Empty(text.Text);
        Assert.Empty(error.Text);
        var data = new WaveformSet("clear", [new(new double[] { -99, 99 }, null),
            new(new double[] { 99, -99 }, null), new(new double[] { -1, 1 }, null)], 0.1, 0);
        await window.BindAsync(data, false, 1);
        var mean = Assert.Single(Series(window)).Points;
        Commit(window, "1, 3"); await Ready(window);
        Assert.Equal(2, Series(window).Count(s => !s.InLegend));
        Assert.Contains(Series(window), s => s.OrderColors);
        clear.PerformClick(); await Ready(window);
        AssertCleared();
        var previous = Series(window);
        clear.PerformClick();
        Assert.StartsWith("Total ", Field<Label>(window, "_counts").Text);
        await Task.Yield();
        Assert.Same(previous, Series(window));
        Commit(window, "2"); await Ready(window);
        Commit(window, "3-x");
        Assert.NotEmpty(error.Text);
        clear.PerformClick(); await Ready(window);
        AssertCleared();
        // Moving focus to Clear must discard even valid, uncommitted text.
        text.Focus();
        text.Text = "1";
        previous = Series(window);
        clear.Focus();
        clear.PerformClick();
        Assert.StartsWith("Total ", Field<Label>(window, "_counts").Text);
        await Task.Yield();
        Assert.Same(previous, Series(window));
        AssertCleared();
        Field<CheckBox>(window, "_showMean").Checked = false;
        Commit(window, "2"); await Ready(window);
        clear.PerformClick(); await Ready(window);
        Assert.False(Field<CheckBox>(window, "_showMean").Checked);
        Assert.Empty(Series(window));

        void AssertCleared()
        {
            Assert.Empty(text.Text);
            Assert.Empty(error.Text);
            Assert.Contains("Shown: none", Field<Label>(window, "_counts").Text);
            var remaining = Assert.Single(Series(window));
            Assert.Equal("Mean of used acquisitions", remaining.Name);
            Assert.Same(mean, remaining.Points);
            Assert.True(Field<CheckBox>(window, "_showMean").Checked);
        }
    });

    [Fact]
    public Task ClearRescalesOnlyUnadjustedView() => UiThread.RunAsync(async () =>
    {
        using var window = new TimeDomainAnalysisForm();
        window.Show();
        await window.BindAsync(new WaveformSet("clear bounds", [new(new double[] { -99, 99 }, null),
            new(new double[] { 97, -97 }, null)], 0.1, 0), false, 1);
        var plot = Field<PlotView>(window, "_plot");
        var clear = Descendants(window).OfType<Button>().Single(b => b.Text == "Clear");
        var home = Bounds(plot);
        Commit(window, "1"); await Ready(window);
        Assert.NotEqual(home, Bounds(plot));
        clear.PerformClick(); await Ready(window);
        Assert.Equal(home, Bounds(plot));
        Commit(window, "1"); await Ready(window);
        var area = Area(plot);
        MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0,
            (int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2), 120), Keys.Control);
        var zoomed = Bounds(plot);
        Assert.True(plot.IsViewAdjusted);
        clear.PerformClick(); await Ready(window);
        Assert.Equal(zoomed, Bounds(plot));
    });

    [Fact]
    public Task ClearRemovesBlocksSelectedByMainPlotAndTyping() => UiThread.RunAsync(async () =>
    {
        using var main = new MainForm { ShowInTaskbar = false };
        main.Show();
        await main.LoadFileAsync(TestEnvironment.SamplePath);
        await MainReady(main);
        Field<Button>(main, "_timeDomain").PerformClick();
        var window = Field<TimeDomainAnalysisForm>(main, "_timeDomainWindow");
        await Ready(window);
        Commit(window, "1"); await Ready(window);
        var phase = Field<PlotView>(main, "_phase");
        var point = Field<SelectionPlotData>(main, "_selectionPlotData").PhasePoints(false)
            .First(p => ((PhasePoint)p.Tag!).BlockIndex == 1);
        Click(phase, point, Keys.Control); await Ready(window);
        Assert.Equal("1, 2", Field<TextBox>(window, "_blocks").Text);
        Assert.Equal(2, Series(window).Count(s => !s.InLegend));
        Descendants(window).OfType<Button>().Single(b => b.Text == "Clear").PerformClick();
        await Ready(window);
        Assert.Equal("Mean of used acquisitions", Assert.Single(Series(window)).Name);
        Assert.Empty(Field<TextBox>(window, "_blocks").Text);
        Assert.Contains("Shown: none", Field<Label>(window, "_counts").Text);
    });

    [Fact]
    public Task ClearLayoutSeparatesResetAtDefaultAndMinimumSize() => UiThread.RunAsync(() =>
    {
        using var window = new TimeDomainAnalysisForm();
        window.Show();
        Assert.Equal(new Size(760, 460), window.MinimumSize);
        foreach (var size in new[] { window.Size, window.MinimumSize })
        {
            window.Size = size;
            window.PerformLayout();
            var text = Field<TextBox>(window, "_blocks");
            var clear = Descendants(window).OfType<Button>().Single(b => b.Text == "Clear");
            var reset = Descendants(window).OfType<Button>().Single(b => b.Text == "Reset axes");
            Assert.True(clear.AutoSize);
            Assert.Equal("Remove all block overlays", Field<ToolTip>(window, "_toolTip").GetToolTip(clear));
            Assert.True(clear.Left >= text.Right);
            Assert.Equal(clear.Top, reset.Top);
            Assert.True(reset.Left - clear.Right >= 24);
            Assert.True(reset.Left - clear.Right > clear.Left - text.Right);
            foreach (var parent in new[] { text.Parent!, Field<PlotView>(window, "_plot").Parent! })
            {
                var children = parent.Controls.Cast<Control>().ToArray();
                foreach (var child in children)
                {
                    Assert.True(parent.ClientRectangle.Contains(child.Bounds), child.Text);
                    foreach (var other in children.Where(c => c != child))
                        Assert.False(child.Bounds.IntersectsWith(other.Bounds), $"{child.Text} overlaps {other.Text}");
                }
            }
            var notes = Descendants(window).OfType<Label>().Single(l => l.Text.Contains("Ctrl+click"));
            Assert.True(TextRenderer.MeasureText(notes.Text, notes.Font, new Size(notes.Width, int.MaxValue), TextFormatFlags.WordBreak).Height <= notes.Height);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ViewAdjustmentTracksOnlyNavigation() => UiThread.RunAsync(() =>
    {
        using var host = new Form { ClientSize = new Size(800, 600) };
        using var plot = new PlotView();
        host.Controls.Add(plot); host.Show();
        Assert.False(plot.IsViewAdjusted);
        PlotSeries[] data = [new("Waveform", Color.Red, [new(1, 1), new(2, 2)])];
        plot.SetData(data);
        Assert.False(plot.IsViewAdjusted);
        var area = Area(plot);
        var x = (int)(area.Left + area.Width / 2);
        var y = (int)(area.Top + area.Height / 2);
        var wheel = new MouseEventArgs(MouseButtons.None, 0, x, y, 120);
        MouseWheelInput.Send(plot, wheel, Keys.None);
        Assert.False(plot.IsViewAdjusted);
        var press = new MouseEventArgs(MouseButtons.Right, 1, x, y, 0);
        MouseWheelInput.Press(plot, press, Keys.None);
        Call(plot, "OnMouseUp", press);
        Assert.False(plot.IsViewAdjusted);
        MouseWheelInput.Send(plot, wheel, Keys.Control);
        Assert.True(plot.IsViewAdjusted);
        plot.ResetView();
        Assert.False(plot.IsViewAdjusted);
        MouseWheelInput.Press(plot, press, Keys.None);
        Call(plot, "OnMouseMove", new MouseEventArgs(MouseButtons.Right, 0, x + 20, y + 10, 0));
        Call(plot, "OnMouseUp", press);
        Assert.True(plot.IsViewAdjusted);
        Call(plot, "OnMouseDoubleClick", new MouseEventArgs(MouseButtons.Left, 2, x, y, 0));
        Assert.False(plot.IsViewAdjusted);
        MouseWheelInput.Send(plot, wheel, Keys.Control);
        plot.SetData(data, resetView: false);
        Assert.True(plot.IsViewAdjusted);
        plot.SetData(data, resetView: true);
        Assert.False(plot.IsViewAdjusted);
        MouseWheelInput.Send(plot, wheel, Keys.Control);
        plot.SetData(data, logarithmic: true, resetView: false);
        Assert.False(plot.IsViewAdjusted);
        // A valid home range can still be too small for an accepted zoom.
        plot.SetData([new("Tiny", Color.Red, [new(1e-20, 1e-20), new(2e-20, 2e-20)])]);
        MouseWheelInput.Send(plot, wheel, Keys.Control);
        Assert.False(plot.IsViewAdjusted);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SelectionRescalesUntilNavigationAndResumesAfterReset() => UiThread.RunAsync(async () =>
    {
        using var main = new MainForm { ShowInTaskbar = false };
        main.Show();
        await main.LoadFileAsync(TestEnvironment.SamplePath);
        await MainReady(main);
        Field<NumericUpDown>(main, "_block").Value = 1;
        await MainReady(main);
        Field<Button>(main, "_timeDomain").PerformClick();
        var window = Field<TimeDomainAnalysisForm>(main, "_timeDomainWindow");
        await Ready(window);
        var plot = Field<PlotView>(window, "_plot");
        var mean = Field<CheckBox>(window, "_showMean");
        var initial = Bounds(plot);
        var data = Field<SpectrumResult>(main, "_result").Data;
        var block = Enumerable.Range(1, data.Count).First(n =>
        {
            var waveform = MeanWaveform.Create(data, Preprocessing.RemoveMean, false, n - 1, 1);
            return waveform.Voltages.Min() < initial[2] || waveform.Voltages.Max() > initial[3];
        });
        void AssertHome()
        {
            var before = Bounds(plot);
            plot.ResetView();
            Assert.Equal(before, Bounds(plot));
        }
        var phase = Field<PlotView>(main, "_phase");
        var point = Field<SelectionPlotData>(main, "_selectionPlotData").PhasePoints(false)
            .Single(p => ((PhasePoint)p.Tag!).BlockIndex == block - 1);
        Click(phase, point, Keys.Control); await Ready(window);
        var overlay = Assert.Single(Series(window), s => !s.InLegend);
        Assert.True(Bounds(plot)[2] <= overlay.Points.Min(p => p.Y));
        Assert.True(Bounds(plot)[3] >= overlay.Points.Max(p => p.Y));
        Assert.NotEqual(initial, Bounds(plot));
        AssertHome();
        Click(phase, point, Keys.Control); await Ready(window);
        Assert.Equal(initial, Bounds(plot));
        AssertHome();
        var area = Area(plot);
        MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0,
            (int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2), 120), Keys.Control);
        var zoomed = Bounds(plot);
        Click(phase, point, Keys.Control); await Ready(window);
        Assert.Equal(zoomed, Bounds(plot));
        Click(phase, point, Keys.Control); await Ready(window);
        Assert.Equal(zoomed, Bounds(plot));
        mean.Checked = false;
        Assert.Equal(zoomed, Bounds(plot));
        mean.Checked = true;
        Assert.Equal(zoomed, Bounds(plot));
        Descendants(window).OfType<Button>().Single(b => b.Text == "Reset axes").PerformClick();
        Assert.False(plot.IsViewAdjusted);
        Click(phase, point, Keys.Control); await Ready(window);
        AssertHome();
        mean.Checked = false;
        AssertHome();
        mean.Checked = true;
        AssertHome();
    });

    [Fact]
    public Task MeanToggleAdoptsDifferentHomeBounds() => UiThread.RunAsync(async () =>
    {
        using var window = new TimeDomainAnalysisForm();
        window.Show();
        var data = new WaveformSet("mean bounds", [new(new double[] { -1, 1 }, null),
            new(new double[] { -99, 99 }, null)], 0.1, 0);
        await window.BindAsync(data, false, 1);
        window.ToggleBlock(1); await Ready(window);
        var plot = Field<PlotView>(window, "_plot");
        var mean = Field<CheckBox>(window, "_showMean");
        var withMean = Bounds(plot);
        mean.Checked = false;
        var withoutMean = Bounds(plot);
        Assert.NotEqual(withMean, withoutMean);
        plot.ResetView();
        Assert.Equal(withoutMean, Bounds(plot));
        mean.Checked = true;
        Assert.Equal(withMean, Bounds(plot));
        plot.ResetView();
        Assert.Equal(withMean, Bounds(plot));
    });

    [Fact]
    public Task ListsClicksColorsAndBinding() => UiThread.RunAsync(async () =>
    {
        using var main = new MainForm { ShowInTaskbar = false };
        main.Show();
        await main.LoadFileAsync(TestEnvironment.SamplePath);
        await MainReady(main);
        Field<NumericUpDown>(main, "_block").Value = 50;
        await MainReady(main);
        Field<Button>(main, "_timeDomain").PerformClick();
        var window = Field<TimeDomainAnalysisForm>(main, "_timeDomainWindow");
        await Ready(window);
        var data = Field<SpectrumResult>(main, "_result").Data;
        var text = Field<TextBox>(window, "_blocks");
        var error = Field<Label>(window, "_blocksError");
        Commit(window, "12 3-5 1 4");
        await Ready(window);
        Assert.Equal("1, 3-5, 12", text.Text);
        CheckBlocks(window, data, 50, false, Preprocessing.RemoveMean, [1, 3, 4, 5, 12]);
        var selection = Field<SelectionPlotData>(main, "_selectionPlotData");
        foreach (var series in Series(window).Where(s => !s.InLegend))
        {
            var number = int.Parse(series.Name[6..]);
            var point = selection.PhasePoints(false).Single(p => ((PhasePoint)p.Tag!).BlockIndex == number - 1);
            Assert.Equal(PlotStyle.Default.OrderPalette.GetColor(point.Order), series.Color);
        }
        var old = Series(window);
        var total = (data.Count - 1) / 50 + 1;
        foreach (var (input, message) in new[] { ("3-x", "Invalid: 3-x"), ("0", "Invalid: 0"),
            ($"{total + 1}", $"Block {total + 1:N0} exceeds {total:N0} blocks") })
        {
            Commit(window, input);
            Assert.Equal(message, error.Text);
            Assert.Equal(input, text.Text);
            Assert.Same(old, Series(window));
        }
        Commit(window, ""); await Ready(window);
        Field<NumericUpDown>(main, "_block").Value = 100;
        await MainReady(main); await Ready(window);
        selection = Field<SelectionPlotData>(main, "_selectionPlotData");
        var phase = Field<PlotView>(main, "_phase");
        var iq = Field<PlotView>(main, "_iq");
        var fifth = selection.PhasePoints(false).Single(p => ((PhasePoint)p.Tag!).BlockIndex == 4);
        Click(phase, fifth, Keys.Control); await Ready(window);
        Assert.Equal("5", text.Text);
        Assert.StartsWith("Block 5: Acquisitions 401–500", Field<Label>(main, "_point").Text);
        var iqFifth = selection.IqPoints.Single(p => ((PhasePoint)p.Tag!).BlockIndex == 4);
        Click(iq, iqFifth, Keys.Control); await Ready(window);
        Assert.Equal("", text.Text);
        foreach (var modifier in new[] { Keys.None, Keys.Shift, Keys.Control | Keys.Shift, Keys.Control | Keys.Alt })
        {
            Call(phase, "OnMouseLeave", EventArgs.Empty);
            Field<Label>(main, "_point").Text = "";
            Click(phase, fifth, modifier);
            Release(phase, fifth);
            Assert.Equal("", text.Text);
            // Shift alone starts an area zoom, which neither inspects nor clicks the point.
            if (modifier == Keys.Shift) Assert.Equal("", Field<Label>(main, "_point").Text);
            else Assert.StartsWith("Block 5:", Field<Label>(main, "_point").Text);
        }
        Field<NumericUpDown>(main, "_block").Value = 25;
        await MainReady(main); await Ready(window);
        selection = Field<SelectionPlotData>(main, "_selectionPlotData");
        Commit(window, "1-20"); await Ready(window);
        old = Series(window);
        Commit(window, "1-21");
        Assert.Equal("At most 20 blocks", error.Text);
        Assert.Equal("1-21", text.Text);
        Assert.Same(old, Series(window));
        Commit(window, "1-20");
        Click(phase, selection.PhasePoints(false).First(p => ((PhasePoint)p.Tag!).BlockIndex == 20), Keys.Control);
        Assert.Equal("1-20", text.Text);
        Assert.Equal("At most 20 blocks", error.Text);
        Field<NumericUpDown>(main, "_block").Value = 50;
        await MainReady(main); await Ready(window);
        Assert.Equal("", text.Text);
        Assert.Contains($"Block size 50 ({(data.Count - 1) / 50 + 1:N0} blocks)", Field<Label>(window, "_counts").Text);
        Commit(window, "1 2 3–5"); await Ready(window);
        Field<CheckBox>(main, "_excludeClipped").Checked = true;
        await MainReady(main); await Ready(window);
        Assert.Equal("1-5", text.Text);
        CheckBlocks(window, data, 50, true, Preprocessing.RemoveMean, [1, 2, 3, 4, 5]);
        Field<ComboBox>(window, "_preprocess").SelectedItem = Preprocessing.LinearDetrend;
        await Ready(window);
        CheckBlocks(window, data, 50, true, Preprocessing.LinearDetrend, [1, 2, 3, 4, 5]);
        var shown = Series(window);
        Assert.Equal("Mean of used acquisitions", shown[^1].Name);
        Assert.Equal(5, shown.Take(shown.Count - 1).Count(s => !s.InLegend));
        var mean = shown[^1].Points;
        Field<CheckBox>(window, "_showMean").Checked = false;
        Assert.DoesNotContain(Series(window), s => s.Name == "Mean of used acquisitions");
        Assert.Equal(5, Series(window).Count(s => !s.InLegend));
        Field<CheckBox>(window, "_showMean").Checked = true;
        Assert.Equal("Mean of used acquisitions", Series(window)[^1].Name);
        Assert.Same(mean, Series(window)[^1].Points);
        var plot = Field<PlotView>(window, "_plot");
        var area = Area(plot);
        MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, (int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2), 120), Keys.Control);
        var bounds = Bounds(plot);
        Commit(window, "2"); await Ready(window);
        Assert.Equal(bounds, Bounds(plot));
        plot.ResetView();
        Assert.NotEqual(bounds, Bounds(plot));
        using var expectedPlot = new PlotView { Size = plot.Size };
        expectedPlot.SetData(Series(window));
        Assert.Equal(Bounds(expectedPlot), Bounds(plot));
        window.Size = window.MinimumSize;
        window.PerformLayout();
        foreach (Control control in text.Parent!.Controls)
            Assert.True(control.Parent!.ClientRectangle.Contains(control.Bounds), control.Text);
        var notes = Descendants(window).OfType<Label>().Single(l => l.Text.Contains("Ctrl+click"));
        Assert.True(TextRenderer.MeasureText(notes.Text, notes.Font, new Size(notes.Width, int.MaxValue), TextFormatFlags.WordBreak).Height <= notes.Height);
        using (var bitmap = new Bitmap(window.Width, window.Height))
        {
            window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size));
            bitmap.Save(Path.Combine(TestEnvironment.CreateArtifacts(), "blocks-minimum.png"));
        }
        Field<NumericUpDown>(main, "_block").Value = 1;
        await MainReady(main); await Ready(window);
        var single = Field<SelectionPlotData>(main, "_selectionPlotData").PhasePoints(false)[0];
        Click(phase, single, Keys.None);
        Assert.StartsWith("Acquisitions ", Field<Label>(main, "_point").Text);
        Commit(window, "1"); await Ready(window);
        await main.LoadFileAsync(TestEnvironment.SamplePath);
        await MainReady(main); await Ready(window);
        Assert.Equal("", text.Text);
    });

    [Fact]
    public Task EmptyBlocksAndPublication() => UiThread.RunAsync(async () =>
    {
        using var window = new TimeDomainAnalysisForm();
        window.Show();
        Commit(window, "1");
        Assert.Equal("Open a measurement first", Field<Label>(window, "_blocksError").Text);
        window.ToggleBlock(1);
        var data = new WaveformSet("blocks", [new(new double[] { 1, 4, 2 }, null) { ClippingFlags = ClippingFlags.Lower }, new(new double[] { 9, 3, 7 }, null)], 0.1, -1);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => window.BindAsync(data, false, 0));
        await window.BindAsync(data, false, 1);
        Commit(window, "1 2"); await Ready(window);
        Assert.Equal("1, 2", Field<TextBox>(window, "_blocks").Text);
        await window.BindAsync(data, true, 1);
        CheckBlocks(window, data, 1, true, Preprocessing.RemoveMean, [1, 2]);
        Assert.Contains("No used acquisitions: 1", Field<Label>(window, "_counts").Text);
        Commit(window, "2"); await Ready(window);
        var a = SelectionOrderingTests.StartHeld(() => window.BindAsync(data, false, 1)); await a.Ready;
        var b = SelectionOrderingTests.StartHeld(() => window.BindAsync(data, true, 1)); await b.Ready;
        var c = SelectionOrderingTests.StartHeld(() => window.BindAsync(data, false, 1)); await c.Ready;
        await b.FinishAsync(); await c.FinishAsync();
        var latest = Series(window);
        await a.FinishAsync();
        Assert.Same(latest, Series(window));
        CheckBlocks(window, data, 1, false, Preprocessing.RemoveMean, [2]);
    });

    [Fact]
    public Task PreparationClearsStaleDataButSelectionKeepsPlot() => UiThread.RunAsync(async () =>
    {
        using var window = new TimeDomainAnalysisForm();
        window.Show();
        var original = new WaveformSet("original", [new(new double[] { 1, 4, 2 }, null)], 0.1, -1);
        await window.BindAsync(original, false, 1);
        Commit(window, "1"); await Ready(window);
        using var samples = new ControlledSamples([20, 3, 8, 1]);
        var replacement = new WaveformSet("replacement", [new(samples.Memory, null)], 0.2, 5);
        var plot = Field<PlotView>(window, "_plot");

        async Task DuringPreparation(Action request, bool clears)
        {
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            samples.BeforeRead = () =>
            {
                entered.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException();
            };
            var previous = Series(window);
            try
            {
                request();
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
                if (clears)
                {
                    Assert.Empty(Series(window));
                    Assert.Equal("Preparing mean waveform…", plot.EmptyText);
                }
                else Assert.Same(previous, Series(window));
            }
            finally { release.Set(); }
            await Ready(window);
            samples.BeforeRead = null;
        }

        await DuringPreparation(() => _ = window.BindAsync(replacement, false, 1), true);
        Assert.Equal("", Field<TextBox>(window, "_blocks").Text);
        var mean = Assert.Single(Series(window));
        var expected = MeanWaveform.Create(replacement, Preprocessing.RemoveMean, false);
        Assert.Equal(expected.Voltages, mean.Points.Select(p => p.Y));
        Assert.Equal(ReplacementTimes, mean.Points.Select(p => p.X));
        await DuringPreparation(() => Commit(window, "1"), false);
        await DuringPreparation(() => _ = window.BindAsync(replacement, true, 1), true);
        await DuringPreparation(() => Field<ComboBox>(window, "_preprocess").SelectedItem = Preprocessing.None, true);
        CheckBlocks(window, replacement, 1, true, Preprocessing.None, [1]);

        samples.BeforeRead = () => throw new OutOfMemoryException();
        await window.BindAsync(replacement, false, 1);
        Assert.Empty(Series(window));
        Assert.Equal("Mean-waveform data unavailable.", plot.EmptyText);
        Assert.StartsWith("Insufficient memory", Field<Label>(window, "_counts").Text);
    });

    private sealed class ControlledSamples(double[] samples) : MemoryManager<double>
    {
        internal Action? BeforeRead { get; set; }
        public override Memory<double> Memory => CreateMemory(samples.Length);
        public override Span<double> GetSpan() { this.BeforeRead?.Invoke(); return samples; }
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();
        public override void Unpin() { }
        protected override void Dispose(bool disposing) { }
    }

    [Fact]
    public Task PlotClicksAndLegend() => UiThread.RunAsync(() =>
    {
        using var host = new Form();
        using var plot = new PlotView { Dock = DockStyle.Fill };
        host.Controls.Add(plot); host.Show();
        var tag = new object();
        var point = new PlotPoint(0, 0, tag);
        var visible = new PlotSeries("Visible", Color.Red, [point], Markers: true);
        plot.SetData([visible]);
        var events = new List<(object, Keys)>();
        var inspections = new List<object?>();
        plot.PointInspected += inspections.Add;
        plot.PointClicked += (t, k) => { Assert.Same(t, Field<PlotPoint?>(plot, "_highlight")?.Tag); events.Add((t, k)); };
        foreach (var modifier in new[] { Keys.Control, Keys.None })
        {
            Click(plot, point, modifier);
            Assert.Equal((tag, modifier), events[^1]);
        }
        Assert.Equal(2, events.Count);
        Assert.Same(tag, Assert.Single(inspections));
        var area = Area(plot);
        MouseWheelInput.Press(plot, new MouseEventArgs(MouseButtons.Left, 1, (int)area.Left + 2, (int)area.Top + 2, 0), Keys.None);
        Assert.Equal(2, inspections.Count);
        Assert.Null(inspections[^1]);
        Click(plot, point, Keys.None, MouseButtons.Right);
        Call(plot, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, 0, 0, 0));
        plot.SelectX = true; Click(plot, point, Keys.Control);
        Assert.Equal(2, events.Count);
        plot.SelectX = false;
        plot.HighlightPoint(point);
        Assert.Equal(2, events.Count);
        using var before = new Bitmap(plot.Width, plot.Height);
        plot.SetData([visible]); plot.DrawToBitmap(before, plot.ClientRectangle);
        plot.SetData([visible, new PlotSeries("Hidden", Color.Blue, []) { InLegend = false }]);
        using var after = new Bitmap(plot.Width, plot.Height);
        plot.DrawToBitmap(after, plot.ClientRectangle);
        for (var y = 30; y < 55; y++)
            for (var x = 0; x < plot.Width; x++) Assert.Equal(before.GetPixel(x, y), after.GetPixel(x, y));
    });

    private static void CheckBlocks(TimeDomainAnalysisForm window, WaveformSet data, int size, bool exclude, Preprocessing pre, int[] blocks)
    {
        var series = Series(window);
        Assert.Single(series, s => s.OrderColors && s.Points.Count == 0 && s.InLegend);
        Assert.Equal(1 + blocks.Count(b => MeanWaveform.Create(data, pre, exclude, (b - 1) * size, Math.Min(size, data.Count - (b - 1) * size)).UsedCount > 0) + 1, series.Count);
        foreach (var block in blocks)
        {
            var first = (block - 1) * size;
            var expected = MeanWaveform.Create(data, pre, exclude, first, Math.Min(size, data.Count - first));
            if (expected.UsedCount == 0) { Assert.DoesNotContain(series, s => s.Name == $"Block {block}"); continue; }
            var actual = Assert.Single(series, s => s.Name == $"Block {block}");
            Assert.False(actual.InLegend); Assert.True(actual.Lines); Assert.False(actual.Markers);
            Assert.Equal(PlotStyle.Default.OrderPalette.GetColor((block - 1) / (double)Math.Max(1, (data.Count - 1) / size)), actual.Color);
            Assert.Equal(expected.Voltages.Count, actual.Points.Count);
            for (var k = 0; k < actual.Points.Count; k++)
            {
                Assert.Equal(data.TimeOrigin + k * data.SampleInterval, actual.Points[k].X);
                Assert.Equal(expected.Voltages[k], actual.Points[k].Y);
            }
        }
        Assert.Equal(blocks.Where(b => series.Any(s => s.Name == $"Block {b}")).Select(b => $"Block {b}"), series.Where(s => !s.InLegend).Select(s => s.Name));
    }
    private static void Commit(TimeDomainAnalysisForm window, string value)
    {
        var text = Field<TextBox>(window, "_blocks"); text.Text = value;
        Call(text, "OnKeyDown", new KeyEventArgs(Keys.Enter));
    }
    private static void Click(PlotView plot, PlotPoint point, Keys modifiers, MouseButtons button = MouseButtons.Left)
    {
        var screen = (PointF)typeof(PlotView).GetMethod("ToScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plot, [point, Area(plot)])!;
        MouseWheelInput.Press(plot, new MouseEventArgs(button, 1, (int)Math.Round(screen.X), (int)Math.Round(screen.Y), 0), modifiers);
    }
    private static void Release(PlotView plot, PlotPoint point)
    {
        var screen = (PointF)typeof(PlotView).GetMethod("ToScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plot, [point, Area(plot)])!;
        Call(plot, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, (int)Math.Round(screen.X), (int)Math.Round(screen.Y), 0));
    }
    private static RectangleF Area(PlotView plot) => (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
    private static double[] Bounds(PlotView plot) => [.. BoundFields.Select(n => Field<double>(plot, n))];
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));
    private static IReadOnlyList<PlotSeries> Series(TimeDomainAnalysisForm window) => Field<IReadOnlyList<PlotSeries>>(Field<PlotView>(window, "_plot"), "_series");
    private static Task Ready(TimeDomainAnalysisForm window) => Until(() => Field<Label>(window, "_counts").Text.StartsWith("Total "));
    private static Task MainReady(MainForm main) => Until(() => Field<Button>(main, "_export").Enabled);
    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition()) { if (DateTime.UtcNow > deadline) throw new TimeoutException(); await Task.Delay(10); }
    }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Call(object target, string name, object args) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [args]);
}
