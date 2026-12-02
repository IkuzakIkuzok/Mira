using Mira.Core.Data;

namespace Mira.Formatting;

/// <summary>Describes nonfatal properties of a loaded source for status and tooltip text.</summary>
/// <remarks>The source exposes only facts (<see cref="WaveformSet.FlaggedCount"/>, <see cref="WaveformSet.HasNonmonotonicTimes"/>);
/// their wording belongs to the UI.</remarks>
internal static class SourceWarnings
{
    /// <summary>Builds the warnings for a source, independently of the active exclusion setting.</summary>
    /// <param name="data">Loaded source.</param>
    /// <returns>Messages in display order; empty when there is nothing to report.</returns>
    internal static IReadOnlyList<string> Describe(WaveformSet data)
    {
        var warnings = new List<string>(2);
        if (data.FlaggedCount > 0)
            warnings.Add($"{data.FlaggedCount:N0} acquisitions contain ADC endpoint values (0 / 255), indicating possible clipping.");
        if (data.HasNonmonotonicTimes)
            warnings.Add("Recording times are not monotonic. Acquisition order follows file order.");
        return warnings;
    }
}
