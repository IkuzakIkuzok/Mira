namespace Mira.Formatting;

/// <summary>A base-unit quantity formatted with culture-independent SI prefixes.</summary>
internal readonly struct SiQuantity(double value, string unit, int significantDigits) : ISpanFormattable
{
    /// <inheritdoc/>
    public override string ToString() => SiUnits.Format(value, unit, significantDigits);

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString();

    /// <inheritdoc/>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        var text = SiUnits.Format(destination, value, unit, significantDigits);
        if (text.Length > destination.Length)
        {
            charsWritten = 0;
            return false;
        }
        charsWritten = text.Length;
        return true;
    }
}
