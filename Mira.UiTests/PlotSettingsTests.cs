using Mira.Controls;
using System.Text;

namespace Mira.UiTests;

/// <summary>Startup settings contracts, including independent values and whole-file type failures.</summary>
[Trait("Category", "UI")]
public sealed class PlotSettingsTests
{
    private static readonly string[] DefaultColorHex =
        ["1F7EAA", "DC7E2F", "1F7EAA", "D25B1C", "CB662A", "162E41", "596876", "233140", "808080", "E1E8EF", "F2F5F8", "ADBAC5"];

    [Fact]
    public void Defaults()
    {
        var d = PlotSettings.Default;
        Assert.Equal(DefaultColorHex,
            Colors(d).Select(c => (c.ToArgb() & 0xffffff).ToString("X6")));
        Assert.Equal(5, d.HoverNeighbors);
        Assert.Same(OrderPalette.Default, d.Style.OrderPalette);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("{ not json")]
    public void EmptyOrInvalidFile(string json) => Assert.Equal(PlotSettings.Default, PlotSettings.Parse(json));

    [Fact]
    public void MissingLockedAndBomFiles()
    {
        var path = Path.Combine(TestEnvironment.CreateArtifacts(), "plot-settings-" + Guid.NewGuid() + ".json");
        Assert.Equal(PlotSettings.Default, PlotSettings.Load(path));
        File.WriteAllText(path, "{}", Encoding.UTF8);
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal(PlotSettings.Default, PlotSettings.Load(path));
        var keys = new[] { "singleShotRms", "coherentAmplitude", "longTermMean", "clippedMarker", "selectionCursor", "meanVector", "covarianceEllipse", "hoverRing", "weakPoint", "majorGrid", "minorGrid", "axisBorder" };
        File.WriteAllText(path, "{/*comment*/\"colors\":{" + string.Join(",", keys.Select((k, i) => $"\"{k}\":\"#{i + 1:X6}\"")) +
            ",\"orderGradient\":[\"#123456\",\"#ABCDEF\"],},\"hoverNeighbors\":7,}", new UTF8Encoding(true));
        var settings = PlotSettings.Load(path);
        Assert.Equal(Enumerable.Range(1, 12), Colors(settings).Select(c => c.ToArgb() & 0xffffff));
        Assert.Equal(7, settings.HoverNeighbors);
        Assert.Equal(0x123456, settings.Style.OrderPalette.GetColor(0).ToArgb() & 0xffffff);
        Assert.Equal(0xabcdef, settings.Style.OrderPalette.GetColor(1).ToArgb() & 0xffffff);
    }

    [Fact]
    public void PartialCaseUnknownAndDuplicateEntries()
    {
        var expected = PlotSettings.Default with { CoherentAmplitude = Color.FromArgb(1, 2, 3) };
        Assert.Equal(expected, PlotSettings.Parse("{\"colors\":{\"coherentAmplitude\":\"#010203\"}}"));
        Assert.Equal(expected, PlotSettings.Parse("{\"foo\":[],\"colors\":{\"SingleShotRms\":\"#FFFFFF\",\"foo\":true,\"coherentAmplitude\":\"#010203\"}}"));
        Assert.Equal(PlotSettings.Default with { SingleShotRms = Color.FromArgb(1, 2, 3) },
            PlotSettings.Parse("{\"colors\":{\"singleShotRms\":\"#FFFFFF\",\"singleShotRms\":\"#010203\"}}"));
        Assert.Equal(PlotSettings.Default with { HoverNeighbors = 7 }, PlotSettings.Parse("{\"colors\":null,\"hoverNeighbors\":7}"));
        Assert.Equal(PlotSettings.Default, PlotSettings.Parse("{\"colors\":5,\"hoverNeighbors\":7}"));
    }

    [Theory]
    [InlineData("\"#12345\"")]
    [InlineData("\"#1234567\"")]
    [InlineData("\"red\"")]
    [InlineData("\"#GGGGGG\"")]
    [InlineData("\"#1F7EAA80\"")]
    [InlineData("\" #1F7EAA\"")]
    [InlineData("\"\"")]
    [InlineData("null")]
    public void InvalidColorValueIsIndependent(string value) => Assert.Equal(
        PlotSettings.Default with { CoherentAmplitude = Color.FromArgb(1, 2, 3) },
        PlotSettings.Parse("{\"colors\":{\"singleShotRms\":" + value + ",\"coherentAmplitude\":\"#010203\"}}"));

    [Theory]
    [InlineData("123")]
    [InlineData("true")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void ColorTypeErrorRejectsFile(string value) => Assert.Equal(PlotSettings.Default,
        PlotSettings.Parse("{\"colors\":{\"singleShotRms\":" + value + ",\"coherentAmplitude\":\"#010203\"},\"hoverNeighbors\":7}"));

    [Theory]
    [InlineData("0", 0)]
    [InlineData("100", 100)]
    [InlineData("-1", 5)]
    [InlineData("101", 5)]
    [InlineData("null", 5)]
    public void NeighborValues(string value, int expected) => Assert.Equal(
        PlotSettings.Default with { HoverNeighbors = expected, CoherentAmplitude = Color.FromArgb(1, 2, 3) },
        PlotSettings.Parse("{\"colors\":{\"coherentAmplitude\":\"#010203\"},\"hoverNeighbors\":" + value + "}"));

    [Theory]
    [InlineData("2.5")]
    [InlineData("\"5\"")]
    [InlineData("true")]
    [InlineData("3000000000")]
    public void NeighborTypeErrorRejectsFile(string value) => Assert.Equal(PlotSettings.Default,
        PlotSettings.Parse("{\"colors\":{\"coherentAmplitude\":\"#010203\"},\"hoverNeighbors\":" + value + "}"));

    [Theory]
    [InlineData("[]")]
    [InlineData("[\"#FF0000\"]")]
    [InlineData("[\"#FF0000\",\"bad\"]")]
    [InlineData("[\"#FF0000\",null]")]
    public void GradientValueIsIndependent(string value) => Assert.Equal(
        PlotSettings.Default with { CoherentAmplitude = Color.FromArgb(1, 2, 3) },
        PlotSettings.Parse("{\"colors\":{\"coherentAmplitude\":\"#010203\",\"orderGradient\":" + value + "}}"));

    [Theory]
    [InlineData("\"#FF0000\"")]
    [InlineData("[\"#FF0000\",5]")]
    public void GradientTypeErrorRejectsFile(string value) => Assert.Equal(PlotSettings.Default,
        PlotSettings.Parse("{\"colors\":{\"coherentAmplitude\":\"#010203\",\"orderGradient\":" + value + "}}"));

    [Fact]
    public Task NullContracts() => UiThread.RunAsync(() =>
    {
        Assert.Throws<ArgumentNullException>(() => PlotSettings.Parse(null!));
        Assert.Throws<ArgumentNullException>(() => PlotSettings.Load(null!));
        Assert.Throws<ArgumentNullException>(() => OrderPalette.FromColors(null!));
        Assert.Throws<ArgumentException>(() => OrderPalette.FromColors([Color.Red]));
        Assert.Throws<ArgumentNullException>(() => new MainForm(null, null!));
        Assert.Throws<ArgumentNullException>(() => new LongTermAnalysisForm(null!));
        using var plot = new PlotView();
        Assert.Throws<ArgumentNullException>(() => plot.Style = null!);
    });

    private static Color[] Colors(PlotSettings s) => [s.SingleShotRms, s.CoherentAmplitude, s.LongTermMean, s.ClippedMarker,
        s.Style.SelectionCursor, s.Style.MeanVector, s.Style.CovarianceEllipse, s.Style.HoverRing, s.Style.WeakPoint,
        s.Style.MajorGrid, s.Style.MinorGrid, s.Style.AxisBorder];
}
