using Mira.Controls;
using Mira.Core.Analysis;
using System.Numerics;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Phase-axis mapping of a single block, including the elapsed-time precondition.</summary>
[Trait("Category", "UI")]
public sealed class PhasePlotPointTests
{
    [Fact]
    public void MissingElapsedTimeThrowsOnlyInElapsedMode()
    {
        var block = new PhasePoint(10, 12, Complex.One, 30, true, null, null)
        {
            BlockIndex = 3,
            TotalBlocks = 5
        };
        PhasePoint[] points = [block];

        var error = Assert.Throws<InvalidOperationException>(() => SelectionPlotData.PhasePlotPoint(points, 0, elapsed: true));
        Assert.Equal("Block 4 has no elapsed time; elapsed mode requires one.", error.Message);
        Assert.Equal(new PlotPoint(block.AcquisitionCenter, 30, block, false, 0.75),
            SelectionPlotData.PhasePlotPoint(points, 0, elapsed: false));
    }
}

internal static class SelectionPlotDataTests
{
    public static void Run()
    {
        foreach (var count in new[] { 0, 1, 2, 3999, 4000, 4001, 10001 })
            foreach (var timePattern in new[] { 0, 1, 2 })
            {
                var selection = MakeSelection(count, timePattern);
                var cache = new SelectionPlotData(selection);
                Assert(ReferenceEquals(cache.Selection, selection), "Display caching must retain the complete selection for hover and export.");
                Assert(cache.WeakCount == selection.Points.Count(p => !p.IsReliable), "Weak count must include undisplayed blocks.");
                Assert(cache.TimedCount == selection.Points.Count(p => p.ElapsedSeconds.HasValue), "Elapsed count must include every available timestamp.");
                Assert(cache.HasReliableTimedPoint == selection.Points.Any(p => p.IsReliable && p.ElapsedSeconds.HasValue), "Elapsed reliability must use all eligible blocks.");
                Assert(cache.Covariance.Blocks == count && cache.Covariance.ExcludedBlocks == 0,
                    "Covariance must include every finite block regardless of decimation, phase reliability or missing timestamps.");
                Assert(cache.Covariance == IqCovariance.Analyze(selection.Points), "Cached covariance must use the complete current block set.");
                CheckPoints(selection, cache.IqPoints, phase: false, elapsed: false);
                CheckPoints(selection, cache.PhasePoints(false), phase: true, elapsed: false);
                CheckPoints(selection, cache.PhasePoints(true), phase: true, elapsed: true);
                Assert(ReferenceEquals(cache.PhasePoints(false), cache.PhasePoints(false)) &&
                    ReferenceEquals(cache.PhasePoints(true), cache.PhasePoints(true)), "Each phase axis must reuse its point array.");
            }

        var large = MakeSelection(100000, 1);
        foreach (var elapsed in new[] { false, true })
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var cache = new SelectionPlotData(large);
            cache.PhasePoints(elapsed);
            Assert(GC.GetAllocatedBytesForCurrentThread() - before < 350000, "Display preparation must allocate by displayed count, not total block count.");
            Assert(cache.Covariance.Blocks == large.Points.Count, "Even large clouds must use every block for covariance.");
            var first = cache.PhasePoints(elapsed);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) cache.PhasePoints(elapsed);
            Assert(GC.GetAllocatedBytesForCurrentThread() == before, "Reusing a phase axis must not allocate.");
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            ExpectCanceled(() => _ = new SelectionPlotData(large, cancellation.Token), cancellation.Token);
            ExpectCanceled(() => cache.PhasePoints(!elapsed, cancellation.Token), cancellation.Token);
            Assert(ReferenceEquals(first, cache.PhasePoints(elapsed)), "Cancellation must preserve already prepared points.");
        }
        Console.WriteLine("PASS selection plot cache: exact decimation, missing timestamps, weak counts, original tags/colors, bounded allocations, axis reuse and cancellation.");
    }

    public static void CheckForm(MainForm form)
    {
        var selection = Field<SelectionPlotData>(form, "_selectionPlotData").Selection;
        var cache = Field<SelectionPlotData>(form, "_selectionPlotData");
        Assert(ReferenceEquals(cache.Selection, selection), "The published cache must belong to the current completed selection.");
        var phase = Field<PlotView>(form, "_phase");
        var iq = Field<PlotView>(form, "_iq");
        var trajectory = Field<CheckBox>(form, "_trajectory");
        var axis = Field<ComboBox>(form, "_phaseAxis");
        var originalAxis = axis.SelectedIndex;
        var originalTrajectory = trajectory.Checked;
        var originalPhasePoints = Series(phase).Points;
        var originalIqPoints = Series(iq).Points;
        trajectory.Checked = !originalTrajectory;
        trajectory.Checked = originalTrajectory;
        Assert(ReferenceEquals(originalPhasePoints, Series(phase).Points) && ReferenceEquals(originalIqPoints, Series(iq).Points),
            "Trajectory changes must reuse both plots' point arrays.");
        axis.SelectedIndex = 1 - originalAxis;
        var otherPhasePoints = Series(phase).Points;
        axis.SelectedIndex = originalAxis;
        Assert(ReferenceEquals(originalPhasePoints, Series(phase).Points), "Returning to a phase axis must reuse its cached data.");
        axis.SelectedIndex = 1 - originalAxis;
        Assert(ReferenceEquals(otherPhasePoints, Series(phase).Points), "The alternate phase axis must be cached after first use.");
        axis.SelectedIndex = originalAxis;
        Assert(ReferenceEquals(cache, Field<SelectionPlotData>(form, "_selectionPlotData")), "Display controls must not rebuild the selection cache.");
    }

    private static FrequencySelection MakeSelection(int count, int timePattern)
    {
        var points = Enumerable.Range(0, count).Select(i => new PhasePoint(i * 3 + 1, i * 3 + (i == count - 1 ? 2 : 3),
            new Complex(i * 0.01, -i * 0.02), i % 17 == 0 ? null : i * 12.0, i % 17 != 0, null, null)
        {
            ElapsedSeconds = timePattern == 2 || timePattern == 1 && i % 3 == 0 ? null : (i % 2 == 0 ? -i : i) * 0.1
        }).ToArray();
        return new FrequencySelection(1, 10, 1, Complex.One, 1, 0.01, points);
    }

    private static void CheckPoints(FrequencySelection selection, IReadOnlyList<PlotPoint> actual, bool phase, bool elapsed)
    {
        var eligible = Enumerable.Range(0, selection.Points.Count)
            .Where(i => !elapsed || selection.Points[i].ElapsedSeconds.HasValue).ToArray();
        var expectedCount = Math.Min(4000, eligible.Length);
        Assert(actual.Count == expectedCount, "Plots must retain the original 4000-point display limit.");
        for (var i = 0; i < expectedCount; i++)
        {
            var originalIndex = eligible[eligible.Length <= 4000 ? i : (int)((long)i * (eligible.Length - 1) / 3999)];
            var block = selection.Points[originalIndex];
            var expectedX = phase ? elapsed ? block.ElapsedSeconds!.Value : block.AcquisitionCenter : block.Coefficient.Real;
            var expectedY = phase ? block.PhaseDegrees ?? 0 : block.Coefficient.Imaginary;
            Assert(actual[i] == new PlotPoint(expectedX, expectedY, block, !block.IsReliable, originalIndex / (double)Math.Max(1, selection.Points.Count - 1)),
                "Decimation must preserve exact coordinates, original tags, weak markers and colors, including endpoint and partial blocks.");
        }
    }

    private static void ExpectCanceled(Action action, CancellationToken token)
    {
        try { action(); }
        catch (OperationCanceledException ex) when (ex.CancellationToken == token) { return; }
        throw new Exception("Display preparation must honor the selection cancellation token.");
    }

    private static PlotSeries Series(PlotView plot) => Field<IReadOnlyList<PlotSeries>>(plot, "_series")[0];
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
