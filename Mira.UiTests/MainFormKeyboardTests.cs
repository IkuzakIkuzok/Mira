using Mira.Controls;
using Mira.Core.Analysis;
using System.Reflection;

namespace Mira.UiTests;

/// <summary>Form-level keys: frequency stepping on the focused spectrum and cancellation.</summary>
[Trait("Category", "UI")]
public sealed class MainFormKeyboardTests
{
    [Fact]
    public Task ArrowKeysStepTheSelectedBinOnTheFocusedSpectrum() => UiThread.RunAsync(async () =>
    {
        using var main = new MainForm { ShowInTaskbar = false };
        main.Show();
        await main.LoadFileAsync(TestEnvironment.SamplePath);
        await Ready(main);
        var result = Field<SpectrumResult>(main, "_result");
        var last = result.Frequencies.Count - 1;
        Assert.True(Field<PlotView>(main, "_spectrum").Focus());

        var start = Bin(main);
        Assert.InRange(start, 1, last - 1);
        Press(main, Keys.Right);
        Assert.Equal(start + 1, Bin(main));
        Press(main, Keys.Left);
        Press(main, Keys.Left);
        Assert.Equal(start - 1, Bin(main));

        Select(main, result.Frequencies[0]);
        Assert.Equal(0, Bin(main));
        Press(main, Keys.Left);
        Assert.Equal(0, Bin(main));
        Select(main, result.Frequencies[last]);
        Assert.Equal(last, Bin(main));
        Press(main, Keys.Right);
        Assert.Equal(last, Bin(main));

        Assert.True(Field<NumericUpDown>(main, "_block").Focus());
        Press(main, Keys.Left);
        Assert.Equal(last, Bin(main));
    });

    [Fact]
    public Task EscapeCancelsReanalysisAndKeepsThePreviousResult() => UiThread.RunAsync(async () =>
    {
        using var main = new MainForm { ShowInTaskbar = false };
        main.Show();
        await main.LoadFileAsync(TestEnvironment.SamplePath);
        await Ready(main);
        var previous = Field<SpectrumResult>(main, "_result");
        var window = Field<ComboBox>(main, "_window");
        var original = window.SelectedItem;
        window.SelectedItem = Enum.GetValues<WindowFunction>().First(w => !Equals(w, original));
        Press(main, Keys.Escape);
        await Ready(main);
        Assert.Same(previous, Field<SpectrumResult>(main, "_result"));
        Assert.Equal(original, window.SelectedItem);
        Assert.StartsWith("Canceled.", Field<ToolStripStatusLabel>(main, "_status").Text);
    });

    private static void Press(MainForm main, Keys key) =>
        typeof(MainForm).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, [new KeyEventArgs(key)]);

    private static void Select(MainForm main, double frequency) =>
        typeof(MainForm).GetMethod("SelectFrequency", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, [frequency]);

    private static int Bin(MainForm main) => Field<int>(main, "_bin");

    private static async Task Ready(MainForm main)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!Field<Button>(main, "_export").Enabled || Field<bool>(main, "_busy"))
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException();
            await Task.Delay(10);
        }
    }

    private static T Field<T>(object target, string name) =>
        (T)typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
}
