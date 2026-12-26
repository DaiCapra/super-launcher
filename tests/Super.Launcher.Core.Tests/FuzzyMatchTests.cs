namespace Super.Launcher.Tests;

public class FuzzyMatchTests
{
    [Fact]
    public void An_Empty_Query_Matches_Everything()
    {
        Assert.NotNull(FuzzyMatch.Find("", "dig-fight"));
    }

    [Fact]
    public void Characters_In_Order_Match_And_Report_Their_Positions()
    {
        var result = FuzzyMatch.Find("dgf", "dig-fight");

        Assert.NotNull(result);
        Assert.Equal(3, result!.Positions.Count);
        Assert.True(result.Positions[0] < result.Positions[1] && result.Positions[1] < result.Positions[2]);
    }

    [Fact]
    public void A_Missing_Or_Misordered_Character_Does_Not_Match()
    {
        Assert.Null(FuzzyMatch.Find("xyz", "dig-fight"));
        Assert.Null(FuzzyMatch.Find("fd", "dig-f"));
        Assert.Null(FuzzyMatch.Find("digfightx", "dig-fight"));
    }

    [Fact]
    public void Case_Is_Ignored()
    {
        Assert.NotNull(FuzzyMatch.Find("DIG", "dig-fight"));
    }

    [Theory]
    // A prefix above a scattered match.
    [InlineData("dig", "dig-fight", "good-ice-gate")]
    // The start of each word above a run inside one.
    [InlineData("df", "dig-fight", "undefined")]
    // Characters next to each other above the same ones apart.
    [InlineData("fish", "fishing", "fxixsxhx")]
    public void The_Better_Match_Scores_Higher(string query, string better, string worse)
    {
        Assert.True(FuzzyMatch.Find(query, better)!.Score > FuzzyMatch.Find(query, worse)!.Score);
    }
}
