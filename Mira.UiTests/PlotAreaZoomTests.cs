using Mira.Controls;
using Mira.Core.Data;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Area zoom contracts exercised through mouse handlers and the resulting viewport.</summary>
internal static class PlotAreaZoomTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(MainForm form)
    {
        var spectrum = Field<PlotView>(form, "_spectrum");
        foreach (var logarithmic in new[] { false, true })
        {
            Field<CheckBox>(form, "_logFrequency").Checked = logarithmic;
            Field<CheckBox>(form, "_logAmplitude").Checked = logarithmic;
            spectrum.ResetView();
            var bin = Field<int>(form, "_bin");
            var selections = 0;
            void Selected(double _) => selections++;
            spectrum.XSelected += Selected;
            CheckRectangle(spectrum, 0.25, 0.25, 0.75, 0.60);
            Assert.Equal(bin, Field<int>(form, "_bin"));
            Assert.Equal(0, selections);
            spectrum.XSelected -= Selected;
        }
        Field<CheckBox>(form, "_logFrequency").Checked = false;
        Field<CheckBox>(form, "_logAmplitude").Checked = false;
        spectrum.ResetView();
        CheckRectangle(spectrum, 0.25, 0.25, 1.2, 1.2);
        var iq = Field<PlotView>(form, "_iq");
        iq.ResetView();
        CheckRectangle(iq, 0.25, 0.25, 0.75, 0.50);
        CheckRectangle(iq, 0.25, 0.75, 0.75, 0.50);
        CheckRectangle(iq, 0.75, 0.25, 0.25, 0.50);
        CheckRectangle(iq, 0.75, 0.75, 0.25, 0.50);
        CheckRectangle(iq, 0.25, 0.25, 0.50, 0.75);
        CheckCanceled(spectrum);
        CheckExistingGestures(form);
    }

    private static void CheckRectangle(PlotView plot, double x1, double y1, double x2, double y2)
    {
        var home = Bounds(plot);
        var area = Area(plot);
        var start = Pixel(area, x1, y1);
        var end = Pixel(area, x2, y2);
        var expected = Expected(home, area, start, end, plot.EqualScale);
        Drag(plot, start, end);
        Near(expected, Bounds(plot));
        Assert.True(plot.IsViewAdjusted);
        if (!plot.EqualScale && x2 < 1)
            Assert.NotEqual((expected[1] - expected[0]) / (home[1] - home[0]), (expected[3] - expected[2]) / (home[3] - home[2]));
        Mouse(plot, "OnMouseDoubleClick", start, MouseButtons.Left);
        Assert.Equal(home, Bounds(plot));
        Assert.False(plot.IsViewAdjusted);
    }

    internal static void CheckSmallAndLimits()
    {
        using var host = new Form { ClientSize = new Size(800, 600) };
        using var plot = new PlotView { EqualScale = true };
        host.Controls.Add(plot);
        host.Show();
        var tag = new object();
        plot.SetData([new PlotSeries("Marker", Color.Blue, [new PlotPoint(0, 0, tag)], Markers: true)]);
        var clicks = 0;
        var selections = 0;
        plot.PointClicked += (_, _) => clicks++;
        plot.XSelected += _ => selections++;
        foreach (var adjusted in new[] { false, true })
        {
            if (adjusted) Drag(plot, Pixel(Area(plot), 0.1, 0.1), Pixel(Area(plot), 0.9, 0.9));
            var before = Bounds(plot);
            var start = Pixel(Area(plot), 0.5, 0.5);
            foreach (var offset in new[] { new Size(4, 100), new Size(100, 4), Size.Empty })
            {
                Drag(plot, start, start + offset);
                Assert.Equal(before, Bounds(plot));
                Assert.Equal(adjusted, plot.IsViewAdjusted);
                Assert.Equal(0, clicks);
                Assert.Equal(0, selections);
            }
        }
        // After a canceled drag released outside the plot, hover resumes on the next move without a button.
        var marker = Pixel(Area(plot), 0.5, 0.5);
        Press(plot, Pixel(Area(plot), 0.2, 0.2), Keys.Shift);
        Mouse(plot, "OnMouseMove", Pixel(Area(plot), 0.8, 0.8), MouseButtons.Left);
        object[] escape = [new Message(), Keys.Escape];
        typeof(PlotView).GetMethod("ProcessCmdKey", PrivateInstance)!.Invoke(plot, escape);
        Mouse(plot, "OnMouseMove", marker, MouseButtons.None);
        Assert.NotNull(Field<PlotPoint?>(plot, "_highlight"));

        // Produce a 2e-18-wide home view through data, without changing private navigation state.
        plot.EqualScale = false;
        plot.SelectX = true;
        plot.SetData([new PlotSeries("Tiny", Color.Blue, [new PlotPoint(0, 0), new PlotPoint(2e-18 / 1.02, 1)])]);
        var tiny = Bounds(plot);
        Assert.True(Math.Abs((tiny[1] - tiny[0]) / 2e-18 - 1) < 1e-12);
        Drag(plot, Pixel(Area(plot), 0.2, 0.2), Pixel(Area(plot), 0.3, 0.8));
        Assert.Equal(tiny, Bounds(plot));
        Assert.False(plot.IsViewAdjusted);
        Assert.Equal(0, selections);
    }

    private static void CheckCanceled(PlotView plot)
    {
        foreach (var cancel in new[] { "Escape", "Right", "Capture" })
        {
            plot.ResetView();
            var before = Bounds(plot);
            var start = Pixel(Area(plot), 0.25, 0.25);
            var end = Pixel(Area(plot), 0.75, 0.60);
            var selections = 0;
            void Selected(double _) => selections++;
            plot.XSelected += Selected;
            Press(plot, start, Keys.Shift);
            Mouse(plot, "OnMouseMove", end, MouseButtons.Left);
            Assert.Same(Cursors.Cross, plot.Cursor);
            if (cancel == "Escape")
            {
                object[] args = [new Message(), Keys.Escape];
                Assert.False((bool)typeof(PlotView).GetMethod("ProcessCmdKey", PrivateInstance)!.Invoke(plot, args)!);
            }
            else if (cancel == "Right") Press(plot, end, Keys.None, MouseButtons.Right);
            else plot.Capture = false;
            Mouse(plot, "OnMouseMove", start, MouseButtons.Left);
            Mouse(plot, "OnMouseUp", end, MouseButtons.Left);
            Assert.Equal(before, Bounds(plot));
            Assert.False(plot.IsViewAdjusted);
            Assert.NotSame(Cursors.Cross, plot.Cursor);
            Assert.False(plot.Capture);
            Assert.Equal(0, selections);
            plot.XSelected -= Selected;
            if (cancel == "Right")
            {
                Pan(plot, start, end);
                Assert.NotEqual(before, Bounds(plot));
            }
        }
        plot.ResetView();
    }

    private static void CheckExistingGestures(MainForm form)
    {
        var plot = Field<PlotView>(form, "_spectrum");
        var selections = 0;
        void Selected(double _) => selections++;
        plot.XSelected += Selected;
        var start = Pixel(Area(plot), 0.25, 0.25);
        foreach (var modifiers in new[] { Keys.None, Keys.Shift | Keys.Control, Keys.Shift | Keys.Alt })
        {
            Press(plot, start, modifiers);
            Mouse(plot, "OnMouseUp", start, MouseButtons.Left);
        }
        Assert.Equal(3, selections);
        plot.XSelected -= Selected;
        var before = Bounds(plot);
        MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, start.X, start.Y, 120), Keys.Control);
        Assert.NotEqual(before, Bounds(plot));
        before = Bounds(plot);
        Pan(plot, start, start + new Size(20, 10));
        Assert.NotEqual(before, Bounds(plot));

        var phase = Field<PlotView>(form, "_phase");
        var point = Field<IReadOnlyList<PlotSeries>>(phase, "_series").Where(s => s.Markers).SelectMany(s => s.Points)
            .First(p => p.Tag is not null && double.IsFinite(p.Y));
        var bounds = Bounds(phase);
        var area = Area(phase);
        var pixel = Pixel(area, (point.X - bounds[0]) / (bounds[1] - bounds[0]), (bounds[3] - point.Y) / (bounds[3] - bounds[2]));
        object? clicked = null;
        var keys = Keys.None;
        phase.PointClicked += (tag, modifiers) => { clicked = tag; keys = modifiers; };
        Press(phase, pixel, Keys.Control);
        Mouse(phase, "OnMouseUp", pixel, MouseButtons.Left);
        Assert.NotNull(clicked);
        Assert.Equal(Keys.Control, keys);
    }

    internal static async Task CheckTimeDomainAsync()
    {
        using var window = new TimeDomainAnalysisForm();
        window.Show();
        var data = new WaveformSet("area zoom", [new(new double[] { 1, 4, 2 }, null), new(new double[] { 9, 3, 7 }, null)], 0.1, -1);
        await window.BindAsync(data, false, 1);
        var plot = Field<PlotView>(window, "_plot");
        var home = Bounds(plot);
        Drag(plot, Pixel(Area(plot), 0.25, 0.25), Pixel(Area(plot), 0.75, 0.60));
        var zoomed = Bounds(plot);
        Assert.NotEqual(home, zoomed);
        Assert.True(plot.IsViewAdjusted);
        window.ToggleBlock(1);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!Field<IReadOnlyList<PlotSeries>>(plot, "_series").Any(s => s.Name == "Block 1"))
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Block refresh did not complete.");
            await Task.Delay(10);
        }
        Assert.Equal(zoomed, Bounds(plot));
        Assert.True(plot.IsViewAdjusted);
    }

    internal static void CheckHints()
    {
        using var main = new MainForm();
        using var longTerm = new LongTermAnalysisForm();
        using var timeDomain = new TimeDomainAnalysisForm();
        const string navigation = "Spectrum wheel: select frequency   Ctrl+Wheel: zoom   Shift+drag: zoom to area   Right-drag: pan   Double-click: reset axes";
        const string gestures = "Ctrl+wheel: zoom   Shift+drag: zoom to area   Right-drag: pan   Double-click: reset.";
        foreach (var form in new Form[] { main, longTerm, timeDomain })
        {
            form.Show();
            form.Size = form.MinimumSize;
            form.PerformLayout();
            if (form == main)
            {
                var status = Field<ToolStripStatusLabel>(main, "_status");
                Assert.Equal("Ready  |  " + navigation, status.Text);
                Assert.True(TextRenderer.MeasureText(status.Text, status.Font).Width <= status.Width - status.Padding.Horizontal);
                continue;
            }
            var hint = Descendants(form).OfType<Label>().Single(l => l.Text.Contains("Shift+drag"));
            var expected = form == longTerm
                ? "Original calibrated means, before FFT preprocessing. Orange markers: possibly clipped.\n" + gestures + " Recording times are software timestamps."
                : "Equal-weight average of the used acquisitions after each one's preprocessing; no window is applied.\nComponents not phase-locked to the acquisition start average toward zero.\n" + gestures + "\nCtrl+click a Phase evolution or Complex plane point in the main window to toggle its block.";
            Assert.Equal(expected, hint.Text);
            foreach (var line in hint.Text.Split('\n'))
                Assert.True(TextRenderer.MeasureText(line, hint.Font).Width <= hint.ClientSize.Width - hint.Padding.Horizontal, line);
            Assert.True(TextRenderer.MeasureText(hint.Text, hint.Font).Height <= hint.ClientSize.Height - hint.Padding.Vertical);
        }
    }

    private static double[] Expected(double[] bounds, RectangleF area, Point start, Point end, bool equal)
    {
        var left = Math.Min(start.X, Math.Clamp(end.X, area.Left, area.Right));
        var right = Math.Max(start.X, Math.Clamp(end.X, area.Left, area.Right));
        var top = Math.Min(start.Y, Math.Clamp(end.Y, area.Top, area.Bottom));
        var bottom = Math.Max(start.Y, Math.Clamp(end.Y, area.Top, area.Bottom));
        var xMin = bounds[0] + (left - (double)area.Left) / area.Width * (bounds[1] - bounds[0]);
        var xMax = bounds[0] + (right - (double)area.Left) / area.Width * (bounds[1] - bounds[0]);
        var yMin = bounds[3] - (bottom - (double)area.Top) / area.Height * (bounds[3] - bounds[2]);
        var yMax = bounds[3] - (top - (double)area.Top) / area.Height * (bounds[3] - bounds[2]);
        if (!equal) return [xMin, xMax, yMin, yMax];
        var side = Math.Max(xMax - xMin, yMax - yMin);
        var anchorX = bounds[0] + (start.X - (double)area.Left) / area.Width * (bounds[1] - bounds[0]);
        var anchorY = bounds[3] - (start.Y - (double)area.Top) / area.Height * (bounds[3] - bounds[2]);
        var oppositeX = anchorX + Math.Sign(end.X - start.X) * side;
        var oppositeY = anchorY - Math.Sign(end.Y - start.Y) * side;
        return [Math.Min(anchorX, oppositeX), Math.Max(anchorX, oppositeX), Math.Min(anchorY, oppositeY), Math.Max(anchorY, oppositeY)];
    }

    private static void Near(double[] expected, double[] actual)
    {
        for (var i = 0; i < expected.Length; i++)
            Assert.True(Math.Abs(actual[i] - expected[i]) <= Math.Max(Math.Abs(expected[i]), 1e-30) * 1e-9, $"Bound {i}: expected {expected[i]:R}, got {actual[i]:R}");
    }
    private static void Drag(PlotView plot, Point start, Point end)
    {
        Press(plot, start, Keys.Shift);
        Mouse(plot, "OnMouseMove", end, MouseButtons.Left);
        Mouse(plot, "OnMouseUp", end, MouseButtons.Left);
    }
    private static void Pan(PlotView plot, Point start, Point end)
    {
        Press(plot, start, Keys.None, MouseButtons.Right);
        Mouse(plot, "OnMouseMove", end, MouseButtons.Right);
        Mouse(plot, "OnMouseUp", end, MouseButtons.Right);
    }
    private static void Press(PlotView plot, Point point, Keys modifiers, MouseButtons button = MouseButtons.Left) =>
        MouseWheelInput.Press(plot, new MouseEventArgs(button, 1, point.X, point.Y, 0), modifiers);
    private static void Mouse(PlotView plot, string method, Point point, MouseButtons button) =>
        typeof(PlotView).GetMethod(method, PrivateInstance)!.Invoke(plot, [new MouseEventArgs(button, 1, point.X, point.Y, 0)]);
    private static Point Pixel(RectangleF area, double x, double y) => new((int)(area.Left + area.Width * x), (int)(area.Top + area.Height * y));
    private static RectangleF Area(PlotView plot) => (RectangleF)typeof(PlotView).GetProperty("PlotArea", PrivateInstance)!.GetValue(plot)!;
    private static double[] Bounds(PlotView plot) => [Field<double>(plot, "_xMin"), Field<double>(plot, "_xMax"), Field<double>(plot, "_yMin"), Field<double>(plot, "_yMax")];
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, PrivateInstance)!.GetValue(target)!;
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(Descendants(c)));
}
