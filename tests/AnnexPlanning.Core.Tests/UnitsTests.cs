using AnnexPlanning.Core.Units;

namespace AnnexPlanning.Core.Tests;

public class UnitsTests
{
    [Theory]
    [InlineData("5\"", 5)]
    [InlineData("7.435'", 89.22)]
    [InlineData("36", 36)]
    [InlineData("029.5", 29.5)]
    [InlineData(".5\"", 0.5)]
    [InlineData("5' 3\"", 63)]
    [InlineData("5'3\"", 63)]
    [InlineData("15\"+37\"+22\"", 74)]
    [InlineData("3ft", 36)]
    [InlineData("  2' + 6\"  ", 30)]
    [InlineData("-2' 6\"", -30)]
    [InlineData("-28.95\"", -28.95)]
    public void Parses_lengths_to_inches(string text, double expected)
    {
        Assert.True(LengthParser.TryParse(text, out var v));
        Assert.Equal(expected, v, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("??")]
    [InlineData("abc")]
    [InlineData("5x")]
    [InlineData(null)]
    public void Rejects_non_lengths(string? text)
    {
        Assert.False(LengthParser.TryParse(text, out _));
    }

    [Theory]
    [InlineData(107.28, "8' 11.3\"")]
    [InlineData(6, "6\"")]
    [InlineData(12, "1' 0\"")]
    [InlineData(11.96, "1' 0\"")]
    [InlineData(-30, "-2' 6\"")]
    public void Formats_feet_and_inches(double inches, string expected)
    {
        Assert.Equal(expected, LengthFormatter.FeetInches(inches));
    }
}
