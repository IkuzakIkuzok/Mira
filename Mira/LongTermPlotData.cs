using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Formatting;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;

namespace Mira;

/// <summary>Bounded, acquisition-ordered plot geometry for both mean-voltage display modes.</summary>
internal sealed class LongTermPlotData
{
    /// <summary>Above this many points, MaximumPoints/4 acquisition-order buckets each keep first, last, minimum and maximum.</summary>
    /// <remarks>Statistics and the relative reference always use the full population.</remarks>
    private const int MaximumPoints = 4000;
    /// <summary>Full-resolution means and metadata for the current source and exclusion setting.</summary>
    internal LongTermAnalysis Analysis { get; }
    /// <summary>Cached displayed raw means, with original acquisition metadata.</summary>
    internal IReadOnlyList<PlotPoint> Absolute { get; }
    /// <summary>The same acquisitions relative to the included population's overall mean; tags are shared.</summary>
    internal IReadOnlyList<PlotPoint> Relative { get; }
    /// <summary>Cached marker-only series grouped by clipping flags, empty when exclusion is enabled.</summary>
    internal IReadOnlyList<PlotSeries> FlaggedAbsolute { get; }
    /// <summary>The same overlay series in relative mode, sharing the original point tags.</summary>
    internal IReadOnlyList<PlotSeries> FlaggedRelative { get; }

    /// <summary>Retains first/last and voltage extrema per acquisition-order bucket, preserving tags and gap identifiers.</summary>
    /// <remarks>No uniform timestamp spacing or monotonic X ordering is assumed. Both modes share tags and selected acquisitions.</remarks>
    internal LongTermPlotData(LongTermAnalysis analysis, CancellationToken cancellationToken = default)
        : this(analysis, PlotSettings.Default.ClippedMarker, cancellationToken) { }

    /// <summary>Builds immutable geometry and overlays using the supplied clipped-marker color.</summary>
    internal LongTermPlotData(LongTermAnalysis analysis, Color clippedMarkerColor, CancellationToken cancellationToken = default)
    {
        this.Analysis = analysis;
        var indices = SelectDisplayIndices(analysis.Points, cancellationToken);
        var geometry = CreateGeometry(analysis, indices, clippedMarkerColor, cancellationToken);
        this.Absolute = geometry.Absolute;
        this.Relative = geometry.Relative;
        this.FlaggedAbsolute = geometry.FlaggedAbsolute;
        this.FlaggedRelative = geometry.FlaggedRelative;
    }

    /// <summary>Selects original-order endpoints and voltage extrema while keeping the display size bounded.</summary>
    private static List<int> SelectDisplayIndices(IReadOnlyList<MeanVoltagePoint> source, CancellationToken cancellationToken)
    {
        var indices = new List<int>(Math.Min(source.Count, MaximumPoints));
        if (source.Count <= MaximumPoints)
        {
            for (var i = 0; i < source.Count; i++) indices.Add(i);
            return indices;
        }

        const int buckets = MaximumPoints / 4;
        for (var b = 0; b < buckets; b++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = (int)((long)b * source.Count / buckets);
            var end = (int)((long)(b + 1) * source.Count / buckets);
            var (min, max) = FindExtrema(source, first, end, cancellationToken);
            AddInOrder(indices, first, min, max, end - 1);
        }
        return indices;
    }

    /// <summary>Finds the lowest and highest mean voltage in [<paramref name="first"/>, <paramref name="end"/>);
    /// on ties the earliest acquisition wins.</summary>
    private static (int Min, int Max) FindExtrema(IReadOnlyList<MeanVoltagePoint> source, int first, int end,
        CancellationToken cancellationToken)
    {
        var min = first; var max = first;
        for (var i = first + 1; i < end; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (source[i].MeanVoltage < source[min].MeanVoltage) min = i;
            if (source[i].MeanVoltage > source[max].MeanVoltage) max = i;
        }
        return (min, max);
    }

    /// <summary>Adds a bucket's first, minimum, maximum and last indices in acquisition order, each once.</summary>
    private static void AddInOrder(List<int> indices, int first, int min, int max, int last)
    {
        Span<int> chosen = [first, min, max, last];
        chosen.Sort();
        for (var i = 0; i < chosen.Length; i++)
            if (i == 0 || chosen[i] != chosen[i - 1]) indices.Add(chosen[i]);
    }

    /// <summary>Builds both display modes and clipping overlays together, sharing tags without another full-data pass.</summary>
    private static (PlotPoint[] Absolute, PlotPoint[] Relative, IReadOnlyList<PlotSeries> FlaggedAbsolute,
        IReadOnlyList<PlotSeries> FlaggedRelative) CreateGeometry(LongTermAnalysis analysis, List<int> indices,
        Color clippedMarkerColor, CancellationToken cancellationToken)
    {
        var source = analysis.Points;
        var absolute = new PlotPoint[indices.Count];
        var relative = new PlotPoint[indices.Count];
        var flaggedAbsolute = new List<PlotPoint>?[ClippingGroupCount];
        var flaggedRelative = new List<PlotPoint>?[ClippingGroupCount];
        for (var i = 0; i < indices.Count; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            var point = source[indices[i]];
            object tag = point;
            absolute[i] = new(point.ElapsedSeconds, point.MeanVoltage, tag);
            relative[i] = new(point.ElapsedSeconds, analysis.OverallMean is { } reference ? point.MeanVoltage - reference : double.NaN, tag);
            var group = GetClippingGroupIndex(analysis.Data.Waveforms[point.AcquisitionIndex].ClippingFlags);
            if (group >= 0)
            {
                (flaggedAbsolute[group] ??= []).Add(absolute[i]);
                (flaggedRelative[group] ??= []).Add(relative[i]);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return (absolute, relative, CreateOverlays(flaggedAbsolute, clippedMarkerColor), CreateOverlays(flaggedRelative, clippedMarkerColor));
    }

    private const int ClippingGroupCount = 3;

    /// <summary>Maps exact endpoint combinations to shared overlay slots; unflagged or unsupported values have no slot.</summary>
    /// <returns>An index below <see cref="ClippingGroupCount"/>, or -1 when no overlay applies.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetClippingGroupIndex(ClippingFlags flags) => flags switch
    {
        ClippingFlags.Lower => 0,
        ClippingFlags.Upper => 1,
        ClippingFlags.Lower | ClippingFlags.Upper => 2,
        _ => -1
    };

    /// <summary>Uses one configured color and distinct shapes for the three mutually exclusive endpoint categories.</summary>
    private static ReadOnlyCollection<PlotSeries> CreateOverlays(List<PlotPoint>?[] groups, Color clippedMarkerColor)
    {
        List<PlotSeries>? overlays = null;
        Add(ClippingFlags.Lower, MarkerShape.TriangleDown);
        Add(ClippingFlags.Upper, MarkerShape.TriangleUp);
        Add(ClippingFlags.Lower | ClippingFlags.Upper, MarkerShape.Diamond);
        return overlays is null ? [] : overlays.AsReadOnly();

        void Add(ClippingFlags flags, MarkerShape shape)
        {
            var index = GetClippingGroupIndex(flags);
            if (groups[index] is not { } points) return;
            (overlays ??= []).Add(new(ClippingSummary.CategoryName(flags), clippedMarkerColor, points.AsReadOnly(), Lines: false, Markers: true)
            { MarkerShape = shape });
        }
    }

    /// <summary>Rejects connections across exclusions, invalid means or missing timestamps, including omitted display points.</summary>
    internal static bool CanConnect(object? first, object? last) => first is MeanVoltagePoint a && last is MeanVoltagePoint b && a.Segment == b.Segment;
}
