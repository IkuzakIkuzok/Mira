using Mira.Controls;
using Mira.Core.Analysis;
using System.Diagnostics;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Observable plot rendering and settings propagation through the analysis windows.</summary>
[Trait("Category", "UI")]
public sealed class PlotSettingsUiTests
{
    private static readonly string[] MainPlots = ["_spectrum", "_phase", "_iq"];
    private static readonly string[] LinkedPlots = ["_phase", "_iq"];

    [Theory]
    [InlineData("SelectionCursor")]
    [InlineData("MeanVector")]
    [InlineData("CovarianceEllipse")]
    [InlineData("HoverRing")]
    [InlineData("WeakPoint")]
    [InlineData("MajorGrid")]
    [InlineData("MinorGrid")]
    [InlineData("AxisBorder")]
    [InlineData("OrderPalette")]
    public Task EveryStyleMemberChangesRendering(string member) => UiThread.RunAsync(() =>
    {
        using var plot = new PlotView
        {
            Size = new(800, 600), CursorX = 3, Vector = (4, 4), ShowCovarianceEllipse = true,
            CovarianceEllipse = [new(2, 2), new(4, 2), new(4, 4), new(2, 4), new(2, 2)]
        };
        PlotPoint[] points = [new(1, 1, Order: 0), new(5, 5, Order: 1), new(2, 3, Weak: true)];
        if (member == "MinorGrid") plot.Vector = null;
        plot.SetData([new("Order", Color.Blue, points, Markers: true, OrderColors: true)], logarithmicX: member == "MinorGrid");
        plot.HighlightPoint(points[0]);
        using var before = Snapshot(plot);
        plot.Style = member switch
        {
            "SelectionCursor" => PlotStyle.Default with { SelectionCursor = Color.Magenta },
            "MeanVector" => PlotStyle.Default with { MeanVector = Color.Magenta },
            "CovarianceEllipse" => PlotStyle.Default with { CovarianceEllipse = Color.Magenta },
            "HoverRing" => PlotStyle.Default with { HoverRing = Color.Magenta },
            "WeakPoint" => PlotStyle.Default with { WeakPoint = Color.Magenta },
            "MajorGrid" => PlotStyle.Default with { MajorGrid = Color.Magenta },
            "MinorGrid" => PlotStyle.Default with { MinorGrid = Color.Magenta },
            "AxisBorder" => PlotStyle.Default with { AxisBorder = Color.Magenta },
            "OrderPalette" => PlotStyle.Default with { OrderPalette = OrderPalette.FromColors([Color.Magenta, Color.Black]) },
            _ => throw new ArgumentException("Unknown style member.", nameof(member))
        };
        using var after = Snapshot(plot);
        Assert.True(Enumerable.Range(0, before.Width).Any(x => Enumerable.Range(0, before.Height)
            .Any(y => before.GetPixel(x, y) != after.GetPixel(x, y))), member + " must affect rendering.");
    });

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    [InlineData(7)]
    public Task FormsAndNeighborhoods(int neighbors) => UiThread.RunAsync(async () =>
    {
        var settings = PlotSettings.Parse("{\"colors\":{\"singleShotRms\":\"#AA0011\",\"coherentAmplitude\":\"#22BB33\",\"longTermMean\":\"#4400CC\",\"clippedMarker\":\"#DD0055\",\"majorGrid\":\"#CC00AA\"}}") with { HoverNeighbors = neighbors };
        using var main = new MainForm(null, settings) { ShowInTaskbar = false };
        main.Show();
        await main.LoadFileAsync(TestEnvironment.SamplePath);
        await Until(() => Field<Button>(main, "_export").Enabled);
        foreach (var name in MainPlots) Assert.Same(settings.Style, Field<PlotView>(main, name).Style);
        Assert.Equal(settings.SingleShotRms, Field<CheckBox>(main, "_rmsVisible").ForeColor);
        Assert.Equal(settings.CoherentAmplitude, Field<CheckBox>(main, "_meanVisible").ForeColor);
        Assert.Equal([settings.SingleShotRms, settings.CoherentAmplitude], Series(Field<PlotView>(main, "_spectrum")).Select(s => s.Color));
        Assert.Contains($"up to {neighbors} preceding and following points", Field<ToolTip>(main, "_tips").GetToolTip(Field<CheckBox>(main, "_trajectory")));
        Field<NumericUpDown>(main, "_block").Value = 10;
        await Until(() => Field<SelectionPlotData>(main, "_selectionPlotData").Selection.BlockSize == 10 && Field<Button>(main, "_export").Enabled);
        var selection = Field<SelectionPlotData>(main, "_selectionPlotData").Selection;
        Assert.True(selection.Points.Count >= 12);
        foreach (var name in LinkedPlots)
        {
            var plot = Field<PlotView>(main, name);
            var center = selection.Points.Count / 2;
            var point = Series(plot)[0].Points.Single(p => ReferenceEquals(p.Tag, selection.Points[center]));
            var area = typeof(PlotView).GetProperty("PlotArea", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(plot);
            var screen = Point.Round((PointF)typeof(PlotView).GetMethod("ToScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plot, [point, area])!);
            typeof(PlotView).GetMethod("OnMouseMove", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(plot, [new MouseEventArgs(MouseButtons.None, 0, screen.X, screen.Y, 0)]);
            var inspected = Field<PlotPoint?>(plot, "_highlight")!.Value.Tag;
            center = selection.Points.ToList().FindIndex(p => ReferenceEquals(p, inspected));
            Assert.InRange(center, neighbors, selection.Points.Count - neighbors - 1);
            foreach (var linked in LinkedPlots)
                Assert.Equal(selection.Points.Skip(center - neighbors).Take(neighbors * 2 + 1).Cast<object>(),
                    Field<IReadOnlyList<PlotPoint>>(Field<PlotView>(main, linked), "_highlightNeighborhood").Select(p => p.Tag));
        }
        Field<Button>(main, "_longTerm").PerformClick();
        var companion = Field<LongTermAnalysisForm>(main, "_longTermWindow");
        await Until(() => Series(Field<PlotView>(companion, "_plot")).Count > 0);
        Assert.Same(settings.Style, Field<PlotView>(companion, "_plot").Style);
        Assert.Equal(settings.LongTermMean, Series(Field<PlotView>(companion, "_plot"))[0].Color);
        await CheckLongTerm(companion, settings);
        using var standalone = new LongTermAnalysisForm(settings);
        await CheckLongTerm(standalone, settings);
    });

    private static async Task CheckLongTerm(LongTermAnalysisForm form, PlotSettings settings)
    {
        await form.BindAsync(LongTermUiTests.Synthetic(200, "settings-clipped"), false);
        Assert.Same(settings.Style, Field<PlotView>(form, "_plot").Style);
        foreach (var mode in new[] { 0, 1 })
        {
            Field<ComboBox>(form, "_mode").SelectedIndex = mode;
            var series = Series(Field<PlotView>(form, "_plot"));
            Assert.Equal(settings.LongTermMean, series[0].Color);
            Assert.Equal(4, series.Count);
            Assert.All(series.Skip(1), s => Assert.Equal(settings.ClippedMarker, s.Color));
        }
    }

    private static Bitmap Snapshot(Control control)
    {
        var image = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(image, control.ClientRectangle);
        return image;
    }
    private static IReadOnlyList<PlotSeries> Series(PlotView plot) => Field<IReadOnlyList<PlotSeries>>(plot, "_series");
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static async Task Until(Func<bool> ready)
    {
        var timer = Stopwatch.StartNew();
        while (!ready()) { if (timer.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException(); await Task.Delay(10); }
    }
}
