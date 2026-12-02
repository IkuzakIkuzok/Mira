using System.Drawing.Imaging;
using System.Numerics;
using System.Reflection;
using Mira.Controls;
using Mira.Core.Analysis;

namespace Mira.UiTests;

internal static class TrajectoryHoverTests
{
    public static void Run(MainForm form, string artifacts)
    {
        var plot = Field<PlotView>(form, "_iq");
        var phase = Field<PlotView>(form, "_phase");
        var phaseAxis = Field<ComboBox>(form, "_phaseAxis");
        var originalPhaseAxis = phaseAxis.SelectedIndex;
        var trajectory = Field<CheckBox>(form, "_trajectory");
        var originalTrajectory = trajectory.Checked;
        var originalSelection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        var originalResult = Field<SpectrumResult>(form, "_result");
        var originalDescription = plot.DescribePoint;
        try
        {
            if (!trajectory.Checked) Call(Field<NumericUpDown>(form, "_frequency"), "ProcessCmdKey", new Message(), Keys.Control | Keys.T);
            Assert(trajectory.Checked && Series(plot).Lines, "Ctrl+T from the frequency editor must enable the I/Q trajectory.");
            Save(plot, artifacts, "iq-trajectory-overview.png");
            Hover(plot, Series(plot).Points[500]);
            var inspected = (PhasePoint)Field<PlotPoint?>(plot, "_highlight")!.Value.Tag!;
            CheckNeighbors(plot, originalSelection.Points, inspected.FirstAcquisition - 1);
            Save(plot, artifacts, "iq-trajectory-hover.png");
            Assert(ReferenceEquals(originalResult, Field<SpectrumResult>(form, "_result")) &&
                ReferenceEquals(originalSelection, Field<SelectionPlotData>(form, "_selectionPlotData").Selection),
                "Hover must not recalculate spectra or change the selected frequency.");
            Call(plot, "OnMouseLeave", EventArgs.Empty);
            AssertClear(plot);

            foreach (var axis in new[] { 0, 1 })
            {
                phaseAxis.SelectedIndex = axis;
                var phasePoint = Series(phase).Points[500];
                CheckLinkedHover(form, phasePoint, originalSelection.Points);
                if (axis == 0) Save(form, artifacts, "phase-iq-linked-hover.png");
                Call(phase, "OnMouseMove", new MouseEventArgs(MouseButtons.None, 0, 0, 0, 0));
                AssertClear(plot);
                CheckLinkedHover(form, phasePoint, originalSelection.Points);
                Call(phase, "OnMouseLeave", EventArgs.Empty);
                AssertClear(plot);
                CheckLinkedHover(form, phasePoint, originalSelection.Points);
                phase.ResetView();
                AssertClear(plot);

                CheckLinkedHover(form, Series(plot).Points[500], originalSelection.Points, fromPhase: false);
                if (axis == 0) Save(form, artifacts, "iq-phase-linked-hover.png");
                Call(plot, "OnMouseLeave", EventArgs.Empty);
                AssertClear(plot);
                AssertClear(phase);

                // Taking over the same point locally must restore its tooltip and send just one notification.
                CheckLinkedHover(form, phasePoint, originalSelection.Points);
                CheckLinkedHover(form, Field<PlotPoint?>(plot, "_highlight")!.Value, originalSelection.Points, fromPhase: false);
                CheckLinkedHover(form, Field<PlotPoint?>(phase, "_highlight")!.Value, originalSelection.Points);
                Call(phase, "OnMouseLeave", EventArgs.Empty);
                AssertClear(plot);
                AssertClear(phase);
            }
            phaseAxis.SelectedIndex = originalPhaseAxis;

            // Unique local points surrounded by a dense context, with more blocks than the display limit.
            const int center = 2500;
            var points = Enumerable.Range(0, 5001).Select(i =>
            {
                var value = Math.Abs(i - center) <= 5 ? new Complex((i - center) * 0.12, 0.3 + (i % 2) * 0.03)
                    : i == 0 ? new Complex(-0.8, 0.7) : i == 5000 ? new Complex(0.8, 0.7) : new Complex(-0.9, -0.8);
                var reliable = i != center + 2;
                return new PhasePoint(i * 3 + 1, i * 3 + (i == 5000 ? 2 : 3), value,
                    reliable ? value.Phase * 180 / Math.PI : null, reliable, null, null)
                    { ElapsedSeconds = Math.Abs(i - center) <= 5 && i != center + 3 ? i : null };
            }).ToArray();
            var synthetic = originalSelection with { Points = points };
            typeof(MainForm).GetField("_selectionPlotData", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, new SelectionPlotData(synthetic));
            Call(form, "RenderSelection");
            Assert(Series(plot).Points.Count == 4000, "Dense I/Q backgrounds must retain the display limit.");
            var centerPoint = Series(plot).Points.Single(p => ReferenceEquals(p.Tag, points[center]));
            var contextPoint = Series(plot).Points[0];
            var phaseContext = Screen(phase, Series(phase).Points[0]);
            using (var overview = Snapshot(plot))
                Assert(Contrast(overview.GetPixel(Screen(plot, contextPoint).X, Screen(plot, contextPoint).Y)) > 100,
                    "Context must use its ordinary color before hover.");
            using (var overview = Snapshot(phase))
                Assert(Contrast(overview.GetPixel(phaseContext.X, phaseContext.Y)) > 100, "Phase context starts at full contrast.");

            plot.DescribePoint = _ => "Same tooltip";
            Hover(plot, centerPoint);
            CheckNeighbors(plot, points, center);
            Assert(Neighborhood(plot).Single(p => ReferenceEquals(p.Tag, points[center + 2])).Weak,
                "Unreliable neighbors must remain gray crosses and retain trajectory gaps.");
            using (var focused = Snapshot(plot))
            {
                var context = Screen(plot, contextPoint);
                var foreground = Screen(plot, centerPoint);
                Assert(Contrast(focused.GetPixel(context.X, context.Y)) < 45, "Unrelated points must fade toward the background.");
                Assert(Contrast(focused.GetPixel(foreground.X, foreground.Y)) > 100, "Focused points must retain strong contrast.");
                focused.Save(Path.Combine(artifacts, "iq-trajectory-decimated-hover.png"), ImageFormat.Png);
            }
            CheckNeighbors(phase, points, center);
            using (var focused = Snapshot(phase))
            {
                var foreground = Screen(phase, Field<PlotPoint?>(phase, "_highlight")!.Value);
                Assert(Contrast(focused.GetPixel(phaseContext.X, phaseContext.Y)) < 45, "Unrelated phase points must fade.");
                Assert(Contrast(focused.GetPixel(foreground.X, foreground.Y)) > 100, "Focused phase points retain strong contrast.");
                focused.Save(Path.Combine(artifacts, "phase-neighborhood-hover.png"), ImageFormat.Png);
            }

            var omitted = Neighborhood(plot).First(p => ((PhasePoint)p.Tag!).ElapsedSeconds.HasValue &&
                !Series(plot).Points.Any(displayed => ReferenceEquals(displayed.Tag, p.Tag)));
            var invalidated = false;
            void onInvalidated(object? _1, InvalidateEventArgs _2) => invalidated = true;
            plot.Invalidated += onInvalidated;
            try { Hover(plot, omitted); }
            finally { plot.Invalidated -= onInvalidated; }
            Assert(ReferenceEquals(Field<PlotPoint?>(plot, "_highlight")!.Value.Tag, omitted.Tag),
                "Neighbors omitted from the background must be inspectable in the overlay.");
            CheckNeighbors(plot, points, (((PhasePoint)omitted.Tag!).FirstAcquisition - 1) / 3);
            Assert(invalidated, "Changing the hovered point must repaint even when tooltip text is unchanged.");

            Call(plot, "OnMouseLeave", EventArgs.Empty);
            plot.DescribePoint = originalDescription;
            phaseAxis.SelectedIndex = 1;
            var sourcePoint = Series(phase).Points.Single(p => ReferenceEquals(p.Tag, omitted.Tag));
            CheckLinkedHover(form, sourcePoint, points);
            Assert(ReferenceEquals(Field<PlotPoint?>(plot, "_highlight")!.Value.Tag, omitted.Tag),
                "Phase points omitted from the I/Q background must still link after elapsed-time filtering.");
            Call(phase, "OnMouseLeave", EventArgs.Empty);
            AssertClear(plot);
            CheckLinkedHover(form, Series(phase).Points.Single(p => ReferenceEquals(p.Tag, points[center + 2])), points);
            Assert(Field<PlotPoint?>(plot, "_highlight")!.Value.Weak, "Linked unreliable points must retain their weak marker.");
            CheckLinkedHover(form, Neighborhood(plot).Single(p => ReferenceEquals(p.Tag, points[center + 3])), points, fromPhase: false);
            AssertClear(phase);
            Assert(ReferenceEquals(Field<PlotPoint?>(plot, "_highlight")!.Value.Tag, points[center + 3]),
                "A missing elapsed coordinate must not clear the originating I/Q highlight.");
            phaseAxis.SelectedIndex = originalPhaseAxis;
            AssertClear(plot);

            Hover(plot, contextPoint);
            CheckNeighbors(plot, points, 0);
            CheckNeighbors(phase, points, 0);
            Hover(plot, Series(plot).Points[^1]);
            CheckNeighbors(plot, points, points.Length - 1);
            CheckNeighbors(phase, points, points.Length - 1);
            Assert(ReferenceEquals(Neighborhood(plot)[^1].Tag, points[^1]), "The final partial block must remain in its original neighborhood.");

            Call(plot, "OnMouseMove", new MouseEventArgs(MouseButtons.None, 0, 0, 0, 0));
            AssertClear(plot);
            Hover(plot, centerPoint);
            Call(plot, "OnMouseLeave", EventArgs.Empty);
            AssertClear(plot);
            using (var restored = Snapshot(plot))
            {
                var context = Screen(plot, contextPoint);
                Assert(Contrast(restored.GetPixel(context.X, context.Y)) > 100, "Leaving the plot must restore full contrast.");
            }

            Hover(plot, centerPoint);
            var location = Screen(plot, centerPoint);
            MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, location.X, location.Y, 120), Keys.None);
            CheckNeighbors(plot, points, center);
            CheckNeighbors(phase, points, center);
            MouseWheelInput.Send(plot, new MouseEventArgs(MouseButtons.None, 0, location.X, location.Y, 120), Keys.Control);
            AssertClear(plot);
            plot.ResetView();
            Hover(plot, centerPoint);
            Call(plot, "OnMouseDown", new MouseEventArgs(MouseButtons.Right, 1, location.X, location.Y, 0));
            AssertClear(plot);
            Call(plot, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, location.X, location.Y, 0));
            Hover(plot, centerPoint);
            Call(plot, "ProcessCmdKey", new Message(), Keys.Control | Keys.T);
            Assert(!trajectory.Checked, "Ctrl+T from the I/Q plot must disable the trajectory.");
            AssertClear(plot);
            Hover(plot, centerPoint);
            CheckNeighbors(plot, points, center);
            Assert(!Series(plot).Lines, "Point-only I/Q mode must not enable trajectory lines on hover.");
        }
        finally
        {
            plot.DescribePoint = originalDescription;
            typeof(MainForm).GetField("_selectionPlotData", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, new SelectionPlotData(originalSelection));
            phaseAxis.SelectedIndex = originalPhaseAxis;
            trajectory.Checked = originalTrajectory;
            Call(form, "RenderSelection");
        }
        AssertClear(plot);
        Console.WriteLine("PASS I/Q hover: original neighbors across decimation, block boundaries, partial blocks, contrast, overlay inspection, unchanged tooltips, point-only mode and hover cleanup.");
        Console.WriteLine("PASS bidirectional hover: neighborhoods and contrast in both plots, acquisition/elapsed axes, filtered and decimated blocks, missing times, unreliable points, silent linked updates, local tooltip takeover and synchronized clearing.");
    }

    private static void CheckLinkedHover(MainForm form, PlotPoint source, IReadOnlyList<PhasePoint> points, bool fromPhase = true)
    {
        var phase = Field<PlotView>(form, "_phase");
        var iq = Field<PlotView>(form, "_iq");
        var origin = fromPhase ? phase : iq;
        var target = fromPhase ? iq : phase;
        var originEvents = 0;
        var targetEvents = 0;
        void onOrigin(object? _) => originEvents++;
        void onTarget(object? _) => targetEvents++;
        origin.PointInspected += onOrigin;
        target.PointInspected += onTarget;
        try { Hover(origin, source); }
        finally { origin.PointInspected -= onOrigin; target.PointInspected -= onTarget; }
        Assert(originEvents <= 1 && targetEvents == 0, "Linked updates must not emit inspection events or feed back to the originating plot.");
        var inspected = (PhasePoint)Field<PlotPoint?>(origin, "_highlight")!.Value.Tag!;
        var linked = Field<PlotPoint?>(iq, "_highlight");
        Assert(linked is { } point && ReferenceEquals(point.Tag, inspected) &&
            point.X == inspected.Coefficient.Real && point.Y == inspected.Coefficient.Imaginary,
            "Both plots must inspect the same original block at its physical I/Q coordinates.");
        var index = (inspected.FirstAcquisition - 1) / points[0].LastAcquisition;
        CheckNeighbors(iq, points, index);
        var elapsed = Field<ComboBox>(form, "_phaseAxis").SelectedIndex == 1;
        if (elapsed && !inspected.ElapsedSeconds.HasValue) AssertClear(phase);
        else
        {
            var phaseHighlight = Field<PlotPoint?>(phase, "_highlight");
            Assert(phaseHighlight is { } phasePoint && ReferenceEquals(phasePoint.Tag, inspected) &&
                phasePoint.X == (elapsed ? inspected.ElapsedSeconds!.Value : inspected.AcquisitionCenter) &&
                phasePoint.Y == (inspected.PhaseDegrees ?? 0) && phasePoint.Weak == !inspected.IsReliable,
                "Linked phase points must use the chosen time axis and preserve phase reliability.");
            CheckNeighbors(phase, points, index, elapsed);
        }
        Assert(Field<ToolTip>(iq, "_tooltip").GetToolTip(iq) == "", "Linked hover must not show an I/Q tooltip.");
        Assert(Field<ToolTip>(phase, "_tooltip").GetToolTip(phase) == (fromPhase ? phase.DescribePoint!(inspected) : ""),
            "Phase tooltips belong only to direct phase inspection, not linked highlights.");
        Assert(Field<Label>(form, "_point").Text == phase.DescribePoint!(inspected),
            "Linked hover must retain the selected block's persistent details.");
        var originHighlight = Field<PlotPoint?>(origin, "_highlight");
        var targetHighlight = Field<PlotPoint?>(target, "_highlight");
        Call(target, "OnMouseLeave", EventArgs.Empty);
        Assert(Field<PlotPoint?>(origin, "_highlight") == originHighlight && Field<PlotPoint?>(target, "_highlight") == targetHighlight,
            "A delayed leave from the linked plot must not clear the active plot's newer inspection.");
    }

    private static void CheckNeighbors(PlotView plot, IReadOnlyList<PhasePoint> points, int index, bool elapsed = false)
    {
        var first = Math.Max(0, index - 5);
        var expected = points.Skip(first).Take(Math.Min(points.Count, index + 6) - first)
            .Where(point => !elapsed || point.ElapsedSeconds.HasValue);
        Assert(Neighborhood(plot).Select(p => p.Tag).SequenceEqual(expected), "Highlight exactly the original preceding and following five blocks.");
    }

    private static IReadOnlyList<PlotPoint> Neighborhood(PlotView plot) => Field<IReadOnlyList<PlotPoint>>(plot, "_highlightNeighborhood");
    private static PlotSeries Series(PlotView plot) => Field<IReadOnlyList<PlotSeries>>(plot, "_series")[0];
    private static int Contrast(Color color) => 255 - Math.Min(color.R, Math.Min(color.G, color.B));
    private static void AssertClear(PlotView plot) => Assert(Field<PlotPoint?>(plot, "_highlight") is null &&
        Neighborhood(plot).Count == 0 && Field<string>(plot, "_lastTip") == "", "Navigation and data replacement must clear stale hover state.");
    private static void Hover(PlotView plot, PlotPoint point)
    {
        var screen = Screen(plot, point);
        Call(plot, "OnMouseMove", new MouseEventArgs(MouseButtons.None, 0, screen.X, screen.Y, 0));
    }
    private static Point Screen(PlotView plot, PlotPoint point)
    {
        var area = typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot)!;
        return Point.Round((PointF)typeof(PlotView).GetMethod("ToScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plot, [point, area])!);
    }
    private static Bitmap Snapshot(Control control)
    {
        var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, control.ClientRectangle);
        return bitmap;
    }
    private static void Save(Control control, string directory, string name)
    {
        using var bitmap = Snapshot(control);
        bitmap.Save(Path.Combine(directory, name), ImageFormat.Png);
    }
    private static void Call(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
