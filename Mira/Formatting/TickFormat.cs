using System.Diagnostics;
using System.Globalization;

namespace Mira.Formatting;

/// <summary>Formats unitless axis tick values with culture-independent punctuation and superscript exponents.</summary>
/// <remarks>Shares <see cref="SiUnits.NumberFormat"/> so unitless and SI-prefixed ticks use the same minus sign.</remarks>
internal static class TickFormat
{
    /// <summary>Formats a unitless tick with culture-independent punctuation and superscript exponents.</summary>
    /// <param name="buffer">Reusable character storage; insufficient space uses allocated fallback storage.</param>
    /// <param name="value">Physical tick value, not its log10 coordinate.</param>
    /// <param name="logarithmic">Whether to always use scientific notation.</param>
    /// <param name="significantDigits">Positive significant-digit count, normally 3 through 17 from the axis tick generator.</param>
    /// <returns>Text that may reference the buffer; consume it before reusing the buffer.</returns>
    internal static ReadOnlySpan<char> Format(Span<char> buffer, double value, bool logarithmic, int significantDigits)
        => logarithmic ? ExpFormatter(buffer, value, precision: significantDigits - 1) : Tick(buffer, value, significantDigits);

    private static ReadOnlySpan<char> Tick(Span<char> buffer, double value, int significantDigits)
    {
        if (value == 0) return "0";

        if (Math.Abs(value) is < 0.001 or >= 1e3) return ExpFormatter(buffer, value, precision: significantDigits - 1);

        var formatBuffer = (stackalloc char[16]);
        var format = WriteFormat(formatBuffer, 'G', significantDigits);
        // Rounding can also put a general-format value into exponent notation.
        return FormatNumber(buffer, value, format);
    }

    private static ReadOnlySpan<char> ExpFormatter(Span<char> buffer, double value, scoped ReadOnlySpan<char> unnecessaryPrefix = default, int precision = 2)
    {
        var formatBuffer = (stackalloc char[16]);
        var format = WriteFormat(formatBuffer, 'E', precision);
        return FormatNumber(buffer, value, format, unnecessaryPrefix);
    }

    private static ReadOnlySpan<char> FormatNumber(Span<char> buffer, double value, scoped ReadOnlySpan<char> format,
        scoped ReadOnlySpan<char> unnecessaryPrefix = default)
    {
        if (value.TryFormat(buffer, out var len, format, SiUnits.NumberFormat))
            return ExpFormatterInternal(buffer, len, unnecessaryPrefix);

        // Keep the same notation when the caller's buffer is too small.
        // Expanding E-308 to ×10⁻³⁰⁸ needs at most two extra characters for a double.
        var text = value.ToString(new(format), SiUnits.NumberFormat);
        var fallback = new char[text.Length + 2];
        text.AsSpan().CopyTo(fallback);
        return ExpFormatterInternal(fallback, text.Length, unnecessaryPrefix);
    }

    private static ReadOnlySpan<char> WriteFormat(Span<char> buffer, char format, int precision)
    {
        Debug.Assert(format is 'E' or 'G');

        if (precision.TryFormat(buffer[1..], out var len, "D", CultureInfo.InvariantCulture))
        {
            buffer[0] = format;
            return buffer[..(len + 1)];
        }

        return $"{format}{precision}";
    }

    /// <summary>Rewrites an uppercase E exponent as multiplication by ten with Unicode superscript digits.</summary>
    /// <param name="s">Writable storage holding the already-formatted number.</param>
    /// <param name="len">Number of valid characters in the storage.</param>
    /// <param name="unnecessaryPrefix">Optional literal prefix removed from the converted text.</param>
    /// <returns>A slice of the modified storage, or new storage if exponent expansion needs more space.</returns>
    /// <remarks>Input comes from invariant E or G formatting with an explicitly signed exponent, if present.</remarks>
    private static ReadOnlySpan<char> ExpFormatterInternal(Span<char> s, int len, scoped ReadOnlySpan<char> unnecessaryPrefix)
    {
        var expIndex = s[..len].IndexOf('E');
        if (expIndex < 0) return s[..len];

        var exponent = (stackalloc char[len - expIndex - 1]);
        s[(expIndex + 1)..(len)].CopyTo(exponent);  // copy exponent part to separate buffer, as `s` will be modified in-place

        var negativeExponent = exponent[0] is '-' or '\u2212';
        exponent = exponent[1..].TrimStart('0');
        var requiredLength = expIndex + 3 + (negativeExponent ? 1 : 0) + Math.Max(1, exponent.Length);
        if (s.Length < requiredLength)
        {
            var expanded = new char[requiredLength];
            s[..expIndex].CopyTo(expanded);
            s = expanded;
        }

        var index = expIndex;

        s[index++] = '×';
        s[index++] = '1';
        s[index++] = '0';

        if (negativeExponent)
            s[index++] = '⁻';  // U+207B

        if (exponent.Length == 0)
        {
            s[index++] = '⁰';  // U+2070
        }
        else
        {
            // append unicode superscript
            foreach (var c in exponent)
            {
                /*
                 * Superscript of 1, 2, 3 are located in U+00Bx,
                 * whereas the rest in U+207x.
                 */
                s[index++] = c switch
                {
                    '1' => '¹',  // U+00B9
                    '2' => '²',  // U+00B2
                    '3' => '³',  // U+00B3
                    _ => (char)(c + 0x2040)  // U+2070 - U+2079
                };
            }
        }

        s = s[..index];

        if (!unnecessaryPrefix.IsEmpty && s.StartsWith(unnecessaryPrefix, StringComparison.Ordinal))
            s = s[unnecessaryPrefix.Length..];

        return s;
    }
}
