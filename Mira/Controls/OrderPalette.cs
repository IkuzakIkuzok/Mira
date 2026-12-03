using System.Drawing.Drawing2D;

namespace Mira.Controls;

/// <summary>An immutable acquisition-order gradient with a cached color table and matching legend.</summary>
internal sealed class OrderPalette
{
    // Hue interpolation avoids the gray midpoint of complementary RGB colors.
    // Brightness varies to keep yellow and green visible against the white plot.
    private static readonly (double Hue, double Brightness)[] Stops =
    [
        (0, 0.86), (30, 0.90), (55, 0.80), (125, 0.66), (225, 0.85), (280, 0.78)
    ];
    private readonly Color[] _colors;
    private readonly ColorBlend _legendBlend;

    /// <summary>The original acquisition-order gradient, generated without changing its rounding.</summary>
    internal static OrderPalette Default { get; } = new(CreateColors());

    private OrderPalette(Color[] colors)
    {
        this._colors = colors;
        this._legendBlend = new()
        {
            Colors = colors,
            Positions = [.. Enumerable.Range(0, colors.Length).Select(i => i / (float)(colors.Length - 1))]
        };
    }

    /// <summary>Creates an opaque 256-entry HSV gradient through evenly spaced color stops.</summary>
    /// <remarks>Null throws ArgumentNullException; fewer than two stops throws ArgumentException. Input colors are copied.</remarks>
    internal static OrderPalette FromColors(IReadOnlyList<Color> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (stops.Count < 2) throw new ArgumentException("At least two color stops are required.", nameof(stops));
        var hsv = stops.Select(ToHsv).ToArray();
        var colors = new Color[256];
        for (var i = 0; i < colors.Length; i++)
        {
            var position = i / (double)(colors.Length - 1) * (hsv.Length - 1);
            var index = Math.Min((int)position, hsv.Length - 2);
            var fraction = position - index;
            var (hue, saturation, value) = hsv[index];
            var (nextHue, nextSaturation, nextValue) = hsv[index + 1];
            if (saturation == 0) hue = nextHue;
            if (nextSaturation == 0) nextHue = hue;
            var delta = (nextHue - hue + 360) % 360;
            if (delta > 180) delta -= 360;
            colors[i] = FromHsv((hue + delta * fraction + 360) % 360,
                value + (nextValue - value) * fraction, saturation + (nextSaturation - saturation) * fraction);
        }
        return new(colors);
    }

    private static (double Hue, double Saturation, double Value) ToHsv(Color color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var delta = max - Math.Min(r, Math.Min(g, b));
        var hue = delta == 0 ? 0 : max == r ? 60 * ((g - b) / delta % 6)
            : max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        return ((hue + 360) % 360, max == 0 ? 0 : delta / max, max);
    }

    /// <summary>Maps acquisition order to an opaque color in this palette.</summary>
    /// <param name="order">Normalized order from 0 to 1; out-of-range values are clamped and NaN maps to zero.</param>
    /// <returns>The nearest color in the cached gradient.</returns>
    public Color GetColor(double order)
    {
        if (double.IsNaN(order)) order = 0;
        var index = (int)Math.Round(Math.Clamp(order, 0, 1) * (this._colors.Length - 1));
        return this._colors[index];
    }

    /// <summary>Creates a horizontal legend brush matching the acquisition-order colors.</summary>
    /// <param name="bounds">Nonempty rectangle occupied by the legend.</param>
    /// <returns>A new brush that the caller must dispose.</returns>
    public LinearGradientBrush CreateLegendBrush(RectangleF bounds) =>
        new(bounds, this._colors[0], this._colors[^1], LinearGradientMode.Horizontal) { InterpolationColors = this._legendBlend };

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

    private static Color FromHsv(double hue, double brightness, double saturation = 0.90)
    {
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
