using Mira.Core.Data;

namespace Mira.Formatting;

/// <summary>Formats mutually exclusive clipping counts consistently across status readouts.</summary>
internal static class ClippingSummary
{
    /// <summary>Includes every source acquisition, regardless of the active exclusion setting.</summary>
    internal static string Format(WaveformSet data) =>
        $"Flagged {data.FlaggedCount:N0} ({CategoryName(ClippingFlags.Lower)}: {data.LowerOnlyFlaggedCount:N0} / " +
        $"{CategoryName(ClippingFlags.Upper)}: {data.UpperOnlyFlaggedCount:N0} / {CategoryName(ClippingFlags.Lower | ClippingFlags.Upper)}: {data.BothFlaggedCount:N0})";

    /// <summary>Names one mutually exclusive endpoint category for summaries, legends, and point details.</summary>
    /// <param name="flags">A flagged combination; <see cref="ClippingFlags.None"/> has no category.</param>
    /// <returns>The shared category label, or the enum text for an unsupported combination.</returns>
    internal static string CategoryName(ClippingFlags flags) => flags switch
    {
        ClippingFlags.Lower => "Lower only",
        ClippingFlags.Upper => "Upper only",
        ClippingFlags.Lower | ClippingFlags.Upper => "Both",
        _ => flags.ToString()
    };
}
