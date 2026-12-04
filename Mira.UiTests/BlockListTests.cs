namespace Mira.UiTests;

/// <summary>Block-list parsing and formatting used by the time-domain window.</summary>
[Trait("Category", "UI")]
public sealed class BlockListTests
{
    [Theory]
    [InlineData("", new int[0])]
    [InlineData(" 1, 3 5-7 , ", new[] { 1, 3, 5, 6, 7 })]
    [InlineData("3–5", new[] { 3, 4, 5 })]
    [InlineData("2 2 1-2", new[] { 1, 2 })]
    public void ValidTextGivesDistinctAscendingBlocks(string text, int[] expected)
    {
        Assert.True(BlockList.TryParse(text, 10, 20, out var blocks, out var error));
        Assert.Equal(expected, blocks);
        Assert.Null(error);
    }

    [Theory]
    [InlineData("x", "Invalid: x")]
    [InlineData("0", "Invalid: 0")]
    [InlineData("5-3", "Invalid: 5-3")]
    [InlineData("99999999999", "Invalid: 99999999999")]
    [InlineData("1-", "Invalid: 1-")]
    [InlineData("12", "Block 12 exceeds 10 blocks")]
    [InlineData("3-12", "Block 12 exceeds 10 blocks")]
    [InlineData("11-12", "Block 11 exceeds 10 blocks")]
    public void InvalidTokensReportTheirError(string text, string expected)
    {
        Assert.False(BlockList.TryParse(text, 10, 20, out var blocks, out var error));
        Assert.Equal(expected, error);
        Assert.Empty(blocks);
    }

    [Theory]
    [InlineData("1-21", 100)]
    [InlineData("1-2000000000", int.MaxValue)]
    public void TooManyBlocksStopAtTheLimit(string text, int totalBlocks)
    {
        Assert.False(BlockList.TryParse(text, totalBlocks, 20, out var blocks, out var error));
        Assert.Equal("At most 20 blocks", error);
        Assert.Empty(blocks);
    }

    [Theory]
    [InlineData("1-25, x", "At most 20 blocks")]
    [InlineData("x, 1-25", "Invalid: x")]
    public void FirstFailingTokenWins(string text, string expected)
    {
        Assert.False(BlockList.TryParse(text, 100, 20, out _, out var error));
        Assert.Equal(expected, error);
    }

    [Theory]
    [InlineData(new[] { 1, 2, 3, 5 }, "1-3, 5")]
    [InlineData(new[] { 1, 2, 4, 5 }, "1, 2, 4, 5")]
    [InlineData(new int[0], "")]
    public void FormatCollapsesRunsOfThreeOrMore(int[] blocks, string expected) => Assert.Equal(expected, BlockList.Format(blocks));
}
