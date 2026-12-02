using System.Runtime.CompilerServices;

namespace Mira.Testing;

/// <summary>Locates test data and isolates generated files independently of the runner's working directory.</summary>
internal static class TestEnvironment
{
    /// <summary>Gets the supplied measurement copied alongside each test assembly.</summary>
    internal static string SamplePath => Path.Combine(AppContext.BaseDirectory, "samples", "sample_data.bin");

    /// <summary>Creates a distinct output directory for screenshots and generated fixtures from one test invocation.</summary>
    internal static string CreateArtifacts([CallerMemberName] string testName = "")
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestArtifacts", testName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        Console.WriteLine($"Test artifacts: {path}");
        return path;
    }
}
