using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Mira;

/// <summary>Pure parsing and formatting of 1-based block-number lists such as <c>1, 3 5-7</c>.</summary>
internal static partial class BlockList
{
    /// <summary>Parses tokens separated by commas and/or whitespace; each token is a number or an inclusive range
    /// joined by a hyphen or en dash.</summary>
    /// <param name="text">User text; empty or separator-only text gives an empty list.</param>
    /// <param name="totalBlocks">Highest valid block number.</param>
    /// <param name="maxCount">Maximum number of distinct blocks.</param>
    /// <param name="blocks">Distinct ascending blocks on success; empty on failure.</param>
    /// <param name="error">Null on success; otherwise the message for the first failing token, checked left to right.</param>
    /// <returns>Whether the whole text is valid.</returns>
    /// <remarks>The count limit is checked while adding, so huge ranges stop early.</remarks>
    internal static bool TryParse(string text, int totalBlocks, int maxCount, out int[] blocks, [NotNullWhen(false)] out string? error)
    {
        blocks = [];
        var selected = new SortedSet<int>();
        foreach (var token in Separator().Split(text).Where(t => t.Length > 0))
        {
            error = AddToken(token, totalBlocks, maxCount, selected);
            if (error is not null) return false;
        }
        blocks = [.. selected];
        error = null;
        return true;
    }

    /// <summary>Formats ascending blocks, collapsing runs of three or more: <c>[1, 2, 3, 5]</c> gives <c>1-3, 5</c>.</summary>
    internal static string Format(IEnumerable<int> blocks)
    {
        var numbers = blocks.ToArray();
        var parts = new List<string>();
        for (var i = 0; i < numbers.Length; i++)
        {
            var end = i;
            while (end + 1 < numbers.Length && numbers[end + 1] == numbers[end] + 1) end++;
            if (end - i >= 2)
            {
                parts.Add($"{numbers[i]}-{numbers[end]}");
                i = end;
            }
            else parts.Add(numbers[i].ToString(CultureInfo.InvariantCulture));
        }
        return string.Join(", ", parts);
    }

    /// <summary>Adds one token's blocks, returning the error message or null.</summary>
    private static string? AddToken(string token, int totalBlocks, int maxCount, SortedSet<int> selected)
    {
        if (!TryParseRange(token, out var first, out var last)) return $"Invalid: {token}";
        if (first > totalBlocks) return $"Block {first:N0} exceeds {totalBlocks:N0} blocks";
        if (last > totalBlocks) return $"Block {last:N0} exceeds {totalBlocks:N0} blocks";
        for (var n = first; ; n++)
        {
            selected.Add(n);
            if (selected.Count > maxCount) return $"At most {maxCount} blocks";
            if (n == last) return null;
        }
    }

    /// <summary>Reads a number or range token; fails for malformed text, overflow, a first number below 1, or a
    /// reversed range.</summary>
    private static bool TryParseRange(string token, out int first, out int last)
    {
        last = 0;
        var match = Token().Match(token);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out first) || first < 1)
        {
            first = 0;
            return false;
        }
        if (!match.Groups[2].Success)
        {
            last = first;
            return true;
        }
        return int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out last) && last >= first;
    }

    /// <summary>Separators between tokens: commas and/or whitespace.</summary>
    [GeneratedRegex(@"[,\s]+")]
    private static partial Regex Separator();

    /// <summary>One token: a number or an inclusive range joined by a hyphen or en dash.</summary>
    [GeneratedRegex(@"^([0-9]+)(?:[-–]([0-9]+))?$")]
    private static partial Regex Token();
}
