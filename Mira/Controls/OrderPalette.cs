using System.Drawing.Drawing2D;

namespace Mira.Controls;

/// <summary>A saturated acquisition-order gradient from red to violet.</summary>
internal static class OrderPalette
{
    // Hue interpolation avoids the gray midpoint of complementary RGB colors.
    // Brightness varies to keep yellow and green visible against the white plot.
    private static readonly (double Hue, double Brightness)[] Stops =
    [
        (0, 0.86), (30, 0.90), (55, 0.80), (125, 0.66), (225, 0.85), (280, 0.78)
    ];
    private static readonly Color[] Colors = CreateColors();
    private static readonly ColorBlend LegendBlend = new()
    {
        Colors = Colors,
        Positions = [.. Enumerable.Range(0, Colors.Length).Select(i => i / (float)(Colors.Length - 1))]
    };

    /// <summary>Maps acquisition order to an opaque color from red through orange, yellow, green, blue, and violet.</summary>
    /// <param name="order">Normalized order from 0 to 1; out-of-range values are clamped and NaN maps to zero.</param>
    /// <returns>The nearest color in the cached gradient.</returns>
    public static Color GetColor(double order)
    {
        if (double.IsNaN(order)) order = 0;
        var index = (int)Math.Round(Math.Clamp(order, 0, 1) * (Colors.Length - 1));
        return Colors[index];
    }

    /// <summary>Creates a horizontal legend brush matching the acquisition-order colors.</summary>
    /// <param name="bounds">Nonempty rectangle occupied by the legend.</param>
    /// <returns>A new brush that the caller must dispose.</returns>
    public static LinearGradientBrush CreateLegendBrush(RectangleF bounds) =>
        new(bounds, Colors[0], Colors[^1], LinearGradientMode.Horizontal) { InterpolationColors = LegendBlend };

    private static Color[] CreateColors()
    {
        var colors = new Color[256];
        for (var i = 0; i < colors.Length; i++)
        {
            var position = i / (double)(colors.Length - 1) * (Stops.Length - 1);
            var index = Math.Min((int)position, Stops.Length - 2);
            var fraction = position - index;
            var (hue, brightness) = Stops[index];
            var (nextHue, nextBrightness) = Stops[index + 1];
            colors[i] = FromHsv(
                hue + (nextHue - hue) * fraction,
                brightness + (nextBrightness - brightness) * fraction);
        }
        return colors;
    }

    private static Color FromHsv(double hue, double brightness)
    {
        const double saturation = 0.90;
        var chroma = brightness * saturation;
        var secondary = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        var offset = brightness - chroma;
        var (r, g, b) = (int)(hue / 60) switch
        {
            0 => (chroma, secondary, 0.0),
            1 => (secondary, chroma, 0.0),
            2 => (0.0, chroma, secondary),
            3 => (0.0, secondary, chroma),
            4 => (secondary, 0.0, chroma),
            _ => (chroma, 0.0, secondary)
        };
        return Color.FromArgb(
            (int)Math.Round((r + offset) * 255),
            (int)Math.Round((g + offset) * 255),
            (int)Math.Round((b + offset) * 255));
    }
}
