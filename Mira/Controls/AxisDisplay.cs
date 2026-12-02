using Mira.Formatting;

namespace Mira.Controls;

/// <summary>Pairs tick text with its displayed unit while retaining physical tick coordinates.</summary>
internal readonly struct AxisDisplay
{
    /// <summary>Gets labeled major ticks with physical values and axis-coordinate positions.</summary>
    public IReadOnlyList<AxisTick> Ticks { get; }
    /// <summary>Gets unlabeled minor grid positions.</summary>
    public IReadOnlyList<AxisTick> MinorTicks { get; }
    /// <summary>Gets the axis caption, including a shared prefixed unit for a linear physical axis.</summary>
    public string Label { get; }
    private readonly string _unit;
    private readonly bool _logarithmic;
    private readonly SiScale _scale;
    private readonly int _significantDigits;
    private readonly int _decimalPlaces;

    /// <summary>Chooses label precision and the unit presentation for one axis.</summary>
    /// <param name="label">Axis caption without a physical unit suffix.</param>
    /// <param name="unit">Base unit symbol, or an empty string for unscaled numeric labels.</param>
    /// <param name="ticks">Ascending major ticks in physical units and axis coordinates.</param>
    /// <param name="logarithmic">Whether each physical tick receives its own SI prefix and unit.</param>
    /// <param name="magnitude">Representative absolute physical magnitude for the shared linear-axis prefix.</param>
    /// <param name="minorTicks">Optional unlabeled grid positions.</param>
    public AxisDisplay(string label, string unit, IReadOnlyList<AxisTick> ticks, bool logarithmic, double magnitude,
        IReadOnlyList<AxisTick>? minorTicks = null)
    {
        this.Ticks = ticks;
        this.MinorTicks = minorTicks ?? [];
        this._unit = unit;
        this._logarithmic = logarithmic;
        this._scale = SiUnits.SelectScale(magnitude);
        this._significantDigits = AxisTicks.SignificantDigits(ticks);
        this._decimalPlaces = logarithmic ? -1 : DecimalPlaces(ticks, string.IsNullOrEmpty(unit) ? 1 : this._scale.Factor);
        this.Label = string.IsNullOrEmpty(unit) || logarithmic ? label : $"{label} / {this._scale.Prefix}{unit}";
    }

    /// <summary>Formats a physical tick value using this axis's precision and unit convention.</summary>
    /// <param name="buffer">Caller-owned character storage; small buffers use an allocated fallback.</param>
    /// <param name="value">Tick value in base physical units, not its log10 position.</param>
    /// <returns>Formatted text that may reference the buffer; consume it before reusing that buffer.</returns>
    public ReadOnlySpan<char> FormatTick(Span<char> buffer, double value)
    {
        if (this._decimalPlaces >= 0)
            return SiUnits.FormatFixed(buffer, string.IsNullOrEmpty(this._unit) ? value : value / this._scale.Factor, this._decimalPlaces);
        if (string.IsNullOrEmpty(this._unit))
            return TickFormat.Format(buffer, value, this._logarithmic, this._significantDigits);
        if (this._logarithmic)
            return SiUnits.Format(buffer, value, this._unit, this._significantDigits);
        return SiUnits.FormatNumber(buffer, value / this._scale.Factor, this._significantDigits);
    }

    /// <summary>Chooses common decimal places from the displayed spacing of round linear ticks.</summary>
    /// <remarks>Returns -1 when fixed notation would produce impractically long labels; the existing scientific fallback then applies.</remarks>
    private static int DecimalPlaces(IReadOnlyList<AxisTick> ticks, double scale)
    {
        if (ticks.Count < 2) return -1;
        var spacing = double.PositiveInfinity;
        var magnitude = 0.0;
        for (var i = 0; i < ticks.Count; i++)
        {
            magnitude = Math.Max(magnitude, Math.Abs(ticks[i].Value / scale));
            if (i > 0) spacing = Math.Min(spacing, (ticks[i].Value - ticks[i - 1].Value) / scale);
        }
        if (!double.IsFinite(spacing) || spacing <= 0 || !double.IsFinite(magnitude) || magnitude >= 1e15) return -1;
        // Generated steps are 1, 2 or 5 times a power of ten. Ignore subtraction/scale roundoff at decade boundaries.
        var places = Math.Max(0, -Math.Floor(Math.Log10(spacing) + 1e-9));
        return places <= 17 ? (int)places : -1;
    }
}
