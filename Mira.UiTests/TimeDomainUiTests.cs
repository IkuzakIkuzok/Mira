using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;

namespace Mira.UiTests;

/// <summary>Exercises mean-waveform behavior through controls, committed bindings and rendered plot output.</summary>
internal static class TimeDomainUiTests
{
    internal static async Task RunAsync(MainForm main, string artifacts)
    {
        using (var empty = new MainForm()) Assert.False(Field<Button>(empty, "_timeDomain").Enabled);
        Assert.Throws<ArgumentNullException>(() => new TimeDomainAnalysisForm(null!, Preprocessing.None));
        Assert.Throws<ArgumentException>(() => new TimeDomainAnalysisForm(PlotSettings.Default, (Preprocessing)99));
        var launch = Field<Button>(main, "_timeDomain");
        launch.PerformClick();
        var window = Field<TimeDomainAnalysisForm>(main, "_timeDomainWindow");
        await Ready(window);
        launch.PerformClick();
        Assert.Same(window, Field<TimeDomainAnalysisForm>(main, "_timeDomainWindow"));
        Assert.Same(main, window.Owner);
        Assert.False(window.Modal);
        var data = Field<SpectrumResult>(main, "_result").Data;
        Assert.EndsWith(Path.GetFileName(data.Source), window.Text);
        var selector = Field<ComboBox>(window, "_preprocess");
        Assert.Equal(Preprocessing.RemoveMean, selector.SelectedItem);
        Check(window, data, Preprocessing.RemoveMean, false);
        CheckLayoutAndNavigation(window, artifacts);

        var original = Series(window).Points;
        Field<ComboBox>(main, "_preprocess").SelectedItem = Preprocessing.None;
        await MainReady(main);
        Field<ComboBox>(main, "_window").SelectedItem = WindowFunction.Hamming;
        await MainReady(main);
        Assert.Equal(Preprocessing.RemoveMean, selector.SelectedItem);
        Assert.Same(original, Series(window).Points);
        foreach (var preprocessing in new[] { Preprocessing.None, Preprocessing.LinearDetrend })
        {
            selector.SelectedItem = preprocessing;
            await Ready(window);
            Check(window, data, preprocessing, false);
        }
        foreach (var exclude in new[] { true, false })
        {
            Field<CheckBox>(main, "_excludeClipped").Checked = exclude;
            await MainReady(main); await Ready(window);
            Check(window, data, Preprocessing.LinearDetrend, exclude);
        }
        selector.SelectedItem = Preprocessing.RemoveMean;
        selector.SelectedItem = Preprocessing.None;
        selector.SelectedItem = Preprocessing.RemoveMean;
        await Ready(window);
        Check(window, data, Preprocessing.RemoveMean, false);
        var off = window.BindAsync(data, false, 1);
        var on = window.BindAsync(data, true, 1);
        var lastOff = window.BindAsync(data, false, 1);
        await Task.WhenAll(off, on, lastOff);
        Check(window, data, Preprocessing.RemoveMean, false);

        // Hold completed continuations to ensure an old A cannot overwrite the last A.
        var first = SelectionOrderingTests.StartHeld(() => window.BindAsync(data, true, 1)); await first.Ready;
        var middle = SelectionOrderingTests.StartHeld(() => window.BindAsync(data, false, 1)); await middle.Ready;
        var last = SelectionOrderingTests.StartHeld(() => window.BindAsync(data, true, 1)); await last.Ready;
        await middle.FinishAsync(); await last.FinishAsync();
        var current = Series(window).Points;
        await first.FinishAsync();
        Assert.Same(current, Series(window).Points);
        Check(window, data, Preprocessing.RemoveMean, true);

        var other = new WaveformSet("all clipped", [new(new double[] { 1, 4, 2 }, null) { ClippingFlags = ClippingFlags.Lower }], 0.1, -0.2);
        await window.BindAsync(other, true, 1);
        Assert.Empty(Series(window).Points);
        Assert.Equal("No acquisitions used. Change exclusion in the main window.", Field<PlotView>(window, "_plot").EmptyText);
        await window.BindAsync(other, false, 1);
        Check(window, other, Preprocessing.RemoveMean, false);
        window.Close();
        Assert.True(window.IsDisposed);
        Field<ComboBox>(main, "_preprocess").SelectedItem = Preprocessing.LinearDetrend;
        await MainReady(main);
        launch.PerformClick();
        var reopened = Field<TimeDomainAnalysisForm>(main, "_timeDomainWindow");
        Assert.NotSame(window, reopened);
        await Ready(reopened);
        Assert.Equal(Preprocessing.LinearDetrend, Field<ComboBox>(reopened, "_preprocess").SelectedItem);
        Check(reopened, data, Preprocessing.LinearDetrend, false);
        main.Dispose();
        Assert.True(reopened.IsDisposed);
    }

    private static void Check(TimeDomainAnalysisForm window, WaveformSet data, Preprocessing preprocessing, bool exclude)
    {
        var expected = MeanWaveform.Create(data, preprocessing, exclude, TestContext.Current.CancellationToken);
        var series = Series(window);
        Assert.Equal("Mean of used acquisitions", series.Name);
        Assert.True(series.Lines);
        Assert.False(series.Markers);
        Assert.Equal(expected.Voltages.Count, series.Points.Count);
        for (var k = 0; k < series.Points.Count; k++)
        {
            Assert.Equal(data.TimeOrigin + k * data.SampleInterval, series.Points[k].X);
            Assert.True(Math.Abs(expected.Voltages[k] - series.Points[k].Y) <= Math.Max(1e-15, Math.Abs(expected.Voltages[k]) * 1e-12));
        }
        var counts = Field<Label>(window, "_counts").Text;
        Assert.Contains($"Total {data.Count:N0}", counts);
        Assert.Contains($"Used {expected.UsedCount:N0}", counts);
        Assert.Contains($"Exclusion {(exclude ? "ON" : "OFF")}", counts);
    }

    private static void CheckLayoutAndNavigation(TimeDomainAnalysisForm window, string artifacts)
    {
        var plot = Field<PlotView>(window, "_plot");
        foreach (var size in new[] { window.Size, window.MinimumSize })
        {
            window.Size = size;
            window.PerformLayout();
            var selector = Field<ComboBox>(window, "_preprocess");
            Assert.True(selector.Parent!.ClientRectangle.Contains(selector.Bounds));
            Assert.True(plot.Height > 100 && plot.Width > 500);
            foreach (Control child in plot.Parent!.Controls)
                if (!ReferenceEquals(child, plot)) Assert.False(child.Bounds.IntersectsWith(plot.Bounds));
            using var bitmap = new Bitmap(window.Width, window.Height);
            window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.Size));
            bitmap.Save(Path.Combine(artifacts, $"time-domain-{size.Width}.png"), ImageFormat.Png);
        }
        var area = (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
        var width = Field<double>(plot, "_xMax") - Field<double>(plot, "_xMin");
        var x = (int)(area.Left + area.Width / 2);
        var y = (int)(area.Top + area.Height / 2);
        MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, x, y, 120), Keys.Control);
        Assert.True(Field<double>(plot, "_xMax") - Field<double>(plot, "_xMin") < width);
        var min = Field<double>(plot, "_xMin");
        Call(plot, "OnMouseDown", new MouseEventArgs(MouseButtons.Right, 1, x, y, 0));
        Call(plot, "OnMouseMove", new MouseEventArgs(MouseButtons.Right, 0, x + 20, y + 10, 0));
        Call(plot, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, x + 20, y + 10, 0));
        Assert.NotEqual(min, Field<double>(plot, "_xMin"));
        var reset = Descendants(window).OfType<Button>().Single(b => b.Text == "Reset axes");
        reset.PerformClick();
        Assert.Equal(width, Field<double>(plot, "_xMax") - Field<double>(plot, "_xMin"));
    }

    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));
    private static PlotSeries Series(TimeDomainAnalysisForm window) => Assert.Single(Field<IReadOnlyList<PlotSeries>>(Field<PlotView>(window, "_plot"), "_series"));
    private static Task Ready(TimeDomainAnalysisForm window) => Until(() => Field<Label>(window, "_counts").Text.StartsWith("Total "));
    private static Task MainReady(MainForm main) => Until(() => Field<Button>(main, "_export").Enabled);
    private static async Task Until(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException("Time-domain UI did not complete.");
            await Task.Delay(5);
        }
    }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Call(object target, string name, object args) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [args]);
}
