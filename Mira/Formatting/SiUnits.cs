using System.Globalization;

namespace Mira.Formatting;

/// <summary>An SI prefix and its base-unit scaling factor.</summary>
/// <param name="Factor">Divide a base-unit value by this factor to obtain the displayed numeric value.</param>
/// <param name="Prefix">Prefix symbol, or an empty string for base units.</param>
internal readonly record struct SiScale(double Factor, string Prefix);

/// <summary>Formats physical quantities without changing their base-unit values.</summary>
internal static class SiUnits
{
    /// <summary>Invariant punctuation with a Unicode minus sign, shared by every axis and readout formatter.</summary>
    internal static readonly NumberFormatInfo NumberFormat = NumberFormatInfo.ReadOnly(new NumberFormatInfo
    {
        NegativeSign = "\u2212",
        NegativeInfinitySymbol = "\u2212Infinity"
    });

    /// <summary>Wraps a base-unit value for allocation-free formatting into interpolation buffers.</summary>
    internal static SiQuantity Quantity(double value, string unit, int significantDigits = 6) => new(value, unit, significantDigits);

    private const int BaseIndex = 10;
    private static readonly SiScale[] Scales =
    [
        new(1e-30, "q"), new(1e-27, "r"), new(1e-24, "y"), new(1e-21, "z"),
        new(1e-18, "a"), new(1e-15, "f"), new(1e-12, "p"), new(1e-9, "n"),
        new(1e-6, "µ"), new(1e-3, "m"), new(1, ""), new(1e3, "k"),
        new(1e6, "M"), new(1e9, "G"), new(1e12, "T"), new(1e15, "P"),
        new(1e18, "E"), new(1e21, "Z"), new(1e24, "Y"), new(1e27, "R"), new(1e30, "Q")
    ];

    /// <summary>Selects a powers-of-1000 SI prefix from a physical magnitude.</summary>
    /// <param name="magnitude">Value in base units; its absolute value determines the scale.</param>
    /// <returns>A scale from quecto through quetta, or base units for zero, non-finite, or out-of-range values.</returns>
    public static SiScale SelectScale(double magnitude) => Scales[ScaleIndex(magnitude)];

    private static int ScaleIndex(double value)
    {
        var magnitude = Math.Abs(value);
        // Outside the prefix range, keep base units and allow scientific notation.
        if (!double.IsFinite(magnitude) || magnitude < 1e-30 || magnitude >= 1e33) return BaseIndex;
        var index = BaseIndex;
        while (index > 0 && magnitude < Scales[index].Factor) index--;
        while (index < Scales.Length - 1 && magnitude >= Scales[index + 1].Factor) index++;
        return index;
    }

    /// <summary>Formats a physical quantity with an SI prefix and culture-independent numeric text.</summary>
    /// <param name="value">Value in base units.</param>
    /// <param name="unit">Base unit symbol, such as V, Hz, or s.</param>
    /// <param name="significantDigits">Requested significant digits, clamped to 1 through 17.</param>
    /// <returns>Numeric text followed by a space and the prefixed unit.</returns>
    public static string Format(double value, ReadOnlySpan<char> unit, int significantDigits = 6)
    {
        var buffer = (stackalloc char[64]);
        return Format(buffer, value, unit, significantDigits).ToString();
    }

    /// <summary>Formats a physical quantity into reusable storage, promoting the prefix when rounding reaches 1000.</summary>
    /// <param name="buffer">Destination for numeric text and unit; insufficient space uses an allocated fallback.</param>
    /// <param name="value">Value in base units.</param>
    /// <param name="unit">Base unit symbol, such as V, Hz, or s.</param>
    /// <param name="significantDigits">Requested significant digits, clamped to 1 through 17.</param>
    /// <returns>Text that may reference the supplied buffer; consume it before overwriting the buffer.</returns>
    /// <remarks>Uses a decimal point and Unicode minus sign independently of the current culture.
    /// Values outside the SI-prefix range retain base units and may use scientific notation.</remarks>
    public static ReadOnlySpan<char> Format(Span<char> buffer, double value, ReadOnlySpan<char> unit, int significantDigits = 6)
    {
        var index = ScaleIndex(value);
        var scale = Scales[index];
        var scaled = value / scale.Factor;
        var number = FormatNumber(buffer, scaled, significantDigits);
        // Promote values that round to 1000 (for example 999.9999 mV to 1 V).
        if (index < Scales.Length - 1 && Math.Abs(scaled) < 1000 &&
            double.TryParse(number, NumberStyles.Float, NumberFormat, out var rounded) && Math.Abs(rounded) >= 1000)
        {
            scale = Scales[index + 1];
            number = FormatNumber(buffer, value / scale.Factor, significantDigits);
        }

        var length = number.Length + 1 + scale.Prefix.Length + unit.Length;
        if (length > buffer.Length) return $"{number} {scale.Prefix}{unit}";
        number.CopyTo(buffer);
        var offset = number.Length;
        buffer[offset++] = ' ';
        scale.Prefix.AsSpan().CopyTo(buffer[offset..]);
        offset += scale.Prefix.Length;
        unit.CopyTo(buffer[offset..]);
        return buffer[..length];
    }

    /// <summary>Formats an unscaled number with invariant decimal punctuation and a Unicode minus sign.</summary>
    /// <param name="buffer">Destination storage; insufficient space uses an allocated fallback.</param>
    /// <param name="value">Numeric value, already scaled by the caller if needed.</param>
    /// <param name="significantDigits">Requested significant digits, clamped to 1 through 17.</param>
    /// <returns>General-format text that may reference the buffer; either sign of zero is rendered as 0.</returns>
    public static ReadOnlySpan<char> FormatNumber(Span<char> buffer, double value, int significantDigits = 6)
    {
        if (value == 0) return "0";

        significantDigits = Math.Clamp(significantDigits, 1, 17);
        var format = (stackalloc char[3]);
        format[0] = 'G';
        significantDigits.TryFormat(format[1..], out var precisionLength, provider: CultureInfo.InvariantCulture);
        var specifier = format[..(precisionLength + 1)];
        if (value.TryFormat(buffer, out var written, specifier, NumberFormat)) return buffer[..written];
        return value.ToString(new(specifier), NumberFormat);
    }

    /// <summary>Formats a scaled linear-axis tick with fixed decimal places, including trailing zeros.</summary>
    /// <param name="buffer">Destination storage; insufficient space uses an allocated fallback.</param>
    /// <param name="value">Value already converted to the axis's shared unit.</param>
    /// <param name="decimalPlaces">Common number of decimal places for the axis, clamped to 0 through 17.</param>
    /// <returns>Invariant text with a Unicode minus sign; either sign of zero is displayed unsigned.</returns>
    public static ReadOnlySpan<char> FormatFixed(Span<char> buffer, double value, int decimalPlaces)
    {
        if (value == 0) value = 0;
        decimalPlaces = Math.Clamp(decimalPlaces, 0, 17);
        Span<char> format = stackalloc char[3];
        format[0] = 'F';
        decimalPlaces.TryFormat(format[1..], out var precisionLength, provider: CultureInfo.InvariantCulture);
        var specifier = format[..(precisionLength + 1)];
        if (value.TryFormat(buffer, out var written, specifier, NumberFormat)) return buffer[..written];
        return value.ToString(new(specifier), NumberFormat);
    }
}
