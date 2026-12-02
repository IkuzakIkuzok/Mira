namespace Mira.UiTests;

/// <summary>Opt-in measurements; never used as timing-sensitive regression assertions.</summary>
[Trait("Category", "Benchmark")]
public sealed class BenchmarkTests
{
    [Fact(Explicit = true)]
    public Task SelectionRendering() => UiThread.RunAsync(() => SelectionRenderingBenchmark.Run(TestEnvironment.SamplePath));

    [Fact(Explicit = true)]
    public Task LongTermRendering() => UiThread.RunAsync(() => LongTermRenderingBenchmark.Run(TestEnvironment.SamplePath));
}
