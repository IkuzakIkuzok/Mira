using Mira.Controls;

namespace Mira.UiTests;

/// <summary>Default table compatibility and custom HSV interpolation.</summary>
[Trait("Category", "UI")]
public sealed class OrderPaletteTests
{
    private static readonly int[] DefaultStops = [0xdb1616, 0xe67e17, 0xccbd14, 0x11a81d, 0x1646d9, 0x8b14c7];

    [Fact]
    public void DefaultMatchesOriginalFormula()
    {
        double[] hues = [0, 30, 55, 125, 225, 280];
        double[] values = [0.86, 0.90, 0.80, 0.66, 0.85, 0.78];
        for (var i = 0; i < 256; i++)
        {
            var position = i / 255.0 * 5;
            var segment = Math.Min((int)position, 4);
            var fraction = position - segment;
            var h = hues[segment] + (hues[segment + 1] - hues[segment]) * fraction;
            var v = values[segment] + (values[segment + 1] - values[segment]) * fraction;
            var c = v * 0.9;
            var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
            var m = v - c;
            var channels = (int)(h / 60) switch
            {
                0 => new[] { c, x, 0 },
                1 => [x, c, 0],
                2 => [0, c, x],
                3 => [0, x, c],
                4 => [x, 0, c],
                _ => [c, 0, x]
            };
            Assert.Equal(channels.Select(n => (int)Math.Round((n + m) * 255)), Rgb(OrderPalette.Default.GetColor(i / 255.0)));
        }
        Assert.Equal(0xdb1616, OrderPalette.Default.GetColor(0).ToArgb() & 0xffffff);
        Assert.Equal(0x8b14c7, OrderPalette.Default.GetColor(1).ToArgb() & 0xffffff);
    }

    [Fact]
    public void ShortArcAchromaticAndApproximateDefault()
    {
        var middle = OrderPalette.FromColors([Color.Red, Color.Magenta]).GetColor(0.5);
        Assert.Equal(255, middle.R);
        Assert.Equal(0, middle.G);
        Assert.InRange(middle.B, 1, 254);
        middle = OrderPalette.FromColors([Color.Gray, Color.Red]).GetColor(0.5);
        Assert.Equal(middle.G, middle.B);
        Assert.True(middle.R > middle.G);
        var palette = OrderPalette.FromColors([.. DefaultStops.Select(rgb => Color.FromArgb(unchecked((int)0xff000000) | rgb))]);
        for (var i = 0; i < 256; i++)
            Assert.All(Rgb(palette.GetColor(i / 255.0)).Zip(Rgb(OrderPalette.Default.GetColor(i / 255.0))),
                pair => Assert.InRange(Math.Abs(pair.First - pair.Second), 0, 4));
    }

    [Fact]
    public void EndpointsAlphaCopyClampingAndHalfTurn()
    {
        Color[] stops = [Color.FromArgb(12, 255, 0, 0), Color.Cyan];
        var palette = OrderPalette.FromColors(stops);
        stops[0] = Color.Black;
        Assert.Equal(Color.FromArgb(255, 0, 0), palette.GetColor(double.NaN));
        Assert.Equal(palette.GetColor(0), palette.GetColor(-1));
        Assert.Equal(Color.Cyan.ToArgb(), palette.GetColor(2).ToArgb());
        Assert.Equal(255, palette.GetColor(0.5).G);
        Assert.Equal(0, palette.GetColor(0.5).B);
    }

    private static int[] Rgb(Color color) => [color.R, color.G, color.B];
}
