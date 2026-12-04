namespace Mira.Controls;

/// <summary>A tick's drawing coordinate and unscaled physical value.</summary>
/// <param name="Position">Axis coordinate: the physical value on linear axes, or log10 of that value on log axes.</param>
/// <param name="Value">Physical value in base units, used for labels rather than positioning.</param>
internal readonly record struct AxisTick(double Position, double Value);

/// <summary>Labeled major ticks and unlabeled minor grid positions for one axis.</summary>
/// <param name="Major">Major ticks in ascending axis-coordinate order.</param>
/// <param name="Minor">Minor ticks in ascending axis-coordinate order, separated from major ticks.</param>
internal readonly record struct AxisGrid(IReadOnlyList<AxisTick> Major, IReadOnlyList<AxisTick> Minor);

/// <summary>Chooses readable ticks without changing the viewport or the plotted data.</summary>
internal static class AxisTicks
{
    private const double MinimumMinorPixels = 8;

    /// <summary>Creates major ticks and minor grid lines for a viewport.</summary>
    /// <param name="minimum">Lower bound in axis coordinates, already log10-transformed for a log axis.</param>
    /// <param name="maximum">Upper bound in the same coordinate system.</param>
    /// <param name="targetIntervals">Approximate desired number of major intervals, clamped to 2 through 20.</param>
    /// <param name="logarithmic">Whether bounds are exponents and tick values must be converted back to physical units.</param>
    /// <param name="pixelSpan">Axis length in pixels, used to limit minor-grid density.</param>
    /// <returns>Major and minor ticks within the viewport; invalid bounds yield empty lists.</returns>
    public static AxisGrid CreateGrid(double minimum, double maximum, int targetIntervals, bool logarithmic, double pixelSpan)
    {
        var major = Create(minimum, maximum, targetIntervals, logarithmic);
        return new(major, CreateMinor(minimum, maximum, major, logarithmic, pixelSpan));
    }

    /// <summary>Creates linear grids with the same major step and minor subdivision on both axes.</summary>
    /// <param name="xMinimum">Horizontal lower bound in physical units.</param>
    /// <param name="xMaximum">Horizontal upper bound in physical units.</param>
    /// <param name="yMinimum">Vertical lower bound in the same physical units.</param>
    /// <param name="yMaximum">Vertical upper bound in the same physical units.</param>
    /// <param name="targetIntervals">Approximate desired number of major intervals, clamped to 2 through 20.</param>
    /// <param name="pixelSpan">Available pixel length used for both axes' minor-grid spacing.</param>
    /// <returns>Two grids sharing a step even after independent pan offsets; invalid bounds yield empty grids.</returns>
    /// <remarks>Intended for equal physical spans on square plots. The larger span determines the common step.</remarks>
    public static (AxisGrid X, AxisGrid Y) CreateEqualLinear(double xMinimum, double xMaximum,
        double yMinimum, double yMaximum, int targetIntervals, double pixelSpan)
    {
        var span = Math.Max(xMaximum - xMinimum, yMaximum - yMinimum);
        if (!double.IsFinite(xMinimum) || !double.IsFinite(xMaximum) || !double.IsFinite(yMinimum) ||
            !double.IsFinite(yMaximum) || !double.IsFinite(span) || xMaximum <= xMinimum || yMaximum <= yMinimum)
            return (new([], []), new([], []));

        targetIntervals = Math.Clamp(targetIntervals, 2, 20);
        // Choose the step once, independent of the axes' offsets after panning.
        var reference = Linear(0, span, targetIntervals);
        if (reference.Count < 2) return (new([], []), new([], []));
        var step = reference[1];
        var maximumCount = targetIntervals * 4 + 2;
        var xMajor = LinearAtStep(xMinimum, xMaximum, step, maximumCount);
        var yMajor = LinearAtStep(yMinimum, yMaximum, step, maximumCount);
        if (xMajor.Count < 2 || yMajor.Count < 2)
        {
            // Refine both axes together when either viewport contains too few ticks.
            reference = Linear(0, span, targetIntervals * 2);
            if (reference.Count < 2) return (new([], []), new([], []));
            step = reference[1];
            xMajor = LinearAtStep(xMinimum, xMaximum, step, maximumCount);
            yMajor = LinearAtStep(yMinimum, yMaximum, step, maximumCount);
        }

        var divisions = LinearMinorDivisions(step, step / span * pixelSpan);
        if (divisions == 0) return (new(xMajor, []), new(yMajor, []));
        var minorStep = step / divisions;
        var xMinor = FilterMinor(xMinimum, xMaximum, xMajor,
            LinearAtStep(xMinimum, xMaximum, minorStep, maximumCount * divisions), pixelSpan);
        var yMinor = FilterMinor(yMinimum, yMaximum, yMajor,
            LinearAtStep(yMinimum, yMaximum, minorStep, maximumCount * divisions), pixelSpan);
        return (new(xMajor, xMinor), new(yMajor, yMinor));
    }

    private static IReadOnlyList<AxisTick> LinearAtStep(double minimum, double maximum, double step, int maximumCount) =>
        [.. Multiples(minimum, maximum, step, maximumCount).Select(value => new AxisTick(value, value))];

    /// <summary>Chooses round major ticks without expanding or rounding the viewport bounds.</summary>
    /// <param name="minimum">Lower bound in physical units for linear axes or log10 units for log axes.</param>
    /// <param name="maximum">Upper bound in the same coordinate system.</param>
    /// <param name="targetIntervals">Approximate desired interval count, clamped to 2 through 20.</param>
    /// <param name="logarithmic">Whether bounds are log10 coordinates.</param>
    /// <returns>Ascending ticks with physical values, or an empty list for invalid bounds.</returns>
    public static IReadOnlyList<AxisTick> Create(double minimum, double maximum, int targetIntervals, bool logarithmic)
    {
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || maximum <= minimum) return [];
        targetIntervals = Math.Clamp(targetIntervals, 2, 20);
        if (!logarithmic)
            return [.. Linear(minimum, maximum, targetIntervals).Select(value => new AxisTick(value, value))];

        // Bounds on a logarithmic axis are exponents. Wide views use whole decades.
        var span = maximum - minimum;
        var stride = Math.Max(1, Math.Ceiling(span / targetIntervals));
        var decades = Multiples(minimum, maximum, stride, targetIntervals + 2)
            .Select(exponent => new AxisTick(exponent, Math.Pow(10, exponent)))
            .Where(tick => double.IsFinite(tick.Value) && tick.Value > 0).ToArray();
        if (decades.Length >= 2) return decades;

        // Between decades, prefer familiar 1/2/5 positions instead of arbitrary powers.
        var ticks = Logarithmic(minimum, maximum, [1, 2, 5]);
        if (ticks.Count >= 2) return ticks;

        // A tightly zoomed view may contain neither two decades nor two 1/2/5 ticks.
        // Pick round values in physical units, then map them back to exponent space.
        var physicalMinimum = Math.Pow(10, minimum);
        var physicalMaximum = Math.Pow(10, maximum);
        // Allow for the round trip through Log10/Pow at an exact boundary such as 90.
        for (var i = 0; i < 4; i++)
        {
            physicalMinimum = Math.BitDecrement(physicalMinimum);
            physicalMaximum = Math.BitIncrement(physicalMaximum);
        }
        return [.. Linear(physicalMinimum, physicalMaximum, targetIntervals)
            .Where(value => value > 0).Select(value => new AxisTick(Math.Log10(value), value))
            .Where(tick => tick.Position >= Math.BitDecrement(minimum) && tick.Position <= Math.BitIncrement(maximum))];
    }

    /// <summary>Subdivides major intervals while preserving a minimum pixel gap from borders and other grid lines.</summary>
    /// <param name="minimum">Lower viewport bound in axis coordinates.</param>
    /// <param name="maximum">Upper viewport bound in axis coordinates.</param>
    /// <param name="majorTicks">Ascending major ticks generated for the same axis and viewport.</param>
    /// <param name="logarithmic">Whether bounds and tick positions are log10 coordinates.</param>
    /// <param name="pixelSpan">Axis length in pixels.</param>
    /// <returns>Ascending minor ticks, or an empty list when space or major ticks are insufficient.</returns>
    public static IReadOnlyList<AxisTick> CreateMinor(double minimum, double maximum,
        IReadOnlyList<AxisTick> majorTicks, bool logarithmic, double pixelSpan)
    {
        var span = maximum - minimum;
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || !double.IsFinite(span) || span <= 0 ||
            !double.IsFinite(pixelSpan) || pixelSpan < MinimumMinorPixels * 2 || majorTicks.Count < 2) return [];

        var candidates = logarithmic && Logarithmic(minimum, maximum, [1, 2, 5]).Count >= 2
            ? Logarithmic(minimum, maximum, LogMinorMantissas(pixelSpan / span))
            : LinearMinorCandidates(majorTicks, logarithmic, span, pixelSpan);
        return FilterMinor(minimum, maximum, majorTicks, candidates, pixelSpan);
    }

    /// <summary>Keeps familiar log subdivisions as space decreases; the result always includes unlabeled decades.</summary>
    private static double[] LogMinorMantissas(double pixelsPerDecade) =>
        pixelsPerDecade * Math.Log10(10.0 / 9) >= MinimumMinorPixels ? [1, 2, 3, 4, 5, 6, 7, 8, 9] :
        pixelsPerDecade * Math.Log10(2) >= MinimumMinorPixels ? [1, 2, 5] : [1];

    /// <summary>Subdivides round physical values for linear axes and tightly zoomed log axes.</summary>
    /// <returns>Unfiltered candidates, or an empty list when the step is invalid or no subdivision fits.</returns>
    private static List<AxisTick> LinearMinorCandidates(IReadOnlyList<AxisTick> majorTicks, bool logarithmic,
        double span, double pixelSpan)
    {
        var step = majorTicks[1].Value - majorTicks[0].Value;
        if (!double.IsFinite(step) || step <= 0) return [];
        var divisions = LinearMinorDivisions(step, SmallestIntervalPixels(majorTicks, span, pixelSpan));
        if (divisions == 0) return [];

        var candidates = new List<AxisTick>();
        // Include partial intervals at both viewport edges, anchored to the major ticks.
        for (var i = -1; i < majorTicks.Count; i++)
        {
            var start = i < 0 ? majorTicks[0].Value - step : majorTicks[i].Value;
            var end = i + 1 < majorTicks.Count ? majorTicks[i + 1].Value : start + step;
            AddSubdivisions(candidates, start, end, divisions, logarithmic);
        }
        return candidates;
    }

    private static double SmallestIntervalPixels(IReadOnlyList<AxisTick> majorTicks, double span, double pixelSpan)
    {
        var smallest = double.PositiveInfinity;
        for (var i = 1; i < majorTicks.Count; i++)
            smallest = Math.Min(smallest, (majorTicks[i].Position - majorTicks[i - 1].Position) / span * pixelSpan);
        return smallest;
    }

    private static void AddSubdivisions(List<AxisTick> candidates, double start, double end, int divisions, bool logarithmic)
    {
        for (var part = 1; part < divisions; part++)
        {
            var value = start + (end - start) * ((double)part / divisions);
            var position = logarithmic ? Math.Log10(value) : value;
            if (double.IsFinite(value) && double.IsFinite(position)) candidates.Add(new AxisTick(position, value));
        }
    }

    private static int LinearMinorDivisions(double step, double intervalPixels)
    {
        if (!double.IsFinite(intervalPixels) || intervalPixels <= 0) return 0;
        var magnitude = Math.Max(double.Epsilon, Math.Pow(10, Math.Floor(Math.Log10(step))));
        var fraction = step / magnitude;
        var divisions = fraction is >= 1.5 and < 3 ? 4 : 5;
        if (intervalPixels / divisions < MinimumMinorPixels) divisions = 2;
        return intervalPixels / divisions < MinimumMinorPixels ? 0 : divisions;
    }

    /// <summary>Filters a list of minor axis ticks based on their position and the presence of major ticks.</summary>
    /// <param name="minimum">The minimum value of the axis.</param>
    /// <param name="maximum">The maximum value of the axis.</param>
    /// <param name="majorTicks">The list of major axis ticks.</param>
    /// <param name="candidates">The list of candidate minor axis ticks.</param>
    /// <param name="pixelSpan">The total span of the axis in pixels.</param>
    /// <returns>The filtered list of minor axis ticks.</returns>
    private static List<AxisTick> FilterMinor(double minimum, double maximum,
        IReadOnlyList<AxisTick> majorTicks, IReadOnlyList<AxisTick> candidates, double pixelSpan)
    {
        // Ignore subpixel rounding when enforcing the minimum gap on translated axes.
        const double minimumPixels = MinimumMinorPixels - 1e-6;
        var span = maximum - minimum;
        var result = new List<AxisTick>();
        foreach (var tick in candidates)
        {
            var pixel = (tick.Position - minimum) / span * pixelSpan;
            if (pixel < minimumPixels || pixel > pixelSpan - minimumPixels) continue;
            if (majorTicks.Any(major => Math.Abs(tick.Position - major.Position) / span * pixelSpan < minimumPixels)) continue;
            if (result.Count > 0 && (tick.Position - result[^1].Position) / span * pixelSpan < minimumPixels) continue;
            result.Add(tick);
        }
        return result;
    }

    private static List<AxisTick> Logarithmic(double minimum, double maximum, ReadOnlySpan<double> mantissas)
    {
        var ticks = new List<AxisTick>();
        var firstExponent = (int)Math.Clamp(Math.Floor(minimum), -324, 308);
        var lastExponent = (int)Math.Clamp(Math.Ceiling(maximum), -324, 308);
        for (var exponent = firstExponent; exponent <= lastExponent; exponent++)
        {
            foreach (var mantissa in mantissas)
            {
                var position = exponent + Math.Log10(mantissa);
                var value = Math.Pow(10, position);
                if (position >= minimum && position <= maximum && double.IsFinite(value) && value > 0)
                    ticks.Add(new AxisTick(position, value));
            }
        }
        return ticks;
    }

    private static List<double> Linear(double minimum, double maximum, int targetIntervals)
    {
        var rawStep = (maximum - minimum) / targetIntervals;
        if (!double.IsFinite(rawStep) || rawStep <= 0) return [];
        var magnitude = Math.Max(double.Epsilon, Math.Pow(10, Math.Floor(Math.Log10(rawStep))));
        var fraction = rawStep / magnitude;
        var factor = RoundFactor(fraction);
        var ticks = Multiples(minimum, maximum, factor * magnitude, targetIntervals * 2 + 2);
        if (ticks.Count >= 2) return ticks;
        return Multiples(minimum, maximum, SmallerFactor(factor) * magnitude, targetIntervals * 4 + 2);
    }

    /// <summary>Rounds a step mantissa in [1, 10) to 1, 2, 5 or 10 at the geometric midpoints.</summary>
    private static int RoundFactor(double fraction) =>
        fraction < Math.Sqrt(2) ? 1 : fraction < Math.Sqrt(10) ? 2 : fraction < Math.Sqrt(50) ? 5 : 10;

    /// <summary>The next finer round factor, used when the first choice leaves fewer than two ticks.</summary>
    private static double SmallerFactor(int factor) => factor switch
    {
        10 => 5,
        5 => 2,
        2 => 1,
        _ => 0.5,
    };

    private static List<double> Multiples(double minimum, double maximum, double step, int maximumCount)
    {
        if (!double.IsFinite(step) || step <= 0) return [];
        var first = Math.Ceiling(Math.BitDecrement(minimum / step));
        var ticks = new List<double>();
        // Compute each tick from its index, rather than accumulating rounding error.
        for (var i = 0; i <= maximumCount; i++)
        {
            var value = (first + i) * step;
            if (!double.IsFinite(value) || value > Math.BitIncrement(maximum)) break;
            if (value < Math.BitDecrement(minimum) || ticks.Count > 0 && value <= ticks[^1]) continue;
            ticks.Add(value == 0 ? 0 : value);
        }
        return ticks;
    }

    /// <summary>Estimates label precision from adjacent physical values and their spacing.</summary>
    /// <param name="ticks">Major ticks in ascending physical-value order.</param>
    /// <returns>A significant-digit count from 3 through 17; three when fewer than two ticks exist.</returns>
    public static int SignificantDigits(IReadOnlyList<AxisTick> ticks)
    {
        if (ticks.Count < 2) return 3;
        var digits = 3;
        for (var i = 1; i < ticks.Count; i++)
        {
            var magnitude = Math.Max(Math.Abs(ticks[i].Value), Math.Abs(ticks[i - 1].Value));
            var spacing = ticks[i].Value - ticks[i - 1].Value;
            if (magnitude == 0 || spacing <= 0) continue;
            digits = Math.Max(digits, (int)Math.Ceiling(Math.Log10(magnitude) - Math.Log10(spacing)) + 1);
        }
        return Math.Clamp(digits, 3, 17);
    }
}
