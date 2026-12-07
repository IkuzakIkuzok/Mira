using Mira.Core.Data;

namespace Mira.Tests;

/// <summary>Input validation and derived summaries computed by the <see cref="WaveformSet"/> constructor.</summary>
[Trait("Category", "Core")]
public sealed class WaveformSetTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void RejectsAnEmptySequence()
    {
        var error = Assert.Throws<InvalidDataException>(() => new WaveformSet("empty", [], 1, 0));
        Assert.Equal("No complete waveform acquisitions are available.", error.Message);
    }

    [Fact]
    public void RejectsWaveformsOfDifferentLengths()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            new WaveformSet("lengths", [new(new double[2], null), new(new double[3], null)], 1, 0));
        Assert.Equal("Waveform lengths differ between acquisitions.", error.Message);
    }

    [Theory]
    [InlineData(0, 1.0, 0.0)]
    [InlineData(2, 0.0, 0.0)]
    [InlineData(2, 1.0, double.NaN)]
    public void RejectsAnInvalidTimeAxis(int sampleCount, double sampleInterval, double timeOrigin)
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            new WaveformSet("axis", [new(new double[sampleCount], null)], sampleInterval, timeOrigin));
        Assert.Equal("Invalid time axis or waveform length (at least one sample is required).", error.Message);
    }

    [Fact]
    public void CountsClippingCategoriesByExactValue()
    {
        ClippingFlags[] flags = [ClippingFlags.None, ClippingFlags.Lower, ClippingFlags.Upper,
            ClippingFlags.Lower | ClippingFlags.Upper, ClippingFlags.Lower, (ClippingFlags)4];
        var data = new WaveformSet("flags", flags.Select(f => new Waveform(new double[2], null) { ClippingFlags = f }), 1, 0);
        Assert.Equal(5, data.FlaggedCount);
        Assert.Equal(2, data.LowerOnlyFlaggedCount);
        Assert.Equal(1, data.UpperOnlyFlaggedCount);
        Assert.Equal(1, data.BothFlaggedCount);
    }

    [Fact]
    public void ReportsADecreaseAcrossAMissingTime()
    {
        Assert.True(Timed(0, 2, null, 1).HasNonmonotonicTimes);
    }

    [Fact]
    public void EqualOrMissingTimesAreNotADecrease()
    {
        Assert.False(Timed(0, 1, 1, null, 3).HasNonmonotonicTimes);
        var untimed = new WaveformSet("untimed", [new(new double[2], null), new(new double[2], null)], 1, 0);
        Assert.False(untimed.HasNonmonotonicTimes);
    }

    [Fact]
    public void RecordedRangeUsesTheEarliestAndLatestTimes()
    {
        var data = Timed(5, null, 2, 9);
        Assert.Equal(Start.AddSeconds(2), data.FirstRecordedAt);
        Assert.Equal(Start.AddSeconds(9), data.LastRecordedAt);
    }

    [Fact]
    public void RecordedRangeIsNullWhenAllTimesAreMissing()
    {
        var data = Timed(null, null);
        Assert.Null(data.FirstRecordedAt);
        Assert.Null(data.LastRecordedAt);
    }

    private static WaveformSet Timed(params double?[] seconds) => new("timed",
        seconds.Select(s => new Waveform(new double[2], s is { } value ? Start.AddSeconds(value) : null)), 1, 0);
}
