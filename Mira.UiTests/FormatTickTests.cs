using Mira.Controls;
using Mira.Formatting;
using System.Globalization;

namespace Mira.UiTests;

internal static class FormatTickTests
{
    public static void Run()
    {
        var failures = new List<string>();
        Check(-0.00012, false, 3, 32, "−1.20×10⁻⁴", failures);
        Check(-1000, false, 3, 32, "−1.00×10³", failures);
        Check(1e300, true, 3, 9, "1.00×10³⁰⁰", failures);
        Check(1e-300, true, 3, 9, "1.00×10⁻³⁰⁰", failures);
        Check(1000, true, 3, 0, "1.00×10³", failures);
        Check(double.NaN, true, 3, 32, "NaN", failures);
        Check(double.PositiveInfinity, true, 3, 32, "Infinity", failures);
        Check(double.NegativeInfinity, false, 3, 32, "−Infinity", failures);
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));

        double[] values = [0, -0.0, 0.001, -0.001, Math.BitDecrement(0.001),
            0.00009999, -0.00009999, 12.345678901234567, -12.345678901234567,
            Math.BitDecrement(1000), 1000, -1000, 9.999e99, -9.999e99,
            1e-300, -1e-300, double.Epsilon, double.MaxValue, double.MinValue,
            double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("fr-FR") })
            {
                CultureInfo.CurrentCulture = culture;
                foreach (var value in values)
                    foreach (var logarithmic in new[] { false, true })
                        for (var digits = 3; digits <= 17; digits++)
                        {
                            var expected = ReferenceLabel(value, logarithmic, digits);
                            for (var size = 0; size <= 32; size++)
                                Check(value, logarithmic, digits, size, expected, failures);
                            if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
                        }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        // Warm up both paths before measuring the allocation-free drawing calls.
        FormatBatch();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var checksum = FormatBatch();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (checksum == 0 || allocated != 0)
            throw new Exception($"Formatting into the drawing buffer allocated {allocated} bytes.");
        Console.WriteLine("PASS tick formatting: signs, buffer sizes, exponent limits, rounding, culture independence, non-finite values and zero-allocation drawing calls.");
    }

    private static void Check(double value, bool logarithmic, int digits, int size, string expected, List<string> failures)
    {
        Span<char> storage = stackalloc char[34];
        storage.Fill('E');
        try
        {
            var actual = TickFormat.Format(storage.Slice(1, size), value, logarithmic, digits);
            if (!actual.SequenceEqual(expected))
                failures.Add($"Value {value:R}, log {logarithmic}, digits {digits}, buffer {size}: expected '{expected}', got '{actual}'.");
            if (storage[0] != 'E' || storage[size + 1] != 'E')
                failures.Add("Formatting modified data outside the supplied buffer.");
        }
        catch (Exception ex)
        {
            failures.Add($"Value {value:R}, log {logarithmic}, digits {digits}, buffer {size}: {ex.GetType().Name}.");
        }
    }

    private static string ReferenceLabel(double value, bool logarithmic, int digits)
    {
        if (!logarithmic && value == 0) return "0";
        var scientific = logarithmic || Math.Abs(value) is < 0.001 or >= 1e3;
        var label = value.ToString(scientific ? $"E{digits - 1}" : $"G{digits}", CultureInfo.InvariantCulture);
        var exponentIndex = label.IndexOf('E');
        if (exponentIndex < 0) return label.Replace('-', '−');
        var exponent = int.Parse(label[(exponentIndex + 1)..], CultureInfo.InvariantCulture);
        const string superscripts = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        return label[..exponentIndex].Replace('-', '−') + "×10" + (exponent < 0 ? "⁻" : "")
            + string.Concat(Math.Abs(exponent).ToString(CultureInfo.InvariantCulture).Select(c => superscripts[c - '0']));
    }

    private static int FormatBatch()
    {
        Span<char> buffer = stackalloc char[32];
        ReadOnlySpan<double> values = [0, 0.001, -0.025, 123.456, -1000, 1e-300, double.MaxValue];
        var checksum = 0;
        for (var repeat = 0; repeat < 20; repeat++)
            foreach (var value in values)
                for (var digits = 3; digits <= 17; digits++)
                {
                    checksum += TickFormat.Format(buffer, value, false, digits).Length;
                    checksum += TickFormat.Format(buffer, value, true, digits).Length;
                }
        return checksum;
    }
}
