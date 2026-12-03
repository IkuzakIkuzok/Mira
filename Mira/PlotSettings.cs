using Mira.Controls;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mira;

/// <summary>Immutable startup plot colors and hover policy, shared by all analysis windows.</summary>
internal sealed record PlotSettings(
    Color SingleShotRms, Color CoherentAmplitude, Color LongTermMean, Color ClippedMarker,
    PlotStyle Style, int HoverNeighbors)
{
    internal const string FileName = "Mira.settings.json";
    internal const int DefaultHoverNeighbors = 5;
    internal const int MaxHoverNeighbors = 100;

    /// <summary>The original rendering and hover behavior.</summary>
    internal static PlotSettings Default { get; } = new(
        Color.FromArgb(31, 126, 170), Color.FromArgb(220, 126, 47), Color.FromArgb(31, 126, 170),
        Color.FromArgb(210, 91, 28), PlotStyle.Default, DefaultHoverNeighbors);

    /// <summary>Reads optional startup settings, silently retaining defaults for inaccessible or invalid files.</summary>
    /// <remarks>A null path throws ArgumentNullException. No file handle is retained.</remarks>
    internal static PlotSettings Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try { return Parse(File.ReadAllText(path)); }
        catch (IOException) { return Default; }
        catch (UnauthorizedAccessException) { return Default; }
    }

    /// <summary>Applies valid entries independently; malformed JSON or type mismatches reject the whole file.</summary>
    /// <remarks>A null string throws ArgumentNullException; unknown keys are ignored.</remarks>
    internal static PlotSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        PlotSettingsFile? file;
        try { file = JsonSerializer.Deserialize(json, PlotSettingsJsonContext.Default.PlotSettingsFile); }
        catch (JsonException) { return Default; }
        if (file is null) return Default;
        var colors = file.Colors;
        var style = PlotStyle.Default;
        return new(
            ColorOrDefault(colors?.SingleShotRms, Default.SingleShotRms),
            ColorOrDefault(colors?.CoherentAmplitude, Default.CoherentAmplitude),
            ColorOrDefault(colors?.LongTermMean, Default.LongTermMean),
            ColorOrDefault(colors?.ClippedMarker, Default.ClippedMarker),
            new(ColorOrDefault(colors?.SelectionCursor, style.SelectionCursor),
                ColorOrDefault(colors?.MeanVector, style.MeanVector),
                ColorOrDefault(colors?.CovarianceEllipse, style.CovarianceEllipse),
                ColorOrDefault(colors?.HoverRing, style.HoverRing),
                ColorOrDefault(colors?.WeakPoint, style.WeakPoint),
                ColorOrDefault(colors?.MajorGrid, style.MajorGrid),
                ColorOrDefault(colors?.MinorGrid, style.MinorGrid),
                ColorOrDefault(colors?.AxisBorder, style.AxisBorder), PaletteOrDefault(colors?.OrderGradient)),
            file.HoverNeighbors is >= 0 and <= MaxHoverNeighbors ? file.HoverNeighbors.Value : DefaultHoverNeighbors);
    }

    private static Color ColorOrDefault(string? text, Color fallback) => TryColor(text, out var color) ? color : fallback;

    private static bool TryColor(string? text, out Color color)
    {
        color = default;
        if (text is not { Length: 7 } || text[0] != '#') return false;
        foreach (var character in text.AsSpan(1))
            if (!char.IsAsciiHexDigit(character)) return false;
        var rgb = int.Parse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        color = Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        return true;
    }

    private static OrderPalette PaletteOrDefault(string?[]? stops)
    {
        if (stops is not { Length: >= 2 }) return OrderPalette.Default;
        var colors = new Color[stops.Length];
        for (var i = 0; i < stops.Length; i++)
            if (!TryColor(stops[i], out colors[i])) return OrderPalette.Default;
        return OrderPalette.FromColors(colors);
    }
}

/// <summary>Strictly typed root of the optional JSON file.</summary>
internal sealed class PlotSettingsFile
{
    public ColorsFile? Colors { get; set; }
    public int? HoverNeighbors { get; set; }
}

/// <summary>String-valued color entries; validation follows successful deserialization.</summary>
internal sealed class ColorsFile
{
    public string? SingleShotRms { get; set; }
    public string? CoherentAmplitude { get; set; }
    public string? LongTermMean { get; set; }
    public string? ClippedMarker { get; set; }
    public string? SelectionCursor { get; set; }
    public string? MeanVector { get; set; }
    public string? CovarianceEllipse { get; set; }
    public string? HoverRing { get; set; }
    public string? WeakPoint { get; set; }
    public string? MajorGrid { get; set; }
    public string? MinorGrid { get; set; }
    public string? AxisBorder { get; set; }
    public string?[]? OrderGradient { get; set; }
}

/// <summary>AOT-safe JSON metadata with case-sensitive names and strict numeric types.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    PropertyNameCaseInsensitive = false, NumberHandling = JsonNumberHandling.Strict)]
[JsonSerializable(typeof(PlotSettingsFile))]
internal partial class PlotSettingsJsonContext : JsonSerializerContext;
