using Mira.Controls;
using Mira.Core.Analysis;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Exercises fixed home bounds and range controls through their observable behavior.</summary>
internal static class FixedIqRangeTests
{
    private static readonly string[] BoundFields = ["_xMin", "_xMax", "_yMin", "_yMax"];

    public static async Task RunAsync(MainForm form)
    {
        CheckPlotContract();
        var plot = Field<PlotView>(form, "_iq");
        var toggle = Field<CheckBox>(form, "_iqFixedRange");
        var value = Field<NumericUpDown>(form, "_iqRange");
        var unit = Field<ComboBox>(form, "_iqRangeUnit");
        var button = Field<Button>(form, "_iqRangeButton");
        double[] factors = [1, 1e-3, 1e-6, 1e-9];
        SelectionPlotData Data() => Field<SelectionPlotData>(form, "_selectionPlotData");
        async Task Change(Action action)
        {
            var previous = Data();
            action();
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (ReferenceEquals(previous, Data()) || !Field<Button>(form, "_export").Enabled)
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Selection was not published.");
                await Task.Delay(20);
            }
        }
        void CheckAuto()
        {
            Xunit.Assert.False(toggle.Checked);
            var coordinates = Data().Selection.Points.Select(p => Math.Max(Math.Abs(p.Coefficient.Real), Math.Abs(p.Coefficient.Imaginary)))
                .Concat(plot.CovarianceEllipse.Select(p => Math.Max(Math.Abs(p.X), Math.Abs(p.Y))))
                .Append(Math.Max(Math.Abs(Data().Selection.Mean.Real), Math.Abs(Data().Selection.Mean.Imaginary)));
            var expected = Math.Max(1e-9, coordinates.Max()) * 1.15;
            Near(expected, plot.AutomaticExtent!.Value);
            Bounds(plot, expected);
            var index = Array.FindIndex(factors, f => f <= expected);
            if (index < 0) index = 3;
            Xunit.Assert.Equal(index, unit.SelectedIndex);
            var displayed = (double)value.Value * factors[index];
            Xunit.Assert.True(displayed >= expected && displayed < expected + 0.01 * factors[index]);
        }
        CheckAuto(); // A1, A6
        var firstExtent = plot.AutomaticExtent;
        await Change(() => Field<NumericUpDown>(form, "_frequency").Value = 120);
        CheckAuto(); // A7
        Xunit.Assert.NotEqual(firstExtent, plot.AutomaticExtent);
        value.Value = 2;
        Xunit.Assert.True(toggle.Checked); // A8
        unit.SelectedIndex = 1;
        Bounds(plot, 0.002); // A2
        await Change(() => Field<NumericUpDown>(form, "_frequency").Value = 60);
        Bounds(plot, 0.002);
        await Change(() => Field<NumericUpDown>(form, "_block").Value = 10);
        Bounds(plot, 0.002);
        Field<CheckBox>(form, "_trajectory").Checked = true;
        Bounds(plot, 0.002);
        await Change(() => Field<CheckBox>(form, "_unwrap").Checked = true);
        Bounds(plot, 0.002);
        await Change(() => Field<CheckBox>(form, "_excludeClipped").Checked = true);
        Bounds(plot, 0.002);
        await Change(() => Field<ComboBox>(form, "_window").SelectedItem = WindowFunction.Hamming);
        Bounds(plot, 0.002); // A3
        var area = Area(plot);
        MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, (int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2), 120), Keys.Control);
        Xunit.Assert.NotEqual(0.002, Field<double>(plot, "_xMax"));
        plot.ResetView();
        Bounds(plot, 0.002); // A4
        await form.LoadFileAsync(TestEnvironment.SamplePath);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!Field<Button>(form, "_export").Enabled)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException();
            await Task.Delay(20);
        }
        Bounds(plot, 0.002);
        Xunit.Assert.True(toggle.Checked); // A11
        unit.SelectedIndex = 2;
        Xunit.Assert.Equal(2m, value.Value);
        Bounds(plot, 2e-6);
        Xunit.Assert.Equal("Range: ±2.00 µV ▾", button.Text); // A9
        var count = Data().Selection.Points.Count(p => Math.Abs(p.Coefficient.Real) > 2e-6 || Math.Abs(p.Coefficient.Imaginary) > 2e-6);
        Xunit.Assert.True(count > 0);
        Xunit.Assert.Equal(count == 1 ? "1 point outside range" : $"{count:N0} points outside range", plot.Annotation);
        Xunit.Assert.Equal("Complex plane", plot.Title);
        unit.SelectedIndex = 0;
        value.Value = 999.99m;
        Xunit.Assert.Null(plot.Annotation); // A10
        toggle.Checked = false;
        CheckAuto();
        Xunit.Assert.Null(plot.Annotation);
        Xunit.Assert.Equal("Range: Auto ▾", button.Text); // A5
        unit.SelectedIndex = (unit.SelectedIndex + 1) % 4;
        Xunit.Assert.True(toggle.Checked);
        Bounds(plot, (double)value.Value * factors[unit.SelectedIndex]);
        foreach (var size in new[] { form.Size, form.MinimumSize })
        {
            form.Size = size;
            using var font = new Font(plot.Font, FontStyle.Bold);
            var titleWidth = TextRenderer.MeasureText(plot.Title, font).Width;
            Xunit.Assert.True(plot.HeaderControl!.Left >= 14 + titleWidth);
            Xunit.Assert.True(plot.HeaderControl.Right <= plot.Width);
        }
        // Exercise the real hosted controls with the dropdown open, as well as while hidden.
        button.PerformClick();
        var menu = Field<ToolStripDropDown>(form, "_iqRangeMenu");
        Xunit.Assert.True(menu.Visible && value.ContainsFocus);
        Xunit.Assert.True(value.Visible && unit.Visible && toggle.Visible);
        unit.DroppedDown = true;
        unit.SelectedIndex = 1;
        unit.DroppedDown = false;
        Xunit.Assert.True(menu.Visible);
        value.Value = 2;
        value.UpButton();
        Xunit.Assert.True(menu.Visible);
        Bounds(plot, (double)value.Value * 1e-3);
        button.PerformClick();
        Xunit.Assert.False(menu.Visible);
        button.PerformClick();
        Xunit.Assert.True(menu.Visible);
        menu.Close(ToolStripDropDownCloseReason.Keyboard);
        Xunit.Assert.False(menu.Visible);
    }

    private static void CheckPlotContract()
    {
        using var plot = new PlotView { EqualScale = true, Size = new Size(500, 400) };
        Xunit.Assert.Null(plot.AutomaticExtent);
        plot.FixedExtent = 3;
        foreach (var invalid in new[] { 0, -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Xunit.Assert.Throws<ArgumentOutOfRangeException>(() => plot.FixedExtent = invalid);
            Xunit.Assert.Equal(3, plot.FixedExtent);
        } // A12
        plot.SetData([]);
        Bounds(plot, 3); // A14
        PlotSeries[] series = [new("Data", Color.Blue, [new(1, 2), new(-2, -1)])];
        plot.EqualScale = false;
        plot.SetData(series);
        var before = BoundFields.Select(n => Field<double>(plot, n)).ToArray();
        Xunit.Assert.Null(plot.AutomaticExtent);
        plot.FixedExtent = null;
        plot.SetData(series);
        Xunit.Assert.Equal(before, BoundFields.Select(n => Field<double>(plot, n))); // A13
        using var plain = new Bitmap(plot.Width, plot.Height);
        using var annotated = new Bitmap(plot.Width, plot.Height);
        plot.DrawToBitmap(plain, plot.ClientRectangle);
        plot.Annotation = "x";
        plot.DrawToBitmap(annotated, plot.ClientRectangle);
        var area = Area(plot);
        var changed = 0;
        for (var y = 0; y < plot.Height; y++)
            for (var x = 0; x < plot.Width; x++)
            {
                if (plain.GetPixel(x, y) == annotated.GetPixel(x, y)) continue;
                Xunit.Assert.True(area.Contains(x, y));
                Xunit.Assert.True(x < area.Left + 50 && y < area.Top + 50);
                changed++;
            }
        Xunit.Assert.True(changed > 0); // A15
    }

    private static RectangleF Area(PlotView plot) => (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Near(double expected, double actual) => Xunit.Assert.True(Math.Abs(expected - actual) <= Math.Abs(expected) * 1e-12, $"Expected {expected:R}, got {actual:R}.");
    private static void Bounds(PlotView plot, double extent)
    {
        Near(-extent, Field<double>(plot, "_xMin"));
        Near(extent, Field<double>(plot, "_xMax"));
        Near(-extent, Field<double>(plot, "_yMin"));
        Near(extent, Field<double>(plot, "_yMax"));
    }
}
