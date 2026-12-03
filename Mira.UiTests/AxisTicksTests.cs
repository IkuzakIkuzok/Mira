using Mira.Controls;
using Mira.Formatting;

namespace Mira.UiTests;

internal static class AxisTicksTests
{
    public static void Run()
    {
        CheckValues(AxisTicks.Create(3, 103, 5, false), [20, 40, 60, 80, 100]);
        CheckValues(AxisTicks.Create(123, 687, 5, false), [200, 300, 400, 500, 600]);
        CheckValues(AxisTicks.Create(-0.33, 0.31, 6, false), [-0.3, -0.2, -0.1, 0, 0.1, 0.2, 0.3]);
        CheckValues(AxisTicks.Create(0, 0.3, 3, false), [0, 0.1, 0.2, 0.3]);
        CheckValues(AxisTicks.Create(-3.3e-12, 3.1e-12, 6, false), [-3e-12, -2e-12, -1e-12, 0, 1e-12, 2e-12, 3e-12]);
        CheckValues(AxisTicks.Create(-0.023, 0.023, 2, false), [-0.02, 0, 0.02]);
        CheckValues(AxisTicks.Create(-0.00366, 0.00366, 2, false), [-0.002, 0, 0.002]);
        CheckValues(AxisTicks.Create(0.94, 4.16, 6, true), [10, 100, 1000, 10000]);
        CheckValues(AxisTicks.Create(-7.2, -1.8, 4, true), [1e-6, 1e-4, 1e-2]);
        CheckValues(AxisTicks.Create(Math.Log10(0.0158), Math.Log10(0.158), 6, true), [0.02, 0.05, 0.1]);
        CheckValues(AxisTicks.Create(Math.Log10(70), Math.Log10(90), 4, true), [70, 75, 80, 85, 90]);
        Assert(AxisTicks.Create(1, 1, 4, false).Count == 0, "Degenerate bounds must not produce ticks.");
        Assert(AxisTicks.Create(double.NaN, 10, 4, false).Count == 0, "Non-finite bounds must not produce ticks.");
        Assert(AxisTicks.Create(1e100, 2e100, 4, true).Count == 0, "Out-of-range log bounds must return promptly without invalid ticks.");

        foreach (var logarithmic in new[] { false, true })
        {
            var minimum = logarithmic ? Math.Log10(1000) : 1000;
            var maximum = logarithmic ? Math.Log10(1000.001) : 1000.001;
            var ticks = AxisTicks.Create(minimum, maximum, 5, logarithmic);
            var labels = Labels(ticks, logarithmic);
            Assert(labels.Length >= 2 && labels.Distinct().Count() == labels.Length, "Deep zoom must not collapse nearby tick labels to the same text.");
        }
        var negative = Labels(AxisTicks.Create(-0.33, 0.31, 6, false), false);
        Assert(negative[0].StartsWith('\u2212') && negative.Contains("0"), "Preserve the typographic minus and unsigned zero.");
        var powers = Labels(AxisTicks.Create(-3, -1, 3, true), true);
        Assert(powers.SequenceEqual(["1.00×10⁻³", "1.00×10⁻²", "1.00×10⁻¹"]), "Log labels must show physical values using superscript exponents.");
        Assert(AxisTicks.SignificantDigits(AxisTicks.Create(-12, 0, 4, true)) == 3, "Widely spaced log ticks must not add unnecessary mantissa digits.");

        foreach (var logarithmic in new[] { false, true })
            foreach (var range in new[] { (-3.31, 0.73), (-0.0229, 0.0229), (43.3, 1327.7), (0.00102, 0.00191), (1e-300, 8e-300), (1e300, 8e300) })
            {
                if (logarithmic && range.Item1 <= 0) continue;
                var min = logarithmic ? Math.Log10(range.Item1) : range.Item1;
                var max = logarithmic ? Math.Log10(range.Item2) : range.Item2;
                var ticks = AxisTicks.Create(min, max, 4, logarithmic);
                Assert(ticks.Count is >= 2 and <= 10, "A usable viewport must have a bounded number of readable ticks.");
                for (var i = 0; i < ticks.Count; i++)
                {
                    var tick = ticks[i];
                    Assert(double.IsFinite(tick.Value) && double.IsFinite(tick.Position), "Tick values must be finite.");
                    Assert(tick.Position >= Math.BitDecrement(min) && tick.Position <= Math.BitIncrement(max), "Ticks must stay within the viewport.");
                    if (i > 0) Assert(tick.Position > ticks[i - 1].Position, "Ticks must be strictly increasing.");
                }
            }
        CheckMinorTicks();
        Console.WriteLine("PASS ticks: round linear intervals, negative/sub-hertz ranges, log decades, narrow log zoom, precise labels, superscripts, minor grids and bounded generation.");
    }

    private static void CheckMinorTicks()
    {
        static IReadOnlyList<AxisTick> Minor(double min, double max, int intervals, bool log, double pixels) =>
            AxisTicks.CreateMinor(min, max, AxisTicks.Create(min, max, intervals, log), log, pixels);

        CheckValues(Minor(0, 10, 5, false, 1000),
            [0.5, 1, 1.5, 2.5, 3, 3.5, 4.5, 5, 5.5, 6.5, 7, 7.5, 8.5, 9, 9.5]);
        CheckValues(Minor(3, 13, 5, false, 1000),
            [3.5, 4.5, 5, 5.5, 6.5, 7, 7.5, 8.5, 9, 9.5, 10.5, 11, 11.5, 12.5]);
        CheckValues(Minor(0, 2, 4, true, 1200),
            [2, 3, 4, 5, 6, 7, 8, 9, 20, 30, 40, 50, 60, 70, 80, 90]);
        CheckValues(Minor(0, 6, 3, true, 120), [10, 1000, 100000]);
        CheckValues(Minor(Math.Log10(70), Math.Log10(90), 4, true, 1200),
            [71, 72, 73, 74, 76, 77, 78, 79, 81, 82, 83, 84, 86, 87, 88, 89]);
        CheckValues(Minor(Math.Log10(1.1), Math.Log10(9), 4, true, 1200), [3, 4, 6, 7, 8]);
        Assert(Minor(0, 1, 4, false, 10).Count == 0, "Tiny plots must omit minor grids.");
        Assert(Minor(double.NaN, 1, 4, false, 400).Count == 0, "Invalid bounds must not produce minor grids.");
        Assert(Minor(1e100, 2e100, 4, true, 400).Count == 0, "Out-of-range logarithmic minor ticks must terminate without invalid values.");

        foreach (var log in new[] { false, true })
            foreach (var range in new[] { (-0.33, 0.31), (0.0158, 0.158), (1e-300, 8e-300), (1e300, 8e300), (1000.0, 1000.001) })
                foreach (var pixels in new[] { 80.0, 400.0, 1200.0 })
                {
                    if (log && range.Item1 <= 0) continue;
                    var min = log ? Math.Log10(range.Item1) : range.Item1;
                    var max = log ? Math.Log10(range.Item2) : range.Item2;
                    var major = AxisTicks.Create(min, max, 4, log);
                    var minor = AxisTicks.CreateMinor(min, max, major, log, pixels);
                    Assert(minor.Count <= pixels / 8, "Minor grid density must remain bounded by the viewport size.");
                    for (var i = 0; i < minor.Count; i++)
                    {
                        var tick = minor[i];
                        Assert(double.IsFinite(tick.Value) && double.IsFinite(tick.Position) && (!log || tick.Value > 0), "Minor ticks must have valid physical values.");
                        Assert(tick.Position > min && tick.Position < max, "Minor grids must remain inside the plot border.");
                        Assert(major.All(m => Math.Abs(tick.Position - m.Position) / (max - min) * pixels >= 8), "Minor grids must not overlap or crowd major grids.");
                        if (i > 0) Assert((tick.Position - minor[i - 1].Position) / (max - min) * pixels >= 8, "Minor grids must be ordered and sufficiently separated.");
                    }
                }
    }

    private static string[] Labels(IReadOnlyList<AxisTick> ticks, bool logarithmic)
    {
        var precision = AxisTicks.SignificantDigits(ticks);
        var labels = new string[ticks.Count];
        Span<char> buffer = stackalloc char[32];
        for (var i = 0; i < ticks.Count; i++) labels[i] = TickFormat.Format(buffer, ticks[i].Value, logarithmic, precision).ToString();
        return labels;
    }

    private static void CheckValues(IReadOnlyList<AxisTick> ticks, double[] expected)
    {
        Assert(ticks.Count == expected.Length, $"Expected {expected.Length} ticks, got {ticks.Count}.");
        for (var i = 0; i < expected.Length; i++)
            Assert(Math.Abs(ticks[i].Value - expected[i]) <= Math.Max(double.Epsilon, Math.Abs(expected[i]) * 1e-12),
                $"Expected tick {expected[i]:R}, got {ticks[i].Value:R}.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
