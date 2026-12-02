namespace Mira.Tests;

/// <summary>Opt-in measurements; never used as timing-sensitive regression assertions.</summary>
[Trait("Category", "Benchmark")]
public sealed class BenchmarkTests
{
    [Fact(Explicit = true)]
    public void ClippedExclusion() => ClippedExclusionTests.Benchmark(TestEnvironment.SamplePath);
}
