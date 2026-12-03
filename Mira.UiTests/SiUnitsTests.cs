using Mira.Controls;
using Mira.Formatting;
using System.Globalization;
using System.Reflection;

namespace Mira.UiTests;

internal static class SiUnitsTests
{
    public static void Run()
    {
        var cases = new (double Value, string Unit, int Digits, string Expected)[]
        {
            (0, "V", 6, "0 V"), (-0.0, "V", 6, "0 V"),
            (0.00945055855, "V", 6, "9.45056 mV"),
            (0.000350049969, "V", 6, "350.05 µV"),
            (-0.0000025, "V", 6, "−2.5 µV"),
            (40e-6, "s", 6, "40 µs"), (0.09996, "s", 6, "99.96 ms"),
            (-5, "s", 6, "−5 s"), (12000, "Hz", 6, "12 kHz"),
            (1e9, "Hz", 6, "1 GHz"), (0.05, "Hz", 6, "50 mHz"),
            (0.9999, "V", 3, "1 V"), (-0.9999, "V", 3, "−1 V"),
            (999999, "Hz", 3, "1 MHz"),
            (double.NaN, "V", 6, "NaN V"),
            (double.PositiveInfinity, "V", 6, "Infinity V"),
            (double.NegativeInfinity, "V", 6, "−Infinity V"),
            (1e-100, "V", 6, "1E−100 V"), (1e100, "V", 6, "1E+100 V")
        };
        var culture = CultureInfo.CurrentCulture;
        Span<char> buffer = stackalloc char[66];
        try
        {
            foreach (var name in new[] { "en-US", "fr-FR" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                foreach (var (Value, Unit, Digits, Expected) in cases)
                    for (var size = 0; size <= 64; size++)
                    {
                        buffer.Fill('!');
                        var text = SiUnits.Format(buffer.Slice(1, size), Value, Unit, Digits);
                        Assert(text.SequenceEqual(Expected), $"Expected '{Expected}', got '{text}' with buffer {size}.");
                        Assert(buffer[0] == '!' && buffer[size + 1] == '!', "SI formatting wrote outside its buffer.");
                    }
            }
        }
        finally { CultureInfo.CurrentCulture = culture; }

        string[] prefixes = ["q", "r", "y", "z", "a", "f", "p", "n", "µ", "m", "", "k", "M", "G", "T", "P", "E", "Z", "Y", "R", "Q"];
        for (var i = 0; i < prefixes.Length; i++)
            Assert(SiUnits.Format(Math.Pow(10, 3 * (i - 10)), "V", 3) == $"1 {prefixes[i]}V", "An SI prefix has an incorrect multiplier or symbol.");
        Assert(SiUnits.SelectScale(Math.BitDecrement(1e-6)).Prefix == "n" && SiUnits.SelectScale(1e-6).Prefix == "µ",
            "Prefix boundaries must not depend on logarithm rounding.");

        var ticks = AxisTicks.Create(-0.023, 0.023, 2, false);
        var voltage = new AxisDisplay("Real I", "V", ticks, false, 0.023);
        Assert(voltage.Label == "Real I / mV" && Labels(voltage).SequenceEqual(["−20", "0", "20"]),
            "Linear axis units and tick values must use the same multiplier.");
        Assert(ReferenceEquals(ticks, voltage.Ticks) && voltage.Ticks[0].Value == -0.02,
            "Display conversion must retain physical tick coordinates.");
        var log = new AxisDisplay("Amplitude", "V", AxisTicks.Create(-9, -3, 6, true), true, 0);
        Assert(log.Label == "Amplitude" && Labels(log).SequenceEqual(["1 nV", "10 nV", "100 nV", "1 µV", "10 µV", "100 µV", "1 mV"]),
            "Logarithmic ticks must include their own units across prefix boundaries.");
        var frequency = new AxisDisplay("Frequency", "Hz", AxisTicks.Create(0, 12000, 6, false), false, 12500);
        Assert(frequency.Label == "Frequency / kHz" && Labels(frequency)[1] == "2", "Frequency axes must show kHz with matching tick values.");
        var time = new AxisDisplay("Elapsed time", "s", AxisTicks.Create(0, 0.002, 4, false), false, 0.002);
        Assert(time.Label == "Elapsed time / ms" && Labels(time)[1] == "0.5", "Time axes must scale seconds to milliseconds.");
        CheckAxisDecimalPlaces();
        foreach (var logarithmic in new[] { false, true })
        {
            var min = logarithmic ? Math.Log10(1000) : 1000;
            var max = logarithmic ? Math.Log10(1000.001) : 1000.001;
            var zoom = new AxisDisplay("Frequency", "Hz", AxisTicks.Create(min, max, 5, logarithmic), logarithmic, 1000.001);
            var labels = Labels(zoom);
            Assert(labels.Length > 1 && labels.Distinct().Count() == labels.Length, "SI labels must remain distinct in a narrow zoom.");
        }

        using var iq = new PlotView { EqualScale = true, XLabel = "I", XUnit = "V", YLabel = "Q", YUnit = "V" };
        // A panned square can straddle different prefix boundaries on its two axes.
        SetBound(iq, "_xMin", 0.0003); SetBound(iq, "_xMax", 0.0008);
        SetBound(iq, "_yMin", 0.0009); SetBound(iq, "_yMax", 0.0014);
        var (x, y) = iq.CreateAxisDisplays(new RectangleF(106, 62, 200, 200));
        Assert(x.Label == "I / mV" && y.Label == "Q / mV", "I/Q must share a unit even after panning.");

        FormatBatch();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var checksum = FormatBatch();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert(checksum > 0 && allocated == 0, $"SI tick formatting allocated {allocated} bytes.");
        Console.WriteLine("PASS SI units: prefixes, rounding, signs, culture, buffer sizes, physical coordinates, linear/log axes, zoom precision, shared I/Q units and zero-allocation tick formatting.");
    }

    public static void CheckForm(MainForm form)
    {
        Assert(Field<Label>(form, "_metadata").Text.Contains("Δt = 40 µs"), "Sample intervals must use microseconds.");
        var summary = Field<Label>(form, "_summary").Text;
        Assert(summary.Contains("RMS = 9.45056 mV") && summary.Contains("Coherent = 350.05 µV"), "Measurement summaries must use SI voltage units.");
        var spectrum = Field<PlotView>(form, "_spectrum");
        var (X, Y) = spectrum.CreateAxisDisplays(new RectangleF(78, 62, 1000, 200));
        Assert(Labels(X).Contains("1 kHz") && Labels(Y).Any(label => label.Contains("µV")), "The initial log spectrum must display SI units.");
    }

    private static string[] Labels(AxisDisplay axis)
    {
        Span<char> buffer = stackalloc char[32];
        var labels = new string[axis.Ticks.Count];
        for (var i = 0; i < labels.Length; i++) labels[i] = axis.FormatTick(buffer, axis.Ticks[i].Value).ToString();
        return labels;
    }

    private static void CheckAxisDecimalPlaces()
    {
        var cases = new[]
        {
            (new AxisDisplay("Value", "", AxisTicks.Create(0, 1.2, 6, false), false, 1.2), new[] { "0.0", "0.2", "0.4", "0.6", "0.8", "1.0", "1.2" }),
            (new AxisDisplay("Voltage", "V", AxisTicks.Create(-0.0004, 0.0012, 8, false), false, 0.0012), ["−0.4", "−0.2", "0.0", "0.2", "0.4", "0.6", "0.8", "1.0", "1.2"]),
            (new AxisDisplay("Value", "", AxisTicks.Create(0, 0.12, 6, false), false, 0.12), ["0.00", "0.02", "0.04", "0.06", "0.08", "0.10", "0.12"]),
            (new AxisDisplay("Value", "", AxisTicks.Create(0, 12, 6, false), false, 12), ["0", "2", "4", "6", "8", "10", "12"]),
            (new AxisDisplay("Value", "", AxisTicks.Create(0.8, 1.2, 4, false), false, 1.2), ["0.8", "0.9", "1.0", "1.1", "1.2"])
        };
        var originalCulture = CultureInfo.CurrentCulture;
        Span<char> storage = stackalloc char[34];
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            foreach (var (axis, expected) in cases)
            {
                Assert(Labels(axis).SequenceEqual(expected), "An axis must retain common decimal places across zero and integer boundaries, after SI scaling.");
                for (var size = 0; size <= 32; size++)
                    for (var i = 0; i < expected.Length; i++)
                    {
                        storage.Fill('!');
                        Assert(axis.FormatTick(storage.Slice(1, size), axis.Ticks[i].Value).SequenceEqual(expected[i]), "Fixed tick labels must not depend on buffer size or regional settings.");
                        Assert(storage[0] == '!' && storage[size + 1] == '!', "Fixed formatting must stay within its buffer.");
                    }
            }
            Assert(cases[0].Item1.FormatTick(storage, -0.0).SequenceEqual("0.0"), "Fixed precision must preserve an unsigned, padded zero.");
        }
        finally { CultureInfo.CurrentCulture = originalCulture; }
        var ordinary = cases[0].Item1;
        for (var repeat = 0; repeat < 20; repeat++) foreach (var tick in ordinary.Ticks) ordinary.FormatTick(storage, tick.Value);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var repeat = 0; repeat < 20; repeat++)
            for (var i = 0; i < ordinary.Ticks.Count; i++) ordinary.FormatTick(storage, ordinary.Ticks[i].Value);
        Assert(GC.GetAllocatedBytesForCurrentThread() == before, "Fixed tick formatting must not allocate with the normal drawing buffer.");
    }

    private static int FormatBatch()
    {
        Span<char> buffer = stackalloc char[32];
        ReadOnlySpan<double> values = [0, 0.001, -0.0000025, 123.456, 999.9999, -1000, 1e-15];
        var checksum = 0;
        for (var repeat = 0; repeat < 100; repeat++)
            foreach (var value in values) checksum += SiUnits.Format(buffer, value, "V", 6).Length;
        return checksum;
    }

    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;
    private static void SetBound(PlotView plot, string name, double value) => typeof(PlotView).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(plot, value);
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}
