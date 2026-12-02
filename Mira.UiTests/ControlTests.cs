namespace Mira.UiTests;

/// <summary>Independent control and display-data regressions, without loading a main form.</summary>
[Trait("Category", "UI")]
public sealed class ControlTests
{
    [Fact]
    public Task AxisTicks() => UiThread.RunAsync(AxisTicksTests.Run);

    [Fact]
    public Task EqualScaleTicks() => UiThread.RunAsync(EqualScaleTests.Run);

    [Fact]
    public Task TickFormatting() => UiThread.RunAsync(FormatTickTests.Run);

    [Fact]
    public Task SiUnitsAndAxisPrecision() => UiThread.RunAsync(SiUnitsTests.Run);

    [Fact]
    public Task LogarithmicNumericSteps() => UiThread.RunAsync(LogarithmicNumericUpDownTests.Run);

    [Fact]
    public Task SpectrumRenderingAndCaching() => UiThread.RunAsync(SpectrumRenderingTests.Run);

    [Fact]
    public Task SelectionGeometryAndCaching() => UiThread.RunAsync(SelectionPlotDataTests.Run);
}
