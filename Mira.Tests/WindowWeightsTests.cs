using Mira.Core.Analysis;

namespace Mira.Tests;

[Trait("Category", "Core")]
public sealed class WindowWeightsTests
{
    [Fact(DisplayName = "Window filling: complete weights, symmetry, sums, extensible profiles and no allocations")]
    public void Generation()
    {
        foreach (var length in new[] { 2, 3, 4, 7, 8, 63, 128, 2499, 2500, 8193, 65536 })
        {
            var values = new double[length];
            foreach (var function in Enum.GetValues<WindowFunction>())
            {
                Array.Fill(values, double.NaN);
                var sum = WindowWeights.Fill(values, function, cancellationToken: TestContext.Current.CancellationToken);
                for (var k = 0; k < length; k++)
                {
                    var expected = ReferenceWeight(function, k, length);
                    Near(values[k], expected, 2e-15);
                }
                Near(sum, ExpectedSum(function, length), length * 1e-13);
                CheckSymmetryAndSum(values, sum);
            }

            // A test-only profile exercises extension without adding a new supported application window.
            Array.Fill(values, double.NaN);
            var raisedSum = WindowWeights.FillPeriodic<RaisedCosine>(values, cancellationToken: TestContext.Current.CancellationToken);
            for (var k = 0; k < length; k++) Near(values[k], 0.75 - 0.25 * Math.Cos(Math.Tau * k / length), 2e-15);
            Near(values[0], 0.5, 0); // The shared filler must not hard-code Hann's zero endpoint.
            if (length % 2 == 0) Near(values[length / 2], 1, 0);
            Near(raisedSum, length * 0.75, length * 1e-13);
            CheckSymmetryAndSum(values, raisedSum);
        }

        var buffer = new double[2499];
        foreach (var function in Enum.GetValues<WindowFunction>())
        {
            WindowWeights.Fill(buffer, function, cancellationToken: TestContext.Current.CancellationToken);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) WindowWeights.Fill(buffer, function, cancellationToken: TestContext.Current.CancellationToken);
            if (GC.GetAllocatedBytesForCurrentThread() != before) throw new Exception("Filling existing window storage must not allocate.");
        }
    }

    [Fact(DisplayName = "Window filling: unsupported values and cancellation before/during evaluation")]
    public void ValidationAndCancellation()
    {
        var buffer = new double[8193];
        try { WindowWeights.Fill(buffer, (WindowFunction)(-1), cancellationToken: TestContext.Current.CancellationToken); throw new Exception("Unsupported window was accepted."); }
        catch (ArgumentException ex) when (ex.ParamName == "function") { }

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        foreach (var function in Enum.GetValues<WindowFunction>())
        {
            Array.Fill(buffer, 17);
            ExpectCanceled(() => WindowWeights.Fill(buffer, function, cancellation.Token), cancellation.Token);
            if (buffer.Any(value => value != 17)) throw new Exception("Pre-canceled filling must leave the destination unchanged.");
        }
        ExpectCanceled(() => WindowWeights.FillPeriodic<RaisedCosine>(buffer, cancellation.Token), cancellation.Token);

        using var duringFill = new CancellationTokenSource();
        CancelingProfile.Source = duringFill;
        try { ExpectCanceled(() => WindowWeights.FillPeriodic<CancelingProfile>(buffer, duringFill.Token), duringFill.Token); }
        finally { CancelingProfile.Source = null; }
    }

    // Independent full-period references; never call the production profile or mirrored filler.
    internal static double ReferenceWeight(WindowFunction function, int index, int length) => function switch
    {
        WindowFunction.Rectangular => 1,
        WindowFunction.Hann => (1 - Math.Cos(Math.Tau * index / length)) / 2,
        WindowFunction.Hamming => 0.54 - 0.46 * Math.Cos(Math.Tau * index / length),
        _ => throw new ArgumentOutOfRangeException(nameof(function))
    };

    internal static double ExpectedSum(WindowFunction function, int length) => length * (function switch
    {
        WindowFunction.Rectangular => 1,
        WindowFunction.Hann => 0.5,
        WindowFunction.Hamming => 0.54,
        _ => throw new ArgumentOutOfRangeException(nameof(function))
    });

    private readonly struct RaisedCosine : IPeriodicWindow
    {
        public static double Evaluate(double angle) => 0.75 - 0.25 * Math.Cos(angle);
    }

    private readonly struct CancelingProfile : IPeriodicWindow
    {
        internal static CancellationTokenSource? Source;
        public static double Evaluate(double angle)
        {
            Source!.Cancel();
            return 1;
        }
    }

    private static void CheckSymmetryAndSum(double[] values, double sum)
    {
        for (var k = 1; k < values.Length; k++) Near(values[k], values[^k], 0);
        Near(sum, values.Sum(), values.Length * 1e-13);
    }

    private static void ExpectCanceled(Action action, CancellationToken token)
    {
        try { action(); }
        catch (OperationCanceledException ex) when (ex.CancellationToken == token) { return; }
        throw new Exception("Window evaluation must honor and preserve the cancellation token.");
    }

    private static void Near(double actual, double expected, double tolerance)
    {
        if (!double.IsFinite(actual) || Math.Abs(actual - expected) > tolerance)
            throw new Exception($"Expected {expected:R}, got {actual:R} (tolerance {tolerance}).");
    }
}
