using Mira.Controls;
using Mira.Core.Analysis;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Controls UI continuation order after real background work completes, without changing production scheduling.</summary>
internal static class SelectionOrderingTests
{
    public static async Task RunAsync(MainForm form)
    {
        var result = Field<SpectrumResult>(form, "_result");
        var originalBin = Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin;
        var select = typeof(MainForm).GetMethod("SelectFrequency", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Action<double>>(form);
        var update = typeof(MainForm).GetMethod("UpdateSelectionAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<Task>>(form);
        var timer = Field<System.Windows.Forms.Timer>(form, "_selectionTimer");
        var a = (originalBin + 1) % result.Frequencies.Count;
        var b = (originalBin + 2) % result.Frequencies.Count;

        void Request(int bin)
        {
            select(result.Frequencies[bin]);
            // Exercise QueueSelection, but drive its timer callback explicitly to control completion order.
            timer.Stop();
        }

        // A has finished computing before B is requested, but is still waiting to publish on the UI thread.
        Request(a);
        var old = StartHeld(update);
        await old.Ready;
        var previous = Snapshot(form);
        Request(b);
        await old.FinishAsync();
        AssertPublished(form, previous);
        Assert(Field<int>(form, "_bin") == b && Field<PlotView>(form, "_spectrum").CursorX == result.Frequencies[b],
            "A completed old worker must not move the latest requested frequency or cursor.");
        Assert(!Field<Button>(form, "_export").Enabled, "A discarded result must not enable export while the new request is pending.");
        await update();
        Assert(Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == b, "The latest queued request must still complete.");

        // A -> B -> A also rejects the first A: equality of the frequency alone does not make an old operation current.
        Request(a);
        var firstA = StartHeld(update);
        await firstA.Ready;
        Request(b);
        var middleB = StartHeld(update);
        await middleB.Ready;
        Request(a);
        var lastA = StartHeld(update);
        await lastA.Ready;
        var newestOperation = Field<CancellationTokenSource?>(form, "_selectionOperation");

        await middleB.FinishAsync();
        Assert(ReferenceEquals(newestOperation, Field<CancellationTokenSource?>(form, "_selectionOperation")),
            "An older finally block must not clear the latest operation's cancellation source.");
        await lastA.FinishAsync();
        var latest = Snapshot(form);
        var summary = Field<Label>(form, "_summary").Text;
        Assert(latest.Selection.Bin == a && Field<Button>(form, "_export").Enabled, "The newest result must be published with export enabled.");
        await firstA.FinishAsync();
        AssertPublished(form, latest);
        Assert(Field<Label>(form, "_summary").Text == summary && Field<Button>(form, "_export").Enabled,
            "A late old result must not replace the summary or export state.");

        Request(originalBin);
        await update();
        Assert(Field<SelectionPlotData>(form, "_selectionPlotData").Selection.Bin == originalBin, "Restore the original selection after the ordering test.");
        var deferred = new[] { old, firstA, middleB, lastA }.Count(update => update.Context.Ready.IsCompleted);
        Console.WriteLine($"PASS selection ordering: completed-but-unpublished cancellation, pending requests, A-B-A changes, reversed completion order, cache/plot consistency and cancellation-source ownership ({deferred} deferred continuations).");
    }

    internal static HeldUpdate StartHeld(Func<Task> update)
    {
        var context = new HeldContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try { return new HeldUpdate(context, update()); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    internal sealed record HeldUpdate(HeldContext Context, Task Task)
    {
        // If the worker finishes before await is reached, publication is synchronous and there is nothing to hold.
        internal Task Ready => System.Threading.Tasks.Task.WhenAny(this.Task, this.Context.Ready).WaitAsync(TimeSpan.FromSeconds(15));
        internal async Task FinishAsync()
        {
            if (!this.Task.IsCompleted) this.Context.Release();
            await this.Task;
        }
    }

    internal sealed class HeldContext : SynchronizationContext
    {
        private readonly TaskCompletionSource<(SendOrPostCallback Callback, object? State)> _posted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task Ready => this._posted.Task;
        public override void Post(SendOrPostCallback callback, object? state) => this._posted.SetResult((callback, state));
        internal void Release()
        {
            var (callback, state) = this._posted.Task.GetAwaiter().GetResult();
            callback(state);
        }
    }

    private sealed record Published(FrequencySelection Selection, SelectionPlotData Cache, PlotSeries Phase, PlotSeries Iq,
        IReadOnlyList<PlotPoint> Ellipse, IqCovariance Statistics);
    private static Published Snapshot(MainForm form) => new(Field<SelectionPlotData>(form, "_selectionPlotData").Selection, Field<SelectionPlotData>(form, "_selectionPlotData"),
        Series(Field<PlotView>(form, "_phase")), Series(Field<PlotView>(form, "_iq")),
        Field<PlotView>(form, "_iq").CovarianceEllipse, Field<IqCovariance>(Field<IqStatisticsView>(form, "_iqStatistics"), "_statistics"));
    private static void AssertPublished(MainForm form, Published expected)
    {
        var actual = Snapshot(form);
        Assert(ReferenceEquals(actual.Selection, expected.Selection) && ReferenceEquals(actual.Cache, expected.Cache) &&
            ReferenceEquals(actual.Phase, expected.Phase) && ReferenceEquals(actual.Iq, expected.Iq) &&
            ReferenceEquals(actual.Ellipse, expected.Ellipse) && ReferenceEquals(actual.Statistics, expected.Statistics),
            "A canceled continuation must not publish its selection, cache or either plot.");
    }
    private static PlotSeries Series(PlotView plot) => Field<IReadOnlyList<PlotSeries>>(plot, "_series")[0];
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
