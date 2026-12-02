using System.Reflection;
using Mira.Controls;
using Mira.Core.Analysis;

namespace Mira.UiTests;

internal static class PlotWheelTests
{
    public static void Run(MainForm form)
    {
        CheckFailureRestoresModifiers();
        var selection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        foreach (var name in new[] { "_spectrum", "_phase", "_iq" })
        {
            var plot = Field<PlotView>(form, name);
            var area = (RectangleF)typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
            var x = (int)(area.Left + area.Width * 0.37);
            var y = (int)(area.Top + area.Height * 0.73);
            var before = Bounds(plot);
            foreach (var modifiers in new[] { Keys.None, Keys.Shift, Keys.Alt })
            {
                MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, x, y, 120), modifiers);
                var expectedBin = selection.Bin + (plot.SelectX && modifiers == Keys.None ? 1 : 0);
                Assert(Field<int>(form, "_bin") == expectedBin, "Only ordinary wheel input over the spectrum may step the selected frequency.");
                MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, x, y, -120), modifiers);
                Assert(Field<int>(form, "_bin") == selection.Bin, "Reverse wheel input must return to the original selected frequency.");
                Assert(Bounds(plot) == before, "Wheel input without Ctrl must leave every viewport unchanged.");
            }
            MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, x, y, 0), Keys.None);
            MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120), Keys.None);
            MouseWheelInput.Send(plot, new HandledMouseEventArgs(MouseButtons.None, 0, x, y, 120) { Handled = true }, Keys.None);
            MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, x, y, 0), Keys.Control);
            MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120), Keys.Control);
            MouseWheelInput.Send(plot, new HandledMouseEventArgs(MouseButtons.None, 0, x, y, 120) { Handled = true }, Keys.Control);
            Assert(Bounds(plot) == before, "Zero, outside-plot and already-handled wheel events must not zoom.");

            var wheel = new HandledMouseEventArgs(MouseButtons.None, 0, x, y, 120);
            MouseWheelInput.Send(plot, wheel, Keys.Control);
            Assert(Field<int>(form, "_bin") == selection.Bin, "Ctrl+wheel and ignored events must not change the selected frequency.");
            var (XMin, XMax, YMin, YMax) = Bounds(plot);
            Assert(wheel.Handled, "Accepted Ctrl+wheel zoom must consume the event.");
            Near((XMax - XMin) / (before.XMax - before.XMin), 0.8);
            Near((YMax - YMin) / (before.YMax - before.YMin), 0.8);
            Near((XMin - before.XMin) / (before.XMax - before.XMin), (x - area.Left) / area.Width * 0.2);
            Near((YMin - before.YMin) / (before.YMax - before.YMin), (area.Bottom - y) / area.Height * 0.2);
            MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, x, y, -120), Keys.Control);
            var restored = Bounds(plot);
            Near((restored.XMin - before.XMin) / (before.XMax - before.XMin), 0);
            Near((restored.XMax - before.XMin) / (before.XMax - before.XMin), 1);
            Near((restored.YMin - before.YMin) / (before.YMax - before.YMin), 0);
            Near((restored.YMax - before.YMin) / (before.YMax - before.YMin), 1);
            if (plot.EqualScale) Near((XMax - XMin) / (YMax - YMin), 1);
            plot.ResetView();
        }
        Assert(Field<int>(form, "_bin") == selection.Bin, "The wheel round trips must restore the original selected frequency.");
        Console.WriteLine("PASS plot wheel: spectrum frequency stepping, Ctrl-only zoom in all plots, both directions, pointer anchor, equal scales and zero/outside/handled events.");
    }

    private static void CheckFailureRestoresModifiers()
    {
        using var control = new Control();
        var original = Control.ModifierKeys;
        var failure = new InvalidOperationException("Injected wheel handler failure.");
        control.MouseWheel += (_, _) => throw failure;
        var error = Xunit.Assert.Throws<TargetInvocationException>(() =>
            MouseWheelInput.Send(control, new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120), Keys.Control | Keys.Shift));
        Assert(ReferenceEquals(error.InnerException, failure), "Wheel handler failures must remain available to the test runner.");
        Assert(Control.ModifierKeys == original, "Wheel handler failures must still restore the original keyboard modifiers.");
    }

    private static (double XMin, double XMax, double YMin, double YMax) Bounds(PlotView plot) =>
        (Field<double>(plot, "_xMin"), Field<double>(plot, "_xMax"), Field<double>(plot, "_yMin"), Field<double>(plot, "_yMax"));
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Near(double actual, double expected) => Assert(Math.Abs(actual - expected) < 1e-7, $"Expected {expected:R}, got {actual:R}.");
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
