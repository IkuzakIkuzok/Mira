using Mira.Core.Analysis;
using Mira.Core.Data;
using System.Reflection;

namespace Mira.UiTests;

[Trait("Category", "UI")]
public sealed class SelectionSummaryTests
{
    [Fact]
    public Task EmptyBlocksSummaryChangesOnce() => UiThread.RunAsync(() =>
    {
        using var form = new MainForm();
        var result = CreateResult().WithClippedExclusion(true);
        var selection = result.Select(0, 1, false);
        Assert.True(selection.TotalBlocks > selection.Points.Count);
        Assert.True(selection.IsDefined);
        Set(form, "_selectionPlotData", new SelectionPlotData(selection));
        var summary = Field<Label>(form, "_summary");
        var changes = 0;
        summary.TextChanged += (_, _) => changes++;
        Call(form, "RenderSelection");
        Assert.Equal(1, changes);
        Assert.Contains("Empty blocks: 1", summary.Text);
    });

    [Fact]
    public Task PendingPopulationSummaryChangesOnce() => UiThread.RunAsync(() =>
    {
        using var population = new CancellationTokenSource();
        using var form = new MainForm();
        Set(form, "_result", CreateResult());
        Set(form, "_populationOperation", population);
        var summary = Field<Label>(form, "_summary");
        var changes = 0;
        summary.TextChanged += (_, _) => changes++;
        Call(form, "QueueSelection");
        Assert.Equal(1, changes);
        Assert.Contains("Updating included acquisitions…", summary.Text);
    });

    private static SpectrumResult CreateResult() => SpectrumAnalyzer.Analyze(
        new WaveformSet("summary", [
            new(new double[] { 1, 2, 3, 4 }, null) { ClippingFlags = ClippingFlags.Lower },
            new(new double[] { 2, 3, 4, 5 }, null)], 0.1, 0),
        new AnalysisSettings(WindowFunction.Rectangular, Preprocessing.None));

    private static T Field<T>(object target, string name) => (T)typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Set(object target, string name, object value) => typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
    private static void Call(object target, string name) => typeof(MainForm).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, null);
}
