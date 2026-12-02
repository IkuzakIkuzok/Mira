namespace Mira.Core.Analysis;

/// <summary>A periodic window profile with reflection symmetry about half a period.</summary>
/// <remarks>Used as a value-type generic argument, not as a runtime window object. Implementations must
/// satisfy <c>w(theta) = w(2*pi-theta)</c>; the shared filler evaluates only angles from zero through pi.</remarks>
internal interface IPeriodicWindow
{
    /// <summary>Evaluates one weight at an angle in radians, with zero at the first sample and pi at the midpoint.</summary>
    static abstract double Evaluate(double angle);
}

/// <summary>Generates FFT window weights and their sum for coherent-gain normalization.</summary>
internal static class WindowWeights
{
    /// <summary>Chooses a window implementation once, outside the sample loop.</summary>
    /// <param name="window">Destination with at least two elements; all entries are overwritten.</param>
    /// <param name="function">Supported window profile.</param>
    /// <param name="cancellationToken">Token checked before filling and periodically during evaluation.</param>
    /// <returns>The sum of the generated weights.</returns>
    /// <exception cref="ArgumentException">The window function is unsupported.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    internal static double Fill(Span<double> window, WindowFunction function, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (function)
        {
            case WindowFunction.Rectangular:
                window.Fill(1.0);
                return window.Length;
            case WindowFunction.Hann:
                return FillPeriodic<Hann>(window, cancellationToken);
            case WindowFunction.Hamming:
                return FillPeriodic<Hamming>(window, cancellationToken);
            default:
                throw new ArgumentException("Unsupported window function.", nameof(function));
        }
    }

    /// <summary>Fills a periodic symmetric window by evaluating one half and copying each mirrored pair.</summary>
    /// <typeparam name="TWindow">Stateless value-type profile; static calls can be specialized and inlined by the JIT.</typeparam>
    /// <param name="window">Destination with at least two elements; all entries are overwritten.</param>
    /// <param name="cancellationToken">Token checked before filling, periodically during evaluation, and before returning.</param>
    /// <returns>The generated-weight sum, counting each pair twice and the even midpoint once.</returns>
    /// <remarks>Symmetry is <c>w[k] = w[N-k]</c>, not <c>w[k] = w[N-1-k]</c>. Endpoints come from the
    /// profile, not Hann-specific constants. Pairwise summation can round differently from index-order summation.
    /// The static-abstract profile needs no instance, boxing, or delegate; the optimized .NET 10 x64 JIT inlines the
    /// formula into the loop, at the cost of one specialized loop per profile.</remarks>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    internal static double FillPeriodic<TWindow>(Span<double> window, CancellationToken cancellationToken = default)
        where TWindow : struct, IPeriodicWindow
    {
        cancellationToken.ThrowIfCancellationRequested();
        var length = window.Length;
        var sum = window[0] = TWindow.Evaluate(0);
        if (length % 2 == 0)
        {
            var midpoint = TWindow.Evaluate(Math.PI);
            window[length / 2] = midpoint;
            sum += midpoint;
        }
        for (var k = 1; k <= (length - 1) / 2; k++)
        {
            if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            var value = TWindow.Evaluate(Math.Tau * k / length);
            window[k] = window[length - k] = value;
            sum += 2 * value;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return sum;
    }

    private readonly struct Hann : IPeriodicWindow
    {
        public static double Evaluate(double angle) => 0.5 - 0.5 * Math.Cos(angle);
    }

    private readonly struct Hamming : IPeriodicWindow
    {
        public static double Evaluate(double angle) => 0.54 - 0.46 * Math.Cos(angle);
    }
}
